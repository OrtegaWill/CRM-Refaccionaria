using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos <c>ven.documento.*</c> y <c>ven.devolucion.registrada</c> (SPEC-SYN-002 §7.2, §7.3 y §13.2; SPEC-VEN-001 §6.1; SPEC-VEN-003 §5.1; IT-541 e
/// IT-551). El central copia, no recalcula: cada importe sale del cuerpo del evento. Corre en la transacción que abre SYN; no abre otra ni publica eventos.
/// <para><b>Idempotente.</b> Un documento, un pago anotado, una cancelación o una devolución que ya están no se repiten, y el documento solo avanza de versión.</para>
/// <para><b>Campos opcionales</b> (IT-551, DEC-265; sin subir la versión): <c>autorizacionCreditoId</c> en <c>confirmado</c> y <c>pagado</c> y <c>observaciones</c> en <c>cancelado</c> y en la
/// devolución; IT-598 (SPEC-VEN-004 §5): <c>unidadId</c>, <c>unidadIdentificador</c> y <c>unidadDescripcion</c> en <c>confirmado</c>, la copia de la sucursal. Si no vienen, la columna queda nula (o conserva lo que tenía). El desglose de la devolución (<c>aSaldoPendiente</c>, <c>aSaldoFavorAplicado</c>, <c>aAnticipos</c>) sí es
/// obligatorio: sin él la fila no cuadra y el evento va a revisión.</para>
/// <para><b>Filas completas</b> (IT-835, DEC-304): si el evento trae <c>filas</c> (campo opcional, sin subir la versión), el central copia esas filas tal cual, sin recalcular, y conserva lo que
/// el cuerpo no lleva (<c>observaciones</c>, <c>precio_manual</c>, <c>descuento_regla_id</c>, la <c>huella</c> original y los ids de impuestos y autorizaciones). Un evento publicado antes
/// del despliegue, sin <c>filas</c>, sigue por la ruta de abajo.</para>
/// <para>Las <c>filas</c> deben coincidir con el cuerpo en lo que el cuerpo dice (<see cref="CoherenciaConFilas"/>): si no coinciden o al cuerpo le falta algo obligatorio, el evento va a revisión con su
/// motivo y no se aplica (nunca se ignoran en silencio: se perdería la huella, <c>precio_manual</c> y los ids).</para>
/// <para><b>Sin <c>filas</c>, lo que no viaja</b> queda nulo: <c>observaciones</c> del documento, <c>precio_manual</c> y <c>descuento_regla_id</c> (no son columnas de copia del diccionario §9). <c>huella</c> solo
/// sirve para el reintento de la terminal en la sucursal: va en ceros. <c>excepcion</c> de una autorización es la de su acción (una acción por excepción, DEC-148).</para>
/// <para><b>Referencias</b> (§8.3 punto 6): el motivo de la cancelación y de la devolución debe ser de la empresa (<c>IMotivos</c> de CORE); si no, <c>OtraEmpresa core.motivo</c>. Las
/// autorizaciones no se comprueban: <c>core_autorizacion</c> no llega al central todavía.</para>
/// </summary>
public sealed class AplicadorDeVentas(ComandosSql sql, IConceptos conceptos, IMotivos motivos, IGeneradorIdentificador identificadores) : IAplicadorDeEvento
{
    private const string Documento = "ven.documento";

    private static readonly string HuellaSinDato = new('0', 64);

    public IReadOnlyList<string> Tipos { get; } =
    [
        EventosDeVentas.DocumentoConfirmado, EventosDeVentas.DocumentoSaldoActualizado, EventosDeVentas.DocumentoPagado, EventosDeVentas.DocumentoCancelado,
        EventosDeVentas.DevolucionRegistrada,
    ];

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeVentas.VersionDeEvento];

    /// <summary>El documento: si una operación suya se detiene, las posteriores del mismo documento esperan. Un cuerpo ilegible no declara nada.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            return [new ReferenciaDeEvento(Documento, Id(JsonElement.Parse(sobre.Datos), "documentoId"))];
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (!Tipos.Contains(sobre.Tipo) || !Versiones.Contains(sobre.Version))
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que VEN no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        try
        {
            var raiz = JsonElement.Parse(sobre.Datos);
            if (TablasDeVentasReplicadas.TiposConFilas.Contains(sobre.Tipo) && raiz.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object)
            {
                // IT-835 (DEC-265): unas filas que no dicen lo mismo que el cuerpo no se ignoran en silencio (se perdería huella, precio_manual e ids): el evento va a revisión sin aplicar.
                return CoherenciaConFilas.Coincide(sobre.Tipo, raiz, filas)
                    ? await DesdeFilasAsync(sobre, raiz, filas, cancelacion)
                    : ResultadoDeAplicacion.Error($"Las filas de {sobre.Tipo} no coinciden con su cuerpo; el evento no se aplica.");
            }

            return sobre.Tipo switch
            {
                EventosDeVentas.DocumentoConfirmado => await ConfirmadoAsync(sobre, raiz, cancelacion),
                EventosDeVentas.DocumentoCancelado => await CanceladoAsync(sobre, raiz, cancelacion),
                EventosDeVentas.DevolucionRegistrada => await DevolucionAsync(sobre, raiz, cancelacion),
                _ => await SaldoAsync(sobre, raiz, cancelacion),
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            // Una referencia que el central aún no tiene (un usuario): el evento espera. Una llave de negocio repetida (folio, línea) va a revisión (§9.1).
            return ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal)
                ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("ven.referencia", sobre.Id))
                : ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private static Guid Id(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetGuid();

    private static Guid? IdONulo(JsonElement e, string propiedad) => e.GetProperty(propiedad) is { ValueKind: not JsonValueKind.Null } v ? v.GetGuid() : null;

    private static decimal Numero(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetDecimal();

    private static string Texto(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetString()!;

    /// <summary>Ausente o <c>null</c> es nulo (IT-603): un campo opcional del evento no sube su versión y un evento anterior que no lo trae se aplica igual.</summary>
    private static string? TextoONulo(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;

    /// <summary>Un campo opcional (IT-551): ausente o <c>null</c> es nulo.</summary>
    private static Guid? IdOpcional(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetGuid() : null;

    private static string? TextoOpcional(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;

    private static DateTimeOffset Momento(JsonElement e, string propiedad) => Utiles.Truncar(e.GetProperty(propiedad).GetDateTimeOffset().ToUniversalTime());

    private static bool Propia((Guid Empresa, Guid Sucursal) dueno, SobreDeEvento sobre) => dueno.Empresa == sobre.EmpresaId && dueno.Sucursal == sobre.SucursalId;

    private static ResultadoDeAplicacion Ajena(string tipo, Guid id) => ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, id));

    /// <summary>De quién es el documento y en qué versión va; nulo si no está. Mira todas las empresas a propósito: un identificador ajeno no se toca.</summary>
    private async Task<(Guid Empresa, Guid Sucursal, int Version)?> DocumentoAsync(Guid id, bool bloquear, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT empresa_id, sucursal_id, version FROM ven_documento WHERE id = @id" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => (l.GetGuid(0), l.GetGuid(1), l.GetInt32(2)), ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }

    // ---- confirmado ----

    private static string ExcepcionDe(string accion) => accion switch
    {
        PermisosDeVentas.DescuentoAutorizar => "descuento",
        PermisosDeVentas.PrecioAutorizar => "precio",
        PermisosDeVentas.MargenAutorizar => "margen",
        "inv.negativo.autorizar" => "negativo",
        _ => throw new FormatException("Acción de autorización desconocida."),
    };

    private async Task<ResultadoDeAplicacion> ConfirmadoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "documentoId");
        if (await DocumentoAsync(id, bloquear: false, ct) is { } escrito)
        {
            // Confirmado es la primera versión: lo guardado ya es ese o uno posterior.
            return Propia((escrito.Empresa, escrito.Sucursal), sobre) ? ResultadoDeAplicacion.Aplicado : Ajena(Documento, id);
        }

        var lineas = c.GetProperty("lineas").EnumerateArray().ToList();
        var ids = lineas.Select(l => Id(l, "conceptoId")).Distinct().ToList();
        var conocidos = await conceptos.ObtenerVariosAsync(sobre.EmpresaId, ids, ct);
        if (ids.FirstOrDefault(i => !conocidos.ContainsKey(i)) is var falta && falta != Guid.Empty)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("cat.concepto", falta));
        }

        var creadoEn = Momento(c, "creadoEn");
        var origen = c.GetProperty("origen");
        var tieneOrigen = origen.ValueKind != JsonValueKind.Null;
        _ = await sql.EjecutarAsync(
            "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, clase, origen_tipo, origen_id, vendedor_id, turno_id, moneda, precios_con_impuesto, "
            + "subtotal, descuento_total, impuestos, total, a_credito, importe_a_credito, importe_pagado, importe_anticipos, importe_saldo_favor, importe_devuelto, saldo_por_pagar, fecha_local, "
            + "autorizacion_credito_id, unidad_id, unidad_identificador, unidad_descripcion, huella, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @serie, @numero, @folio, @cli, "
            + "@nombre, @estado, @clase, @otipo, @oid, @vendedor, @turno, @moneda, @con, @sub, @desc, @imp, @total, @acred, @cred, @pagado, @ant, @favor, @dev, @saldo, @local, @autcred, @unidad, @uident, "
            + "@udesc, @huella, @en, @vendedor, @dsp, @version)",
            ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@serie", Texto(c, "folioSerie")), ("@numero", c.GetProperty("folioNumero").GetInt64()), ("@folio", Texto(c, "folio")),
            ("@cli", Id(c, "clienteId")), ("@nombre", Texto(c, "clienteNombre")), ("@estado", Texto(c, "estado")), ("@clase", Texto(c, "clase")),
            ("@otipo", tieneOrigen ? Texto(origen, "tipo") : null), ("@oid", tieneOrigen ? Id(origen, "id") : null), ("@vendedor", Id(c, "vendedorId")), ("@turno", IdONulo(c, "turnoId")),
            ("@moneda", Texto(c, "moneda")), ("@con", c.GetProperty("preciosConImpuesto").GetBoolean()), ("@sub", Numero(c, "subtotal")), ("@desc", Numero(c, "descuentoTotal")),
            ("@imp", Numero(c, "impuestos")), ("@total", Numero(c, "total")), ("@acred", c.GetProperty("aCredito").GetBoolean()), ("@cred", Numero(c, "importeACredito")),
            ("@pagado", Numero(c, "importePagado")), ("@ant", Numero(c, "importeAnticipos")), ("@favor", Numero(c, "importeSaldoFavor")), ("@dev", Numero(c, "importeDevuelto")),
            ("@saldo", Numero(c, "saldoPorPagar")), ("@local", DateOnly.ParseExact(Texto(c, "fechaLocal"), "yyyy-MM-dd", CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue)),
            ("@autcred", IdOpcional(c, "autorizacionCreditoId")), ("@unidad", IdOpcional(c, "unidadId")), ("@uident", TextoOpcional(c, "unidadIdentificador")),
            ("@udesc", TextoOpcional(c, "unidadDescripcion")), ("@huella", HuellaSinDato), ("@en", creadoEn), ("@dsp", sobre.DispositivoId), ("@version", c.GetProperty("version").GetInt32()));

        // El número de línea y de impuesto es su posición: el evento las lleva en el orden en que la sucursal las guardó.
        for (var n = 0; n < lineas.Count; n++)
        {
            await LineaAsync(sobre, id, n + 1, lineas[n], creadoEn, ct);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task LineaAsync(SobreDeEvento sobre, Guid documentoId, int numero, JsonElement l, DateTimeOffset creadoEn, CancellationToken ct)
    {
        var id = Id(l, "lineaId");
        var unidad = l.GetProperty("unidad");
        var descuento = l.GetProperty("descuento");
        _ = await sql.EjecutarAsync(
            "INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, categoria_nombre, marca_nombre, "
            + "cantidad, lista_precio_id, precio_lista, precio_aplicado, descuento_tipo, descuento_porcentaje, descuento_monto, base, importe, costo_unitario, surtida_por_origen, almacen_id, origen_linea_id, precio_origen, creado_en) "
            + "VALUES (@id, @e, @s, @d, @n, @c, @tipo, @codigo, @desc, @uc, @un, @cat, @marca, @cant, @lista, @pl, @pa, @dt, @dp, @dm, @base, @imp, @costo, @surtida, @alm, @olinea, @porigen, @en)",
            ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@d", documentoId), ("@n", numero), ("@c", Id(l, "conceptoId")), ("@tipo", Texto(l, "tipo")),
            ("@codigo", Texto(l, "codigo")), ("@desc", Texto(l, "descripcion")), ("@uc", Texto(unidad, "clave")), ("@un", Texto(unidad, "nombre")),
            ("@cat", TextoONulo(l, "categoriaNombre")), ("@marca", TextoONulo(l, "marcaNombre")), ("@cant", Numero(l, "cantidad")), ("@lista", Id(l, "listaPrecioId")),
            ("@pl", Numero(l, "precioLista")), ("@pa", Numero(l, "precioAplicado")), ("@dt", Texto(descuento, "tipo")), ("@dp", Numero(descuento, "porcentaje")), ("@dm", Numero(descuento, "monto")),
            ("@base", Numero(l, "base")), ("@imp", Numero(l, "importe")), ("@costo", l.GetProperty("costoUnitario") is { ValueKind: not JsonValueKind.Null } costo ? costo.GetDecimal() : null),
            ("@surtida", l.GetProperty("surtidaPorOrigen").GetBoolean()), ("@alm", IdONulo(l, "almacenId")), ("@olinea", IdONulo(l, "origenLineaId")), ("@porigen", TextoONulo(l, "origenPrecio")), ("@en", creadoEn));

        var orden = 0;
        foreach (var i in l.GetProperty("impuestos").EnumerateArray())
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_documento_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) VALUES (@id, @e, @l, @n, @clave, @nombre, @tasa, @monto)",
                ct,
                ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@l", id), ("@n", ++orden), ("@clave", Texto(i, "clave")), ("@nombre", Texto(i, "nombre")),
                ("@tasa", Numero(i, "tasa")), ("@monto", Numero(i, "monto")));
        }

        foreach (var a in l.GetProperty("autorizaciones").EnumerateArray())
        {
            var accion = Texto(a, "accion");
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_documento_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada) VALUES (@id, @e, @l, @accion, @x, @aut, @quien, @h)",
                ct,
                ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@l", id), ("@accion", accion), ("@x", ExcepcionDe(accion)), ("@aut", Id(a, "autorizacionId")),
                ("@quien", Id(a, "autorizadorId")), ("@h", a.GetProperty("heredada").GetBoolean()));
        }
    }

    // ---- desde las filas del evento (IT-835) ----

    private static JsonElement[] De(JsonElement filas, string tabla) =>
        filas.TryGetProperty(tabla, out var lista) && lista.ValueKind == JsonValueKind.Array ? [.. lista.EnumerateArray()] : [];

    /// <summary>Inserta la fila tal como vino: la empresa y la sucursal son las del sobre (BR-CORE-001), el resto, copia.</summary>
    private async Task InsertarAsync(SobreDeEvento sobre, string tabla, JsonElement fila, CancellationToken ct)
    {
        var t = TablasDeVentasReplicadas.PorNombre[tabla];
        var columnas = t.Columnas.Select(c => c.Nombre).ToList();
        var parametros = t.Columnas.Select((c, i) => ($"@p{i}", c.Nombre == "sucursal_id" ? sobre.SucursalId : TablasDeVentasReplicadas.Valor(c, fila))).ToList();
        _ = await sql.EjecutarAsync(
            $"INSERT INTO {tabla} (empresa_id, {string.Join(", ", columnas)}) VALUES (@e, {string.Join(", ", parametros.Select(p => p.Item1))})",
            ct, [("@e", sobre.EmpresaId), .. parametros.Select(p => (p.Item1, (object?)p.Item2))]);
    }

    private async Task<ResultadoDeAplicacion> DesdeFilasAsync(SobreDeEvento sobre, JsonElement c, JsonElement filas, CancellationToken ct)
    {
        var id = Id(c, "documentoId");
        var documentos = De(filas, TablasDeVentasReplicadas.Documento);
        if (documentos.Length != 1 || Id(documentos[0], "id") != id)
        {
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} no trae la fila de su documento.");
        }

        var fila = documentos[0];
        var escrito = await DocumentoAsync(id, bloquear: sobre.Tipo != EventosDeVentas.DocumentoConfirmado, ct);
        if (sobre.Tipo == EventosDeVentas.DocumentoConfirmado)
        {
            if (escrito is { } ya)
            {
                return Propia((ya.Empresa, ya.Sucursal), sobre) ? ResultadoDeAplicacion.Aplicado : Ajena(Documento, id);
            }

            var lineas = De(filas, TablasDeVentasReplicadas.Linea);
            var ids = lineas.Select(l => Id(l, "concepto_id")).Distinct().ToList();
            var conocidos = await conceptos.ObtenerVariosAsync(sobre.EmpresaId, ids, ct);
            if (ids.FirstOrDefault(i => !conocidos.ContainsKey(i)) is var falta && falta != Guid.Empty)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("cat.concepto", falta));
            }

            await InsertarAsync(sobre, TablasDeVentasReplicadas.Documento, fila, ct);
            foreach (var tabla in new[] { TablasDeVentasReplicadas.Linea, TablasDeVentasReplicadas.Impuesto, TablasDeVentasReplicadas.Autorizacion })
            {
                foreach (var f in De(filas, tabla))
                {
                    await InsertarAsync(sobre, tabla, f, ct);
                }
            }

            return ResultadoDeAplicacion.Aplicado;
        }

        if (escrito is not { } documento)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Documento, id));
        }

        if (!Propia((documento.Empresa, documento.Sucursal), sobre))
        {
            return Ajena(Documento, id);
        }

        foreach (var (tabla, tipo, quien) in new[] { (TablasDeVentasReplicadas.PagoAplicado, "ven.pago_aplicado", "id"), (TablasDeVentasReplicadas.Cancelacion, "ven.cancelacion", "id") })
        {
            foreach (var f in De(filas, tabla))
            {
                var propio = Id(f, quien);
                var previa = await sql.ListarAsync($"SELECT empresa_id, sucursal_id FROM {tabla} WHERE id = @p", l => (l.GetGuid(0), l.GetGuid(1)), ct, ("@p", propio));
                if (previa.Count > 0)
                {
                    if (!Propia(previa[0], sobre))
                    {
                        return Ajena(tipo, propio);
                    }

                    continue;
                }

                if (tabla == TablasDeVentasReplicadas.Cancelacion && await MotivoAjenoAsync(sobre, Id(f, "motivo_id"), ct) is { } ajeno)
                {
                    return ajeno;
                }

                await InsertarAsync(sobre, tabla, f, ct);
            }
        }

        if (fila.GetProperty("version").GetInt32() > documento.Version)
        {
            var d = TablasDeVentasReplicadas.PorNombre[TablasDeVentasReplicadas.Documento];
            string[] copiadas =
                ["estado", "a_credito", "importe_a_credito", "importe_pagado", "importe_anticipos", "importe_saldo_favor", "importe_devuelto", "saldo_por_pagar", "autorizacion_credito_id", "observaciones",
                    "huella", "actualizado_en", "actualizado_por", "version"];
            _ = await sql.EjecutarAsync(
                $"UPDATE ven_documento SET {string.Join(", ", copiadas.Select((n, i) => $"{n} = @c{i}"))} WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                ct, [("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), .. copiadas.Select((n, i) => ($"@c{i}", TablasDeVentasReplicadas.Valor(d.Col(n), fila)))]);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    // ---- saldos y cancelación ----

    /// <summary><c>saldo_actualizado</c> y <c>pagado</c>: el rastro del pago (un hecho que solo se agrega) y los saldos del documento, si el evento es más nuevo.</summary>
    private async Task<ResultadoDeAplicacion> SaldoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "documentoId");
        if (await DocumentoAsync(id, bloquear: true, ct) is not { } documento)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Documento, id));
        }

        if (!Propia((documento.Empresa, documento.Sucursal), sobre))
        {
            return Ajena(Documento, id);
        }

        // «anticipo» se anota en ven_anticipo_aplicacion, que llega con ven.anticipo.*; las otras causas, en ven_documento_pago_aplicado.
        var causa = c.GetProperty("causa");
        if (causa.ValueKind != JsonValueKind.Null && Texto(causa, "tipo") is "pago" or "reembolso" or "saldoFavor")
        {
            var pago = Id(causa, "id");
            var previo = await sql.ListarAsync(
                "SELECT empresa_id, sucursal_id FROM ven_documento_pago_aplicado WHERE id = @p", l => (l.GetGuid(0), l.GetGuid(1)), ct, ("@p", pago));
            if (previo.Count == 0)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_documento_pago_aplicado (id, empresa_id, sucursal_id, documento_id, tipo, importe, saldo_resultante, pagado_resultante, creado_en, creado_por, dispositivo_id) "
                    + "VALUES (@p, @e, @s, @d, @tipo, @i, @saldo, @pagado, @en, @u, @dsp)",
                    ct,
                    ("@p", pago), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@d", id), ("@tipo", Texto(causa, "tipo")), ("@i", Numero(causa, "importe")),
                    ("@saldo", Numero(c, "saldoPorPagar")), ("@pagado", Numero(c, "importePagado")), ("@en", Utiles.Truncar(sobre.Ocurrio)), ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId));
            }
            else if (!Propia(previo[0], sobre))
            {
                return Ajena("ven.pago_aplicado", pago);
            }
        }

        if (c.GetProperty("version").GetInt32() > documento.Version)
        {
            await ActualizarAsync(sobre, c, id, ct);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task<ResultadoDeAplicacion> CanceladoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "documentoId");
        if (await DocumentoAsync(id, bloquear: true, ct) is not { } documento)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Documento, id));
        }

        if (!Propia((documento.Empresa, documento.Sucursal), sobre))
        {
            return Ajena(Documento, id);
        }

        var cancelacionId = Id(c, "cancelacionId");
        var motivo = Id(c, "motivoId");
        if (await MotivoAjenoAsync(sobre, motivo, ct) is { } ajeno)
        {
            return ajeno;
        }

        var previa = await sql.ListarAsync("SELECT empresa_id, sucursal_id FROM ven_cancelacion WHERE id = @c", l => (l.GetGuid(0), l.GetGuid(1)), ct, ("@c", cancelacionId));
        if (previa.Count == 0)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_cancelacion (id, empresa_id, sucursal_id, documento_id, motivo_id, autorizacion_id, importe, importe_reembolsado, saldo_favor_generado, observaciones, creado_en, creado_por, "
                + "dispositivo_id) VALUES (@c, @e, @s, @d, @m, @a, @i, @rem, @sf, @obs, @en, @u, @dsp)",
                ct,
                ("@c", cancelacionId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@d", id), ("@m", motivo), ("@a", IdONulo(c, "autorizacionId")), ("@i", Numero(c, "total")),
                ("@rem", Numero(c, "importeReembolsado")), ("@sf", Numero(c, "saldoFavorGenerado")), ("@obs", TextoOpcional(c, "observaciones")), ("@en", Momento(c, "creadoEn")), ("@u", sobre.UsuarioId),
                ("@dsp", sobre.DispositivoId));
        }
        else if (!Propia(previa[0], sobre))
        {
            return Ajena("ven.cancelacion", cancelacionId);
        }

        if (c.GetProperty("version").GetInt32() > documento.Version)
        {
            await ActualizarAsync(sobre, c, id, ct);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>
    /// El estado y los saldos tal como vienen. <c>a_credito</c> es, por definición del diccionario §8, que el importe a crédito sea mayor que cero. <c>autorizacionCreditoId</c> (opcional, solo
    /// en <c>pagado</c>) reemplaza la guardada si viene; si no, se conserva.
    /// </summary>
    private async Task ActualizarAsync(SobreDeEvento sobre, JsonElement c, Guid documentoId, CancellationToken ct)
    {
        var credito = Numero(c, "importeACredito");
        _ = await sql.EjecutarAsync(
            "UPDATE ven_documento SET estado = @estado, a_credito = @acred, importe_a_credito = @cred, importe_pagado = @pagado, importe_anticipos = @ant, importe_saldo_favor = @favor, "
            + "importe_devuelto = @dev, saldo_por_pagar = @saldo, autorizacion_credito_id = COALESCE(@autcred, autorizacion_credito_id), actualizado_en = @en, actualizado_por = @u, version = @version "
            + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct,
            ("@autcred", IdOpcional(c, "autorizacionCreditoId")),
            ("@estado", Texto(c, "estado")), ("@acred", credito > 0), ("@cred", credito), ("@pagado", Numero(c, "importePagado")), ("@ant", Numero(c, "importeAnticipos")),
            ("@favor", Numero(c, "importeSaldoFavor")), ("@dev", Numero(c, "importeDevuelto")), ("@saldo", Numero(c, "saldoPorPagar")), ("@en", Utiles.Truncar(sobre.Ocurrio)), ("@u", sobre.UsuarioId),
            ("@version", c.GetProperty("version").GetInt32()), ("@id", documentoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
    }

    /// <summary>§8.3 punto 6: el motivo debe ser de la empresa (o de todas). CORE responde nulo si no está o es de otra empresa; en el central los motivos son suyos, así que no se espera.</summary>
    private async Task<ResultadoDeAplicacion?> MotivoAjenoAsync(SobreDeEvento sobre, Guid motivo, CancellationToken ct) =>
        await motivos.DescripcionAsync(sobre.EmpresaId, motivo, ct) is null ? Ajena("core.motivo", motivo) : null;

    // ---- devolución ----

    /// <summary>
    /// <c>ven.devolucion.registrada</c> (SPEC-VEN-003 §5.1; IT-551): la devolución, sus líneas e impuestos, lo devuelto de cada línea vendida y los saldos del documento. La devolución y sus
    /// líneas solo se insertan si no están; <c>cantidad_devuelta</c> es el acumulado que dice el evento y nunca baja (se toma el mayor), así que llegar tarde o repetir no la cambia; el
    /// documento solo avanza de versión.
    /// </summary>
    private async Task<ResultadoDeAplicacion> DevolucionAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "documentoId");
        if (await DocumentoAsync(id, bloquear: true, ct) is not { } documento)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Documento, id));
        }

        if (!Propia((documento.Empresa, documento.Sucursal), sobre))
        {
            return Ajena(Documento, id);
        }

        var motivo = Id(c, "motivoId");
        if (await MotivoAjenoAsync(sobre, motivo, ct) is { } ajeno)
        {
            return ajeno;
        }

        var devolucionId = Id(c, "devolucionId");
        var previa = await sql.ListarAsync("SELECT empresa_id, sucursal_id FROM ven_devolucion WHERE id = @d", l => (l.GetGuid(0), l.GetGuid(1)), ct, ("@d", devolucionId));
        if (previa.Count > 0 && !Propia(previa[0], sobre))
        {
            return Ajena("ven.devolucion", devolucionId);
        }

        // Las líneas vendidas: del documento y de esta sucursal. Se leen antes de escribir para no dejar nada a medias.
        var lineas = c.GetProperty("lineas").EnumerateArray().ToList();
        var numeros = new Dictionary<Guid, int>();
        foreach (var l in lineas)
        {
            var lineaId = Id(l, "lineaId");
            var filas = await sql.ListarAsync(
                "SELECT documento_id, empresa_id, sucursal_id, numero FROM ven_documento_linea WHERE id = @l", r => (r.GetGuid(0), r.GetGuid(1), r.GetGuid(2), r.GetInt32(3)), ct, ("@l", lineaId));
            if (filas.Count == 0)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("ven.documento_linea", lineaId));
            }

            if (filas[0].Item1 != id || !Propia((filas[0].Item2, filas[0].Item3), sobre))
            {
                return Ajena("ven.documento_linea", lineaId);
            }

            numeros[lineaId] = filas[0].Item4;
        }

        var creadoEn = Momento(c, "creadoEn");
        if (previa.Count == 0)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_saldo_pendiente, importe_credito, importe_caja, "
                + "importe_saldo_favor_aplicado, importe_anticipos, importe_reembolsado, importe_saldo_favor, saldo_favor_id, autorizacion_id, autorizacion_plazo_id, observaciones, creado_en, creado_por, "
                + "dispositivo_id) VALUES (@id, @e, @s, @d, @serie, @numero, @folio, @res, @m, @imp, @pend, @cred, @caja, @sfa, @ant, @rem, @sf, @sfid, @a1, @a2, @obs, @en, @u, @dsp)",
                ct,
                ("@id", devolucionId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@d", id), ("@serie", Texto(c, "folioSerie")), ("@numero", c.GetProperty("folioNumero").GetInt64()),
                ("@folio", Texto(c, "folio")), ("@res", Texto(c, "resolucion")), ("@m", motivo), ("@imp", Numero(c, "importeDevolucion")), ("@pend", Numero(c, "aSaldoPendiente")),
                ("@cred", Numero(c, "aCredito")), ("@caja", Numero(c, "aResolver")), ("@sfa", Numero(c, "aSaldoFavorAplicado")), ("@ant", Numero(c, "aAnticipos")),
                ("@rem", Numero(c, "importeReembolsado")), ("@sf", Numero(c, "aSaldoFavor")), ("@sfid", IdOpcional(c, "saldoFavorId")), ("@a1", IdONulo(c, "autorizacionId")),
                ("@a2", IdONulo(c, "autorizacionPlazoId")), ("@obs", TextoOpcional(c, "observaciones")), ("@en", creadoEn), ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId));

            foreach (var l in lineas)
            {
                var lineaId = Id(l, "lineaId");
                var filaId = Id(l, "devolucionLineaId");
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, documento_id, linea_id, numero, concepto_id, cantidad, importe, base, destino, almacen_id, costo_unitario, "
                    + "movimiento_id, creado_en) VALUES (@id, @e, @s, @dev, @d, @l, @n, @c, @q, @imp, @base, @dest, @alm, @costo, @mov, @en)",
                    ct,
                    ("@id", filaId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@dev", devolucionId), ("@d", id), ("@l", lineaId), ("@n", numeros[lineaId]), ("@c", Id(l, "conceptoId")),
                    ("@q", Numero(l, "cantidad")), ("@imp", Numero(l, "importe")), ("@base", Numero(l, "base")), ("@dest", Texto(l, "destino")), ("@alm", IdONulo(l, "almacenId")),
                    ("@costo", l.GetProperty("costoUnitario") is { ValueKind: not JsonValueKind.Null } costo ? costo.GetDecimal() : null), ("@mov", IdONulo(l, "movimientoId")), ("@en", creadoEn));

                // El número de impuesto es su posición, como en la sucursal.
                var orden = 0;
                foreach (var i in l.GetProperty("impuestos").EnumerateArray())
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO ven_devolucion_linea_impuesto (id, empresa_id, devolucion_linea_id, numero, clave, nombre, tasa, monto) VALUES (@id, @e, @dl, @n, @clave, @nombre, @tasa, @monto)",
                        ct,
                        ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@dl", filaId), ("@n", ++orden), ("@clave", Texto(i, "clave")), ("@nombre", Texto(i, "nombre")),
                        ("@tasa", Numero(i, "tasa")), ("@monto", Numero(i, "monto")));
                }
            }
        }

        foreach (var l in lineas)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE ven_documento_linea SET cantidad_devuelta = GREATEST(cantidad_devuelta, @q) WHERE id = @l AND documento_id = @d AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@q", Numero(l, "cantidadDevuelta")), ("@l", Id(l, "lineaId")), ("@d", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        }

        var saldos = c.GetProperty("documento");
        if (saldos.GetProperty("version").GetInt32() > documento.Version)
        {
            await ActualizarAsync(sobre, saldos, id, ct);
        }

        return ResultadoDeAplicacion.Aplicado;
    }
}

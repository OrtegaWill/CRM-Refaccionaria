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
/// Escribe en el central lo que dicen los eventos <c>ven.cotizacion.*</c> (SPEC-SYN-002 §7.3 y §13.2; SPEC-VEN-002 §5.1, «Eventos publicados»; IT-558). Copia, no recalcula; corre en la
/// transacción que abre SYN. Repetir no cambia nada: el estado y el encabezado solo avanzan de versión y lo convertido (un acumulado) solo crece.
/// <para><b>Lo que no viaja</b> queda nulo: <c>precio_manual</c> y <c>descuento_regla_id</c> (no son columnas de copia del diccionario §9). <c>huella</c> va en ceros.</para>
/// </summary>
public sealed class AplicadorDeCotizaciones(ComandosSql sql, IConceptos conceptos, IGeneradorIdentificador identificadores) : IAplicadorDeEvento
{
    private const string Cotizacion = "ven.cotizacion";

    private static readonly string HuellaSinDato = new('0', 64);

    public IReadOnlyList<string> Tipos { get; } =
    [
        EventosDeVentas.CotizacionCreada, EventosDeVentas.CotizacionActualizada, EventosDeVentas.CotizacionConvertida, EventosDeVentas.CotizacionVencida, EventosDeVentas.CotizacionPerdida,
    ];

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeVentas.VersionDeEvento];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            return [new ReferenciaDeEvento(Cotizacion, JsonElement.Parse(sobre.Datos).GetProperty("cotizacionId").GetGuid())];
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
            var id = raiz.GetProperty("cotizacionId").GetGuid();
            var crear = sobre.Tipo == EventosDeVentas.CotizacionCreada;
            var guardada = await CotizacionAsync(id, bloquear: !crear, cancelacion);
            if (guardada is { } g && (g.Empresa != sobre.EmpresaId || g.Sucursal != sobre.SucursalId))
            {
                return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Cotizacion, id));
            }

            if (crear)
            {
                // Creada es la primera versión: lo guardado ya es esa o una posterior.
                return guardada is null ? await CreadaAsync(sobre, raiz, id, cancelacion) : ResultadoDeAplicacion.Aplicado;
            }

            if (guardada is not { } actual)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Cotizacion, id));
            }

            var nueva = raiz.GetProperty("version").GetInt32() > actual.Version;
            return sobre.Tipo switch
            {
                EventosDeVentas.CotizacionConvertida => await ConvertidaAsync(sobre, raiz, id, nueva, cancelacion),
                _ when !nueva => ResultadoDeAplicacion.Aplicado,
                EventosDeVentas.CotizacionActualizada => await ActualizadaAsync(sobre, raiz, id, cancelacion),
                EventosDeVentas.CotizacionVencida => await VencidaAsync(sobre, raiz, id, cancelacion),
                _ => await PerdidaAsync(sobre, raiz, id, cancelacion),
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

    private static string Texto(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetString()!;

    private static decimal Numero(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetDecimal();

    private static DateTime Dia(JsonElement e, string propiedad) => DateOnly.ParseExact(Texto(e, propiedad), "yyyy-MM-dd", CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue);

    /// <summary>De quién es la cotización y en qué versión va; nulo si no está. Mira todas las empresas a propósito: un identificador ajeno no se toca.</summary>
    private async Task<(Guid Empresa, Guid Sucursal, int Version)?> CotizacionAsync(Guid id, bool bloquear, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT empresa_id, sucursal_id, version FROM ven_cotizacion WHERE id = @id" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => (l.GetGuid(0), l.GetGuid(1), l.GetInt32(2)), ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }

    /// <summary>El primer concepto de las líneas que el central aún no tiene (SPEC-SYN-002 §8.3 (6)).</summary>
    private async Task<ReferenciaDeEvento?> ConceptoQueFaltaAsync(Guid empresa, List<JsonElement> lineas, CancellationToken ct)
    {
        var ids = lineas.Select(l => l.GetProperty("conceptoId").GetGuid()).Distinct().ToList();
        var conocidos = await conceptos.ObtenerVariosAsync(empresa, ids, ct);
        var falta = ids.FirstOrDefault(i => !conocidos.ContainsKey(i));
        return falta == Guid.Empty ? null : new ReferenciaDeEvento("cat.concepto", falta);
    }

    /// <summary>Las columnas del encabezado que viajan en <c>creada</c> y en <c>actualizada</c>.</summary>
    private static (string, object?)[] Encabezado(SobreDeEvento sobre, JsonElement c, Guid id)
    {
        var contexto = c.TryGetProperty("contextoDeBusqueda", out var v) && v.ValueKind != JsonValueKind.Null ? v : (JsonElement?)null;
        return
        [
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@cli", c.GetProperty("clienteId").GetGuid()), ("@nombre", Texto(c, "clienteNombre")),
            ("@unidad", c.GetProperty("unidadId") is { ValueKind: not JsonValueKind.Null } u ? u.GetGuid() : null), ("@estado", Texto(c, "estado")), ("@vig", Dia(c, "vigenteHasta")),
            ("@moneda", Texto(c, "moneda")), ("@con", c.GetProperty("preciosConImpuesto").GetBoolean()), ("@sub", Numero(c, "subtotal")), ("@desc", Numero(c, "descuentoTotal")),
            ("@imp", Numero(c, "impuestos")), ("@total", Numero(c, "total")), ("@obs", c.GetProperty("observaciones").GetString()),
            ("@ctipo", contexto is { } t ? Texto(t, "tipo") : null), ("@cid", contexto is { } i ? i.GetProperty("id").GetGuid() : null), ("@ctexto", contexto is { } x ? Texto(x, "texto") : null),
            ("@version", c.GetProperty("version").GetInt32()),
        ];
    }

    private async Task<ResultadoDeAplicacion> CreadaAsync(SobreDeEvento sobre, JsonElement c, Guid id, CancellationToken ct)
    {
        var lineas = c.GetProperty("lineas").EnumerateArray().ToList();
        if (await ConceptoQueFaltaAsync(sobre.EmpresaId, lineas, ct) is { } falta)
        {
            return ResultadoDeAplicacion.Falta(falta);
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, unidad_id, estado, vigente_hasta, moneda, precios_con_impuesto, "
            + "subtotal, descuento_total, impuestos, total, observaciones, contexto_tipo, contexto_id, contexto_texto, huella, creado_en, creado_por, dispositivo_id, version) "
            + "VALUES (@id, @e, @s, @serie, @numero, @folio, @cli, @nombre, @unidad, @estado, @vig, @moneda, @con, @sub, @desc, @imp, @total, @obs, @ctipo, @cid, @ctexto, @huella, @en, @u, @dsp, @version)",
            ct,
            [
                .. Encabezado(sobre, c, id), ("@serie", Texto(c, "folioSerie")), ("@numero", c.GetProperty("folioNumero").GetInt64()), ("@folio", Texto(c, "folio")), ("@huella", HuellaSinDato),
                ("@en", Utiles.Truncar(c.GetProperty("creadoEn").GetDateTimeOffset().ToUniversalTime())), ("@u", c.GetProperty("creadaPor").GetGuid()), ("@dsp", sobre.DispositivoId),
            ]);
        await LineasAsync(sobre, id, lineas, ct);
        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>El conjunto de líneas es completo: sustituye al anterior (SPEC-VEN-002 §5.1).</summary>
    private async Task<ResultadoDeAplicacion> ActualizadaAsync(SobreDeEvento sobre, JsonElement c, Guid id, CancellationToken ct)
    {
        var lineas = c.GetProperty("lineas").EnumerateArray().ToList();
        if (await ConceptoQueFaltaAsync(sobre.EmpresaId, lineas, ct) is { } falta)
        {
            return ResultadoDeAplicacion.Falta(falta);
        }

        (string, object?)[] k = [("@k", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId)];
        const string Hijas = "(SELECT id FROM ven_cotizacion_linea WHERE cotizacion_id = @k AND empresa_id = @e AND sucursal_id = @s)";
        _ = await sql.EjecutarAsync($"DELETE FROM ven_cotizacion_linea_autorizacion WHERE empresa_id = @e AND linea_id IN {Hijas}", ct, k);
        _ = await sql.EjecutarAsync($"DELETE FROM ven_cotizacion_linea_impuesto WHERE empresa_id = @e AND linea_id IN {Hijas}", ct, k);
        _ = await sql.EjecutarAsync("DELETE FROM ven_cotizacion_linea WHERE cotizacion_id = @k AND empresa_id = @e AND sucursal_id = @s", ct, k);
        _ = await sql.EjecutarAsync(
            "UPDATE ven_cotizacion SET cliente_id = @cli, cliente_nombre = @nombre, unidad_id = @unidad, estado = @estado, vigente_hasta = @vig, moneda = @moneda, precios_con_impuesto = @con, subtotal = @sub, "
            + "descuento_total = @desc, impuestos = @imp, total = @total, observaciones = @obs, contexto_tipo = @ctipo, contexto_id = @cid, contexto_texto = @ctexto, actualizado_en = @en, "
            + "actualizado_por = @u, version = @version WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct,
            [.. Encabezado(sobre, c, id), ("@en", Utiles.Truncar(sobre.Ocurrio)), ("@u", sobre.UsuarioId)]);
        await LineasAsync(sobre, id, lineas, ct);
        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task LineasAsync(SobreDeEvento sobre, Guid cotizacionId, List<JsonElement> lineas, CancellationToken ct)
    {
        // El número de línea y de impuesto es su posición: el evento las lleva en el orden en que la sucursal las guardó.
        for (var n = 0; n < lineas.Count; n++)
        {
            var l = lineas[n];
            var id = l.GetProperty("lineaId").GetGuid();
            var unidad = l.GetProperty("unidad");
            var descuento = l.GetProperty("descuento");
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_cotizacion_linea (id, empresa_id, sucursal_id, cotizacion_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, "
                + "cantidad_convertida, lista_precio_id, precio_lista, precio_aplicado, descuento_tipo, descuento_porcentaje, descuento_monto, base, importe) "
                + "VALUES (@id, @e, @s, @k, @n, @c, @tipo, @codigo, @desc, @uc, @un, @cant, @conv, @lista, @pl, @pa, @dt, @dp, @dm, @base, @imp)",
                ct,
                ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@k", cotizacionId), ("@n", n + 1), ("@c", l.GetProperty("conceptoId").GetGuid()), ("@tipo", Texto(l, "tipo")),
                ("@codigo", Texto(l, "codigo")), ("@desc", Texto(l, "descripcion")), ("@uc", Texto(unidad, "clave")), ("@un", Texto(unidad, "nombre")), ("@cant", Numero(l, "cantidad")),
                ("@conv", Numero(l, "cantidadConvertida")), ("@lista", l.GetProperty("listaPrecioId").GetGuid()), ("@pl", Numero(l, "precioLista")), ("@pa", Numero(l, "precioAplicado")),
                ("@dt", Texto(descuento, "tipo")), ("@dp", Numero(descuento, "porcentaje")), ("@dm", Numero(descuento, "monto")), ("@base", Numero(l, "base")), ("@imp", Numero(l, "importe")));

            var orden = 0;
            foreach (var i in l.GetProperty("impuestos").EnumerateArray())
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_cotizacion_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) VALUES (@id, @e, @l, @n, @clave, @nombre, @tasa, @monto)",
                    ct,
                    ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@l", id), ("@n", ++orden), ("@clave", Texto(i, "clave")), ("@nombre", Texto(i, "nombre")),
                    ("@tasa", Numero(i, "tasa")), ("@monto", Numero(i, "monto")));
            }

            foreach (var a in l.GetProperty("autorizaciones").EnumerateArray())
            {
                var accion = Texto(a, "accion");
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_cotizacion_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id) VALUES (@id, @e, @l, @accion, @x, @aut, @quien)",
                    ct,
                    ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@l", id), ("@accion", accion), ("@x", ExcepcionDe(accion)), ("@aut", a.GetProperty("autorizacionId").GetGuid()),
                    ("@quien", a.GetProperty("autorizadorId").GetGuid()));
            }
        }
    }

    private static string ExcepcionDe(string accion) => accion switch
    {
        PermisosDeVentas.DescuentoAutorizar => "descuento",
        PermisosDeVentas.PrecioAutorizar => "precio",
        PermisosDeVentas.MargenAutorizar => "margen",
        _ => throw new FormatException("Acción de autorización desconocida."),
    };

    /// <summary>Lo convertido es el acumulado y nunca baja: se toma el mayor. El estado y la versión solo si el evento es más nuevo.</summary>
    private async Task<ResultadoDeAplicacion> ConvertidaAsync(SobreDeEvento sobre, JsonElement c, Guid id, bool nueva, CancellationToken ct)
    {
        foreach (var l in c.GetProperty("lineas").EnumerateArray())
        {
            var linea = l.GetProperty("cotizacionLineaId").GetGuid();
            (string, object?)[] p = [("@l", linea), ("@k", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId)];
            if (await sql.ContarAsync("SELECT COUNT(*) FROM ven_cotizacion_linea WHERE id = @l AND cotizacion_id = @k AND empresa_id = @e AND sucursal_id = @s", ct, p) == 0)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("ven.cotizacion_linea", linea));
            }

            _ = await sql.EjecutarAsync(
                "UPDATE ven_cotizacion_linea SET cantidad_convertida = GREATEST(cantidad_convertida, @c) WHERE id = @l AND cotizacion_id = @k AND empresa_id = @e AND sucursal_id = @s",
                ct, [.. p, ("@c", Numero(l, "cantidadConvertida"))]);
        }

        if (nueva)
        {
            _ = await EstadoAsync(sobre, c, id, string.Empty, [], ct);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task<ResultadoDeAplicacion> VencidaAsync(SobreDeEvento sobre, JsonElement c, Guid id, CancellationToken ct) =>
        await EstadoAsync(sobre, c, id, "vigente_hasta = @vig, ", [("@vig", Dia(c, "vigenteHasta"))], ct);

    private async Task<ResultadoDeAplicacion> PerdidaAsync(SobreDeEvento sobre, JsonElement c, Guid id, CancellationToken ct) =>
        await EstadoAsync(
            sobre, c, id, "perdida_motivo_id = @m, perdida_comentario = @c, ",
            [("@m", c.GetProperty("motivoId").GetGuid()), ("@c", c.GetProperty("comentario").GetString())], ct);

    private async Task<ResultadoDeAplicacion> EstadoAsync(SobreDeEvento sobre, JsonElement c, Guid id, string columnas, (string, object?)[] parametros, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            $"UPDATE ven_cotizacion SET {columnas}estado = @estado, actualizado_en = @en, actualizado_por = @u, version = @version WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct,
            [
                .. parametros, ("@estado", Texto(c, "estado")), ("@en", Utiles.Truncar(sobre.Ocurrio)), ("@u", sobre.UsuarioId), ("@version", c.GetProperty("version").GetInt32()),
                ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId),
            ]);
        return ResultadoDeAplicacion.Aplicado;
    }
}

/// <summary>
/// Escribe en el central <c>ven.anticipo.aplicado</c> y <c>.regresado</c> (SPEC-VEN-003 §5.1, «Eventos publicados»; IT-558): la fila del movimiento y la versión del anticipo. No toca el
/// documento (sus saldos llegan en <c>ven.documento.*</c>) ni calcula el saldo del anticipo. El <c>origen</c> de una reversa no viaja y queda nulo.
/// <para><b>Sin aplicar, porque al cuerpo le falta un dato:</b> <c>ven.anticipo.recibido</c> (<c>clienteNombre</c>, obligatorio en <c>ven_anticipo</c>) y <c>.devuelto</c>
/// (<c>importeReembolsado</c>: sin él, dinero devuelto por caja quedaría en cero). Mientras no llegue el anticipo, estos dos tipos esperan.</para>
/// </summary>
public sealed class AplicadorDeAnticipos(ComandosSql sql) : IAplicadorDeEvento
{
    private const string Anticipo = "ven.anticipo";
    private const string Aplicacion = "ven.anticipo_aplicacion";
    private const string Documento = "ven.documento";

    public IReadOnlyList<string> Tipos { get; } = [EventosDeVentas.AnticipoAplicado, EventosDeVentas.AnticipoRegresado];

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeVentas.VersionDeEvento];

    /// <summary>El anticipo y el documento: el evento toca a los dos.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            var raiz = JsonElement.Parse(sobre.Datos);
            return
            [
                new ReferenciaDeEvento(Anticipo, raiz.GetProperty("anticipoId").GetGuid()),
                new ReferenciaDeEvento(Documento, raiz.GetProperty("aplicacion").GetProperty("documentoId").GetGuid()),
            ];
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
            var c = JsonElement.Parse(sobre.Datos);
            var id = c.GetProperty("anticipoId").GetGuid();
            var m = c.GetProperty("aplicacion");
            var movimiento = m.GetProperty("aplicacionId").GetGuid();
            var documento = m.GetProperty("documentoId").GetGuid();
            Guid? compensa = m.GetProperty("compensaAId") is { ValueKind: not JsonValueKind.Null } v ? v.GetGuid() : null;

            var anticipo = await DuenoAsync("SELECT empresa_id, sucursal_id FROM ven_anticipo WHERE id = @id FOR UPDATE", id, cancelacion);
            if (anticipo is null)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Anticipo, id));
            }

            if (!Propia(anticipo.Value, sobre))
            {
                return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Anticipo, id));
            }

            var delDocumento = await DuenoAsync("SELECT empresa_id, sucursal_id FROM ven_documento WHERE id = @id", documento, cancelacion);
            if (delDocumento is null)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Documento, documento));
            }

            if (!Propia(delDocumento.Value, sobre))
            {
                return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Documento, documento));
            }

            const string PorId = "SELECT empresa_id, sucursal_id FROM ven_anticipo_aplicacion WHERE id = @id";
            if (compensa is { } original && await DuenoAsync(PorId, original, cancelacion) is null)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Aplicacion, original));
            }

            var previa = await DuenoAsync(PorId, movimiento, cancelacion);
            if (previa is null)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_anticipo_aplicacion (id, empresa_id, sucursal_id, anticipo_id, tipo, documento_id, importe, compensa_a_id, creado_en, creado_por, dispositivo_id) "
                    + "VALUES (@id, @e, @s, @a, @tipo, @d, @imp, @c, @en, @u, @dsp)",
                    cancelacion,
                    ("@id", movimiento), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@a", id), ("@tipo", m.GetProperty("tipo").GetString()), ("@d", documento),
                    ("@imp", m.GetProperty("importe").GetDecimal()), ("@c", compensa), ("@en", Utiles.Truncar(m.GetProperty("creadoEn").GetDateTimeOffset().ToUniversalTime())),
                    ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId));
            }
            else if (!Propia(previa.Value, sobre))
            {
                return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Aplicacion, movimiento));
            }

            _ = await sql.EjecutarAsync(
                "UPDATE ven_anticipo SET actualizado_en = @en, actualizado_por = @u, version = @version WHERE id = @a AND empresa_id = @e AND sucursal_id = @s AND version < @version",
                cancelacion,
                ("@en", Utiles.Truncar(sobre.Ocurrio)), ("@u", sobre.UsuarioId), ("@version", c.GetProperty("version").GetInt32()), ("@a", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
            return ResultadoDeAplicacion.Aplicado;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            return ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal)
                ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("ven.referencia", sobre.Id))
                : ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private static bool Propia((Guid Empresa, Guid Sucursal) dueno, SobreDeEvento sobre) => dueno.Empresa == sobre.EmpresaId && dueno.Sucursal == sobre.SucursalId;

    /// <summary>De quién es la fila; nulo si no está. Mira todas las empresas a propósito: un identificador ajeno no se toca.</summary>
    private async Task<(Guid Empresa, Guid Sucursal)?> DuenoAsync(string consulta, Guid id, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(consulta, l => (l.GetGuid(0), l.GetGuid(1)), ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }
}

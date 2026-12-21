using System.Globalization;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Documento de venta por cuenta de otro módulo (SPEC-VEN-003 §5.1, «Documento por cuenta de otro módulo»; SPEC-TAL-004 §5.2, T1 y T2; BR-VEN-011, BR-TAL-012; IT-086, K10).
/// <b>Nunca abre ni cierra una transacción:</b> participa de la del módulo de origen. Sin nada de taller: el origen (<c>tipo</c>, <c>id</c>) es opaco.
/// <para>Orden: 1) forma; 2) el documento vigente del mismo origen y clase (<c>FOR UPDATE</c>): con la misma huella responde el existente (<c>YaExistia</c>), con otra 422
/// <c>ven.documento_por_origen.con_datos_distintos</c>; 3) cálculo con el mismo <see cref="CalcularPrecios.PrepararAsync"/> de la venta (firme o precio convenido, sin excepciones: VEN no emite 428)
/// y <c>totalEsperado</c>; 4) faltantes de las líneas que sí mueven inventario; 5) INV, solo las líneas con existencias que no son surtidas por origen; 6) folio, documento, líneas (con el costo
/// que manda el origen en las surtidas), bitácora y <c>ven.documento.confirmado</c>; 7) anticipos, uno por uno con <see cref="Anticipos.AplicarAsync(Guid, Guid, Guid, decimal, CancellationToken)"/>
/// (sus mismas validaciones y eventos; el documento ya está bloqueado por su inserción).</para>
/// <para>Dos creaciones a la vez del mismo origen y clase: la llave <c>uq_ven_documento_origen_vigente</c> (ven/0010) deja pasar una; la otra lanza <see cref="OperacionGanadaPorOtraException"/>
/// y su dueño la repite, que entonces responde el existente.</para>
/// </summary>
public sealed class CrearDocumentoPorOrigen(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, CalcularPrecios calculo, ConfirmarVenta confirmacion, IIntegracionOpcional<IMovimientosPorDocumento> movimientos,
    IFolios folios, IZonaDeLaSucursal zona, RegistroDeVentas registro, LectorDeDocumento lector, Anticipos anticipos, IGeneradorIdentificador identificadores)
    : IDocumentosPorOrigen
{
    public const int OrigenTipoMaximo = 50;
    public const int DescripcionMaximo = 200;
    public const int UnidadIdentificadorMaximo = 50;

    public async Task<Resultado<DocumentoPorOrigenCreado>> CrearAsync(CrearDocumentoPorOrigenComando comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("El documento por origen se crea dentro de la transacción del módulo de origen (SPEC-VEN-003 §5.1).");
        }

        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        if (Forma(comando) is { } mal)
        {
            return Resultado.Fallo<DocumentoPorOrigenCreado>(mal);
        }

        var clase = comando.Clase == ClaseDeDocumento.Principal ? "principal" : "complementario";
        var huella = Huella(comando);

        // 2) El vigente del mismo origen y clase, bloqueado. Repetir es responder lo mismo, sin otro folio ni otra salida.
        if (await VigenteAsync(comando.Origen, clase, bloquear: true, cancelacion) is { } vigente)
        {
            return vigente.Huella == huella
                ? Resultado.Correcto(await RespuestaAsync(vigente.Id, yaExistia: true, cancelacion))
                : Resultado.Fallo<DocumentoPorOrigenCreado>(ErroresVentas.PorOrigenConDatosDistintos(vigente.Id));
        }

        // 3) Cálculo: el de la venta, con la copia firme (refacciones) o el precio convenido (conceptos sin existencias). Cliente bloqueado: 422, como en la venta (duda N9, opción a).
        var lineas = comando.Lineas
            .Select(l => new LineaSolicitada(
                l.LineaId, l.ConceptoId, l.Cantidad, null, null, null, false,
                PrecioConvenido: l.Firme is null ? l.PrecioAplicado : null, FirmeDeOrigen: l.Firme, SurtidaPorOrigen: l.SurtidaPorOrigen, OrigenLineaId: l.OrigenLineaId))
            .ToList();
        var preparacion = await calculo.PrepararAsync(comando.ClienteId, lineas, paraConfirmar: true, cancelacion);
        if (!preparacion.EsCorrecto)
        {
            return Resultado.Fallo<DocumentoPorOrigenCreado>(preparacion.Error!);
        }

        var venta = ConDescripciones(preparacion.Valor, comando.Lineas);
        var total = venta.Totales.Total;
        if (comando.TotalEsperado != total)
        {
            return Resultado.Fallo<DocumentoPorOrigenCreado>(ErroresVentas.Desactualizado(venta.ACalculo(incluirExistencia: true)));
        }

        // 4) y 5) Solo las líneas con existencias que no son surtidas por origen salen de INV, como en el mostrador. Sin decisión de negativo: VEN no emite 428 aquí.
        var conSalida = venta.Lineas.Where(l => l.MueveInventario).ToList();
        if (conSalida.Where(l => l.Faltante > 0).ToList() is { Count: > 0 } conFaltante)
        {
            return Resultado.Fallo<DocumentoPorOrigenCreado>(ErroresVentas.Faltantes(ConfirmarVenta.LineasConFaltante(conFaltante)));
        }

        var costos = comando.Lineas.Where(l => l.SurtidaPorOrigen && l.CostoUnitario is not null).ToDictionary(l => l.LineaId, l => l.CostoUnitario!.Value);
        if (conSalida.Count > 0 && await movimientos.ObtenerAsync(cancelacion) is { } inventario)
        {
            var salidas = conSalida
                .Select(l => new SalidaDeInventario(
                    new OrigenDocumento(ConfirmarVenta.OrigenDeLinea, comando.DocumentoId, l.Solicitud.LineaId), ConfirmarVenta.TipoDeSalida, l.Copia.ConceptoId, l.AlmacenId!.Value, l.Solicitud.Cantidad))
                .ToList();
            var registradas = await inventario.RegistrarSalidasAsync(salidas, cancelacion);
            if (!registradas.EsCorrecto)
            {
                return Resultado.Fallo<DocumentoPorOrigenCreado>(registradas.Error!);
            }

            for (var i = 0; i < conSalida.Count; i++)
            {
                costos[conSalida[i].Solicitud.LineaId] = registradas.Valor[i].CostoUnitario;
            }
        }

        // 6) Folio casi al final (BR-CORE-006), documento y líneas con la copia de lo vendido (BR-VEN-007).
        var folio = await folios.SiguienteAsync(sesion.SucursalId, ConfirmarVenta.TipoDeFolio, cancelacion);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<DocumentoPorOrigenCreado>(folio.Error!);
        }

        var origen = Utiles.Origen(actor, venta.Fecha);
        var unidadCopiada = comando.Unidad is { } u ? new ConfirmarVenta.UnidadDeLaVenta(u.Id, u.Identificador.Trim(), u.Descripcion.Trim()) : null;
        var fechaLocal = await zona.FechaLocalAsync(venta.Fecha, cancelacion);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, clase, origen_tipo, origen_id, vendedor_id, turno_id, moneda, precios_con_impuesto, "
                + "subtotal, descuento_total, impuestos, total, a_credito, importe_a_credito, saldo_por_pagar, fecha_local, autorizacion_credito_id, observaciones, huella, "
                + $"unidad_id, unidad_identificador, unidad_descripcion, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @serie, @numero, @folio, @cli, @nombre, 'confirmado', @clase, @otipo, @oid, @u, NULL, @moneda, @con, @sub, @desc, @imp, @total, 0, 0, "
                + $"@total, @local, NULL, NULL, @huella, @unidad, @uident, @udesc, {Utiles.ValoresDeCreacion})",
                cancelacion,
                origen.Con(
                    ("@id", comando.DocumentoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@serie", folio.Valor.Prefijo), ("@numero", folio.Valor.Numero), ("@folio", folio.Valor.Texto),
                    ("@cli", venta.Cliente.Id), ("@nombre", venta.Cliente.Nombre), ("@clase", clase), ("@otipo", comando.Origen.Tipo), ("@oid", comando.Origen.Id), ("@moneda", venta.Moneda),
                    ("@con", venta.PreciosConImpuesto), ("@sub", venta.Totales.Subtotal), ("@desc", venta.Totales.DescuentoTotal), ("@imp", venta.Totales.Impuestos), ("@total", total),
                    ("@local", fechaLocal.ToDateTime(TimeOnly.MinValue)), ("@huella", huella),
                    ("@unidad", unidadCopiada?.Id), ("@uident", unidadCopiada?.Identificador), ("@udesc", unidadCopiada?.Descripcion)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // La llave del vigente por origen y clase: otra creación ganó; se aborta entera y su dueño la repite (responde el existente). Si no, el documentoId es de otro documento.
            if (await VigenteAsync(comando.Origen, clase, bloquear: false, cancelacion) is not null)
            {
                throw new OperacionGanadaPorOtraException();
            }

            return Resultado.Fallo<DocumentoPorOrigenCreado>(ErroresVentas.YaConfirmado(comando.DocumentoId, null));
        }

        try
        {
            await confirmacion.InsertarLineasAsync(actor, comando.DocumentoId, venta, costos, [], new Dictionary<Guid, ResolucionDeAutorizacion>(), cancelacion);
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<DocumentoPorOrigenCreado>(ErroresVentas.DatoInvalido("lineas", "Un lineaId ya pertenece a otro documento."));
        }

        await registro.BitacoraAsync(
            "ven_documento", comando.DocumentoId, "crear_por_origen", null,
            new Dictionary<string, object?>
            {
                ["folio"] = folio.Valor.Texto,
                ["clienteId"] = venta.Cliente.Id,
                ["total"] = total,
                ["origenTipo"] = comando.Origen.Tipo,
                ["origenId"] = comando.Origen.Id,
                ["clase"] = clase,
                ["lineas"] = venta.Lineas.Count,
            },
            cancelacion);
        var saldos = new ConfirmarVenta.SaldosDelEvento(0m, 0m, 0m, 0m, 0m, total);
        await registro.EventoAsync(
            actor, EventosDeVentas.DocumentoConfirmado,
            ConfirmarVenta.CuerpoDeConfirmado(actor, comando.DocumentoId, null, new { tipo = comando.Origen.Tipo, id = comando.Origen.Id }, clase, venta, folio.Valor, fechaLocal, saldos, costos, [], new Dictionary<Guid, ResolucionDeAutorizacion>(), null, unidadCopiada),
            cancelacion);

        // 7) Anticipos en la misma transacción: sus eventos van después de «confirmado» y, si cubren el total, publican «pagado».
        foreach (var a in comando.AnticiposAAplicar ?? [])
        {
            var aplicado = await anticipos.AplicarAsync(a.AnticipoId, identificadores.Nuevo(), comando.DocumentoId, a.Importe, cancelacion);
            if (!aplicado.EsCorrecto)
            {
                return Resultado.Fallo<DocumentoPorOrigenCreado>(aplicado.Error!);
            }
        }

        return Resultado.Correcto(await RespuestaAsync(comando.DocumentoId, yaExistia: false, cancelacion));
    }

    private sealed record Vigente(Guid Id, string Huella);

    private async Task<Vigente?> VigenteAsync(OrigenDeDocumento origen, string clase, bool bloquear, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT id, huella FROM ven_documento WHERE empresa_id = @e AND sucursal_id = @s AND origen_tipo = @t AND origen_vigente = @o AND clase = @c" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new Vigente(l.GetGuid(0), l.GetString(1)), cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", origen.Tipo), ("@o", origen.Id), ("@c", clase));
        return filas.Count == 0 ? null : filas[0];
    }

    /// <summary>La respuesta sale de lo guardado: igual al crear y al repetir. Los anticipos son las aplicaciones originales al documento (sin las reversas).</summary>
    private async Task<DocumentoPorOrigenCreado> RespuestaAsync(Guid documentoId, bool yaExistia, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var documento = (await lector.CargarAsync(documentoId, bloquear: false, cancelacion))!;
        var aplicados = await sql.ListarAsync(
            "SELECT anticipo_id, importe FROM ven_anticipo_aplicacion WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s AND tipo = 'aplicacion' AND compensa_a_id IS NULL ORDER BY creado_en, id",
            l => new AnticipoAAplicar(l.GetGuid(0), l.GetDecimal(1)), cancelacion, ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return new DocumentoPorOrigenCreado(documentoId, documento.Folio, documento.Total, documento.Saldo, yaExistia, aplicados);
    }

    /// <summary>La descripción que manda el origen sustituye al nombre del catálogo en la copia de la línea (lo que se guarda y se imprime).</summary>
    private static VentaPreparada ConDescripciones(VentaPreparada venta, IReadOnlyList<LineaPorOrigen> lineas)
    {
        var descripciones = lineas.Where(l => !string.IsNullOrWhiteSpace(l.Descripcion)).ToDictionary(l => l.LineaId, l => l.Descripcion!.Trim());
        return descripciones.Count == 0
            ? venta
            : venta with { Lineas = [.. venta.Lineas.Select(l => descripciones.TryGetValue(l.Solicitud.LineaId, out var d) ? l with { Copia = l.Copia with { Nombre = d } } : l)] };
    }

    private static ErrorRegla? Forma(CrearDocumentoPorOrigenComando c)
    {
        var errores = new List<DetalleError>();
        if (c.DocumentoId == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoId", "Es obligatorio."));
        }

        if (c.ClienteId == Guid.Empty)
        {
            errores.Add(new DetalleError("clienteId", "Es obligatorio."));
        }

        if (c.Origen is null || string.IsNullOrWhiteSpace(c.Origen.Tipo) || c.Origen.Tipo.Length > OrigenTipoMaximo || c.Origen.Tipo == CotizacionDeOrigen.TipoDeOrigen || c.Origen.Id == Guid.Empty)
        {
            errores.Add(new DetalleError("origen", $"Tipo (hasta {OrigenTipoMaximo} caracteres, no «{CotizacionDeOrigen.TipoDeOrigen}») e identificador son obligatorios."));
        }

        if (c.Unidad is { } unidad
            && (unidad.Id == Guid.Empty || string.IsNullOrWhiteSpace(unidad.Identificador) || unidad.Identificador.Trim().Length > UnidadIdentificadorMaximo
                || unidad.Descripcion is null || unidad.Descripcion.Trim().Length > DescripcionMaximo))
        {
            errores.Add(new DetalleError("unidad", $"Identificador (hasta {UnidadIdentificadorMaximo}) y descripción (hasta {DescripcionMaximo} caracteres) son obligatorios."));
        }

        if (!Enum.IsDefined(c.Clase))
        {
            errores.Add(new DetalleError("clase", "Debe ser principal o complementario."));
        }

        if (string.IsNullOrWhiteSpace(c.ClaveIdempotencia))
        {
            errores.Add(new DetalleError("claveIdempotencia", "Es obligatoria."));
        }

        if (c.TotalEsperado < 0)
        {
            errores.Add(new DetalleError("totalEsperado", "No puede ser negativo."));
        }

        var lineas = c.Lineas ?? [];
        if (lineas.Count == 0 && errores.Count == 0)
        {
            return ErroresVentas.SinLineas();
        }

        if (lineas.Select(l => l.LineaId).Distinct().Count() != lineas.Count)
        {
            errores.Add(new DetalleError("lineas", "Cada lineaId debe ser único."));
        }

        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            if (l.LineaId == Guid.Empty || l.OrigenLineaId == Guid.Empty)
            {
                errores.Add(new DetalleError($"lineas[{i}]", "lineaId y origenLineaId son obligatorios."));
            }

            if (l.Cantidad <= 0)
            {
                errores.Add(new DetalleError($"lineas[{i}].cantidad", "Debe ser mayor que cero."));
            }

            if (l.Descripcion is { } d && d.Trim().Length > DescripcionMaximo)
            {
                errores.Add(new DetalleError($"lineas[{i}].descripcion", $"Admite hasta {DescripcionMaximo} caracteres."));
            }

            if (l.CostoUnitario is { } costo && (!l.SurtidaPorOrigen || costo < 0))
            {
                errores.Add(new DetalleError($"lineas[{i}].costoUnitario", "Solo en una línea surtida por origen, y no negativo."));
            }

            // Antes de la huella, que recorre los impuestos; lo demás de la copia firme lo valida el cálculo.
            if (l.Firme is { } firme && (firme.Impuestos is null || firme.Impuestos.Any(x => x is null)))
            {
                errores.Add(new DetalleError($"lineas[{i}].firme", "La copia firme no es válida."));
            }

            if (l.Firme is null && l.Descuento is > 0)
            {
                return ErroresVentas.PrecioYDescuentoALaVez($"lineas[{i}].descuento");
            }
        }

        var anticiposAAplicar = c.AnticiposAAplicar ?? [];
        if (anticiposAAplicar.Any(a => a.AnticipoId == Guid.Empty || a.Importe <= 0 || Utiles.PasaDe(a.Importe, 2)))
        {
            errores.Add(new DetalleError("anticiposAAplicar", "Cada anticipo lleva su identificador y un importe mayor que cero, con dos decimales como máximo."));
        }

        if (anticiposAAplicar.Select(a => a.AnticipoId).Distinct().Count() != anticiposAAplicar.Count)
        {
            errores.Add(new DetalleError("anticiposAAplicar", "Un anticipo va una sola vez."));
        }

        return errores.Count > 0 ? ErroresVentas.DatosInvalidos(errores) : null;
    }

    /// <summary>
    /// Lo que identifica el contenido: cliente, origen, clase, total, líneas y anticipos. No entran <c>documentoId</c> ni <c>lineaId</c> (el origen puede generarlos otra vez al repetir)
    /// ni la clave de idempotencia (la llave es el origen y la clase).
    /// </summary>
    private static string Huella(CrearDocumentoPorOrigenComando c)
    {
        var texto = new StringBuilder();
        _ = texto.Append(CultureInfo.InvariantCulture, $"origen|{c.ClienteId}|{c.Origen.Tipo}|{c.Origen.Id}|{c.Clase}|{Utiles.Texto(c.TotalEsperado)}");
        foreach (var l in c.Lineas)
        {
            _ = texto.Append(
                CultureInfo.InvariantCulture,
                $"\n{l.ConceptoId}|{l.Descripcion?.Trim()}|{Utiles.Texto(l.Cantidad)}|{Utiles.Texto(l.PrecioAplicado)}|{Utiles.Texto(l.Descuento)}|{l.SurtidaPorOrigen}|{l.OrigenLineaId}|{Utiles.Texto(l.CostoUnitario)}");
            if (l.Firme is { } f)
            {
                _ = texto.Append(
                    CultureInfo.InvariantCulture,
                    $"|f:{f.ListaPrecioId}|{Utiles.Texto(f.PrecioLista)}|{Utiles.Texto(f.PrecioConvenido)}|{f.DescuentoTipo}|{Utiles.Texto(f.DescuentoPorcentaje)}|{f.PreciosConImpuesto}");
                foreach (var i in f.Impuestos)
                {
                    _ = texto.Append(CultureInfo.InvariantCulture, $"|{i.Clave}:{Utiles.Texto(i.Tasa)}");
                }
            }
        }

        // La unidad entra solo cuando viene: así no cambian las huellas de los documentos ya guardados.
        if (c.Unidad is { } unidad)
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"\nunidad|{unidad.Id}|{unidad.Identificador.Trim()}|{unidad.Descripcion.Trim()}");
        }

        foreach (var a in c.AnticiposAAplicar ?? [])
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"\nanticipo|{a.AnticipoId}|{Utiles.Texto(a.Importe)}");
        }

        return Utiles.Sha256(texto.ToString());
    }
}

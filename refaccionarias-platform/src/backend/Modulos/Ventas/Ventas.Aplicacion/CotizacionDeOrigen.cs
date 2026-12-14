using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Una línea de cotización tal como está guardada: la copia de lo cotizado, lo ya convertido y las autorizaciones que la amparan.</summary>
public sealed record LineaDeCotizacionGuardada(
    Guid Id, int Numero, Guid ConceptoId, string Tipo, string Codigo, string Descripcion, string UnidadClave, string UnidadNombre, decimal Cantidad, decimal CantidadConvertida, Guid ListaPrecioId,
    decimal PrecioLista, decimal? PrecioManual, decimal PrecioAplicado, string DescuentoTipo, decimal DescuentoPorcentaje, decimal DescuentoMonto, Guid? ReglaId, decimal Base, decimal Importe,
    IReadOnlyList<ImpuestoCalculado> Impuestos, IReadOnlyList<AutorizacionHeredada> Autorizaciones, string? PrecioOrigen)
{
    public decimal Pendiente => Cantidad - CantidadConvertida;
}

/// <summary>
/// El encabezado de una cotización guardada con sus líneas. El costo no existe aquí: la cotización nunca lo guarda. <see cref="UnidadIdentificador"/> y <see cref="UnidadDescripcion"/> son la
/// copia de la unidad al cotizar (ven/0017; IT-608), nulas sin unidad y en las cotizaciones anteriores.
/// </summary>
public sealed record CotizacionGuardada(
    Guid Id, string Folio, string FolioSerie, long FolioNumero, Guid ClienteId, string ClienteNombre, Guid? UnidadId, string Estado, DateOnly VigenteHasta, string Moneda, bool PreciosConImpuesto,
    decimal Subtotal, decimal DescuentoTotal, decimal Impuestos, decimal Total, Guid? PerdidaMotivoId, string? PerdidaComentario, string? Observaciones, string Huella, Guid? CreadoPor,
    DateTimeOffset CreadoEn, int Version, IReadOnlyList<LineaDeCotizacionGuardada> Lineas, ContextoDeBusqueda? ContextoDeBusqueda, string? UnidadIdentificador = null, string? UnidadDescripcion = null);

/// <summary>Lo que la venta o el cálculo necesitan de una cotización de origen: el cliente de ella y las líneas con su precio firme.</summary>
public sealed record ResolucionDeOrigen(CotizacionGuardada Cotizacion, Guid ClienteId, IReadOnlyList<LineaSolicitada> Lineas);

/// <summary>
/// La cotización como origen de una venta (SPEC-VEN-002 §5.1, «Qué hace la confirmación con una cotización de origen»). Aquí se carga (con <c>FOR UPDATE</c> cuando la confirmación
/// la bloquea, antes que cualquier otro bloqueo), se decide qué líneas conservan su precio firme y, ya guardada la venta, se suma lo convertido. Siempre de la empresa y la sucursal
/// de la sesión, y con la visibilidad de §9: quien no tiene <c>ven.cotizacion.consultar_todas</c> solo alcanza las que creó; una ajena no existe para él.
/// </summary>
public sealed class CotizacionDeOrigen(IContextoOperacion contexto, ComandosSql sql, IPermisos permisos, IReloj reloj, IZonaDeLaSucursal zona, RegistroDeVentas registro)
{
    public const string TipoDeOrigen = "ven.cotizacion";

    private const string Columnas =
        "id, folio, folio_serie, folio_numero, cliente_id, cliente_nombre, unidad_id, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, perdida_motivo_id, "
        + "perdida_comentario, observaciones, huella, creado_por, creado_en, version, contexto_tipo, contexto_id, contexto_texto, unidad_identificador, unidad_descripcion";

    /// <summary>La cotización de la sesión, o nula si no existe, es de otra empresa o sucursal o es de otro vendedor y no se puede ver. Con <paramref name="bloquear"/> toma la fila con <c>FOR UPDATE</c> antes de leer lo demás.</summary>
    public async Task<CotizacionGuardada?> CargarAsync(Guid id, bool bloquear, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM ven_cotizacion WHERE id = @i AND empresa_id = @e AND sucursal_id = @s" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => (Id: l.GetGuid(0), Folio: l.GetString(1), Serie: l.GetString(2), Numero: l.GetInt64(3), Cliente: l.GetGuid(4), Nombre: l.GetString(5), Unidad: Utiles.GuidONulo(l, 6), Estado: l.GetString(7),
                Vigente: DateOnly.FromDateTime(l.GetDateTime(8)), Moneda: l.GetString(9), ConImpuesto: l.GetBoolean(10), Subtotal: l.GetDecimal(11), Descuento: l.GetDecimal(12), Impuestos: l.GetDecimal(13),
                Total: l.GetDecimal(14), Motivo: Utiles.GuidONulo(l, 15), Comentario: Utiles.TextoONulo(l, 16), Observaciones: Utiles.TextoONulo(l, 17), Huella: l.GetString(18), Creador: Utiles.GuidONulo(l, 19),
                CreadoEn: ComandosSql.Fecha(l, 20), Version: l.GetInt32(21),
                DeBusqueda: l.IsDBNull(22) ? null : new ContextoDeBusqueda(l.GetString(22), l.GetGuid(23), l.GetString(24)), UnidadIdentificador: Utiles.TextoONulo(l, 25),
                UnidadDescripcion: Utiles.TextoONulo(l, 26)),
            cancelacion, ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        if (filas.Count == 0 || (filas[0].Creador != sesion.UsuarioId && !await permisos.TieneAsync(PermisosDeVentas.CotizacionConsultarTodas, cancelacion)))
        {
            return null;
        }

        var c = filas[0];
        (string, object?)[] p = [("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        const string Lineas = "(SELECT id FROM ven_cotizacion_linea WHERE cotizacion_id = @c AND empresa_id = @e AND sucursal_id = @s)";
        var impuestos = (await sql.ListarAsync(
            $"SELECT linea_id, clave, nombre, tasa, monto FROM ven_cotizacion_linea_impuesto WHERE empresa_id = @e AND linea_id IN {Lineas} ORDER BY linea_id, numero",
            l => (Linea: l.GetGuid(0), Impuesto: new ImpuestoCalculado(l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4))), cancelacion, p)).ToLookup(x => x.Linea, x => x.Impuesto);
        var autorizaciones = (await sql.ListarAsync(
            $"SELECT linea_id, accion, excepcion, autorizacion_id, autorizador_id FROM ven_cotizacion_linea_autorizacion WHERE empresa_id = @e AND linea_id IN {Lineas} ORDER BY linea_id, excepcion",
            l => (Linea: l.GetGuid(0), Autorizacion: new AutorizacionHeredada(l.GetString(1), l.GetString(2), l.GetGuid(3), l.GetGuid(4))), cancelacion, p)).ToLookup(x => x.Linea, x => x.Autorizacion);
        var lineas = await sql.ListarAsync(
            "SELECT id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, cantidad_convertida, lista_precio_id, precio_lista, precio_manual, precio_aplicado, "
            + "descuento_tipo, descuento_porcentaje, descuento_monto, descuento_regla_id, base, importe, precio_origen FROM ven_cotizacion_linea WHERE cotizacion_id = @c AND empresa_id = @e AND sucursal_id = @s ORDER BY numero",
            l => new LineaDeCotizacionGuardada(
                l.GetGuid(0), l.GetInt32(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetString(5), l.GetString(6), l.GetString(7), l.GetDecimal(8), l.GetDecimal(9), l.GetGuid(10), l.GetDecimal(11),
                Utiles.DecimalONulo(l, 12), l.GetDecimal(13), l.GetString(14), l.GetDecimal(15), l.GetDecimal(16), Utiles.GuidONulo(l, 17), l.GetDecimal(18), l.GetDecimal(19), [.. impuestos[l.GetGuid(0)]],
                [.. autorizaciones[l.GetGuid(0)]], Utiles.TextoONulo(l, 20)),
            cancelacion, p);
        return new CotizacionGuardada(
            c.Id, c.Folio, c.Serie, c.Numero, c.Cliente, c.Nombre, c.Unidad, c.Estado, c.Vigente, c.Moneda, c.ConImpuesto, c.Subtotal, c.Descuento, c.Impuestos, c.Total, c.Motivo, c.Comentario,
            c.Observaciones, c.Huella, c.Creador, c.CreadoEn, c.Version, lineas, c.DeBusqueda, c.UnidadIdentificador, c.UnidadDescripcion);
    }

    /// <summary>El día de hoy en la zona de la sucursal de la sesión.</summary>
    public Task<DateOnly> HoyAsync(CancellationToken cancelacion) => zona.FechaLocalAsync(Utiles.Truncar(reloj.Ahora), cancelacion);

    /// <summary>Carga la cotización (bloqueándola si se pide) y decide con ella. Todo se decide después de bloquear.</summary>
    public async Task<Resultado<ResolucionDeOrigen>> ResolverAsync(Guid cotizacionId, Guid? clienteSolicitado, IReadOnlyList<LineaSolicitada> lineas, bool bloquear, CancellationToken cancelacion)
    {
        var cotizacion = await CargarAsync(cotizacionId, bloquear, cancelacion);
        return cotizacion is null ? Resultado.Fallo<ResolucionDeOrigen>(ErroresVentas.NoExiste("La cotización")) : await ResolverAsync(cotizacion, clienteSolicitado, lineas, cancelacion);
    }

    /// <summary>
    /// Estado, vigencia, cliente y cantidades de una cotización ya cargada, y las líneas con su precio firme. Vencida (por estado o porque su fecha ya pasó aunque la tarea no haya corrido) no
    /// conserva precios: 422. Una línea sin <c>cotizacionLineaId</c> es una línea nueva con el precio de hoy.
    /// </summary>
    public async Task<Resultado<ResolucionDeOrigen>> ResolverAsync(CotizacionGuardada cotizacion, Guid? clienteSolicitado, IReadOnlyList<LineaSolicitada> lineas, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cotizacion);
        ArgumentNullException.ThrowIfNull(lineas);
        if (cotizacion.Estado is "convertida" or "perdida")
        {
            return Resultado.Fallo<ResolucionDeOrigen>(ErroresVentas.SinTransicion(cotizacion.Estado));
        }

        if (cotizacion.Estado == "vencida" || cotizacion.VigenteHasta < await HoyAsync(cancelacion))
        {
            return Resultado.Fallo<ResolucionDeOrigen>(ErroresVentas.CotizacionVencida());
        }

        if (clienteSolicitado is { } cliente && cliente != cotizacion.ClienteId)
        {
            return Resultado.Fallo<ResolucionDeOrigen>(ErroresVentas.ClienteDeOtraCotizacion());
        }

        var pedido = new Dictionary<Guid, decimal>();
        var salida = new List<LineaSolicitada>();
        for (var i = 0; i < lineas.Count; i++)
        {
            var linea = lineas[i];
            if (linea.CotizacionLineaId is not { } lineaDeOrigen)
            {
                salida.Add(linea);
                continue;
            }

            if (cotizacion.Lineas.FirstOrDefault(x => x.Id == lineaDeOrigen) is not { } origen)
            {
                return Resultado.Fallo<ResolucionDeOrigen>(ErroresVentas.LineaDeCotizacionNoExiste($"lineas[{i}].cotizacionLineaId"));
            }

            if (linea.PrecioManual is not null || linea.DescuentoManual is not null)
            {
                return Resultado.Fallo<ResolucionDeOrigen>(ErroresVentas.LineaConPrecioPropio($"lineas[{i}]"));
            }

            if (linea.ConceptoId != origen.ConceptoId)
            {
                return Resultado.Fallo<ResolucionDeOrigen>(ErroresVentas.DatoInvalido($"lineas[{i}].conceptoId", "No es el concepto de la línea de la cotización."));
            }

            pedido[lineaDeOrigen] = pedido.GetValueOrDefault(lineaDeOrigen) + linea.Cantidad;
            salida.Add(linea with { Firme = Firmar(cotizacion, origen) });
        }

        var excedidas = pedido.Where(x => x.Value > cotizacion.Lineas.First(l => l.Id == x.Key).Pendiente).Select(x => (object)new { cotizacionLineaId = x.Key, pendiente = cotizacion.Lineas.First(l => l.Id == x.Key).Pendiente }).ToList();
        return excedidas.Count > 0
            ? Resultado.Fallo<ResolucionDeOrigen>(ErroresVentas.CantidadExcede(excedidas))
            : Resultado.Correcto(new ResolucionDeOrigen(cotizacion, cotizacion.ClienteId, salida));
    }

    private static LineaFirme Firmar(CotizacionGuardada cotizacion, LineaDeCotizacionGuardada l) =>
        new(l.Id, l.Tipo, l.Codigo, l.Descripcion, l.UnidadClave, l.UnidadNombre, l.ListaPrecioId, l.PrecioLista, l.PrecioManual, l.DescuentoTipo, l.DescuentoPorcentaje, l.ReglaId, cotizacion.PreciosConImpuesto,
            [.. l.Impuestos.Select(i => new ImpuestoAplicable(i.Clave, i.Nombre, i.Tasa))], l.Autorizaciones, l.PrecioOrigen);

    /// <summary>
    /// Ya guardada la venta (en su misma transacción y con la cotización bloqueada): suma lo convertido por línea, pasa a <c>convertida</c> si todo se vendió, deja la bitácora y
    /// publica <c>ven.cotizacion.convertida</c>. Si la venta se revierte, nada de esto queda.
    /// </summary>
    internal async Task AplicarConversionAsync(Actor actor, CotizacionGuardada cotizacion, Guid documentoId, string documentoFolio, IReadOnlyList<LineaPreparada> lineas, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var porLinea = lineas.Where(l => l.Solicitud.Firme is not null).GroupBy(l => l.Solicitud.Firme!.CotizacionLineaId).Select(g => (Id: g.Key, Cantidad: g.Sum(x => x.Importes.Cantidad))).ToList();
        var cambiadas = new List<object>();
        var anteriores = new Dictionary<string, object?> { ["estado"] = cotizacion.Estado, ["version"] = cotizacion.Version };
        foreach (var (id, cantidad) in porLinea)
        {
            var actual = cotizacion.Lineas.First(l => l.Id == id);
            _ = await sql.EjecutarAsync(
                "UPDATE ven_cotizacion_linea SET cantidad_convertida = cantidad_convertida + @c WHERE id = @l AND cotizacion_id = @k AND empresa_id = @e AND sucursal_id = @s",
                cancelacion, ("@c", cantidad), ("@l", id), ("@k", cotizacion.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            anteriores[$"cantidadConvertida:{id}"] = actual.CantidadConvertida;
            cambiadas.Add(new { cotizacionLineaId = id, cantidadConvertida = actual.CantidadConvertida + cantidad });
        }

        var completa = cotizacion.Lineas.All(l => l.CantidadConvertida + porLinea.Where(x => x.Id == l.Id).Sum(x => x.Cantidad) == l.Cantidad);
        var estado = completa ? "convertida" : "abierta";
        _ = await sql.EjecutarAsync(
            $"UPDATE ven_cotizacion SET estado = @est, {Utiles.AsignacionDeCambio} WHERE id = @k AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, Utiles.Origen(actor, ahora).Con(("@est", estado), ("@k", cotizacion.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await registro.BitacoraAsync(
            "ven_cotizacion", cotizacion.Id, "convertir", anteriores, new Dictionary<string, object?> { ["estado"] = estado, ["documentoId"] = documentoId, ["version"] = cotizacion.Version + 1, ["lineas"] = cambiadas }, cancelacion);
        await registro.EventoAsync(
            actor, EventosDeVentas.CotizacionConvertida,
            new { cotizacionId = cotizacion.Id, folio = cotizacion.Folio, documentoId, documentoFolio, completa, estado, version = cotizacion.Version + 1, lineas = cambiadas }, cancelacion);
    }
}

using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

public sealed record AutorizacionDeCotizacion(string Accion, Guid AutorizacionId, PersonaNombrada Autorizador);

/// <summary>Una línea de la respuesta de cotización (<c>cotizaciones.tipos.ts</c>): la copia de lo cotizado, sin costo ni margen.</summary>
public sealed record LineaDeCotizacionDetalle(
    Guid Id, Guid ConceptoId, string Tipo, string Codigo, string Descripcion, UnidadCopiada Unidad, decimal Cantidad, decimal CantidadConvertida, decimal Pendiente, Guid ListaPrecioId, decimal PrecioLista,
    string? OrigenPrecio, DescuentoElegido Descuento, decimal PrecioAplicado, decimal Base, IReadOnlyList<ImpuestoCalculado> Impuestos, decimal Importe, IReadOnlyList<AutorizacionDeCotizacion> Autorizaciones);

public sealed record ConversionDeCotizacion(Guid DocumentoId, string Folio, DateTimeOffset ConvertidaEn);

public sealed record MotivoNombrado(Guid Id, string Descripcion);

/// <summary>El contexto de la búsqueda con que se cotizó (SPEC-VEN-002 §14): tipo e identificador opacos para VEN y la copia del texto que entregó la interfaz.</summary>
public sealed record ContextoDeBusqueda(string Tipo, Guid Id, string Texto);

public sealed record PerdidaDeCotizacion(MotivoNombrado Motivo, string? Comentario);

/// <summary>La unidad del cliente guardada en la cotización (SPEC-VEN-004; BR-VEN-007): la copia de cuando se cotizó, nunca la unidad viva de TER. Sin copia (cotizaciones anteriores a IT-608), el identificador y la descripción son nulos.</summary>
public sealed record UnidadDeCotizacion(Guid Id, string? Identificador, string? Descripcion);

public sealed record CotizacionDetalle(
    Guid Id, string Folio, string Estado, PersonaNombrada Cliente, Guid? UnidadId, ContextoDeBusqueda? ContextoDeBusqueda, DateOnly VigenteHasta, string Moneda, bool PreciosConImpuesto, decimal Subtotal, decimal DescuentoTotal,
    decimal Impuestos, decimal Total, IReadOnlyList<LineaDeCotizacionDetalle> Lineas, IReadOnlyList<ConversionDeCotizacion> Conversiones, PerdidaDeCotizacion? Perdida, string? Observaciones,
    PersonaNombrada CreadaPor, DateTimeOffset CreadaEn, int Version, UnidadDeCotizacion? Unidad = null);

/// <summary>Un renglón de <c>GET /ven/cotizaciones</c>.</summary>
public sealed record ElementoDeCotizacion(Guid Id, string Folio, string Estado, PersonaNombrada Cliente, decimal Total, DateOnly VigenteHasta, PersonaNombrada CreadaPor, DateTimeOffset CreadaEn);

/// <summary>Filtros de <c>GET /ven/cotizaciones</c>. <c>Desde</c> y <c>Hasta</c> son instantes; <c>DiaDesde</c> y <c>DiaHasta</c>, días completos en la zona de la sucursal; todos incluidos. <see cref="SoloDe"/> limita a las de un vendedor (quien no tiene <c>ven.cotizacion.consultar_todas</c>).</summary>
public sealed record FiltroDeCotizaciones(string? Folio, Guid? ClienteId, string? Estado, bool PorVencer, DateTimeOffset? Desde, DateTimeOffset? Hasta, Guid? CreadaPor, bool Ascendente, Guid? SoloDe, DateOnly? DiaDesde = null, DateOnly? DiaHasta = null);

/// <summary>Lectura de cotizaciones (SPEC-VEN-002 §5.1, «Consultar»). Siempre de la empresa y la sucursal de la sesión y con la visibilidad de §9: una ajena sin permiso no existe.</summary>
public sealed class ConsultarCotizaciones(IContextoOperacion contexto, ComandosSql sql, IUsuarios usuarios, IMotivos motivos, CotizacionDeOrigen origen, IPeriodosDeReporte periodos)
{
    public async Task<CotizacionDetalle?> ObtenerAsync(Guid id, CancellationToken cancelacion)
    {
        var c = await origen.CargarAsync(id, bloquear: false, cancelacion);
        return c is null ? null : await ADetalleAsync(c, cancelacion);
    }

    internal async Task<CotizacionDetalle> ADetalleAsync(CotizacionGuardada c, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var conversiones = await sql.ListarAsync(
            "SELECT id, folio, creado_en FROM ven_documento WHERE empresa_id = @e AND sucursal_id = @s AND origen_tipo = @t AND origen_id = @o ORDER BY creado_en, id",
            l => new ConversionDeCotizacion(l.GetGuid(0), l.GetString(1), ComandosSql.Fecha(l, 2)), cancelacion,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", CotizacionDeOrigen.TipoDeOrigen), ("@o", c.Id));
        var ids = new List<Guid>();
        if (c.CreadoPor is { } creador)
        {
            ids.Add(creador);
        }

        ids.AddRange(c.Lineas.SelectMany(l => l.Autorizaciones.Select(a => a.AutorizadorId)));
        var personas = await usuarios.ObtenerAsync(ids.Distinct(), cancelacion);
        PersonaNombrada Persona(Guid id) => new(id, personas.TryGetValue(id, out var u) ? u.Nombre : string.Empty);
        PerdidaDeCotizacion? perdida = c.PerdidaMotivoId is { } motivo
            ? new PerdidaDeCotizacion(new MotivoNombrado(motivo, await motivos.DescripcionAsync(sesion.EmpresaId, motivo, cancelacion) ?? string.Empty), c.PerdidaComentario)
            : null;
        return new CotizacionDetalle(
            c.Id, c.Folio, c.Estado, new PersonaNombrada(c.ClienteId, c.ClienteNombre), c.UnidadId, c.ContextoDeBusqueda, c.VigenteHasta, c.Moneda, c.PreciosConImpuesto, c.Subtotal, c.DescuentoTotal, c.Impuestos, c.Total,
            [.. c.Lineas.Select(l => new LineaDeCotizacionDetalle(
                l.Id, l.ConceptoId, l.Tipo, l.Codigo, l.Descripcion, new UnidadCopiada(l.UnidadClave, l.UnidadNombre), l.Cantidad, l.CantidadConvertida, l.Pendiente, l.ListaPrecioId, l.PrecioLista, l.PrecioOrigen,
                new DescuentoElegido(l.DescuentoTipo, l.DescuentoPorcentaje, l.DescuentoMonto), l.PrecioAplicado, l.Base, l.Impuestos, l.Importe,
                [.. l.Autorizaciones.Select(a => new AutorizacionDeCotizacion(a.Accion, a.AutorizacionId, Persona(a.AutorizadorId)))]))],
            conversiones, perdida, c.Observaciones, c.CreadoPor is { } quien ? Persona(quien) : new PersonaNombrada(Guid.Empty, string.Empty), c.CreadoEn, c.Version,
            c.UnidadId is { } unidad ? new UnidadDeCotizacion(unidad, c.UnidadIdentificador, c.UnidadDescripcion) : null);
    }

    public async Task<PaginaDeDatos<ElementoDeCotizacion>> ListarAsync(FiltroDeCotizaciones filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var sesion = contexto.SesionRequerida;
        var condicion = "empresa_id = @e AND sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        void Y(string sqlDeCondicion, string nombre, object? valor)
        {
            condicion += " AND " + sqlDeCondicion;
            p.Add((nombre, valor));
        }

        if (filtro.SoloDe is { } vendedor)
        {
            Y("creado_por = @vend", "@vend", vendedor);
        }

        if (filtro.Folio is { } folio)
        {
            Y("folio = @folio", "@folio", folio);
        }

        if (filtro.ClienteId is { } cliente)
        {
            Y("cliente_id = @cli", "@cli", cliente);
        }

        if (filtro.Estado is { } estado)
        {
            Y("estado = @est", "@est", estado);
        }

        if (filtro.CreadaPor is { } creada)
        {
            Y("creado_por = @creada", "@creada", creada);
        }

        var (inicio, finExcluido) = await DiasCompletos.ResolverAsync(periodos, sesion.EmpresaId, sesion.SucursalId, filtro.DiaDesde, filtro.DiaHasta, cancelacion);
        if (inicio is not null)
        {
            Y("creado_en >= @diaDesde", "@diaDesde", inicio);
        }

        if (finExcluido is not null)
        {
            Y("creado_en < @diaHasta", "@diaHasta", finExcluido);
        }

        if (filtro.Desde is { } desde)
        {
            Y("creado_en >= @desde", "@desde", desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            Y("creado_en <= @hasta", "@hasta", hasta);
        }

        if (filtro.PorVencer)
        {
            var hoy = await origen.HoyAsync(cancelacion);
            condicion += " AND estado = 'abierta' AND vigente_hasta >= @hoy AND vigente_hasta <= @manana";
            p.Add(("@hoy", hoy.ToDateTime(TimeOnly.MinValue)));
            p.Add(("@manana", hoy.AddDays(1).ToDateTime(TimeOnly.MinValue)));
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ven_cotizacion WHERE {condicion}", cancelacion, [.. p]);
        var orden = filtro.Ascendente ? "creado_en, id" : "creado_en DESC, id DESC";
        var filas = await sql.ListarAsync(
            // La página se elige primero en el índice (solo identificadores) y después se leen sus filas.
            "SELECT c.id, c.folio, c.estado, c.cliente_id, c.cliente_nombre, c.total, c.vigente_hasta, c.creado_por, c.creado_en FROM ven_cotizacion c "
            + $"JOIN (SELECT id FROM ven_cotizacion WHERE {condicion} ORDER BY {orden} LIMIT @tomar OFFSET @saltar) p ON p.id = c.id "
            + $"WHERE c.empresa_id = @e AND c.sucursal_id = @s ORDER BY {(filtro.Ascendente ? "c.creado_en, c.id" : "c.creado_en DESC, c.id DESC")}",
            l => (Id: l.GetGuid(0), Folio: l.GetString(1), Estado: l.GetString(2), Cliente: new PersonaNombrada(l.GetGuid(3), l.GetString(4)), Total: l.GetDecimal(5),
                Vigente: DateOnly.FromDateTime(l.GetDateTime(6)), Creador: Utiles.GuidONulo(l, 7), CreadoEn: ComandosSql.Fecha(l, 8)),
            cancelacion, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        var personas = await usuarios.ObtenerAsync(filas.Where(f => f.Creador is not null).Select(f => f.Creador!.Value).Distinct(), cancelacion);
        return new PaginaDeDatos<ElementoDeCotizacion>(
            [.. filas.Select(f => new ElementoDeCotizacion(
                f.Id, f.Folio, f.Estado, f.Cliente, f.Total, f.Vigente,
                f.Creador is { } q ? new PersonaNombrada(q, personas.TryGetValue(q, out var u) ? u.Nombre : string.Empty) : new PersonaNombrada(Guid.Empty, string.Empty), f.CreadoEn))],
            pagina.Pagina, pagina.Tamano, total);
    }
}

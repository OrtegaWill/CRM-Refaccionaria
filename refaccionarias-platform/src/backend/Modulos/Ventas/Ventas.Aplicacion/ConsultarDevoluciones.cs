using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Una devolución tal como la responde <c>GET /ven/devoluciones</c>: la del contrato más quién la registró y las autorizaciones que la amparan. Nunca lleva costo (SPEC-VEN-003 §5.1, criterio 9).</summary>
public sealed record DevolucionConsultada(
    Guid Id, string Folio, Guid DocumentoId, string DocumentoFolio, string Estado, decimal ImporteDevolucion, DesgloseDeDevolucion Desglose, ResolucionDeDevolucion Resolucion,
    IReadOnlyList<LineaDevueltaConsultada> Lineas, SaldoFavorDeDevolucion? SaldoFavor, decimal Reembolso, bool DevueltoTotal, int Version, DateTimeOffset CreadoEn,
    IReadOnlyList<Guid> Autorizaciones, PersonaNombrada RegistradoPor);

/// <summary>La línea devuelta como se consulta: la del contrato más la descripción copiada de la línea vendida (BR-VEN-007).</summary>
public sealed record LineaDevueltaConsultada(Guid LineaId, decimal Cantidad, decimal Importe, DestinoDeDevolucion Destino, Guid? AlmacenId, Guid? MovimientoId, string Descripcion);

/// <summary>
/// Filtros de <c>GET /ven/devoluciones</c>. <see cref="Desde"/> y <see cref="Hasta"/> son instantes, incluidos; <see cref="DiaDesde"/> y <see cref="DiaHasta"/>, días completos
/// en la zona de la sucursal, también incluidos (como los reportes de ventas).
/// </summary>
public sealed record FiltroDeDevoluciones(
    Guid? DocumentoId, string? Folio, Guid? ClienteId, DateTimeOffset? Desde, DateTimeOffset? Hasta, DateOnly? DiaDesde = null, DateOnly? DiaHasta = null);

/// <summary>Lectura de devoluciones, siempre de la empresa y la sucursal de la sesión: una de otra es nula y quien llama responde 404.</summary>
public sealed class ConsultarDevoluciones(IContextoOperacion contexto, ComandosSql sql, IUsuarios usuarios, IPeriodosDeReporte periodos)
{
    // Fuera de este rango el cálculo del día se sale del calendario; ninguna devolución cae ahí.
    private static readonly DateOnly PrimerDia = new(1000, 1, 2);
    private static readonly DateOnly UltimoDia = new(9998, 12, 31);

    private sealed record Fila(
        Guid Id, string Folio, Guid DocumentoId, string DocumentoFolio, string Resolucion, decimal Importe, decimal Pendiente, decimal Credito, decimal Caja, decimal SaldoFavorAplicado, decimal Anticipos,
        decimal Reembolsado, decimal SaldoFavor, Guid? SaldoFavorId, Guid? Autorizacion, Guid? AutorizacionPlazo, Guid? CreadoPor, DateTimeOffset CreadoEn, int VersionDelDocumento, bool Completa);

    private const string Columnas =
        "d.id, d.folio, d.documento_id, o.folio, d.resolucion, d.importe, d.importe_saldo_pendiente, d.importe_credito, d.importe_caja, d.importe_saldo_favor_aplicado, d.importe_anticipos, "
        + "d.importe_reembolsado, d.importe_saldo_favor, d.saldo_favor_id, d.autorizacion_id, d.autorizacion_plazo_id, d.creado_por, d.creado_en, o.version, "
        + "(SELECT COUNT(*) = 0 FROM ven_documento_linea x WHERE x.documento_id = d.documento_id AND x.cantidad_devuelta < x.cantidad)";

    private static Fila Leer(System.Data.Common.DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(7), l.GetDecimal(8), l.GetDecimal(9), l.GetDecimal(10), l.GetDecimal(11),
        l.GetDecimal(12), Utiles.GuidONulo(l, 13), Utiles.GuidONulo(l, 14), Utiles.GuidONulo(l, 15), Utiles.GuidONulo(l, 16), ComandosSql.Fecha(l, 17), l.GetInt32(18), l.GetBoolean(19));

    /// <summary>Verdadero si el identificador de la devolución ya se usó, en cualquier sucursal (la llave primaria es global).</summary>
    public async Task<bool> ExisteAsync(Guid devolucionId, CancellationToken cancelacion) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM ven_devolucion WHERE id = @id", cancelacion, ("@id", devolucionId)) > 0;

    /// <summary>La devolución como la responde el contrato de VEN; nula si no es de esta sucursal.</summary>
    public async Task<DevolucionRegistrada?> ContratoAsync(Guid devolucionId, CancellationToken cancelacion)
    {
        var d = await ObtenerAsync(devolucionId, cancelacion);
        return d is null ? null : new DevolucionRegistrada(
            d.Id, d.Folio, d.DocumentoId, d.DocumentoFolio, d.Estado, d.ImporteDevolucion, d.Desglose, d.Resolucion,
            [.. d.Lineas.Select(l => new LineaDevuelta(l.LineaId, l.Cantidad, l.Importe, l.Destino, l.AlmacenId, l.MovimientoId))], d.SaldoFavor, d.Reembolso, d.DevueltoTotal, d.Version, d.CreadoEn);
    }

    public async Task<DevolucionConsultada?> ObtenerAsync(Guid devolucionId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE d.id = @id AND d.empresa_id = @e AND d.sucursal_id = @s",
            Leer, cancelacion, ("@id", devolucionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return filas.Count == 0 ? null : (await ArmarAsync(filas, cancelacion))[0];
    }

    public async Task<PaginaDeDatos<DevolucionConsultada>> ListarAsync(FiltroDeDevoluciones filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var sesion = contexto.SesionRequerida;
        var condicion = "d.empresa_id = @e AND d.sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        void Y(string texto, string nombre, object? valor)
        {
            condicion += " AND " + texto;
            p.Add((nombre, valor));
        }

        if (filtro.DocumentoId is { } documento)
        {
            Y("d.documento_id = @doc", "@doc", documento);
        }

        if (filtro.Folio is { } folio)
        {
            Y("d.folio = @folio", "@folio", folio);
        }

        if (filtro.ClienteId is { } cliente)
        {
            Y("o.cliente_id = @cli", "@cli", cliente);
        }

        async Task<PeriodoDeReporte> DiaAsync(DateOnly dia)
        {
            var acotado = dia < PrimerDia ? PrimerDia : dia > UltimoDia ? UltimoDia : dia;
            return await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, acotado, acotado, cancelacion);
        }

        if (filtro.DiaDesde is { } diaDesde)
        {
            Y("d.creado_en >= @diaDesde", "@diaDesde", (await DiaAsync(diaDesde)).Inicio);
        }

        if (filtro.DiaHasta is { } diaHasta)
        {
            Y("d.creado_en < @diaHasta", "@diaHasta", (await DiaAsync(diaHasta)).FinExcluido);
        }

        if (filtro.Desde is { } desde)
        {
            Y("d.creado_en >= @desde", "@desde", desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            Y("d.creado_en <= @hasta", "@hasta", hasta);
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE {condicion}", cancelacion, [.. p]);
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE {condicion} ORDER BY d.creado_en DESC, d.id DESC LIMIT @tomar OFFSET @saltar",
            Leer, cancelacion, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return new PaginaDeDatos<DevolucionConsultada>(await ArmarAsync(filas, cancelacion), pagina.Pagina, pagina.Tamano, total);
    }

    private async Task<IReadOnlyList<DevolucionConsultada>> ArmarAsync(IReadOnlyList<Fila> filas, CancellationToken cancelacion)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var sesion = contexto.SesionRequerida;
        var marcas = string.Join(',', filas.Select((_, i) => "@i" + i));
        (string, object?)[] ids = [.. filas.Select((f, i) => ($"@i{i}", (object?)f.Id)), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var lineas = (await sql.ListarAsync(
            "SELECT r.devolucion_id, r.linea_id, r.cantidad, r.importe, r.destino, r.almacen_id, r.movimiento_id, v.descripcion FROM ven_devolucion_linea r "
            + "JOIN ven_documento_linea v ON v.id = r.linea_id AND v.empresa_id = r.empresa_id AND v.sucursal_id = r.sucursal_id "
            + $"WHERE r.devolucion_id IN ({marcas}) AND r.empresa_id = @e AND r.sucursal_id = @s ORDER BY r.devolucion_id, r.numero, r.id",
            l => (Devolucion: l.GetGuid(0), Linea: new LineaDevueltaConsultada(l.GetGuid(1), l.GetDecimal(2), l.GetDecimal(3), Destino(l.GetString(4)), Utiles.GuidONulo(l, 5), Utiles.GuidONulo(l, 6), l.GetString(7))), cancelacion, ids))
            .ToLookup(x => x.Devolucion, x => x.Linea);
        var personas = await usuarios.ObtenerAsync(filas.Where(f => f.CreadoPor is not null).Select(f => f.CreadoPor!.Value).Distinct(), cancelacion);
        var resultado = new List<DevolucionConsultada>();
        foreach (var f in filas)
        {
            var saldoFavor = f.SaldoFavorId is { } sfid ? new SaldoFavorDeDevolucion(sfid, f.SaldoFavor) : null;
            var quien = f.CreadoPor is { } id ? new PersonaNombrada(id, personas.TryGetValue(id, out var u) ? u.Nombre : string.Empty) : new PersonaNombrada(Guid.Empty, string.Empty);
            resultado.Add(new DevolucionConsultada(
                f.Id, f.Folio, f.DocumentoId, f.DocumentoFolio, "registrada", f.Importe, new DesgloseDeDevolucion(f.Pendiente, f.Credito, f.Caja, f.Caja, f.SaldoFavorAplicado, f.Anticipos),
                f.Resolucion == "reembolso" ? ResolucionDeDevolucion.Reembolso : ResolucionDeDevolucion.SaldoFavor, [.. lineas[f.Id]], saldoFavor, f.Reembolsado, f.Completa, f.VersionDelDocumento, f.CreadoEn,
                [.. new[] { f.Autorizacion, f.AutorizacionPlazo }.Where(a => a is not null).Select(a => a!.Value)], quien));
        }

        return resultado;
    }

    private static DestinoDeDevolucion Destino(string texto) => texto switch
    {
        "vendible" => DestinoDeDevolucion.Vendible,
        "noVendible" => DestinoDeDevolucion.NoVendible,
        _ => DestinoDeDevolucion.NoReingresa,
    };
}

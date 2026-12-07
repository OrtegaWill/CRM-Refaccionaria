using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

public sealed record MovimientoDeCuentaProveedor(DateTimeOffset Fecha, string Tipo, DocumentoDeMovimiento Documento, string? Referencia, decimal Cargo, decimal Abono, decimal Saldo);

public sealed record DocumentoAbiertoPorPagarDto(Guid Id, string FolioProveedor, DateOnly FechaDocumento, decimal Importe, decimal Saldo, DateOnly Vence, int DiasVencido, DateOnly? FechaProgramada);

public sealed record SaldoFavorDeProveedor(decimal Saldo);

/// <summary>Estado de cuenta de un proveedor (SPEC-FIN-002 §5.2). <c>saldoFinal = saldoInicial + Σ cargos − Σ abonos</c> de los movimientos del periodo; sin antigüedad por rangos.</summary>
public sealed record EstadoDeCuentaDeProveedor(
    PersonaDto Proveedor, string Moneda, DateTimeOffset? Desde, DateTimeOffset? Hasta, decimal SaldoInicial, IReadOnlyList<MovimientoDeCuentaProveedor> Movimientos, decimal SaldoFinal,
    IReadOnlyList<DocumentoAbiertoPorPagarDto> DocumentosAbiertos, SaldoFavorDeProveedor SaldosFavor);

/// <summary>
/// Lectura del estado de cuenta de un proveedor (SPEC-FIN-002 §5.2, AC-V1B-17). Cada documento es un cargo por su importe y cada fila de su libro, un abono (o un cargo si es una reversa); el saldo corrido y
/// el saldo inicial salen del libro, no de los campos derivados. Acotado a la sucursal de la sesión (DN-22). La fecha es la hora de alta del documento o de la fila (como SPEC-FIN-001): a igual hora, el cargo va primero.
/// </summary>
public sealed class ConsultarEstadoDeCuentaProveedor(ComandosSql sql, ITerceros terceros, IPermisos permisos, IZonaDeLaSucursal zona, IReloj reloj)
{
    private const string Movimientos =
        "SELECT d.creado_en AS fecha, 0 AS orden, d.id AS id, 'cargo' AS tipo, d.id AS documento_id, d.folio_proveedor AS folio, NULL AS referencia, d.importe AS cargo, 0 AS abono "
        + "FROM fin_documento_pagar d WHERE d.empresa_id = @e AND d.sucursal_id = @s AND d.proveedor_id = @p "
        + "UNION ALL "
        + "SELECT a.creado_en, 1, a.id, a.tipo, a.documento_pagar_id, d.folio_proveedor, COALESCE(p.folio, a.origen_tipo), CASE WHEN a.tipo = 'reversa' THEN a.importe ELSE 0 END, CASE WHEN a.tipo = 'reversa' THEN 0 ELSE a.importe END "
        + "FROM fin_pago_proveedor_aplicacion a JOIN fin_documento_pagar d ON d.id = a.documento_pagar_id AND d.empresa_id = a.empresa_id "
        + "LEFT JOIN fin_pago_proveedor p ON p.id = a.origen_id AND p.empresa_id = a.empresa_id AND a.origen_tipo = 'fin.pago_proveedor' "
        + "WHERE a.empresa_id = @e AND d.sucursal_id = @s AND d.proveedor_id = @p";

    public async Task<Resultado<EstadoDeCuentaDeProveedor>> EstadoDeCuentaAsync(SesionActual sesion, Guid proveedorId, DateTimeOffset? desde, DateTimeOffset? hasta, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await permisos.TieneAsync(PermisosDeFinanzas.CxpAdministrar, cancelacion) && !await permisos.TieneAsync(PermisosDeFinanzas.CxpConsultar, cancelacion))
        {
            return Resultado.Fallo<EstadoDeCuentaDeProveedor>(ErroresFinanzas.PermisoDenegado());
        }

        var tercero = await terceros.ObtenerAsync(sesion.EmpresaId, proveedorId, cancelacion);
        if (tercero is null)
        {
            return Resultado.Fallo<EstadoDeCuentaDeProveedor>(ErroresFinanzas.NoExiste());
        }

        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@p", proveedorId), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime)];
        var saldoInicial = desde is null
            ? 0m
            : Convert.ToDecimal(
                await sql.EscalarAsync($"SELECT COALESCE(SUM(m.cargo - m.abono), 0) FROM ({Movimientos}) m WHERE m.fecha < @desde", cancelacion, p), CultureInfo.InvariantCulture);
        var filas = await sql.ListarAsync(
            $"SELECT m.fecha, m.tipo, m.documento_id, m.folio, m.referencia, m.cargo, m.abono FROM ({Movimientos}) m WHERE (@desde IS NULL OR m.fecha >= @desde) AND (@hasta IS NULL OR m.fecha < @hasta) ORDER BY m.fecha, m.orden, m.id",
            l => (Fecha: ComandosSql.Fecha(l, 0), Tipo: l.GetString(1), Documento: l.GetGuid(2), Folio: l.GetString(3), Referencia: Lectura.TextoONulo(l, 4), Cargo: l.GetDecimal(5), Abono: l.GetDecimal(6)),
            cancelacion, p);
        var saldo = saldoInicial;
        var movimientos = new List<MovimientoDeCuentaProveedor>();
        foreach (var f in filas)
        {
            saldo += f.Cargo - f.Abono;
            movimientos.Add(new MovimientoDeCuentaProveedor(f.Fecha, f.Tipo, new DocumentoDeMovimiento(f.Documento, f.Folio), f.Referencia, f.Cargo, f.Abono, saldo));
        }

        var hoy = await zona.FechaLocalAsync(reloj.Ahora, cancelacion);
        var abiertos = await sql.ListarAsync(
            LibroDePorPagar.SeleccionDeDocumento + " AND proveedor_id = @p AND sucursal_id = @s AND estado = 'abierto' AND saldo > 0 ORDER BY vence, fecha_documento, id", LibroDePorPagar.MapaDeDocumento, cancelacion,
            ("@e", sesion.EmpresaId), ("@p", proveedorId), ("@s", sesion.SucursalId));
        var favores = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(saldo), 0) FROM fin_saldo_favor_proveedor WHERE empresa_id = @e AND proveedor_id = @p AND sucursal_id = @s AND estado = 'vigente'", cancelacion,
                ("@e", sesion.EmpresaId), ("@p", proveedorId), ("@s", sesion.SucursalId)),
            CultureInfo.InvariantCulture);
        return Resultado.Correcto(new EstadoDeCuentaDeProveedor(
            new PersonaDto(tercero.Id, tercero.Nombre), PorPagar.Moneda, desde, hasta, saldoInicial, movimientos, saldo,
            [.. abiertos.Select(d => new DocumentoAbiertoPorPagarDto(d.Id, d.FolioProveedor, d.FechaDocumento, d.Importe, d.Saldo, d.Vence, hoy > d.Vence ? hoy.DayNumber - d.Vence.DayNumber : 0, d.FechaProgramada))],
            new SaldoFavorDeProveedor(favores)));
    }
}

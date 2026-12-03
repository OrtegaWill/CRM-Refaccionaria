using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Aplicacion;

/// <summary>Una línea de una recepción original con su movimiento de inventario y el costo con que entró.</summary>
internal sealed record LineaOriginal(
    Guid Id, Guid CompraLineaId, Guid ConceptoId, decimal Recibida, decimal Danada, decimal Costo, Guid? Movimiento, Guid? MovimientoDanados, Guid? AlmacenDanados, Guid AlmacenId);

/// <summary>Lo ya corregido (en negativo) y lo ya devuelto de una línea: con la compra bloqueada, la base de BR-COM-003.</summary>
internal sealed record Acumulado(decimal CorregidaRecibida, decimal CorregidaDanada, decimal DevueltaVendible, decimal DevueltaDanada)
{
    public static Acumulado Vacio { get; } = new(0m, 0m, 0m, 0m);
}

internal static class LineasDeRecepcionBase
{
    public static Task<IReadOnlyList<LineaOriginal>> OriginalesAsync(ComandosSql sql, SesionActual sesion, Guid recepcionId, CancellationToken ct) =>
        sql.ListarAsync(
            "SELECT rl.id, rl.compra_linea_id, cl.concepto_id, rl.cantidad_recibida, rl.cantidad_danada, rl.costo_unitario, rl.movimiento_id, rl.movimiento_danados_id, rl.almacen_danados_id, r.almacen_id "
            + "FROM com_recepcion_linea rl JOIN com_recepcion r ON r.id = rl.recepcion_id JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id "
            + "WHERE rl.recepcion_id = @r AND rl.empresa_id = @e AND rl.sucursal_id = @s ORDER BY rl.creado_en, rl.id",
            l => new LineaOriginal(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), Lectura.GuidONulo(l, 6), Lectura.GuidONulo(l, 7), Lectura.GuidONulo(l, 8), l.GetGuid(9)),
            ct, ("@r", recepcionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    /// <summary>Lo corregido y lo devuelto por línea, leído con la compra de la recepción ya bloqueada.</summary>
    public static async Task<Dictionary<Guid, Acumulado>> AcumuladosAsync(ComandosSql sql, SesionActual sesion, IReadOnlyList<Guid> lineaIds, CancellationToken ct)
    {
        var resultado = lineaIds.ToDictionary(id => id, _ => Acumulado.Vacio);
        if (lineaIds.Count == 0)
        {
            return resultado;
        }

        (string, object?)[] parametros = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. lineaIds.Select((id, i) => ("@l" + i, (object?)id))];
        var lista = Utiles.Parametros("@l", lineaIds.Count);
        foreach (var (id, r, d) in await sql.ListarAsync(
            "SELECT recepcion_linea_origen_id, COALESCE(SUM(cantidad_recibida), 0), COALESCE(SUM(cantidad_danada), 0) FROM com_recepcion_linea "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND recepcion_linea_origen_id IN (" + lista + ") GROUP BY recepcion_linea_origen_id",
            l => (l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, parametros))
        {
            resultado[id] = resultado[id] with { CorregidaRecibida = r, CorregidaDanada = d };
        }

        foreach (var (id, origen, cantidad) in await sql.ListarAsync(
            "SELECT recepcion_linea_id, origen, COALESCE(SUM(cantidad), 0) FROM com_devolucion_linea WHERE empresa_id = @e AND sucursal_id = @s AND recepcion_linea_id IN (" + lista + ") GROUP BY recepcion_linea_id, origen",
            l => (l.GetGuid(0), l.GetString(1), l.GetDecimal(2)), ct, parametros))
        {
            resultado[id] = origen == "vendible" ? resultado[id] with { DevueltaVendible = cantidad } : resultado[id] with { DevueltaDanada = cantidad };
        }

        return resultado;
    }
}

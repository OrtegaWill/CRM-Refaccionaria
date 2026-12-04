using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Dominio;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Compras.Aplicacion;

/// <summary>
/// Un renglón de la sugerencia de compra (FR-COM-009; SPEC-INV-002 §6.4). <c>cantidadSugerida</c> es la de INV; <c>cantidadAComprar</c> le descuenta <c>pendienteDeRecibir</c> sin bajar de cero y es nula
/// cuando no hay máximo. <c>pendienteSinAlmacen</c> es lo pendiente de compras sin almacén cuando no hay un único almacén vendible: se muestra aparte y no se descuenta; es del concepto, así que se repite en cada almacén.
/// </summary>
public sealed record SugerenciaDeCompraDto(
    Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, decimal Existencia, decimal Disponible, decimal EnTransito, decimal? Minimo, decimal? Maximo, decimal PuntoReorden,
    decimal? CantidadSugerida, decimal PendienteDeRecibir, decimal PendienteSinAlmacen, decimal? CantidadAComprar, bool SinMaximo);

/// <summary>
/// La lista de resurtido de INV (<see cref="IResurtido"/>) menos lo pendiente de recibir de las compras <c>registrada</c> o <c>parcial</c>. Solo lectura: INV nunca consulta a compras (BR de dependencias) y
/// aquí no se crea ninguna compra ni sale ningún costo. Empresa y sucursal, de la sesión (BR-CORE-001 y 002).
/// </summary>
public sealed class ConsultarSugerenciaDeCompra(ComandosSql sql, IConceptos conceptos, IIntegracionOpcional<IResurtido> resurtido, IIntegracionOpcional<IAlmacenes> almacenes)
{
    private sealed record Pendiente(Guid? AlmacenId, Guid ConceptoId, decimal Cantidad);

    public async Task<Resultado<PaginaDeDatos<SugerenciaDeCompraDto>>> ListarAsync(SesionActual sesion, Guid? almacenId, Guid? categoriaId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var lista = await resurtido.ObtenerAsync(ct);
        var deAlmacenes = await almacenes.ObtenerAsync(ct);
        if (lista is null || deAlmacenes is null)
        {
            return Resultado.Fallo<PaginaDeDatos<SugerenciaDeCompraDto>>(ErroresCompras.InventariosNoDisponible());
        }

        var todas = await lista.SugerirAsync(almacenId, categoriaId, ct);
        var pedida = todas.Skip(pagina.Saltar).Take(pagina.Tamano).ToList();
        if (pedida.Count == 0)
        {
            return Resultado.Correcto(new PaginaDeDatos<SugerenciaDeCompraDto>([], pagina.Pagina, pagina.Tamano, todas.Count));
        }

        var ids = pedida.Select(s => s.ConceptoId).Distinct().ToList();
        var pendientes = await PendientesAsync(sesion, ids, ct);
        var unico = await deAlmacenes.UnicoVendibleAsync(ct);
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, ids, ct);
        var porAlmacen = pendientes.Where(p => (p.AlmacenId ?? unico) is not null)
            .GroupBy(p => (Almacen: (p.AlmacenId ?? unico)!.Value, p.ConceptoId))
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Cantidad));
        var sinAlmacen = pendientes.Where(p => (p.AlmacenId ?? unico) is null).ToDictionary(p => p.ConceptoId, p => p.Cantidad);

        var datos = pedida.Where(s => nombres.ContainsKey(s.ConceptoId)).Select(s =>
        {
            var pendiente = porAlmacen.GetValueOrDefault((s.AlmacenId, s.ConceptoId));
            return new SugerenciaDeCompraDto(
                s.ConceptoId, nombres[s.ConceptoId].Codigo, nombres[s.ConceptoId].Nombre, s.AlmacenId, s.Existencia, s.Disponible, s.EnTransito, s.Minimo, s.Maximo, s.PuntoReorden,
                s.CantidadSugerida, pendiente, sinAlmacen.GetValueOrDefault(s.ConceptoId),
                s.CantidadSugerida is { } sugerida ? Math.Max(0m, sugerida - pendiente) : null, s.Maximo is null);
        }).ToList();
        return Resultado.Correcto(new PaginaDeDatos<SugerenciaDeCompraDto>(datos, pagina.Pagina, pagina.Tamano, todas.Count));
    }

    /// <summary>Lo que falta por recibir de cada línea de compra abierta (nunca negativo: recibir de más una línea no descuenta otra), sumado por almacén de la compra y concepto.</summary>
    private Task<IReadOnlyList<Pendiente>> PendientesAsync(SesionActual sesion, List<Guid> conceptoIds, CancellationToken ct) =>
        sql.ListarAsync(
            "SELECT c.almacen_id, cl.concepto_id, SUM(GREATEST(cl.cantidad - COALESCE((SELECT SUM(rl.cantidad_recibida) FROM com_recepcion_linea rl "
            + "WHERE rl.compra_linea_id = cl.id AND rl.empresa_id = @e AND rl.sucursal_id = @s), 0), 0)) "
            + "FROM com_compra c JOIN com_compra_linea cl ON cl.compra_id = c.id AND cl.empresa_id = c.empresa_id AND cl.sucursal_id = c.sucursal_id "
            + "WHERE c.empresa_id = @e AND c.sucursal_id = @s AND c.estado IN (@registrada, @parcial) AND cl.concepto_id IN (" + Utiles.Parametros("@k", conceptoIds.Count) + ") "
            + "GROUP BY c.almacen_id, cl.concepto_id",
            l => new Pendiente(Lectura.GuidONulo(l, 0), l.GetGuid(1), l.GetDecimal(2)), ct,
            [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@registrada", ReglasDeCompra.Registrada), ("@parcial", ReglasDeCompra.Parcial), .. conceptoIds.Select((id, i) => ("@k" + i, (object?)id))]);
}

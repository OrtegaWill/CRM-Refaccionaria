using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Dominio;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Compras.Aplicacion;

public sealed record RecepcionDeCosto(Guid Id, string Folio, Guid CompraId);

public sealed record CostoHistorialDto(Guid Id, PersonaDto Proveedor, Guid ConceptoId, string Codigo, string Nombre, decimal CostoUnitario, RecepcionDeCosto Recepcion, DateTimeOffset Fecha, bool Corregido);

public sealed record FiltroDeCostos(Guid? ProveedorId, Guid? ConceptoId, DateTimeOffset? Desde, DateTimeOffset? Hasta);

/// <summary>
/// Historial de costo por proveedor (FR-COM-010; SPEC-COM-001 §5.1): una fila por línea recibida, escrita solo en la transacción de la recepción y marcada, nunca borrada, al corregirse.
/// Solo con <c>cat.costo.consultar</c>: sin él no hay ruta, ni dato, ni conteo.
/// </summary>
public sealed class ConsultarCostosHistorial(ComandosSql sql, IPermisos permisos, IConceptos conceptos, ITerceros terceros)
{
    public async Task<Resultado<PaginaDeDatos<CostoHistorialDto>>> ListarAsync(SesionActual sesion, FiltroDeCostos filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct))
        {
            return Resultado.Fallo<PaginaDeDatos<CostoHistorialDto>>(ErroresCompras.PermisoDenegado());
        }

        // Cada fila guarda la empresa y la sucursal de la recepción que la originó: se lee la de la sesión, sin unir tablas para contar.
        var condiciones = "WHERE h.empresa_id = @e AND h.sucursal_id = @s";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (filtro.ProveedorId is { } proveedor)
        {
            condiciones += " AND h.proveedor_id = @p";
            parametros.Add(("@p", proveedor));
        }

        if (filtro.ConceptoId is { } concepto)
        {
            condiciones += " AND h.concepto_id = @c";
            parametros.Add(("@c", concepto));
        }

        if (filtro.Desde is { } desde)
        {
            condiciones += " AND h.creado_en >= @desde";
            parametros.Add(("@desde", Utiles.Truncar(desde)));
        }

        if (filtro.Hasta is { } hasta)
        {
            condiciones += " AND h.creado_en <= @hasta";
            parametros.Add(("@hasta", Utiles.Truncar(hasta)));
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_costo_historial h " + condiciones, ct, [.. parametros]);
        var filas = await sql.ListarAsync(
            "SELECT h.id, h.proveedor_id, h.concepto_id, h.costo_unitario, r.id, r.folio, r.compra_id, h.creado_en, h.corregido FROM (SELECT * FROM com_costo_historial h " + condiciones
            + " ORDER BY h.creado_en DESC, h.id DESC LIMIT @n OFFSET @o) h JOIN com_recepcion_linea rl ON rl.id = h.recepcion_linea_id JOIN com_recepcion r ON r.id = rl.recepcion_id ORDER BY h.creado_en DESC, h.id DESC",
            l => (Id: l.GetGuid(0), Proveedor: l.GetGuid(1), Concepto: l.GetGuid(2), Costo: l.GetDecimal(3), Recepcion: new RecepcionDeCosto(l.GetGuid(4), l.GetString(5), l.GetGuid(6)), Fecha: ComandosSql.Fecha(l, 7), Corregido: l.GetBoolean(8)),
            ct, [.. parametros, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. filas.Select(f => f.Concepto).Distinct()], ct);
        var proveedores = new Dictionary<Guid, PersonaDto>();
        foreach (var id in filas.Select(f => f.Proveedor).Distinct())
        {
            proveedores[id] = new PersonaDto(id, (await terceros.ObtenerAsync(sesion.EmpresaId, id, ct))?.Nombre ?? string.Empty);
        }

        return Resultado.Correcto(
            new PaginaDeDatos<CostoHistorialDto>(
                [.. filas.Select(f => new CostoHistorialDto(
                    f.Id, proveedores[f.Proveedor], f.Concepto, nombres.TryGetValue(f.Concepto, out var c) ? c.Codigo : string.Empty, c?.Nombre ?? string.Empty, f.Costo, f.Recepcion, f.Fecha, f.Corregido))],
                pagina.Pagina, pagina.Tamano, total));
    }
}

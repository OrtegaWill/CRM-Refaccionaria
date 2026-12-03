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

        // El historial es de la empresa, pero cada fila nace de una recepción de una sucursal: se lee la de la sesión.
        const string Desde =
            "FROM com_costo_historial h JOIN com_recepcion_linea rl ON rl.id = h.recepcion_linea_id JOIN com_recepcion r ON r.id = rl.recepcion_id "
            + "WHERE h.empresa_id = @e AND r.sucursal_id = @s AND (@p IS NULL OR h.proveedor_id = @p) AND (@c IS NULL OR h.concepto_id = @c) AND (@desde IS NULL OR h.creado_en >= @desde) AND (@hasta IS NULL OR h.creado_en <= @hasta) ";
        (string, object?)[] p =
        [
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@p", filtro.ProveedorId), ("@c", filtro.ConceptoId),
            ("@desde", filtro.Desde is { } a ? Utiles.Truncar(a) : null), ("@hasta", filtro.Hasta is { } b ? Utiles.Truncar(b) : null),
        ];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) " + Desde, ct, p);
        var filas = await sql.ListarAsync(
            "SELECT h.id, h.proveedor_id, h.concepto_id, h.costo_unitario, r.id, r.folio, r.compra_id, h.creado_en, h.corregido " + Desde + "ORDER BY h.creado_en DESC, h.id DESC LIMIT @n OFFSET @o",
            l => (Id: l.GetGuid(0), Proveedor: l.GetGuid(1), Concepto: l.GetGuid(2), Costo: l.GetDecimal(3), Recepcion: new RecepcionDeCosto(l.GetGuid(4), l.GetString(5), l.GetGuid(6)), Fecha: ComandosSql.Fecha(l, 7), Corregido: l.GetBoolean(8)),
            ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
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

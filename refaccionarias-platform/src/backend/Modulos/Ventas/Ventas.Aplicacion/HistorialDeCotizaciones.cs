using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// La sección de cotizaciones de la vista única del cliente (SPEC-VEN-002 §5.1, <c>ISeccionHistorialTercero</c>): de lo más reciente a lo más antiguo, de la empresa y la sucursal de la sesión.
/// Con la misma visibilidad que la consulta: sin <c>ven.cotizacion.consultar_todas</c> solo las del propio usuario (criterio 7).
/// </summary>
public sealed class HistorialDeCotizaciones(ComandosSql sql, IContextoOperacion contexto, IPermisos permisos) : ISeccionHistorialTercero
{
    public string Modulo => DeclaracionVentas.Codigo;

    public string Titulo => "Cotizaciones";

    public string PermisoRequerido => PermisosDeVentas.CotizacionCrear;

    public async Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var condicion = "empresa_id = @e AND sucursal_id = @s AND cliente_id = @t AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta)";
        var parametros = new List<(string, object?)> { ("@e", empresaId), ("@s", sesion.SucursalId), ("@t", terceroId), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime) };
        if (empresaId != sesion.EmpresaId)
        {
            return new PaginaDeSeccion(0, []);
        }

        if (!await permisos.TieneAsync(PermisosDeVentas.CotizacionConsultarTodas, cancelacion))
        {
            condicion += " AND creado_por = @propio";
            parametros.Add(("@propio", sesion.UsuarioId));
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ven_cotizacion WHERE {condicion}", cancelacion, [.. parametros]);
        var filas = await sql.ListarAsync(
            "SELECT c.id, c.folio, c.creado_en, c.vigente_hasta, c.total, c.estado FROM ven_cotizacion c "
            + $"JOIN (SELECT id FROM ven_cotizacion WHERE {condicion} ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @o) p ON p.id = c.id ORDER BY c.creado_en DESC, c.id DESC",
            l => new ElementoDeHistorial(
                "cotizacion", l.GetGuid(0), l.GetString(1), ComandosSql.Fecha(l, 2), $"Vigente hasta {DateOnly.FromDateTime(l.GetDateTime(3)):dd/MM/yyyy}", l.GetDecimal(4), l.GetString(5)),
            cancelacion, [.. parametros, ("@n", tamano), ("@o", new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar)]);
        return new PaginaDeSeccion(total, filas);
    }
}

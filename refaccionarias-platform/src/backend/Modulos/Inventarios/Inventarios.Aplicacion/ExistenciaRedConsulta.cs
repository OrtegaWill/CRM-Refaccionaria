using System.Globalization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// La existencia de otras sucursales (SPEC-INV-003 §5.3, FR-INV-016; IT-452): <c>GET /inv/existencia-red</c> y el contrato <see cref="IExistenciaEnRed"/>. Todo se acota a la empresa y
/// la sucursal de la sesión (BR-CORE-001 y 002); nunca devuelve la sucursal propia ni costos. <c>disponible</c> (la cantidad exacta) solo va con
/// <c>inv.existencia.consultar_red_cantidad</c>. Sin umbral (<c>inv.red.minutos_atraso</c>, pendiente de dato) el dato siempre es <c>vigente</c>. El tiempo entre sucursales no se calcula ni se promete.
/// </summary>
public sealed class ConsultarExistenciaRed(ComandosSql sql, IConceptos conceptos, ISucursales sucursales, IPermisos permisos, IParametros parametros, IReloj reloj, IContextoOperacion contexto) : IExistenciaEnRed
{
    public const string ParametroDeAtraso = "inv.red.minutos_atraso";

    public Task<IReadOnlyList<ExistenciaEnRedDeConcepto>> ConsultarAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion) =>
        ConsultarAsync(conceptoIds, null, cancelacion);

    /// <summary>Con <paramref name="sucursalOrigenId"/> solo esa sucursal; la propia nunca aparece.</summary>
    public async Task<IReadOnlyList<ExistenciaEnRedDeConcepto>> ConsultarAsync(IReadOnlyCollection<Guid> conceptoIds, Guid? sucursalOrigenId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var sesion = contexto.SesionRequerida;
        var ids = conceptoIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, ids, cancelacion);
        ids = [.. ids.Where(resumenes.ContainsKey)];
        if (ids.Count == 0)
        {
            return [];
        }

        var condicion = "empresa_id = @e AND sucursal_id = @s AND sucursal_origen_id <> @s AND concepto_id IN (" + string.Join(", ", ids.Select((_, i) => $"@c{i}")) + ")";
        List<(string, object?)> pars = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((c, i) => ($"@c{i}", (object?)c))];
        if (sucursalOrigenId is { } origen)
        {
            condicion += " AND sucursal_origen_id = @o";
            pars.Add(("@o", origen));
        }

        var filas = await sql.ListarAsync(
            "SELECT concepto_id, sucursal_origen_id, disponible, fecha_corte FROM inv_existencia_red WHERE " + condicion + " ORDER BY concepto_id, sucursal_origen_id",
            l => (Concepto: l.GetGuid(0), Origen: l.GetGuid(1), Disponible: l.GetDecimal(2), Corte: ComandosSql.Fecha(l, 3)), cancelacion, [.. pars]);

        var veCantidad = await permisos.TieneAsync(PermisosDeInventarios.ExistenciaConsultarRedCantidad, cancelacion);
        var umbral = await UmbralDeAtrasoAsync(cancelacion);
        var ahora = reloj.Ahora;
        var nombres = new Dictionary<Guid, SucursalConsultada?>();
        foreach (var informante in filas.Select(f => f.Origen).Distinct())
        {
            nombres[informante] = await sucursales.ConsultarAsync(sesion.EmpresaId, informante, cancelacion);
        }

        var resultado = new List<ExistenciaEnRedDeConcepto>();
        foreach (var id in ids)
        {
            var r = resumenes[id];
            var delConcepto = filas
                .Where(f => f.Concepto == id && nombres[f.Origen] is { Estado: not EstadoSucursal.Baja })
                .Select(f =>
                {
                    var minutos = Math.Max((int)Math.Floor((ahora - f.Corte).TotalMinutes), 0);
                    return new SucursalConExistencia(
                        f.Origen, nombres[f.Origen]!.Nombre, f.Disponible > 0, veCantidad ? Utiles.Cuatro(f.Disponible) : null, f.Corte, minutos, umbral is { } u && minutos > u ? "atrasado" : "vigente");
                })
                .ToList();
            resultado.Add(new ExistenciaEnRedDeConcepto(id, r.Codigo, r.Nombre, delConcepto.Any(s => s.HayExistencia), delConcepto));
        }

        return resultado;
    }

    /// <summary>Un concepto por identificador: <c>core.no_existe</c> si no es de la empresa.</summary>
    public async Task<Resultado<ExistenciaEnRedDeConcepto>> ObtenerAsync(Guid conceptoId, Guid? sucursalOrigenId, CancellationToken cancelacion)
    {
        var lista = await ConsultarAsync([conceptoId], sucursalOrigenId, cancelacion);
        return lista.Count == 0 ? Resultado.Fallo<ExistenciaEnRedDeConcepto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(lista[0]);
    }

    /// <summary>Los conceptos que cumplen el texto y que otra sucursal informa, de a una página.</summary>
    public async Task<PaginaDeDatos<ExistenciaEnRedDeConcepto>> BuscarAsync(string q, Guid? sucursalOrigenId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var sesion = contexto.SesionRequerida;
        var ids = await conceptos.BuscarIdsAsync(sesion.EmpresaId, q, null, ConsultarExistencias.TopeDeFiltroDeConceptos, cancelacion);
        if (ids.Count == 0)
        {
            return new PaginaDeDatos<ExistenciaEnRedDeConcepto>([], pagina.Pagina, pagina.Tamano, 0);
        }

        var condicion = "empresa_id = @e AND sucursal_id = @s AND sucursal_origen_id <> @s AND concepto_id IN (" + string.Join(", ", ids.Select((_, i) => $"@c{i}")) + ")";
        List<(string, object?)> pars = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((c, i) => ($"@c{i}", (object?)c))];
        if (sucursalOrigenId is { } origen)
        {
            condicion += " AND sucursal_origen_id = @o";
            pars.Add(("@o", origen));
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(DISTINCT concepto_id) FROM inv_existencia_red WHERE " + condicion, cancelacion, [.. pars]);
        var pagina_ids = await sql.ListarAsync(
            "SELECT DISTINCT concepto_id FROM inv_existencia_red WHERE " + condicion + " ORDER BY concepto_id LIMIT @n OFFSET @o2", l => l.GetGuid(0), cancelacion,
            [.. pars, ("@n", pagina.Tamano), ("@o2", pagina.Saltar)]);
        return new PaginaDeDatos<ExistenciaEnRedDeConcepto>(await ConsultarAsync(pagina_ids, sucursalOrigenId, cancelacion), pagina.Pagina, pagina.Tamano, total);
    }

    private async Task<int?> UmbralDeAtrasoAsync(CancellationToken cancelacion)
    {
        var parametro = await parametros.ObtenerAsync(ParametroDeAtraso, cancelacion);
        return parametro.EsCorrecto && int.TryParse(parametro.Valor.Valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutos) && minutos > 0 ? minutos : null;
    }
}

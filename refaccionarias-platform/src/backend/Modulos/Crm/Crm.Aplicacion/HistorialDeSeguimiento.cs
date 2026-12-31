using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>
/// La sección «Seguimiento» de la vista única del tercero (SPEC-CRM-001 §6.1 punto 9): interacciones y tareas de la empresa y la sucursal de la sesión (DEC-209, BR-CORE-002), de la más reciente a la más antigua, con un límite en cada rama
/// y desempate por <c>id</c>. Solo para quien tiene <c>crm.actividad.registrar</c>. Los textos se recortan a 200 caracteres.
/// </summary>
public sealed class HistorialDeSeguimiento(ComandosSql sql, IZonaDeLaSucursal zona, IReloj reloj, IContextoOperacion contexto) : ISeccionHistorialTercero
{
    private const int Recorte = 200;

    private sealed record Renglon(string Clase, Guid Id, string? Folio, DateTimeOffset Fecha, string Texto, string? Detalle, string Estado, DateOnly? FechaCompromiso);

    public string Modulo => DeclaracionCrm.Codigo;

    public string Titulo => "Seguimiento";

    public string PermisoRequerido => PermisosDeCrm.ActividadRegistrar;

    public async Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        if (empresaId != sesion.EmpresaId)
        {
            return new PaginaDeSeccion(0, []);
        }

        var saltar = new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar;
        var d = desde is { } a ? Utiles.Truncar(a) : (DateTimeOffset?)null;
        var h = hasta is { } b ? Utiles.Truncar(b) : (DateTimeOffset?)null;
        var p = new (string, object?)[] { ("@e", empresaId), ("@s", sesion.SucursalId), ("@t", terceroId), ("@desde", d), ("@hasta", h) };
        const string FiltroI = "empresa_id = @e AND sucursal_id = @s AND tercero_id = @t AND (@desde IS NULL OR momento >= @desde) AND (@hasta IS NULL OR momento <= @hasta)";
        const string FiltroT = "empresa_id = @e AND sucursal_id = @s AND tercero_id = @t AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en <= @hasta)";
        var total = (int)await sql.ContarAsync($"SELECT (SELECT COUNT(*) FROM crm_interaccion WHERE {FiltroI}) + (SELECT COUNT(*) FROM crm_tarea WHERE {FiltroT})", cancelacion, p);
        var renglones = await sql.ListarAsync(
            $"(SELECT 'interaccion' AS clase, id, relacionado_folio AS folio, momento AS fecha, tipo AS texto, resumen AS detalle, 'registrada' AS estado, NULL AS compromiso FROM crm_interaccion WHERE {FiltroI} "
            + "ORDER BY momento DESC, id DESC LIMIT @lim) UNION ALL "
            + $"(SELECT 'tarea', id, relacionado_folio, creado_en, asunto, resultado, estado, fecha_compromiso FROM crm_tarea WHERE {FiltroT} ORDER BY creado_en DESC, id DESC LIMIT @lim) "
            + "ORDER BY fecha DESC, id DESC LIMIT @n OFFSET @sal",
            l => new Renglon(l.GetString(0), l.GetGuid(1), Utiles.TextoONulo(l, 2), Utiles.Fecha(l, 3), l.GetString(4), Utiles.TextoONulo(l, 5), l.GetString(6), Utiles.DiaONulo(l, 7)),
            cancelacion, [.. p, ("@lim", (long)saltar + tamano), ("@n", tamano), ("@sal", saltar)]);
        var hoy = await zona.FechaLocalAsync(reloj.Ahora, cancelacion);
        return new PaginaDeSeccion(total, [.. renglones.Select(r => Elemento(r, hoy))]);
    }

    private static ElementoDeHistorial Elemento(Renglon r, DateOnly hoy)
    {
        if (r.Clase == "interaccion")
        {
            var etiqueta = char.ToUpperInvariant(r.Texto[0]) + r.Texto[1..];
            return new ElementoDeHistorial("interaccion", r.Id, r.Folio, r.Fecha, $"{etiqueta}: {ReglasDeSeguimiento.Recortar(r.Detalle ?? string.Empty, Recorte)}", null, "registrada");
        }

        var para = r.FechaCompromiso!.Value;
        var resumen = $"Tarea: {r.Texto}. Para el {para.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
        if (r.Estado == ReglasDeSeguimiento.Cerrada && r.Detalle is not null)
        {
            resumen += ". " + ReglasDeSeguimiento.Recortar(r.Detalle, Recorte);
        }

        var estado = r.Estado == ReglasDeSeguimiento.Cerrada ? "cerrada" : para < hoy ? "vencida" : "abierta";
        return new ElementoDeHistorial("tarea", r.Id, r.Folio, r.Fecha, resumen, null, estado);
    }
}

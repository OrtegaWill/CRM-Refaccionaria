using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Terceros.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

/// <summary><see cref="ICriteriosDeSegmento"/> (SPEC-CRM-002 §6.6; BR-CORE-001). Solo lectura, de la empresa pedida (como `ITerceros`, sin sesión: la usan también las tareas programadas), sin bloqueos.</summary>
public sealed class CriteriosDeSegmentoEnProceso(ComandosSql sql) : ICriteriosDeSegmento
{
    private const int TopeDePagina = 200;
    private static readonly string[] RolesAdmitidos = ["cliente", "proveedor", "prospecto"];

    public async Task<Resultado<PaginaDeTercerosDeSegmento>> ListarAsync(Guid empresaId, CriteriosDeTer criterios, int saltar, int tomar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(criterios);
        var armado = Armar(criterios, saltar, tomar, empresaId, validarSaltar: true);
        if (armado.Error is { } error)
        {
            return Resultado.Fallo<PaginaDeTercerosDeSegmento>(error);
        }

        var (donde, parametros) = (armado.Donde, armado.Parametros);
        var total = await sql.ContarAsync($"SELECT COUNT(*) FROM ter_tercero t WHERE {donde}", cancelacion, [.. parametros]);
        var elementos = await sql.ListarAsync(
            $"SELECT t.id, t.nombre FROM ter_tercero t WHERE {donde} ORDER BY t.nombre, t.id LIMIT {tomar} OFFSET {saltar}",
            l => new TerceroDeSegmento(l.GetGuid(0), l.GetString(1)), cancelacion, [.. parametros]);
        return Resultado.Correcto(new PaginaDeTercerosDeSegmento((int)total, elementos));
    }

    public async Task<Resultado<LoteDeTercerosDeSegmento>> ListarDespuesDeAsync(Guid empresaId, CriteriosDeTer criterios, Guid? despuesDeId, int tomar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(criterios);
        var armado = Armar(criterios, 0, tomar, empresaId, validarSaltar: false);
        if (armado.Error is { } error)
        {
            return Resultado.Fallo<LoteDeTercerosDeSegmento>(error);
        }

        var donde = armado.Donde;
        var parametros = armado.Parametros;
        if (despuesDeId is { } llave)
        {
            donde += " AND t.id > @d";
            parametros.Add(("@d", llave));
        }

        // Se pide uno de más para saber si hay otro lote sin contar.
        var filas = await sql.ListarAsync(
            $"SELECT t.id, t.nombre FROM ter_tercero t WHERE {donde} ORDER BY t.id LIMIT {tomar + 1}",
            l => new TerceroDeSegmento(l.GetGuid(0), l.GetString(1)), cancelacion, [.. parametros]);
        var hayMas = filas.Count > tomar;
        var elementos = hayMas ? filas.Take(tomar).ToList() : filas;
        return Resultado.Correcto(new LoteDeTercerosDeSegmento(elementos, hayMas ? elementos[^1].TerceroId : null));
    }

    private static (ErrorRegla? Error, string Donde, List<(string, object?)> Parametros) Armar(CriteriosDeTer criterios, int saltar, int tomar, Guid empresaId, bool validarSaltar)
    {
        var errores = new List<DetalleError>();
        if (validarSaltar && saltar < 0)
        {
            errores.Add(new DetalleError("saltar", "No puede ser negativo."));
        }

        if (tomar is < 1 or > TopeDePagina)
        {
            errores.Add(new DetalleError("tomar", $"Va de 1 a {TopeDePagina}."));
        }

        if (criterios.Roles?.Any(r => !RolesAdmitidos.Contains(r)) == true)
        {
            errores.Add(new DetalleError("roles", "Cada rol debe ser «cliente», «proveedor» o «prospecto»."));
        }

        if (errores.Count > 0)
        {
            return (ErroresTerceros.DatosInvalidos(errores), string.Empty, []);
        }

        var donde = "t.empresa_id = @e AND t.es_publico_general = 0 AND t.estado = 'activo'";
        var parametros = new List<(string, object?)> { ("@e", empresaId) };
        if (criterios.Clasificaciones is { Count: > 0 } clasificaciones)
        {
            donde += $" AND t.clasificacion_id IN ({Utiles.ListaDeParametros("@c", clasificaciones.Count)})";
            parametros.AddRange(Utiles.Parametros("@c", clasificaciones.Distinct()).Select(p => (p.Item1, p.Item2)));
        }

        if (criterios.Roles is { Count: > 0 } roles)
        {
            donde += $" AND EXISTS (SELECT 1 FROM ter_tercero_rol r WHERE r.tercero_id = t.id AND r.empresa_id = @e AND r.rol IN ({Utiles.ListaDeParametros("@r", roles.Count)}))";
            parametros.AddRange(Utiles.Parametros("@r", roles.Distinct()).Select(p => (p.Item1, p.Item2)));
        }

        if (criterios.ConUnidades is { } con)
        {
            donde += (con ? " AND EXISTS" : " AND NOT EXISTS")
                + " (SELECT 1 FROM ter_unidad_propietario p JOIN ter_unidad u ON u.id = p.unidad_id AND u.empresa_id = @e "
                + "WHERE p.tercero_id = t.id AND p.empresa_id = @e AND p.hasta IS NULL AND u.estado = 'activa')";
        }

        return (null, donde, parametros);
    }
}

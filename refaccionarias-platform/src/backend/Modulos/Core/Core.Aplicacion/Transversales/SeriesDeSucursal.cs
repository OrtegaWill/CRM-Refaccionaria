using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>
/// Crea las series de folio que le faltan a una sucursal (DEC-143, punto 1): las de <see cref="SeriesDeFolio.Catalogo"/>, con el prefijo de
/// la regla y 6 dígitos. No toca ninguna que ya exista (ni renumera), y si el prefijo ya lo usa otra serie de la empresa elige otro libre: así
/// actualizar una instalación anterior, con series hechas a mano o con un código de sucursal largo, nunca falla. Dentro de la transacción de quien llama.
/// </summary>
public sealed class SeriesDeSucursal(ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private const int IntentosPorPrefijo = 50;

    /// <summary>Crea las faltantes cuyo tipo cumple <paramref name="filtro"/> (todas si es nulo). Devuelve cuántas creó.</summary>
    public async Task<int> CompletarAsync(Guid sucursalId, Func<string, bool>? filtro, CancellationToken cancelacion)
    {
        var sucursal = (await sql.ListarAsync(
            "SELECT empresa_id, codigo FROM core_sucursal WHERE id = @s", l => (EmpresaId: l.GetGuid(0), Codigo: l.GetString(1)), cancelacion, ("@s", sucursalId))).SingleOrDefault();
        if (sucursal == default)
        {
            return 0;
        }

        var deseadas = SeriesDeFolio.Catalogo.Where(c => filtro is null || filtro(c.Tipo)).ToList();
        if ((await FaltantesAsync(sucursalId, deseadas, cancelacion)).Count == 0)
        {
            return 0;
        }

        // Una sola creación de series a la vez por empresa: dos sucursales o dos peticiones no eligen el mismo prefijo.
        _ = await sql.ListarAsync("SELECT id FROM core_empresa WHERE id = @e FOR UPDATE", l => l.GetGuid(0), cancelacion, ("@e", sucursal.EmpresaId));
        var faltantes = await FaltantesAsync(sucursalId, deseadas, cancelacion);
        var usados = (await sql.ListarAsync("SELECT prefijo FROM core_serie_folio WHERE empresa_id = @e", l => l.GetString(0), cancelacion, ("@e", sucursal.EmpresaId))).ToHashSet(StringComparer.Ordinal);
        var ahora = reloj.Ahora;
        foreach (var (tipo, letra) in faltantes)
        {
            var prefijo = ElegirPrefijo(sucursal.Codigo, letra, usados);
            _ = usados.Add(prefijo);
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, folios_emitidos, activa, creado_en, version) "
                + "VALUES (@id, @e, @s, @t, @p, 1, @l, 0, 1, @ahora, 1)",
                cancelacion, ("@id", identificadores.Nuevo()), ("@e", sucursal.EmpresaId), ("@s", sucursalId), ("@t", tipo), ("@p", prefijo), ("@l", (object?)SeriesDeFolio.LongitudPorOmision), ("@ahora", ahora));
        }

        return faltantes.Count;
    }

    private async Task<List<(string Tipo, char Letra)>> FaltantesAsync(Guid sucursalId, List<(string Tipo, char Letra)> deseadas, CancellationToken cancelacion)
    {
        var existentes = (await sql.ListarAsync("SELECT tipo_documento FROM core_serie_folio WHERE sucursal_id = @s", l => l.GetString(0), cancelacion, ("@s", sucursalId))).ToHashSet(StringComparer.Ordinal);
        return [.. deseadas.Where(d => !existentes.Contains(d.Tipo))];
    }

    private static string ElegirPrefijo(string codigo, char letra, HashSet<string> usados)
    {
        for (var intento = 0; intento < IntentosPorPrefijo; intento++)
        {
            var candidato = SeriesDeFolio.Prefijo(codigo, letra, intento);
            if (!usados.Contains(candidato))
            {
                return candidato;
            }
        }

        throw new InvalidOperationException("No se encontró un prefijo libre para la serie (SPEC-CORE-002 §6.2).");
    }
}

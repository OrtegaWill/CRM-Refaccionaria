using Plataforma.Compartido.Datos;

namespace Plataforma.Fiscal.Aplicacion.Proveedores;

/// <summary>
/// Candado 3 del simulador (SPEC-FIS-001 §6.1 punto 8): todo lo que timbra el simulador lleva <c>ambiente = 'simulado'</c>, y un servidor fuera de los entornos de desarrollo y
/// pruebas no arranca si la base tiene un comprobante así. Revisa la base completa, sin empresa ni sucursal: corre al arrancar, sin sesión, y basta uno en cualquier empresa.
/// </summary>
public static class VerificacionDeComprobantesSimulados
{
    public static async Task<IReadOnlyList<string>> ProblemasAsync(ComandosSql sql, string? nombreDelEntorno, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (VerificacionDeProveedores.EsEntornoDeDesarrollo(nombreDelEntorno))
        {
            return [];
        }

        var hay = await sql.EscalarAsync("SELECT 1 FROM fis_comprobante WHERE ambiente = @a LIMIT 1", cancelacion, ("@a", AmbientesFiscales.Simulado));
        return hay is null
            ? []
            : [$"La base tiene comprobantes del ambiente «{AmbientesFiscales.Simulado}», que solo existen en desarrollo y pruebas; no puede usarse en el entorno '{nombreDelEntorno}' (SPEC-FIS-001 §6.1 punto 8, candado 3)."];
    }
}

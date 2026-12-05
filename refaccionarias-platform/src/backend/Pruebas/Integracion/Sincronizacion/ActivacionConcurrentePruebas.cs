using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-157, hallazgo 2 de la auditoría de núcleo (SPEC-SYN-001 §7, BR-SYN-002, DEC-094): el tope de cinco intentos fallidos por origen
/// aguanta peticiones simultáneas. Datos ficticios.
/// </summary>
public sealed class ActivacionConcurrentePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task DEC_094_veinte_intentos_fallidos_simultaneos_del_mismo_origen_solo_dejan_probar_cinco()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await e.AdministradorAsync();
        using var pc = new PcDePrueba(Guid.NewGuid(), EscenarioSincronizacion.NuevaClave());

        for (var ronda = 0; ronda < 3; ronda++)
        {
            var respuestas = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => e.ActivarAsync("00000000", pc))));

            Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado));
            // Solo cinco de la ronda; los de rondas de más de 30 minutos ya se purgaron (DEC-212, N-07).
            var hora = e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(5, await e.ContarAsync("syn_intento_activacion", $"ocurrido_en = '{hora}'"));
            e.Reloj.Avanzar(TimeSpan.FromMinutes(16));
        }
    }
}

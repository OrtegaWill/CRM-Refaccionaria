using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// AC-SYN-03 (FR-SYN-002, NFR-DIS-01): enrolar sin internet. La prueba no corta la red de la máquina: comprueba que el enrolamiento lo resuelve entero el servidor de la
/// sucursal con su base. Todo cliente HTTP creado por la fábrica falla y se cuenta, y los ensamblados de SYN no referencian clientes de red. Datos ficticios.
/// </summary>
public sealed class ActivacionSinInternetPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed class Salidas
    {
        public int Intentos;
    }

    private sealed class SinInternet(Salidas salidas) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref salidas.Intentos);
            throw new HttpRequestException("Sin internet (prueba AC-SYN-03).");
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_03_sin_internet_el_administrador_genera_el_codigo_y_la_terminal_queda_activa()
    {
        var salidas = new Salidas();
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, servicios: s => s.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => new SinInternet(salidas))));
        var token = await e.AdministradorAsync();

        using var pc = await e.NuevaPcActivaAsync(token, "Caja sin internet");

        var registrada = await e.ObtenerAsync(EscenarioSincronizacion.RutaDe(pc.Id.ToString()), token);
        Assert.Equal("activa", registrada.Propiedad("estado"));
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarConPcAsync("ana", await e.PruebaAsync(pc), pc.Id.ToString());
        Assert.True(sesion.Estado == HttpStatusCode.OK, "AC-SYN-03: " + sesion.Texto);
        Assert.Equal(0, salidas.Intentos);

        var ensamblados = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name!.StartsWith("Plataforma.Sincronizacion.", StringComparison.Ordinal)).ToList();
        Assert.True(ensamblados.Count >= 3, "AC-SYN-03: no se cargaron los ensamblados de SYN");
        string[] deRed = ["System.Net.Http", "System.Net.Sockets", "System.Net.NameResolution", "System.Net.Mail"];
        Assert.Empty(ensamblados.SelectMany(a => a.GetReferencedAssemblies().Where(r => deRed.Contains(r.Name)).Select(r => $"{a.GetName().Name} -> {r.Name}")));
    }
}

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Infraestructura;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// Entre la sucursal y la red simulada (IT-625): anota el <c>desde</c> de cada <c>GET /cambios</c> y, si <see cref="Pagina"/> devuelve un cuerpo, contesta
/// con él en lugar del central (para las respuestas que el central real nunca da). <see cref="FallarEnLlamada"/> contesta 503 en esa llamada a cambios.
/// </summary>
internal sealed class CambiosAnotados(HttpMessageHandler red) : DelegatingHandler(red)
{
    public ConcurrentQueue<long> Desde { get; } = new();

    public Func<string?>? Pagina { get; set; }

    public int? FallarEnLlamada { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.RequestUri!.AbsolutePath.EndsWith("/cambios", StringComparison.Ordinal))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var consulta = request.RequestUri.Query.TrimStart('?').Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
        Desde.Enqueue(long.Parse(consulta["desde"], CultureInfo.InvariantCulture));
        if (FallarEnLlamada == Desde.Count)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }

        return Pagina?.Invoke() is { } cuerpo
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") }
            : await base.SendAsync(request, cancellationToken);
    }
}

/// <summary>
/// IT-625 (SPEC-SYN-002 §8.8): la sucursal sigue <c>siguiente</c> al bajar cambios. El central corta la página por bytes (IT-617) con un tope chico,
/// así cada página trae menos que <c>limite</c>. Central y sucursal en dos bases; literales propios (L4); datos ficticios.
/// </summary>
public sealed class PaginasDeCambiosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string TipoDePrueba = "prueba.registro.actualizado";

    // ~430 bytes por cuerpo: con el tope de 1000 bytes caben dos por página; cinco cambios salen en páginas de 2, 2 y 1.
    private static readonly string Datos = "{\"nombre\":\"Registro ficticio\",\"relleno\":\"" + new string('r', 400) + "\"}";

    private sealed record Pareja(SucursalEnlazada E, EstadoDeCambiosDePrueba Estado, CambiosAnotados Red) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => E.DisposeAsync();
    }

    private async Task<Pareja> CrearAsync()
    {
        var estado = new EstadoDeCambiosDePrueba();
        CambiosAnotados? anotados = null;
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, central: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:CambiosYOrdenes:BytesPorPaginaMaximo"] = "1000" },
            serviciosSucursal: s =>
            {
                var red = ((IManejadorDelCentral)s.Last(d => d.ServiceType == typeof(IManejadorDelCentral)).ImplementationInstance!).Manejador;
                anotados = new CambiosAnotados(red);
                s.AddSingleton<IManejadorDelCentral>(new ManejadorDePrueba(anotados));
                s.AddScoped<IAplicadorDeCambio>(p => new AplicadorDeCambioDePrueba(estado, p.GetRequiredService<IConexionOperacion>()));
            });
        await e.Sucursal.EjecutarAsync(AplicadorDeCambioDePrueba.Tabla);
        return new Pareja(e, estado, anotados!);
    }

    private static async Task RegistrarAsync(Pareja p, int cuantos)
    {
        for (var i = 0; i < cuantos; i++)
        {
            await using var alcance = p.E.Central.Servicios.CreateAsyncScope();
            var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
            var registro = alcance.ServiceProvider.GetRequiredService<IRegistroDeCambios>();
            _ = await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await registro.RegistrarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, TipoDePrueba, 1, Datos, ct)), CancellationToken.None);
        }
    }

    private static Task<VueltaDeCambios> BajarAsync(Pareja p) => p.E.EnAlcanceAsync(s => s.GetRequiredService<BajarCambios>().EjecutarAsync(CancellationToken.None));

    private static Task<long> EnlaceAsync(Pareja p, string columna) => p.E.EnSucursalAsync($"SELECT COALESCE({columna}, 0) FROM syn_enlace WHERE vigente = 1");

    private static Task<long> DetenidosAsync(Pareja p) => p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND cambios_detenidos IS NOT NULL");

    private static async Task<Pareja> ConCambiosAvisadosAsync(Pareja p, int cuantos)
    {
        await RegistrarAsync(p, cuantos);
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(1, await EnlaceAsync(p, "hay_cambios"));
        return p;
    }

    [Fact(Timeout = 180_000)]
    public async Task IT625_1_paginas_cortas_con_siguiente_se_bajan_todas_en_una_vuelta_y_solo_entonces_se_apaga_hay_cambios()
    {
        await using var p = await ConCambiosAvisadosAsync(await CrearAsync(), 5);

        Assert.Equal(VueltaDeCambios.Aplicados, await BajarAsync(p));

        Assert.Equal([0L, 2L, 4L], p.Red.Desde); // cada página desde el cursor aplicado: ni salta ni repite
        Assert.Equal([1L, 2L, 3L, 4L, 5L], p.Estado.Aplicados.Select(a => a.Cursor));
        Assert.Equal(5, await EnlaceAsync(p, "cursor_cambios"));
        Assert.Equal(0, await EnlaceAsync(p, "hay_cambios"));
        Assert.Equal(0, await DetenidosAsync(p));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT625_2_un_cambio_que_detiene_en_la_segunda_pagina_conserva_la_primera_y_la_vuelta_siguiente_sigue_desde_el_cursor()
    {
        await using var p = await ConCambiosAvisadosAsync(await CrearAsync(), 5);
        p.Estado.FallarEnCursor = 3;

        Assert.Equal(VueltaDeCambios.Detenida, await BajarAsync(p));
        Assert.Equal(2, await EnlaceAsync(p, "cursor_cambios"));
        Assert.Equal(2, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM prueba_cambio"));
        Assert.Equal(1, await DetenidosAsync(p));
        Assert.Equal(1, await EnlaceAsync(p, "hay_cambios"));

        p.Estado.FallarEnCursor = null;
        Assert.Equal(VueltaDeCambios.Aplicados, await BajarAsync(p));
        Assert.Equal([0L, 2L, 2L, 4L], p.Red.Desde);
        Assert.Equal(5, await EnlaceAsync(p, "cursor_cambios"));
        Assert.Equal(0, await DetenidosAsync(p));
        Assert.Equal(0, await EnlaceAsync(p, "hay_cambios"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT625_3_falla_de_red_a_media_paginacion_conserva_lo_aplicado_y_la_vuelta_siguiente_sigue_desde_el_cursor()
    {
        await using var p = await ConCambiosAvisadosAsync(await CrearAsync(), 5);
        p.Red.FallarEnLlamada = 2;

        Assert.Equal(VueltaDeCambios.Falla, await BajarAsync(p));
        Assert.Equal(2, await EnlaceAsync(p, "cursor_cambios"));
        Assert.Equal(1, await EnlaceAsync(p, "hay_cambios"));

        Assert.Equal(VueltaDeCambios.Aplicados, await BajarAsync(p));
        Assert.Equal([0L, 2L, 2L, 4L], p.Red.Desde);
        Assert.Equal(5, await EnlaceAsync(p, "cursor_cambios"));
        Assert.Equal(0, await EnlaceAsync(p, "hay_cambios"));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("{\"cambios\":[],\"siguiente\":7}")]
    [InlineData("{\"cambios\":[]}")]
    public async Task IT625_4_D2_D3_siguiente_con_pagina_vacia_o_sin_la_propiedad_falla_sin_girar_y_no_apaga_hay_cambios(string pagina)
    {
        await using var p = await ConCambiosAvisadosAsync(await CrearAsync(), 1);
        p.Red.Pagina = () => pagina;
        p.Red.FallarEnLlamada = 2; // si la vuelta pidiera otra página, sale de forma limpia y la prueba lo ve

        Assert.Equal(VueltaDeCambios.Falla, await BajarAsync(p));
        Assert.Single(p.Red.Desde);
        Assert.Equal(0, await EnlaceAsync(p, "cursor_cambios"));
        Assert.Equal(1, await EnlaceAsync(p, "hay_cambios"));
    }
}

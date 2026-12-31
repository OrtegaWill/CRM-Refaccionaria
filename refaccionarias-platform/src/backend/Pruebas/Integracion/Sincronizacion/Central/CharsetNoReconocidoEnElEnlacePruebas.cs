using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Anfitrion.Central;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-1420 (catalogo-api §1): en las rutas del enlace que leen el cuerpo directo (línea base, partes, conciliaciones y resultado de orden), un
/// <c>charset</c> que no se reconoce responde 400 sin error en el registro y <c>utf-8</c> se atiende. Literales propios (L4). Datos ficticios.
/// </summary>
public sealed class CharsetNoReconocidoEnElEnlacePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Linea = Guid.Parse("00000000-0000-7000-8000-0000000c1420");

    /// <summary>Los errores que registra el canal del central, que es quien convierte una excepción sin capturar en 500.</summary>
    private sealed class RegistroDelCanal : ILogger<CanalDelCentral>
    {
        public ConcurrentQueue<string> Errores { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Errores.Enqueue(formatter(state, exception) + " " + exception?.GetType().Name);
            }
        }
    }

    private static async Task<(HttpStatusCode Estado, string Texto)> EnviarAsync(
        EscenarioCentral c, HttpMethod metodo, string ruta, string token, string tipoDeContenido, string cuerpo)
    {
        using var peticion = new HttpRequestMessage(metodo, "/api/v1/syn/enlace/" + ruta) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(cuerpo)) };
        Assert.True(peticion.Content.Headers.TryAddWithoutValidation("Content-Type", tipoDeContenido));
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var respuesta = await c.Cliente.SendAsync(peticion);
        return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1420_3_charset_inexistente_responde_400_y_utf_8_se_atiende()
    {
        var registro = new RegistroDelCanal();
        var ventas = ModuloDeVentasDePrueba.Servicios(new());
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: s =>
        {
            ventas(s);
            s.AddSingleton<ILogger<CanalDelCentral>>(registro);
        });
        Assert.Same(registro, c.Servicios.GetRequiredService<ILogger<CanalDelCentral>>());
        _ = await c.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        using var _servidor = servidor;

        (HttpMethod Metodo, string Ruta)[] rutas =
        [
            (HttpMethod.Post, "linea-base"),
            (HttpMethod.Put, $"linea-base/{Linea}/partes/1"),
            (HttpMethod.Post, "conciliaciones"),
            (HttpMethod.Post, $"ordenes/{Guid.NewGuid()}/resultado"),
        ];
        foreach (var (metodo, ruta) in rutas)
        {
            var (estado, texto) = await EnviarAsync(c, metodo, ruta, token, "application/json; charset=no-existe", "{}");

            Assert.True(estado == HttpStatusCode.BadRequest, $"{ruta}: se esperaba 400 y llegó {(int)estado}: {texto}");
            var json = JsonElement.Parse(texto);
            Assert.Equal("syn.peticion_mal_formada", json.GetProperty("codigo").GetString());
            Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("correlacion").GetString()));
        }

        Assert.Empty(registro.Errores);

        var apertura = "{\"id\":\"" + Linea + "\",\"epoca\":1,\"corte\":0,\"partes\":1,\"totales\":[{\"modulo\":\"pruebad\",\"totales\":{\"ventas\":0,\"importe\":0}}]}";
        var abierta = await EnviarAsync(c, HttpMethod.Post, "linea-base", token, "application/json; charset=utf-8", apertura);
        Assert.True(abierta.Estado == HttpStatusCode.OK, $"Apertura: llegó {(int)abierta.Estado}: {abierta.Texto}");

        const string Contenido = "{\"filas\":[]}";
        var parte = JsonSerializer.Serialize(new
        {
            modulo = "pruebad",
            numero = 1,
            resumen = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Contenido))),
            contenido = Contenido,
        });
        var guardada = await EnviarAsync(c, HttpMethod.Put, $"linea-base/{Linea}/partes/1", token, "application/json; charset=UTF-8", parte);
        Assert.True(guardada.Estado == HttpStatusCode.OK, $"Parte: llegó {(int)guardada.Estado}: {guardada.Texto}");
    }
}

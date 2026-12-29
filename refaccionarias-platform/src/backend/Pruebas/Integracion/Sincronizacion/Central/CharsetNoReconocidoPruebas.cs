using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Anfitrion.Central;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-1261 (catalogo-api §1): contra el central con Kestrel real, un <c>charset</c> que no se reconoce responde el 400 del contrato de la ruta, sin error en
/// el registro, y los que se reconocen se siguen atendiendo. Rutas, códigos y estados con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class CharsetNoReconocidoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Syn = "syn.peticion_mal_formada";
    private const string Core = "core.peticion_mal_formada";
    private const string RutaSyn = "/api/v1/syn/enlace/alta";
    private const string RutaCore = "/api/v1/syn/emergencia/sesion";
    private const string AltaNoValida = "syn.enlace.alta_no_valida";
    private const string AccesoNoValido = "syn.emergencia.acceso_no_valido";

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

    private async Task<(int Estado, string Texto, RegistroDelCanal Registro)> EnviarAsync(string ruta, string tipoDeContenido, byte[] cuerpo)
    {
        var registro = new RegistroDelCanal();
        await using var c = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, servicios: s => s.AddSingleton<ILogger<CanalDelCentral>>(registro), conKestrel: true);
        Assert.Same(registro, c.Servicios.GetRequiredService<ILogger<CanalDelCentral>>());
        using var http = new HttpClient { BaseAddress = c.DireccionKestrel };
        using var peticion = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = new ByteArrayContent(cuerpo) };
        Assert.True(peticion.Content.Headers.TryAddWithoutValidation("Content-Type", tipoDeContenido));

        using var respuesta = await http.SendAsync(peticion);
        return ((int)respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync(), registro);
    }

    private async Task RespondeElContratoAsync(string ruta, string charset, string codigo)
    {
        var (estado, texto, registro) = await EnviarAsync(ruta, "application/json; charset=" + charset, "{}"u8.ToArray());

        Assert.True(estado == 400, $"Se esperaba 400 y llegó {estado}: {texto}");
        var cuerpo = JsonElement.Parse(texto);
        Assert.Equal(codigo, cuerpo.GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(cuerpo.GetProperty("correlacion").GetString()));
        Assert.Empty(registro.Errores);
    }

    [Theory(Timeout = 300_000)]
    [InlineData("/api/v1/syn/enlace/alta", Syn)]
    [InlineData("/api/v1/syn/enlace/desafios", Syn)]
    [InlineData("/api/v1/syn/enlace/accesos", Syn)]
    [InlineData("/api/v1/syn/emergencia/sesion/desafio", Syn)]
    [InlineData("/api/v1/syn/emergencia/sesion", Core)]
    [InlineData("/api/v1/portal/sesiones", Core)]
    [InlineData("/api/v1/portal/invitaciones/aceptar", Core)]
    public Task AC_1261_1_charset_inexistente_responde_400_del_contrato(string ruta, string codigo) =>
        RespondeElContratoAsync(ruta, "no-existe", codigo);

    [Theory(Timeout = 300_000)]
    [InlineData(RutaSyn, Syn)]
    [InlineData(RutaCore, Core)]
    public Task AC_1261_3_charset_deshabilitado_responde_400_del_contrato(string ruta, string codigo) =>
        RespondeElContratoAsync(ruta, "utf-7", codigo);

    [Theory(Timeout = 300_000)]
    [InlineData(RutaSyn, Syn)]
    [InlineData(RutaCore, Core)]
    public Task AC_1261_4_charset_entre_comillas_responde_400_del_contrato(string ruta, string codigo) =>
        RespondeElContratoAsync(ruta, "\"utf-8\"", codigo);

    [Theory(Timeout = 300_000)]
    [InlineData(RutaSyn, "", 422, AltaNoValida)]
    [InlineData(RutaSyn, "; charset=utf-8", 422, AltaNoValida)]
    [InlineData(RutaSyn, "; charset=UTF-8", 422, AltaNoValida)]
    [InlineData(RutaSyn, "; charset=utf-16", 422, AltaNoValida)]
    [InlineData(RutaCore, "", 401, AccesoNoValido)]
    [InlineData(RutaCore, "; charset=utf-8", 401, AccesoNoValido)]
    [InlineData(RutaCore, "; charset=UTF-8", 401, AccesoNoValido)]
    [InlineData(RutaCore, "; charset=utf-16", 401, AccesoNoValido)]
    public async Task AC_1261_5_charset_reconocido_se_atiende(string ruta, string parametro, int esperado, string codigo)
    {
        var codificacion = parametro.EndsWith("utf-16", StringComparison.Ordinal) ? Encoding.Unicode : Encoding.UTF8;

        var (estado, texto, _) = await EnviarAsync(ruta, "application/json" + parametro, codificacion.GetBytes("{}"));

        Assert.True(estado == esperado, $"Se esperaba {esperado} y llegó {estado}: {texto}");
        Assert.Equal(codigo, JsonElement.Parse(texto).GetProperty("codigo").GetString());
    }
}

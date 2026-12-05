using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Anfitrion.Sucursal.Canal;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Marca de lectura histórica (SPEC-CORE-002, D-12; DEC-212, N-13; plan C2 §1 y §4.5; IT-252). El canal con el módulo apagado deja pasar solo el
/// <c>GET</c> marcado, sin saltarse terminal, sesión, tipo de PC ni permiso; el arranque rechaza la marca en otra cosa que no sea <c>GET</c> y en
/// CORE y SYN; AUT y REP no tienen rutas marcadas. Las pruebas del canal van directas, con piezas falsas, porque una escritura marcada no puede
/// llegar a un anfitrión real (el arranque la rechaza). Datos ficticios; rutas y códigos con literales propios (L4).
/// </summary>
public sealed class LecturaHistoricaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Token = "pc-ficticia-lectura";
    private static readonly Guid PcId = Guid.Parse("00000000-0000-7000-8000-00000000ab01");
    private static readonly Guid SucursalId = Guid.Parse("00000000-0000-7000-8000-00000000ab02");

    private sealed class ValidadorFalso : IValidadorDeSesion
    {
        public Task<Resultado<SesionActual>> ValidarAsync(string? tokenAcceso, CancellationToken cancelacion) =>
            Task.FromResult(Resultado.Correcto(new SesionActual(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), SucursalId, PcId, false)));
    }

    /// <summary>Todo módulo está apagado.</summary>
    private sealed class TodoApagado : IModulosHabilitados
    {
        public Task<bool> EstaHabilitadoAsync(string codigoModulo, SesionActual sesion, CancellationToken cancelacion) => Task.FromResult(false);
    }

    private sealed class PermisosFalsos(bool concede) : IPermisos
    {
        public Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion) => throw new NotSupportedException();

        public Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) => Task.FromResult(concede);
    }

    private sealed class AdmisionFalsa(bool admite) : IAdmisionDeModulosPorDispositivo
    {
        public Task<bool> AdmiteAsync(Guid dispositivoId, string modulo, CancellationToken cancelacion) => Task.FromResult(admite);

        public Task<IReadOnlyList<string>?> ModulosAdmitidosAsync(Guid dispositivoId, CancellationToken cancelacion) =>
            Task.FromResult<IReadOnlyList<string>?>(admite ? ["ven"] : []);
    }

    private sealed class VerificadorReal : IVerificadorDispositivo
    {
        public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion) =>
            Task.FromResult<DispositivoVerificado?>(token == Token ? new DispositivoVerificado(PcId, SucursalId, EstadoDeDispositivo.Activo) : null);
    }

    private static async Task<(int Estado, string? Codigo, bool Ejecuto)> PasarAsync(string metodo, bool marcada, bool permiso = true, bool tipoDePcAdmite = true)
    {
        var servicios = new ServiceCollection()
            .AddSingleton<IVerificadorDispositivo>(new VerificadorReal())
            .AddSingleton<IValidadorDeSesion, ValidadorFalso>()
            .AddSingleton<IModulosHabilitados, TodoApagado>()
            .AddSingleton<IPermisos>(new PermisosFalsos(permiso))
            .AddSingleton<IAdmisionDeModulosPorDispositivo>(new AdmisionFalsa(tipoDePcAdmite));

        List<object> metadatos = [new MetadatoAcceso(AccesoRuta.ConPermiso("ven.cosa.leer")), new MetadatoDeModulo("ven")];
        if (marcada)
        {
            metadatos.Add(new MetadatoLecturaHistorica());
        }

        var contexto = new DefaultHttpContext { RequestServices = servicios.BuildServiceProvider() };
        contexto.Request.Method = metodo;
        contexto.Request.Path = "/api/v1/ven/cosa";
        contexto.Request.Headers[CanalDePeticionesMiddleware.EncabezadoDispositivo] = Token;
        contexto.Request.Headers.Authorization = "Bearer token-ficticio";
        contexto.Response.Body = new MemoryStream();
        contexto.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadatos), "ruta"));
        var ejecuto = false;

        await new CanalDePeticionesMiddleware(_ =>
        {
            ejecuto = true;
            return Task.CompletedTask;
        }).InvokeAsync(contexto);

        contexto.Response.Body.Position = 0;
        var cuerpo = await new StreamReader(contexto.Response.Body).ReadToEndAsync();
        var codigo = cuerpo.Length == 0 ? null : JsonElement.Parse(cuerpo).GetProperty("codigo").GetString();
        return (contexto.Response.StatusCode, codigo, ejecuto);
    }

    [Fact(Timeout = 60_000)]
    public async Task DEC_212_el_GET_marcado_pasa_con_el_modulo_apagado()
    {
        var r = await PasarAsync("GET", marcada: true);

        Assert.True(r.Ejecuto);
        Assert.Equal(StatusCodes.Status200OK, r.Estado);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("HEAD")]
    public async Task DEC_212_con_la_marca_cualquier_otro_metodo_sigue_en_403_modulo_deshabilitado(string metodo)
    {
        var r = await PasarAsync(metodo, marcada: true);

        Assert.False(r.Ejecuto);
        Assert.Equal(StatusCodes.Status403Forbidden, r.Estado);
        Assert.Equal("core.modulo.deshabilitado", r.Codigo);
    }

    [Fact(Timeout = 60_000)]
    public async Task DEC_212_P1_un_GET_sin_marca_se_niega_con_el_modulo_apagado()
    {
        var r = await PasarAsync("GET", marcada: false);

        Assert.False(r.Ejecuto);
        Assert.Equal(StatusCodes.Status403Forbidden, r.Estado);
        Assert.Equal("core.modulo.deshabilitado", r.Codigo);
    }

    [Fact(Timeout = 60_000)]
    public async Task DEC_212_P2_el_GET_marcado_sigue_pidiendo_su_permiso()
    {
        var r = await PasarAsync("GET", marcada: true, permiso: false);

        Assert.False(r.Ejecuto);
        Assert.Equal(StatusCodes.Status403Forbidden, r.Estado);
        Assert.Equal("core.permiso.denegado", r.Codigo);
    }

    [Fact(Timeout = 60_000)]
    public async Task DEC_212_BR_SYN_003_el_GET_marcado_sigue_en_403_si_el_tipo_de_PC_no_admite_el_modulo()
    {
        var r = await PasarAsync("GET", marcada: true, tipoDePcAdmite: false);

        Assert.False(r.Ejecuto);
        Assert.Equal(StatusCodes.Status403Forbidden, r.Estado);
        Assert.Equal("syn.dispositivo.modulo_no_admitido", r.Codigo);
    }

    // ---- arranque (H5) ----

    private sealed class ModuloFalso(string codigo) : IModulo
    {
        public ModuloDeclaracion Declaracion { get; } = new(codigo, [], ["x.cosa.leer"]);

        public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
        {
        }

        public void MapearRutas(IEndpointRouteBuilder grupo)
        {
        }
    }

    private static RouteEndpoint Ruta(string patron, bool marcada, params string[] metodos)
    {
        List<object> metadatos = [new MetadatoAcceso(AccesoRuta.ConPermiso("x.cosa.leer")), new HttpMethodMetadata(metodos)];
        if (marcada)
        {
            metadatos.Add(new MetadatoLecturaHistorica());
        }

        return new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(patron), 0, new EndpointMetadataCollection(metadatos), patron);
    }

    private static readonly IModulo[] Modulos = [new ModuloFalso("ven"), new ModuloFalso("core"), new ModuloFalso("syn")];

    [Fact(Timeout = 60_000)]
    public void DEC_212_H5_el_arranque_acepta_la_marca_en_un_GET_y_las_rutas_sin_marca()
    {
        var problemas = VerificadorArranque.VerificarRutas(
            [Ruta("/api/v1/ven/cosas", true, "GET"), Ruta("/api/v1/ven/cosas", false, "POST"), Ruta("/api/v1/core/cosas", false, "GET")], Modulos);

        Assert.Empty(problemas);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public void DEC_212_H5_el_arranque_falla_con_la_marca_en_una_escritura(string metodo)
    {
        var problemas = VerificadorArranque.VerificarRutas([Ruta("/api/v1/ven/cosas", true, metodo)], Modulos);

        var problema = Assert.Single(problemas);
        Assert.Contains("/api/v1/ven/cosas", problema, StringComparison.Ordinal);
        Assert.Contains("lectura histórica", problema, StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public void DEC_212_H5_el_arranque_falla_con_la_marca_en_una_ruta_de_GET_y_otro_metodo()
    {
        Assert.Single(VerificadorArranque.VerificarRutas([Ruta("/api/v1/ven/cosas", true, "GET", "POST")], Modulos));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("/api/v1/core/cosas")]
    [InlineData("/api/v1/syn/cosas")]
    public void DEC_212_el_arranque_falla_con_la_marca_en_CORE_o_SYN(string patron)
    {
        var problema = Assert.Single(VerificadorArranque.VerificarRutas([Ruta(patron, true, "GET")], Modulos));

        Assert.Contains("no se deshabilita", problema, StringComparison.Ordinal);
    }

    // ---- rutas reales del producto ----

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_P8_P9_AUT_REP_CORE_y_SYN_no_tienen_rutas_marcadas_y_toda_ruta_marcada_es_GET()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => (Patron: "/" + r.RoutePattern.RawText!.TrimStart('/'),Metodos: r.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []))
            .ToList();

        Assert.NotEmpty(marcadas);
        Assert.All(marcadas, r => Assert.Equal(["GET"], r.Metodos));
        foreach (var modulo in new[] { "aut", "rep", "core", "syn" })
        {
            Assert.DoesNotContain(marcadas, r => r.Patron == $"/api/v1/{modulo}" || r.Patron.StartsWith($"/api/v1/{modulo}/", StringComparison.Ordinal));
        }
    }
}

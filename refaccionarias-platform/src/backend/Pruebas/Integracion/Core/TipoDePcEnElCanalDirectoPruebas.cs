using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Canal;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// El paso «tipo de PC» del canal (arquitectura-core §3, paso 6; BR-SYN-003; SC-011; IT-026) probado sin base de datos, con las piezas de
/// CORE sustituidas por falsas: lo que el canal decide solo con el módulo declarado en la ruta y la respuesta del puerto. Datos ficticios.
/// </summary>
public sealed class TipoDePcEnElCanalDirectoPruebas
{
    private const string Token = "pc-ficticia";
    private static readonly Guid PcId = Guid.Parse("00000000-0000-7000-8000-00000000aa01");
    private static readonly Guid SucursalId = Guid.Parse("00000000-0000-7000-8000-00000000aa02");

    private sealed class ValidadorFalso : IValidadorDeSesion
    {
        public Task<Resultado<SesionActual>> ValidarAsync(string? tokenAcceso, CancellationToken cancelacion) =>
            Task.FromResult(Resultado.Correcto(new SesionActual(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), SucursalId, PcId, false)));
    }

    private sealed class HabilitadosFalsos : IModulosHabilitados
    {
        public Task<bool> EstaHabilitadoAsync(string codigoModulo, SesionActual sesion, CancellationToken cancelacion) => Task.FromResult(true);
    }

    private sealed class PermisosFalsos(bool concede) : IPermisos
    {
        public Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion) => throw new NotSupportedException();

        public Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) => Task.FromResult(concede);
    }

    private sealed class AdmisionFalsa(params string[] admitidos) : IAdmisionDeModulosPorDispositivo
    {
        public List<string> Preguntas { get; } = [];

        public Task<bool> AdmiteAsync(Guid dispositivoId, string modulo, CancellationToken cancelacion)
        {
            Preguntas.Add(modulo);
            return Task.FromResult(admitidos.Contains(modulo));
        }

        public Task<IReadOnlyList<string>?> ModulosAdmitidosAsync(Guid dispositivoId, CancellationToken cancelacion) =>
            Task.FromResult<IReadOnlyList<string>?>([.. admitidos]);
    }

    private sealed class VerificadorFalso(bool esDeDesarrollo) : IVerificadorDispositivo
    {
        public bool EsDeDesarrollo => esDeDesarrollo;

        public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion) =>
            Task.FromResult<DispositivoVerificado?>(token == Token ? new DispositivoVerificado(PcId, SucursalId, EstadoDeDispositivo.Activo) : null);
    }

    private static async Task<(int Estado, string? Codigo, bool Ejecuto)> PasarAsync(
        string? modulo, string permiso, AdmisionFalsa? admision, bool permisoConcedido = true, bool verificadorDeDesarrollo = false)
    {
        var servicios = new ServiceCollection()
            .AddSingleton<IVerificadorDispositivo>(new VerificadorFalso(verificadorDeDesarrollo))
            .AddSingleton<IValidadorDeSesion, ValidadorFalso>()
            .AddSingleton<IModulosHabilitados, HabilitadosFalsos>()
            .AddSingleton<IPermisos>(new PermisosFalsos(permisoConcedido));
        if (admision is not null)
        {
            servicios.AddSingleton<IAdmisionDeModulosPorDispositivo>(admision);
        }

        object[] metadatos = modulo is null
            ? [new MetadatoAcceso(AccesoRuta.ConPermiso(permiso))]
            : [new MetadatoAcceso(AccesoRuta.ConPermiso(permiso)), new MetadatoDeModulo(modulo)];
        var contexto = new DefaultHttpContext { RequestServices = servicios.BuildServiceProvider() };
        contexto.Request.Path = "/api/v1/cualquiera/cosa";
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

    [Theory(Timeout = 60_000)]
    [InlineData(null, false)]
    [InlineData(null, true)]
    public async Task AC_IT026_2_una_ruta_sin_modulo_declarado_se_niega_aunque_la_URL_parezca_de_un_modulo_y_aunque_la_PC_sea_de_desarrollo(string? modulo, bool desarrollo)
    {
        var admision = new AdmisionFalsa("*", "ter", "cat", "cualquiera");

        var (estado, codigo, ejecuto) = await PasarAsync(modulo, "x.y.z", admision, verificadorDeDesarrollo: desarrollo);

        Assert.Equal(StatusCodes.Status403Forbidden, estado);
        Assert.Equal("syn.dispositivo.modulo_no_admitido", codigo);
        Assert.False(ejecuto);
        Assert.Empty(admision.Preguntas);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("core")]
    [InlineData("syn")]
    public async Task AC_IT026_1_core_y_syn_se_admiten_siempre_sin_preguntarle_al_tipo(string modulo)
    {
        var admision = new AdmisionFalsa();

        var (estado, _, ejecuto) = await PasarAsync(modulo, "x.y.z", admision);

        Assert.Equal(StatusCodes.Status200OK, estado);
        Assert.True(ejecuto);
        Assert.Empty(admision.Preguntas);
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_IT026_1_el_modulo_que_se_pregunta_es_el_declarado_y_no_el_de_la_URL()
    {
        var admision = new AdmisionFalsa("ter");

        var permitido = await PasarAsync("ter", "x.y.z", admision);
        var negado = await PasarAsync("cat", "x.y.z", admision);

        Assert.True(permitido.Ejecuto);
        Assert.False(negado.Ejecuto);
        Assert.Equal("syn.dispositivo.modulo_no_admitido", negado.Codigo);
        Assert.Equal(["ter", "cat"], admision.Preguntas);
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_IT026_1_sin_un_puerto_que_responda_por_el_tipo_se_niega()
    {
        var (estado, codigo, ejecuto) = await PasarAsync("ter", "x.y.z", admision: null);

        Assert.Equal(StatusCodes.Status403Forbidden, estado);
        Assert.Equal("syn.dispositivo.modulo_no_admitido", codigo);
        Assert.False(ejecuto);
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_IT026_1_el_tipo_no_sustituye_al_permiso_y_se_evalua_antes_de_el()
    {
        var admite = await PasarAsync("ter", "x.y.z", new AdmisionFalsa("ter"), permisoConcedido: false);
        var noAdmiteConPermiso = await PasarAsync("ter", "x.y.z", new AdmisionFalsa(), permisoConcedido: true);
        var noAdmiteSinPermiso = await PasarAsync("ter", "x.y.z", new AdmisionFalsa(), permisoConcedido: false);

        Assert.Equal("core.permiso.denegado", admite.Codigo);
        Assert.Equal("syn.dispositivo.modulo_no_admitido", noAdmiteConPermiso.Codigo);
        Assert.Equal("syn.dispositivo.modulo_no_admitido", noAdmiteSinPermiso.Codigo);
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_IT026_1_la_terminal_de_desarrollo_no_tiene_tipo_y_entra_a_los_modulos_declarados()
    {
        var admision = new AdmisionFalsa();

        var (estado, _, ejecuto) = await PasarAsync("ter", "x.y.z", admision, verificadorDeDesarrollo: true);

        Assert.Equal(StatusCodes.Status200OK, estado);
        Assert.True(ejecuto);
        Assert.Empty(admision.Preguntas);
    }
}

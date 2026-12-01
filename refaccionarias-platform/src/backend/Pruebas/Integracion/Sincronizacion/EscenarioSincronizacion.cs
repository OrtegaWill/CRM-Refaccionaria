using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>Una PC de prueba: su identificador y su par de claves, que vive solo en la prueba (como la privada no extraíble del navegador).</summary>
public sealed class PcDePrueba(Guid id, ECDsa clave) : IDisposable
{
    public Guid Id { get; } = id;

    public ECDsa Clave { get; } = clave;

    public string X => Base64Url.EncodeToString(Clave.ExportParameters(false).Q.X!);

    public string Y => Base64Url.EncodeToString(Clave.ExportParameters(false).Q.Y!);

    /// <summary>ECDSA P-256 con SHA-256 sobre los bytes UTF-8 del texto, en P1363 y base64url (lo mismo que hace WebCrypto).</summary>
    public string Firmar(string desafio) => Base64Url.EncodeToString(
        Clave.SignData(Encoding.UTF8.GetBytes(desafio), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

    public void Dispose() => Clave.Dispose();
}

/// <summary>Operaciones de SYN por HTTP contra el anfitrión real, con los guiones reales y el reloj de la prueba.</summary>
public static class EscenarioSincronizacion
{
    public const string Permiso = PermisosDeSincronizacion.DispositivoAdministrar;

    public static ECDsa NuevaClave() => ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>Un administrador de la empresa con el permiso de administrar PCs y su sesión abierta desde la terminal de desarrollo.</summary>
    public static async Task<string> AdministradorAsync(this EscenarioDeSesion e, string nombre = "admin-syn", Guid? empresaId = null) =>
        (await e.AdministradorConSesionAsync(nombre, empresaId, Permiso)).Token;

    public static Task<RespuestaHttp> RegistrarAsync(this EscenarioDeSesion e, string token, string nombre, string tipo = "caja", string? dispositivo = EscenarioDeSesion.LaDeDesarrollo) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/syn/dispositivos", token, new { nombre, tipo }, dispositivo);

    public static Task<RespuestaHttp> GenerarCodigoAsync(this EscenarioDeSesion e, string token, string pcId, string? dispositivo = EscenarioDeSesion.LaDeDesarrollo) =>
        e.EnviarAsync(HttpMethod.Post, $"/api/v1/syn/dispositivos/{pcId}/codigo", token, new { }, dispositivo);

    public static Task<RespuestaHttp> ActivarAsync(this EscenarioDeSesion e, string? codigo, PcDePrueba pc, object? descripcion = null) =>
        e.EnviarAsync(
            HttpMethod.Post,
            "/api/v1/syn/activacion",
            null,
            new { codigo, clavePublica = new { kty = "EC", crv = "P-256", x = pc.X, y = pc.Y }, descripcion = descripcion ?? new { nombre = "equipo", navegador = "Chrome 140", sistema = "Windows" } },
            dispositivo: null);

    /// <summary>Registra, genera el código y activa una PC con un par de claves nuevo. Devuelve la PC lista para firmar.</summary>
    public static async Task<PcDePrueba> NuevaPcActivaAsync(this EscenarioDeSesion e, string token, string nombre, string tipo = "caja")
    {
        var registrada = await e.RegistrarAsync(token, nombre, tipo);
        Assert.Equal(HttpStatusCode.Created, registrada.Estado);
        var id = registrada.Propiedad("id")!;
        var codigo = await e.GenerarCodigoAsync(token, id);
        Assert.Equal(HttpStatusCode.Created, codigo.Estado);
        var pc = new PcDePrueba(Guid.Parse(id), NuevaClave());
        var activada = await e.ActivarAsync(codigo.Propiedad("codigo"), pc);
        Assert.True(activada.Estado == HttpStatusCode.Created, activada.Texto);
        return pc;
    }

    public static Task<RespuestaHttp> DesafioAsync(this EscenarioDeSesion e, string dispositivoId) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/syn/desafios", null, new { dispositivoId }, dispositivo: null);

    /// <summary>Pide un desafío, lo firma y devuelve el cuerpo <c>dispositivo</c> que va al iniciar o renovar la sesión.</summary>
    public static async Task<object> PruebaAsync(this EscenarioDeSesion e, PcDePrueba pc, Func<string, string>? alterarFirma = null)
    {
        var desafio = await e.DesafioAsync(pc.Id.ToString());
        Assert.Equal(HttpStatusCode.OK, desafio.Estado);
        var texto = desafio.Propiedad("desafio")!;
        var firma = pc.Firmar(texto);
        return new { id = pc.Id.ToString(), desafio = texto, firma = alterarFirma?.Invoke(firma) ?? firma };
    }

    public static Task<RespuestaHttp> IniciarConPcAsync(this EscenarioDeSesion e, string usuario, object? prueba, string? dispositivo, string contrasena = EscenarioDeSesion.Contrasena) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/core/sesiones", null, new { nombreAcceso = usuario, contrasena, dispositivo = prueba }, dispositivo);

    public static Task<RespuestaHttp> RenovarConPcAsync(this EscenarioDeSesion e, string tokenRenovacion, object? prueba, string? dispositivo) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/core/sesiones/renovar", null, new { tokenRenovacion, dispositivo = prueba }, dispositivo);

    /// <summary>Abre sesión con una PC y devuelve el token de acceso y el de renovación.</summary>
    public static async Task<(string Acceso, string Renovacion)> SesionConPcAsync(this EscenarioDeSesion e, string usuario, PcDePrueba pc)
    {
        var respuesta = await e.IniciarConPcAsync(usuario, await e.PruebaAsync(pc), pc.Id.ToString());
        Assert.True(respuesta.Estado == HttpStatusCode.OK, respuesta.Texto);
        var tokens = respuesta.Cuerpo.GetProperty("tokens");
        return (tokens.GetProperty("tokenAcceso").GetString()!, tokens.GetProperty("tokenRenovacion").GetString()!);
    }

    /// <summary>Un administrador de la empresa con sesión abierta DESDE una PC real: su sesión queda atada a ella.</summary>
    public static async Task<(string Acceso, string Renovacion, PcDePrueba Pc)> AdministradorDesdeUnaPcAsync(
        this EscenarioDeSesion e, string nombre = "admin-pc", string nombreDePc = "Administración 1")
    {
        var tokenDeDesarrollo = await e.AdministradorAsync("quien-registra");
        var pc = await e.NuevaPcActivaAsync(tokenDeDesarrollo, nombreDePc, "administracion");
        await e.CrearAdministradorAsync(nombre, null, "core.sucursal.administrar", "core.usuario.administrar", "core.rol.administrar", Permiso);
        var (acceso, renovacion) = await e.SesionConPcAsync(nombre, pc);
        return (acceso, renovacion, pc);
    }

    public static Task<RespuestaHttp> ConPcAsync(this EscenarioDeSesion e, HttpMethod metodo, string ruta, string acceso, PcDePrueba pc, object? cuerpo = null) =>
        e.EnviarAsync(metodo, ruta, acceso, cuerpo, pc.Id.ToString());

    public static string RutaDe(string id) => $"/api/v1/syn/dispositivos/{id}";
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>Una respuesta HTTP ya leída: estado, texto, JSON (si lo hay) y encabezados.</summary>
public sealed record RespuestaHttp(HttpStatusCode Estado, string Texto, JsonElement? Json, HttpResponseMessage Original)
{
    public JsonElement Cuerpo => Json ?? throw new InvalidOperationException("La respuesta no trae JSON: " + Texto);

    public string? Tipo => Propiedad("tipo");

    public string? Codigo => Propiedad("codigo");

    public string? Propiedad(string nombre) =>
        Json is { ValueKind: JsonValueKind.Object } j && j.TryGetProperty(nombre, out var valor) ? valor.GetString() : null;

    public int Numero => (int)Estado;
}

/// <summary>
/// Cliente HTTP de las pruebas de administración: manda cada petición con la terminal, el token y el cuerpo que se le den, y revisa
/// en cada respuesta que no lleve nada que no deba salir (contraseñas, resúmenes, trazas). Los datos son ficticios.
/// </summary>
public static class ClienteHttpDePrueba
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static async Task<RespuestaHttp> EnviarAsync(
        this EscenarioDeSesion e,
        HttpMethod metodo,
        string ruta,
        string? token,
        object? cuerpo = null,
        string? dispositivo = EscenarioDeSesion.LaDeDesarrollo,
        params (string Nombre, string Valor)[] cabeceras)
    {
        using var peticion = new HttpRequestMessage(metodo, ruta);
        if (cuerpo is not null)
        {
            peticion.Content = JsonContent.Create(cuerpo, options: Opciones);
        }

        if (dispositivo is not null)
        {
            peticion.Headers.Add("X-Dispositivo", dispositivo == EscenarioDeSesion.LaDeDesarrollo ? EscenarioDeSesion.TokenDeDispositivo : dispositivo);
        }

        if (token is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        }

        foreach (var (nombre, valor) in cabeceras)
        {
            peticion.Headers.TryAddWithoutValidation(nombre, valor);
        }

        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        JsonElement? json = null;
        if (respuesta.Content.Headers.ContentType?.MediaType == "application/json" && texto.Length > 0)
        {
            json = JsonElement.Parse(texto);
        }

        AssertSinDatosSensibles(texto);
        return new RespuestaHttp(respuesta.StatusCode, texto, json, respuesta);
    }

    /// <summary>Ninguna respuesta lleva contraseñas, resúmenes de contraseña, tokens guardados ni trazas internas.</summary>
    public static void AssertSinDatosSensibles(string texto)
    {
        foreach (var prohibido in new[] { "PBKDF2", "resumenContrasena", "resumen_contrasena", "resumenAcceso", "resumenRenovacion", EscenarioDeSesion.Contrasena, "StackTrace", "   at Plataforma.", "Server=", "Password" })
        {
            Assert.DoesNotContain(prohibido, texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static Task<RespuestaHttp> ObtenerAsync(this EscenarioDeSesion e, string ruta, string? token) => e.EnviarAsync(HttpMethod.Get, ruta, token);

    public static Task<RespuestaHttp> PublicarAsync(this EscenarioDeSesion e, string ruta, string? token, object? cuerpo = null) =>
        e.EnviarAsync(HttpMethod.Post, ruta, token, cuerpo ?? new { });

    public static Task<RespuestaHttp> ReemplazarAsync(this EscenarioDeSesion e, string ruta, string? token, object cuerpo) =>
        e.EnviarAsync(HttpMethod.Put, ruta, token, cuerpo);

    public static Task<RespuestaHttp> EliminarAsync(this EscenarioDeSesion e, string ruta, string? token) => e.EnviarAsync(HttpMethod.Delete, ruta, token);

    // ---- usuarios listos para operar ----

    /// <summary>
    /// Deja la contraseña como si el usuario ya la hubiera cambiado: sin obligación de cambiarla y sin el vencimiento de la temporal
    /// (DEC-085). Para las pruebas que no son de ese tema.
    /// </summary>
    public static Task LiberarDelCambioDeContrasenaAsync(this EscenarioDeSesion e, Guid usuarioId) =>
        e.EjecutarAsync($"UPDATE core_usuario SET debe_cambiar_contrasena = 0, contrasena_temporal_vence_en = NULL WHERE id = UUID_TO_BIN('{usuarioId}')");

    /// <summary>
    /// Crea un usuario con un rol propio (de la empresa indicada) que concede los permisos dados, asignado con el alcance dado (por
    /// omisión, toda la empresa). Por omisión queda liberado del cambio de contraseña. Devuelve el usuario y el rol.
    /// </summary>
    public static async Task<(UsuarioDto Usuario, RolDetalleDto Rol)> CrearUsuarioConRolAsync(
        this EscenarioDeSesion e,
        string nombre,
        IEnumerable<string> permisos,
        TipoDeAlcance alcance = TipoDeAlcance.Empresa,
        Guid? alcanceId = null,
        Guid? empresaDelRol = null,
        bool liberarDelCambioDeContrasena = true)
    {
        var empresa = empresaDelRol ?? EscenarioDeSesion.EmpresaId;
        var concedidos = permisos.Select(p => new ConcesionSolicitada(p, null)).ToList();
        var creado = await e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, nombre, "Persona " + nombre, EscenarioDeSesion.Contrasena, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(creado.EsCorrecto, $"No se creó el usuario: {creado.Error?.Codigo} {creado.Error?.Mensaje} {string.Join("; ", creado.Error?.Detalle.Select(d => d.Campo + " " + d.Mensaje) ?? [])}");
        var usuario = creado.Valor;
        var creadoRol = await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, new DatosDeRol("rol-" + nombre, concedidos), SolicitanteDePrueba.Con(permisos), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(creadoRol.EsCorrecto, $"No se creó el rol: {creadoRol.Error?.Codigo} {creadoRol.Error?.Mensaje}");
        var rol = creadoRol.Valor;
        var destino = alcanceId ?? (alcance == TipoDeAlcance.Empresa ? empresa : EscenarioDeSesion.SucursalId);
        var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, empresa, usuario.Id, rol.Id, alcance, destino, SolicitanteDePrueba.Con(permisos), OrigenDelCambio.Anonimo, CancellationToken.None));
        if (!asignada.EsCorrecto && asignada.Error!.Codigo == "core.asignacion.permiso_exige_alcance_de_empresa")
        {
            // Desde IT-023 la API ya no asigna un rol con permisos de empresa a una sucursal; estas pruebas necesitan ese dato anterior a la regla
            // (como en DEC-080, la fila se siembra a mano) para seguir probando que la evaluación lo niega (DEC-099, punto 8).
            await e.EjecutarAsync(
                "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
                + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario.Id}'), UUID_TO_BIN('{rol.Id}'), '{(alcance == TipoDeAlcance.Sucursal ? "sucursal" : "empresa")}', UUID_TO_BIN('{destino}'), UTC_TIMESTAMP(3))");
        }
        else
        {
            Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        }
        if (liberarDelCambioDeContrasena)
        {
            await e.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        }

        return (usuario, rol);
    }

    private static readonly string[] PermisosDeAdministrador =
        [PermisosDeCore.SucursalAdministrar, PermisosDeCore.UsuarioAdministrar, PermisosDeCore.RolAdministrar];

    /// <summary>
    /// Crea un administrador de la empresa: un rol propio con los tres permisos de administración de CORE (o los que se pidan),
    /// asignado con alcance de toda la empresa. Queda liberado del cambio de contraseña.
    /// </summary>
    public static Task<(UsuarioDto Usuario, RolDetalleDto Rol)> CrearAdministradorAsync(
        this EscenarioDeSesion e, string nombre, Guid? empresaId = null, params string[] permisos) =>
        e.CrearUsuarioConRolAsync(nombre, permisos.Length == 0 ? PermisosDeAdministrador : permisos, empresaDelRol: empresaId);

    /// <summary>Abre sesión con el caso de uso y devuelve el token de acceso. El usuario ya debe poder entrar.</summary>
    public static async Task<string> TokenDeAsync(this EscenarioDeSesion e, string nombreAcceso) =>
        (await e.IniciarCorrectamenteAsync(nombreAcceso)).Tokens.TokenAcceso;

    /// <summary>Un administrador con sesión abierta: devuelve su usuario, su rol y su token.</summary>
    public static async Task<(UsuarioDto Usuario, RolDetalleDto Rol, string Token)> AdministradorConSesionAsync(
        this EscenarioDeSesion e, string nombre = "admin", Guid? empresaId = null, params string[] permisosAdicionales)
    {
        // Quien administra roles solo concede lo que tiene (DEC-091): para crear roles con permisos de otros módulos, los necesita.
        var (usuario, rol) = permisosAdicionales.Length == 0
            ? await e.CrearAdministradorAsync(nombre, empresaId)
            : await e.CrearAdministradorAsync(nombre, empresaId, [.. PermisosDeAdministrador, .. permisosAdicionales]);
        return (usuario, rol, await e.TokenDeAsync(nombre));
    }

    /// <summary>
    /// Un usuario sin ningún permiso, con alcance de la sucursal, ya liberado del cambio de contraseña y con sesión abierta.
    /// </summary>
    public static async Task<(UsuarioDto Usuario, string Token)> UsuarioSinPermisosConSesionAsync(this EscenarioDeSesion e, string nombre = "sin-permisos")
    {
        var usuario = await e.CrearUsuarioAsync(nombre);
        await e.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        return (usuario, await e.TokenDeAsync(nombre));
    }

    /// <summary>Siembra un permiso del módulo de prueba en el catálogo (los de los módulos reales llegan con sus migraciones).</summary>
    public static Task SembrarPermisoDePruebaAsync(this EscenarioDeSesion e, string codigo, bool admiteLimite = false) =>
        e.EjecutarAsync(
            "INSERT INTO core_permiso (id, codigo, modulo, descripcion, admite_limite, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), '{codigo}', '{codigo.Split('.')[0]}', 'Permiso de prueba', {(admiteLimite ? 1 : 0)}, UTC_TIMESTAMP(3)) "
            // Un módulo de prueba que declara el permiso ya lo dio de alta al arrancar (hueco 5 de SC-010): aquí solo se fija si admite límite.
            + $"ON DUPLICATE KEY UPDATE admite_limite = {(admiteLimite ? 1 : 0)}");
}

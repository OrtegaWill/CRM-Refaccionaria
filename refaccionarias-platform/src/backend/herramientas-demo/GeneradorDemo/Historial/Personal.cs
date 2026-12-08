using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>Una persona DEMO que opera en el historial: su contraseña (solo memoria) y su sesión vigente.</summary>
public sealed class Persona(string acceso, string contrasena)
{
    public string Acceso { get; } = acceso;

    public string Contrasena { get; } = contrasena;

    public SesionDeApi? Sesion { get; set; }

    public DateTimeOffset IniciadaEn { get; set; }
}

/// <summary>
/// El personal del historial y sus sesiones. El token de acceso vence a los 15 minutos del reloj de generación, así que cada persona vuelve a
/// entrar (desafío firmado con la PC del generador) cuando pasó <see cref="Renovar"/>. Las autorizaciones (428) las aprueba otra persona por la
/// ruta real <c>/core/autorizaciones/{id}/aprobar</c> y la operación se repite con su identificador.
/// </summary>
public static class Personal
{
    public static readonly TimeSpan Renovar = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Contraseñas del personal, en el día 0 con la sesión del administrador vigente: el administrador las restablece y cada quien cambia la temporal
    /// por una aleatoria en memoria. El administrador usa la suya de la corrida. Vale igual en una corrida nueva y al reanudar.
    /// </summary>
    public static async Task<Dictionary<string, Persona>> PrepararAsync(ContextoDeGeneracion c, IEnumerable<string> accesos)
    {
        ArgumentNullException.ThrowIfNull(c);
        var personal = new Dictionary<string, Persona>(StringComparer.Ordinal)
        {
            [Generador.AdminNombreAcceso] = new(Generador.AdminNombreAcceso, c.PrimeraContrasenaAleatoria
                ?? throw new FallaDeRutaException("his.admin", "PreparacionDeSesion", HttpStatusCode.PreconditionFailed, "sin contraseña del administrador")),
        };
        var usuarios = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "his.usuarios", "/core/usuarios"), "nombreAcceso");
        foreach (var acceso in accesos)
        {
            var restablecida = await c.Api.EnviarAsync(HttpMethod.Post, "his.restablecer." + acceso, $"/core/usuarios/{usuarios[acceso].IdDe()}/restablecer-contrasena", new { }, c.Admin);
            var temporal = c.Secretos.Agregar(restablecida.TextoDe("contrasenaTemporal")
                ?? throw new FallaDeRutaException("his.restablecer." + acceso, "restablecer-contrasena", restablecida.Estado, "sin temporal"));
            var (sesion, debeCambiar) = await c.Api.IniciarSesionAsync("his.sesion." + acceso, acceso, temporal, c.Admin.Pc);
            var definitiva = temporal;
            if (debeCambiar)
            {
                definitiva = c.ContrasenaAleatoria();
                await c.Api.EnviarAsync(HttpMethod.Post, "his.contrasena." + acceso, "/core/sesiones/contrasena", new { contrasenaActual = temporal, contrasenaNueva = definitiva }, sesion);
            }

            await c.Api.EnviarAsync(HttpMethod.Delete, "his.salir." + acceso, "/core/sesiones", null, sesion, exigirExito: false);
            personal[acceso] = new Persona(acceso, definitiva);
        }

        return personal;
    }

    /// <summary>La sesión vigente de la persona: si pasó <see cref="Renovar"/>, cierra la anterior y entra de nuevo por la ruta real.</summary>
    public static async Task<SesionDeApi> SesionAsync(ContextoDeGeneracion c, Persona p, string paso)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(p);
        if (p.Sesion is not null && c.Reloj.Ahora - p.IniciadaEn < Renovar)
        {
            return p.Sesion;
        }

        await SalirAsync(c, p, paso);
        (p.Sesion, _) = await c.Api.IniciarSesionAsync(paso + ".sesion", p.Acceso, p.Contrasena, c.Admin.Pc);
        p.IniciadaEn = c.Reloj.Ahora;
        return p.Sesion;
    }

    public static async Task SalirAsync(ContextoDeGeneracion c, Persona p, string paso)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(p);
        if (p.Sesion is not null)
        {
            await c.Api.EnviarAsync(HttpMethod.Delete, paso + ".salir", "/core/sesiones", null, p.Sesion, exigirExito: false);
            p.Sesion = null;
        }
    }

    /// <summary>Una escritura idempotente de la persona; nulo en <paramref name="cuerpo"/> no se admite.</summary>
    public static async Task<Respuesta> PostAsync(ContextoDeGeneracion c, Persona p, string paso, string ruta, object cuerpo) =>
        await c.Api.EnviarAsync(HttpMethod.Post, paso, ruta, cuerpo, await SesionAsync(c, p, paso), c.Api.ClaveDe(paso));

    public static async Task<Respuesta> GetAsync(ContextoDeGeneracion c, Persona p, string paso, string ruta) =>
        await c.Api.GetAsync(paso, ruta, await SesionAsync(c, p, paso));

    /// <summary>Archivo, en la carpeta de salida, con las autorizaciones ya usadas por paso: al reanudar a media jornada se reenvía el mismo cuerpo.</summary>
    public const string ArchivoDeAutorizaciones = "autorizaciones-usadas.json";

    /// <summary>
    /// Una operación que puede pedir autorización (428): <paramref name="autoriza"/> la aprueba con motivo y se repite con los identificadores
    /// aprobados (la misma clave: un 428 no queda guardado bajo ella). Hasta tres autorizaciones encadenadas (diferencia, tanteo, plazo).
    /// Cada aprobación queda en el registro con su acción y su valor (m2). Si <paramref name="prevista"/> se da, la solicitud, leída por quien
    /// autoriza, debe ser la del plan: una que no lo es no se aprueba y la corrida falla. Los identificadores usados se guardan por paso en
    /// <see cref="ArchivoDeAutorizaciones"/>: al reanudar, el reenvío lleva el mismo cuerpo y el servidor devuelve la respuesta guardada.
    /// </summary>
    public static async Task<Respuesta> ConAutorizacionAsync(
        ContextoDeGeneracion c, Persona solicita, Persona autoriza, string paso, string ruta, Func<IReadOnlyList<Guid>, object> cuerpo, string motivo,
        bool exigirExito = true, Func<JsonElement, bool>? prevista = null)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(cuerpo);
        var usadas = await UsadasAsync(c);
        var ids = new List<Guid>(usadas.GetValueOrDefault(paso) ?? []);
        for (var intento = 0; ; intento++)
        {
            var r = await c.Api.EnviarAsync(HttpMethod.Post, paso, ruta, cuerpo(ids), await SesionAsync(c, solicita, paso), c.Api.ClaveDe(paso), exigirExito: false);
            if (r.Estado != HttpStatusCode.PreconditionRequired || intento == 3)
            {
                if (r.Correcta && ids.Count > 0 && !usadas.ContainsKey(paso))
                {
                    usadas[paso] = ids;
                    await File.WriteAllTextAsync(Path.Combine(c.Opciones.Salida, ArchivoDeAutorizaciones), JsonSerializer.Serialize(usadas));
                }

                return r.Correcta || !exigirExito ? r : throw new FallaDeRutaException(paso, "POST " + ruta, r.Estado, r.CodigoDeError);
            }

            var solicitud = r.Cuerpo!.Value.IdDe("solicitudId");
            var sesion = await SesionAsync(c, autoriza, paso + ".aprobar");
            var leida = await c.Api.GetAsync($"{paso}.solicitud{intento}", $"/core/autorizaciones/{solicitud}", sesion);
            var accion = leida.TextoDe("accion");
            var valor = Historia.Numero(leida.Cuerpo, "valorSolicitado").ToString(CultureInfo.InvariantCulture);
            if (prevista is not null && (leida.Cuerpo is not { } datos || !prevista(datos)))
            {
                c.Registro.Escribir(paso + ".autorizacion", accion ?? "?", "no-prevista", 0, valor);
                throw new FallaDeRutaException(paso, "autorización no prevista: " + accion, r.Estado, "valor " + valor);
            }

            await c.Api.EnviarAsync(HttpMethod.Post, $"{paso}.aprobar{intento}", $"/core/autorizaciones/{solicitud}/aprobar", new { motivo }, sesion);
            c.Registro.Escribir(paso + ".autorizacion", accion ?? "?", "aprobada", 0, valor);
            c.Contar("historial.autorizaciones");
            ids.Add(solicitud);
        }
    }

    private static async Task<Dictionary<string, List<Guid>>> UsadasAsync(ContextoDeGeneracion c)
    {
        if (c.AutorizacionesUsadas is null)
        {
            var archivo = Path.Combine(c.Opciones.Salida, ArchivoDeAutorizaciones);
            c.AutorizacionesUsadas = File.Exists(archivo)
                ? JsonSerializer.Deserialize<Dictionary<string, List<Guid>>>(await File.ReadAllTextAsync(archivo)) ?? []
                : [];
        }

        return c.AutorizacionesUsadas;
    }
}

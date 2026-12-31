using Plataforma.Anfitrion.Sucursal.Web;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Canal;

/// <summary>
/// Canal de peticiones (arquitectura-core §3, SPEC-CORE-001 §6, punto 2). Toda petición pasa por aquí antes de llegar a una ruta, y
/// el acceso que cada ruta declaró al mapearse (<c>.ConPermiso</c>, <c>.ConSesion</c> o <c>.SinSesion</c>) se evalúa en cada una:
/// <list type="number">
/// <item>Dispositivo: con certificado de cliente en la conexión, su huella debe ser la de un equipo activo; sin él, el token de la
/// terminal (<c>X-Dispositivo</c>) debe ser de una terminal activa. Si no, 403 (ADR-018).</item>
/// <item>Sesión: el token de acceso debe ser válido. Si no, 401. El contexto de la operación se llena con la empresa y la sucursal
/// de la sesión, nunca con lo que envía el cliente (BR-CORE-002).</item>
/// <item>La terminal debe ser la de la sesión y estar en su sucursal. Si no, 403. Si lo es, queda anotada su actividad.</item>
/// <item>Si el usuario debe cambiar su contraseña, solo pasan las rutas que lo permiten. Si no, 403.</item>
/// <item>Módulo habilitado: el módulo sale de la declaración de la ruta (SC-011). Si no está habilitado, 403, salvo una ruta <c>GET</c>
/// marcada como lectura histórica (D-12; DEC-212), que sigue a los pasos siguientes sin saltarse ninguno.</item>
/// <item>Tipo de PC: el tipo de la terminal debe admitir el módulo de la ruta, salvo CORE y SYN; una ruta sin módulo declarado se
/// niega. 403 <c>syn.dispositivo.modulo_no_admitido</c> (BR-SYN-003).</item>
/// <item>Permiso: el usuario lo tiene en la sucursal de la sesión, consultado en este momento. Si no, 403.</item>
/// </list>
/// Una ruta <c>.SinSesion()</c> no pasa por los pasos 1 a 6: inicia y renueva la sesión y verifica ella misma la terminal, porque
/// necesita dejar el rechazo en el historial de accesos. Lo que no tiene ruta, 404, y lo que la tiene con otro método, 405,
/// responden con el formato de error del catálogo. Una ruta que llegara aquí sin declarar su acceso no se ejecuta: el arranque
/// ya lo impide y esto es la segunda barrera.
/// </summary>
public sealed class CanalDePeticionesMiddleware(RequestDelegate siguiente)
{
    public const string EncabezadoDispositivo = "X-Dispositivo";

    private static class ModulosSiempreAdmitidos
    {
        public const string Core = "core";
        public const string Sincronizacion = "syn";
    }

    private const string Esquema = "Bearer ";

    /// <summary>Nombre con el que el enrutador marca la respuesta a un método que la ruta no admite.</summary>
    private const string NombreDelMetodoNoPermitido = "405 HTTP Method Not Supported";

    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var endpoint = contexto.GetEndpoint();
        var acceso = endpoint?.Metadata.GetMetadata<MetadatoAcceso>()?.Acceso;

        if (acceso is null)
        {
            if (endpoint is not null && endpoint.DisplayName != NombreDelMetodoNoPermitido)
            {
                // Una ruta sin acceso declarado no se ejecuta nunca.
                await RespuestaDeError.EscribirAsync(contexto, StatusCodes.Status404NotFound, RespuestaDeError.TipoNoEncontrado, ErroresDeCanal.RutaNoExiste());
                return;
            }

            await siguiente(contexto);
            await DarFormatoAsync(contexto);
            return;
        }

        if (!acceso.SinSesion && !await AutenticarYAutorizarAsync(contexto, endpoint!, acceso))
        {
            return;
        }

        await siguiente(contexto);
        await DarFormatoAsync(contexto);
    }

    /// <returns>Verdadero si la petición puede seguir; si no, ya respondió.</returns>
    private static async Task<bool> AutenticarYAutorizarAsync(HttpContext contexto, Endpoint endpoint, AccesoRuta acceso)
    {
        var servicios = contexto.RequestServices;
        var cancelacion = contexto.RequestAborted;

        // 1. Dispositivo.
        var (dispositivo, motivo, esDeDesarrollo) = await VerificarDispositivoAsync(servicios, contexto, cancelacion);
        if (dispositivo is null)
        {
            return await RechazarAsync(contexto, StatusCodes.Status403Forbidden, RespuestaDeError.TipoAcceso, ErroresDeCanal.DispositivoNoAutorizado(), motivo);
        }

        // 2. Sesión y contexto.
        var validada = await servicios.GetRequiredService<IValidadorDeSesion>().ValidarAsync(TokenDeAcceso(contexto), cancelacion);
        if (!validada.EsCorrecto)
        {
            return await RechazarAsync(contexto, StatusCodes.Status401Unauthorized, RespuestaDeError.TipoAutenticacion, validada.Error!);
        }

        var sesion = validada.Valor;

        // 3. La terminal es la de la sesión y está en su sucursal (PS-03).
        if (dispositivo.DispositivoId != sesion.DispositivoId || dispositivo.SucursalId != sesion.SucursalId)
        {
            return await RechazarAsync(contexto, StatusCodes.Status403Forbidden, RespuestaDeError.TipoAcceso, ErroresDeCanal.DispositivoNoAutorizado());
        }

        // La actividad se anota aquí y no antes: el identificador de la PC no es secreto (ADR-016) y solo la sesión de esa PC prueba que
        // ella operó (DEC-094; auditoría SY-3). Los rechazos de los pasos siguientes no cambian ese hecho.
        if (servicios.GetService<IActividadDeDispositivos>() is { } actividad)
        {
            await actividad.RegistrarAsync(dispositivo.DispositivoId, cancelacion);
        }

        // 4. Debe cambiar la contraseña: solo pasa lo que lo permite (FR-CORE-005).
        if (sesion.DebeCambiarContrasena && !acceso.PermiteConCambioDeContrasenaPendiente)
        {
            return await RechazarAsync(contexto, StatusCodes.Status403Forbidden, RespuestaDeError.TipoAcceso, ErroresDeCanal.DebeCambiarContrasena());
        }

        // 5. Módulo habilitado. El módulo sale de la declaración de la ruta, no del texto de la URL (SC-011).
        var modulo = endpoint.Metadata.GetMetadata<MetadatoDeModulo>()?.Codigo;
        // Con el módulo apagado solo pasa un GET marcado como lectura histórica (D-12; DEC-212). La marca no salta nada más.
        if (modulo is not null
            && !await servicios.GetRequiredService<IModulosHabilitados>().EstaHabilitadoAsync(modulo, sesion, cancelacion)
            && !EsLecturaHistorica(contexto, endpoint))
        {
            return await RechazarAsync(contexto, StatusCodes.Status403Forbidden, RespuestaDeError.TipoAcceso, ErroresDeCanal.ModuloDeshabilitado());
        }

        // 6. Tipo de PC: debe admitir el módulo de la ruta (BR-SYN-003). Va además del permiso, nunca en su lugar. Una ruta sin módulo
        // declarado se niega. La terminal de desarrollo no es una PC con tipo y no existe en producción (el arranque la rechaza).
        if (modulo is null || (!esDeDesarrollo && !await TipoDePcAdmiteAsync(servicios, dispositivo.DispositivoId, modulo, cancelacion)))
        {
            return await RechazarAsync(contexto, StatusCodes.Status403Forbidden, RespuestaDeError.TipoAcceso, ErroresDeCanal.ModuloNoAdmitido());
        }

        // 7. Permiso, consultado en esta petición (los permisos no viajan en el token).
        if (acceso.Permiso is { } permiso && !await servicios.GetRequiredService<IPermisos>().TieneAsync(permiso, cancelacion))
        {
            return await RechazarAsync(contexto, StatusCodes.Status403Forbidden, RespuestaDeError.TipoAcceso, ErroresDeCanal.PermisoDenegado());
        }

        return true;
    }

    /// <summary>Solo el método <c>GET</c> y solo con la marca explícita de la ruta: cualquier otro método o un GET sin marca se niega.</summary>
    private static bool EsLecturaHistorica(HttpContext contexto, Endpoint endpoint) =>
        HttpMethods.IsGet(contexto.Request.Method) && endpoint.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null;

    /// <summary>
    /// La terminal activa de la petición; nula si falta, no se conoce o no está activa. Si se conoce y no está activa, el motivo
    /// (<c>suspendida</c>, <c>revocada</c> o <c>no-reconocida</c>) viaja en el 403 (SPEC-SYN-001 §5). Aquí no se registra actividad.
    /// <list type="bullet">
    /// <item>Con certificado en la conexión TLS solo cuenta su huella (ADR-018, decisión 5): <c>X-Dispositivo</c> se ignora, y un
    /// certificado no registrado da <c>no-reconocida</c> aunque el encabezado traiga una PC activa del método anterior (DEC-315, P2).</item>
    /// <item>Sin certificado, el método anterior: el primer verificador que reconoce <c>X-Dispositivo</c>.</item>
    /// </list>
    /// El estado se consulta en cada petición, sin caché ni el estado de la sesión.
    /// </summary>
    private static async Task<(DispositivoVerificado? Dispositivo, string? Motivo, bool EsDeDesarrollo)> VerificarDispositivoAsync(
        IServiceProvider servicios, HttpContext contexto, CancellationToken cancelacion)
    {
        if (HuellaDeLaConexion.Leer(contexto) is { } huella)
        {
            if (servicios.GetService<IVerificadorDeEquipoPorCertificado>() is not { } porCertificado)
            {
                return (null, MotivosDeDispositivo.NoReconocida, false);
            }

            var equipo = await porCertificado.VerificarAsync(huella, cancelacion);
            return equipo.Dispositivo is { Estado: EstadoDeDispositivo.Activo } activo
                ? (activo, null, false)
                : (null, equipo.Motivo ?? MotivosDeDispositivo.NoReconocida, false);
        }

        var token = contexto.Request.Headers[EncabezadoDispositivo].ToString();
        if (string.IsNullOrWhiteSpace(token))
        {
            return (null, null, false);
        }

        foreach (var verificador in servicios.GetServices<IVerificadorDispositivo>())
        {
            if (await verificador.VerificarAsync(token, cancelacion) is { } dispositivo)
            {
                if (dispositivo.Estado != EstadoDeDispositivo.Activo)
                {
                    return (null, MotivosDeDispositivo.De(dispositivo.Estado), false);
                }

                return (dispositivo, null, verificador.EsDeDesarrollo);
            }
        }

        return (null, null, false);
    }

    private static string? TokenDeAcceso(HttpContext contexto)
    {
        var encabezado = contexto.Request.Headers.Authorization.ToString();
        return encabezado.StartsWith(Esquema, StringComparison.OrdinalIgnoreCase) ? encabezado[Esquema.Length..].Trim() : null;
    }

    /// <summary>CORE y SYN se admiten siempre; el resto, según la tabla de tipos de PC. Sin módulo declarado, no (SC-011).</summary>
    private static async Task<bool> TipoDePcAdmiteAsync(IServiceProvider servicios, Guid dispositivoId, string modulo, CancellationToken cancelacion)
    {
        if (modulo is ModulosSiempreAdmitidos.Core or ModulosSiempreAdmitidos.Sincronizacion)
        {
            return true;
        }

        return servicios.GetService<IAdmisionDeModulosPorDispositivo>() is { } admision
            && await admision.AdmiteAsync(dispositivoId, modulo, cancelacion);
    }

    private static async Task<bool> RechazarAsync(HttpContext contexto, int estado, string tipo, Plataforma.Compartido.ErrorRegla error, string? motivo = null)
    {
        await RespuestaDeError.EscribirAsync(contexto, estado, tipo, error, motivo);
        return false;
    }

    /// <summary>
    /// Una respuesta 404 o 405 sin cuerpo (una ruta que no existe, o que existe con otro método) sale con el formato de error del
    /// catálogo. Si la ruta ya contestó algo con cuerpo, se respeta.
    /// </summary>
    private static async Task DarFormatoAsync(HttpContext contexto)
    {
        var respuesta = contexto.Response;
        if (respuesta.HasStarted || respuesta.ContentLength is not null || respuesta.ContentType is not null)
        {
            return;
        }

        switch (respuesta.StatusCode)
        {
            case StatusCodes.Status404NotFound:
                await RespuestaDeError.EscribirAsync(contexto, StatusCodes.Status404NotFound, RespuestaDeError.TipoNoEncontrado, ErroresDeCanal.RutaNoExiste());
                break;
            case StatusCodes.Status405MethodNotAllowed:
                await RespuestaDeError.EscribirAsync(contexto, StatusCodes.Status405MethodNotAllowed, RespuestaDeError.TipoMetodoNoPermitido, ErroresDeCanal.MetodoNoPermitido());
                break;
            default:
                break;
        }
    }
}

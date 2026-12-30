using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Lo que el cliente envía para abrir sesión (catalogo-api: POST /core/sesiones). <paramref name="Prueba"/> es la prueba de posesión
/// de la terminal (ADR-016); sin ella solo vale un token de terminal de desarrollo en <c>X-Dispositivo</c>. <paramref name="Huella"/> es la del
/// certificado de la conexión TLS (ADR-018, decisión 3): si viene, es lo único que identifica al equipo y la prueba y el token se ignoran.
/// </summary>
public sealed record ComandoDeInicio(
    string? NombreAcceso, string? Contrasena, string? TokenDispositivo, PruebaDePosesion? Prueba = null, HuellaDeConexion? Huella = null);

/// <summary>
/// Cómo salió la verificación de la terminal: la terminal activa, o el motivo real (para el historial) y el que se le dice al cliente. <c>Conocido</c> es la PC registrada
/// que no está activa, para atribuirle el rechazo (IT-690); nulo si no se conoce.
/// </summary>
internal sealed record VerificacionDeTerminal(DispositivoVerificado? Dispositivo, string? MotivoInterno, string? MotivoPublico, PcConocida? Conocido = null);

internal static class VerificacionDeDispositivo
{
    /// <summary>
    /// Con prueba de posesión, la verifican los verificadores de posesión (ADR-016): firma válida, desafío vigente y de un solo uso,
    /// terminal activa. Sin prueba, preguntan los verificadores cuyo token basta para abrir sesión (la terminal de desarrollo); el
    /// identificador de una PC real no es secreto y no basta.
    /// </summary>
    public static async Task<VerificacionDeTerminal> VerificarAsync(
        HuellaDeConexion? huella,
        IEnumerable<IVerificadorDeEquipoPorCertificado> equipos,
        IEnumerable<IVerificadorDispositivo> verificadores,
        IEnumerable<IVerificadorDePosesion> posesion,
        string? token,
        PruebaDePosesion? prueba,
        CancellationToken cancelacion)
    {
        if (huella is not null)
        {
            // Con certificado solo cuenta la huella (ADR-018, decisión 3; DEC-315 P2): ni la prueba de posesión ni el token se miran,
            // y sin verificador la terminal no se reconoce (falla cerrado).
            var equipo = equipos.FirstOrDefault() is { } porCertificado
                ? await porCertificado.VerificarAsync(huella, cancelacion)
                : ResultadoDeEquipo.Rechazado(MotivosDeDispositivo.NoReconocida);
            if (equipo.Dispositivo is { Estado: EstadoDeDispositivo.Activo } activo)
            {
                return new VerificacionDeTerminal(activo, null, null);
            }

            var motivo = equipo.Motivo ?? MotivosDeDispositivo.NoReconocida;
            return new VerificacionDeTerminal(
                null,
                motivo == MotivosDeDispositivo.NoReconocida ? MotivosDeSesion.DispositivoDesconocido : MotivosDeSesion.DispositivoNoActivo,
                motivo,
                equipo.Conocido);
        }

        if (prueba is not null)
        {
            var verificador = posesion.FirstOrDefault();
            if (verificador is null)
            {
                return new VerificacionDeTerminal(null, MotivosDeSesion.DispositivoDesconocido, null);
            }

            var resultado = await verificador.VerificarAsync(prueba, cancelacion);
            return resultado.Dispositivo is { } d
                ? new VerificacionDeTerminal(d, null, null)
                : new VerificacionDeTerminal(null, resultado.MotivoInterno, resultado.Motivo, resultado.Conocido);
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return new VerificacionDeTerminal(null, MotivosDeSesion.DispositivoAusente, null);
        }

        foreach (var verificador in verificadores.Where(v => v.BastaParaAbrirSesion))
        {
            if (await verificador.VerificarAsync(token, cancelacion) is { } dispositivo)
            {
                return dispositivo.Estado == EstadoDeDispositivo.Activo
                    ? new VerificacionDeTerminal(dispositivo, null, null)
                    : new VerificacionDeTerminal(
                        null, MotivosDeSesion.DispositivoNoActivo, MotivosDeDispositivo.De(dispositivo.Estado), new PcConocida(dispositivo.DispositivoId, dispositivo.SucursalId));
            }
        }

        return new VerificacionDeTerminal(null, MotivosDeSesion.DispositivoDesconocido, null);
    }
}

/// <summary>
/// Inicia sesión (SPEC-CORE-001 §6.1, IT-005 P5). Valida, en este orden: la terminal, las credenciales, el estado del
/// usuario, que la contraseña temporal no haya vencido y que alguna asignación de rol cubra la sucursal de la terminal. Todo rechazo distinto del de la terminal
/// responde lo mismo, y el motivo real queda en <c>core_sesion</c>. Un rechazo es un resultado, no un fallo: el intento y
/// el contador de fallos se guardan.
/// </summary>
public sealed class IniciarSesion(
    IConexionOperacion operacion,
    IEnumerable<IVerificadorDeEquipoPorCertificado> equipos,
    IEnumerable<IVerificadorDispositivo> verificadores,
    IEnumerable<IVerificadorDePosesion> posesion,
    IRepositorioSucursales sucursales,
    IRepositorioUsuarios usuarios,
    IRepositorioAsignaciones asignaciones,
    IRepositorioSesiones sesiones,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    LimitadorDeRechazos limitador,
    IOptions<OpcionesDeSesion> opciones,
    IEventos eventos)
{
    private readonly AccesosDeSesion _accesos = new(eventos, sucursales);

    public Task<Resultado<ResultadoDeInicio>> EjecutarAsync(ComandoDeInicio comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return operacion.EjecutarAsync(ct => IniciarAsync(comando, ct), cancelacion);
    }

    private async Task<Resultado<ResultadoDeInicio>> IniciarAsync(ComandoDeInicio comando, CancellationToken ct)
    {
        var configuracion = opciones.Value;
        var ahora = reloj.Ahora;

        var terminal = await VerificacionDeDispositivo.VerificarAsync(comando.Huella, equipos, verificadores, posesion, comando.TokenDispositivo, comando.Prueba, ct);
        if (terminal.Dispositivo is not { } dispositivo)
        {
            // Una PC registrada que no está activa conserva su id y su sucursal en el rechazo (IT-690); la sucursal, solo si existe en esta base.
            var conocida = terminal.Conocido;
            var sucursalConocida = conocida is not null && await sucursales.BuscarUbicacionAsync(conocida.SucursalId, ct) is not null ? conocida.SucursalId : (Guid?)null;
            await RegistrarRechazoAsync(terminal.MotivoInterno!, null, sucursalConocida, conocida?.DispositivoId, ahora, ct);
            return Resultado.Correcto(ResultadoDeInicio.Rechazado(RechazoDeInicio.Dispositivo, terminal.MotivoPublico));
        }

        var ubicacion = await sucursales.BuscarUbicacionAsync(dispositivo.SucursalId, ct);
        if (ubicacion is null)
        {
            await RegistrarRechazoAsync(MotivosDeSesion.DispositivoSinSucursal, null, null, dispositivo.DispositivoId, ahora, ct);
            return Resultado.Correcto(ResultadoDeInicio.Rechazado(RechazoDeInicio.Dispositivo, null));
        }

        var origen = new OrigenDelCambio(null, dispositivo.DispositivoId);
        var nombreAcceso = (comando.NombreAcceso ?? string.Empty).Trim();
        var contrasena = comando.Contrasena ?? string.Empty;

        // Una cuenta se busca solo con un nombre posible. Siempre se gasta una derivación, exista o no la cuenta, para que el
        // tiempo no revele qué usuarios existen (P3). Una contraseña más larga que el máximo nunca coincide.
        var usuario = nombreAcceso.Length is > 0 and <= Usuario.LongitudNombreAcceso
            ? await usuarios.BuscarParaAutenticarAsync(ubicacion.OrganizacionId, nombreAcceso, ct)
            : null;
        var cabe = contrasena.Length <= PoliticaDeContrasena.LongitudMaxima;
        var correcta = usuario is not null && cabe
            ? DerivacionDeContrasena.Verificar(contrasena, usuario.ResumenContrasena)
            : DerivacionDeContrasena.VerificarContraNadie(cabe ? contrasena : string.Empty, configuracion.IteracionesContrasena);

        if (!correcta)
        {
            // Solo una cuenta que puede intentar entrar cuenta el fallo. Mientras dura un bloqueo no se cuenta nada.
            if (usuario is { Estado: EstadoDeUsuario.Activo } && !usuario.TieneBloqueoTemporal(ahora))
            {
                var fallo = usuario.RegistrarFalloDeAcceso(
                    ahora, configuracion.PoliticaDeBloqueo, ZonaDelNegocio.DiaLocal(ahora, ubicacion.ZonaHoraria), origen);
                await usuarios.GuardarAsync(ct);
                await RegistroDeBloqueos.AnotarAsync(fallo, sesiones, identificadores, usuario.Id, ubicacion.SucursalId, dispositivo.DispositivoId, ahora, _accesos, ct);
            }

            await RegistrarRechazoAsync(MotivosDeSesion.Credenciales, usuario?.Id, ubicacion.SucursalId, dispositivo.DispositivoId, ahora, ct);
            return Resultado.Correcto(ResultadoDeInicio.Rechazado(RechazoDeInicio.Credenciales, null));
        }

        var motivo = MotivoDeEstado(usuario!, ahora);
        if (motivo is null && usuario!.ContrasenaTemporalVencida(ahora))
        {
            // La temporal venció: la respuesta es la de siempre y solo el administrador puede restablecerla (DEC-085).
            motivo = MotivosDeSesion.ContrasenaTemporalVencida;
        }

        if (motivo is null && ubicacion.Estado != EstadoSucursal.Activa)
        {
            // Una sucursal suspendida no acepta operaciones nuevas (SPEC-CORE-001 §6, punto 4): tampoco sesiones nuevas.
            motivo = MotivosDeSesion.SucursalNoActiva;
        }

        if (motivo is null && !await asignaciones.CubreSucursalAsync(usuario!.Id, ubicacion, ct))
        {
            motivo = MotivosDeSesion.SinAsignacion;
        }

        if (motivo is not null)
        {
            await RegistrarRechazoAsync(motivo, usuario!.Id, ubicacion.SucursalId, dispositivo.DispositivoId, ahora, ct);
            return Resultado.Correcto(ResultadoDeInicio.Rechazado(RechazoDeInicio.Credenciales, null));
        }

        usuario!.RegistrarAccesoCorrecto(ahora, origen);
        await usuarios.GuardarAsync(ct);

        var (tokenAcceso, resumenAcceso) = TokenOpaco.Generar();
        var (tokenRenovacion, resumenRenovacion) = TokenOpaco.Generar();
        var sesion = Sesion.Abrir(
            identificadores.Nuevo(),
            usuario.Id,
            ubicacion.SucursalId,
            dispositivo.DispositivoId,
            resumenAcceso,
            resumenRenovacion,
            configuracion.VidaAcceso,
            configuracion.VidaRenovacion,
            ahora);
        await _accesos.AgregarAsync(sesiones, sesion, ahora, ct);

        var tokens = new TokensDeSesion(tokenAcceso, sesion.AccesoVenceEn!.Value, tokenRenovacion, sesion.RenovacionVenceEn!.Value);
        return Resultado.Correcto(ResultadoDeInicio.Aceptado(
            new SesionIniciada(sesion.Id, usuario.Id, ubicacion.SucursalId, usuario.DebeCambiarContrasena, tokens)));
    }

    private static string? MotivoDeEstado(Usuario usuario, DateTimeOffset ahora) => usuario.Estado switch
    {
        EstadoDeUsuario.Bloqueado => MotivosDeSesion.UsuarioBloqueado,
        EstadoDeUsuario.Desactivado => MotivosDeSesion.UsuarioDesactivado,
        _ => usuario.TieneBloqueoTemporal(ahora) ? MotivosDeSesion.BloqueoTemporal : null,
    };

    /// <summary>
    /// Escribe el rechazo en el historial de accesos, salvo que la terminal haya llegado a su tope de la ventana (m1): el intento
    /// se responde igual y el contador de fallos del usuario sigue contando, pero ya no crece la tabla.
    /// </summary>
    private async Task RegistrarRechazoAsync(
        string motivo, Guid? usuarioId, Guid? sucursalId, Guid? dispositivoId, DateTimeOffset ahora, CancellationToken ct)
    {
        var configuracion = opciones.Value;
        var terminal = dispositivoId?.ToString() ?? LimitadorDeRechazos.TerminalDesconocida;
        if (limitador.Permitir(terminal, ahora, configuracion.RechazosPorVentana, configuracion.VentanaDeRechazos))
        {
            await _accesos.AgregarAsync(sesiones, Sesion.Rechazar(identificadores.Nuevo(), motivo, usuarioId, sucursalId, dispositivoId, ahora), ahora, ct);
        }
    }
}

/// <summary>
/// Valida el token de acceso de una petición (IT-005 P6): busca su resumen y comprueba la vigencia, que la sesión no esté
/// cerrada y el estado del usuario. Por eso un usuario bloqueado con sesión activa se rechaza en la siguiente petición
/// (PS-06), y un token alterado o vencido, también (PS-02). Si es válida, llena el contexto de la operación.
/// El bloqueo temporal por intentos fallidos solo impide abrir sesión nueva: no corta las que ya están abiertas.
/// </summary>
public sealed class ValidarSesion(
    IRepositorioSesiones sesiones,
    IRepositorioUsuarios usuarios,
    IRepositorioSucursales sucursales,
    ContextoDeOperacion contexto,
    IReloj reloj) : IValidadorDeSesion
{
    public Task<Resultado<SesionActual>> ValidarAsync(string? tokenAcceso, CancellationToken cancelacion) =>
        EjecutarAsync(tokenAcceso, cancelacion);

    public async Task<Resultado<SesionActual>> EjecutarAsync(string? tokenAcceso, CancellationToken cancelacion)
    {
        if (!TokenOpaco.TieneForma(tokenAcceso))
        {
            return Resultado.Fallo<SesionActual>(ErroresCore.SesionNoValida());
        }

        var sesion = await sesiones.BuscarPorAccesoAsync(TokenOpaco.Resumir(tokenAcceso!), cancelacion);
        if (sesion is not { UsuarioId: { } usuarioId, SucursalId: { } sucursalId } || !sesion.AccesoVigente(reloj.Ahora))
        {
            return Resultado.Fallo<SesionActual>(ErroresCore.SesionNoValida());
        }

        var usuario = await usuarios.BuscarPorIdAsync(usuarioId, cancelacion);
        var ubicacion = await sucursales.BuscarUbicacionAsync(sucursalId, cancelacion);
        if (usuario is not { Estado: EstadoDeUsuario.Activo } || ubicacion is not { Estado: EstadoSucursal.Activa } || ubicacion.OrganizacionId != usuario.OrganizacionId
            || usuario.ContrasenaTemporalVencida(reloj.Ahora))
        {
            return Resultado.Fallo<SesionActual>(ErroresCore.SesionNoValida());
        }

        var actual = new SesionActual(
            sesion.Id,
            usuario.Id,
            ubicacion.OrganizacionId,
            ubicacion.EmpresaId,
            ubicacion.SucursalId,
            sesion.DispositivoId ?? Guid.Empty,
            usuario.DebeCambiarContrasena);
        contexto.Establecer(actual);
        return Resultado.Correcto(actual);
    }
}

/// <summary>
/// Renueva los tokens (PS-07, IT-005 P2). Rota el de renovación. Usar uno ya rotado, o usar el actual desde otra terminal,
/// cierra la sesión: es señal de que el token se copió. No extiende la sesión: el tope de 10 horas contado desde el inicio no
/// se mueve (DEC-085); pasado el tope, la renovación cierra la sesión.
/// </summary>
public sealed class RenovarSesion(
    IConexionOperacion operacion,
    IEnumerable<IVerificadorDeEquipoPorCertificado> equipos,
    IEnumerable<IVerificadorDispositivo> verificadores,
    IEnumerable<IVerificadorDePosesion> posesion,
    IRepositorioSesiones sesiones,
    IRepositorioUsuarios usuarios,
    IRepositorioSucursales sucursales,
    IReloj reloj,
    IOptions<OpcionesDeSesion> opciones,
    IEventos eventos)
{
    private readonly AccesosDeSesion _accesos = new(eventos, sucursales);

    public Task<Resultado<ResultadoDeRenovacion>> EjecutarAsync(
        string? tokenRenovacion, string? tokenDispositivo, CancellationToken cancelacion) =>
        EjecutarAsync(tokenRenovacion, tokenDispositivo, null, cancelacion);

    public Task<Resultado<ResultadoDeRenovacion>> EjecutarAsync(
        string? tokenRenovacion, string? tokenDispositivo, PruebaDePosesion? prueba, CancellationToken cancelacion) =>
        EjecutarAsync(tokenRenovacion, tokenDispositivo, prueba, null, cancelacion);

    public Task<Resultado<ResultadoDeRenovacion>> EjecutarAsync(
        string? tokenRenovacion, string? tokenDispositivo, PruebaDePosesion? prueba, HuellaDeConexion? huella, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(ct => RenovarSinConflictosAsync(tokenRenovacion, tokenDispositivo, prueba, huella, ct), cancelacion);

    /// <summary>
    /// Dos peticiones simultáneas sobre la misma sesión (renovar con el mismo token, o renovar y cerrar) chocan en la versión
    /// de la fila: la que pierde no tiene un token vigente ni una sesión que cerrar, así que se rechaza como sesión no válida.
    /// Se captura en toda rama que guarda, no solo en la rotación.
    /// </summary>
    private async Task<Resultado<ResultadoDeRenovacion>> RenovarSinConflictosAsync(
        string? tokenRenovacion, string? tokenDispositivo, PruebaDePosesion? prueba, HuellaDeConexion? huella, CancellationToken ct)
    {
        try
        {
            return await RenovarAsync(tokenRenovacion, tokenDispositivo, prueba, huella, ct);
        }
        catch (ConflictoDeVersionException)
        {
            return Rechazo(RechazoDeRenovacion.Sesion);
        }
    }

    private async Task<Resultado<ResultadoDeRenovacion>> RenovarAsync(
        string? tokenRenovacion, string? tokenDispositivo, PruebaDePosesion? prueba, HuellaDeConexion? huella, CancellationToken ct)
    {
        var configuracion = opciones.Value;
        var ahora = reloj.Ahora;

        var terminal = await VerificacionDeDispositivo.VerificarAsync(huella, equipos, verificadores, posesion, tokenDispositivo, prueba, ct);
        if (terminal.Dispositivo is not { } dispositivo)
        {
            return Resultado.Correcto(ResultadoDeRenovacion.Rechazado(RechazoDeRenovacion.Dispositivo, terminal.MotivoPublico));
        }

        if (!TokenOpaco.TieneForma(tokenRenovacion))
        {
            return Rechazo(RechazoDeRenovacion.Sesion);
        }

        var resumen = TokenOpaco.Resumir(tokenRenovacion!);
        var origen = new OrigenDelCambio(null, dispositivo.DispositivoId);

        var sesion = await sesiones.BuscarParaModificarPorRenovacionAsync(resumen, ct);
        if (sesion is null)
        {
            // Un token que ya se rotó: quien lo usa no es quien tiene el vigente. La sesión se cierra.
            var reutilizada = await sesiones.BuscarParaModificarPorRenovacionAnteriorAsync(resumen, ct);
            if (reutilizada is not null)
            {
                await _accesos.CerrarAsync(sesiones, reutilizada, MotivosDeSesion.RenovacionReutilizada, ahora, origen, ct);
            }

            return Rechazo(RechazoDeRenovacion.Sesion);
        }

        if (sesion.DispositivoId != dispositivo.DispositivoId)
        {
            await _accesos.CerrarAsync(sesiones, sesion, MotivosDeSesion.OtroDispositivo, ahora, origen, ct);
            return Rechazo(RechazoDeRenovacion.Sesion);
        }

        if (!sesion.RenovacionVigente(ahora))
        {
            await _accesos.CerrarAsync(sesiones, sesion, MotivosDeSesion.RenovacionVencida, ahora, origen, ct);
            return Rechazo(RechazoDeRenovacion.Sesion);
        }

        var usuario = sesion.UsuarioId is { } id ? await usuarios.BuscarPorIdAsync(id, ct) : null;
        if (usuario is { Estado: EstadoDeUsuario.Activo } && usuario.ContrasenaTemporalVencida(ahora))
        {
            await _accesos.CerrarAsync(sesiones, sesion, MotivosDeSesion.ContrasenaTemporalVencida, ahora, origen, ct);
            return Rechazo(RechazoDeRenovacion.Sesion);
        }

        if (usuario is not { Estado: EstadoDeUsuario.Activo })
        {
            await _accesos.CerrarAsync(sesiones, sesion, MotivosDeSesion.UsuarioNoActivo, ahora, origen, ct);
            return Rechazo(RechazoDeRenovacion.Sesion);
        }

        // Una sucursal suspendida no acepta operaciones nuevas: la sesión no sigue rotando tokens, igual que el inicio y la validación.
        var ubicacion = sesion.SucursalId is { } sucursalId ? await sucursales.BuscarUbicacionAsync(sucursalId, ct) : null;
        if (ubicacion is not { Estado: EstadoSucursal.Activa })
        {
            await _accesos.CerrarAsync(sesiones, sesion, MotivosDeSesion.SucursalNoActiva, ahora, origen, ct);
            return Rechazo(RechazoDeRenovacion.Sesion);
        }

        var (tokenAcceso, resumenAcceso) = TokenOpaco.Generar();
        var (nuevoRenovacion, resumenRenovacion) = TokenOpaco.Generar();
        sesion.Renovar(resumenAcceso, resumenRenovacion, configuracion.VidaAcceso, ahora, origen);
        await sesiones.GuardarAsync(ct);

        return Resultado.Correcto(ResultadoDeRenovacion.Renovado(
            new TokensDeSesion(tokenAcceso, sesion.AccesoVenceEn!.Value, nuevoRenovacion, sesion.RenovacionVenceEn!.Value)));
    }

    private static Resultado<ResultadoDeRenovacion> Rechazo(RechazoDeRenovacion rechazo) =>
        Resultado.Correcto(ResultadoDeRenovacion.Rechazado(rechazo, null));
}

/// <summary>
/// Cierra la sesión de la petición (FR-CORE-006). Cerrar una sesión que ya está cerrada no es un error. Si otra operación
/// cambió la sesión entre la lectura y el guardado, devuelve <c>VersionObsoleta</c> y la ruta responde el mismo 401 uniforme.
/// </summary>
public sealed class CerrarSesion(
    IConexionOperacion operacion,
    IRepositorioSesiones sesiones,
    IRepositorioSucursales sucursales,
    IReloj reloj,
    IEventos eventos)
{
    private readonly AccesosDeSesion _accesos = new(eventos, sucursales);

    public Task<Resultado> EjecutarAsync(SesionActual actual, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actual);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sesion = await sesiones.BuscarParaModificarAsync(actual.SesionId, ct);
                if (sesion is null || sesion.UsuarioId != actual.UsuarioId)
                {
                    return Resultado.Fallo(ErroresCore.NoExiste("Sesión"));
                }

                try
                {
                    await _accesos.CerrarAsync(sesiones, sesion, MotivosDeSesion.CierreDelUsuario, reloj.Ahora, new OrigenDelCambio(actual.UsuarioId, actual.DispositivoId), ct);
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo(ErroresCore.VersionObsoleta("Sesión"));
                }

                return Resultado.Correcto();
            },
            cancelacion);
    }
}

/// <summary>
/// Historial de accesos de un usuario (FR-CORE-006; SPEC-CORE-001 §5.1). El usuario debe ser visible para la empresa de la sesión
/// (DEC-091) y solo salen y se cuentan los accesos en sucursales de esa empresa (BR-CORE-001). No cambia nada.
/// </summary>
public sealed class ConsultarHistorialDeAccesos(IRepositorioUsuarios usuarios, IRepositorioSesiones sesiones)
{
    public async Task<Resultado<PaginaDeDatos<AccesoDto>>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, Guid usuarioId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        if (await usuarios.BuscarDeEmpresaAsync(organizacionId, empresaId, usuarioId, cancelacion) is null)
        {
            return Resultado.Fallo<PaginaDeDatos<AccesoDto>>(ErroresCore.NoExiste("Usuario"));
        }

        var accesos = await sesiones.ListarDeUsuarioEnEmpresaAsync(empresaId, usuarioId, pagina, cancelacion);
        return Resultado.Correcto(accesos.Convertir(AccesoDto.De));
    }
}

/// <summary>Resultado de verificar la contraseña de la sesión: si fue correcta y cuántos intentos quedan antes del siguiente bloqueo.</summary>
public sealed record ResultadoDeVerificacion(bool Correcta, int IntentosRestantes);

/// <summary>
/// Verifica la contraseña del usuario de la sesión sin abrir una sesión nueva (DEC-088, b): lo usa la pantalla de desbloqueo.
/// Cuenta para el bloqueo igual que el inicio de sesión: un fallo suma, el quinto bloquea y un acierto reinicia el contador.
/// Con la cuenta bloqueada no verifica nada y responde cero intentos. Un rechazo no es un fallo de la operación: el contador se guarda.
/// </summary>
public sealed class VerificarContrasena(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    IRepositorioSucursales sucursales,
    IRepositorioSesiones sesiones,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IOptions<OpcionesDeSesion> opciones,
    IEventos eventos)
{
    private readonly AccesosDeSesion _accesos = new(eventos, sucursales);

    public Task<Resultado<ResultadoDeVerificacion>> EjecutarAsync(SesionActual sesion, string? contrasena, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var configuracion = opciones.Value;
                var politica = configuracion.PoliticaDeBloqueo;
                var ahora = reloj.Ahora;
                var usuario = await usuarios.BuscarParaAutenticarPorIdAsync(sesion.OrganizacionId, sesion.UsuarioId, ct);
                if (usuario is null)
                {
                    return Resultado.Fallo<ResultadoDeVerificacion>(ErroresCore.SesionNoValida());
                }

                if (usuario.IntentosRestantes(ahora, politica) == 0)
                {
                    return Resultado.Correcto(new ResultadoDeVerificacion(false, 0));
                }

                var origen = new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId);
                var texto = contrasena ?? string.Empty;
                var correcta = texto.Length <= PoliticaDeContrasena.LongitudMaxima
                    && DerivacionDeContrasena.Verificar(texto, usuario.ResumenContrasena);
                try
                {
                    if (correcta)
                    {
                        usuario.RegistrarAccesoCorrecto(ahora, origen);
                        await usuarios.GuardarAsync(ct);
                        return Resultado.Correcto(new ResultadoDeVerificacion(true, usuario.IntentosRestantes(ahora, politica)));
                    }

                    var ubicacion = await sucursales.BuscarUbicacionAsync(sesion.SucursalId, ct);
                    var fallo = usuario.RegistrarFalloDeAcceso(ahora, politica, ZonaDelNegocio.DiaLocal(ahora, ubicacion?.ZonaHoraria), origen);
                    await usuarios.GuardarAsync(ct);
                    await RegistroDeBloqueos.AnotarAsync(fallo, sesiones, identificadores, usuario.Id, sesion.SucursalId, sesion.DispositivoId, ahora, _accesos, ct);
                    return Resultado.Correcto(new ResultadoDeVerificacion(false, usuario.IntentosRestantes(ahora, politica)));
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo<ResultadoDeVerificacion>(ErroresCore.VersionObsoleta("Usuario"));
                }
            },
            cancelacion);
    }
}

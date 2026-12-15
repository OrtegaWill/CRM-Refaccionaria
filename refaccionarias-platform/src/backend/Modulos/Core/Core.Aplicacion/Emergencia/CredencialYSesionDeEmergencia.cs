using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Aplicacion.Emergencia;

/// <summary>Valores de la sesión de emergencia en el central (SPEC-SYN-005 §9; ADR-015 punto 6; IT-609).</summary>
public static class ReglasDeEmergencia
{
    /// <summary>El token vale 10 horas y solo desde la PC que firmó.</summary>
    public static readonly TimeSpan DuracionDeSesion = TimeSpan.FromHours(10);

    /// <summary>Permisos de SYN que CORE comprueba por código (CORE no referencia a SYN; los declara <c>DeclaracionSincronizacion</c>).</summary>
    public const string PermisoActivar = "syn.emergencia.activar";

    public const string PermisoOperar = "syn.emergencia.operar";

    public const string EntidadCredencial = "core_credencial_central";

    public const string EntidadSesion = "core_sesion_emergencia";

    /// <summary>Resultado del intento de acceso cuando la sesión se abrió (no cuenta como fallo ni como origen habitual del portal).</summary>
    public const string IntentoCorrecto = "emergencia_correcta";

    /// <summary>La cuenta del límite de intentos: separada de la del portal por el prefijo.</summary>
    public static byte[] Cuenta(string? nombreAcceso) =>
        SHA256.HashData(Encoding.UTF8.GetBytes("emergencia|" + (nombreAcceso ?? string.Empty).Trim().ToLowerInvariant()));
}

internal static class PermisoEnSucursal
{
    /// <summary>Verdadero si el usuario trae el permiso por un rol de la empresa asignado a la organización, a la empresa o a esa sucursal.</summary>
    public static async Task<bool> TieneAsync(ComandosSql sql, Guid usuarioId, Guid organizacionId, Guid empresaId, Guid sucursalId, string permiso, CancellationToken ct) =>
        await sql.EscalarAsync(
            "SELECT 1 FROM core_asignacion_rol a JOIN core_rol r ON r.id = a.rol_id JOIN core_rol_permiso rp ON rp.rol_id = r.id JOIN core_permiso p ON p.id = rp.permiso_id "
            + "WHERE a.usuario_id = @u AND p.codigo = @p AND r.empresa_id = @e "
            + "AND ((a.tipo_alcance = 'organizacion' AND a.alcance_id = @o) OR (a.tipo_alcance = 'empresa' AND a.alcance_id = @e) OR (a.tipo_alcance = 'sucursal' AND a.alcance_id = @s)) LIMIT 1",
            ct, ("@u", usuarioId), ("@p", permiso), ("@e", empresaId), ("@o", organizacionId), ("@s", sucursalId)) is not null;
}

public sealed record CredencialDeEmergenciaDto(Guid Id, Guid UsuarioId, Guid SucursalId, string Estado, int Version);

/// <summary>Una credencial de emergencia en la lista del portal (IT-679a): nunca lleva el resumen de la contraseña.</summary>
public sealed record CredencialDeEmergenciaListadaDto(
    Guid UsuarioId, string NombreAcceso, string Estado, DateTimeOffset AltaEn, Guid AltaPor, DateTimeOffset? ActualizadaEn, Guid? ActualizadaPor);

/// <summary>
/// En el central: alta y baja de la credencial de emergencia de un usuario (IT-609 punto 3; DV2-06 = B). Lo hace un usuario del portal con
/// <c>syn.emergencia.activar</c> en la sucursal (D4); la contraseña sigue la regla del portal y se guarda con su misma derivación (D5). Bitácora sin el resumen.
/// La baja cierra las sesiones de emergencia abiertas del usuario. Las rutas del portal van en otra ficha.
/// </summary>
public sealed class AdministrarCredencialDeEmergencia(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDelPortal> opciones)
{
    private static ErrorRegla NoExiste(string recurso) => new(RespuestasApi.CodigoNoExiste, $"{recurso} no existe.");

    private static ErrorRegla SinPermiso() => new(RespuestasApi.CodigoPermisoDenegado, $"Hace falta {ReglasDeEmergencia.PermisoActivar} en la sucursal.");

    /// <summary>
    /// Las credenciales de emergencia dadas de alta en la sucursal (IT-679a), activas y de baja, por nombre de acceso. La sucursal debe ser de la empresa de
    /// la sesión (404) y quien pregunta debe tener <c>syn.emergencia.activar</c> en ella (403). El resumen nunca se lee.
    /// </summary>
    public Task<Resultado<IReadOnlyList<CredencialDeEmergenciaListadaDto>>> ListarAsync(SesionDePortal sesion, Guid sucursalId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            if (sesion.EmpresaId is not { } empresa
                || await sql.EscalarAsync("SELECT 1 FROM core_sucursal WHERE id = @s AND empresa_id = @e", ct, ("@s", sucursalId), ("@e", empresa)) is null)
            {
                return Resultado.Fallo<IReadOnlyList<CredencialDeEmergenciaListadaDto>>(NoExiste("Sucursal"));
            }

            if (!await PermisoEnSucursal.TieneAsync(sql, sesion.UsuarioId, sesion.OrganizacionId, empresa, sucursalId, ReglasDeEmergencia.PermisoActivar, ct))
            {
                return Resultado.Fallo<IReadOnlyList<CredencialDeEmergenciaListadaDto>>(SinPermiso());
            }

            var filas = await sql.ListarAsync(
                "SELECT c.usuario_id, u.nombre_acceso, c.estado, c.creado_en, c.creado_por, c.actualizado_en, c.actualizado_por FROM core_credencial_central c "
                + "JOIN core_usuario u ON u.id = c.usuario_id AND u.organizacion_id = c.organizacion_id "
                + "WHERE c.sucursal_id = @s AND c.empresa_id = @e AND c.organizacion_id = @o ORDER BY u.nombre_acceso, c.usuario_id",
                l => new CredencialDeEmergenciaListadaDto(
                    l.GetGuid(0), l.GetString(1), l.GetString(2), ComandosSql.Fecha(l, 3), l.GetGuid(4), ComandosSql.FechaONula(l, 5), ComandosSql.GuidONulo(l, 6)),
                ct, ("@s", sucursalId), ("@e", empresa), ("@o", sesion.OrganizacionId));
            return Resultado.Correcto(filas);
        }, cancelacion);
    }

    public Task<Resultado<CredencialDeEmergenciaDto>> DarDeAltaAsync(
        SesionDePortal sesion, Guid sucursalId, Guid usuarioId, string? contrasena, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            if (sesion.EmpresaId is not { } empresa
                || await sql.EscalarAsync("SELECT 1 FROM core_sucursal WHERE id = @s AND empresa_id = @e", ct, ("@s", sucursalId), ("@e", empresa)) is null)
            {
                return Resultado.Fallo<CredencialDeEmergenciaDto>(NoExiste("Sucursal"));
            }

            if (!await PermisoEnSucursal.TieneAsync(sql, sesion.UsuarioId, sesion.OrganizacionId, empresa, sucursalId, ReglasDeEmergencia.PermisoActivar, ct))
            {
                return Resultado.Fallo<CredencialDeEmergenciaDto>(SinPermiso());
            }

            var usuario = await sql.PrimeroAsync(
                "SELECT nombre_acceso, estado FROM core_usuario WHERE id = @u AND organizacion_id = @o",
                l => new { Nombre = l.GetString(0), Estado = l.GetString(1) }, ct, ("@u", usuarioId), ("@o", sesion.OrganizacionId));
            var actual = usuario is null ? null : await sql.PrimeroAsync(
                "SELECT id, empresa_id, sucursal_id, estado, version FROM core_credencial_central WHERE usuario_id = @u FOR UPDATE",
                l => new { Id = l.GetGuid(0), Empresa = l.GetGuid(1), Sucursal = l.GetGuid(2), Estado = l.GetString(3), Version = l.GetInt32(4) }, ct, ("@u", usuarioId));
            if (usuario is null || (actual is not null && actual.Empresa != empresa))
            {
                return Resultado.Fallo<CredencialDeEmergenciaDto>(NoExiste("Usuario"));
            }

            var o = opciones.Value;
            var errores = new List<DetalleError>();
            if (usuario.Estado != "activo")
            {
                errores.Add(new DetalleError("usuarioId", "El usuario no está activo."));
            }

            ContrasenaDelPortal.Validar("contrasena", contrasena, usuario.Nombre, o.LongitudMinimaContrasena, errores);
            if (errores.Count > 0)
            {
                return Resultado.Fallo<CredencialDeEmergenciaDto>(new ErrorRegla("core.datos_invalidos", "La credencial de emergencia no cumple la regla del portal.", errores));
            }

            var ahora = reloj.Ahora;
            var resumen = ContrasenaDelPortal.Derivar(contrasena!, o.Clave(), o.IteracionesContrasena);
            CredencialDeEmergenciaDto dto;
            if (actual is null)
            {
                dto = new CredencialDeEmergenciaDto(identificadores.Nuevo(), usuarioId, sucursalId, "activa", 1);
                _ = await sql.EjecutarAsync(
                    "INSERT INTO core_credencial_central (id, organizacion_id, empresa_id, sucursal_id, usuario_id, resumen, estado, creado_en, creado_por) "
                    + "VALUES (@id, @o, @e, @s, @u, @r, 'activa', @t, @por)",
                    ct, ("@id", dto.Id), ("@o", sesion.OrganizacionId), ("@e", empresa), ("@s", sucursalId), ("@u", usuarioId), ("@r", resumen), ("@t", ahora), ("@por", sesion.UsuarioId));
            }
            else
            {
                dto = new CredencialDeEmergenciaDto(actual.Id, usuarioId, sucursalId, "activa", actual.Version + 1);
                _ = await sql.EjecutarAsync(
                    "UPDATE core_credencial_central SET resumen = @r, estado = 'activa', sucursal_id = @s, actualizado_en = @t, actualizado_por = @por, version = version + 1 "
                    + "WHERE id = @id AND empresa_id = @e",
                    ct, ("@r", resumen), ("@s", sucursalId), ("@t", ahora), ("@por", sesion.UsuarioId), ("@id", actual.Id), ("@e", empresa));
            }

            await EscritorDeBitacora.EscribirAsync(
                operacion, ReglasDeEmergencia.EntidadCredencial, dto.Id, "alta",
                actual is null ? null : EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = actual.Estado, ["sucursalId"] = actual.Sucursal }),
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["usuarioId"] = usuarioId, ["estado"] = "activa", ["sucursalId"] = sucursalId }),
                sesion.UsuarioId, null, null, ct, empresa, sucursalId, ahora);
            return Resultado.Correcto(dto);
        }, cancelacion);
    }

    public Task<Resultado<CredencialDeEmergenciaDto>> DarDeBajaAsync(SesionDePortal sesion, Guid usuarioId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            var actual = sesion.EmpresaId is not { } empresa ? null : await sql.PrimeroAsync(
                "SELECT id, sucursal_id, estado, version FROM core_credencial_central WHERE usuario_id = @u AND empresa_id = @e FOR UPDATE",
                l => new { Id = l.GetGuid(0), Sucursal = l.GetGuid(1), Estado = l.GetString(2), Version = l.GetInt32(3) }, ct, ("@u", usuarioId), ("@e", empresa));
            if (actual is null)
            {
                return Resultado.Fallo<CredencialDeEmergenciaDto>(NoExiste("Credencial"));
            }

            if (!await PermisoEnSucursal.TieneAsync(sql, sesion.UsuarioId, sesion.OrganizacionId, sesion.EmpresaId!.Value, actual.Sucursal, ReglasDeEmergencia.PermisoActivar, ct))
            {
                return Resultado.Fallo<CredencialDeEmergenciaDto>(SinPermiso());
            }

            if (actual.Estado == "baja")
            {
                return Resultado.Correcto(new CredencialDeEmergenciaDto(actual.Id, usuarioId, actual.Sucursal, "baja", actual.Version));
            }

            var ahora = reloj.Ahora;
            _ = await sql.EjecutarAsync(
                "UPDATE core_credencial_central SET estado = 'baja', actualizado_en = @t, actualizado_por = @por, version = version + 1 WHERE id = @id AND empresa_id = @e",
                ct, ("@t", ahora), ("@por", sesion.UsuarioId), ("@id", actual.Id), ("@e", sesion.EmpresaId.Value));
            var cerradas = await sql.EjecutarAsync(
                "UPDATE core_sesion_emergencia SET cerrada_en = @t, version = version + 1 WHERE usuario_id = @u AND empresa_id = @e AND cerrada_en IS NULL",
                ct, ("@t", ahora), ("@u", usuarioId), ("@e", sesion.EmpresaId.Value));
            await EscritorDeBitacora.EscribirAsync(
                operacion, ReglasDeEmergencia.EntidadCredencial, actual.Id, "baja",
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = "activa" }),
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["usuarioId"] = usuarioId, ["estado"] = "baja", ["sesionesCerradas"] = cerradas }),
                sesion.UsuarioId, null, null, ct, sesion.EmpresaId.Value, actual.Sucursal, ahora);
            return Resultado.Correcto(new CredencialDeEmergenciaDto(actual.Id, usuarioId, actual.Sucursal, "baja", actual.Version + 1));
        }, cancelacion);
    }
}

/// <summary>Lo que la PC envía para abrir la sesión de emergencia: la prueba de posesión, el usuario y su credencial de emergencia.</summary>
public sealed record ComandoDeSesionDeEmergencia(PruebaDePosesion Dispositivo, string? Usuario, string? Credencial, string Origen, string? Navegador);

/// <summary>Respuesta de abrir la sesión: aceptada con su token (se entrega una vez), en espera por intentos, o rechazada (una sola respuesta para todo rechazo).</summary>
public sealed record SesionDeEmergenciaAbierta(bool Aceptada, TimeSpan? Espera, string? Token, DateTimeOffset? VenceEn)
{
    public static SesionDeEmergenciaAbierta Rechazada { get; } = new(false, null, null, null);

    public static SesionDeEmergenciaAbierta EnEspera(TimeSpan espera) => new(false, espera, null, null);
}

/// <summary>Una sesión de emergencia vigente, leída del token y comprobada en este uso.</summary>
public sealed record SesionDeEmergencia(
    Guid SesionId, Guid UsuarioId, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, Guid DispositivoId, Guid EmergenciaId, DateTimeOffset VenceEn);

/// <summary>
/// En el central: abre la sesión de emergencia (IT-609 punto 4; SPEC-SYN-005 §6 paso 2, §7 y §9; ADR-016). Exige TODO a la vez: emergencia abierta de la sucursal
/// de la PC, PC activa en el central, firma válida del desafío (que se consume aunque falle), usuario activo de la organización, credencial de emergencia activa y
/// correcta, y <c>syn.emergencia.operar</c> en esa sucursal. Un rechazo no revierte nada: el desafío consumido, el intento y la bitácora quedan. Intentos
/// fallidos con los límites del portal (<see cref="LimitesDelPortal"/>), con una cuenta propia. El token (32 bytes) vale 10 horas y queda atado a la PC.
/// </summary>
public sealed class AbrirSesionDeEmergencia(
    IConexionOperacion operacion, ComandosSql sql, IIdentidadDeEmergencia identidad, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDelPortal> opciones)
{
    public Task<Resultado<SesionDeEmergenciaAbierta>> EjecutarAsync(ComandoDeSesionDeEmergencia comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return operacion.EjecutarAsync(async ct =>
        {
            var o = opciones.Value;
            var clave = o.Clave();
            var ahora = Hora.Truncar(reloj.Ahora);
            var nombre = (comando.Usuario ?? string.Empty).Trim();
            var cuenta = ReglasDeEmergencia.Cuenta(nombre);
            var intentos = new IntentosDeAcceso(sql, identificadores);
            var espera = await new LimitesDelPortal(sql, opciones).EsperaAsync(cuenta, comando.Origen, ahora, ct);
            if (espera > TimeSpan.Zero)
            {
                await intentos.AnotarAsync(cuenta, null, comando.Origen, comando.Navegador, ResultadosDeIntento.EnEspera, ahora, ct);
                return Resultado.Correcto(SesionDeEmergenciaAbierta.EnEspera(espera));
            }

            var verificacion = await identidad.VerificarAsync(comando.Dispositivo, ct);
            var pc = verificacion.Pc;
            var usuario = pc is null || nombre.Length == 0 ? null : await sql.PrimeroAsync(
                "SELECT id, estado FROM core_usuario WHERE organizacion_id = @o AND nombre_acceso = @n",
                l => new { Id = l.GetGuid(0), Activo = l.GetString(1) == "activo" }, ct, ("@o", pc.OrganizacionId), ("@n", nombre));
            var resumen = usuario is null ? null : await sql.EscalarAsync(
                "SELECT resumen FROM core_credencial_central WHERE usuario_id = @u AND empresa_id = @e AND estado = 'activa'", ct, ("@u", usuario.Id), ("@e", pc!.EmpresaId)) as string;

            // Siempre una derivación, exista o no la credencial: la respuesta no dice qué faltó.
            var texto = comando.Credencial ?? string.Empty;
            var correcta = resumen is not null ? ContrasenaDelPortal.Verificar(texto, clave, resumen) : ContrasenaDelPortal.VerificarContraNadie(texto, clave, o.IteracionesContrasena);
            string motivo = verificacion.MotivoInterno;
            if (pc is not null)
            {
                motivo = usuario is null ? "usuario_desconocido"
                    : !usuario.Activo ? "usuario_no_activo"
                    : resumen is null ? "sin_credencial"
                    : !correcta ? "credencial_no_valida"
                    : !await PermisoEnSucursal.TieneAsync(sql, usuario.Id, pc.OrganizacionId, pc.EmpresaId, pc.SucursalId, ReglasDeEmergencia.PermisoOperar, ct) ? "sin_permiso"
                    : "ok";
            }

            if (pc is null || usuario is null || motivo != "ok")
            {
                await intentos.AnotarAsync(cuenta, usuario?.Id, comando.Origen, comando.Navegador, ResultadosDeIntento.Rechazado, ahora, ct);
                if (pc is not null)
                {
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, ReglasDeEmergencia.EntidadSesion, pc.EmergenciaId, "rechazar", null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["motivo"] = motivo, ["emergenciaId"] = pc.EmergenciaId }),
                        usuario?.Id, pc.DispositivoId, null, ct, pc.EmpresaId, pc.SucursalId, ahora);
                }

                return Resultado.Correcto(SesionDeEmergenciaAbierta.Rechazada);
            }

            await intentos.AnotarAsync(cuenta, usuario.Id, comando.Origen, comando.Navegador, ReglasDeEmergencia.IntentoCorrecto, ahora, ct);
            var (token, resumenToken) = TokenOpaco.Generar();
            var id = identificadores.Nuevo();
            var vence = ahora + ReglasDeEmergencia.DuracionDeSesion;
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_sesion_emergencia (id, organizacion_id, empresa_id, sucursal_id, usuario_id, dispositivo_id, emergencia_id, resumen, creado_en, vence_en) "
                + "VALUES (@id, @o, @e, @s, @u, @d, @m, @r, @t, @v)",
                ct, ("@id", id), ("@o", pc.OrganizacionId), ("@e", pc.EmpresaId), ("@s", pc.SucursalId), ("@u", usuario.Id), ("@d", pc.DispositivoId), ("@m", pc.EmergenciaId),
                ("@r", resumenToken), ("@t", ahora), ("@v", vence));
            await EscritorDeBitacora.EscribirAsync(
                operacion, ReglasDeEmergencia.EntidadSesion, id, "abrir", null,
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["emergenciaId"] = pc.EmergenciaId, ["venceEn"] = vence }),
                usuario.Id, pc.DispositivoId, null, ct, pc.EmpresaId, pc.SucursalId, ahora);
            return Resultado.Correcto(new SesionDeEmergenciaAbierta(true, null, token, vence));
        }, cancelacion);
    }
}

/// <summary>
/// En el central: valida el token de emergencia en cada uso (IT-609 punto 4; D6). Nulo si el token no existe, venció (10 horas), se cerró, viene de otra PC, la PC
/// ya no está activa, la emergencia ya no está abierta, el usuario no está activo, la credencial se dio de baja o el permiso ya no está.
/// </summary>
public sealed class LeerSesionDeEmergencia(IConexionOperacion operacion, ComandosSql sql, IIdentidadDeEmergencia identidad, IReloj reloj)
{
    public async Task<SesionDeEmergencia?> EjecutarAsync(string? token, Guid dispositivoId, CancellationToken cancelacion)
    {
        if (!TokenOpaco.TieneForma(token))
        {
            return null;
        }

        return (await operacion.EjecutarAsync(async ct =>
        {
            var sesion = await sql.PrimeroAsync(
                "SELECT id, usuario_id, organizacion_id, empresa_id, sucursal_id, dispositivo_id, emergencia_id, vence_en FROM core_sesion_emergencia "
                + "WHERE resumen = @r AND cerrada_en IS NULL AND vence_en > @t",
                l => new SesionDeEmergencia(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetGuid(4), l.GetGuid(5), l.GetGuid(6), ComandosSql.Fecha(l, 7)),
                ct, ("@r", TokenOpaco.Resumir(token!)), ("@t", Hora.Truncar(reloj.Ahora)));
            var vigente = sesion is not null
                && sesion.DispositivoId == dispositivoId
                && await sql.EscalarAsync(
                    "SELECT 1 FROM core_usuario u JOIN core_credencial_central c ON c.usuario_id = u.id WHERE u.id = @u AND u.estado = 'activo' AND c.estado = 'activa' AND c.empresa_id = @e",
                    ct, ("@u", sesion.UsuarioId), ("@e", sesion.EmpresaId)) is not null
                && await PermisoEnSucursal.TieneAsync(sql, sesion.UsuarioId, sesion.OrganizacionId, sesion.EmpresaId, sesion.SucursalId, ReglasDeEmergencia.PermisoOperar, ct)
                && await identidad.SigueVigenteAsync(sesion.EmpresaId, sesion.SucursalId, sesion.DispositivoId, sesion.EmergenciaId, ct);
            return Resultado.Correcto(vigente ? sesion : null);
        }, cancelacion)).Valor;
    }
}

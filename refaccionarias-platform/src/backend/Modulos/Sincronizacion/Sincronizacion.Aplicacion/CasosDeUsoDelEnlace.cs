using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Parámetros técnicos del enlace (SPEC-SYN-002 §7.1 y §12; SC-034, T-b y T-i). Ninguno es dato del negocio; son revisables.</summary>
public static class ReglasDelEnlace
{
    /// <summary>Vida del código de enlace: la del código de PC (SC-034, T-i).</summary>
    public static readonly TimeSpan VidaDelCodigo = CodigoActivacion.Vigencia;

    /// <summary>Vida del token del enlace (§12: 1 hora).</summary>
    public static readonly TimeSpan VidaDelToken = TimeSpan.FromHours(1);

    public const string Adoptar = "adoptar";
    public const string Nueva = "nueva";

    public const string PorEnlazar = "porEnlazar";
    public const string Activo = "activo";
    public const string Suspendido = "suspendido";
    public const string Revocado = "revocado";

    /// <summary>Entidad de la bitácora para los cambios del enlace.</summary>
    public const string EntidadDeBitacora = "enlace";

    public static bool EsModo(string? modo) => modo is Adoptar or Nueva;

    /// <summary>Huella de una clave pública: SHA-256 de su JWK canónico.</summary>
    public static byte[] Huella(ClavePublica clave)
    {
        ArgumentNullException.ThrowIfNull(clave);
        return SHA256.HashData(Encoding.UTF8.GetBytes(clave.Jwk));
    }

    /// <summary>Resumen SHA-256 de un secreto en claro (código, desafío o token): lo único que se guarda.</summary>
    public static byte[] Resumir(string texto) => SHA256.HashData(Encoding.UTF8.GetBytes(texto));
}

/// <summary>Quién administra el enlace desde el portal (SYN-003): la organización y la empresa salen de su sesión, nunca del cuerpo (BR-CORE-001).</summary>
public sealed record SesionDelPortal(Guid OrganizacionId, Guid EmpresaId, Guid UsuarioId);

public sealed record CodigoDeEnlaceDto(Guid EnlaceId, string Codigo, string Modo, DateTimeOffset VenceEn);

public sealed record AltaDeEnlaceDto(Guid EnlaceId, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, string Modo, int Epoca);

public sealed record DesafioDeEnlaceDto(string Desafio, DateTimeOffset VenceEn);

public sealed record AccesoDeEnlaceDto(string Token, DateTimeOffset VenceEn, Guid EnlaceId, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, int Epoca);

public sealed record EstadoDeEnlaceDto(Guid EnlaceId, Guid SucursalId, string Estado, int Version);

/// <summary>Identidad de la sucursal que llama al central: sale del enlace del token, nunca del cuerpo (BR-CORE-001/002).</summary>
public sealed record IdentidadDelEnlace(Guid EnlaceId, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, int Epoca);

/// <summary>Un rechazo del enlace que la ruta traduce a su respuesta: 403 con el código, o 429 por límite.</summary>
public sealed record RechazoDeEnlace(ErrorRegla Error, bool PorLimite = false);

/// <summary>Resultado de una petición del enlace: el valor o el rechazo. Un rechazo no revierte lo ya escrito (el intento, el desafío consumido).</summary>
public sealed record RespuestaDelEnlace<T>(T? Valor, RechazoDeEnlace? Rechazo)
    where T : class
{
}

/// <summary>Fábricas de <see cref="RespuestaDelEnlace{T}"/>.</summary>
public static class RespuestaDelEnlace
{
    public static RespuestaDelEnlace<T> Con<T>(T valor)
        where T : class => new(valor, null);

    public static RespuestaDelEnlace<T> Sin<T>(ErrorRegla error, bool porLimite = false)
        where T : class => new(null, new RechazoDeEnlace(error, porLimite));
}

/// <summary>Lectura de la fila del enlace del central.</summary>
internal sealed record FilaDeEnlace(
    Guid Id, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, string Estado, string Modo, string? ClavePublica, byte[]? Huella, int Epoca, int Version)
{
    public const string Columnas = "id, organizacion_id, empresa_id, sucursal_id, estado, modo, clave_publica, huella_clave, epoca, version";

    public static FilaDeEnlace Leer(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), l.GetString(5), ComandosSql.TextoONulo(l, 6),
        l.IsDBNull(7) ? null : (byte[])l[7], l.GetInt32(8), l.GetInt32(9));

    public string Bitacora() => EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = Estado, ["modo"] = Modo, ["epoca"] = Epoca })!;
}

/// <summary>Comandos de SQL del enlace en el central, compartidos por los casos de uso.</summary>
internal static class SqlDelEnlace
{
    public static Task<FilaDeEnlace?> PorIdAsync(ComandosSql sql, Guid id, bool bloquear, CancellationToken ct) =>
        sql.PrimeroAsync(
            $"SELECT {FilaDeEnlace.Columnas} FROM syn_sucursal_enlace WHERE id = @id" + (bloquear ? " FOR UPDATE" : string.Empty),
            FilaDeEnlace.Leer, ct, ("@id", id));

    public static Task<FilaDeEnlace?> DeEmpresaAsync(ComandosSql sql, Guid empresaId, Guid id, CancellationToken ct) =>
        sql.PrimeroAsync(
            $"SELECT {FilaDeEnlace.Columnas} FROM syn_sucursal_enlace WHERE id = @id AND empresa_id = @empresa FOR UPDATE",
            FilaDeEnlace.Leer, ct, ("@id", id), ("@empresa", empresaId));

    public static Task<int> CambiarEstadoAsync(ComandosSql sql, FilaDeEnlace fila, string estado, DateTimeOffset ahora, Guid? usuarioId, CancellationToken ct) =>
        sql.EjecutarAsync(
            "UPDATE syn_sucursal_enlace SET estado = @estado, actualizado_en = @ahora, actualizado_por = @usuario, version = version + 1 "
            + "WHERE id = @id AND empresa_id = @empresa AND version = @version",
            ct, ("@estado", estado), ("@ahora", ahora), ("@usuario", usuarioId), ("@id", fila.Id), ("@empresa", fila.EmpresaId), ("@version", fila.Version));

    /// <summary>Invalida todos los tokens del enlace: cambio de equipo o revocación.</summary>
    public static Task<int> BorrarTokensAsync(ComandosSql sql, Guid enlaceId, CancellationToken ct) =>
        sql.EjecutarAsync("DELETE FROM syn_token_enlace WHERE enlace_id = @enlace", ct, ("@enlace", enlaceId));

    public static ErrorRegla? RechazoPorEstado(string estado) => estado switch
    {
        ReglasDelEnlace.Activo => null,
        ReglasDelEnlace.Suspendido => ErroresSincronizacion.EnlaceSuspendido(),
        ReglasDelEnlace.Revocado => ErroresSincronizacion.EnlaceRevocado(),
        _ => ErroresSincronizacion.EnlaceNoValido(),
    };

    public static string OrigenValido(string origen) => string.IsNullOrWhiteSpace(origen) ? "desconocido" : origen.Length > 64 ? origen[..64] : origen;
}

/// <summary>
/// Genera el código de enlace de una sucursal (SPEC-SYN-002 §7.1; lo llama el portal, SYN-003). La sucursal debe ser de la empresa de la
/// sesión. Sin enlace, nace uno <c>porEnlazar</c>; sobre uno activo es el cambio de equipo. El código anterior sin usar queda anulado.
/// El código en claro se devuelve una sola vez y solo su resumen queda en la base.
/// </summary>
public sealed class GenerarCodigoDeEnlace(
    IConexionOperacion operacion, ISucursales sucursales, IReloj reloj, IGeneradorIdentificador identificadores, IAdopciones adopciones)
{
    public Task<Resultado<CodigoDeEnlaceDto>> EjecutarAsync(SesionDelPortal sesion, Guid sucursalId, string? modo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (!ReglasDelEnlace.EsModo(modo))
                {
                    return Resultado.Fallo<CodigoDeEnlaceDto>(ErroresSincronizacion.ModoNoValido());
                }

                if (await sucursales.ConsultarAsync(sesion.EmpresaId, sucursalId, ct) is not { AceptaOperaciones: true })
                {
                    return Resultado.Fallo<CodigoDeEnlaceDto>(ErroresSincronizacion.NoExiste("Sucursal"));
                }

                // IT-727c: una sucursal adoptada sin línea base aceptada solo admite «adoptar»; con «nueva» no se retendría el envío y se perdería su historia.
                if (modo != ReglasDelEnlace.Adoptar && await adopciones.LineaBasePendienteAsync(sesion.EmpresaId, sucursalId, ct))
                {
                    return Resultado.Fallo<CodigoDeEnlaceDto>(ErroresDeAdopcion.LineaBasePendiente());
                }

                var sql = new ComandosSql(operacion);
                var ahora = reloj.Ahora;
                var fila = await sql.PrimeroAsync(
                    $"SELECT {FilaDeEnlace.Columnas} FROM syn_sucursal_enlace WHERE sucursal_vigente = @sucursal AND empresa_id = @empresa FOR UPDATE",
                    FilaDeEnlace.Leer, ct, ("@sucursal", sucursalId), ("@empresa", sesion.EmpresaId));
                if (fila is { Estado: ReglasDelEnlace.Suspendido })
                {
                    return Resultado.Fallo<CodigoDeEnlaceDto>(ErroresSincronizacion.TransicionDeEnlace("emitir un código para", fila.Estado));
                }

                var enlaceId = fila?.Id ?? identificadores.Nuevo();
                if (fila is null)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, creado_en, creado_por, actualizado_en, actualizado_por) "
                        + "VALUES (@id, @organizacion, @empresa, @sucursal, @estado, @modo, @ahora, @usuario, @ahora, @usuario)",
                        ct, ("@id", enlaceId), ("@organizacion", sesion.OrganizacionId), ("@empresa", sesion.EmpresaId), ("@sucursal", sucursalId),
                        ("@estado", ReglasDelEnlace.PorEnlazar), ("@modo", modo), ("@ahora", ahora), ("@usuario", sesion.UsuarioId));
                }
                else
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_codigo_enlace SET vence_en = @ahora WHERE enlace_id = @enlace AND usado_en IS NULL AND vence_en > @ahora",
                        ct, ("@ahora", ahora), ("@enlace", enlaceId));
                }

                var codigo = CodigoActivacion.GenerarTexto();
                var vence = ahora + ReglasDelEnlace.VidaDelCodigo;
                _ = await sql.EjecutarAsync(
                    "INSERT INTO syn_codigo_enlace (id, enlace_id, resumen, modo, vence_en, creado_en, creado_por) VALUES (@id, @enlace, @resumen, @modo, @vence, @ahora, @usuario)",
                    ct, ("@id", identificadores.Nuevo()), ("@enlace", enlaceId), ("@resumen", CodigoActivacion.Resumir(codigo)), ("@modo", modo),
                    ("@vence", vence), ("@ahora", ahora), ("@usuario", sesion.UsuarioId));
                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, enlaceId, "codigo", fila?.Bitacora(),
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["modo"] = modo, ["venceEn"] = vence }),
                    sesion.UsuarioId, null, null, ct, sesion.EmpresaId, sucursalId, ahora);
                return Resultado.Correcto(new CodigoDeEnlaceDto(enlaceId, codigo, modo!, vence));
            },
            cancelacion);
    }
}

/// <summary>Suspende, reactiva o revoca un enlace (SPEC-SYN-002 §6; las rutas son del portal, SYN-003). Cada cambio deja bitácora con quién.</summary>
public sealed class CambiarEstadoDelEnlace(IConexionOperacion operacion, IReloj reloj)
{
    public Task<Resultado<EstadoDeEnlaceDto>> SuspenderAsync(SesionDelPortal sesion, Guid enlaceId, CancellationToken cancelacion) =>
        CambiarAsync(sesion, enlaceId, "suspender", ReglasDelEnlace.Suspendido, e => e == ReglasDelEnlace.Activo, cancelacion);

    public Task<Resultado<EstadoDeEnlaceDto>> ReactivarAsync(SesionDelPortal sesion, Guid enlaceId, CancellationToken cancelacion) =>
        CambiarAsync(sesion, enlaceId, "reactivar", ReglasDelEnlace.Activo, e => e == ReglasDelEnlace.Suspendido, cancelacion);

    public Task<Resultado<EstadoDeEnlaceDto>> RevocarAsync(SesionDelPortal sesion, Guid enlaceId, CancellationToken cancelacion) =>
        CambiarAsync(sesion, enlaceId, "revocar", ReglasDelEnlace.Revocado, e => e != ReglasDelEnlace.Revocado, cancelacion);

    /// <summary>Suspende el enlace vigente de la sucursal (ruta del portal; IT-623 movió aquí la búsqueda que hacía la ruta). Sin enlace vigente: 404.</summary>
    public Task<Resultado<EstadoDeEnlaceDto>> SuspenderDeSucursalAsync(SesionDelPortal sesion, Guid sucursalId, CancellationToken cancelacion) =>
        CambiarAsync(sesion, sucursalId, porSucursal: true, "suspender", ReglasDelEnlace.Suspendido, e => e == ReglasDelEnlace.Activo, cancelacion);

    /// <summary>Revoca el enlace vigente de la sucursal (ruta del portal). Uno ya revocado no es vigente: 404.</summary>
    public Task<Resultado<EstadoDeEnlaceDto>> RevocarDeSucursalAsync(SesionDelPortal sesion, Guid sucursalId, CancellationToken cancelacion) =>
        CambiarAsync(sesion, sucursalId, porSucursal: true, "revocar", ReglasDelEnlace.Revocado, e => e != ReglasDelEnlace.Revocado, cancelacion);

    private Task<Resultado<EstadoDeEnlaceDto>> CambiarAsync(
        SesionDelPortal sesion, Guid enlaceId, string accion, string nuevo, Func<string, bool> admite, CancellationToken cancelacion) =>
        CambiarAsync(sesion, enlaceId, porSucursal: false, accion, nuevo, admite, cancelacion);

    private Task<Resultado<EstadoDeEnlaceDto>> CambiarAsync(
        SesionDelPortal sesion, Guid id, bool porSucursal, string accion, string nuevo, Func<string, bool> admite, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);

                // El enlace vigente de la sucursal, de la empresa del alcance (uno revocado ya no es vigente).
                var enlaceId = porSucursal
                    ? await sql.EscalarAsync("SELECT id FROM syn_sucursal_enlace WHERE sucursal_vigente = @s AND empresa_id = @e", ct, ("@s", id), ("@e", sesion.EmpresaId)) as Guid?
                    : id;
                if (enlaceId is not { } elegido || await SqlDelEnlace.DeEmpresaAsync(sql, sesion.EmpresaId, elegido, ct) is not { } fila)
                {
                    return Resultado.Fallo<EstadoDeEnlaceDto>(ErroresSincronizacion.NoExiste("Enlace"));
                }

                if (!admite(fila.Estado))
                {
                    return Resultado.Fallo<EstadoDeEnlaceDto>(ErroresSincronizacion.TransicionDeEnlace(accion, fila.Estado));
                }

                var ahora = reloj.Ahora;
                if (await SqlDelEnlace.CambiarEstadoAsync(sql, fila, nuevo, ahora, sesion.UsuarioId, ct) != 1)
                {
                    return Resultado.Fallo<EstadoDeEnlaceDto>(ErroresSincronizacion.VersionObsoleta());
                }

                if (nuevo == ReglasDelEnlace.Revocado)
                {
                    _ = await SqlDelEnlace.BorrarTokensAsync(sql, fila.Id, ct);
                }

                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, fila.Id, accion, fila.Bitacora(), (fila with { Estado = nuevo }).Bitacora(),
                    sesion.UsuarioId, null, null, ct, fila.EmpresaId, fila.SucursalId, ahora);
                return Resultado.Correcto(new EstadoDeEnlaceDto(fila.Id, fila.SucursalId, nuevo, fila.Version + 1));
            },
            cancelacion);
    }
}

/// <summary>Lo que el servidor de la sucursal envía al enlazarse (SPEC-SYN-002 §7.1): el código, su clave pública JWK y la versión de la aplicación.</summary>
public sealed record ComandoDeAltaDeEnlace(string? Codigo, string? Kty, string? Crv, string? X, string? Y, string? Version, string Origen, IdentidadDelAlta? Identidad = null);

/// <summary>
/// Alta del enlace en el central (<c>POST /alta</c>, SPEC-SYN-002 §7.1). Código usado, vencido, inexistente o mal formado, clave que no es
/// P-256, enlace suspendido o revocado, o demasiados intentos: la misma respuesta (422 <c>syn.enlace.alta_no_valida</c>). Los intentos
/// siguen la regla de la activación de PC (SC-034, T-b): 5 en 15 minutos por origen y por código, 15 de espera. El conteo y el alta van
/// serializados por origen y después por código, así que dos altas con el mismo código no se ven a medias. Sobre un enlace activo es el
/// cambio de equipo: la clave anterior se sustituye y sus tokens dejan de servir.
/// </summary>
public sealed class DarDeAltaElEnlace(
    IConexionOperacion operacion,
    ICandadoPorClave candado,
    ISucursales sucursales,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<RespuestaDelEnlace<AltaDeEnlaceDto>> EjecutarAsync(ComandoDeAltaDeEnlace comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var origen = SqlDelEnlace.OrigenValido(comando.Origen);
        var clave = ClavePublica.Crear(comando.Kty, comando.Crv, comando.X, comando.Y);
        var resumen = CodigoActivacion.TieneForma(comando.Codigo) ? CodigoActivacion.Resumir(comando.Codigo!) : null;
        var rechazo = RespuestaDelEnlace.Sin<AltaDeEnlaceDto>(ErroresSincronizacion.AltaNoValida());
        async Task<RespuestaDelEnlace<AltaDeEnlaceDto>> OperarAsync(CancellationToken ct) =>
            (await operacion.EjecutarAsync(async t => Resultado.Correcto(await AltaAsync(origen, clave, resumen, comando.Identidad, t)), ct)).Valor;

        return candado.EnExclusivaAsync(
            AmbitosDeCandado.AltaDeEnlacePorOrigen,
            origen,
            async exclusivo =>
            {
                await operacion.EjecutarAsync(
                    async t => Resultado.Correcto(await new ComandosSql(operacion).EjecutarAsync(
                        "DELETE FROM syn_intento_enlace WHERE ocurrido_en < @limite", t, ("@limite", reloj.Ahora - ReglasDeActivacion.ConservacionDeIntentos))),
                    exclusivo);
                return resumen is null
                    ? await OperarAsync(exclusivo)
                    : await candado.EnExclusivaAsync(AmbitosDeCandado.AltaDeEnlacePorCodigo, Convert.ToHexString(resumen), OperarAsync, rechazo, exclusivo);
            },
            rechazo,
            cancelacion);
    }

    private async Task<RespuestaDelEnlace<AltaDeEnlaceDto>> AltaAsync(string origen, ClavePublica? clave, byte[]? resumen, IdentidadDelAlta? identidad, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        var ahora = reloj.Ahora;
        async Task<DateTimeOffset?> UltimoAsync(string columna, object valor) => await sql.EscalarAsync(
            $"SELECT MAX(ocurrido_en) FROM syn_intento_enlace WHERE {columna} = @valor", ct, ("@valor", valor)) is DateTime d
            ? new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc))
            : null;
        async Task<int> ContarAsync(string columna, object valor, DateTimeOffset desde, DateTimeOffset hasta) => (int)await sql.ContarAsync(
            $"SELECT COUNT(*) FROM syn_intento_enlace WHERE {columna} = @valor AND ocurrido_en >= @desde AND ocurrido_en <= @hasta",
            ct, ("@valor", valor), ("@desde", desde), ("@hasta", hasta));

        if (await EsperaPorIntentos.VigenteAsync(ahora, () => UltimoAsync("origen", origen), (d, h) => ContarAsync("origen", origen, d, h))
            || (resumen is not null
                && await EsperaPorIntentos.VigenteAsync(ahora, () => UltimoAsync("resumen_codigo", resumen), (d, h) => ContarAsync("resumen_codigo", resumen, d, h))))
        {
            return RespuestaDelEnlace.Sin<AltaDeEnlaceDto>(ErroresSincronizacion.AltaNoValida());
        }

        var (alta, distinta) = await IntentarAsync(sql, clave, resumen, identidad, ahora, ct);
        if (alta is not null)
        {
            return RespuestaDelEnlace.Con(alta);
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_intento_enlace (id, origen, resumen_codigo, ocurrido_en) VALUES (@id, @origen, @resumen, @ahora)",
            ct, ("@id", identificadores.Nuevo()), ("@origen", origen), ("@resumen", resumen), ("@ahora", ahora));
        if (distinta is { } rechazada)
        {
            await EscritorDeBitacora.EscribirAsync(
                operacion, ReglasDelEnlace.EntidadDeBitacora, rechazada.Enlace.Id, "alta_identidad_distinta",
                EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                {
                    ["organizacionId"] = rechazada.Enlace.OrganizacionId,
                    ["empresaId"] = rechazada.Enlace.EmpresaId,
                    ["sucursalId"] = rechazada.Enlace.SucursalId,
                    ["modo"] = rechazada.Modo,
                }),
                EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                {
                    ["organizacionId"] = identidad?.OrganizacionId,
                    ["empresaId"] = identidad?.EmpresaId,
                    ["sucursalId"] = identidad?.SucursalId,
                }),
                null, null, null, ct, rechazada.Enlace.EmpresaId, rechazada.Enlace.SucursalId, ahora);
            return RespuestaDelEnlace.Sin<AltaDeEnlaceDto>(ErroresSincronizacion.IdentidadNoCoincide());
        }

        return RespuestaDelEnlace.Sin<AltaDeEnlaceDto>(ErroresSincronizacion.AltaNoValida());
    }

    private async Task<(AltaDeEnlaceDto? Alta, IdentidadRechazada? Distinta)> IntentarAsync(
        ComandosSql sql, ClavePublica? clave, byte[]? resumen, IdentidadDelAlta? identidad, DateTimeOffset ahora, CancellationToken ct)
    {
        if (clave is null || resumen is null)
        {
            return (null, null);
        }

        var codigo = await sql.PrimeroAsync(
            "SELECT id, enlace_id, modo FROM syn_codigo_enlace WHERE resumen = @resumen AND usado_en IS NULL AND vence_en > @ahora FOR UPDATE",
            l => new CodigoLeido(l.GetGuid(0), l.GetGuid(1), l.GetString(2)), ct, ("@resumen", resumen), ("@ahora", ahora));
        if (codigo is null
            || await SqlDelEnlace.PorIdAsync(sql, codigo.EnlaceId, bloquear: true, ct) is not { Estado: ReglasDelEnlace.PorEnlazar or ReglasDelEnlace.Activo } fila
            || await sucursales.ConsultarAsync(fila.EmpresaId, fila.SucursalId, ct) is not { AceptaOperaciones: true })
        {
            return (null, null);
        }

        // Enmienda E-1 (DEC-293): solo con el código ya validado, y antes de consumirlo.
        if (!ReglaDeIdentidadDelAlta.Coincide(codigo.Modo, identidad, fila.OrganizacionId, fila.EmpresaId, fila.SucursalId))
        {
            return (null, new IdentidadRechazada(fila, codigo.Modo));
        }

        // El código se marca usado solo si nadie lo usó antes: un solo uso aunque el candado faltara.
        if (await sql.EjecutarAsync("UPDATE syn_codigo_enlace SET usado_en = @ahora WHERE id = @id AND usado_en IS NULL", ct, ("@ahora", ahora), ("@id", codigo.Id)) != 1)
        {
            return (null, null);
        }

        var cambioDeEquipo = fila.Estado == ReglasDelEnlace.Activo;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_sucursal_enlace SET estado = @estado, modo = @modo, clave_publica = @clave, huella_clave = @huella, enlazado_en = @ahora, "
            + "actualizado_en = @ahora, actualizado_por = NULL, version = version + 1 WHERE id = @id AND empresa_id = @empresa",
            ct, ("@estado", ReglasDelEnlace.Activo), ("@modo", codigo.Modo), ("@clave", clave.Jwk), ("@huella", ReglasDelEnlace.Huella(clave)),
            ("@ahora", ahora), ("@id", fila.Id), ("@empresa", fila.EmpresaId));
        if (cambioDeEquipo)
        {
            _ = await SqlDelEnlace.BorrarTokensAsync(sql, fila.Id, ct);
        }

        await EscritorDeBitacora.EscribirAsync(
            operacion, ReglasDelEnlace.EntidadDeBitacora, fila.Id, cambioDeEquipo ? "cambiar-equipo" : "enlazar", fila.Bitacora(),
            (fila with { Estado = ReglasDelEnlace.Activo, Modo = codigo.Modo }).Bitacora(), null, null, null, ct, fila.EmpresaId, fila.SucursalId, ahora);
        return (new AltaDeEnlaceDto(fila.Id, fila.OrganizacionId, fila.EmpresaId, fila.SucursalId, codigo.Modo, fila.Epoca), null);
    }

    private sealed record IdentidadRechazada(FilaDeEnlace Enlace, string Modo);

    private sealed record CodigoLeido(Guid Id, Guid EnlaceId, string Modo);
}

/// <summary>
/// Desafío del enlace (<c>POST /desafios</c>; ADR-016 entre servidores): 32 bytes en base64url, un solo uso, 60 segundos. Enlace
/// desconocido o sin alta: 403 <c>syn.enlace.no_valido</c>; suspendido o revocado: 403 con su código. Cada origen tiene el límite de los
/// desafíos de PC (DEC-212, N-06): cinco sin contestar con firma válida en 15 minutos dan 15 de espera (429).
/// </summary>
public sealed class EmitirDesafioDeEnlace(IConexionOperacion operacion, ICandadoPorClave candado, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public Task<RespuestaDelEnlace<DesafioDeEnlaceDto>> EjecutarAsync(Guid enlaceId, string origen, CancellationToken cancelacion)
    {
        var deOrigen = SqlDelEnlace.OrigenValido(origen);
        var limite = RespuestaDelEnlace.Sin<DesafioDeEnlaceDto>(ErroresSincronizacion.DemasiadosDesafiosDeEnlace(), porLimite: true);
        return candado.EnExclusivaAsync(
            AmbitosDeCandado.DesafioDeEnlacePorOrigen,
            deOrigen,
            async exclusivo => (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await EmitirAsync(enlaceId, deOrigen, ct)), exclusivo)).Valor,
            limite,
            cancelacion);
    }

    private async Task<RespuestaDelEnlace<DesafioDeEnlaceDto>> EmitirAsync(Guid enlaceId, string origen, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        if (await SqlDelEnlace.PorIdAsync(sql, enlaceId, bloquear: false, ct) is not { } fila)
        {
            return RespuestaDelEnlace.Sin<DesafioDeEnlaceDto>(ErroresSincronizacion.EnlaceNoValido());
        }

        if (SqlDelEnlace.RechazoPorEstado(fila.Estado) is { } error)
        {
            return RespuestaDelEnlace.Sin<DesafioDeEnlaceDto>(error);
        }

        var ahora = reloj.Ahora;
        async Task<DateTimeOffset?> UltimoAsync() => await sql.EscalarAsync(
            "SELECT MAX(creado_en) FROM syn_desafio_enlace WHERE origen = @origen", ct, ("@origen", origen)) is DateTime d
            ? new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc))
            : null;
        async Task<int> ContarAsync(DateTimeOffset desde, DateTimeOffset hasta) => (int)await sql.ContarAsync(
            "SELECT COUNT(*) FROM syn_desafio_enlace WHERE origen = @origen AND creado_en >= @desde AND creado_en <= @hasta",
            ct, ("@origen", origen), ("@desde", desde), ("@hasta", hasta));
        if (await EsperaPorIntentos.VigenteAsync(ahora, UltimoAsync, ContarAsync))
        {
            return RespuestaDelEnlace.Sin<DesafioDeEnlaceDto>(ErroresSincronizacion.DemasiadosDesafiosDeEnlace(), porLimite: true);
        }

        var texto = Desafio.GenerarTexto();
        var vence = ahora + Desafio.Vida;
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_desafio_enlace (id, enlace_id, resumen, origen, creado_en, vence_en) VALUES (@id, @enlace, @resumen, @origen, @ahora, @vence)",
            ct, ("@id", identificadores.Nuevo()), ("@enlace", fila.Id), ("@resumen", Desafio.Resumir(texto)), ("@origen", origen), ("@ahora", ahora), ("@vence", vence));
        return RespuestaDelEnlace.Con(new DesafioDeEnlaceDto(texto, vence));
    }
}

/// <summary>
/// Acceso del enlace (<c>POST /accesos</c>): el enlace activo firmó con su clave un desafío vigente que se le emitió a él. El desafío se
/// consume antes de mirar la firma (no admite dos intentos) y el consumo se confirma aunque la firma falle. Devuelve un token opaco de
/// 32 bytes y 1 hora; solo su resumen queda en la base. La organización, la empresa y la sucursal salen del enlace, no del cuerpo.
/// </summary>
public sealed class EmitirAccesoDeEnlace(IConexionOperacion operacion, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public async Task<RespuestaDelEnlace<AccesoDeEnlaceDto>> EjecutarAsync(Guid enlaceId, string? desafio, string? firma, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await EmitirAsync(enlaceId, desafio, firma, ct)), cancelacion)).Valor;

    private async Task<RespuestaDelEnlace<AccesoDeEnlaceDto>> EmitirAsync(Guid enlaceId, string? desafio, string? firma, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        var noValido = RespuestaDelEnlace.Sin<AccesoDeEnlaceDto>(ErroresSincronizacion.EnlaceNoValido());
        if (await SqlDelEnlace.PorIdAsync(sql, enlaceId, bloquear: true, ct) is not { } fila)
        {
            return noValido;
        }

        if (SqlDelEnlace.RechazoPorEstado(fila.Estado) is { } error)
        {
            return RespuestaDelEnlace.Sin<AccesoDeEnlaceDto>(error);
        }

        var ahora = reloj.Ahora;
        var clave = ClavePublica.Leer(fila.ClavePublica);
        if (clave is null || fila.Huella is null || !Desafio.TieneForma(desafio))
        {
            return noValido;
        }

        var resumen = Desafio.Resumir(desafio!);
        var consumido = await sql.EjecutarAsync(
            "UPDATE syn_desafio_enlace SET consumido_en = @ahora WHERE resumen = @resumen AND enlace_id = @enlace AND consumido_en IS NULL AND vence_en > @ahora",
            ct, ("@ahora", ahora), ("@resumen", resumen), ("@enlace", fila.Id));
        if (consumido != 1 || !clave.VerificarFirma(desafio!, firma))
        {
            return noValido;
        }

        // Contestado con firma válida: deja de contar para el límite del origen (DEC-212, N-06).
        _ = await sql.EjecutarAsync("UPDATE syn_desafio_enlace SET origen = NULL WHERE resumen = @resumen AND enlace_id = @enlace", ct, ("@resumen", resumen), ("@enlace", fila.Id));
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var vence = ahora + ReglasDelEnlace.VidaDelToken;
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_token_enlace (id, enlace_id, resumen, huella_clave, creado_en, vence_en) VALUES (@id, @enlace, @resumen, @huella, @ahora, @vence)",
            ct, ("@id", identificadores.Nuevo()), ("@enlace", fila.Id), ("@resumen", ReglasDelEnlace.Resumir(token)), ("@huella", fila.Huella), ("@ahora", ahora), ("@vence", vence));
        return RespuestaDelEnlace.Con(new AccesoDeEnlaceDto(token, vence, fila.Id, fila.OrganizacionId, fila.EmpresaId, fila.SucursalId, fila.Epoca));
    }
}

/// <summary>
/// Verifica el token del enlace que trae cada llamada de la sucursal (SYN-02 en adelante). Válido solo si no venció, el enlace está activo
/// y el token lo obtuvo la clave vigente del enlace (un cambio de equipo invalida los anteriores). La identidad sale del enlace.
/// </summary>
public sealed class VerificarTokenDeEnlace(IConexionOperacion operacion, IReloj reloj)
{
    public async Task<RespuestaDelEnlace<IdentidadDelEnlace>> EjecutarAsync(string? token, CancellationToken cancelacion)
    {
        var noValido = RespuestaDelEnlace.Sin<IdentidadDelEnlace>(ErroresSincronizacion.EnlaceNoValido());
        if (string.IsNullOrEmpty(token) || token.Length != 43)
        {
            return noValido;
        }

        var resultado = await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ListarAsync(
                "SELECT e.id, e.organizacion_id, e.empresa_id, e.sucursal_id, e.estado, e.epoca, e.huella_clave = t.huella_clave "
                + "FROM syn_token_enlace t JOIN syn_sucursal_enlace e ON e.id = t.enlace_id WHERE t.resumen = @resumen AND t.vence_en > @ahora",
                l => (Identidad: new IdentidadDelEnlace(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetInt32(5)), Estado: l.GetString(4), MismaClave: !l.IsDBNull(6) && l.GetInt64(6) == 1),
                ct, ("@resumen", ReglasDelEnlace.Resumir(token)), ("@ahora", reloj.Ahora))),
            cancelacion);
        if (resultado.Valor is not [var fila] || !fila.MismaClave)
        {
            return noValido;
        }

        return SqlDelEnlace.RechazoPorEstado(fila.Estado) is { } error ? RespuestaDelEnlace.Sin<IdentidadDelEnlace>(error) : RespuestaDelEnlace.Con(fila.Identidad);
    }
}

using System.Buffers.Text;
using System.Security.Cryptography;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Lo que la sucursal manda a <c>POST /alta</c> del central (SPEC-SYN-002 §7.1).</summary>
public sealed record PeticionDeAltaAlCentral(string Codigo, string Kty, string Crv, string X, string Y, string Version, IdentidadDelAlta? Identidad = null);

/// <summary>La identidad de la base local que viaja en el alta (enmienda E-1, DEC-293). Un identificador ausente nunca coincide con otro.</summary>
public sealed record IdentidadDelAlta(Guid? OrganizacionId, Guid? EmpresaId, Guid? SucursalId);

/// <summary>
/// Regla de la enmienda E-1 (DEC-293) que comparten el central y la sucursal: con <c>adoptar</c> la identidad de la sucursal debe existir e igualar la del
/// enlace; con <c>nueva</c>, ser nula, igual, o parcial (organización y empresa nulas: la fila de su sucursal aún no llegó) con la misma sucursal.
/// Cualquier otro modo se trata como <c>adoptar</c> (falla cerrada).
/// </summary>
public static class ReglaDeIdentidadDelAlta
{
    public static bool Coincide(string modo, IdentidadDelAlta? local, Guid organizacionId, Guid empresaId, Guid sucursalId)
    {
        if (local is null)
        {
            return modo == "nueva";
        }

        if (local.SucursalId != sucursalId)
        {
            return false;
        }

        return local is { OrganizacionId: null, EmpresaId: null }
            ? modo == "nueva"
            : local.OrganizacionId == organizacionId && local.EmpresaId == empresaId;
    }
}

/// <summary>La respuesta del central al alta: 201 con el enlace, o el estado y el código de error que devolvió.</summary>
public sealed record RespuestaDeAltaDelCentral(AltaDeEnlaceDto? Alta, int Estado, string? CodigoDeError);

/// <summary>
/// Cliente HTTP del enlace (SPEC-SYN-002 §10). Solo HTTPS y sin ninguna opción para ignorar el certificado: el manejador lo da
/// el manejador de Infraestructura, y las pruebas inyectan uno en proceso. Un fallo de red o de certificado lanza <see cref="CentralNoDisponibleException"/>:
/// Aplicación no conoce los tipos de red (AC-SYN-03 precisado, SPEC-SYN-002 §7).
/// </summary>
public interface IClienteDelCentral
{
    Task<RespuestaDeAltaDelCentral> AltaAsync(Uri central, PeticionDeAltaAlCentral peticion, CancellationToken cancelacion);

    /// <summary>
    /// <c>POST {central}/api/v1/syn/enlace/{ruta}</c> con el cuerpo JSON comprimido con gzip y, si hay, el token del enlace (SYN-02). Devuelve el
    /// estado, el código de error y <c>Retry-After</c>; una falla de red lanza <see cref="CentralNoDisponibleException"/>.
    /// </summary>
    Task<RespuestaDelCentral> LlamarAsync(Uri central, string ruta, string? token, string cuerpoJson, CancellationToken cancelacion);

    /// <summary>Como <see cref="LlamarAsync(Uri, string, string?, string, CancellationToken)"/> con otro verbo (<c>PUT</c> de las partes de la línea base, SYN-04).</summary>
    Task<RespuestaDelCentral> LlamarAsync(Uri central, string metodo, string ruta, string? token, string cuerpoJson, CancellationToken cancelacion) =>
        throw new NotSupportedException("Este cliente solo llama con POST.");
}

/// <summary>El central no respondió: falla de red, de certificado o de dirección. La lanza el cliente del enlace en lugar de los tipos de red.</summary>
public sealed class CentralNoDisponibleException : Exception
{
    public CentralNoDisponibleException()
    {
    }

    public CentralNoDisponibleException(string message)
        : base(message)
    {
    }

    public CentralNoDisponibleException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Donde vive la clave privada del enlace: un archivo protegido del servidor, como los demás secretos del instalador (SPEC-INS-001 §6). Nunca la base.</summary>
public interface IAlmacenDeClaveDelEnlace
{
    Task GuardarAsync(Guid enlaceId, byte[] pkcs8, CancellationToken cancelacion);

    /// <summary>La clave privada del enlace (PKCS#8), o nula si no hay archivo.</summary>
    Task<byte[]?> LeerAsync(CancellationToken cancelacion);
}

public sealed record EnlaceDeLaSucursalDto(Guid EnlaceId, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, string Modo, int Epoca, string UrlCentral);

/// <summary>
/// Enlaza el servidor de la sucursal con el central (comando <c>enlazar-central --url --codigo</c>; SPEC-SYN-002 §7.1 y §10). La URL debe ser
/// <c>https://</c> y se rechaza antes de llamar. Con un enlace vigente no hace nada. Genera el par ECDSA P-256, manda la pública con el
/// código, guarda la privada en el almacén protegido y deja <c>syn_enlace</c> con la huella de la pública. Sin sesión: quien corre el
/// comando ya tiene acceso al servidor (DEC-101). Con <c>retenerEnvioSiAdopta</c> (solo el comando) y modo <c>adoptar</c>, el enlace nace con el envío
/// retenido por línea base (<see cref="MotivosDeEnvioDetenido.LineaBasePendiente"/>, IT-727b), en la misma transacción que inserta el enlace.
/// </summary>
public sealed class EnlazarSucursal(
    IConexionOperacion operacion,
    IClienteDelCentral cliente,
    IAlmacenDeClaveDelEnlace almacen,
    Plataforma.Core.Contratos.IIdentidadDelServidor identidadLocal,
    IReloj reloj)
{
    /// <summary>Versión de la aplicación que se informa al central.</summary>
    public static string VersionDeLaAplicacion => typeof(EnlazarSucursal).Assembly.GetName().Version?.ToString() ?? "0.0.0";

    public async Task<Resultado<EnlaceDeLaSucursalDto>> EjecutarAsync(string? url, string? codigo, CancellationToken cancelacion, bool retenerEnvioSiAdopta = false)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var central) || central.Scheme != Uri.UriSchemeHttps)
        {
            return Resultado.Fallo<EnlaceDeLaSucursalDto>(ErroresSincronizacion.UrlNoSegura());
        }

        if (await HayEnlaceVigenteAsync(cancelacion))
        {
            return Resultado.Fallo<EnlaceDeLaSucursalDto>(ErroresSincronizacion.YaEnlazada());
        }

        using var par = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publica = par.ExportParameters(false);
        var x = Base64Url.EncodeToString(publica.Q.X!);
        var y = Base64Url.EncodeToString(publica.Q.Y!);
        var huella = ReglasDelEnlace.Huella(ClavePublica.Crear("EC", "P-256", x, y)!);

        var local = await LeerIdentidadAsync(cancelacion);
        if (!local.EsCorrecto)
        {
            return Resultado.Fallo<EnlaceDeLaSucursalDto>(local.Error!);
        }

        var enviada = local.Valor is { } l ? new IdentidadDelAlta(l.OrganizacionId, l.EmpresaId, l.SucursalId) : null;
        RespuestaDeAltaDelCentral respuesta;
        try
        {
            respuesta = await cliente.AltaAsync(central, new PeticionDeAltaAlCentral(codigo?.Trim() ?? string.Empty, "EC", "P-256", x, y, VersionDeLaAplicacion, enviada), cancelacion);
        }
        catch (Exception ex) when (ex is CentralNoDisponibleException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return Resultado.Fallo<EnlaceDeLaSucursalDto>(ErroresSincronizacion.CentralNoDisponible());
        }

        if (respuesta.Alta is not { } alta)
        {
            return Resultado.Fallo<EnlaceDeLaSucursalDto>(respuesta.CodigoDeError == ErroresSincronizacion.CodigoIdentidadNoCoincide
                ? ErroresSincronizacion.IdentidadNoCoincide()
                : ErroresSincronizacion.AltaRechazada(respuesta.CodigoDeError ?? respuesta.Estado.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        var urlCentral = central.GetLeftPart(UriPartial.Authority) + central.AbsolutePath.TrimEnd('/');
        return await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                if (await sql.ContarAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 FOR UPDATE", ct) > 0)
                {
                    return Resultado.Fallo<EnlaceDeLaSucursalDto>(ErroresSincronizacion.YaEnlazada());
                }

                // Defensa en profundidad (DEC-293): se vuelve a comparar con la base antes de escribir nada, aunque el central ya comparó.
                var ahoraLocal = await identidadLocal.LeerAsync(ct);
                if (!ahoraLocal.EsCorrecto)
                {
                    return Resultado.Fallo<EnlaceDeLaSucursalDto>(ahoraLocal.Error!);
                }

                var vigente = ahoraLocal.Valor is { } v ? new IdentidadDelAlta(v.OrganizacionId, v.EmpresaId, v.SucursalId) : null;
                if (!ReglaDeIdentidadDelAlta.Coincide(alta.Modo, vigente, alta.OrganizacionId, alta.EmpresaId, alta.SucursalId))
                {
                    return Resultado.Fallo<EnlaceDeLaSucursalDto>(ErroresSincronizacion.IdentidadNoCoincide());
                }

                // La sucursal «nueva» no corre primera-configuracion (§8.7): su sucursal es la del alta. Con clave distinta, falla cerrado.
                var fijada = await identidadLocal.FijarSucursalLocalAsync(alta.SucursalId, ct);
                if (!fijada.EsCorrecto)
                {
                    return Resultado.Fallo<EnlaceDeLaSucursalDto>(fijada.Error!);
                }

                var ahora = reloj.Ahora;
                _ = await sql.EjecutarAsync(
                    "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, envio_detenido, estado, creado_en, actualizado_en) "
                    + "VALUES (@id, @url, @organizacion, @empresa, @sucursal, @modo, @huella, @epoca, @retencion, 'enlazado', @ahora, @ahora)",
                    ct, ("@id", alta.EnlaceId), ("@url", urlCentral), ("@organizacion", alta.OrganizacionId), ("@empresa", alta.EmpresaId),
                    ("@sucursal", alta.SucursalId), ("@modo", alta.Modo), ("@huella", huella), ("@epoca", alta.Epoca), ("@ahora", ahora),
                    ("@retencion", retenerEnvioSiAdopta && alta.Modo == "adoptar" ? MotivosDeEnvioDetenido.LineaBasePendiente : null));
                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, alta.EnlaceId, "enlazar", null,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["urlCentral"] = urlCentral, ["modo"] = alta.Modo, ["epoca"] = alta.Epoca }),
                    null, null, null, ct, alta.EmpresaId, alta.SucursalId, ahora);

                // La clave se escribe solo después de comprobar, con el candado, que no hay enlace vigente: si otro enlace ganó en medio, la
                // clave del vigente no se sustituye. Si escribirla falla, la transacción se revierte y no queda enlace sin clave.
                await almacen.GuardarAsync(alta.EnlaceId, par.ExportPkcs8PrivateKey(), ct);
                return Resultado.Correcto(new EnlaceDeLaSucursalDto(alta.EnlaceId, alta.OrganizacionId, alta.EmpresaId, alta.SucursalId, alta.Modo, alta.Epoca, urlCentral));
            },
            cancelacion);
    }

    private async Task<Resultado<Plataforma.Core.Contratos.IdentidadDelServidor?>> LeerIdentidadAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await identidadLocal.LeerAsync(ct)), cancelacion)).Valor;

    private async Task<bool> HayEnlaceVigenteAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ContarAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1", ct)),
            cancelacion)).Valor > 0;
}

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Metadata;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Canal;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion;

namespace Plataforma.Anfitrion.Sucursal.Idempotencia;

/// <summary>
/// Filtro de idempotencia (SPEC-CORE-002 §5.1 y §6.3, ADR-011, regla dura 11). Actúa sobre las rutas marcadas con <c>.Idempotente()</c> que
/// reciben el encabezado <c>Idempotency-Key</c> (de 1 a 64 caracteres; vale por usuario y ruta durante 24 horas):
/// <list type="bullet">
/// <item>Misma clave y mismo cuerpo: se devuelve la respuesta guardada, con el mismo código y el mismo cuerpo, sin ejecutar nada.</item>
/// <item>Misma clave y otro cuerpo: 422 <c>core.idempotencia.cuerpo_distinto</c>.</item>
/// <item>La operación corre dentro de una transacción en la que se reserva la clave: dos peticiones simultáneas con la misma clave no
/// se ejecutan las dos. Con una respuesta 2xx se guarda la respuesta y se confirma todo junto (negocio, evento y clave); con cualquier otra,
/// se revierte la operación y, salvo el 428, los 5xx, el 409 «reintentable» y el 409 <c>syn.dato.lo_administra_el_central</c> y el 409 <c>syn.emergencia.activa</c>, se guarda la respuesta bajo la clave.</item>
/// </list>
/// Un 428 no se guarda: el reenvío con <c>autorizacionId</c> es una petición nueva (precisión 1).
/// <para>
/// El filtro es el dueño externo de la transacción, así que es quien repite la operación ante un bloqueo mutuo o una espera agotada de la base (1213 y 1205;
/// SPEC-SYN-002 §13.1, DEC-139): la base ya revirtió todo, y la operación corre otra vez completa, desde cero, con el cuerpo de la petición rebobinado, la respuesta
/// capturada vacía y el estado en memoria limpio (<see cref="ReintentoDeOperacion"/>). Una operación que ya empezó a escribir su respuesta al cliente no se repite.
/// Agotados los intentos responde 409 <c>core.operacion.reintentable</c> sin guardar nada bajo la clave.
/// </para>
/// <para>
/// El resumen del cuerpo es un HMAC con una llave derivada de la llave maestra del servidor (versión 2; IT-450 y DEC-252, <see cref="ResumenDePeticion"/>). Una fila se verifica
/// con la versión con que se guardó: las de SHA-256 legado (versión 1) se siguen reconociendo hasta vencer. Sin llave maestra las nuevas se guardan en la versión 1; una fila
/// de la versión 2 que no se puede verificar responde 503 <c>core.idempotencia.llave_no_disponible</c> sin ejecutar nada. La comparación es de tiempo constante.
/// </para>
/// </summary>
public sealed partial class IdempotenciaMiddleware(RequestDelegate siguiente)
{
    public const string Encabezado = "Idempotency-Key";
    /// <summary>Tope del cuerpo de una ruta que no declara el suyo. La que lo declara (<c>RequestSizeLimitAttribute</c>, como las de carga de archivos) usa el declarado.</summary>
    private const long TopeSinDeclarar = 1024 * 1024;

    private static readonly TimeSpan Vigencia = TimeSpan.FromHours(24);

    [GeneratedRegex("^[\\x21-\\x7E]{1,64}$")]
    private static partial Regex FormatoDeClave();

    private static int _avisoSinLlave;

    private sealed record Guardada(byte[] Resumen, byte Version, int? Estado, string? TipoDeContenido, byte[]? Cuerpo);

    /// <summary>Calcula el resumen de la petición en la versión que pida la fila guardada; la llave derivada se limpia al desecharlo.</summary>
    private sealed class Resumidor(byte[]? llave, Guid usuarioId, string ruta, string? consulta, string? tipoDeContenido, MemoryStream cuerpo) : IDisposable
    {
        private ReadOnlySpan<byte> Bytes => cuerpo.GetBuffer().AsSpan(0, (int)cuerpo.Length);

        public byte VersionNueva => llave is null ? ResumenDePeticion.VersionLegada : ResumenDePeticion.VersionHmac;

        public byte[] Nuevo() => Para(VersionNueva)!;

        /// <returns>Nulo si la versión no se conoce o pide una llave que no hay.</returns>
        public byte[]? Para(byte version) => version switch
        {
            ResumenDePeticion.VersionLegada => ResumenDePeticion.Legado(consulta, tipoDeContenido, Bytes),
            ResumenDePeticion.VersionHmac when llave is not null => ResumenDePeticion.Hmac(llave, usuarioId, ruta, consulta, tipoDeContenido, Bytes),
            _ => null,
        };

        public void Dispose()
        {
            if (llave is not null)
            {
                CryptographicOperations.ZeroMemory(llave);
            }
        }
    }

    public async Task InvokeAsync(HttpContext contexto, IConexionOperacion operacion, ComandosSql sql, IContextoOperacion sesionActual, IReloj reloj, IGeneradorIdentificador identificadores)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var peticion = contexto.Request;
        if (contexto.GetEndpoint()?.Metadata.GetMetadata<MetadatoIdempotente>() is null
            || !(HttpMethods.IsPost(peticion.Method) || HttpMethods.IsPut(peticion.Method) || HttpMethods.IsPatch(peticion.Method) || HttpMethods.IsDelete(peticion.Method))
            || !peticion.Headers.TryGetValue(Encabezado, out var valores)
            || sesionActual.Sesion is not { } sesion)
        {
            await siguiente(contexto);
            return;
        }

        var clave = valores.ToString();
        if (!FormatoDeClave().IsMatch(clave))
        {
            await RespuestaDeError.EscribirAsync(
                contexto, StatusCodes.Status400BadRequest, "peticion-mal-formada",
                new ErrorRegla("core.peticion_mal_formada", "Idempotency-Key debe ser un texto de 1 a 64 caracteres imprimibles (SPEC-CORE-002 §5.1)."));
            return;
        }

        // El cuerpo se queda en memoria, con el tope de la ruta. No se usa EnableBuffering: pasa a un archivo temporal lo que excede 30 KB, y ahí quedaría en claro todo lo que la petición
        // traiga (la contraseña de la llave del sello llega en un multipart junto a los archivos; SPEC-FIS-001 §6.1 punto 14).
        var tope = contexto.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize ?? TopeSinDeclarar;
        using var memoria = await LeerEnMemoriaAsync(peticion.Body, tope, contexto.RequestAborted);
        if (memoria is null)
        {
            contexto.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        var cuerpoOriginal = peticion.Body;
        peticion.Body = memoria;
        try
        {
            await ResolverAsync(contexto, operacion, sql, sesion, reloj, identificadores, clave, memoria);
        }
        finally
        {
            peticion.Body = cuerpoOriginal;
        }
    }

    /// <returns>El cuerpo completo, listo para leerse desde el principio, o nulo si pasa del tope (se deja de leer en cuanto se sabe).</returns>
    private static async Task<MemoryStream?> LeerEnMemoriaAsync(Stream cuerpo, long tope, CancellationToken cancelacion)
    {
        var memoria = new MemoryStream();
        var bloque = new byte[16 * 1024];
        int leidos;
        while ((leidos = await cuerpo.ReadAsync(bloque, cancelacion)) > 0)
        {
            if (memoria.Length + leidos > tope)
            {
                await memoria.DisposeAsync();
                return null;
            }

            memoria.Write(bloque, 0, leidos);
        }

        memoria.Position = 0;
        return memoria;
    }

    private async Task ResolverAsync(
        HttpContext contexto, IConexionOperacion operacion, ComandosSql sql, SesionActual sesion, IReloj reloj, IGeneradorIdentificador identificadores, string clave, MemoryStream memoria)
    {
        var peticion = contexto.Request;
        var ruta = (peticion.Method + " " + peticion.Path.Value);
        ruta = ruta.Length > 255 ? ruta[..255] : ruta;
        var llave = contexto.RequestServices.GetService<ProtectorDeSecretos>()?.DerivarLlave(ResumenDePeticion.Proposito);
        if (llave is null && Interlocked.Exchange(ref _avisoSinLlave, 1) == 0)
        {
            contexto.RequestServices.GetService<ILogger<IdempotenciaMiddleware>>()?.LogWarning(
                "Sin llave maestra del servidor: la idempotencia guarda el resumen del cuerpo en la versión legada (SHA-256), no en HMAC (IT-450).");
        }

        using var resumidor = new Resumidor(llave, sesion.UsuarioId, ruta, peticion.QueryString.Value, peticion.ContentType, memoria);
        var resumen = resumidor.Nuevo();
        var cancelacion = contexto.RequestAborted;

        for (var intento = 0; intento < 3; intento++)
        {
            if (await BuscarAsync(sql, sesion.UsuarioId, ruta, clave, reloj.Ahora, cancelacion) is { } previa)
            {
                await ResponderGuardadaAsync(contexto, previa, resumidor.Para(previa.Version));
                return;
            }

            var terminada = await EjecutarAsync(contexto, operacion, sql, sesion, reloj, identificadores, ruta, clave, resumen, resumidor.VersionNueva);
            if (terminada)
            {
                return;
            }

            // Otra petición con la misma clave se confirmó mientras esta esperaba: se responde con lo que guardó.
        }

        await RespuestaDeError.EscribirAsync(
            contexto, StatusCodes.Status409Conflict, "conflicto", new ErrorRegla("core.idempotencia.en_proceso", "Otra petición con la misma clave está en proceso; reintente."));
    }

    /// <returns>Falso si la clave la ganó otra petición y hay que leer su respuesta.</returns>
    private async Task<bool> EjecutarAsync(
        HttpContext contexto, IConexionOperacion operacion, ComandosSql sql, SesionActual sesion, IReloj reloj, IGeneradorIdentificador identificadores, string ruta, string clave, byte[] resumen, byte version)
    {
        var cancelacion = contexto.RequestAborted;
        var original = contexto.Response.Body;
        var estadoInicial = contexto.Response.StatusCode;
        var encabezadosIniciales = contexto.Response.Headers.ToArray();
        using var capturada = new MemoryStream();
        contexto.Response.Body = capturada;
        var perdida = false;
        var reintentable = false;
        int? estado = null;
        try
        {
            var resultado = await ReintentoDeOperacion.EjecutarAsync(
                operacion,
                contexto.Request.Method + " " + ((contexto.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "ruta"),
                (numero, cancelacionDelIntento) =>
                {
                    if (numero > 1)
                    {
                        // El intento anterior se revirtió completo en la base. Este empieza desde cero: el cuerpo de la petición rebobinado, y la respuesta
                        // (código, encabezados y cuerpo capturado) como estaba antes de ejecutar.
                        contexto.Request.Body.Position = 0;
                        contexto.Response.StatusCode = estadoInicial;
                        contexto.Response.Headers.Clear();
                        foreach (var (nombre, valor) in encabezadosIniciales)
                        {
                            contexto.Response.Headers[nombre] = valor;
                        }

                        capturada.SetLength(0);
                        perdida = false;
                        estado = null;
                    }

                    return operacion.EjecutarAsync(
                        async ct =>
                        {
                            var ahora = reloj.Ahora;

                            // Una clave vencida ya no protege nada: se retira para que la misma clave pueda usarse de nuevo.
                            _ = await sql.EjecutarAsync(
                                "DELETE FROM core_idempotencia WHERE usuario_id = @u AND ruta = @r AND clave = @c AND vence_en <= @ahora",
                                ct, ("@u", sesion.UsuarioId), ("@r", ruta), ("@c", clave), ("@ahora", ahora));
                            try
                            {
                                _ = await sql.EjecutarAsync(
                                    "INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, version_resumen, creado_en, vence_en) VALUES (@id, @u, @r, @c, @h, @v, @ahora, @vence)",
                                    ct, ("@id", identificadores.Nuevo()), ("@u", sesion.UsuarioId), ("@r", ruta), ("@c", clave), ("@h", resumen), ("@v", version), ("@ahora", ahora),
                                    ("@vence", ahora + Vigencia));
                            }
                            catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
                            {
                                perdida = true;
                                return Resultado.Fallo(new ErrorRegla("core.idempotencia.en_proceso", "La clave ya la tomó otra petición."));
                            }

                            await siguiente(contexto);
                            estado = contexto.Response.StatusCode;
                            if (estado is >= 200 and < 300)
                            {
                                _ = await sql.EjecutarAsync(
                                    "UPDATE core_idempotencia SET estado_http = @e, tipo_contenido = @t, respuesta = @b WHERE usuario_id = @u AND ruta = @r AND clave = @c",
                                    ct, ("@e", estado), ("@t", contexto.Response.ContentType), ("@b", capturada.ToArray()), ("@u", sesion.UsuarioId), ("@r", ruta), ("@c", clave));
                                return Resultado.Correcto();
                            }

                            return Resultado.Fallo(new ErrorRegla("core.idempotencia.revertida", "La operación no terminó bien: se revierte."));
                        },
                        cancelacionDelIntento);
                },
                () => !contexto.Response.HasStarted,
                cancelacion);

            if (perdida)
            {
                return false;
            }

            // Una respuesta que no es 2xx revirtió la operación; salvo el 428, los 5xx, el 409 «reintentable» y el 409 de escritura cerrada, queda guardada bajo la
            // clave. Un «reintentable» dice que la base estaba ocupada y pide volver a enviar con la misma clave: guardarlo haría que el reenvío recibiera el mismo
            // rechazo para siempre. La escritura cerrada (SPEC-SYN-002 §5; IT-527) depende del enlace, no de la petición: sin enlace, el reenvío se ejecuta.
            if (!resultado.EsCorrecto && estado is { } e && e != StatusCodes.Status428PreconditionRequired && e < 500 && !NoSeGuarda(e, capturada))
            {
                var tipo = contexto.Response.ContentType;
                var cuerpo = capturada.ToArray();
                _ = await operacion.EjecutarAsync(
                    async ct =>
                    {
                        try
                        {
                            var ahora = reloj.Ahora;
                            _ = await sql.EjecutarAsync(
                                "DELETE FROM core_idempotencia WHERE usuario_id = @u AND ruta = @r AND clave = @c AND vence_en <= @ahora",
                                ct, ("@u", sesion.UsuarioId), ("@r", ruta), ("@c", clave), ("@ahora", ahora));
                            _ = await sql.EjecutarAsync(
                                "INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, version_resumen, estado_http, tipo_contenido, respuesta, creado_en, vence_en) VALUES (@id, @u, @r, @c, @h, @v, @e, @t, @b, @ahora, @vence)",
                                ct, ("@id", identificadores.Nuevo()), ("@u", sesion.UsuarioId), ("@r", ruta), ("@c", clave), ("@h", resumen), ("@v", version), ("@e", e), ("@t", tipo), ("@b", cuerpo),
                                ("@ahora", ahora), ("@vence", ahora + Vigencia));
                        }
                        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
                        {
                            // Otra petición la guardó primero: vale la suya.
                        }

                        return Resultado.Correcto();
                    },
                    cancelacion);
            }
        }
        catch (Exception ex) when (ErroresDeBloqueo.Es(ex) && !contexto.Response.HasStarted)
        {
            // La base revirtió la operación por un bloqueo mutuo o una espera agotada y se agotaron los intentos: no se guardó nada bajo la clave y repetirla con
            // la misma clave es seguro. Si la respuesta ya había empezado a salir, no hay nada que responder y el error sube tal cual.
            reintentable = true;
        }
        finally
        {
            contexto.Response.Body = original;
        }

        if (reintentable)
        {
            await RespuestaDeError.EscribirAsync(
                contexto, StatusCodes.Status409Conflict, "conflicto", new ErrorRegla("core.operacion.reintentable", "La base estaba ocupada y revirtió la operación; vuelva a enviarla con la misma clave."));
            return true;
        }

        if (!perdida)
        {
            capturada.Position = 0;
            await capturada.CopyToAsync(original, cancelacion);
        }

        return true;
    }

    /// <summary>
    /// Un 409 que no se guarda bajo la clave: el código termina en <c>.reintentable</c> (<c>core.operacion.reintentable</c>, <c>inv.operacion.reintentable</c>) o es
    /// <see cref="DatosDelCentral.Codigo"/> (escritura cerrada, IT-527) o <see cref="EmergenciaDeLaSucursal.Codigo"/> (venta suspendida, IT-597).
    /// </summary>
    private static bool NoSeGuarda(int estado, MemoryStream cuerpo)
    {
        if (estado != StatusCodes.Status409Conflict || cuerpo.Length == 0)
        {
            return false;
        }

        try
        {
            using var json = JsonDocument.Parse(cuerpo.GetBuffer().AsMemory(0, (int)cuerpo.Length));
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("codigo", out var codigo)
                && codigo.ValueKind == JsonValueKind.String
                && (codigo.GetString()!.EndsWith(".reintentable", StringComparison.Ordinal) || codigo.GetString() == DatosDelCentral.Codigo || codigo.GetString() == EmergenciaDeLaSucursal.Codigo);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static async Task<Guardada?> BuscarAsync(ComandosSql sql, Guid usuarioId, string ruta, string clave, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT resumen_cuerpo, version_resumen, estado_http, tipo_contenido, respuesta FROM core_idempotencia WHERE usuario_id = @u AND ruta = @r AND clave = @c AND vence_en > @ahora",
            l => new Guardada((byte[])l[0], l.GetByte(1), l.IsDBNull(2) ? null : l.GetInt32(2), ComandosSql.TextoONulo(l, 3), l.IsDBNull(4) ? null : (byte[])l[4]),
            cancelacion,
            ("@u", usuarioId), ("@r", ruta), ("@c", clave), ("@ahora", ahora));
        return filas.Count > 0 && filas[0].Estado is not null ? filas[0] : null;
    }

    /// <summary>Responde con la fila guardada. <c>resumen</c> es el de esta petición en la versión de la fila; nulo si no se puede calcular (versión desconocida o sin llave).</summary>
    private static async Task ResponderGuardadaAsync(HttpContext contexto, Guardada previa, byte[]? resumen)
    {
        if (resumen is null)
        {
            await RespuestaDeError.EscribirAsync(
                contexto, StatusCodes.Status503ServiceUnavailable, "servicio-no-disponible",
                new ErrorRegla("core.idempotencia.llave_no_disponible", "No se puede verificar la clave de idempotencia sin la llave del servidor; reintente cuando esté disponible (IT-450)."));
            return;
        }

        if (!ResumenDePeticion.Coinciden(previa.Resumen, resumen))
        {
            await RespuestaDeError.EscribirAsync(
                contexto, StatusCodes.Status422UnprocessableEntity, "regla-negocio",
                new ErrorRegla("core.idempotencia.cuerpo_distinto", "La clave de idempotencia ya se usó con otro cuerpo (ADR-011; SPEC-CORE-002 §6.3)."));
            return;
        }

        contexto.Response.StatusCode = previa.Estado!.Value;
        contexto.Response.Headers["Idempotency-Replayed"] = "true";
        if (previa.TipoDeContenido is not null)
        {
            contexto.Response.ContentType = previa.TipoDeContenido;
        }

        if (previa.Cuerpo is { Length: > 0 })
        {
            await contexto.Response.Body.WriteAsync(previa.Cuerpo, contexto.RequestAborted);
        }
    }
}

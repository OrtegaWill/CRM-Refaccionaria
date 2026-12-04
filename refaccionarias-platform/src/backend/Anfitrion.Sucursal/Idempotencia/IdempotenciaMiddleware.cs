using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Metadata;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Canal;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Idempotencia;

/// <summary>
/// Filtro de idempotencia (SPEC-CORE-002 §5.1 y §6.3, ADR-011, regla dura 11). Actúa sobre las rutas marcadas con <c>.Idempotente()</c> que
/// reciben el encabezado <c>Idempotency-Key</c> (de 1 a 64 caracteres; vale por usuario y ruta durante 24 horas):
/// <list type="bullet">
/// <item>Misma clave y mismo cuerpo: se devuelve la respuesta guardada, con el mismo código y el mismo cuerpo, sin ejecutar nada.</item>
/// <item>Misma clave y otro cuerpo: 422 <c>core.idempotencia.cuerpo_distinto</c>.</item>
/// <item>La operación corre dentro de una transacción en la que se reserva la clave: dos peticiones simultáneas con la misma clave no
/// se ejecutan las dos. Con una respuesta 2xx se guarda la respuesta y se confirma todo junto (negocio, evento y clave); con cualquier otra,
/// se revierte la operación y, salvo el 428 y los 5xx, se guarda la respuesta bajo la clave.</item>
/// </list>
/// Un 428 no se guarda: el reenvío con <c>autorizacionId</c> es una petición nueva (precisión 1).
/// <para>
/// El filtro es el dueño externo de la transacción, así que es quien repite la operación ante un bloqueo mutuo o una espera agotada de la base (1213 y 1205;
/// SPEC-SYN-002 §13.1, DEC-139): la base ya revirtió todo, y la operación corre otra vez completa, desde cero, con el cuerpo de la petición rebobinado, la respuesta
/// capturada vacía y el estado en memoria limpio (<see cref="ReintentoDeOperacion"/>). Una operación que ya empezó a escribir su respuesta al cliente no se repite.
/// Agotados los intentos responde 409 <c>core.operacion.reintentable</c> sin guardar nada bajo la clave.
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

    private sealed record Guardada(byte[] Resumen, int? Estado, string? TipoDeContenido, byte[]? Cuerpo);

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
        var resumen = Resumir(peticion.QueryString.Value, peticion.ContentType, memoria);
        var ruta = (peticion.Method + " " + peticion.Path.Value);
        ruta = ruta.Length > 255 ? ruta[..255] : ruta;
        var cancelacion = contexto.RequestAborted;

        for (var intento = 0; intento < 3; intento++)
        {
            if (await BuscarAsync(sql, sesion.UsuarioId, ruta, clave, reloj.Ahora, cancelacion) is { } previa)
            {
                await ResponderGuardadaAsync(contexto, previa, resumen);
                return;
            }

            var terminada = await EjecutarAsync(contexto, operacion, sql, sesion, reloj, identificadores, ruta, clave, resumen);
            if (terminada)
            {
                return;
            }

            // Otra petición con la misma clave se confirmó mientras esta esperaba: se responde con lo que guardó.
        }

        await RespuestaDeError.EscribirAsync(
            contexto, StatusCodes.Status409Conflict, "conflicto", new ErrorRegla("core.idempotencia.en_proceso", "Otra petición con la misma clave está en proceso; reintente."));
    }

    /// <summary>
    /// Resumen de la petición: consulta, salto de línea y cuerpo. En <c>multipart/form-data</c> el navegador genera otro separador (<c>boundary</c>) en cada envío,
    /// así que cada aparición del separador del <c>Content-Type</c> cuenta como un valor fijo; el resto del cuerpo (archivo, campos y nombres) cuenta byte por byte.
    /// Sin separador, o con uno vacío, se resume como cualquier otro cuerpo.
    /// </summary>
    internal static byte[] Resumir(string? consulta, string? tipoDeContenido, MemoryStream cuerpo)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(consulta ?? string.Empty));
        hash.AppendData("\n"u8);
        var bytes = cuerpo.GetBuffer().AsSpan(0, (int)cuerpo.Length);
        var separador = SeparadorMultipart(tipoDeContenido);
        if (separador is null)
        {
            hash.AppendData(bytes);
            return hash.GetHashAndReset();
        }

        var marca = "\0multipart-boundary\0"u8;
        while (true)
        {
            var i = bytes.IndexOf(separador);
            if (i < 0)
            {
                hash.AppendData(bytes);
                break;
            }

            hash.AppendData(bytes[..i]);
            hash.AppendData(marca);
            bytes = bytes[(i + separador.Length)..];
        }

        return hash.GetHashAndReset();
    }

    private static byte[]? SeparadorMultipart(string? tipoDeContenido)
    {
        if (string.IsNullOrWhiteSpace(tipoDeContenido)
            || !Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(tipoDeContenido, out var tipo)
            || !tipo.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var valor = Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(tipo.Boundary).ToString();
        return valor.Length == 0 ? null : Encoding.UTF8.GetBytes(valor);
    }

    /// <returns>Falso si la clave la ganó otra petición y hay que leer su respuesta.</returns>
    private async Task<bool> EjecutarAsync(
        HttpContext contexto, IConexionOperacion operacion, ComandosSql sql, SesionActual sesion, IReloj reloj, IGeneradorIdentificador identificadores, string ruta, string clave, byte[] resumen)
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
                                    "INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, creado_en, vence_en) VALUES (@id, @u, @r, @c, @h, @ahora, @vence)",
                                    ct, ("@id", identificadores.Nuevo()), ("@u", sesion.UsuarioId), ("@r", ruta), ("@c", clave), ("@h", resumen), ("@ahora", ahora), ("@vence", ahora + Vigencia));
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

            // Una respuesta que no es 2xx revirtió la operación; salvo el 428, los 5xx y el 409 «reintentable», queda guardada bajo la clave. Un «reintentable»
            // dice que la base estaba ocupada y pide volver a enviar con la misma clave: guardarlo haría que el reenvío recibiera el mismo rechazo para siempre.
            if (!resultado.EsCorrecto && estado is { } e && e != StatusCodes.Status428PreconditionRequired && e < 500 && !EsReintentable(e, capturada))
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
                                "INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, estado_http, tipo_contenido, respuesta, creado_en, vence_en) VALUES (@id, @u, @r, @c, @h, @e, @t, @b, @ahora, @vence)",
                                ct, ("@id", identificadores.Nuevo()), ("@u", sesion.UsuarioId), ("@r", ruta), ("@c", clave), ("@h", resumen), ("@e", e), ("@t", tipo), ("@b", cuerpo),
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

    /// <summary>Un 409 cuyo código termina en <c>.reintentable</c> (<c>core.operacion.reintentable</c>, <c>inv.operacion.reintentable</c>).</summary>
    private static bool EsReintentable(int estado, MemoryStream cuerpo)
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
                && codigo.GetString()!.EndsWith(".reintentable", StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static async Task<Guardada?> BuscarAsync(ComandosSql sql, Guid usuarioId, string ruta, string clave, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT resumen_cuerpo, estado_http, tipo_contenido, respuesta FROM core_idempotencia WHERE usuario_id = @u AND ruta = @r AND clave = @c AND vence_en > @ahora",
            l => new Guardada((byte[])l[0], l.IsDBNull(1) ? null : l.GetInt32(1), ComandosSql.TextoONulo(l, 2), l.IsDBNull(3) ? null : (byte[])l[3]),
            cancelacion,
            ("@u", usuarioId), ("@r", ruta), ("@c", clave), ("@ahora", ahora));
        return filas.Count > 0 && filas[0].Estado is not null ? filas[0] : null;
    }

    private static async Task ResponderGuardadaAsync(HttpContext contexto, Guardada previa, byte[] resumen)
    {
        if (!previa.Resumen.AsSpan().SequenceEqual(resumen))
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

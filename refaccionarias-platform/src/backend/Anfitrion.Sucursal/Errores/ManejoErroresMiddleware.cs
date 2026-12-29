using System.Text.Encodings.Web;
using System.Text.Json;
using Plataforma.Anfitrion.Sucursal.Canal;
using Plataforma.Anfitrion.Sucursal.Correlacion;
using Plataforma.Anfitrion.Sucursal.Registro;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Errores;

/// <summary>Cuerpo de error de catalogo-api §1.</summary>
public sealed record ErrorApi(
    string Tipo,
    string Codigo,
    string Mensaje,
    IReadOnlyList<DetalleError> Detalle,
    string Correlacion,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Motivo = null);

/// <summary>
/// Convierte cualquier excepción no controlada en un 500 con el formato de error, sin detalles
/// internos; el detalle va solo al registro técnico, con la correlación. La excepción es un bloqueo mutuo o una espera agotada de MySQL (1213 y 1205) que nadie
/// reintentó ni tradujo, por ejemplo en una petición sin <c>Idempotency-Key</c>: la base revirtió la transacción y responde 409 <c>core.operacion.reintentable</c> (IT-338).
/// </summary>
public sealed class ManejoErroresMiddleware(RequestDelegate siguiente, ILogger<ManejoErroresMiddleware> registro)
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>La ruta que va al registro: la misma que en el registro de acceso, sin la ficha del móvil (IT-1173, NFR-OBS-04).</summary>
    private static string RutaDeRegistro(HttpContext contexto) =>
        RegistroDeAccesoMiddleware.EnmascararFicha(contexto.Request.Path.Value ?? string.Empty);

    public async Task InvokeAsync(HttpContext contexto)
    {
        try
        {
            await siguiente(contexto);
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            // El cliente cerró la conexión: no es un error del servidor.
        }
        catch (RequiereAutorizacionException requiere)
        {
            // La operación se sale de la política: 428 con la solicitud, que ya quedó guardada (catalogo-api §1; SPEC-CORE-002 §5.1).
            if (contexto.Response.HasStarted)
            {
                throw;
            }

            contexto.Response.Clear();
            contexto.Response.Headers[CorrelacionMiddleware.Encabezado] = contexto.Obtener();
            contexto.Response.StatusCode = StatusCodes.Status428PreconditionRequired;
            contexto.Response.ContentType = "application/json";
            var s = requiere.Solicitud;
            if (s.Reservada)
            {
                // DEC-153: quien cortó no lee el valor, el límite ni lo que se desglosa; solo que otra persona debe autorizar.
                await JsonSerializer.SerializeAsync(
                    contexto.Response.Body,
                    new
                    {
                        tipo = "requiere-autorizacion",
                        solicitudId = s.SolicitudId,
                        accion = s.Accion,
                        motivoRequerido = s.MotivoRequerido,
                        reservada = true,
                        descripcion = "Hay una diferencia que otra persona debe autorizar",
                    },
                    OpcionesJson);
                return;
            }

            await JsonSerializer.SerializeAsync(
                contexto.Response.Body,
                new
                {
                    tipo = "requiere-autorizacion",
                    solicitudId = s.SolicitudId,
                    accion = s.Accion,
                    motivoRequerido = s.MotivoRequerido,
                    valorSolicitado = s.ValorSolicitado,
                    unidad = s.Unidad.ToString().ToLowerInvariant(),
                    limiteUsuario = s.LimiteUsuario,
                    descripcion = s.Descripcion,
                    detalles = s.Detalles.Select(d => new { etiqueta = d.Etiqueta, valor = d.Valor }),
                },
                OpcionesJson);
        }
        catch (ReglaDeDominioException dominio) when (!contexto.Response.HasStarted)
        {
            // Una regla rota dentro de una pieza transversal (por ejemplo, un evento que no cabe en el tope): el mismo 422 de regla de negocio que ErrorDeRegla, no un 500 (IT-876).
            registro.LogWarning(dominio, "Regla de dominio {Codigo} {Metodo} {Ruta}", dominio.Error.Codigo, contexto.Request.Method, RutaDeRegistro(contexto));
            contexto.Response.Clear();
            contexto.Response.Headers[CorrelacionMiddleware.Encabezado] = contexto.Obtener();
            await RespuestaDeError.EscribirAsync(contexto, StatusCodes.Status422UnprocessableEntity, "regla-negocio", dominio.Error);
        }
        catch (Exception excepcion) when (ErroresDeBloqueo.Es(excepcion) && !contexto.Response.HasStarted)
        {
            registro.LogWarning(excepcion, "La base revirtió por un bloqueo {Metodo} {Ruta}", contexto.Request.Method, RutaDeRegistro(contexto));
            contexto.Response.Clear();
            contexto.Response.Headers[CorrelacionMiddleware.Encabezado] = contexto.Obtener();
            await RespuestaDeError.EscribirAsync(
                contexto, StatusCodes.Status409Conflict, "conflicto", new ErrorRegla("core.operacion.reintentable", "La base estaba ocupada y revirtió la operación; vuelva a enviarla."));
        }
        catch (Exception excepcion)
        {
            registro.LogError(excepcion, "Error no controlado en {Metodo} {Ruta}", contexto.Request.Method, RutaDeRegistro(contexto));

            if (contexto.Response.HasStarted)
            {
                throw;
            }

            contexto.Response.Clear();
            contexto.Response.Headers[CorrelacionMiddleware.Encabezado] = contexto.Obtener();
            contexto.Response.StatusCode = StatusCodes.Status500InternalServerError;
            contexto.Response.ContentType = "application/json";
            var cuerpo = new ErrorApi(
                "error-interno",
                "ERR-INTERNO",
                "Ocurrió un error inesperado. Informe la correlación a soporte.",
                [],
                contexto.Obtener());
            await JsonSerializer.SerializeAsync(contexto.Response.Body, cuerpo, OpcionesJson);
        }
    }
}

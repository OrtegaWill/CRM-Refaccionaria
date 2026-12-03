using System.Text.Encodings.Web;
using System.Text.Json;
using Plataforma.Anfitrion.Sucursal.Correlacion;
using Plataforma.Compartido;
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
/// internos; el detalle va solo al registro técnico, con la correlación.
/// </summary>
public sealed class ManejoErroresMiddleware(RequestDelegate siguiente, ILogger<ManejoErroresMiddleware> registro)
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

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
        catch (Exception excepcion)
        {
            registro.LogError(excepcion, "Error no controlado en {Metodo} {Ruta}", contexto.Request.Method, contexto.Request.Path);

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

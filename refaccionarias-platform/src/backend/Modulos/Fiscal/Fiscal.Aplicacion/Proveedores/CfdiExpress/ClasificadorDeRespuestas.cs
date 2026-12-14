using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Plataforma.Fiscal.Aplicacion.Cola;

namespace Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;

/// <summary>Una respuesta HTTP del proveedor, sin nada del transporte. El cuerpo nunca se registra (§6.3: lleva datos fiscales).</summary>
public sealed record RespuestaDelProveedor(int Codigo, string? Cuerpo, TimeSpan? ReintentarDespues = null, bool Repetida = false);

/// <summary>
/// El recurso <c>invoice</c> del proveedor, leído campo por campo (R4). Lo que el proveedor no confirmó por escrito (forma exacta del sobre, campo de la fecha de cancelación) se lee si viene
/// y, si no, queda nulo: nunca se supone.
/// </summary>
public sealed record RecursoDelProveedor(
    string Id, string Estado, bool? Livemode, string? Serie, string? Folio, string? ReceptorRfc, decimal? Total, bool NecesitaConciliacion, string? Uuid,
    string? XmlUrl, string? AcuseUrl, string? FallaCodigo, string? FallaDetalle, DateTimeOffset? CanceladoEn)
{
    public static RecursoDelProveedor? Leer(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || Texto(e, "id") is not { Length: > 0 } id || Texto(e, "status") is not { Length: > 0 } estado)
        {
            return null;
        }

        bool? livemode = e.TryGetProperty("livemode", out var l) && l.ValueKind is JsonValueKind.True or JsonValueKind.False ? l.GetBoolean() : null;
        decimal? total = e.TryGetProperty("total", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetDecimal(out var d) ? d : null;
        var receptor = e.TryGetProperty("receiver", out var r) && r.ValueKind == JsonValueKind.Object ? Texto(r, "rfc") : null;
        var conciliacion = e.TryGetProperty("needsReconciliation", out var n) && n.ValueKind == JsonValueKind.True;
        var archivos = e.TryGetProperty("files", out var f) && f.ValueKind == JsonValueKind.Object ? f : default;
        var falla = e.TryGetProperty("failure", out var fa) && fa.ValueKind == JsonValueKind.Object ? fa : default;
        var cancelacion = e.TryGetProperty("cancellation", out var c) && c.ValueKind == JsonValueKind.Object ? c : default;

        // Campo de la fecha de cancelación: pendiente de dato (SPEC-FIS-002 §6.7). Se lee si viene con este nombre.
        DateTimeOffset? canceladoEn = Texto(cancelacion, "cancelledAt") is { } fecha
            && DateTimeOffset.TryParse(fecha, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var en) ? en : null;
        return new RecursoDelProveedor(
            id, estado, livemode, Texto(e, "serie"), Texto(e, "folioText"), receptor, total, conciliacion, Texto(e, "uuid"),
            Texto(archivos, "xmlUrl"), Texto(cancelacion, "acuseUrl"), Texto(falla, "code"), Texto(falla, "detail"), canceladoEn);
    }

    /// <summary>Lee un cuerpo con un recurso; ilegible o sin recurso, nulo.</summary>
    public static RecursoDelProveedor? Leer(string? cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return null;
        }

        try
        {
            return Leer(JsonElement.Parse(cuerpo));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string? Texto(JsonElement e, string nombre) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nombre, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null,
            }
            : null;
}

/// <summary>
/// El error del proveedor (R2, R6): <c>application/problem+json</c> en la raíz con <c>code</c>, <c>subcode</c>, <c>detail</c> y, en la validación, <c>errors [{path, message}]</c> (visto en el
/// sandbox, IT-592). Si <c>detail</c> viene vacío, el detalle son los campos señalados. Lo que falte queda nulo.
/// </summary>
public sealed partial record ErrorDelProveedor(string? Codigo, string? Subcodigo, string? Detalle, string? SatStatus, string? SatMessage)
{
    public static ErrorDelProveedor Leer(string? cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return new(null, null, null, null, null);
        }

        try
        {
            var e = JsonElement.Parse(cuerpo);
            var detalle = SinDatos(RecursoDelProveedor.Texto(e, "detail"));
            if (string.IsNullOrWhiteSpace(detalle))
            {
                detalle = Campos(e);
            }

            return new(
                RecursoDelProveedor.Texto(e, "code"), RecursoDelProveedor.Texto(e, "subcode"), detalle,
                RecursoDelProveedor.Texto(e, "satStatus"), RecursoDelProveedor.Texto(e, "satMessage"));
        }
        catch (JsonException)
        {
            return new(null, null, null, null, null);
        }
    }

    /// <summary>
    /// El detalle va a la bitácora fiscal y a la pantalla (motivo y atención): se quitan los valores que el proveedor pudiera repetir del receptor (revisión fiscal de IT-592). Texto entre
    /// comillas, RFC, correos y números sueltos de cinco o más cifras (no los códigos como CFDI40147) quedan como <c>…</c>; los nombres de campo y el mensaje se conservan.
    /// </summary>
    public static string? SinDatos(string? texto) =>
        texto is null ? null : Valores().Replace(texto, "…");

    [GeneratedRegex("\"[^\"]*\"|'[^']*'|“[^”]*”|\\b[A-ZÑ&]{3,4}\\d{6}[A-Z0-9]{3}\\b|[^\\s@]+@[^\\s@]+|\\b\\d{5,}\\b", RegexOptions.CultureInvariant)]
    private static partial Regex Valores();

    private static string? Campos(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("errors", out var lista) || lista.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var partes = lista.EnumerateArray().Take(8).Select(x => SinDatos($"{RecursoDelProveedor.Texto(x, "path")}: {RecursoDelProveedor.Texto(x, "message")}")).ToList();
        var texto = string.Join("; ", partes);
        return partes.Count == 0 ? null : texto.Length > 400 ? texto[..400] : texto;
    }
}

/// <summary>Qué hacer con una respuesta: ya es un resultado del puerto, o hay que descargar el XML del recurso timbrado y verificarlo.</summary>
public abstract record Clasificacion
{
    private Clasificacion()
    {
    }

    public sealed record Final(ResultadoDeTimbrado Resultado) : Clasificacion;

    public sealed record Descargar(RecursoDelProveedor Recurso, bool Repetida) : Clasificacion;
}

/// <summary>
/// Traducción de respuestas de CFDI Express a los resultados del puerto (SPEC-FIS-002 §6.3 y §6.7), por hechos verificables (código HTTP, <c>error.code</c>, estado del recurso), nunca por el
/// texto. Puro: sin red ni reloj. Todo lo que no está en la tabla confirmada es <c>NoSeSabe</c> (mutación 2); 500 y 503 nunca son <c>NoDisponible</c> y 429 nunca es <c>NoSeSabe</c> (mutación 9).
/// </summary>
public static class ClasificadorDeRespuestas
{
    /// <summary>Motivo de atención cuando el recurso no es nuestro (404, otro modo, otra serie y folio; §6.2.1 paso 2, CP-FIS-130).</summary>
    public const string MotivoNoReconocido = "El proveedor devolvió un documento que no corresponde a este comprobante: confirme en el portal del proveedor o del SAT.";

    /// <summary>Motivo de atención con 422 <c>idempotency_key_reuse</c> (R1): nuestros bytes cambiaron con la misma clave.</summary>
    public const string MotivoReusoDeClave = "El proveedor recibió otra solicitud con la misma clave: revise el comprobante antes de reenviar.";

    /// <summary>
    /// Respuesta a un <c>POST /v1/invoices</c> (<paramref name="esAlta"/>) o a una consulta por id. Solo el alta produce <c>Rechazado</c>; una consulta con 400 o 422 es <c>NoSeSabe</c>.
    /// </summary>
    public static Clasificacion Clasificar(RespuestaDelProveedor r, bool esAlta, ComprobanteBuscado? esperado)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Codigo is >= 200 and < 300)
        {
            return RecursoDelProveedor.Leer(r.Cuerpo) is { } recurso
                ? DeRecurso(recurso, esperado, r.Repetida)
                : Final(new ResultadoDeTimbrado.NoSeSabe($"Respuesta {r.Codigo} del proveedor sin recurso legible."));
        }

        var error = ErrorDelProveedor.Leer(r.Cuerpo);
        return r.Codigo switch
        {
            401 or 402 or 403 => Final(new ResultadoDeTimbrado.CuentaDetenida($"El proveedor rechazó la cuenta ({r.Codigo} {error.Codigo})."), null),
            429 => Final(new ResultadoDeTimbrado.NoDisponible("El proveedor limitó las peticiones (429).", r.ReintentarDespues), null),
            400 when esAlta && error.Codigo == "validation_error" => Final(
                new ResultadoDeTimbrado.Rechazado(
                    error.Subcodigo ?? "validation_error", error.Detalle ?? "El proveedor rechazó los datos de la solicitud.",
                    error.Subcodigo == "fecha_out_of_range" ? CategoriaDeRechazo.Fecha : CategoriaDeRechazo.Otra),
                null),

            // La tabla de categorías de los códigos del SAT es pendiente de dato: todo rechazo del SAT es «Otra» por ahora.
            422 when esAlta && error.Codigo == "sat_rejected" => Final(
                new ResultadoDeTimbrado.Rechazado(CodigoSat(error.Detalle), error.Detalle ?? "El SAT rechazó el comprobante.", CategoriaDeRechazo.Otra), null),
            422 when error.Codigo == "idempotency_key_reuse" => Final(new ResultadoDeTimbrado.NoSeSabe(MotivoReusoDeClave, RequiereAtencion: true), null),
            404 when !esAlta => Final(new ResultadoDeTimbrado.NoSeSabe(MotivoNoReconocido, RequiereAtencion: true), null),
            _ => Final(new ResultadoDeTimbrado.NoSeSabe($"Respuesta {r.Codigo} del proveedor ({error.Codigo ?? "sin código"})."), RecursoDelProveedor.Leer(r.Cuerpo)?.Id),
        };
    }

    /// <summary>El estado de un recurso (§6.2.1 paso 2): lo ajeno primero, <c>needsReconciliation</c> manda sobre el estado.</summary>
    public static Clasificacion DeRecurso(RecursoDelProveedor recurso, ComprobanteBuscado? esperado, bool repetida = false)
    {
        ArgumentNullException.ThrowIfNull(recurso);
        var estado = !EsNuestro(recurso, esperado) ? EstadoDelRecurso.NoReconocido
            : recurso.Estado switch
            {
                "stamped" or "cancel_pending" or "cancelled" => EstadoDelRecurso.Timbrado,
                "stamp_failed" => EstadoDelRecurso.Fallido,
                _ => EstadoDelRecurso.Timbrando,
            };
        return ConsultaAntesDeReenviar.TrasConsulta(estado, recurso.NecesitaConciliacion) switch
        {
            AccionTrasConsulta.NoReconocidoConAtencion => Final(new ResultadoDeTimbrado.NoSeSabe(MotivoNoReconocido, RequiereAtencion: true), recurso.Id),
            AccionTrasConsulta.Rechazado => Final(
                new ResultadoDeTimbrado.Rechazado(recurso.FallaCodigo ?? "stamp_failed", recurso.FallaDetalle ?? "El proveedor no pudo timbrar.", CategoriaDeRechazo.Otra), recurso.Id),
            AccionTrasConsulta.DescargarYVerificar => new Clasificacion.Descargar(recurso, repetida),
            _ => Final(
                new ResultadoDeTimbrado.NoSeSabe(recurso.NecesitaConciliacion ? "El proveedor marcó el documento para conciliación." : "El proveedor sigue timbrando."), recurso.Id),
        };
    }

    /// <summary>Modo (<c>livemode</c> falso en test), serie y folio; con todo lo guardado, también RFC del receptor y total si el recurso los trae.</summary>
    public static bool EsNuestro(RecursoDelProveedor recurso, ComprobanteBuscado? esperado)
    {
        ArgumentNullException.ThrowIfNull(recurso);
        if (recurso.Livemode is not false)
        {
            return false;
        }

        return esperado is null
            || (string.Equals(recurso.Serie, esperado.Serie, StringComparison.Ordinal)
                && string.Equals(recurso.Folio, esperado.Folio, StringComparison.Ordinal)
                && (recurso.ReceptorRfc is null || string.Equals(recurso.ReceptorRfc, esperado.ReceptorRfc, StringComparison.Ordinal))
                && (recurso.Total is not { } total || esperado.TotalCoincide(total)));
    }

    /// <summary>Respuesta a <c>POST /v1/invoices/{id}/cancel</c> (§6.7). <c>null</c> con recurso <c>cancelled</c>: hay que descargar el acuse.</summary>
    public static ResultadoDeCancelacion? Cancelacion(RespuestaDelProveedor r)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Codigo is >= 200 and < 300)
        {
            return RecursoDelProveedor.Leer(r.Cuerpo) switch
            {
                { Livemode: false, Estado: "cancelled" } => null,
                { Livemode: false, Estado: "cancel_pending" } => new ResultadoDeCancelacion.EnProceso(),
                _ => new ResultadoDeCancelacion.NoSeSabe($"Respuesta {r.Codigo} del proveedor a la cancelación sin estado reconocido."),
            };
        }

        var error = ErrorDelProveedor.Leer(r.Cuerpo);
        return r.Codigo switch
        {
            401 or 402 or 403 => new ResultadoDeCancelacion.CuentaDetenida($"El proveedor rechazó la cuenta ({r.Codigo} {error.Codigo})."),
            429 => new ResultadoDeCancelacion.NoDisponible("El proveedor limitó las peticiones (429).", r.ReintentarDespues),
            422 when error.Codigo == "sat_rejected" => new ResultadoDeCancelacion.Rechazada(error.SatStatus ?? "sat_rejected", error.SatMessage ?? string.Empty),
            _ => new ResultadoDeCancelacion.NoSeSabe($"Respuesta {r.Codigo} del proveedor a la cancelación ({error.Codigo ?? "sin código"})."),
        };
    }

    /// <summary>Código del SAT al inicio del detalle («CFDI40999: …»). El formato del detalle es pendiente de dato: si no se reconoce, <c>sat_rejected</c>.</summary>
    private static string CodigoSat(string? detalle)
    {
        var dos = detalle?.IndexOf(':', StringComparison.Ordinal) ?? -1;
        return dos is > 0 and <= 20 && detalle![..dos].All(char.IsAsciiLetterOrDigit) ? detalle[..dos] : "sat_rejected";
    }

    private static Clasificacion.Final Final(ResultadoDeTimbrado r, string? id = null) => new(r with { ProveedorDocumentoId = id });
}

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion.Sincronizacion;

/// <summary>El evento (o un lote suyo) no cabe en el tope aunque se parta en lotes: una sola línea con su fila pasa del máximo. Nunca se trunca (IT-876, DEC-318).</summary>
public sealed class EventoExcedeElTopeException(string mensaje) : ReglaDeDominioException(new ErrorRegla(TablasDeInventariosConFilas.CodigoDelTope, mensaje))
{
    public string Codigo => Error.Codigo;
}

/// <summary>Qué tan completo está un documento que viajó en lotes en el central (IT-876, estado derivado).</summary>
public enum EstadoDeLotes
{
    /// <summary>Todas las líneas del hecho ya están en el central.</summary>
    Completo,

    /// <summary>Faltan líneas: algún lote no ha llegado. El documento no se restaura hasta que llegue.</summary>
    Pendiente,
}

/// <summary>
/// Eventos con filas grandes divididos en lotes (SPEC-SYN-002 §7.3 y §8.1; IT-876, Q-006, DEC-318). Un conteo o un ajuste cuyo evento pasa del tope sale como el evento principal (su propio
/// tipo) con la cabecera y las primeras líneas, y como eventos complementarios de tipo «…lote» con el resto, todos en la misma transacción del hecho, con el mismo identificador de documento,
/// <c>lote</c> (1 a N), <c>lotes</c> (N) y <c>lineasTotales</c>. El central aplica cada lote por identificador de fila: uno repetido no duplica y uno que llega antes que el principal espera.
/// </summary>
public static class LotesDeInventarios
{
    /// <summary>Líneas por lote (Q-011).</summary>
    public const int LineasPorLote = 1_500;

    /// <summary>Bytes por lote a los que se aspira: por debajo del tope de 1 MiB del evento, con margen para el sobre (IT-876).</summary>
    public const int BytesPorLote = 700 * 1024;

    private static readonly Dictionary<string, string> Complementarios = new(StringComparer.Ordinal)
    {
        [EventosDeInventarios.ConteoCerrado] = EventosDeInventarios.ConteoCerradoLote,
        [EventosDeInventarios.ConteoAutorizado] = EventosDeInventarios.ConteoAutorizadoLote,
        [EventosDeInventarios.ConteoCancelado] = EventosDeInventarios.ConteoCanceladoLote,
        [EventosDeInventarios.AjusteSolicitado] = EventosDeInventarios.AjusteSolicitadoLote,
        [EventosDeInventarios.AjusteAutorizado] = EventosDeInventarios.AjusteAutorizadoLote,
        [EventosDeInventarios.AjusteRechazado] = EventosDeInventarios.AjusteRechazadoLote,
    };

    /// <summary>Los tipos «…lote» que el central aplica.</summary>
    public static IReadOnlyList<string> TiposDeLote { get; } = [.. Complementarios.Values];

    public static bool EsLotificable(string tipo) => Complementarios.ContainsKey(tipo);

    public static bool EsLote(string tipo) => Complementarios.ContainsValue(tipo);

    /// <summary>El documento, sus líneas y las propiedades que ligan al tipo (principal o de lote).</summary>
    internal static (Tabla Cabecera, Tabla Detalle, string PropiedadId, string ColumnaPadre) TablasDe(string tipo)
    {
        var conteo = tipo.StartsWith("inv.conteo.", StringComparison.Ordinal);
        return conteo
            ? (TablasReplicadas.Conteo, TablasReplicadas.ConteoLinea, "conteoId", "conteo_id")
            : (TablasReplicadas.Ajuste, TablasReplicadas.AjusteLinea, "ajusteId", "ajuste_id");
    }

    private static int Bytes(JsonNode nodo) => Encoding.UTF8.GetByteCount(nodo.ToJsonString(RespuestasApi.OpcionesJson));

    /// <summary>
    /// Parte un evento de conteo o de ajuste en el principal y sus lotes complementarios, en el orden en que deben publicarse. Cada uno lleva a lo más <paramref name="lineasPorLote"/> líneas y
    /// se aspira a <paramref name="bytesPorLote"/> bytes; nunca pasa de <paramref name="maximoDeBytes"/> ni de <paramref name="maximoDeFilas"/> (por lote). Lanza si una sola línea no cabe.
    /// </summary>
    public static List<(string Tipo, string Cuerpo)> Partir(
        string tipo, JsonObject cuerpo, JsonObject filas, int lineasPorLote, int bytesPorLote, int maximoDeBytes, int maximoDeFilas)
    {
        var (cabecera, detalle, propiedadId, _) = TablasDe(tipo);
        var lineas = (cuerpo["lineas"] as JsonArray)?.Select(l => l!.AsObject()).ToList() ?? [];
        var filasDeLineas = (filas[detalle.Nombre] as JsonArray)?.ToDictionary(f => f!["id"]!.GetValue<string>(), f => f!.AsObject(), StringComparer.OrdinalIgnoreCase) ?? [];
        var filasDeCabecera = (filas[cabecera.Nombre] as JsonArray)?.Select(f => f!.DeepClone()).ToList() ?? [];
        if (lineas.Count == 0 || lineas.Any(l => !filasDeLineas.ContainsKey(l["lineaId"]!.GetValue<string>())))
        {
            throw new EventoExcedeElTopeException($"{TablasDeInventariosConFilas.CodigoDelTope}: {tipo} no se puede partir en lotes (sin líneas o con líneas sin fila).");
        }

        var sinLineas = cuerpo.DeepClone().AsObject();
        _ = sinLineas.Remove("lineas");
        _ = sinLineas.Remove("filas");
        var basePrincipal = Bytes(sinLineas) + filasDeCabecera.Sum(Bytes) + 200;
        const int BaseLote = 400;

        // Tamaño de cada línea en el principal (cuerpo completo y fila) y en un lote complementario (identificador, concepto y fila).
        static JsonObject Resumen(JsonObject l) => new() { ["lineaId"] = l["lineaId"]!.DeepClone(), ["conceptoId"] = l["conceptoId"]?.DeepClone() };
        var tamanos = lineas.Select(l => (Principal: Bytes(l) + Bytes(filasDeLineas[l["lineaId"]!.GetValue<string>()]) + 2, Lote: Bytes(Resumen(l)) + Bytes(filasDeLineas[l["lineaId"]!.GetValue<string>()]) + 2)).ToList();

        var grupos = new List<List<int>>();
        var actual = new List<int>();
        var usado = basePrincipal;
        for (var i = 0; i < lineas.Count; i++)
        {
            var peso = grupos.Count == 0 ? tamanos[i].Principal : tamanos[i].Lote;
            if (actual.Count > 0 && (actual.Count >= lineasPorLote || usado + peso > bytesPorLote))
            {
                grupos.Add(actual);
                actual = [];
                usado = BaseLote;
                peso = tamanos[i].Lote;
            }

            actual.Add(i);
            usado += peso;
        }

        grupos.Add(actual);
        if (grupos.Count < 2)
        {
            throw new EventoExcedeElTopeException($"{TablasDeInventariosConFilas.CodigoDelTope}: {tipo} no cabe en el tope y no se puede partir en más de un lote.");
        }

        var resultado = new List<(string, string)>(grupos.Count);
        var complementario = Complementarios[tipo];
        for (var k = 0; k < grupos.Count; k++)
        {
            JsonObject evento;
            string tipoDelEvento;
            var filasDelLote = new JsonObject();
            if (k == 0)
            {
                evento = sinLineas.DeepClone().AsObject();
                evento["lineas"] = new JsonArray([.. grupos[k].Select(i => lineas[i].DeepClone())]);
                filasDelLote[cabecera.Nombre] = new JsonArray([.. filasDeCabecera.Select(f => f!.DeepClone())]);
                tipoDelEvento = tipo;
            }
            else
            {
                evento = new JsonObject { [propiedadId] = sinLineas[propiedadId]!.DeepClone(), ["version"] = sinLineas["version"]?.DeepClone() };
                evento["lineas"] = new JsonArray([.. grupos[k].Select(i => (JsonNode)Resumen(lineas[i]))]);
                tipoDelEvento = complementario;
            }

            filasDelLote[detalle.Nombre] = new JsonArray([.. grupos[k].Select(i => filasDeLineas[lineas[i]["lineaId"]!.GetValue<string>()].DeepClone())]);
            evento["lote"] = k + 1;
            evento["lotes"] = grupos.Count;
            evento["lineasTotales"] = lineas.Count;
            evento["filas"] = filasDelLote;
            var texto = evento.ToJsonString(RespuestasApi.OpcionesJson);
            var cuantas = filasDelLote.Sum(p => p.Value!.AsArray().Count);
            if (Encoding.UTF8.GetByteCount(texto) > maximoDeBytes || cuantas > maximoDeFilas)
            {
                throw new EventoExcedeElTopeException(
                    $"{TablasDeInventariosConFilas.CodigoDelTope}: el lote {k + 1} de {tipo} ({cuantas} filas, {Encoding.UTF8.GetByteCount(texto)} bytes) pasa de {maximoDeFilas} filas o {maximoDeBytes} bytes; no se trunca.");
            }

            resultado.Add((tipoDelEvento, texto));
        }

        return resultado;
    }

    /// <summary>
    /// El estado derivado de un documento que viajó en lotes: cuántas de sus <paramref name="lineasTotales"/> líneas (el <c>lineasTotales</c> del evento) ya están en el central. Un documento
    /// <see cref="EstadoDeLotes.Pendiente"/> no se restaura (IT-876).
    /// </summary>
    public static async Task<(int Recibidas, EstadoDeLotes Estado)> EstadoAsync(
        ComandosSql sql, Guid empresaId, Guid sucursalId, string tipoDeDocumento, Guid id, int lineasTotales, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var (_, detalle, _, columnaPadre) = TablasDe(tipoDeDocumento);
        var recibidas = (await sql.ListarAsync($"SELECT COUNT(*) FROM {detalle.Nombre} WHERE {columnaPadre} = @id AND empresa_id = @e AND sucursal_id = @s", l => Convert.ToInt32(l.GetValue(0), CultureInfo.InvariantCulture), ct,
            ("@id", id), ("@e", empresaId), ("@s", sucursalId)))[0];
        return (recibidas, recibidas >= lineasTotales ? EstadoDeLotes.Completo : EstadoDeLotes.Pendiente);
    }
}

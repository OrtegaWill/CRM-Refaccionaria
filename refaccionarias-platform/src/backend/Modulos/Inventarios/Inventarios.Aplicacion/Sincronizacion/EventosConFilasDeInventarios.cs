using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion.Sincronizacion;

/// <summary>
/// Qué filas llevan los eventos de INV y cómo se leen y se comparan con el cuerpo (SPEC-SYN-002 §7.3 «regla del evento completo»; IT-840, DEC-304). Cada evento lleva SOLO las filas
/// de la sucursal que lo publica: <c>empresa_id</c> y <c>sucursal_id</c> no viajan (son los del sobre), de modo que la copia de la otra sucursal de un traspaso o de una solicitud nunca
/// va en el evento de quien no es su dueña. La existencia (<c>inv_saldo</c>) y el costo promedio (<c>inv_costo</c>) no viajan: son saldos derivados del libro (BR-INV-002).
/// </summary>
public static class TablasDeInventariosConFilas
{
    /// <summary>Tope de bytes UTF-8 de <c>filas</c> de un evento: el de un lote completo (IT-680; SPEC-SYN-002 §12). Por encima, un conteo o un ajuste sale en lotes (IT-876); los demás eventos viajan sin filas (DEC-318).</summary>
    public const int MaximoDeBytes = 1024 * 1024;

    /// <summary>Tope de filas de <c>filas</c> de un evento (IT-680).</summary>
    public const int MaximoDeFilas = 5_000;

    public const string CodigoDelTope = "inv.evento.filas_excede_el_tope";

    /// <summary>De qué trata el evento, para saber qué filas lleva.</summary>
    internal enum Clase
    {
        Ninguna,
        Movimiento,
        Reserva,
        Traspaso,
        Ajuste,
        Conteo,
        EnvioEnRed,
        RecepcionEnRed,
        CierreEnRed,
        SolicitudEnviada,
        SolicitudRecibida,
    }

    internal static Clase ClaseDe(string tipo, JsonElement c)
    {
        var entreAlmacenes = c.ValueKind == JsonValueKind.Object && c.TryGetProperty("almacenOrigenId", out _);
        return tipo switch
        {
            EventosDeInventarios.MovimientoRegistrado => Clase.Movimiento,
            EventosDeInventarios.ReservaCreada or EventosDeInventarios.ReservaConsumida or EventosDeInventarios.ReservaLiberada => Clase.Reserva,
            EventosDeInventarios.TraspasoSolicitado or EventosDeInventarios.TraspasoAutorizado or EventosDeInventarios.TraspasoRechazado => Clase.Traspaso,
            EventosDeInventarios.TraspasoEnviado => entreAlmacenes ? Clase.Traspaso : Clase.EnvioEnRed,
            EventosDeInventarios.TraspasoRecibido => entreAlmacenes ? Clase.Traspaso : Clase.RecepcionEnRed,
            EventosDeInventarios.TraspasoCerrado => entreAlmacenes ? Clase.Traspaso : Clase.CierreEnRed,
            EventosDeInventarios.AjusteSolicitado or EventosDeInventarios.AjusteAutorizado or EventosDeInventarios.AjusteRechazado => Clase.Ajuste,
            EventosDeInventarios.ConteoCerrado or EventosDeInventarios.ConteoAutorizado or EventosDeInventarios.ConteoCancelado => Clase.Conteo,
            EventosDeInventarios.SolicitudRedRegistrada or EventosDeInventarios.SolicitudRedCancelada => Clase.SolicitudEnviada,
            EventosDeInventarios.SolicitudRedRechazada => Clase.SolicitudRecibida,
            _ => Clase.Ninguna,
        };
    }

    /// <summary>Los tipos que llevan filas (los demás no tienen fila propia que copiar: avisos, existencia publicada, saldos recalculados y maestros con su registro completo).</summary>
    public static readonly IReadOnlyList<string> TiposConFilas =
    [
        EventosDeInventarios.MovimientoRegistrado, EventosDeInventarios.ReservaCreada, EventosDeInventarios.ReservaConsumida, EventosDeInventarios.ReservaLiberada,
        EventosDeInventarios.TraspasoSolicitado, EventosDeInventarios.TraspasoAutorizado, EventosDeInventarios.TraspasoRechazado, EventosDeInventarios.TraspasoEnviado,
        EventosDeInventarios.TraspasoRecibido, EventosDeInventarios.TraspasoCerrado,
        EventosDeInventarios.AjusteSolicitado, EventosDeInventarios.AjusteAutorizado, EventosDeInventarios.AjusteRechazado,
        EventosDeInventarios.ConteoCerrado, EventosDeInventarios.ConteoAutorizado, EventosDeInventarios.ConteoCancelado,
        EventosDeInventarios.SolicitudRedRegistrada, EventosDeInventarios.SolicitudRedCancelada, EventosDeInventarios.SolicitudRedRechazada,
    ];

    /// <summary>Las tablas que un evento de esa clase puede llevar. Una fila de cualquier otra tabla (la copia de la otra sucursal, por ejemplo) hace que el aplicador no use las filas.</summary>
    internal static IReadOnlyList<string> Permitidas(Clase clase) => clase switch
    {
        Clase.Movimiento => [TablasReplicadas.Libro, TablasReplicadas.Negativo.Nombre, TablasReplicadas.Reserva.Nombre],
        Clase.Reserva => [TablasReplicadas.Reserva.Nombre],
        Clase.Traspaso or Clase.EnvioEnRed or Clase.CierreEnRed => [TablasReplicadas.Traspaso.Nombre, TablasReplicadas.TraspasoLinea.Nombre],
        Clase.Ajuste => [TablasReplicadas.Ajuste.Nombre, TablasReplicadas.AjusteLinea.Nombre],
        Clase.Conteo => [TablasReplicadas.Conteo.Nombre, TablasReplicadas.ConteoLinea.Nombre],
        Clase.RecepcionEnRed => [TablasReplicadas.Recepcion.Nombre, TablasReplicadas.RecepcionLinea.Nombre],
        Clase.SolicitudEnviada => [TablasReplicadas.SolicitudRed.Nombre, TablasReplicadas.SolicitudRedLinea.Nombre],
        Clase.SolicitudRecibida => [TablasReplicadas.SolicitudRecibida.Nombre, TablasReplicadas.SolicitudRecibidaLinea.Nombre],
        _ => [],
    };

    private static Guid? Uno(JsonElement c, string propiedad) =>
        c.ValueKind == JsonValueKind.Object && c.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String && v.TryGetGuid(out var g) ? g : null;

    /// <summary>
    /// Lee las filas que tocó el hecho, ya escritas en la transacción, SOLO de la empresa y de la sucursal que publica: por tabla y en orden de identificador. No sube la versión del
    /// evento. Devuelve también cuántas filas leyó; el tope lo aplica quien publica, sobre el evento entero (DEC-318).
    /// </summary>
    public static async Task<(JsonObject Filas, int Cuantas)> LeerAsync(
        ComandosSql sql, Guid empresaId, Guid sucursalId, string tipo, JsonElement c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var resultado = new JsonObject();
        var cuantas = 0;
        async Task UnaAsync(Tabla tabla, string columna, IReadOnlyCollection<Guid> valores)
        {
            var lista = valores.Distinct().ToList();
            if (lista.Count == 0)
            {
                return;
            }

            var leidas = await sql.ListarAsync(
                tabla.Leer(string.Join(", ", Propias(tabla).Select(x => "t." + x.Nombre)))
                + $" WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.{columna} IN ({string.Join(", ", lista.Select((_, i) => $"@v{i}"))}) ORDER BY t.id",
                l => Fila(tabla, l), ct, [("@e", empresaId), ("@s", sucursalId), .. lista.Select((v, i) => ($"@v{i}", (object?)v))]);
            if (leidas.Count > 0)
            {
                resultado[tabla.Nombre] = new JsonArray([.. leidas.Select(f => (JsonNode)f)]);
                cuantas += leidas.Count;
            }
        }

        var clase = ClaseDe(tipo, c);
        switch (clase)
        {
            case Clase.Movimiento:
                if (Uno(c, "movimientoId") is { } movimiento)
                {
                    await UnaAsync(TablasReplicadas.Movimiento, "id", [movimiento]);
                }

                var negativos = new List<Guid>();
                if (c.TryGetProperty("negativoPendiente", out var creado) && Uno(creado, "negativoId") is { } nuevo)
                {
                    negativos.Add(nuevo);
                }

                if (c.TryGetProperty("negativosRegularizados", out var regularizados) && regularizados.ValueKind == JsonValueKind.Array)
                {
                    negativos.AddRange(regularizados.EnumerateArray().Select(r => Uno(r, "negativoId")).OfType<Guid>());
                }

                await UnaAsync(TablasReplicadas.Negativo, "id", negativos);
                if (c.TryGetProperty("reservaTrasConsumo", out var tras) && tras.ValueKind == JsonValueKind.Object && Uno(c, "reservaId") is { } reserva)
                {
                    await UnaAsync(TablasReplicadas.Reserva, "id", [reserva]);
                }

                break;
            case Clase.Reserva:
                if (Uno(c, "reservaId") is { } consumida)
                {
                    await UnaAsync(TablasReplicadas.Reserva, "id", [consumida]);
                }

                break;
            case Clase.Traspaso or Clase.EnvioEnRed or Clase.CierreEnRed:
                if (Uno(c, "traspasoId") is { } traspaso)
                {
                    await UnaAsync(TablasReplicadas.Traspaso, "id", [traspaso]);
                    await UnaAsync(TablasReplicadas.TraspasoLinea, "traspaso_id", [traspaso]);
                }

                break;
            case Clase.Ajuste:
                if (Uno(c, "ajusteId") is { } ajuste)
                {
                    await UnaAsync(TablasReplicadas.Ajuste, "id", [ajuste]);
                    await UnaAsync(TablasReplicadas.AjusteLinea, "ajuste_id", [ajuste]);
                }

                break;
            case Clase.Conteo:
                if (Uno(c, "conteoId") is { } conteo)
                {
                    await UnaAsync(TablasReplicadas.Conteo, "id", [conteo]);
                    await UnaAsync(TablasReplicadas.ConteoLinea, "conteo_id", [conteo]);
                }

                break;
            case Clase.RecepcionEnRed:
                // Lo que publica el destino es su recepción, nunca el traspaso del origen. La copia entrante (con el costo de envío) no viaja aquí: el evento de recepción no lleva costos (AC-INV-12-29).
                if (Uno(c, "recepcionId") is { } recepcion)
                {
                    await UnaAsync(TablasReplicadas.Recepcion, "id", [recepcion]);
                    await UnaAsync(TablasReplicadas.RecepcionLinea, "recepcion_id", [recepcion]);
                }

                break;
            case Clase.SolicitudEnviada:
                if (Uno(c, "solicitudId") is { } solicitud)
                {
                    await UnaAsync(TablasReplicadas.SolicitudRed, "id", [solicitud]);
                    await UnaAsync(TablasReplicadas.SolicitudRedLinea, "solicitud_id", [solicitud]);
                }

                break;
            case Clase.SolicitudRecibida:
                if (Uno(c, "solicitudId") is { } recibida)
                {
                    await UnaAsync(TablasReplicadas.SolicitudRecibida, "id", [recibida]);
                    await UnaAsync(TablasReplicadas.SolicitudRecibidaLinea, "solicitud_recibida_id", [recibida]);
                }

                break;
            default:
                break;
        }

        return (resultado, cuantas);
    }

    private static readonly string[] PropiedadesDeDocumento = ["conteoId", "ajusteId", "traspasoId", "recepcionId", "solicitudId", "movimientoId", "reservaId"];

    /// <summary>El documento al que se refiere el evento, para la marca de bitácora (vacío si el evento no trae ninguno).</summary>
    internal static Guid DocumentoDe(JsonElement c) =>
        PropiedadesDeDocumento.Select(n => Uno(c, n)).FirstOrDefault(g => g is not null) ?? Guid.Empty;

    /// <summary>Las columnas que viajan: todas menos la empresa y la sucursal, que son las del sobre.</summary>
    internal static IEnumerable<Columna> Propias(Tabla tabla) => tabla.Columnas.Where(c => c.Nombre is not ("empresa_id" or "sucursal_id"));

    private static JsonObject Fila(Tabla tabla, DbDataReader l)
    {
        var fila = new JsonObject();
        var i = 0;
        foreach (var c in Propias(tabla))
        {
            fila[c.Nombre] = l.IsDBNull(i)
                ? null
                : c.Tipo switch
                {
                    'g' => JsonValue.Create(l.GetGuid(i).ToString()),
                    'd' => JsonValue.Create(l.GetDecimal(i)),
                    'n' => JsonValue.Create(Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture)),
                    'f' => JsonValue.Create(ComandosSql.Fecha(l, i)),
                    _ => JsonValue.Create(l.GetString(i)),
                };
            i++;
        }

        return fila;
    }

    /// <summary>El valor de una columna de la fila del evento, con el tipo que espera la base. Un enumerado ya viene con guion bajo; un JSON viene como texto.</summary>
    internal static object? Valor(Columna columna, JsonElement fila)
    {
        if (!fila.TryGetProperty(columna.Nombre, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return columna.Tipo switch
        {
            'g' => v.GetGuid(),
            'e' => Filas.Serpiente(v.GetString()!),
            'd' => v.GetDecimal(),
            'n' => v.ValueKind switch { JsonValueKind.True => 1L, JsonValueKind.False => 0L, _ => v.GetInt64() },
            'f' => Utiles.Truncar(v.GetDateTimeOffset().ToUniversalTime()),
            'j' => v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText(),
            _ => v.GetString(),
        };
    }

    /// <summary>Todas las columnas de la fila como valores de base, con la empresa y la sucursal del sobre (nunca las de la fila).</summary>
    internal static Dictionary<string, object?> Valores(Tabla tabla, JsonElement fila, SobreDeEvento sobre)
    {
        var valores = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var c in Propias(tabla))
        {
            valores[c.Nombre] = Valor(c, fila);
        }

        (valores["empresa_id"], valores["sucursal_id"]) = (sobre.EmpresaId, sobre.SucursalId);
        return valores;
    }
}

/// <summary>
/// Publica los eventos de INV con sus filas (SPEC-SYN-002 §7.3; IT-840): a cada tipo de <see cref="TablasDeInventariosConFilas.TiposConFilas"/> le agrega el campo opcional <c>filas</c>
/// (tabla → filas completas de la sucursal que publica, tal como quedaron en la transacción del hecho), sin subir la versión. Lo registra <c>InventariosModulo</c> solo para el
/// <c>RegistroDeCambios</c>. Si <c>filas</c> pasa del tope, lanza: el hecho no se confirma con un evento truncado.
/// </summary>
public sealed partial class EventosConFilasDeInventarios(
    IEventos eventos, ComandosSql sql, int maximoDeBytes = TablasDeInventariosConFilas.MaximoDeBytes, int maximoDeFilas = TablasDeInventariosConFilas.MaximoDeFilas,
    IBitacora? bitacora = null, ILogger? registro = null, int lineasPorLote = LotesDeInventarios.LineasPorLote, int bytesPorLote = LotesDeInventarios.BytesPorLote) : IEventos
{
    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (!TablasDeInventariosConFilas.TiposConFilas.Contains(evento.Tipo, StringComparer.Ordinal))
        {
            return await eventos.PublicarAsync(evento, cancelacion);
        }

        var cuerpo = JsonNode.Parse(evento.Cuerpo)!.AsObject();
        var documento = TablasDeInventariosConFilas.DocumentoDe(JsonElement.Parse(evento.Cuerpo));
        var (filas, cuantas) = await TablasDeInventariosConFilas.LeerAsync(sql, evento.EmpresaId, evento.SucursalId, evento.Tipo, JsonElement.Parse(evento.Cuerpo), cancelacion);
        cuerpo["filas"] = filas;
        var texto = cuerpo.ToJsonString(RespuestasApi.OpcionesJson);

        // DEC-318 (provisional, Q-006): el tope mide el evento ENTERO (cuerpo más filas). Si lo pasa, el evento viaja sin filas, por la ruta anterior del aplicador, con marca en bitácora y log;
        // el hecho no se rompe. La restauración completa de conteos y ajustes grandes es la división en lotes de IT-876 (docs/iteraciones/IT-876.md, opción (a)).
        var bytes = Encoding.UTF8.GetByteCount(texto);
        if (cuantas > maximoDeFilas || bytes > maximoDeBytes)
        {
            // IT-876 (Q-011): un conteo o un ajuste grande sale en lotes: el principal con las primeras líneas y los complementarios con el resto, todos en la transacción del hecho.
            // Los topes son por lote. Una línea que no cabe sola lanza EventoExcedeElTopeException (inv.evento.filas_excede_el_tope), nunca se trunca.
            if (LotesDeInventarios.EsLotificable(evento.Tipo))
            {
                var partes = LotesDeInventarios.Partir(evento.Tipo, cuerpo, filas, lineasPorLote, bytesPorLote, maximoDeBytes, maximoDeFilas);
                if (bitacora is not null)
                {
                    await bitacora.RegistrarAsync(
                        new EntradaDeBitacora(
                            "inv_evento", documento, "en_lotes", null,
                            new Dictionary<string, object?> { ["tipo"] = evento.Tipo, ["lotes"] = partes.Count, ["filas"] = cuantas, ["bytes"] = bytes }),
                        cancelacion);
                }

                long primera = 0;
                foreach (var (i, parte) in partes.Index())
                {
                    var secuencia = await eventos.PublicarAsync(evento with { Tipo = parte.Tipo, Cuerpo = parte.Cuerpo }, cancelacion);
                    primera = i == 0 ? secuencia : primera;
                }

                return primera;
            }

            if (bitacora is not null)
            {
                await bitacora.RegistrarAsync(
                    new EntradaDeBitacora(
                        "inv_evento", documento, "filas_omitidas", null,
                        new Dictionary<string, object?> { ["tipo"] = evento.Tipo, ["codigo"] = TablasDeInventariosConFilas.CodigoDelTope, ["filas"] = cuantas, ["bytes"] = bytes, ["topeDeFilas"] = maximoDeFilas, ["topeDeBytes"] = maximoDeBytes }),
                    cancelacion);
            }

            if (registro is not null)
            {
                LogFilasOmitidas(registro, evento.Tipo, cuantas, bytes);
            }

            _ = cuerpo.Remove("filas");
            return await eventos.PublicarAsync(evento with { Cuerpo = cuerpo.ToJsonString(RespuestasApi.OpcionesJson) }, cancelacion);
        }

        return await eventos.PublicarAsync(evento with { Cuerpo = texto }, cancelacion);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "inv.evento.filas_excede_el_tope: el evento {Tipo} ({Filas} filas, {Bytes} bytes) viaja sin filas, por la ruta anterior; ver IT-876.")]
    private static partial void LogFilasOmitidas(ILogger registro, string tipo, int filas, int bytes);
}

/// <summary>
/// Comprueba que las <c>filas</c> de un evento de INV dicen lo mismo que su cuerpo (IT-840). El cuerpo sigue siendo el contrato versionado: un evento publicado por la sucursal siempre
/// coincide; si no coincide, o trae una tabla que no le toca (la copia de la otra sucursal), el aplicador ignora las filas y sigue por su ruta de siempre.
/// </summary>
internal static class CoherenciaDeInventariosConFilas
{
    /// <summary>Quién y desde qué terminal: si el sobre los trae, la fila del movimiento debe decir lo mismo; si no coincide, no se usa (cuerpo y sobre mandan). Si el sobre no los trae, los pone la fila.</summary>
    public static bool DelSobre(JsonElement fila, SobreDeEvento sobre)
    {
        static string? Texto(JsonElement f, string n) => f.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static bool Igual(string? enLaFila, Guid? enElSobre) => enElSobre is null || string.Equals(enLaFila, enElSobre.ToString(), StringComparison.OrdinalIgnoreCase);
        return Igual(Texto(fila, "creado_por"), sobre.UsuarioId) && Igual(Texto(fila, "dispositivo_id"), sobre.DispositivoId);
    }

    /// <summary>Las filas del evento si coinciden con el cuerpo y solo traen tablas permitidas; si no, nulo.</summary>
    public static JsonElement? Coherentes(string tipo, JsonElement c)
    {
        if (!TablasDeInventariosConFilas.TiposConFilas.Contains(tipo, StringComparer.Ordinal) || c.ValueKind != JsonValueKind.Object
            || !c.TryGetProperty("filas", out var filas) || filas.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        try
        {
            var clase = TablasDeInventariosConFilas.ClaseDe(tipo, c);
            var permitidas = TablasDeInventariosConFilas.Permitidas(clase);
            if (permitidas.Count == 0 || filas.EnumerateObject().Any(p => !permitidas.Contains(p.Name) || p.Value.ValueKind != JsonValueKind.Array))
            {
                return null;
            }

            var coincide = clase switch
            {
                TablasDeInventariosConFilas.Clase.Movimiento => Movimiento(c, filas),
                TablasDeInventariosConFilas.Clase.Reserva => Reserva(c, filas),
                TablasDeInventariosConFilas.Clase.Traspaso => Documento(c, filas, TablasReplicadas.Traspaso, TablasReplicadas.TraspasoLinea, "traspasoId"),
                TablasDeInventariosConFilas.Clase.Ajuste => Documento(c, filas, TablasReplicadas.Ajuste, TablasReplicadas.AjusteLinea, "ajusteId"),
                TablasDeInventariosConFilas.Clase.Conteo => Documento(c, filas, TablasReplicadas.Conteo, TablasReplicadas.ConteoLinea, "conteoId"),
                TablasDeInventariosConFilas.Clase.EnvioEnRed => EnvioOCierre(c, filas, "enviado"),
                TablasDeInventariosConFilas.Clase.CierreEnRed => EnvioOCierre(c, filas, "cerrado"),
                TablasDeInventariosConFilas.Clase.SolicitudEnviada => Solicitud(c, filas),
                _ => false,
            };
            return coincide ? filas : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    public static List<JsonElement> Lista(JsonElement filas, string tabla) =>
        filas.TryGetProperty(tabla, out var l) && l.ValueKind == JsonValueKind.Array ? [.. l.EnumerateArray()] : [];

    private static bool Movimiento(JsonElement c, JsonElement filas)
    {
        var libro = Lista(filas, TablasReplicadas.Libro);
        if (libro.Count != 1)
        {
            return false;
        }

        var f = libro[0];
        var origen = c.GetProperty("origen");
        return Igual(TablasReplicadas.Movimiento, "id", c, "movimientoId", f, true) && Todas(TablasReplicadas.Movimiento, c, f,
            ("concepto_id", "conceptoId"), ("almacen_id", "almacenId"), ("tipo", "tipo"), ("sentido", "sentido"), ("cantidad", "cantidad"), ("costo_unitario", "costoUnitario"),
            ("existencia_resultante", "existenciaResultante"), ("costo_promedio_resultante", "costoPromedioResultante"), ("compensa_a_id", "compensaAId"), ("reserva_id", "reservaId"),
            ("autorizacion_id", "autorizacionId"), ("motivo_id", "motivoId"), ("observaciones", "observaciones"), ("creado_en", "creadoEn"))
            && Igual(TablasReplicadas.Movimiento, "origen_tipo", origen, "tipo", f, true) && Igual(TablasReplicadas.Movimiento, "origen_id", origen, "documentoId", f, true)
            && Igual(TablasReplicadas.Movimiento, "origen_linea_id", origen, "lineaId", f, true);
    }

    private static bool Reserva(JsonElement c, JsonElement filas)
    {
        var reservas = Lista(filas, TablasReplicadas.Reserva.Nombre);
        if (reservas.Count != 1)
        {
            return false;
        }

        var f = reservas[0];
        var origen = c.GetProperty("origen");
        return Igual(TablasReplicadas.Reserva, "id", c, "reservaId", f, true) && Todas(TablasReplicadas.Reserva, c, f,
            ("concepto_id", "conceptoId"), ("almacen_id", "almacenId"), ("cantidad", "cantidad"), ("cantidad_consumida", "cantidadConsumida"), ("estado", "estado"),
            ("vigente_hasta", "vigenteHasta"), ("version", "version"))
            && Igual(TablasReplicadas.Reserva, "origen_tipo", origen, "tipo", f, true) && Igual(TablasReplicadas.Reserva, "origen_id", origen, "documentoId", f, true)
            && Igual(TablasReplicadas.Reserva, "origen_linea_id", origen, "lineaId", f, true);
    }

    /// <summary>Foto de documento: cada columna que el cuerpo trae debe ser igual a la de la fila; las líneas, las mismas por identificador.</summary>
    private static bool Documento(JsonElement c, JsonElement filas, Tabla cabecera, Tabla detalle, string propiedadId)
    {
        var cabeceras = Lista(filas, cabecera.Nombre);
        if (cabeceras.Count != 1 || !Igual(cabecera, "id", c, propiedadId, cabeceras[0], true))
        {
            return false;
        }

        foreach (var columna in TablasDeInventariosConFilas.Propias(cabecera).Where(x => x.Nombre != "id"))
        {
            if (c.TryGetProperty(Nombres.Camel(columna.Nombre), out _) && !Igual(cabecera, columna.Nombre, c, Nombres.Camel(columna.Nombre), cabeceras[0], false))
            {
                return false;
            }
        }

        var lineasDelCuerpo = c.GetProperty("lineas").EnumerateArray().ToList();
        var lineas = Lista(filas, detalle.Nombre);
        if (lineas.Count != lineasDelCuerpo.Count)
        {
            return false;
        }

        foreach (var l in lineasDelCuerpo)
        {
            var fila = lineas.SingleOrDefault(x => string.Equals(x.GetProperty("id").GetString(), l.GetProperty("lineaId").GetString(), StringComparison.OrdinalIgnoreCase));
            if (fila.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (var columna in TablasDeInventariosConFilas.Propias(detalle).Where(x => x.Nombre != "id"))
            {
                if (l.TryGetProperty(Nombres.Camel(columna.Nombre), out _) && !Igual(detalle, columna.Nombre, l, Nombres.Camel(columna.Nombre), fila, false))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Envío y cierre entre sucursales: la fila del traspaso del origen y sus líneas, con lo que el cuerpo dice.</summary>
    private static bool EnvioOCierre(JsonElement c, JsonElement filas, string estado)
    {
        var traspasos = Lista(filas, TablasReplicadas.Traspaso.Nombre);
        if (traspasos.Count != 1)
        {
            return false;
        }

        var t = traspasos[0];
        var enviado = estado == "enviado";
        if (!Igual(TablasReplicadas.Traspaso, "id", c, "traspasoId", t, true) || !Igual(TablasReplicadas.Traspaso, "estado", c, "estado", t, true)
            || t.GetProperty("estado").GetString() != estado || !Igual(TablasReplicadas.Traspaso, "solicitud_id", c, "solicitudId", t, false))
        {
            return false;
        }

        if (enviado
            ? !Igual(TablasReplicadas.Traspaso, "sucursal_destino_id", c, "sucursalDestinoId", t, true) || !Igual(TablasReplicadas.Traspaso, "folio", c, "folio", t, true)
                || !Igual(TablasReplicadas.Traspaso, "enviado_en", c, "enviadoEn", t, true)
            : !Igual(TablasReplicadas.Traspaso, "cerrado_en", c, "cerradoEn", t, true) || !Igual(TablasReplicadas.Traspaso, "ajuste_id", c, "ajusteId", t, false))
        {
            return false;
        }

        var lineasDelCuerpo = c.GetProperty("lineas").EnumerateArray().ToList();
        var lineas = Lista(filas, TablasReplicadas.TraspasoLinea.Nombre);
        if (lineas.Count != lineasDelCuerpo.Count)
        {
            return false;
        }

        foreach (var l in lineasDelCuerpo)
        {
            var fila = lineas.SingleOrDefault(x => string.Equals(x.GetProperty("id").GetString(), l.GetProperty("lineaId").GetString(), StringComparison.OrdinalIgnoreCase));
            if (fila.ValueKind != JsonValueKind.Object || !Igual(TablasReplicadas.TraspasoLinea, "concepto_id", l, "conceptoId", fila, true)
                || !Igual(TablasReplicadas.TraspasoLinea, "traspaso_id", c, "traspasoId", fila, true))
            {
                return false;
            }

            var iguales = enviado
                ? Igual(TablasReplicadas.TraspasoLinea, "cantidad_enviada", l, "cantidadEnviada", fila, true) && Igual(TablasReplicadas.TraspasoLinea, "costo_envio", l, "costoEnvio", fila, true)
                    && Igual(TablasReplicadas.TraspasoLinea, "cantidad_solicitada", l, "cantidadSolicitada", fila, true)
                : Igual(TablasReplicadas.TraspasoLinea, "cantidad_enviada", l, "cantidadEnviada", fila, true) && Igual(TablasReplicadas.TraspasoLinea, "cantidad_recibida", l, "cantidadRecibida", fila, true)
                    && Igual(TablasReplicadas.TraspasoLinea, "cantidad_danada", l, "cantidadDanada", fila, true);
            if (!iguales)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Solicitud registrada o cancelada, publicada por quien la hizo: su fila y sus líneas (producto y cantidad).</summary>
    private static bool Solicitud(JsonElement c, JsonElement filas)
    {
        var solicitudes = Lista(filas, TablasReplicadas.SolicitudRed.Nombre);
        if (solicitudes.Count != 1)
        {
            return false;
        }

        var s = solicitudes[0];
        if (!Igual(TablasReplicadas.SolicitudRed, "id", c, "solicitudId", s, true) || !Igual(TablasReplicadas.SolicitudRed, "folio", c, "folio", s, true)
            || !Igual(TablasReplicadas.SolicitudRed, "sucursal_origen_id", c, "sucursalOrigenId", s, true) || !Igual(TablasReplicadas.SolicitudRed, "almacen_destino_id", c, "almacenDestinoId", s, true))
        {
            return false;
        }

        var lineasDelCuerpo = c.GetProperty("lineas").EnumerateArray().ToList();
        var lineas = Lista(filas, TablasReplicadas.SolicitudRedLinea.Nombre);
        return lineas.Count == lineasDelCuerpo.Count && lineas.All(f => Igual(TablasReplicadas.SolicitudRedLinea, "solicitud_id", c, "solicitudId", f, true)) && lineasDelCuerpo.All(l => lineas.Any(f =>
            Igual(TablasReplicadas.SolicitudRedLinea, "concepto_id", l, "conceptoId", f, true) && Igual(TablasReplicadas.SolicitudRedLinea, "cantidad", l, "cantidad", f, true)));
    }

    private static bool Todas(Tabla tabla, JsonElement cuerpo, JsonElement fila, params (string Columna, string Propiedad)[] pares) =>
        pares.All(p => Igual(tabla, p.Columna, cuerpo, p.Propiedad, fila, false));

    /// <summary>
    /// Obligatorio: debe estar en el cuerpo. Opcional: ausente es lo mismo que nulo. Los identificadores se comparan sin mayúsculas ni minúsculas, los enumerados en su forma con guion
    /// bajo, los decimales por valor y las horas por instante al milisegundo.
    /// </summary>
    private static bool Igual(Tabla tabla, string columna, JsonElement cuerpo, string propiedad, JsonElement fila, bool obligatorio)
    {
        var tipo = tabla.Columna(columna).Tipo;
        var enCuerpo = cuerpo.TryGetProperty(propiedad, out var a) && a.ValueKind != JsonValueKind.Null;
        var enFila = fila.TryGetProperty(columna, out var b) && b.ValueKind != JsonValueKind.Null;
        if (obligatorio && !cuerpo.TryGetProperty(propiedad, out _))
        {
            return false;
        }

        if (!enCuerpo || !enFila)
        {
            return enCuerpo == enFila;
        }

        return tipo switch
        {
            'g' => string.Equals(a.GetString(), b.GetString(), StringComparison.OrdinalIgnoreCase),
            'd' => a.GetDecimal() == b.GetDecimal(),
            'n' => Entero(a) == Entero(b),
            'f' => Utiles.Truncar(a.GetDateTimeOffset().ToUniversalTime()) == Utiles.Truncar(b.GetDateTimeOffset().ToUniversalTime()),
            'e' => Plataforma.Inventarios.Aplicacion.Sincronizacion.Filas.Serpiente(a.GetString()!) == Plataforma.Inventarios.Aplicacion.Sincronizacion.Filas.Serpiente(b.GetString()!),
            'j' => JsonNode.DeepEquals(JsonNode.Parse(a.ValueKind == JsonValueKind.String ? a.GetString()! : a.GetRawText()), JsonNode.Parse(b.ValueKind == JsonValueKind.String ? b.GetString()! : b.GetRawText())),
            _ => a.GetString() == b.GetString() || Plataforma.Inventarios.Aplicacion.Sincronizacion.Filas.Serpiente(a.GetString()!) == b.GetString(),
        };
    }

    private static long Entero(JsonElement e) => e.ValueKind switch { JsonValueKind.True => 1L, JsonValueKind.False => 0L, _ => e.GetInt64() };
}

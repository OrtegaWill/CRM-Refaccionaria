using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion.Sincronizacion;

/// <summary>
/// Las tablas de POS que viajan en <c>filas</c> y qué filas toca cada evento (SPEC-SYN-002 §7.3 «regla del evento completo»; IT-833). Las usan la sucursal, al publicar, y el
/// central, al aplicar: las dos vías leen la misma lista de columnas. <c>empresa_id</c> no viaja en la fila (es la del sobre); las columnas generadas tampoco. Los importes se
/// copian tal como están guardados: el central nunca los recalcula.
/// <para><b>Lo que no viaja todavía</b>: las copias de abonos y anticipos cobrados y las ventas en espera no tienen evento propio (cambio de especificación, ficha posterior).</para>
/// </summary>
public static class TablasDeCajaReplicadas
{
    /// <summary>Columna: <c>g</c> identificador, <c>t</c> texto, <c>d</c> decimal, <c>n</c> entero, <c>b</c> sí o no, <c>f</c> fecha y hora universal.</summary>
    public sealed record Columna(string Nombre, char Tipo);

    public sealed record Tabla(string Nombre, Columna[] Columnas)
    {
        public Columna Col(string nombre) => Columnas.Single(c => c.Nombre == nombre);
    }

    /// <summary>Bytes UTF-8 como máximo del JSON de <c>filas</c> de un evento: el mismo tope con que el central lo revisa (IT-680).</summary>
    public const int MaximoDeBytes = 1024 * 1024;

    /// <summary>Filas como máximo en <c>filas</c> de un evento (suma de todas sus listas), como en el central (IT-680).</summary>
    public const int MaximoDeFilas = 5_000;

    public const string CodigoDeTope = "pos.evento.filas_excede_el_tope";

    public const string CodigoSinFilaRaiz = "pos.evento.filas_sin_la_fila_del_hecho";

    private const string Creacion = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Auditoria = Creacion + " actualizado_en:f actualizado_por:g version:n";

    private static Columna[] Columnas(string texto) =>
        [.. texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))];

    public static readonly Tabla Caja = new("pos_caja", Columnas("id:g sucursal_id:g clave:t nombre:t pc_id:g activa:b" + Auditoria));

    public static readonly Tabla Turno = new(
        "pos_turno", Columnas("id:g sucursal_id:g caja_id:g usuario_id:g estado:t abierto_en:f cerrado_en:f fondo_inicial:d reaperturas:n" + Auditoria));

    public static readonly Tabla Movimiento = new(
        "pos_movimiento_caja", Columnas("id:g sucursal_id:g turno_id:g tipo:t importe:d motivo_id:g observaciones:t" + Creacion));

    public static readonly Tabla Corte = new(
        "pos_corte",
        Columnas(
            "id:g sucursal_id:g turno_id:g tipo:t estado:t diferencia_total:d tolerancia:d autorizacion_id:g declaraciones:n observaciones:t motivo:t anulado_por:g anulado_en:f "
            + "anulado_motivo:t" + Auditoria));

    public static readonly Tabla CorteForma = new(
        "pos_corte_forma", Columnas("id:g sucursal_id:g corte_id:g forma_pago_id:t declarado:d esperado:d diferencia:d"));

    /// <summary>Corte a ciegas: el arqueo no publica el esperado ni la diferencia, ni siquiera como nulos (SPEC-POS-001 §5.1; BR-POS-003). El central los deja nulos, como en el origen.</summary>
    public static readonly Tabla CorteDeArqueo = new(
        "pos_corte", Columnas("id:g sucursal_id:g turno_id:g tipo:t estado:t autorizacion_id:g declaraciones:n observaciones:t motivo:t anulado_por:g anulado_en:f anulado_motivo:t" + Auditoria));

    public static readonly Tabla FormaDeArqueo = new("pos_corte_forma", Columnas("id:g sucursal_id:g corte_id:g forma_pago_id:t declarado:d"));

    public static readonly Tabla CorteIntento = new(
        "pos_corte_intento", Columnas("id:g sucursal_id:g turno_id:g valor_solicitado:d huella_declaracion:g creado_en:f creado_por:g"));

    public static readonly Tabla Pago = new(
        "pos_pago", Columnas("id:g sucursal_id:g turno_id:g forma_pago_id:t importe:d cambio:d referencia:t estado:t pagado_tipo:t pagado_id:g compensa_a_id:g" + Creacion));

    /// <summary>Cada tipo con filas, con su tabla raíz (la del hecho) y las tablas que puede traer.</summary>
    public static readonly IReadOnlyDictionary<string, (Tabla Raiz, Tabla[] Permitidas)> PorTipo = new Dictionary<string, (Tabla, Tabla[])>(StringComparer.Ordinal)
    {
        [EventosDeCaja.CajaRegistrada] = (Caja, [Caja]),
        [EventosDeCaja.CajaActualizada] = (Caja, [Caja]),
        [EventosDeCaja.TurnoAbierto] = (Turno, [Turno]),
        [EventosDeCaja.TurnoCerrado] = (Turno, [Turno, Corte, CorteForma, CorteIntento]),
        [EventosDeCaja.TurnoReabierto] = (Turno, [Turno, Corte]),
        [EventosDeCaja.MovimientoRegistrado] = (Movimiento, [Movimiento]),
        [EventosDeCaja.ArqueoRegistrado] = (Corte, [Corte, CorteForma]),
        [EventosDeCaja.PagoRegistrado] = (Pago, [Pago]),
        [EventosDeCaja.PagoDevuelto] = (Pago, [Pago]),
    };

    public static IReadOnlyList<string> TiposConFilas { get; } = [.. PorTipo.Keys];

    /// <summary>El identificador de la fila del hecho en el cuerpo del evento (<c>cajaId</c>, <c>turnoId</c>, <c>movimientoId</c>, <c>arqueoId</c> o <c>pagoId</c>).</summary>
    private static Guid? IdDelHecho(string tipo, JsonElement cuerpo)
    {
        var propiedad = tipo switch
        {
            EventosDeCaja.CajaRegistrada or EventosDeCaja.CajaActualizada => "cajaId",
            EventosDeCaja.TurnoAbierto or EventosDeCaja.TurnoCerrado or EventosDeCaja.TurnoReabierto => "turnoId",
            EventosDeCaja.MovimientoRegistrado => "movimientoId",
            EventosDeCaja.ArqueoRegistrado => "arqueoId",
            _ => "pagoId",
        };
        return cuerpo.ValueKind == JsonValueKind.Object && cuerpo.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetGuid() : null;
    }

    private static Guid? Anidado(JsonElement cuerpo, string propiedad, string interna) =>
        cuerpo.TryGetProperty(propiedad, out var o) && o.ValueKind == JsonValueKind.Object && o.TryGetProperty(interna, out var v) && v.ValueKind == JsonValueKind.String ? v.GetGuid() : null;

    /// <summary>Las filas que tocó el hecho, ya escritas en la transacción: por tabla y en orden. Nulo si el tipo no lleva filas o el cuerpo no trae su identificador.</summary>
    public static async Task<JsonObject?> LeerAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, string tipo, JsonElement cuerpo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (!PorTipo.TryGetValue(tipo, out var definicion) || IdDelHecho(tipo, cuerpo) is not { } id)
        {
            return null;
        }

        var resultado = new JsonObject();
        async Task<int> AgregarAsync(Tabla tabla, string donde, params (string, object?)[] parametros)
        {
            var filas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", tabla.Columnas.Select(c => c.Nombre))} FROM {tabla.Nombre} WHERE empresa_id = @e AND sucursal_id = @s AND {donde} ORDER BY id",
                l => (JsonNode)Fila(tabla, l), ct, [("@e", empresaId), ("@s", sucursalId), .. parametros]);
            if (filas.Count > 0)
            {
                resultado[tabla.Nombre] = new JsonArray([.. filas]);
            }

            return filas.Count;
        }

        Guid? corte = null;
        switch (tipo)
        {
            case EventosDeCaja.TurnoCerrado:
                corte = cuerpo.TryGetProperty("corteId", out var c) && c.ValueKind == JsonValueKind.String ? c.GetGuid() : null;
                _ = await AgregarAsync(Turno, "id = @i", ("@i", id));
                if (corte is { } vigente)
                {
                    _ = await AgregarAsync(Corte, "id = @i", ("@i", vigente));
                    _ = await AgregarAsync(CorteForma, "corte_id = @i", ("@i", vigente));
                }

                _ = await AgregarAsync(CorteIntento, "turno_id = @i", ("@i", id));
                break;
            case EventosDeCaja.TurnoReabierto:
                _ = await AgregarAsync(Turno, "id = @i", ("@i", id));
                if (Anidado(cuerpo, "corteAnulado", "corteId") is { } anulado)
                {
                    _ = await AgregarAsync(Corte, "id = @i", ("@i", anulado));
                }

                break;
            case EventosDeCaja.ArqueoRegistrado:
                _ = await AgregarAsync(CorteDeArqueo, "id = @i", ("@i", id));
                _ = await AgregarAsync(FormaDeArqueo, "corte_id = @i", ("@i", id));
                break;
            default:
                _ = await AgregarAsync(definicion.Raiz, "id = @i", ("@i", id));
                break;
        }

        // Un hecho sin su fila es un defecto de quien publica antes de escribir: se dice, no se publica a medias.
        if (!resultado.TryGetPropertyValue(definicion.Raiz.Nombre, out var raiz) || raiz is not JsonArray { Count: > 0 })
        {
            throw new InvalidOperationException($"{CodigoSinFilaRaiz}: {tipo} se publicó sin su fila en {definicion.Raiz.Nombre}.");
        }

        return resultado;
    }

    /// <summary>Las columnas de la tabla, en su orden, como fila JSON.</summary>
    public static JsonObject Fila(Tabla tabla, DbDataReader l)
    {
        ArgumentNullException.ThrowIfNull(tabla);
        ArgumentNullException.ThrowIfNull(l);
        var fila = new JsonObject();
        for (var i = 0; i < tabla.Columnas.Length; i++)
        {
            var c = tabla.Columnas[i];
            fila[c.Nombre] = l.IsDBNull(i)
                ? null
                : c.Tipo switch
                {
                    'g' => JsonValue.Create(l.GetGuid(i).ToString()),
                    'd' => JsonValue.Create(l.GetDecimal(i)),
                    'n' => JsonValue.Create(Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture)),
                    'b' => JsonValue.Create(Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture) != 0),
                    'f' => JsonValue.Create(ComandosSql.Fecha(l, i)),
                    _ => JsonValue.Create(l.GetString(i)),
                };
        }

        return fila;
    }

    /// <summary>El valor de una columna de la fila del evento, con el tipo que espera la base.</summary>
    public static object? Valor(Columna columna, JsonElement fila)
    {
        ArgumentNullException.ThrowIfNull(columna);
        if (!fila.TryGetProperty(columna.Nombre, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return columna.Tipo switch
        {
            'g' => v.GetGuid(),
            'd' => v.GetDecimal(),
            'n' => v.GetInt64(),
            'b' => v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.Number && v.GetInt32() != 0),
            'f' => Utiles.Truncar(v.GetDateTimeOffset().ToUniversalTime()),
            _ => v.GetString(),
        };
    }

    /// <summary>Falla con un mensaje claro si <c>filas</c> pasa del tope (no se trunca): filas contadas en todas sus listas y bytes UTF-8 del JSON.</summary>
    public static void ValidarTope(string tipo, JsonObject filas)
    {
        ArgumentNullException.ThrowIfNull(filas);
        var cuantas = filas.Sum(t => t.Value is JsonArray a ? (long)a.Count : 0);
        var bytes = Encoding.UTF8.GetByteCount(filas.ToJsonString(RespuestasApi.OpcionesJson));
        if (cuantas > MaximoDeFilas || bytes > MaximoDeBytes)
        {
            throw new EventoDeCajaExcedeElTopeException(string.Create(
                CultureInfo.InvariantCulture, $"{CodigoDeTope}: {tipo} lleva {cuantas} filas y {bytes} bytes; el tope es {MaximoDeFilas} filas y {MaximoDeBytes} bytes."));
        }
    }
}

/// <summary>
/// Publica los eventos de POS con sus filas (SPEC-SYN-002 §7.3; IT-833): a cada tipo de <see cref="TablasDeCajaReplicadas.TiposConFilas"/> le agrega el campo opcional
/// <c>filas</c> (tabla → filas completas, tal como quedaron en la transacción del hecho: se lee con la misma conexión, después de escribir y antes de confirmar), sin subir la
/// versión. Lo registra <c>CajaModulo</c> solo para el <c>RegistroDeCambios</c> de POS. Si <c>filas</c> pasa del tope de 1 MiB o 5,000 filas, la operación falla con un error
/// claro y no se trunca.
/// </summary>
public sealed class EventosConFilasDeCaja(IEventos eventos, ComandosSql sql) : IEventos
{
    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (!TablasDeCajaReplicadas.TiposConFilas.Contains(evento.Tipo, StringComparer.Ordinal))
        {
            return await eventos.PublicarAsync(evento, cancelacion);
        }

        var cuerpo = JsonNode.Parse(evento.Cuerpo)!.AsObject();
        var filas = await TablasDeCajaReplicadas.LeerAsync(sql, evento.EmpresaId, evento.SucursalId, evento.Tipo, JsonElement.Parse(evento.Cuerpo), cancelacion);
        if (filas is null)
        {
            return await eventos.PublicarAsync(evento, cancelacion);
        }

        TablasDeCajaReplicadas.ValidarTope(evento.Tipo, filas);
        cuerpo["filas"] = filas;
        return await eventos.PublicarAsync(evento with { Cuerpo = cuerpo.ToJsonString(RespuestasApi.OpcionesJson) }, cancelacion);
    }
}

/// <summary>El evento de POS con <c>filas</c> pasa del tope (IT-833b; SPEC-SYN-002 §7.3). Es una regla de dominio: responde 422 <c>regla-negocio</c>, no 500.</summary>
public sealed class EventoDeCajaExcedeElTopeException(string mensaje)
    : ReglaDeDominioException(new ErrorRegla(TablasDeCajaReplicadas.CodigoDeTope, mensaje));

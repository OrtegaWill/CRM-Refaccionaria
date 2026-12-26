using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>
/// Las tablas de CAT que viajan en <c>filas</c> y qué filas toca cada evento (SPEC-SYN-002 §7.3 «regla del evento completo»; IT-832). Las usan la sucursal, al publicar, y el
/// central, al aplicar: las dos vías leen la misma lista de columnas. <c>empresa_id</c> no viaja en la fila (es la del sobre); las columnas generadas tampoco. De la revisión
/// del alta urgente solo viajan <c>revision_estado</c> y <c>alta_sucursal_id</c>: <c>revision_motivo</c>, <c>revisado_por</c> y <c>revisado_en</c> los pone solo el central.
/// <para><b>Precios.</b> Además de la fila del evento viajan sus vecinas de la misma llave que el hecho cambió: la que cerró (<c>vigente_hasta</c> igual al inicio de la nueva) y la que
/// una cancelación reabrió (mismo cierre que la cancelada). Así el central deja el mismo estado sin recalcular vigencias.</para>
/// </summary>
public static class TablasDeCatalogoReplicadas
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

    public const string CodigoDeTope = "cat.evento.filas_excede_el_tope";

    private const string Creacion = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Auditoria = Creacion + " actualizado_en:f actualizado_por:g version:n";

    private static Columna[] Columnas(string texto) =>
        [.. texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))];

    public static readonly Tabla Concepto = new(
        "cat_concepto",
        Columnas(
            "id:g tipo:t codigo:t nombre:t descripcion:t categoria_id:g marca_id:g unidad_medida_id:g maneja_existencias:b costo_referencia:d estado:t sustituto_id:g "
            + "revision_estado:t alta_sucursal_id:g" + Auditoria));

    public static readonly Tabla Codigo = new("cat_codigo", Columnas("id:g concepto_id:g valor:t tipo:t" + Auditoria));

    public static readonly Tabla ConceptoImpuesto = new("cat_concepto_impuesto", Columnas("id:g concepto_id:g impuesto_id:g" + Auditoria));

    public static readonly Tabla Precio = new(
        "cat_precio",
        Columnas(
            "id:g concepto_id:g lista_precio_id:g importe:d vigente_desde:f vigente_hasta:f estado:t motivo:t cancelado_en:f cancelado_por:g motivo_cancelacion:t" + Auditoria));

    public static readonly Tabla PrecioSucursal = new(
        "cat_precio_sucursal",
        Columnas(
            "id:g sucursal_id:g concepto_id:g lista_precio_id:g importe:d vigente_desde:f vigente_hasta:f estado:t motivo:t autorizacion_id:g cancelado_en:f cancelado_por:g "
            + "motivo_cancelacion:t" + Auditoria));

    public static readonly IReadOnlyList<string> TiposConFilas = [EventosDeCatalogo.ConceptoCreado, EventosDeCatalogo.PrecioCambiado, EventosDeCatalogo.PrecioSucursalCambiado];

    /// <summary>Las filas que tocó el hecho, ya escritas en la transacción: por tabla y en orden. Nulo si el tipo no lleva filas o el cuerpo no trae su identificador.</summary>
    public static async Task<JsonObject?> LeerAsync(ComandosSql sql, Guid empresaId, string tipo, JsonElement cuerpo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (cuerpo.ValueKind != JsonValueKind.Object || !cuerpo.TryGetProperty("id", out var propiedad) || propiedad.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var id = propiedad.GetGuid();
        var resultado = new JsonObject();
        async Task AgregarAsync(Tabla tabla, string donde, params (string, object?)[] parametros)
        {
            var filas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", tabla.Columnas.Select(c => c.Nombre))} FROM {tabla.Nombre} WHERE empresa_id = @e AND {donde} ORDER BY id",
                l => (JsonNode)Fila(tabla, l), ct, [("@e", empresaId), .. parametros]);
            if (filas.Count > 0)
            {
                resultado[tabla.Nombre] = new JsonArray([.. filas]);
            }
        }

        if (tipo == EventosDeCatalogo.ConceptoCreado)
        {
            await AgregarAsync(Concepto, "id = @i", ("@i", id));
            await AgregarAsync(Codigo, "concepto_id = @i", ("@i", id));
            await AgregarAsync(ConceptoImpuesto, "concepto_id = @i", ("@i", id));
        }
        else if (tipo == EventosDeCatalogo.PrecioCambiado)
        {
            await AgregarAsync(
                Precio,
                "(id = @i OR id IN (SELECT n.id FROM cat_precio n "
                + "JOIN cat_precio e ON e.id = @i AND e.empresa_id = @e AND e.concepto_id = n.concepto_id AND e.lista_precio_id = n.lista_precio_id AND n.id <> e.id "
                + "AND (n.vigente_hasta = e.vigente_desde OR (n.estado = 'activo' AND n.vigente_desde < e.vigente_desde AND n.vigente_hasta <=> e.vigente_hasta))))",
                ("@i", id));
        }
        else if (tipo == EventosDeCatalogo.PrecioSucursalCambiado)
        {
            await AgregarAsync(
                PrecioSucursal,
                "(id = @i OR id IN (SELECT n.id FROM cat_precio_sucursal n "
                + "JOIN cat_precio_sucursal e ON e.id = @i AND e.empresa_id = @e AND e.sucursal_id = n.sucursal_id AND e.concepto_id = n.concepto_id AND e.lista_precio_id = n.lista_precio_id "
                + "AND n.id <> e.id AND (n.vigente_hasta = e.vigente_desde OR (n.estado = 'activo' AND n.vigente_desde < e.vigente_desde AND n.vigente_hasta <=> e.vigente_hasta))))",
                ("@i", id));
        }
        else
        {
            return null;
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
            throw new EventoDeCatalogoExcedeElTopeException(string.Create(
                CultureInfo.InvariantCulture, $"{CodigoDeTope}: {tipo} lleva {cuantas} filas y {bytes} bytes; el tope es {MaximoDeFilas} filas y {MaximoDeBytes} bytes."));
        }
    }
}

/// <summary>
/// Publica los eventos de CAT con sus filas (SPEC-SYN-002 §7.3; IT-832): a cada tipo de <see cref="TablasDeCatalogoReplicadas.TiposConFilas"/> le agrega el campo opcional
/// <c>filas</c> (tabla → filas completas, tal como quedaron en la transacción del hecho), sin subir la versión. Lo registra <c>CatalogoModulo</c> solo para el
/// <c>RegistroDeCambios</c> de CAT. Si <c>filas</c> pasa del tope de 1 MiB o 5,000 filas, la operación falla con un error claro y no se trunca.
/// </summary>
public sealed class EventosConFilasDeCatalogo(IEventos eventos, ComandosSql sql) : IEventos
{
    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (!TablasDeCatalogoReplicadas.TiposConFilas.Contains(evento.Tipo, StringComparer.Ordinal))
        {
            return await eventos.PublicarAsync(evento, cancelacion);
        }

        var cuerpo = JsonNode.Parse(evento.Cuerpo)!.AsObject();
        var filas = await TablasDeCatalogoReplicadas.LeerAsync(sql, evento.EmpresaId, evento.Tipo, JsonElement.Parse(evento.Cuerpo), cancelacion);
        if (filas is null)
        {
            return await eventos.PublicarAsync(evento, cancelacion);
        }

        TablasDeCatalogoReplicadas.ValidarTope(evento.Tipo, filas);
        cuerpo["filas"] = filas;
        return await eventos.PublicarAsync(evento with { Cuerpo = cuerpo.ToJsonString(RespuestasApi.OpcionesJson) }, cancelacion);
    }
}

/// <summary>El evento de CAT con sus filas pasa del tope: error de dominio (422 con su código), no un 500 (SPEC-SYN-002 §7.3; IT-832).</summary>
public sealed class EventoDeCatalogoExcedeElTopeException(string mensaje) : ReglaDeDominioException(new ErrorRegla(TablasDeCatalogoReplicadas.CodigoDeTope, mensaje))
{
    public string Codigo => Error.Codigo;
}

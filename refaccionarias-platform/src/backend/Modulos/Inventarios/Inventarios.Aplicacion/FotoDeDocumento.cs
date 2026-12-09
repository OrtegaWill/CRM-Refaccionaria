using System.Data.Common;
using System.Text.Json;
using Plataforma.Compartido.Datos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// El cuerpo de los eventos de traspasos, ajustes y conteos: la foto completa del documento y de todas sus líneas, leída de las filas ya guardadas dentro de la
/// transacción, justo al publicar (catalogo-api §7, «evento completo»; SPEC-SYN-002 §13.3; DEC-139). Quien lo recibe no consulta nada más. Lleva costos: ningún evento
/// se expone por HTTP. Cantidades y costos van con cuatro decimales, los enumerados en camelCase y las horas en tiempo universal; lo que no tiene valor viaja en <c>null</c>.
/// La empresa y la sucursal van en el sobre del evento.
/// </summary>
internal static class FotoDeDocumento
{
    private static readonly HashSet<string> Enumerados = new(StringComparer.Ordinal) { "estado", "clase", "tipo", "resolucion" };
    private static readonly HashSet<string> Json = new(StringComparer.Ordinal) { "concepto_ids", "contado_por" };

    public static Task<Dictionary<string, object?>> TraspasoAsync(ComandosSql sql, Actor actor, Guid id, CancellationToken cancelacion) =>
        LeerAsync(
            sql, actor, id, "traspasoId",
            "SELECT id, folio, almacen_origen_id, almacen_destino_id, sucursal_destino_id, solicitud_id, estado, motivo, solicitado_por, solicitado_en, autorizado_por, autorizado_en, rechazado_por, rechazado_en, "
            + "rechazo_motivo, enviado_por, enviado_en, cerrado_por, cerrado_en, ajuste_id, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version FROM inv_traspaso",
            "SELECT id, concepto_id, cantidad_solicitada, cantidad_enviada, cantidad_recibida, cantidad_danada, cantidad_liberada, costo_envio, creado_en FROM inv_traspaso_linea WHERE traspaso_id = @id",
            cancelacion);

    public static Task<Dictionary<string, object?>> AjusteAsync(ComandosSql sql, Actor actor, Guid id, CancellationToken cancelacion) =>
        LeerAsync(
            sql, actor, id, "ajusteId",
            "SELECT id, folio, clase, almacen_id, motivo_id, observaciones, estado, conteo_id, traspaso_id, solicitado_por, solicitado_en, autorizado_por, autorizado_en, autoautorizada, "
            + "resolucion_motivo, autorizacion_id, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version FROM inv_ajuste",
            "SELECT id, concepto_id, sentido, cantidad, costo_unitario, movimiento_id, creado_en FROM inv_ajuste_linea WHERE ajuste_id = @id",
            cancelacion);

    public static Task<Dictionary<string, object?>> ConteoAsync(ComandosSql sql, Actor actor, Guid id, CancellationToken cancelacion) =>
        LeerAsync(
            sql, actor, id, "conteoId",
            "SELECT id, folio, almacen_id, tipo, ubicacion_id, concepto_ids, estado, abierto_por, abierto_en, cerrado_por, cerrado_en, autorizado_por, autorizado_en, cancelado_por, cancelado_en, "
            + "cancelacion_motivo, ajuste_id, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version FROM inv_conteo",
            "SELECT id, concepto_id, ubicacion_id, cantidad_contada, no_contado, existencia_foto, movimientos_durante, diferencia, contado_por, resolucion, creado_en, actualizado_en "
            + "FROM inv_conteo_linea WHERE conteo_id = @id",
            cancelacion);

    private static async Task<Dictionary<string, object?>> LeerAsync(
        ComandosSql sql, Actor actor, Guid id, string nombreDelId, string documento, string lineas, CancellationToken cancelacion)
    {
        (string, object?)[] parametros = [("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)];
        var cuerpo = await sql.PrimeroAsync(documento + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => Fila(l, nombreDelId), cancelacion, parametros)
            ?? throw new InvalidOperationException("El documento del evento no existe en la operación que lo publica.");

        // Orden total y estable de las líneas: el mismo evento, las mismas líneas en el mismo orden.
        cuerpo["lineas"] = await sql.ListarAsync(lineas + " AND empresa_id = @e AND sucursal_id = @s ORDER BY id", l => Fila(l, "lineaId"), cancelacion, parametros);
        return cuerpo;
    }

    private static Dictionary<string, object?> Fila(DbDataReader lector, string nombreDelId)
    {
        var fila = new Dictionary<string, object?>(lector.FieldCount, StringComparer.Ordinal);
        for (var i = 0; i < lector.FieldCount; i++)
        {
            var columna = lector.GetName(i);
            object? valor = lector.IsDBNull(i) ? null : lector.GetValue(i);
            fila[columna == "id" ? nombreDelId : Nombres.Camel(columna)] = valor switch
            {
                null => null,
                decimal d => Utiles.Cuatro(d),
                DateTime f => new DateTimeOffset(DateTime.SpecifyKind(f, DateTimeKind.Utc)),
                string t when Enumerados.Contains(columna) => Nombres.Camel(t),
                string t when Json.Contains(columna) => LeerJson(t),
                _ => valor,
            };
        }

        return fila;
    }

    private static JsonElement LeerJson(string texto)
    {
        using var documento = JsonDocument.Parse(texto);
        return documento.RootElement.Clone();
    }
}

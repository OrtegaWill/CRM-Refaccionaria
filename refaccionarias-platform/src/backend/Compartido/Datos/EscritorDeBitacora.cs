using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Plataforma.Compartido.Datos;

/// <summary>
/// La única escritura de <c>core_bitacora</c>: una inserción dentro de la transacción de la operación (BR-CORE-012). La usan el
/// interceptor de la capa de datos y el registro explícito de acciones sensibles. Quien actúa sale del argumento o, si falta, del
/// contexto de auditoría de la operación.
/// </summary>
public static class EscritorDeBitacora
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string? Serializar(IReadOnlyDictionary<string, object?>? valores) =>
        valores is null || valores.Count == 0 ? null : JsonSerializer.Serialize(valores, OpcionesJson);

    public static async Task EscribirAsync(
        IConexionOperacion operacion,
        string entidad,
        Guid entidadId,
        string accion,
        string? valoresAnteriores,
        string? valoresNuevos,
        Guid? usuarioId,
        Guid? dispositivoId,
        Guid? autorizacionId,
        CancellationToken cancelacion,
        Guid? empresaId = null,
        Guid? sucursalId = null,
        DateTimeOffset? ahora = null)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La bitácora se escribe dentro de la transacción de la operación (ADR-014 D2).");
        }

        var auditoria = operacion.Auditoria;
        await using DbCommand comando = operacion.Conexion.CreateCommand();
        comando.Transaction = operacion.Transaccion;
        comando.CommandText =
            "INSERT INTO core_bitacora (id, empresa_id, sucursal_id, usuario_id, dispositivo_id, entidad, entidad_id, accion, valores_anteriores, valores_nuevos, autorizacion_id, correlacion, creado_en) "
            + "VALUES (@id, @empresa, @sucursal, @usuario, @dispositivo, @entidad, @entidadId, @accion, @anteriores, @nuevos, @autorizacion, @correlacion, @creado)";
        Parametro(comando, "@id", Guid.CreateVersion7());
        Parametro(comando, "@empresa", empresaId ?? auditoria.EmpresaId);
        Parametro(comando, "@sucursal", sucursalId ?? auditoria.SucursalId);
        Parametro(comando, "@usuario", usuarioId ?? auditoria.UsuarioId);
        Parametro(comando, "@dispositivo", dispositivoId ?? auditoria.DispositivoId);
        Parametro(comando, "@entidad", entidad);
        Parametro(comando, "@entidadId", entidadId);
        Parametro(comando, "@accion", accion);
        Parametro(comando, "@anteriores", valoresAnteriores);
        Parametro(comando, "@nuevos", valoresNuevos);
        Parametro(comando, "@autorizacion", autorizacionId ?? auditoria.AutorizacionId);
        Parametro(comando, "@correlacion", string.IsNullOrWhiteSpace(auditoria.Correlacion) ? "sin-correlacion" : auditoria.Correlacion);
        Parametro(comando, "@creado", ahora?.UtcDateTime ?? DateTime.UtcNow);
        _ = await comando.ExecuteNonQueryAsync(cancelacion);
    }

    private static void Parametro(DbCommand comando, string nombre, object? valor)
    {
        var parametro = comando.CreateParameter();
        parametro.ParameterName = nombre;
        parametro.Value = valor ?? DBNull.Value;
        comando.Parameters.Add(parametro);
    }
}

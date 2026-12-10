using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido.Datos;

namespace Plataforma.Inventarios.Aplicacion.Sincronizacion;

/// <summary>Una columna replicada: <c>g</c> identificador, <c>t</c> texto, <c>e</c> enumerado, <c>d</c> decimal, <c>n</c> entero, <c>f</c> fecha en hora universal, <c>j</c> JSON.</summary>
internal sealed record Columna(string Nombre, char Tipo);

/// <summary>
/// Una tabla de INV que viaja al central: sus columnas (lista cerrada: ningún nombre de columna sale de lo recibido), las referencias a otras tablas de INV (que deben ser de la
/// misma empresa y sucursal) y la columna que se llena al final porque las dos tablas se apuntan entre sí.
/// </summary>
internal sealed record Tabla(string Nombre, IReadOnlyList<Columna> Columnas, IReadOnlyList<(string Columna, string Tabla)> Referencias, string? Diferida = null)
{
    public Columna Columna(string nombre) => Columnas.First(c => c.Nombre == nombre);

    /// <summary>
    /// <c>SELECT … FROM la tabla t</c>. El libro de movimientos es de solo inserción (BR-INV-001) y su nombre solo aparece dentro de sentencias completas que leen o insertan,
    /// para que la prueba de arquitectura las pueda juzgar; por eso aquí se llama <c>libro</c>.
    /// </summary>
    public string Leer(string columnas) => Nombre == TablasReplicadas.Libro ? $"SELECT {columnas} FROM inv_movimiento t" : $"SELECT {columnas} FROM {Nombre} t";

    public string Insertar(string columnas, string valores) =>
        Nombre == TablasReplicadas.Libro ? $"INSERT INTO inv_movimiento ({columnas}) VALUES ({valores})" : $"INSERT INTO {Nombre} ({columnas}) VALUES ({valores})";
}

internal static class TablasReplicadas
{
    /// <summary>Cómo se nombra el libro de movimientos en la lista de tablas y en los bloques de la línea base.</summary>
    public const string Libro = "libro";

    private const string Alcance = "id:g empresa_id:g sucursal_id:g ";
    private const string Alta = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Cambio = " actualizado_en:f actualizado_por:g version:n";

    public static readonly Tabla Almacen = Nueva("inv_almacen", "clave:t nombre:t tipo:e activo:n" + Alta + Cambio, "");

    public static readonly Tabla Ubicacion = Nueva("inv_ubicacion", "almacen_id:g padre_id:g nivel:t clave:t nombre:t activo:n" + Alta + Cambio, "almacen_id:inv_almacen padre_id:inv_ubicacion");

    public static readonly Tabla ProductoAlmacen = Nueva(
        "inv_producto_almacen", "concepto_id:g almacen_id:g minimo:d maximo:d punto_reorden:d ubicacion_id:g" + Alta + Cambio, "almacen_id:inv_almacen ubicacion_id:inv_ubicacion");

    public static readonly Tabla Costo = Nueva("inv_costo", "concepto_id:g costo_promedio:d actualizado_en:f version:n", "");

    public static readonly Tabla Saldo = Nueva(
        "inv_saldo", "concepto_id:g almacen_id:g existencia:d reservado:d en_transito:d ultimo_movimiento_id:g actualizado_en:f version:n", "almacen_id:inv_almacen");

    public static readonly Tabla Reserva = Nueva(
        "inv_reserva", "concepto_id:g almacen_id:g cantidad:d cantidad_consumida:d vigente_hasta:f estado:t origen_tipo:t origen_id:g origen_linea_id:g liberada_motivo:t" + Alta + Cambio,
        "almacen_id:inv_almacen");

    /// <summary>Sin <c>secuencia</c>: la asigna quien carga, en el orden en que llegan (SPEC-SYN-002 §6, tabla de efectos).</summary>
    public static readonly Tabla Movimiento = Nueva(
        Libro,
        "concepto_id:g almacen_id:g tipo:t sentido:n cantidad:d costo_unitario:d origen_tipo:t origen_id:g origen_linea_id:g compensa_a_id:g reserva_id:g existencia_resultante:d "
        + "costo_promedio_resultante:d autorizacion_id:g motivo_id:g observaciones:t" + Alta,
        "almacen_id:inv_almacen compensa_a_id:libro reserva_id:inv_reserva");

    public static readonly Tabla Negativo = Nueva(
        "inv_negativo_pendiente", "concepto_id:g almacen_id:g cantidad:d cantidad_regularizada:d movimiento_id:g autorizacion_id:g estado:t creado_en:f creado_por:g regularizado_en:f version:n",
        "almacen_id:inv_almacen movimiento_id:libro");

    public static readonly Tabla Traspaso = Nueva(
        "inv_traspaso",
        "folio:t almacen_origen_id:g almacen_destino_id:g sucursal_destino_id:g solicitud_id:g estado:e motivo:t solicitado_por:g solicitado_en:f autorizado_por:g autorizado_en:f rechazado_por:g "
        + "rechazado_en:f rechazo_motivo:t enviado_por:g enviado_en:f cerrado_por:g cerrado_en:f ajuste_id:g" + Alta + Cambio,
        "almacen_origen_id:inv_almacen almacen_destino_id:inv_almacen ajuste_id:inv_ajuste", "ajuste_id");

    public static readonly Tabla TraspasoLinea = Nueva(
        "inv_traspaso_linea", "traspaso_id:g concepto_id:g cantidad_solicitada:d cantidad_enviada:d cantidad_recibida:d cantidad_danada:d cantidad_liberada:d costo_envio:d creado_en:f",
        "traspaso_id:inv_traspaso");

    public static readonly Tabla Conteo = Nueva(
        "inv_conteo",
        "folio:t almacen_id:g tipo:e ubicacion_id:g concepto_ids:j estado:e abierto_por:g abierto_en:f cerrado_por:g cerrado_en:f autorizado_por:g autorizado_en:f cancelado_por:g cancelado_en:f "
        + "cancelacion_motivo:t ajuste_id:g" + Alta + Cambio,
        "almacen_id:inv_almacen ubicacion_id:inv_ubicacion ajuste_id:inv_ajuste", "ajuste_id");

    public static readonly Tabla ConteoLinea = Nueva(
        "inv_conteo_linea",
        "conteo_id:g concepto_id:g ubicacion_id:g cantidad_contada:d no_contado:n existencia_foto:d movimientos_durante:d diferencia:d contado_por:j resolucion:e creado_en:f actualizado_en:f",
        "conteo_id:inv_conteo ubicacion_id:inv_ubicacion");

    public static readonly Tabla Ajuste = Nueva(
        "inv_ajuste",
        "folio:t clase:e almacen_id:g motivo_id:g observaciones:t estado:e conteo_id:g traspaso_id:g solicitado_por:g solicitado_en:f autorizado_por:g autorizado_en:f autoautorizada:n "
        + "resolucion_motivo:t autorizacion_id:g" + Alta + Cambio,
        "almacen_id:inv_almacen conteo_id:inv_conteo traspaso_id:inv_traspaso");

    public static readonly Tabla AjusteLinea = Nueva(
        "inv_ajuste_linea", "ajuste_id:g concepto_id:g sentido:n cantidad:d costo_unitario:d movimiento_id:g creado_en:f", "ajuste_id:inv_ajuste movimiento_id:libro");

    public static readonly Tabla SolicitudRed = Nueva(
        "inv_solicitud_red",
        "folio:t sucursal_origen_id:g almacen_destino_id:g estado:t traspaso_id:g motivo:t rechazo_motivo:t cancelacion_motivo:t solicitado_por:g solicitado_en:f resuelto_en:f" + Alta + Cambio,
        "almacen_destino_id:inv_almacen");

    public static readonly Tabla SolicitudRedLinea = Nueva("inv_solicitud_red_linea", "solicitud_id:g concepto_id:g cantidad:d creado_en:f", "solicitud_id:inv_solicitud_red");

    public static readonly Tabla SolicitudRecibida = Nueva(
        "inv_solicitud_red_recibida",
        "sucursal_destino_id:g folio_destino:t almacen_destino_id:g estado:t traspaso_id:g motivo:t rechazo_motivo:t solicitada_en:f recibido_en:f version_origen:n creado_en:f actualizado_en:f version:n", "");

    public static readonly Tabla SolicitudRecibidaLinea = Nueva(
        "inv_solicitud_red_recibida_linea", "solicitud_recibida_id:g concepto_id:g cantidad:d creado_en:f", "solicitud_recibida_id:inv_solicitud_red_recibida");

    public static readonly Tabla Entrante = Nueva(
        "inv_traspaso_entrante",
        "sucursal_origen_id:g folio_origen:t solicitud_id:g almacen_destino_id:g estado:t motivo:t enviado_en:f cerrado_en:f ajuste_origen_id:g recibido_en:f version_origen:n creado_en:f actualizado_en:f version:n",
        "almacen_destino_id:inv_almacen");

    public static readonly Tabla EntranteLinea = Nueva(
        "inv_traspaso_entrante_linea", "traspaso_entrante_id:g concepto_id:g cantidad_enviada:d costo_envio:d cantidad_recibida:d cantidad_danada:d creado_en:f", "traspaso_entrante_id:inv_traspaso_entrante");

    public static readonly Tabla Recepcion = Nueva(
        "inv_recepcion_red", "traspaso_entrante_id:g almacen_id:g recibido_por:g recibido_en:f" + Alta + " version:n", "traspaso_entrante_id:inv_traspaso_entrante almacen_id:inv_almacen");

    public static readonly Tabla RecepcionLinea = Nueva(
        "inv_recepcion_red_linea", "recepcion_id:g traspaso_entrante_linea_id:g concepto_id:g cantidad_recibida:d cantidad_danada:d movimiento_id:g creado_en:f",
        "recepcion_id:inv_recepcion_red traspaso_entrante_linea_id:inv_traspaso_entrante_linea movimiento_id:libro");

    /// <summary>
    /// En el orden en que se cargan sin romper una llave foránea. No viajan: <c>inv_verificacion</c> (bitácora técnica de cada servidor), <c>inv_existencia_red</c> (copia de lo que
    /// dicen otras sucursales) ni <c>inv_existencia_publicada</c> (marca interna de la publicación).
    /// </summary>
    public static readonly IReadOnlyList<Tabla> EnOrdenDeCarga =
    [
        Almacen, Ubicacion, ProductoAlmacen, Costo, Saldo, Reserva, Movimiento, Negativo, Traspaso, TraspasoLinea, Conteo, ConteoLinea, Ajuste, AjusteLinea,
        SolicitudRed, SolicitudRedLinea, SolicitudRecibida, SolicitudRecibidaLinea, Entrante, EntranteLinea, Recepcion, RecepcionLinea,
    ];

    public static Tabla Por(string nombre) => EnOrdenDeCarga.First(t => t.Nombre == nombre);

    private static Tabla Nueva(string nombre, string columnas, string referencias, string? diferida = null) => new(
        nombre,
        [.. (Alcance + columnas).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => c.Split(':')).Select(p => new Columna(p[0], p[1][0]))],
        [.. referencias.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(':')).Select(p => (p[0], p[1]))],
        diferida);
}

/// <summary>Lectura y escritura genérica de las filas replicadas. Los nombres de tabla y columna salen siempre de <see cref="TablasReplicadas"/>; los valores van como parámetros.</summary>
internal static class Filas
{
    /// <summary>El valor de un JSON como parámetro de la columna. Un tipo que no corresponde lanza (el cuerpo no es válido).</summary>
    public static object? Valor(Columna columna, JsonElement e) => e.ValueKind == JsonValueKind.Null
        ? null
        : columna.Tipo switch
        {
            'g' => e.GetGuid(),
            't' => e.GetString(),
            'e' => Serpiente(e.GetString()!),
            'd' => e.GetDecimal(),
            'n' => e.ValueKind switch { JsonValueKind.True => 1L, JsonValueKind.False => 0L, _ => e.GetInt64() },
            'f' => Utiles.Truncar(e.GetDateTimeOffset().ToUniversalTime()),
            _ => e.GetRawText(),
        };

    /// <summary>Los enumerados viajan en camelCase en los eventos y se guardan con guion bajo (<c>recibidoParcial</c> es <c>recibido_parcial</c>).</summary>
    public static string Serpiente(string valor) => string.Concat(valor.Select(c => char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : c.ToString()));

    public static Task<int> InsertarAsync(ComandosSql sql, Tabla tabla, IReadOnlyDictionary<string, object?> valores, CancellationToken ct) =>
        sql.EjecutarAsync(
            tabla.Insertar(string.Join(", ", tabla.Columnas.Select(c => c.Nombre)), string.Join(", ", tabla.Columnas.Select(c => "@" + c.Nombre))),
            ct, [.. tabla.Columnas.Select(c => ("@" + c.Nombre, valores.GetValueOrDefault(c.Nombre)))]);

    /// <summary>Reemplaza una fila de un documento o maestro. No sirve para el libro de movimientos, que nunca se edita (BR-INV-001).</summary>
    public static Task<int> ActualizarAsync(ComandosSql sql, Tabla tabla, IReadOnlyDictionary<string, object?> valores, CancellationToken ct)
    {
        if (tabla == TablasReplicadas.Movimiento)
        {
            throw new InvalidOperationException("BR-INV-001: un movimiento no se edita.");
        }

        var cambian = tabla.Columnas.Where(c => c.Nombre is not ("id" or "empresa_id" or "sucursal_id")).ToList();
        return sql.EjecutarAsync(
            $"UPDATE {tabla.Nombre} SET {string.Join(", ", cambian.Select(c => c.Nombre + " = @" + c.Nombre))} WHERE id = @id AND empresa_id = @empresa_id AND sucursal_id = @sucursal_id",
            ct, [.. tabla.Columnas.Select(c => ("@" + c.Nombre, valores.GetValueOrDefault(c.Nombre)))]);
    }

    /// <summary>De quién es la fila con ese identificador, bloqueada; nulo si no existe. Mira todas las empresas a propósito: un identificador ajeno no se toca.</summary>
    public static async Task<(Guid Empresa, Guid Sucursal)?> DuenoAsync(ComandosSql sql, Tabla tabla, Guid id, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(tabla.Leer("empresa_id, sucursal_id") + " WHERE id = @id FOR UPDATE", l => (l.GetGuid(0), l.GetGuid(1)), ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }

    /// <summary>Verdadero si alguna de esas filas apunta a una fila de INV de otra empresa o sucursal (BR-CORE-001 y 002): la llave foránea sola no lo impide.</summary>
    public static async Task<bool> ApuntaAFueraAsync(ComandosSql sql, Tabla tabla, IReadOnlyCollection<Guid> ids, Guid empresa, Guid sucursal, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return false;
        }

        var lista = ids.Select((id, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)id)).ToList();
        var en = string.Join(", ", lista.Select(p => p.Item1));
        foreach (var (columna, referida) in tabla.Referencias)
        {
            var ajenas = await sql.ContarAsync(
                tabla.Leer("COUNT(*)") + $" JOIN ({TablasReplicadas.Por(referida).Leer("id, empresa_id, sucursal_id")}) r ON r.id = t.{columna} WHERE t.id IN ({en}) AND (r.empresa_id <> @e OR r.sucursal_id <> @s)",
                ct, [("@e", empresa), ("@s", sucursal), .. lista]);
            if (ajenas > 0)
            {
                return true;
            }
        }

        return false;
    }
}

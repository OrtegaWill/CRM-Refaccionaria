using System.Data.Common;
using Plataforma.Compartido.Datos;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>Tipos de evento de las unidades que TER publica además del cambio de propietario (SPEC-SYN-002 §13.3).</summary>
internal static class EventosDeUnidades
{
    public const string Creada = "ter.unidad.creada";
    public const string Actualizada = "ter.unidad.actualizada";
}

/// <summary>
/// El cuerpo de los eventos de terceros y unidades: la foto completa del registro, leída de las filas ya guardadas dentro de la transacción, justo al publicar
/// (catalogo-api §7; SPEC-SYN-002 §13.3; DEC-139). Quien lo recibe no consulta nada más. El tercero viaja con sus roles, contactos, direcciones y condiciones; la unidad,
/// con sus vigencias de propietario. Ninguna de estas tablas guarda secretos ni contraseñas. Las columnas de búsqueda y las generadas no viajan: se recalculan.
/// </summary>
internal static class FotoDeRegistro
{
    private const string Auditoria = "creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version";

    public static async Task<Dictionary<string, object?>> TerceroAsync(ComandosSql sql, Guid empresaId, Guid id, int? versionAnterior, CancellationToken cancelacion)
    {
        (string, object?)[] p = [("@id", id), ("@e", empresaId)];
        var cuerpo = await sql.PrimeroAsync(
            "SELECT id, tipo_persona, nombre, nombre_comercial, identificador_fiscal, clave_externa, clasificacion_id, estado, bloqueado_ventas, bloqueado_compras, es_publico_general, incompleto, " + Auditoria
            + " FROM ter_tercero WHERE id = @id AND empresa_id = @e", l => Fila(l, "terceroId"), cancelacion, p)
            ?? throw new InvalidOperationException("El tercero del evento no existe en la operación que lo publica.");
        cuerpo["versionAnterior"] = versionAnterior;
        cuerpo["roles"] = await sql.ListarAsync("SELECT rol FROM ter_tercero_rol WHERE tercero_id = @id AND empresa_id = @e ORDER BY rol", l => l.GetString(0), cancelacion, p);
        cuerpo["contactos"] = await sql.ListarAsync(
            "SELECT id, nombre, puesto, telefono, telefono_alterno, correo, preferencia_contacto, es_principal, consentimiento_comunicaciones, consentimiento_en, activo, " + Auditoria
            + " FROM ter_contacto WHERE tercero_id = @id AND empresa_id = @e ORDER BY id", l => Fila(l, "contactoId"), cancelacion, p);
        cuerpo["direcciones"] = await sql.ListarAsync(
            "SELECT id, tipo, calle, numero_exterior, numero_interior, colonia, municipio, estado, codigo_postal, pais, referencias, activo, " + Auditoria
            + " FROM ter_direccion WHERE tercero_id = @id AND empresa_id = @e ORDER BY id", l => Fila(l, "direccionId"), cancelacion, p);
        cuerpo["condicionesCliente"] = await sql.PrimeroAsync(
            "SELECT id, lista_precio_id, descuento_porcentaje, descuento_desde, descuento_hasta, descuento_tope, vendedor_id, exige_unidad, " + Auditoria
            + " FROM ter_condicion_cliente WHERE tercero_id = @id AND empresa_id = @e", l => Fila(l, "condicionId"), cancelacion, p);
        cuerpo["condicionesProveedor"] = await sql.PrimeroAsync(
            "SELECT id, condiciones_pago, plazo_entrega_dias, moneda_id, " + Auditoria
            + " FROM ter_condicion_proveedor WHERE tercero_id = @id AND empresa_id = @e", l => Fila(l, "condicionId"), cancelacion, p);

        // D2 (IT-657): la clasificación no tiene evento propio; viaja como campo opcional para que el central la tenga aunque se haya creado después del enlace.
        cuerpo["clasificacion"] = cuerpo["clasificacionId"] is Guid clasificacion
            ? await sql.PrimeroAsync(
                "SELECT id, clave, nombre, activa, " + Auditoria + " FROM ter_clasificacion WHERE id = @c AND empresa_id = @e", l => Fila(l, "clasificacionId"), cancelacion, ("@c", clasificacion), ("@e", empresaId))
            : null;
        return cuerpo;
    }

    public static async Task<Dictionary<string, object?>> UnidadAsync(ComandosSql sql, Guid empresaId, Guid id, CancellationToken cancelacion)
    {
        (string, object?)[] p = [("@id", id), ("@e", empresaId)];
        var cuerpo = await sql.PrimeroAsync(
            "SELECT id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, estado, " + Auditoria + " FROM ter_unidad WHERE id = @id AND empresa_id = @e",
            l => Fila(l, "unidadId"), cancelacion, p)
            ?? throw new InvalidOperationException("La unidad del evento no existe en la operación que lo publica.");
        cuerpo["propietarios"] = await sql.ListarAsync(
            "SELECT id, tercero_id, desde, hasta, motivo, " + Auditoria + " FROM ter_unidad_propietario WHERE unidad_id = @id AND empresa_id = @e ORDER BY desde, id",
            l => Fila(l, "vigenciaId"), cancelacion, p);

        // D2 (IT-657): el tipo de unidad no tiene evento propio; viaja como campo opcional.
        cuerpo["tipoUnidad"] = await sql.PrimeroAsync(
            "SELECT id, clave, nombre, medida_uso, activo, " + Auditoria + " FROM ter_tipo_unidad WHERE id = @t AND empresa_id = @e", l => Fila(l, "tipoUnidadId"), cancelacion,
            ("@t", cuerpo["tipoUnidadId"]), ("@e", empresaId));
        return cuerpo;
    }

    private static string Camel(string serpiente) =>
        string.Concat(serpiente.Split('_').Select((p, i) => i == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..]));

    private static Dictionary<string, object?> Fila(DbDataReader lector, string nombreDelId)
    {
        var fila = new Dictionary<string, object?>(lector.FieldCount, StringComparer.Ordinal);
        for (var i = 0; i < lector.FieldCount; i++)
        {
            var columna = lector.GetName(i);
            object? valor = lector.IsDBNull(i) ? null : lector.GetValue(i);
            fila[columna == "id" ? nombreDelId : Camel(columna)] = valor switch
            {
                null => null,
                DateTime f => new DateTimeOffset(DateTime.SpecifyKind(f, DateTimeKind.Utc)),
                sbyte or byte or short or ushort when columna is "es_principal" or "consentimiento_comunicaciones" or "activo" or "activa" or "bloqueado_ventas" or "bloqueado_compras" or "es_publico_general" or "incompleto" or "exige_unidad" => Convert.ToInt32(valor, System.Globalization.CultureInfo.InvariantCulture) != 0,
                _ => valor,
            };
        }

        return fila;
    }
}

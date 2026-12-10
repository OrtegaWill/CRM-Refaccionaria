using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Sincronizacion;

/// <summary>Tipo de una columna del bloque: define cómo se lee de la base y cómo se escribe, siempre igual, en el JSON canónico.</summary>
internal enum TipoDeColumna
{
    Guid,
    GuidONulo,
    Texto,
    Logico,
    Entero,
    Largo,
    Decimal4,
    Decimal4ONulo,
}

internal sealed record Columna(string Nombre, TipoDeColumna Tipo);

/// <summary>Una lista del bloque: nombre en el JSON, consulta ordenada (sin esto la salida dependería del orden de inserción) y columnas en el orden de la consulta.</summary>
internal sealed record ListaDeCore(string Nombre, string Consulta, Columna[] Columnas);

/// <summary>
/// Formato y lectura de lo que CORE entrega a la sincronización (SPEC-SYN-002 §7.2, §8.5, §8.6; IT-464). El JSON es canónico: sin espacios, listas
/// ordenadas por identificador o código, decimales con cuatro decimales y sin fechas ni el número de versión de fila. Mismos datos, mismos bytes.
/// <b>Nunca</b> se lee de la base una contraseña, su resumen, intentos, bloqueo, sesión, token ni llave (SPEC-SYN-002 §5 y §7.3): esas columnas no
/// aparecen en ninguna consulta de este archivo.
/// </summary>
internal static class CapturaDeCore
{
    public const int Formato = 1;
    public const string Version = "core";

    public static readonly string[] SeccionesDeVersion = ["estructura", "roles", "usuarios", "parametros", "catalogos"];

    public static readonly string[] SeccionesDeLineaBase = ["estructura", "roles", "usuarios", "parametros", "catalogos", "series"];

    // Una asignación pertenece a la empresa @e si su rol es de la empresa y su alcance es la organización, la empresa o una de sus sucursales.
    private const string AsignacionDeLaEmpresa =
        "r.empresa_id = @e AND ((a.tipo_alcance = 'organizacion' AND a.alcance_id = (SELECT x.organizacion_id FROM core_empresa x WHERE x.id = @e)) "
        + "OR (a.tipo_alcance = 'empresa' AND a.alcance_id = @e) "
        + "OR (a.tipo_alcance = 'sucursal' AND a.alcance_id IN (SELECT s.id FROM core_sucursal s WHERE s.empresa_id = @e)))";

    private static readonly Columna[] Catalogo =
    [
        new("id", TipoDeColumna.Guid), new("empresaId", TipoDeColumna.Guid), new("clave", TipoDeColumna.Texto),
        new("descripcion", TipoDeColumna.Texto), new("activo", TipoDeColumna.Logico),
    ];

    public static IReadOnlyList<ListaDeCore> ListasDe(string seccion, bool conSucursal) => seccion switch
    {
        "estructura" =>
        [
            new("organizacion", "SELECT o.id, o.nombre, o.activo FROM core_organizacion o JOIN core_empresa e ON e.organizacion_id = o.id WHERE e.id = @e ORDER BY o.id",
                [new("id", TipoDeColumna.Guid), new("nombre", TipoDeColumna.Texto), new("activo", TipoDeColumna.Logico)]),
            new("empresas", "SELECT id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo FROM core_empresa WHERE id = @e ORDER BY id",
                [new("id", TipoDeColumna.Guid), new("organizacionId", TipoDeColumna.Guid), new("razonSocial", TipoDeColumna.Texto), new("identificadorFiscal", TipoDeColumna.Texto),
                 new("moneda", TipoDeColumna.Texto), new("zonaHoraria", TipoDeColumna.Texto), new("preciosConImpuesto", TipoDeColumna.Logico), new("activo", TipoDeColumna.Logico)]),
            new("sucursales", "SELECT id, empresa_id, codigo, nombre, zona_horaria, estado FROM core_sucursal WHERE empresa_id = @e ORDER BY id",
                [new("id", TipoDeColumna.Guid), new("empresaId", TipoDeColumna.Guid), new("codigo", TipoDeColumna.Texto), new("nombre", TipoDeColumna.Texto), new("zonaHoraria", TipoDeColumna.Texto), new("estado", TipoDeColumna.Texto)]),
        ],
        "roles" =>
        [
            new("roles", "SELECT id, empresa_id, nombre, es_semilla FROM core_rol WHERE empresa_id = @e ORDER BY id",
                [new("id", TipoDeColumna.Guid), new("empresaId", TipoDeColumna.Guid), new("nombre", TipoDeColumna.Texto), new("esSemilla", TipoDeColumna.Logico)]),
            new("rolPermisos", "SELECT rp.rol_id, p.codigo, rp.limite FROM core_rol_permiso rp JOIN core_permiso p ON p.id = rp.permiso_id JOIN core_rol r ON r.id = rp.rol_id WHERE r.empresa_id = @e ORDER BY rp.rol_id, p.codigo",
                [new("rolId", TipoDeColumna.Guid), new("permiso", TipoDeColumna.Texto), new("limite", TipoDeColumna.Decimal4ONulo)]),
        ],
        "usuarios" =>
        [
            new("usuarios",
                "SELECT u.id, u.organizacion_id, u.nombre_acceso, u.nombre, u.estado FROM core_usuario u WHERE u.organizacion_id = (SELECT x.organizacion_id FROM core_empresa x WHERE x.id = @e) "
                + "AND EXISTS (SELECT 1 FROM core_asignacion_rol a JOIN core_rol r ON r.id = a.rol_id WHERE a.usuario_id = u.id AND " + AsignacionDeLaEmpresa + ") ORDER BY u.id",
                [new("id", TipoDeColumna.Guid), new("organizacionId", TipoDeColumna.Guid), new("nombreAcceso", TipoDeColumna.Texto), new("nombre", TipoDeColumna.Texto), new("estado", TipoDeColumna.Texto)]),
            new("asignaciones",
                "SELECT a.id, a.usuario_id, a.rol_id, a.tipo_alcance, a.alcance_id FROM core_asignacion_rol a JOIN core_rol r ON r.id = a.rol_id WHERE " + AsignacionDeLaEmpresa + " ORDER BY a.id",
                [new("id", TipoDeColumna.Guid), new("usuarioId", TipoDeColumna.Guid), new("rolId", TipoDeColumna.Guid), new("tipoAlcance", TipoDeColumna.Texto), new("alcanceId", TipoDeColumna.Guid)]),
        ],
        "parametros" =>
        [
            new("parametros",
                "SELECT d.codigo, v.nivel, v.nivel_id, v.valor FROM core_parametro_valor v JOIN core_parametro_definicion d ON d.id = v.parametro_id "
                + "WHERE (v.nivel = 'organizacion' AND v.nivel_id = (SELECT x.organizacion_id FROM core_empresa x WHERE x.id = @e)) OR (v.nivel = 'empresa' AND v.nivel_id = @e)"
                + (conSucursal ? " OR (v.nivel = 'sucursal' AND v.nivel_id = @s)" : string.Empty) + " ORDER BY d.codigo, v.nivel, v.nivel_id",
                [new("codigo", TipoDeColumna.Texto), new("nivel", TipoDeColumna.Texto), new("nivelId", TipoDeColumna.Guid), new("valor", TipoDeColumna.Texto)]),
        ],
        "catalogos" =>
        [
            new("monedas", "SELECT id, empresa_id, clave, descripcion, activo FROM core_moneda WHERE empresa_id = @e ORDER BY id", Catalogo),
            new("formasDePago", "SELECT id, empresa_id, clave, descripcion, activo, tipo, requiere_referencia FROM core_forma_pago WHERE empresa_id = @e ORDER BY id",
                [.. Catalogo, new("tipo", TipoDeColumna.Texto), new("requiereReferencia", TipoDeColumna.Logico)]),
            new("motivos", "SELECT id, empresa_id, clave, descripcion, activo, tipo FROM core_motivo WHERE empresa_id = @e ORDER BY id", [.. Catalogo, new("tipo", TipoDeColumna.Texto)]),
        ],
        "series" =>
        [
            new("series",
                "SELECT id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, folios_emitidos, activa FROM core_serie_folio WHERE empresa_id = @e AND sucursal_id = @s ORDER BY id",
                [new("id", TipoDeColumna.Guid), new("empresaId", TipoDeColumna.Guid), new("sucursalId", TipoDeColumna.Guid), new("tipoDocumento", TipoDeColumna.Texto),
                 new("prefijo", TipoDeColumna.Texto), new("siguiente", TipoDeColumna.Largo), new("longitud", TipoDeColumna.Entero), new("foliosEmitidos", TipoDeColumna.Largo), new("activa", TipoDeColumna.Logico)]),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(seccion), seccion, "Sección de CORE desconocida."),
    };

    public static (string, object?)[] Parametros(Guid empresaId, Guid? sucursalId) =>
        sucursalId is { } s ? [("@e", empresaId), ("@s", s)] : [("@e", empresaId)];

    /// <summary>Verifica que la empresa exista y, si se pide, que la sucursal sea suya: una exportación nunca sale de lo que no es de quien la pide.</summary>
    public static async Task ComprobarAsync(ComandosSql sql, Guid empresaId, Guid? sucursalId, CancellationToken cancelacion)
    {
        if (await sql.ContarAsync("SELECT COUNT(*) FROM core_empresa WHERE id = @e", cancelacion, ("@e", empresaId)) == 0)
        {
            throw new InvalidOperationException("core.no_existe: la empresa no existe.");
        }

        if (sucursalId is { } s && await sql.ContarAsync("SELECT COUNT(*) FROM core_sucursal WHERE id = @s AND empresa_id = @e", cancelacion, ("@s", s), ("@e", empresaId)) == 0)
        {
            throw new InvalidOperationException("core.no_existe: la sucursal no es de la empresa.");
        }
    }

    /// <summary>Escribe un bloque completo: <c>{ formato, seccion, listas… }</c>. <paramref name="secciones"/> son las secciones cuyas listas lleva.</summary>
    public static async Task<string> EscribirAsync(
        ComandosSql sql, string nombre, IEnumerable<string> secciones, Guid empresaId, Guid? sucursalId, CancellationToken cancelacion)
    {
        using var memoria = new MemoryStream();
        await using (var w = new Utf8JsonWriter(memoria, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteNumber("formato", Formato);
            w.WriteString("seccion", nombre);
            foreach (var seccion in secciones)
            {
                foreach (var lista in ListasDe(seccion, sucursalId is not null))
                {
                    var filas = await sql.ListarAsync(lista.Consulta, l => Leer(l, lista.Columnas), cancelacion, Parametros(empresaId, sucursalId));
                    w.WriteStartArray(lista.Nombre);
                    foreach (var fila in filas)
                    {
                        w.WriteStartObject();
                        for (var i = 0; i < lista.Columnas.Length; i++)
                        {
                            Escribir(w, lista.Columnas[i], fila[i]);
                        }

                        w.WriteEndObject();
                    }

                    w.WriteEndArray();
                }
            }

            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    private static object?[] Leer(System.Data.Common.DbDataReader l, Columna[] columnas)
    {
        var fila = new object?[columnas.Length];
        for (var i = 0; i < columnas.Length; i++)
        {
            if (l.IsDBNull(i))
            {
                continue;
            }

            fila[i] = columnas[i].Tipo switch
            {
                TipoDeColumna.Guid or TipoDeColumna.GuidONulo => l.GetGuid(i),
                TipoDeColumna.Texto => l.GetString(i),
                TipoDeColumna.Logico => l.GetBoolean(i),
                TipoDeColumna.Entero => l.GetInt32(i),
                TipoDeColumna.Largo => l.GetInt64(i),
                _ => l.GetDecimal(i),
            };
        }

        return fila;
    }

    private static void Escribir(Utf8JsonWriter w, Columna c, object? valor)
    {
        switch (valor)
        {
            case null:
                w.WriteNull(c.Nombre);
                break;
            case Guid g:
                w.WriteString(c.Nombre, g.ToString("D", CultureInfo.InvariantCulture));
                break;
            case string s:
                w.WriteString(c.Nombre, s);
                break;
            case bool b:
                w.WriteBoolean(c.Nombre, b);
                break;
            case int n:
                w.WriteNumber(c.Nombre, n);
                break;
            case long n:
                w.WriteNumber(c.Nombre, n);
                break;
            case decimal d:
                w.WritePropertyName(c.Nombre);
                w.WriteRawValue(d.ToString("F4", CultureInfo.InvariantCulture));
                break;
            default:
                throw new InvalidOperationException("Tipo de columna no esperado.");
        }
    }

    public static string Resumen(string contenido) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(contenido)));
}

/// <summary>
/// La «versión de CORE» (SPEC-SYN-002 §8.5, IT-464): el resumen SHA-256 en hexadecimal del contenido canónico de su bloque. No depende del orden en que se
/// insertaron las filas, de sus fechas ni de su número de versión de fila: cambia solo si cambia un dato que viaja.
/// </summary>
public static class VersionDeCore
{
    public static string Resumen(BloqueDeVersion bloque)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        return CapturaDeCore.Resumen(bloque.Contenido);
    }
}

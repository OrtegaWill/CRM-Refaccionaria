using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Sincronizacion;

/// <summary>Lectura tipada de un bloque de CORE. Una propiedad que falta o con otro tipo lanza; <see cref="ValidadorDeCore"/> la convierte en motivo.</summary>
internal static class Json
{
    public static Guid G(JsonElement e, string n) => Guid.Parse(e.GetProperty(n).GetString()!);

    public static string S(JsonElement e, string n) => e.GetProperty(n).GetString()!;

    /// <summary>Texto opcional: propiedad ausente o nula = nulo (un bloque anterior sin la propiedad se lee como «hereda»).</summary>
    public static string? SONulo(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static bool B(JsonElement e, string n) => e.GetProperty(n).GetBoolean();

    public static int I(JsonElement e, string n) => e.GetProperty(n).GetInt32();

    public static long L(JsonElement e, string n) => e.GetProperty(n).GetInt64();

    public static decimal? DN(JsonElement e, string n) => e.GetProperty(n) is { ValueKind: not JsonValueKind.Null } v ? v.GetDecimal() : null;

    public static IEnumerable<JsonElement> Lista(JsonElement raiz, string n) =>
        raiz.TryGetProperty(n, out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray() : [];
}

/// <summary>
/// Escribe en las tablas de CORE lo que dice un bloque (línea base en el central; versión en la sucursal), siempre por identificador y solo donde algo
/// cambió: <c>INSERT … WHERE NOT EXISTS</c> y <c>UPDATE … WHERE NOT (columnas &lt;=&gt; valores)</c>, así que repetir el bloque no toca ninguna fila ni sube su
/// <c>version</c>. Nunca borra usuarios, roles, sucursales ni catálogos (BR-CORE-005). Un usuario que nace aquí recibe el resumen <c>sin-contrasena</c>, que no
/// corresponde a ninguna contraseña (la de mostrador es de la sucursal y nunca viaja); uno que ya existe conserva contraseña, intentos y bloqueo.
/// </summary>
internal sealed class AplicadorDeCore(ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public const string ResumenSinContrasena = "sin-contrasena";

    /// <summary>Aplica el bloque. Con <paramref name="reemplazar"/> (versión completa) también quita lo que el central ya no trae de permisos de rol, asignaciones y parámetros.</summary>
    public async Task AplicarAsync(JsonElement raiz, bool reemplazar, CancellationToken ct, ContextoDeCarga? contexto = null)
    {
        var ahora = reloj.Ahora;

        // IT-482 (m4): la fila de la organización y sus parámetros de nivel organización los escribe solo la empresa dueña (la primera registrada). Una
        // organización sin dueña aún la reclama esta empresa, al final de la carga de su fila. El validador ya rechazó a una no dueña que trae algo distinto.
        var organizaciones = Json.Lista(raiz, "organizacion").ToList();
        // La línea base llega en varios bloques y solo uno trae la organización y la empresa: quién carga lo dice el contexto autenticado, no el bloque.
        Guid? empresaDelBloque = contexto?.EmpresaId ?? Json.Lista(raiz, "empresas").Select(e => (Guid?)Json.G(e, "id")).FirstOrDefault();
        Guid? organizacionDelBloque = contexto?.OrganizacionId ?? (organizaciones.Count == 1 ? Json.G(organizaciones[0], "id") : null);
        Guid? duena = null;
        var esDuena = true;
        if (organizacionDelBloque is { } org && empresaDelBloque is { } deEsteBloque)
        {
            // Con FOR UPDATE: dos empresas que cargan a la vez en una base sin dueña se turnan; la segunda ya ve a la primera como dueña (no escriben las dos).
            duena = await sql.EscalarAsync("SELECT empresa_duena_id FROM core_organizacion WHERE id = @o FOR UPDATE", ct, ("@o", org)) as Guid?;
            esDuena = duena is null || duena == deEsteBloque;
        }

        foreach (var o in organizaciones.Where(_ => esDuena))
        {
            await AplicarOrganizacionAsync(o, empresaDelBloque, ahora, ct);
        }

        foreach (var e in Json.Lista(raiz, "empresas"))
        {
            await UpsertAsync("core_empresa", Json.G(e, "id"), ahora,
            [
                ("organizacion_id", Json.G(e, "organizacionId")), ("razon_social", Json.S(e, "razonSocial")), ("identificador_fiscal", Json.S(e, "identificadorFiscal")),
                ("moneda", Json.S(e, "moneda")), ("zona_horaria", Json.S(e, "zonaHoraria")), ("precios_con_impuesto", Json.B(e, "preciosConImpuesto")), ("activo", Json.B(e, "activo")),
            ], [], ct);
        }

        foreach (var s in Json.Lista(raiz, "sucursales"))
        {
            await UpsertAsync("core_sucursal", Json.G(s, "id"), ahora,
                [("empresa_id", Json.G(s, "empresaId")), ("codigo", Json.S(s, "codigo")), ("nombre", Json.S(s, "nombre")), ("zona_horaria", Json.SONulo(s, "zonaHoraria")), ("estado", Json.S(s, "estado"))], [], ct);
        }

        foreach (var r in Json.Lista(raiz, "roles"))
        {
            await UpsertAsync("core_rol", Json.G(r, "id"), ahora, [("empresa_id", Json.G(r, "empresaId")), ("nombre", Json.S(r, "nombre")), ("es_semilla", Json.B(r, "esSemilla"))], [], ct);
        }

        await AplicarPermisosDeRolAsync(raiz, reemplazar, ahora, ct);

        foreach (var u in Json.Lista(raiz, "usuarios"))
        {
            await UpsertAsync("core_usuario", Json.G(u, "id"), ahora,
                [("organizacion_id", Json.G(u, "organizacionId")), ("nombre_acceso", Json.S(u, "nombreAcceso")), ("nombre", Json.S(u, "nombre")), ("estado", Json.S(u, "estado"))],
                [("resumen_contrasena", ResumenSinContrasena)], ct);
        }

        await AplicarAsignacionesAsync(raiz, reemplazar, ahora, ct);
        if (duena is null && organizacionDelBloque is { } deLaOrganizacion && empresaDelBloque is { } reclama)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE core_organizacion SET empresa_duena_id = @e WHERE id = @o AND empresa_duena_id IS NULL AND EXISTS (SELECT 1 FROM core_empresa WHERE id = @e)", ct, ("@e", reclama), ("@o", deLaOrganizacion));
        }

        await AplicarParametrosAsync(raiz, reemplazar, esDuena, empresaDelBloque, ahora, ct);

        foreach (var m in Json.Lista(raiz, "monedas"))
        {
            await UpsertAsync("core_moneda", Json.G(m, "id"), ahora, ColumnasDeCatalogo(m), [], ct);
        }

        foreach (var f in Json.Lista(raiz, "formasDePago"))
        {
            await UpsertAsync("core_forma_pago", Json.G(f, "id"), ahora, [.. ColumnasDeCatalogo(f), ("tipo", Json.S(f, "tipo")), ("requiere_referencia", Json.B(f, "requiereReferencia"))], [], ct);
        }

        foreach (var m in Json.Lista(raiz, "motivos"))
        {
            await UpsertAsync("core_motivo", Json.G(m, "id"), ahora, [.. ColumnasDeCatalogo(m), ("tipo", Json.S(m, "tipo"))], [], ct);
        }

        foreach (var s in Json.Lista(raiz, "series"))
        {
            await UpsertAsync("core_serie_folio", Json.G(s, "id"), ahora,
            [
                ("empresa_id", Json.G(s, "empresaId")), ("sucursal_id", Json.G(s, "sucursalId")), ("tipo_documento", Json.S(s, "tipoDocumento")), ("prefijo", Json.S(s, "prefijo")),
                ("siguiente", Json.L(s, "siguiente")), ("longitud", Json.I(s, "longitud")), ("folios_emitidos", Json.L(s, "foliosEmitidos")), ("activa", Json.B(s, "activa")),
            ], [], ct);
        }
    }

    private static (string, object?)[] ColumnasDeCatalogo(JsonElement e) =>
        [("empresa_id", Json.G(e, "empresaId")), ("clave", Json.S(e, "clave")), ("descripcion", Json.S(e, "descripcion")), ("activo", Json.B(e, "activo"))];

    private async Task UpsertAsync(
        string tabla, Guid id, DateTimeOffset ahora, (string Columna, object? Valor)[] columnas, (string Columna, object? Valor)[] soloAlInsertar, CancellationToken ct)
    {
        var todas = columnas.Concat(soloAlInsertar).ToArray();
        var parametros = todas.Select((c, i) => ($"@c{i}", c.Valor)).Append(("@id", (object?)id)).Append(("@ahora", ahora)).ToArray();
        var nombres = string.Join(", ", todas.Select(c => c.Columna));
        var valores = string.Join(", ", todas.Select((_, i) => $"@c{i}"));
        _ = await sql.EjecutarAsync(
            $"INSERT INTO {tabla} (id, {nombres}, creado_en, version) SELECT @id, {valores}, @ahora, 1 FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM {tabla} WHERE id = @id)", ct, parametros);

        var asigna = string.Join(", ", columnas.Select((c, i) => $"{c.Columna} = @c{i}"));
        var iguales = string.Join(" AND ", columnas.Select((c, i) => $"{c.Columna} <=> @c{i}"));
        _ = await sql.EjecutarAsync(
            $"UPDATE {tabla} SET {asigna}, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND NOT ({iguales})", ct, parametros);
    }

    private async Task AplicarPermisosDeRolAsync(JsonElement raiz, bool reemplazar, DateTimeOffset ahora, CancellationToken ct)
    {
        var filas = Json.Lista(raiz, "rolPermisos").ToList();
        if (filas.Count == 0 && !reemplazar)
        {
            return;
        }

        var permisos = (await sql.ListarAsync("SELECT id, codigo FROM core_permiso", l => (Id: l.GetGuid(0), Codigo: l.GetString(1)), ct)).ToDictionary(p => p.Codigo, p => p.Id, StringComparer.Ordinal);
        var querido = new HashSet<(Guid, Guid)>();
        foreach (var f in filas)
        {
            var rol = Json.G(f, "rolId");
            var permiso = permisos[Json.S(f, "permiso")];
            var limite = Json.DN(f, "limite");
            _ = querido.Add((rol, permiso));
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en, version) SELECT @id, @r, @p, @l, @ahora, 1 FROM DUAL "
                + "WHERE NOT EXISTS (SELECT 1 FROM core_rol_permiso WHERE rol_id = @r AND permiso_id = @p)", ct,
                ("@id", identificadores.Nuevo()), ("@r", rol), ("@p", permiso), ("@l", limite), ("@ahora", ahora));
            _ = await sql.EjecutarAsync(
                "UPDATE core_rol_permiso SET limite = @l, actualizado_en = @ahora, version = version + 1 WHERE rol_id = @r AND permiso_id = @p AND NOT (limite <=> @l)", ct,
                ("@r", rol), ("@p", permiso), ("@l", limite), ("@ahora", ahora));
        }

        if (!reemplazar)
        {
            return;
        }

        foreach (var rol in Json.Lista(raiz, "roles").Select(r => Json.G(r, "id")))
        {
            var existentes = await sql.ListarAsync("SELECT id, permiso_id FROM core_rol_permiso WHERE rol_id = @r", l => (Id: l.GetGuid(0), Permiso: l.GetGuid(1)), ct, ("@r", rol));
            foreach (var (id, permiso) in existentes.Where(x => !querido.Contains((rol, x.Permiso))))
            {
                _ = await sql.EjecutarAsync("DELETE FROM core_rol_permiso WHERE id = @id", ct, ("@id", id));
            }
        }
    }

    private async Task AplicarAsignacionesAsync(JsonElement raiz, bool reemplazar, DateTimeOffset ahora, CancellationToken ct)
    {
        var querido = new HashSet<Guid>();
        foreach (var a in Json.Lista(raiz, "asignaciones"))
        {
            var id = Json.G(a, "id");
            _ = querido.Add(id);
            await UpsertAsync("core_asignacion_rol", id, ahora,
                [("usuario_id", Json.G(a, "usuarioId")), ("rol_id", Json.G(a, "rolId")), ("tipo_alcance", Json.S(a, "tipoAlcance")), ("alcance_id", Json.G(a, "alcanceId"))], [], ct);
        }

        if (!reemplazar)
        {
            return;
        }

        // Los roles y sus asignaciones son del central: de los roles de la empresa del bloque, lo que ya no trae se quita (también el usuario que perdió su última asignación).
        foreach (var empresa in Json.Lista(raiz, "empresas").Select(e => Json.G(e, "id")))
        {
            var existentes = await sql.ListarAsync(
                "SELECT a.id FROM core_asignacion_rol a JOIN core_rol r ON r.id = a.rol_id WHERE r.empresa_id = @e", l => l.GetGuid(0), ct, ("@e", empresa));
            foreach (var id in existentes.Where(x => !querido.Contains(x)))
            {
                _ = await sql.EjecutarAsync("DELETE FROM core_asignacion_rol WHERE id = @id", ct, ("@id", id));
            }
        }
    }

    /// <summary>Escribe la fila de la organización solo si cambia, y deja en la bitácora el valor anterior y el nuevo (BR-CORE-003).</summary>
    private async Task AplicarOrganizacionAsync(JsonElement o, Guid? empresaId, DateTimeOffset ahora, CancellationToken ct)
    {
        var id = Json.G(o, "id");
        var nombre = Json.S(o, "nombre");
        var activo = Json.B(o, "activo");
        var anterior = (await sql.ListarAsync("SELECT nombre, activo FROM core_organizacion WHERE id = @id", l => (Nombre: l.GetString(0), Activo: l.GetBoolean(1)), ct, ("@id", id))).Select(x => ((string, bool)?)x).FirstOrDefault();
        if (anterior is not { } previo || previo.Item1 != nombre || previo.Item2 != activo)
        {
            await BitacoraAsync("organizacion", id, empresaId, anterior is { } p ? JsonSerializer.Serialize(new { nombre = p.Item1, activo = p.Item2 }) : null, JsonSerializer.Serialize(new { nombre, activo }), ahora, ct);
        }

        await UpsertAsync("core_organizacion", id, ahora, [("nombre", nombre), ("activo", activo)], [], ct);
    }

    private async Task BitacoraAsync(string entidad, Guid entidadId, Guid? empresaId, string? anteriores, string nuevos, DateTimeOffset ahora, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(
            "INSERT INTO core_bitacora (id, empresa_id, entidad, entidad_id, accion, valores_anteriores, valores_nuevos, correlacion, creado_en) "
            + "VALUES (@id, @e, @ent, @eid, 'sincronizar', CAST(@a AS JSON), CAST(@n AS JSON), 'sincronizacion-core', @ahora)", ct,
            ("@id", identificadores.Nuevo()), ("@e", empresaId), ("@ent", entidad), ("@eid", entidadId), ("@a", anteriores), ("@n", nuevos), ("@ahora", ahora));

    private async Task AplicarParametrosAsync(JsonElement raiz, bool reemplazar, bool esDuena, Guid? empresaId, DateTimeOffset ahora, CancellationToken ct)
    {
        var querido = new HashSet<(string, string, Guid)>();
        foreach (var p in Json.Lista(raiz, "parametros"))
        {
            var codigo = Json.S(p, "codigo");
            var nivel = Json.S(p, "nivel");
            var nivelId = Json.G(p, "nivelId");
            if (nivel == "organizacion" && !esDuena)
            {
                continue;
            }

            _ = querido.Add((codigo, nivel, nivelId));
            var definicion = await sql.EscalarAsync("SELECT id FROM core_parametro_definicion WHERE codigo = @c", ct, ("@c", codigo)) as Guid? ?? throw new InvalidOperationException("core.version.parametro_desconocido: " + codigo);
            if (nivel == "organizacion")
            {
                var valor = Json.S(p, "valor");
                var previo = (await sql.ListarAsync(
                    "SELECT valor FROM core_parametro_valor WHERE parametro_id = @d AND nivel = 'organizacion' AND nivel_id = @ni", l => l.GetString(0), ct, ("@d", definicion), ("@ni", nivelId))).Select(x => (string?)x).FirstOrDefault();
                if (previo != valor)
                {
                    await BitacoraAsync("parametro_organizacion", nivelId, empresaId, previo is null ? null : JsonSerializer.Serialize(new { codigo, valor = previo }), JsonSerializer.Serialize(new { codigo, valor }), ahora, ct);
                }
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en, version) SELECT @id, @d, @n, @ni, @v, @ahora, 1 FROM DUAL "
                + "WHERE NOT EXISTS (SELECT 1 FROM core_parametro_valor WHERE parametro_id = @d AND nivel = @n AND nivel_id = @ni)", ct,
                ("@id", identificadores.Nuevo()), ("@d", definicion), ("@n", nivel), ("@ni", nivelId), ("@v", Json.S(p, "valor")), ("@ahora", ahora));
            _ = await sql.EjecutarAsync(
                "UPDATE core_parametro_valor SET valor = @v, actualizado_en = @ahora, version = version + 1 WHERE parametro_id = @d AND nivel = @n AND nivel_id = @ni AND NOT (valor <=> @v)", ct,
                ("@d", definicion), ("@n", nivel), ("@ni", nivelId), ("@v", Json.S(p, "valor")), ("@ahora", ahora));
        }

        if (!reemplazar)
        {
            return;
        }

        // Los valores de organización y de empresa son del central; los de sucursal son de la sucursal y no entran en la versión.
        var niveles = Json.Lista(raiz, "organizacion").Where(_ => esDuena).Select(o => ("organizacion", Json.G(o, "id"))).Concat(Json.Lista(raiz, "empresas").Select(e => ("empresa", Json.G(e, "id"))));
        foreach (var (nivel, nivelId) in niveles)
        {
            var existentes = await sql.ListarAsync(
                "SELECT v.id, d.codigo FROM core_parametro_valor v JOIN core_parametro_definicion d ON d.id = v.parametro_id WHERE v.nivel = @n AND v.nivel_id = @ni",
                l => (Id: l.GetGuid(0), Codigo: l.GetString(1)), ct, ("@n", nivel), ("@ni", nivelId));
            foreach (var (id, codigo) in existentes.Where(x => !querido.Contains((x.Codigo, nivel, nivelId))))
            {
                _ = await sql.EjecutarAsync("DELETE FROM core_parametro_valor WHERE id = @id", ct, ("@id", id));
            }
        }
    }
}

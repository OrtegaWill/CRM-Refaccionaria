using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base de CORE (SPEC-SYN-002 §7.2, §8.6; IT-464). <c>ExportarAsync</c> (sucursal) entrega seis bloques con la misma lectura de la conexión de la operación
/// (la lectura consistente que abre SYN); <c>CargarAsync</c> (central) aplica un bloque por identificador sin duplicar; <c>TotalesAsync</c> cuenta lo mismo en los
/// dos lados. Los datos son de la empresa de la sucursal y nunca incluyen contraseñas ni nada que las derive (§7.3).
/// </summary>
public sealed class ExportadorDeLineaBaseDeCore(ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores) : IExportadorDeLineaBase
{
    public string Modulo => "core";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        await CapturaDeCore.ComprobarAsync(sql, empresaId, sucursalId, cancelacion);
        var numero = 0;
        foreach (var seccion in CapturaDeCore.SeccionesDeLineaBase)
        {
            numero++;
            yield return new BloqueDeLineaBase(Modulo, numero, await CapturaDeCore.EscribirAsync(sql, seccion, [seccion], empresaId, sucursalId, cancelacion));
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        using var documento = JsonDocument.Parse(bloque.Contenido);
        var raiz = documento.RootElement;
        if (raiz.GetProperty("formato").GetInt32() != CapturaDeCore.Formato || Array.IndexOf(CapturaDeCore.SeccionesDeLineaBase, raiz.GetProperty("seccion").GetString()) < 0)
        {
            throw new InvalidOperationException("core.linea_base.formato_no_soportado");
        }

        // BR-CORE-001: el bloque debe ser de la organización, la empresa y la sucursal autenticadas; si no, se rechaza sin escribir nada.
        var motivos = await new ValidadorDeCore(sql).ValidarLineaBaseAsync(raiz, contexto, cancelacion);
        if (motivos.Count > 0)
        {
            throw new InvalidOperationException("core.linea_base.rechazada: " + string.Join(" | ", motivos));
        }

        await new AplicadorDeCore(sql, reloj, identificadores).AplicarAsync(raiz, reemplazar: false, cancelacion, contexto);
    }

    public async Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        // Sin fechas en los datos de CORE: el día o rango de la conciliación no cambia nada.
        var empresa = await sql.EscalarAsync("SELECT empresa_id FROM core_sucursal WHERE id = @s", cancelacion, ("@s", sucursalId)) as Guid?;
        var totales = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        if (empresa is { } e)
        {
            foreach (var seccion in CapturaDeCore.SeccionesDeLineaBase)
            {
                foreach (var lista in CapturaDeCore.ListasDe(seccion, conSucursal: true))
                {
                    totales[lista.Nombre] = await sql.ContarAsync($"SELECT COUNT(*) FROM ({lista.Consulta}) t", cancelacion, CapturaDeCore.Parametros(e, sucursalId));
                }
            }

            totales["foliosEmitidos"] = Convert.ToDecimal(
                await sql.EscalarAsync("SELECT COALESCE(SUM(folios_emitidos), 0) FROM core_serie_folio WHERE empresa_id = @e AND sucursal_id = @s", cancelacion, ("@e", e), ("@s", sucursalId)),
                System.Globalization.CultureInfo.InvariantCulture);
        }

        return new TotalesDeModulo(Modulo, totales);
    }
}

/// <summary>
/// La sección de CORE de la versión de ámbito <c>empresa</c> (SPEC-SYN-002 §8.5; IT-464). <c>ExportarAsync</c> (central) arma el bloque canónico <c>{ formato, seccion: "core", … }</c>
/// y rechaza publicar si dos sucursales de la empresa repiten un prefijo de serie para el mismo tipo de documento (§6, efectos). <c>ValidarAsync</c> y <c>ActivarAsync</c>
/// (sucursal) ignoran los bloques de otra sección (CAT, VEN…): cada módulo valida y activa lo suyo dentro del mismo ámbito. La versión de CORE es
/// <see cref="VersionDeCore.Resumen"/>.
/// </summary>
public sealed class SeccionDeVersionDeCore(ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores) : ISeccionDeVersion
{
    public string Ambito => "empresa";

    public async Task<BloqueDeVersion> ExportarAsync(Guid empresaId, CancellationToken cancelacion)
    {
        await CapturaDeCore.ComprobarAsync(sql, empresaId, null, cancelacion);
        var repetidos = await sql.ListarAsync(
            "SELECT tipo_documento, prefijo FROM core_serie_folio WHERE empresa_id = @e AND prefijo <> '' GROUP BY tipo_documento, prefijo HAVING COUNT(DISTINCT sucursal_id) > 1 ORDER BY tipo_documento, prefijo",
            l => l.GetString(0) + ":" + l.GetString(1), cancelacion, ("@e", empresaId));
        if (repetidos.Count > 0)
        {
            throw new InvalidOperationException("core.serie.prefijo_repetido: " + string.Join("; ", repetidos));
        }

        return new BloqueDeVersion(Ambito, await CapturaDeCore.EscribirAsync(sql, CapturaDeCore.Version, CapturaDeCore.SeccionesDeVersion, empresaId, null, cancelacion));
    }

    public Task<IReadOnlyList<string>> ValidarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        return new ValidadorDeCore(sql).ValidarAsync(bloque.Contenido, cancelacion);
    }

    public async Task ActivarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        using var documento = JsonDocument.Parse(bloque.Contenido);
        if (!ValidadorDeCore.EsDeCore(documento.RootElement))
        {
            return;
        }

        await new AplicadorDeCore(sql, reloj, identificadores).AplicarAsync(documento.RootElement, reemplazar: true, cancelacion);
    }
}

/// <summary>Los motivos por los que un bloque de CORE no se puede activar (SPEC-SYN-002 §8.5 punto 2): formato, secretos, permisos y parámetros desconocidos, referencias y claves repetidas.</summary>
internal sealed class ValidadorDeCore(ComandosSql sql)
{
    private static readonly string[] NombresSecretos = ["contrasena", "resumen", "token", "llave", "secreto", "password", "intentos", "bloqueado"];

    private static readonly string[] ListasRequeridas =
        ["organizacion", "empresas", "sucursales", "roles", "rolPermisos", "usuarios", "asignaciones", "parametros", "monedas", "formasDePago", "motivos"];

    public static bool EsDeCore(JsonElement raiz) =>
        raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("seccion", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() == CapturaDeCore.Version;

    public async Task<IReadOnlyList<string>> ValidarAsync(string contenido, CancellationToken ct)
    {
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(contenido);
        }
        catch (JsonException)
        {
            return ["core.version.formato_invalido: el bloque no es JSON."];
        }

        using (documento)
        {
            var raiz = documento.RootElement;
            if (!EsDeCore(raiz))
            {
                return [];
            }

            var motivos = new List<string>();
            if (!raiz.TryGetProperty("formato", out var formato) || formato.ValueKind != JsonValueKind.Number || formato.GetInt32() != CapturaDeCore.Formato)
            {
                return ["core.version.formato_no_soportado"];
            }

            if (ContieneSecretos(raiz))
            {
                motivos.Add("core.version.dato_secreto: el bloque trae contraseñas, llaves o tokens.");
            }

            var faltantes = ListasRequeridas.Where(n => !raiz.TryGetProperty(n, out var l) || l.ValueKind != JsonValueKind.Array).ToList();
            if (faltantes.Count > 0)
            {
                motivos.Add("core.version.formato_invalido: faltan " + string.Join(", ", faltantes));
                return motivos;
            }

#pragma warning disable CA1031 // Cualquier propiedad con otro tipo o valor ilegible es «formato inválido», no una falla del servidor.
            try
            {
                await ComprobarReferenciasAsync(raiz, motivos, ct);
            }
            catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or JsonException)
            {
                motivos.Add("core.version.formato_invalido: " + ex.GetType().Name);
            }
#pragma warning restore CA1031

            return motivos;
        }
    }

    /// <summary>
    /// Los motivos por los que un bloque de línea base no se puede cargar en el central (BR-CORE-001): secretos, organización o empresa distintas de las de la sucursal
    /// autenticada, una fila de otra empresa o sucursal, referencias que faltan y un identificador que ya es de otra empresa en la base (no se toca aunque se conozca su UUID).
    /// </summary>
    public async Task<IReadOnlyList<string>> ValidarLineaBaseAsync(JsonElement raiz, ContextoDeCarga contexto, CancellationToken ct)
    {
        var motivos = new List<string>();
        if (ContieneSecretos(raiz))
        {
            motivos.Add("core.version.dato_secreto: el bloque trae contraseñas, llaves o tokens.");
        }

#pragma warning disable CA1031 // Cualquier propiedad con otro tipo o valor ilegible es «formato inválido», no una falla del servidor.
        try
        {
            await ComprobarLineaBaseAsync(raiz, contexto, motivos, ct);
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or JsonException)
        {
            motivos.Add("core.version.formato_invalido: " + ex.GetType().Name);
        }
#pragma warning restore CA1031

        return motivos;
    }

    /// <summary>T6: la zona propia de una sucursal, si viene, es IANA conocida (nula o ausente = hereda).</summary>
    private static void ComprobarZonas(JsonElement raiz, List<string> motivos)
    {
        foreach (var o in Json.Lista(raiz, "sucursales"))
        {
            if (Json.SONulo(o, "zonaHoraria") is { } zona && !Validaciones.EsZonaIanaConocida(zona))
            {
                motivos.Add("core.sucursal.zona_invalida: " + Json.G(o, "id"));
            }
        }
    }

    /// <summary>
    /// IT-482 (m4, BR-CORE-001): una empresa que no es la dueña de la organización solo puede traer su fila y sus parámetros de nivel organización iguales a los
    /// guardados; si traen otra cosa se rechaza todo el bloque (la aplicación ignora esas listas para quien no es dueña).
    /// </summary>
    private async Task ComprobarDuenaAsync(JsonElement raiz, string prefijo, ContextoDeCarga? contexto, List<string> motivos, CancellationToken ct)
    {
        var organizaciones = Json.Lista(raiz, "organizacion").ToList();
        var empresas = Json.Lista(raiz, "empresas").ToList();
        // La línea base llega en varios bloques y solo uno trae la organización y la empresa: quién carga lo dice el contexto autenticado, no el bloque.
        Guid? organizacionId = contexto?.OrganizacionId ?? (organizaciones.Count == 1 ? Json.G(organizaciones[0], "id") : null);
        Guid? empresaId = contexto?.EmpresaId ?? (empresas.Count == 1 ? Json.G(empresas[0], "id") : null);
        if (organizacionId is not { } org || empresaId is not { } emp)
        {
            return;
        }

        var duena = await sql.EscalarAsync("SELECT empresa_duena_id FROM core_organizacion WHERE id = @o", ct, ("@o", org)) as Guid?;
        if (duena is null || duena == emp)
        {
            return;
        }

        foreach (var o in organizaciones.Where(o => Json.G(o, "id") == org))
        {
            if (await sql.ContarAsync(
                "SELECT COUNT(*) FROM core_organizacion WHERE id = @o AND nombre <=> @n AND activo <=> @a", ct,
                ("@o", org), ("@n", Json.S(o, "nombre")), ("@a", Json.B(o, "activo"))) == 0)
            {
                motivos.Add($"core.{prefijo}.organizacion_ajena: organizacion");
            }
        }

        foreach (var p in Json.Lista(raiz, "parametros").Where(p => Json.S(p, "nivel") == "organizacion"))
        {
            if (await sql.ContarAsync(
                "SELECT COUNT(*) FROM core_parametro_valor v JOIN core_parametro_definicion d ON d.id = v.parametro_id WHERE d.codigo = @c AND v.nivel = 'organizacion' AND v.nivel_id = @o AND v.valor <=> @v",
                ct, ("@c", Json.S(p, "codigo")), ("@o", org), ("@v", Json.S(p, "valor"))) == 0)
            {
                motivos.Add($"core.{prefijo}.organizacion_ajena: parametro " + Json.S(p, "codigo"));
            }
        }
    }

    private async Task ComprobarLineaBaseAsync(JsonElement raiz, ContextoDeCarga c, List<string> motivos, CancellationToken ct)
    {
        ComprobarZonas(raiz, motivos);
        await ComprobarDuenaAsync(raiz, "linea_base", c, motivos, ct);
        foreach (var o in Json.Lista(raiz, "organizacion").Where(o => Json.G(o, "id") != c.OrganizacionId))
        {
            motivos.Add("core.linea_base.otra_organizacion: " + Json.G(o, "id"));
        }

        foreach (var e in Json.Lista(raiz, "empresas").Where(e => Json.G(e, "id") != c.EmpresaId || Json.G(e, "organizacionId") != c.OrganizacionId))
        {
            motivos.Add("core.linea_base.otra_empresa: " + Json.G(e, "id"));
        }

        ComprobarDuenio(raiz, ["sucursales", "roles", "monedas", "formasDePago", "motivos", "series"], "empresaId", c.EmpresaId, motivos);
        ComprobarDuenio(raiz, ["usuarios"], "organizacionId", c.OrganizacionId, motivos);
        ComprobarDuenio(raiz, ["series"], "sucursalId", c.SucursalId, motivos);

        // Un identificador que ya existe en la base como de otra empresa u organización no se toca, aunque el bloque lo traiga con los datos de la empresa propia.
        await ComprobarAjenosAsync(raiz, "empresas", "core_empresa", "organizacion_id", c.OrganizacionId, motivos, ct);
        foreach (var (lista, tabla) in new[] { ("sucursales", "core_sucursal"), ("roles", "core_rol"), ("monedas", "core_moneda"), ("formasDePago", "core_forma_pago"), ("motivos", "core_motivo"), ("series", "core_serie_folio") })
        {
            await ComprobarAjenosAsync(raiz, lista, tabla, "empresa_id", c.EmpresaId, motivos, ct);
        }

        await ComprobarAjenosAsync(raiz, "series", "core_serie_folio", "sucursal_id", c.SucursalId, motivos, ct);
        await ComprobarAjenosAsync(raiz, "usuarios", "core_usuario", "organizacion_id", c.OrganizacionId, motivos, ct);
        // B1-bis: un usuario ya existente solo se acepta si ya tiene una asignación en la empresa de la sucursal (el exportador solo manda esos); uno nuevo sí.
        foreach (var u in Json.Lista(raiz, "usuarios"))
        {
            var id = Json.G(u, "id");
            var deOtraEmpresa = await sql.ContarAsync(
                "SELECT COUNT(*) FROM core_usuario u WHERE u.id = @id AND NOT EXISTS (SELECT 1 FROM core_asignacion_rol a JOIN core_rol r ON r.id = a.rol_id WHERE a.usuario_id = u.id AND r.empresa_id = @e)",
                ct, ("@id", id), ("@e", c.EmpresaId));
            if (deOtraEmpresa > 0)
            {
                motivos.Add("core.linea_base.otra_empresa: usuario " + id);
            }
        }

        // m5: de las sucursales solo se modifica la propia; las hermanas se aceptan si no existen o si no cambian.
        foreach (var s in Json.Lista(raiz, "sucursales").Where(s => Json.G(s, "id") != c.SucursalId))
        {
            var cambia = await sql.ContarAsync(
                "SELECT COUNT(*) FROM core_sucursal WHERE id = @id AND NOT (codigo <=> @c AND nombre <=> @n AND zona_horaria <=> @z AND estado <=> @e)",
                ct, ("@id", Json.G(s, "id")), ("@c", Json.S(s, "codigo")), ("@n", Json.S(s, "nombre")), ("@z", Json.SONulo(s, "zonaHoraria")), ("@e", Json.S(s, "estado")));
            if (cambia > 0)
            {
                motivos.Add("core.linea_base.otra_sucursal: " + Json.G(s, "id"));
            }
        }

        foreach (var a in Json.Lista(raiz, "asignaciones"))
        {
            var ajena = await sql.ContarAsync(
                "SELECT COUNT(*) FROM core_asignacion_rol a LEFT JOIN core_rol r ON r.id = a.rol_id LEFT JOIN core_usuario u ON u.id = a.usuario_id "
                + "WHERE a.id = @id AND (r.empresa_id <> @e OR u.organizacion_id <> @o)", ct, ("@id", Json.G(a, "id")), ("@e", c.EmpresaId), ("@o", c.OrganizacionId));
            if (ajena > 0)
            {
                motivos.Add("core.linea_base.otra_empresa: asignacion " + Json.G(a, "id"));
            }
        }

        // Referencias: lo que el bloque no trae debe existir ya en la empresa de la sucursal (los bloques llegan en orden: estructura, roles, usuarios…).
        var roles = Json.Lista(raiz, "roles").Select(r => Json.G(r, "id")).ToHashSet();
        var usuarios = Json.Lista(raiz, "usuarios").Select(u => Json.G(u, "id")).ToHashSet();
        foreach (var rp in Json.Lista(raiz, "rolPermisos"))
        {
            if (!roles.Contains(Json.G(rp, "rolId")))
            {
                motivos.Add("core.version.referencia_falta: rol de un permiso");
            }
        }

        foreach (var a in Json.Lista(raiz, "asignaciones"))
        {
            var rol = Json.G(a, "rolId");
            var alcance = Json.G(a, "alcanceId");
            var rolPropio = roles.Contains(rol) || await sql.ContarAsync("SELECT COUNT(*) FROM core_rol WHERE id = @r AND empresa_id = @e", ct, ("@r", rol), ("@e", c.EmpresaId)) > 0;
            var alcancePropio = Json.S(a, "tipoAlcance") switch
            {
                "organizacion" => alcance == c.OrganizacionId,
                "empresa" => alcance == c.EmpresaId,
                "sucursal" => await sql.ContarAsync("SELECT COUNT(*) FROM core_sucursal WHERE id = @s AND empresa_id = @e", ct, ("@s", alcance), ("@e", c.EmpresaId)) > 0,
                _ => false,
            };
            if (!usuarios.Contains(Json.G(a, "usuarioId")) || !rolPropio || !alcancePropio)
            {
                motivos.Add("core.linea_base.otra_empresa: asignacion " + Json.G(a, "id"));
            }
        }

        foreach (var p in Json.Lista(raiz, "parametros"))
        {
            var nivelId = Json.G(p, "nivelId");
            var propio = Json.S(p, "nivel") switch
            {
                "organizacion" => nivelId == c.OrganizacionId,
                "empresa" => nivelId == c.EmpresaId,
                "sucursal" => nivelId == c.SucursalId,
                _ => false,
            };
            if (!propio)
            {
                motivos.Add("core.linea_base.otra_empresa: parametro " + Json.S(p, "codigo"));
            }

            if (await sql.ContarAsync("SELECT COUNT(*) FROM core_parametro_definicion WHERE codigo = @c", ct, ("@c", Json.S(p, "codigo"))) == 0)
            {
                motivos.Add("core.version.parametro_desconocido: " + Json.S(p, "codigo"));
            }
        }

        if (Json.Lista(raiz, "rolPermisos").Any())
        {
            var permisos = (await sql.ListarAsync("SELECT codigo FROM core_permiso", l => l.GetString(0), ct)).ToHashSet(StringComparer.Ordinal);
            foreach (var rp in Json.Lista(raiz, "rolPermisos").Where(rp => !permisos.Contains(Json.S(rp, "permiso"))))
            {
                motivos.Add("core.version.permiso_desconocido: " + Json.S(rp, "permiso"));
            }
        }
    }

    private static void ComprobarDuenio(JsonElement raiz, string[] listas, string propiedad, Guid esperado, List<string> motivos)
    {
        foreach (var lista in listas)
        {
            foreach (var fila in Json.Lista(raiz, lista).Where(f => Json.G(f, propiedad) != esperado))
            {
                motivos.Add($"core.linea_base.otra_empresa: {lista} {Json.G(fila, "id")}");
            }
        }
    }

    private async Task ComprobarAjenosAsync(JsonElement raiz, string lista, string tabla, string columnaDuenio, Guid esperado, List<string> motivos, CancellationToken ct)
    {
        foreach (var fila in Json.Lista(raiz, lista))
        {
            var id = Json.G(fila, "id");
            var ajeno = await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla} WHERE id = @id AND {columnaDuenio} <> @d", ct, ("@id", id), ("@d", esperado));
            if (ajeno > 0)
            {
                motivos.Add($"core.linea_base.otra_empresa: {lista} {id}");
            }
        }
    }

    private static bool ContieneSecretos(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().Any(p => NombresSecretos.Any(n => p.Name.Contains(n, StringComparison.OrdinalIgnoreCase)) || ContieneSecretos(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().Any(ContieneSecretos),
        _ => false,
    };

    private async Task ComprobarReferenciasAsync(JsonElement raiz, List<string> motivos, CancellationToken ct)
    {
        var organizacion = Json.Lista(raiz, "organizacion").Select(o => Json.G(o, "id")).ToHashSet();
        var empresas = Json.Lista(raiz, "empresas").Select(o => Json.G(o, "id")).ToHashSet();
        var sucursales = Json.Lista(raiz, "sucursales").Select(o => Json.G(o, "id")).ToHashSet();
        var roles = Json.Lista(raiz, "roles").Select(o => Json.G(o, "id")).ToHashSet();
        var usuarios = Json.Lista(raiz, "usuarios").Select(o => Json.G(o, "id")).ToHashSet();

        foreach (var lista in new[] { "organizacion", "empresas", "sucursales", "roles", "usuarios", "asignaciones", "monedas", "formasDePago", "motivos" })
        {
            var ids = Json.Lista(raiz, lista).Select(o => Json.G(o, "id")).ToList();
            if (ids.Count != ids.Distinct().Count())
            {
                motivos.Add($"core.version.id_repetido: {lista}");
            }
        }

        ComprobarZonas(raiz, motivos);
        await ComprobarDuenaAsync(raiz, "version", null, motivos, ct);

        if (organizacion.Count != 1 || empresas.Count != 1)
        {
            motivos.Add("core.version.formato_invalido: una organización y una empresa por bloque");
        }

        // m1: la empresa del bloque es la empresa local (si la base ya tiene empresa) y cada fila es de la empresa del bloque.
        if (empresas.Count == 1)
        {
            var empresa = empresas.Single();
            if (await sql.ContarAsync("SELECT COUNT(*) FROM core_empresa", ct) > 0 && await sql.ContarAsync("SELECT COUNT(*) FROM core_empresa WHERE id = @e", ct, ("@e", empresa)) == 0)
            {
                motivos.Add("core.version.otra_empresa: la empresa del bloque no es la de esta base");
            }

            ComprobarDuenio(raiz, ["sucursales", "roles", "monedas", "formasDePago", "motivos"], "empresaId", empresa, motivos);
        }

        var permisos = (await sql.ListarAsync("SELECT codigo FROM core_permiso", l => l.GetString(0), ct)).ToHashSet(StringComparer.Ordinal);
        foreach (var rp in Json.Lista(raiz, "rolPermisos"))
        {
            if (!roles.Contains(Json.G(rp, "rolId")))
            {
                motivos.Add("core.version.referencia_falta: rol de un permiso");
            }

            if (!permisos.Contains(Json.S(rp, "permiso")))
            {
                motivos.Add("core.version.permiso_desconocido: " + Json.S(rp, "permiso"));
            }
        }

        foreach (var a in Json.Lista(raiz, "asignaciones"))
        {
            var alcance = Json.G(a, "alcanceId");
            var existe = Json.S(a, "tipoAlcance") switch
            {
                "organizacion" => organizacion.Contains(alcance),
                "empresa" => empresas.Contains(alcance),
                "sucursal" => sucursales.Contains(alcance),
                _ => false,
            };
            if (!usuarios.Contains(Json.G(a, "usuarioId")) || !roles.Contains(Json.G(a, "rolId")) || !existe)
            {
                motivos.Add("core.version.referencia_falta: asignación " + Json.G(a, "id"));
            }
        }

        foreach (var p in Json.Lista(raiz, "parametros"))
        {
            // Los valores de sucursal son de la sucursal y el umbral de confirmación de versiones no viaja en la versión en ningún nivel: si viajara, quien
            // publica podría subirlo en la misma publicación (política de precios E7; IT-704).
            if (Json.SONulo(p, "nivel") == "sucursal" || Json.S(p, "codigo") == ParametrosDeVersion.ConfirmarSiCambianPct)
            {
                motivos.Add("core.version.parametro_de_sucursal: " + Json.S(p, "codigo"));
                continue;
            }

            if (await sql.ContarAsync("SELECT COUNT(*) FROM core_parametro_definicion WHERE codigo = @c", ct, ("@c", Json.S(p, "codigo"))) == 0)
            {
                motivos.Add("core.version.parametro_desconocido: " + Json.S(p, "codigo"));
            }
        }

        // Una clave que ya usa otra fila de la base de la sucursal haría fallar la activación: se avisa antes.
        await ClavesRepetidasAsync(raiz, "sucursales", "core_sucursal", "empresa_id", "empresaId", "codigo", "codigo", motivos, ct);
        await ClavesRepetidasAsync(raiz, "roles", "core_rol", "empresa_id", "empresaId", "nombre", "nombre", motivos, ct);
        await ClavesRepetidasAsync(raiz, "usuarios", "core_usuario", "organizacion_id", "organizacionId", "nombre_acceso", "nombreAcceso", motivos, ct);
        await ClavesRepetidasAsync(raiz, "monedas", "core_moneda", "empresa_id", "empresaId", "clave", "clave", motivos, ct);
        await ClavesRepetidasAsync(raiz, "formasDePago", "core_forma_pago", "empresa_id", "empresaId", "clave", "clave", motivos, ct);
        await ClavesRepetidasAsync(raiz, "motivos", "core_motivo", "empresa_id", "empresaId", "clave", "clave", motivos, ct);
    }

    private async Task ClavesRepetidasAsync(
        JsonElement raiz, string lista, string tabla, string columnaDuenio, string propiedadDuenio, string columnaClave, string propiedadClave, List<string> motivos, CancellationToken ct)
    {
        // m3: dos filas del mismo bloque con la misma clave y otro id también chocan, aunque la base aún no tenga ninguna.
        var repetidas = Json.Lista(raiz, lista).GroupBy(f => (Json.G(f, propiedadDuenio), Json.S(f, propiedadClave).ToUpperInvariant())).Where(g => g.Select(f => Json.G(f, "id")).Distinct().Count() > 1);
        foreach (var grupo in repetidas)
        {
            motivos.Add($"core.version.clave_repetida: {lista} {Json.S(grupo.First(), propiedadClave)}");
        }

        foreach (var fila in Json.Lista(raiz, lista))
        {
            var otra = await sql.ContarAsync(
                $"SELECT COUNT(*) FROM {tabla} WHERE {columnaDuenio} = @d AND {columnaClave} = @k AND id <> @id", ct,
                ("@d", Json.G(fila, propiedadDuenio)), ("@k", Json.S(fila, propiedadClave)), ("@id", Json.G(fila, "id")));
            if (otra > 0)
            {
                motivos.Add($"core.version.clave_repetida: {lista} {Json.S(fila, propiedadClave)}");
            }
        }
    }
}

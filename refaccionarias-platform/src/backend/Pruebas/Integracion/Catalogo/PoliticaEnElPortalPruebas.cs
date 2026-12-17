using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-702 (SPEC-CAT-002 §5 «Desde el portal central»; SPEC-SYN-003 §6 «Política de precios»; enmienda E8): la política de precio de sucursal desde el
/// portal. Alta y cambio con <c>version</c>, origen con el usuario del portal y sin terminal, bitácora con la empresa y sin sucursal, sin evento, y la
/// política en el bloque de la versión. Alcance: dos organizaciones, la otra empresa de la misma organización, consulta del gerente (D1) y cambio solo
/// con <c>cat.precio.administrar</c> de toda la empresa. Las siete mutaciones de la ficha. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class PoliticaEnElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Ruta = "/cat/politicas-precio-sucursal";
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid OtraEmpresaA = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S3 = Guid.Parse("00000000-0000-7000-8000-000000702003");
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000007020b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000007020b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000007020b3");
    private static readonly Guid Lista = Guid.Parse("00000000-0000-7000-8000-000000702101");
    private static readonly Guid ListaOtra = Guid.Parse("00000000-0000-7000-8000-000000702102");
    private static readonly Guid Categoria = Guid.Parse("00000000-0000-7000-8000-000000702201");
    private static readonly Guid PoliticaOtra = Guid.Parse("00000000-0000-7000-8000-000000702301");

    private sealed record Cuenta(Guid UsuarioId, byte[] Secreto);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static List<string> Ids(JsonElement cuerpo) => [.. cuerpo.GetProperty("datos").EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];

    /// <summary>
    /// Central con la organización A del escenario (EmpresaA con S1 y S2; OtraEmpresaA con S3), una lista y una categoría en EmpresaA, una lista y una
    /// política en OtraEmpresaA, y una organización B con su empresa y sucursal.
    /// </summary>
    private async Task<EscenarioCentral> MundoAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        const string Moneda = "UUID_TO_BIN('00000000-0000-7000-8000-000000d10001')";
        foreach (var sql in new[]
        {
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{S3}'), UUID_TO_BIN('{OtraEmpresaA}'), 'S3', 'Sucursal Tres', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{OrganizacionB}'), 'Organización Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{OrganizacionB}'), 'Empresa Ficticia Uno', 'EMP1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{SucursalB}'), UUID_TO_BIN('{EmpresaB}'), 'S1', 'Sucursal Uno', UTC_TIMESTAMP(3))",
            $"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('{Categoria}'), UUID_TO_BIN('{EmpresaA}'), 'FILTROS', 'Filtros ficticios', UTC_TIMESTAMP(3))",
            $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, creado_en) VALUES (UUID_TO_BIN('{Lista}'), UUID_TO_BIN('{EmpresaA}'), 'MOSTRADOR', 'Mostrador', {Moneda}, UTC_TIMESTAMP(3))",
            $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, creado_en) VALUES (UUID_TO_BIN('{ListaOtra}'), UUID_TO_BIN('{OtraEmpresaA}'), 'MOSTRADOR', 'Mostrador', {Moneda}, UTC_TIMESTAMP(3))",
            "INSERT INTO cat_politica_precio_sucursal (id, empresa_id, lista_precio_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde, creado_en) "
            + $"VALUES (UUID_TO_BIN('{PoliticaOtra}'), UUID_TO_BIN('{OtraEmpresaA}'), UUID_TO_BIN('{ListaOtra}'), -7.25, 3.5, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))",
        })
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return c;
    }

    private static async Task<NavegadorDePortal> EntrarAsync(EscenarioCentral c, string correo, byte[] secreto)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, organizacion, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        return new Cuenta(Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!), Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!));
    }

    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, Guid empresa, string tipo, Guid alcance, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{empresa}'), 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        if (permisos.Length > 0)
        {
            _ = await c.EjecutarSqlAsync(
                $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
            Assert.Equal((long)permisos.Length, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = UUID_TO_BIN('{rol}')"));
        }

        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), UUID_TO_BIN('{rol}'), '{tipo}', UUID_TO_BIN('{alcance}'), UTC_TIMESTAMP(3))");
    }

    /// <summary>Una persona de la organización A con un rol de la empresa A, con el alcance dado.</summary>
    private static async Task<(NavegadorDePortal Navegador, Guid UsuarioId)> PersonaAsync(EscenarioCentral c, string correo, string tipo, Guid alcance, params string[] permisos)
    {
        var cuenta = await CuentaAsync(c, EscenarioDeSesion.OrganizacionId, correo, administra: false);
        await AsignarAsync(c, cuenta.UsuarioId, EmpresaA, tipo, alcance, permisos);
        return (await EntrarAsync(c, correo, cuenta.Secreto), cuenta.UsuarioId);
    }

    private static Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)> Fijar(NavegadorDePortal n, object cuerpo, string consulta = "") =>
        n.EnviarAsync("PUT", Ruta + consulta, cuerpo);

    [Fact(Timeout = 300_000)]
    public async Task IT702_alta_y_cambio_con_version_origen_del_portal_bitacora_de_la_empresa_sin_evento_y_en_la_version()
    {
        await using var c = await MundoAsync();
        var (n, usuario) = await PersonaAsync(c, "admin.702@ficticia.invalid", "empresa", EmpresaA, "cat.precio.administrar", "cat.precio.consultar");

        // Alta sin empresaId: la sesión alcanza una sola empresa. Contrato con literales propios.
        var alta = await Fijar(n, new { listaPrecioId = Lista, variacionMinPct = -12.5m, variacionMaxPct = 4.25m });
        Assert.Equal(HttpStatusCode.OK, alta.Estado);
        Assert.Equal(
            new[] { "id", "listaPrecioId", "categoriaId", "variacionMinPct", "variacionMaxPct", "activa", "vigenteDesde", "version" },
            alta.Cuerpo.EnumerateObject().Select(p => p.Name).ToArray());
        var id = alta.Cuerpo.GetProperty("id").GetString()!;
        Assert.Equal(Lista.ToString(), alta.Cuerpo.GetProperty("listaPrecioId").GetString());
        Assert.Equal(JsonValueKind.Null, alta.Cuerpo.GetProperty("categoriaId").ValueKind);
        Assert.Equal(-12.5m, alta.Cuerpo.GetProperty("variacionMinPct").GetDecimal());
        Assert.Equal(4.25m, alta.Cuerpo.GetProperty("variacionMaxPct").GetDecimal());
        Assert.True(alta.Cuerpo.GetProperty("activa").GetBoolean());
        Assert.Equal(1, alta.Cuerpo.GetProperty("version").GetInt32());

        // Origen: el usuario del portal, sin terminal, en la empresa resuelta.
        var donde = $"id = UUID_TO_BIN('{id}')";
        Assert.Equal(usuario.ToString(), await c.EscalarAsync($"SELECT BIN_TO_UUID(creado_por) FROM cat_politica_precio_sucursal WHERE {donde}"));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_politica_precio_sucursal WHERE {donde} AND dispositivo_id IS NULL"));
        Assert.Equal(EmpresaA.ToString(), await c.EscalarAsync($"SELECT BIN_TO_UUID(empresa_id) FROM cat_politica_precio_sucursal WHERE {donde}"));

        // Cambio con la versión; luego la versión vieja da 409 y sin versión, 422.
        var cambio = await Fijar(n, new { listaPrecioId = Lista, variacionMaxPct = 6.75m, version = 1 }, $"?empresaId={EmpresaA}");
        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        Assert.Equal(2, cambio.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(id, cambio.Cuerpo.GetProperty("id").GetString());
        Assert.Equal(-12.5m, cambio.Cuerpo.GetProperty("variacionMinPct").GetDecimal());
        Assert.Equal(6.75m, cambio.Cuerpo.GetProperty("variacionMaxPct").GetDecimal());
        var vieja = await Fijar(n, new { listaPrecioId = Lista, variacionMaxPct = 8m, version = 1 });
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", Codigo(vieja));
        var sinVersion = await Fijar(n, new { listaPrecioId = Lista, variacionMaxPct = 8m });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinVersion.Estado);
        Assert.Equal("core.datos_invalidos", Codigo(sinVersion));
        Assert.Equal(6.75m, await c.EscalarAsync($"SELECT variacion_max_pct FROM cat_politica_precio_sucursal WHERE {donde}"));
        Assert.Equal(usuario.ToString(), await c.EscalarAsync($"SELECT BIN_TO_UUID(actualizado_por) FROM cat_politica_precio_sucursal WHERE {donde}"));

        // Bitácora: alta y cambio, con la empresa, sin sucursal, con el usuario del portal.
        var bitacora = $"FROM core_bitacora WHERE entidad = 'cat_politica_precio_sucursal' AND entidad_id = UUID_TO_BIN('{id}')";
        Assert.Equal(2L, await c.EscalarAsync($"SELECT COUNT(*) {bitacora}"));
        Assert.Equal(2L, await c.EscalarAsync($"SELECT COUNT(*) {bitacora} AND empresa_id = UUID_TO_BIN('{EmpresaA}') AND sucursal_id IS NULL AND usuario_id = UUID_TO_BIN('{usuario}')"));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) {bitacora} AND accion = 'cambio' AND JSON_EXTRACT(valores_nuevos, '$.variacionMaxPct') = 6.75"));

        // Sin evento: la política viaja en la versión.
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_bandeja_salida"));
        await using (var alcance = c.Servicios.CreateAsyncScope())
        {
            var seccion = alcance.ServiceProvider.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single();
            var bloque = await alcance.ServiceProvider.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct => Plataforma.Compartido.Resultado.Correcto(await seccion.ExportarAsync(EmpresaA, ct)), CancellationToken.None);
            var politicas = JsonElement.Parse(bloque.Valor.Contenido).GetProperty("politicas").ToString();
            Assert.Contains(id, politicas, StringComparison.Ordinal);
            Assert.DoesNotContain(PoliticaOtra.ToString(), politicas, StringComparison.Ordinal);
        }

        // Lectura: solo la de la empresa, con el contrato de página.
        var lista = await n.EnviarAsync("GET", Ruta);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal(new[] { "datos", "pagina", "tamano", "total" }, lista.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal([id], Ids(lista.Cuerpo));
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, lista.Cuerpo.GetProperty("datos")[0].GetProperty("version").GetInt32());
        Assert.Empty(Ids((await n.EnviarAsync("GET", $"{Ruta}?listaPrecioId={Guid.CreateVersion7()}")).Cuerpo));
        Assert.Equal(HttpStatusCode.BadRequest, (await n.EnviarAsync("GET", $"{Ruta}?empresaId=no-es-guid")).Estado);

        // Con categoría: otra política de la misma lista.
        var deCategoria = await Fijar(n, new { listaPrecioId = Lista, categoriaId = Categoria, variacionMinPct = -3m, variacionMaxPct = 2m });
        Assert.Equal(HttpStatusCode.OK, deCategoria.Estado);
        Assert.Equal(Categoria.ToString(), deCategoria.Cuerpo.GetProperty("categoriaId").GetString());
        Assert.Equal(2, (await n.EnviarAsync("GET", Ruta)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 300_000)]
    public async Task IT702_la_regla_del_rango_es_la_misma_que_en_la_sucursal_y_sin_valores_por_omision()
    {
        await using var c = await MundoAsync();
        var (n, _) = await PersonaAsync(c, "rango.702@ficticia.invalid", "empresa", EmpresaA, "cat.precio.administrar");

        async Task InvalidoAsync(object cuerpo, string campo)
        {
            var r = await Fijar(n, cuerpo);
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{campo}: {(int)r.Estado} {r.Cuerpo}");
            Assert.Equal("core.datos_invalidos", Codigo(r));
            Assert.Contains(r.Cuerpo.GetProperty("detalle").EnumerateArray(), d => d.GetProperty("campo").GetString() == campo);
        }

        // D2: sin mínimo o sin máximo no hay alta (DP-26 es dato de Ortega).
        await InvalidoAsync(new { listaPrecioId = Lista, variacionMaxPct = 5m }, "variacionMinPct");
        await InvalidoAsync(new { listaPrecioId = Lista, variacionMinPct = -5m }, "variacionMaxPct");
        await InvalidoAsync(new { variacionMinPct = -5m, variacionMaxPct = 5m }, "listaPrecioId");
        await InvalidoAsync(new { listaPrecioId = Lista, variacionMinPct = 6m, variacionMaxPct = 5m }, "variacionMinPct");
        await InvalidoAsync(new { listaPrecioId = Lista, variacionMinPct = -100.5m, variacionMaxPct = 5m }, "variacionMinPct");
        await InvalidoAsync(new { listaPrecioId = Lista, variacionMinPct = -5.12345m, variacionMaxPct = 5m }, "variacionMinPct");
        await InvalidoAsync(new { listaPrecioId = Lista, variacionMinPct = -5m, variacionMaxPct = 1000m }, "variacionMaxPct");
        await InvalidoAsync(new { listaPrecioId = Lista, variacionMinPct = -5m, variacionMaxPct = 5m, vigenteDesde = c.Reloj.Ahora.AddDays(-1) }, "vigenteDesde");
        await InvalidoAsync(new { listaPrecioId = Lista, categoriaId = Guid.CreateVersion7(), variacionMinPct = -5m, variacionMaxPct = 5m }, "categoriaId");

        // La lista de la otra empresa de la organización no es de la empresa resuelta: 422, sin escribir en ninguna.
        await InvalidoAsync(new { listaPrecioId = ListaOtra, variacionMinPct = -5m, variacionMaxPct = 5m }, "listaPrecioId");

        // Una que ya rige no se programa a futuro.
        var alta = await Fijar(n, new { listaPrecioId = Lista, variacionMinPct = -100m, variacionMaxPct = 5m });
        Assert.Equal(HttpStatusCode.OK, alta.Estado);
        await InvalidoAsync(new { listaPrecioId = Lista, version = 1, vigenteDesde = c.Reloj.Ahora.AddDays(2) }, "vigenteDesde");
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_politica_precio_sucursal WHERE empresa_id = UUID_TO_BIN('" + EmpresaA + "')"));
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_politica_precio_sucursal WHERE empresa_id = UUID_TO_BIN('" + OtraEmpresaA + "')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT702_dos_organizaciones_y_la_otra_empresa_sin_alcance_responden_404_sin_escribir()
    {
        await using var c = await MundoAsync();
        var (a, _) = await PersonaAsync(c, "solo.a.702@ficticia.invalid", "empresa", EmpresaA, "cat.precio.administrar", "cat.precio.consultar");
        var cuentaB = await CuentaAsync(c, OrganizacionB, "dueno.b.702@ficticia.invalid", administra: true);
        var b = await EntrarAsync(c, "dueno.b.702@ficticia.invalid", cuentaB.Secreto);
        Assert.Equal(HttpStatusCode.OK, (await Fijar(a, new { listaPrecioId = Lista, variacionMinPct = -9m, variacionMaxPct = 9m })).Estado);

        async Task NoExisteAsync(NavegadorDePortal n, string metodo, string ruta, object? cuerpo = null)
        {
            var r = await n.EnviarAsync(metodo, ruta, cuerpo);
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{metodo} {ruta}: {(int)r.Estado}");
            Assert.Equal("core.no_existe", Codigo(r));
        }

        // Otra organización: ni con el id de la empresa A.
        await NoExisteAsync(b, "GET", $"{Ruta}?empresaId={EmpresaA}");
        await NoExisteAsync(b, "PUT", $"{Ruta}?empresaId={EmpresaA}", new { listaPrecioId = Lista, variacionMinPct = -1m, variacionMaxPct = 1m, version = 1 });
        await NoExisteAsync(b, "GET", $"{Ruta}?empresaId={Guid.CreateVersion7()}");

        // Lo propio de B responde y no trae nada de A (sin empresaId: su única empresa).
        var deB = await b.EnviarAsync("GET", Ruta);
        Assert.Equal(HttpStatusCode.OK, deB.Estado);
        Assert.Empty(Ids(deB.Cuerpo));

        // Misma organización, la otra empresa sin rol en ella: empresaId no amplía el alcance.
        await NoExisteAsync(a, "GET", $"{Ruta}?empresaId={OtraEmpresaA}");
        await NoExisteAsync(a, "PUT", $"{Ruta}?empresaId={OtraEmpresaA}", new { listaPrecioId = ListaOtra, variacionMinPct = -1m, variacionMaxPct = 1m, version = 1 });

        // La política de la otra empresa no aparece en la de A.
        Assert.DoesNotContain(PoliticaOtra.ToString(), (await a.EnviarAsync("GET", Ruta)).Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.Equal(-7.25m, await c.EscalarAsync($"SELECT variacion_min_pct FROM cat_politica_precio_sucursal WHERE id = UUID_TO_BIN('{PoliticaOtra}')"));
        Assert.Equal(1L, Convert.ToInt64(await c.EscalarAsync($"SELECT version FROM cat_politica_precio_sucursal WHERE id = UUID_TO_BIN('{PoliticaOtra}')"), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_politica_precio_sucursal WHERE empresa_id = UUID_TO_BIN('" + EmpresaB + "')"));

        // El dueño de A (varias empresas) debe decir cuál; con ella, ve la otra empresa.
        var duena = await CuentaAsync(c, EscenarioDeSesion.OrganizacionId, "duena.702@ficticia.invalid", administra: true);
        var d = await EntrarAsync(c, "duena.702@ficticia.invalid", duena.Secreto);
        var sinEmpresa = await d.EnviarAsync("GET", Ruta);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinEmpresa.Estado);
        Assert.Equal("core.datos_invalidos", Codigo(sinEmpresa));
        Assert.Equal([PoliticaOtra.ToString()], Ids((await d.EnviarAsync("GET", $"{Ruta}?empresaId={OtraEmpresaA}")).Cuerpo));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT702_consulta_el_gerente_y_solo_cambia_quien_administra_precios_de_toda_la_empresa()
    {
        await using var c = await MundoAsync();
        var (admin, _) = await PersonaAsync(c, "admin.702b@ficticia.invalid", "empresa", EmpresaA, "cat.precio.administrar", "cat.precio.consultar");
        Assert.Equal(HttpStatusCode.OK, (await Fijar(admin, new { listaPrecioId = Lista, variacionMinPct = -9m, variacionMaxPct = 9m })).Estado);

        // Solo consulta de empresa: lee y el PUT da 403 sin escribir.
        var (consulta, _) = await PersonaAsync(c, "consulta.702@ficticia.invalid", "empresa", EmpresaA, "cat.precio.consultar");
        Assert.Single(Ids((await consulta.EnviarAsync("GET", Ruta)).Cuerpo));
        var put = await Fijar(consulta, new { listaPrecioId = Lista, variacionMaxPct = 1m, version = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, put.Estado);
        Assert.Equal("core.permiso.denegado", Codigo(put));

        // Gerente (consulta de su sucursal, D1): lee la de su empresa; con administrar solo en la sucursal, el PUT da 403.
        var (gerente, _) = await PersonaAsync(c, "gerente.702@ficticia.invalid", "sucursal", S1, "cat.precio.consultar", "cat.precio.administrar");
        Assert.Single(Ids((await gerente.EnviarAsync("GET", $"{Ruta}?empresaId={EmpresaA}")).Cuerpo));
        Assert.Equal("core.permiso.denegado", Codigo(await Fijar(gerente, new { listaPrecioId = Lista, variacionMaxPct = 1m, version = 1 }, $"?empresaId={EmpresaA}")));

        // Con un rol de la empresa sin permisos de precio: la empresa es visible, 403 en las dos.
        var (sinPermiso, _) = await PersonaAsync(c, "nada.702@ficticia.invalid", "empresa", EmpresaA, "cat.producto.consultar");
        Assert.Equal("core.permiso.denegado", Codigo(await sinPermiso.EnviarAsync("GET", Ruta)));
        Assert.Equal("core.permiso.denegado", Codigo(await Fijar(sinPermiso, new { listaPrecioId = Lista, variacionMaxPct = 1m, version = 1 })));

        Assert.Equal(9m, await c.EscalarAsync("SELECT variacion_max_pct FROM cat_politica_precio_sucursal WHERE lista_precio_id = UUID_TO_BIN('" + Lista + "')"));
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'cat_politica_precio_sucursal'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT702_SesionActual_sigue_siendo_obligatoria_en_las_entradas_de_la_sucursal()
    {
        await using var c = await MundoAsync();
        await using var alcance = c.Servicios.CreateAsyncScope();
        var caso = alcance.ServiceProvider.GetRequiredService<AdministrarPoliticasDePrecioSucursal>();
        var datos = new PeticionDePoliticaDePrecioSucursal(Lista, null, -1m, 1m, null, null, null);
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => caso.FijarAsync((SesionActual)null!, datos, CancellationToken.None));
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => caso.ListarAsync((SesionActual)null!, null, new ParametrosDePagina(1, 20), CancellationToken.None));
        _ = await Assert.ThrowsAsync<ArgumentNullException>(() => caso.FijarAsync((SesionDeOficina)null!, datos, CancellationToken.None));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT712_4_CP_CAT_concurrencia_cuatro_altas_a_la_vez_para_la_misma_lista_dejan_un_ganador_una_fila_y_ningun_500()
    {
        await using var c = await MundoAsync();
        var (n, _) = await PersonaAsync(c, "admin.712@ficticia.invalid", "empresa", EmpresaA, "cat.precio.administrar", "cat.precio.consultar");

        var respuestas = await Task.WhenAll(Enumerable.Range(1, 4).Select(i => Fijar(n, new { listaPrecioId = Lista, variacionMinPct = -1m * i, variacionMaxPct = 2m * i })));

        var detalle = string.Join(" | ", respuestas.Select(r => $"{(int)r.Estado} {r.Cuerpo}"));
        Assert.True(respuestas.Count(r => r.Estado == HttpStatusCode.OK) == 1, detalle);
        Assert.DoesNotContain(respuestas, r => (int)r.Estado >= 500);
        Assert.All(
            respuestas.Where(r => r.Estado != HttpStatusCode.OK),
            r => Assert.True((r.Estado, Codigo(r)) is (HttpStatusCode.Conflict, "core.version_obsoleta") or (HttpStatusCode.UnprocessableEntity, _), detalle));
        var donde = $"FROM cat_politica_precio_sucursal WHERE lista_precio_id = UUID_TO_BIN('{Lista}')";
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) {donde}"));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) {donde} AND version = 1"));
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'cat_politica_precio_sucursal' AND accion = 'alta' AND empresa_id = UUID_TO_BIN('" + EmpresaA + "')"));
    }
}

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Central;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-614 (SPEC-SYN-003 §5, §6, §7.1 y §8.5 puntos 1 a 3): alcance y aislamiento del portal, empresas y sucursales, código de enlace e invitación del
/// administrador de la organización. CP-SYN-80 recorre todas las rutas del portal con dos organizaciones: una ruta nueva sin su caso hace fallar la prueba
/// (§8.5, punto 3). CP-SYN-81 sobre todas las rutas de datos. Las seis mutaciones de la ficha. Datos y llaves ficticios.
/// </summary>
public sealed class PortalAlcancePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid OtraEmpresaA = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid SucursalA = EscenarioDeSesion.SucursalId;
    private static readonly Guid OtraSucursalA = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000006140b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000006140b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000006140b3");
    private static readonly Guid RevisionB = Guid.Parse("00000000-0000-7000-8000-0000006540b4");
    private static readonly Guid PcB = Guid.Parse("00000000-0000-7000-8000-0000006560b4");
    private static readonly Guid PcA = Guid.Parse("00000000-0000-7000-8000-0000012120a4");
    private static readonly Guid OrdenB = Guid.Parse("00000000-0000-7000-8000-0000006560b5");
    private static readonly Guid EmergenciaB = Guid.Parse("00000000-0000-7000-8000-0000006790b6");
    private static readonly Guid InvitacionAjenaB = Guid.Parse("00000000-0000-7000-8000-0000008040c1");
    private static readonly Guid AltaUrgenteB = Guid.Parse("00000000-0000-7000-8000-0000006870b7");

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string CodigoDeError((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static string Totp(EscenarioCentral c, byte[] secreto) => Plataforma.Core.Dominio.Portal.Totp.Calcular(secreto, Plataforma.Core.Dominio.Portal.Totp.PasoDe(c.Reloj.Ahora));

    /// <summary>Central con la organización A del escenario (dos empresas, dos sucursales en la primera) y una organización B parecida.</summary>
    private async Task<EscenarioCentral> CentralAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        foreach (var sql in new[]
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{OrganizacionB}'), 'Organización Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{OrganizacionB}'), 'Empresa Ficticia Uno', 'EMP1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{SucursalB}'), UUID_TO_BIN('{EmpresaB}'), 'S1', 'Sucursal Uno', UTC_TIMESTAMP(3))",
        })
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return c;
    }

    /// <summary>Invitación de organización (o de operador), aceptación y entrada completa. Sin <paramref name="administra"/>, la cuenta solo ve lo de sus roles.</summary>
    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra = true, bool operador = false)
    {
        await using (var alcance = c.Servicios.CreateAsyncScope())
        {
            var emitida = operador
                ? await alcance.ServiceProvider.GetRequiredService<CrearOperador>().EjecutarAsync(correo, organizacion, CancellationToken.None)
                : await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, organizacion, null, CancellationToken.None);
            var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
            Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
            var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
            if (!administra)
            {
                _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
            }

            var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
            return new Cuenta(await EntrarAsync(c, correo, secreto), usuario, secreto);
        }
    }

    private static async Task<NavegadorDePortal> EntrarAsync(EscenarioCentral c, string correo, byte[] secreto, bool conFactor = true)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        if (conFactor)
        {
            Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp(c, secreto) })).Estado);
        }

        return n;
    }

    /// <summary>Un rol de la empresa con los permisos dados, asignado con el alcance dado (siembra por SQL, como las demás pruebas de alcance).</summary>
    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, Guid empresa, string tipo, Guid alcance, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{empresa}'), 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), UUID_TO_BIN('{rol}'), '{tipo}', UUID_TO_BIN('{alcance}'), UTC_TIMESTAMP(3))");
    }

    private static async Task<string> FactorDeAsync(EscenarioCentral c, Guid usuario) =>
        (string)(await c.EscalarAsync($"SELECT BIN_TO_UUID(id) FROM core_segundo_factor WHERE usuario_id = UUID_TO_BIN('{usuario}') LIMIT 1"))!;

    private static IReadOnlySet<string> RutasDelPortal(EscenarioCentral c) => c.Servicios.GetServices<EndpointDataSource>()
        .SelectMany(f => f.Endpoints).OfType<RouteEndpoint>()
        .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/portal/", StringComparison.Ordinal) == true)
        .SelectMany(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Select(m => m + " " + e.RoutePattern.RawText!["/api/v1/portal".Length..]))
        .ToHashSet(StringComparer.Ordinal);

    private static List<string> Ids(JsonElement cuerpo, string lista = "elementos") => [.. cuerpo.GetProperty(lista).EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];

    [Fact(Timeout = 300_000)]
    public async Task CP_SYN_80_dos_organizaciones_recorren_todas_las_rutas_del_portal_y_lo_ajeno_responde_404()
    {
        await using var c = await CentralAsync();
        var a = (await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid")).Navegador;
        var cuentaB = await CuentaAsync(c, OrganizacionB, "dueno.b@ficticia.invalid");
        var b = cuentaB.Navegador;
        var sesionDeB = (string)(await c.EscalarAsync("SELECT BIN_TO_UUID(id) FROM core_sesion_portal WHERE cerrada_en IS NULL ORDER BY creado_en DESC LIMIT 1"))!;
        Assert.Equal(HttpStatusCode.OK, (await b.EnviarAsync("POST", $"/sucursales/{SucursalB}/codigo-enlace", new { modo = "nueva" })).Estado);

        // Lo propio sí responde (la prueba de que el 404 no es por otra causa).
        var empresas = await a.EnviarAsync("GET", "/empresas");
        Assert.Equal(new[] { EmpresaA.ToString(), OtraEmpresaA.ToString() }.Order(StringComparer.Ordinal), Ids(empresas.Cuerpo).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(new[] { SucursalA.ToString(), OtraSucursalA.ToString() }.Order(StringComparer.Ordinal), Ids((await a.EnviarAsync("GET", "/sucursales")).Cuerpo).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("POST", $"/sucursales/{SucursalA}/codigo-enlace", new { modo = "nueva" })).Estado);
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO syn_revision (id, empresa_id, sucursal_id, operacion_id, primera_secuencia, ultima_secuencia, estado, motivo, detenida_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN('{RevisionB}'), UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{SucursalB}'), UUID_TO_BIN(UUID()), 1, 1, 'enRevision', 'error', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        Assert.Equal([RevisionB.ToString()], Ids((await b.EnviarAsync("GET", "/revisiones")).Cuerpo));
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en) "
            + $"VALUES (UUID_TO_BIN('{PcB}'), UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{SucursalB}'), 'caja-ajena', 'caja', 'activa', 'clave-ficticia', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{OrdenB}'), UUID_TO_BIN('{OrganizacionB}'), UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{SucursalB}'), 'suspenderPc', "
            + $"JSON_OBJECT('dispositivoId', '{PcB}'), UUID_TO_BIN(UUID()), DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY), 'pendiente', UTC_TIMESTAMP(3))");
        Assert.Equal([PcB.ToString()], Ids((await b.EnviarAsync("GET", $"/sucursales/{SucursalB}/pcs")).Cuerpo));
        Assert.Equal([OrdenB.ToString()], Ids((await b.EnviarAsync("GET", "/ordenes")).Cuerpo));
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO syn_emergencia (id, organizacion_id, empresa_id, sucursal_id, estado, epoca, motivo, abierta_por, abierta_en, orden_id, creado_por, creado_en) "
            + $"VALUES (UUID_TO_BIN('{EmergenciaB}'), UUID_TO_BIN('{OrganizacionB}'), UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{SucursalB}'), 'emergencia', 1, 'Motivo ficticio', "
            + $"UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3), UUID_TO_BIN('{OrdenB}'), UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('{AltaUrgenteB}'), UUID_TO_BIN('{EmpresaB}'), 'PZA', 'Pieza', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, revision_estado, alta_sucursal_id, creado_en) "
            + $"VALUES (UUID_TO_BIN('{AltaUrgenteB}'), UUID_TO_BIN('{EmpresaB}'), 'producto', 'URG-B', 'Pieza urgente ajena', UUID_TO_BIN('{AltaUrgenteB}'), 1, 'por_revisar', "
            + $"UUID_TO_BIN('{SucursalB}'), UTC_TIMESTAMP(3))");
        Assert.Equal([AltaUrgenteB.ToString()], Ids((await b.EnviarAsync("GET", "/cat/altas-urgentes")).Cuerpo, "datos"));

        async Task NoExisteAsync(string metodo, string ruta, object? cuerpo = null)
        {
            var r = await a.EnviarAsync(metodo, ruta, cuerpo);
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{metodo} {ruta}: {(int)r.Estado}");
            Assert.Equal("core.no_existe", CodigoDeError(r));
            Assert.DoesNotContain(EmpresaB.ToString(), r.Cuerpo.ToString(), StringComparison.Ordinal);
        }

        var casos = new Dictionary<string, Func<Task>>(StringComparer.Ordinal)
        {
            // Sin sesión o solo de la propia sesión: no reciben identificadores de la organización.
            ["POST /sesiones"] = () => Task.CompletedTask,
            ["POST /sesiones/segundo-factor"] = () => Task.CompletedTask,
            ["DELETE /sesiones/actual"] = () => Task.CompletedTask,
            ["GET /sesiones/actual"] = async () => Assert.Equal("completa", (await a.EnviarAsync("GET", "/sesiones/actual")).Cuerpo.GetProperty("nivel").GetString()),
            ["POST /invitaciones/aceptar"] = () => Task.CompletedTask,
            ["POST /yo/codigos-recuperacion"] = () => Task.CompletedTask,
            ["GET /yo/sesiones"] = async () => Assert.DoesNotContain(sesionDeB, Ids((await a.EnviarAsync("GET", "/yo/sesiones")).Cuerpo)),
            ["DELETE /yo/sesiones/{id:guid}"] = () => NoExisteAsync("DELETE", "/yo/sesiones/" + sesionDeB),

            // Mis factores (IT-805): lo propio no incluye el factor de otra organización y con el factor ajeno responde 404 (el secreto nunca sale).
            ["GET /yo/factores"] = async () =>
            {
                var contexto = await Servidor(c).SendAsync(h =>
                {
                    h.Request.Method = "GET";
                    h.Request.Scheme = "https";
                    h.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
                    h.Request.Path = "/api/v1/portal/yo/factores";
                    h.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(a.Origen);
                    h.Request.Headers.Cookie = "__Host-portal=" + a.Cookie;
                    h.Request.Headers["X-Marca-Portal"] = a.Marca;
                });
                using var lector = new StreamReader(contexto.Response.Body);
                var texto = await lector.ReadToEndAsync();
                Assert.Equal(200, contexto.Response.StatusCode);
                Assert.DoesNotContain(await FactorDeAsync(c, cuentaB.UsuarioId), texto, StringComparison.Ordinal);
            },
            ["POST /yo/factores"] = async () =>
            {
                var antes = await c.EscalarAsync($"SELECT COUNT(*) FROM core_segundo_factor WHERE usuario_id = UUID_TO_BIN('{cuentaB.UsuarioId}')");
                Assert.Equal(HttpStatusCode.Created, (await a.EnviarAsync("POST", "/yo/factores", new { nombre = "Factor ficticio IT-805", usuarioId = cuentaB.UsuarioId })).Estado);
                Assert.Equal(antes, await c.EscalarAsync($"SELECT COUNT(*) FROM core_segundo_factor WHERE usuario_id = UUID_TO_BIN('{cuentaB.UsuarioId}')"));
            },
            ["POST /yo/factores/{id:guid}/confirmar"] = async () =>
                await NoExisteAsync("POST", $"/yo/factores/{await FactorDeAsync(c, cuentaB.UsuarioId)}/confirmar", new { codigo = "123456" }),
            ["DELETE /yo/factores/{id:guid}"] = async () =>
                await NoExisteAsync("DELETE", $"/yo/factores/{await FactorDeAsync(c, cuentaB.UsuarioId)}"),
            ["POST /invitaciones"] = async () =>
            {
                var r = await a.EnviarAsync("POST", "/invitaciones", new { correo = "nueva.a@ficticia.invalid" });
                Assert.Equal(HttpStatusCode.Created, r.Estado);
                Assert.Equal(OrganizacionA.ToString(), await c.EscalarAsync($"SELECT BIN_TO_UUID(organizacion_id) FROM core_invitacion WHERE id = UUID_TO_BIN('{r.Cuerpo.GetProperty("id").GetString()}')"));
            },
            ["GET /invitaciones"] = async () =>
            {
                _ = await c.EjecutarSqlAsync(
                    "INSERT INTO core_invitacion (id, correo, organizacion_id, tipo, resumen_codigo, vence_en, creado_en) "
                    + $"VALUES (UUID_TO_BIN('{InvitacionAjenaB}'), 'ajena.b@ficticia.invalid', UUID_TO_BIN('{OrganizacionB}'), 'organizacion', UNHEX(SHA2('ajena-804-alcance', 256)), DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY), UTC_TIMESTAMP(3))");
                var r = await a.EnviarAsync("GET", "/invitaciones");
                Assert.Equal(HttpStatusCode.OK, r.Estado);
                Assert.DoesNotContain(InvitacionAjenaB.ToString(), r.Cuerpo.ToString(), StringComparison.Ordinal);
            },
            ["DELETE /invitaciones/{id:guid}"] = () => NoExisteAsync("DELETE", $"/invitaciones/{InvitacionAjenaB}"),
            ["GET /empresas"] = async () => Assert.DoesNotContain(EmpresaB.ToString(), Ids((await a.EnviarAsync("GET", "/empresas")).Cuerpo)),
            ["POST /empresas"] = async () =>
            {
                var r = await a.EnviarAsync("POST", "/empresas", new { razonSocial = "Empresa Ficticia Tres", identificadorFiscal = "EMP3", moneda = "USD", zonaHoraria = "UTC", organizacionId = OrganizacionB });
                Assert.Equal(HttpStatusCode.Created, r.Estado);
                Assert.Equal(OrganizacionA.ToString(), r.Cuerpo.GetProperty("organizacionId").GetString());
            },
            ["PUT /empresas/{id:guid}"] = () => NoExisteAsync("PUT", $"/empresas/{EmpresaB}", new { razonSocial = "Cambio", identificadorFiscal = "EMP1", moneda = "USD", zonaHoraria = "UTC", version = 1 }),
            ["GET /cat/politicas-precio-sucursal"] = () => NoExisteAsync("GET", $"/cat/politicas-precio-sucursal?empresaId={EmpresaB}"),
            ["PUT /cat/politicas-precio-sucursal"] = () =>
                NoExisteAsync("PUT", $"/cat/politicas-precio-sucursal?empresaId={EmpresaB}", new { listaPrecioId = Guid.CreateVersion7(), variacionMinPct = -1m, variacionMaxPct = 1m }),
            ["GET /sucursales"] = async () =>
            {
                Assert.DoesNotContain(SucursalB.ToString(), Ids((await a.EnviarAsync("GET", "/sucursales")).Cuerpo));
                await NoExisteAsync("GET", $"/sucursales?empresaId={EmpresaB}");
            },
            ["POST /sucursales"] = () => NoExisteAsync("POST", "/sucursales", new { empresaId = EmpresaB, codigo = "SX", nombre = "Sucursal Ajena" }),
            ["PUT /sucursales/{id:guid}"] = () => NoExisteAsync("PUT", $"/sucursales/{SucursalB}", new { nombre = "Cambio", version = 1 }),
            ["POST /sucursales/{id:guid}/codigo-enlace"] = () => NoExisteAsync("POST", $"/sucursales/{SucursalB}/codigo-enlace", new { modo = "nueva" }),
            ["POST /sucursales/{id:guid}/suspender-enlace"] = () => NoExisteAsync("POST", $"/sucursales/{SucursalB}/suspender-enlace"),
            ["POST /sucursales/{id:guid}/revocar-enlace"] = () => NoExisteAsync("POST", $"/sucursales/{SucursalB}/revocar-enlace"),
            ["GET /sucursales/estado"] = async () =>
            {
                var r = await a.EnviarAsync("GET", "/sucursales/estado");
                Assert.Equal(HttpStatusCode.OK, r.Estado);
                Assert.DoesNotContain(SucursalB.ToString(), r.Cuerpo.ToString(), StringComparison.Ordinal);
                Assert.Equal(2, r.Cuerpo.GetProperty("elementos").GetArrayLength());
            },
            ["GET /sucursales/{id:guid}/estado"] = () => NoExisteAsync("GET", $"/sucursales/{SucursalB}/estado"),
            ["GET /cat/precios-sucursal"] = async () =>
            {
                Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={SucursalA}")).Estado);
                await NoExisteAsync("GET", $"/cat/precios-sucursal?sucursalId={SucursalB}");
                await NoExisteAsync("GET", $"/cat/precios-sucursal?sucursalId={SucursalB}&fueraDePolitica=true");
                await NoExisteAsync("GET", $"/cat/precios-sucursal?sucursalId={SucursalA}&empresaId={EmpresaB}");
            },
            ["GET /cat/listas-precio"] = async () =>
            {
                Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("GET", $"/cat/listas-precio?empresaId={EmpresaA}")).Estado);
                await NoExisteAsync("GET", $"/cat/listas-precio?empresaId={EmpresaB}");
            },
            ["GET /cat/categorias"] = async () =>
            {
                Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("GET", $"/cat/categorias?empresaId={EmpresaA}")).Estado);
                await NoExisteAsync("GET", $"/cat/categorias?empresaId={EmpresaB}");
            },
            ["GET /auditoria"] = async () =>
            {
                var rango = $"desde={Uri.EscapeDataString("2026-11-29T00:00:00Z")}&hasta={Uri.EscapeDataString("2026-12-01T00:00:00Z")}";
                Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("GET", $"/auditoria?{rango}&empresaId={EmpresaA}")).Estado);
                await NoExisteAsync("GET", $"/auditoria?{rango}&empresaId={EmpresaB}");
                await NoExisteAsync("GET", $"/auditoria?{rango}&empresaId={EmpresaA}&sucursalId={SucursalB}");
            },
            ["GET /existencias"] = async () =>
            {
                Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("GET", $"/existencias?q=pieza&empresaId={EmpresaA}")).Estado);
                await NoExisteAsync("GET", $"/existencias?q=pieza&empresaId={EmpresaB}");
                await NoExisteAsync("GET", $"/existencias?q=pieza&empresaId={EmpresaA}&sucursalId={SucursalB}");
            },
            ["GET /revisiones"] = async () =>
            {
                Assert.DoesNotContain(RevisionB.ToString(), (await a.EnviarAsync("GET", "/revisiones")).Cuerpo.ToString(), StringComparison.Ordinal);
                await NoExisteAsync("GET", $"/revisiones?sucursalId={SucursalB}");
            },
            ["POST /revisiones/{id:guid}/reintentar"] = () => NoExisteAsync("POST", $"/revisiones/{RevisionB}/reintentar", new { nota = "Nota ficticia" }),
            ["POST /revisiones/{id:guid}/resolver"] = () => NoExisteAsync("POST", $"/revisiones/{RevisionB}/resolver", new { resolucion = "descartar", nota = "Nota ficticia" }),
            ["GET /sucursales/{id:guid}/pcs"] = () => NoExisteAsync("GET", $"/sucursales/{SucursalB}/pcs"),
            ["POST /pcs/{id:guid}/suspender"] = () => NoExisteAsync("POST", $"/pcs/{PcB}/suspender"),
            ["POST /pcs/{id:guid}/revocar"] = () => NoExisteAsync("POST", $"/pcs/{PcB}/revocar"),
            ["POST /pcs/{id:guid}/reactivar"] = () => NoExisteAsync("POST", $"/pcs/{PcB}/reactivar"),

            // Reasignar de sucursal (IT-858, IT-1212): la PC ajena con un destino propio, y la PC propia con un destino ajeno. Los cuerpos son válidos.
            ["POST /pcs/{id:guid}/reasignar-sucursal"] = async () =>
            {
                await NoExisteAsync("POST", $"/pcs/{PcB}/reasignar-sucursal", new { sucursalDestinoId = SucursalA, motivo = "Motivo ficticio 1212" });
                _ = await c.EjecutarSqlAsync(
                    "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en) "
                    + $"VALUES (UUID_TO_BIN('{PcA}'), UUID_TO_BIN('{EmpresaA}'), UUID_TO_BIN('{SucursalA}'), 'caja-propia', 'caja', 'activa', 'clave-ficticia', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

                // La PC propia sí se ubica y el cuerpo sí se lee (destino igual al origen: 422), así que el 404 siguiente es por el destino ajeno.
                var propia = await a.EnviarAsync("POST", $"/pcs/{PcA}/reasignar-sucursal", new { sucursalDestinoId = SucursalA, motivo = "Motivo ficticio 1212" });
                Assert.Equal("syn.datos_invalidos", CodigoDeError(propia));
                await NoExisteAsync("POST", $"/pcs/{PcA}/reasignar-sucursal", new { sucursalDestinoId = SucursalB, motivo = "Motivo ficticio 1212" });
            },
            ["GET /sucursales/{id:guid}/cajas"] = () => NoExisteAsync("GET", $"/sucursales/{SucursalB}/cajas"),
            ["POST /pcs/{id:guid}/reasignar"] = () => NoExisteAsync("POST", $"/pcs/{PcB}/reasignar", new { cajaId = (string?)null }),
            ["GET /pcs/{id:guid}/historial"] = () => NoExisteAsync("GET", $"/pcs/{PcB}/historial"),
            ["POST /sucursales/{id:guid}/pcs"] = () => NoExisteAsync("POST", $"/sucursales/{SucursalB}/pcs", new { nombre = "caja-ajena", tipo = "caja" }),
            ["POST /pcs/{id:guid}/codigo"] = () => NoExisteAsync("POST", $"/pcs/{PcB}/codigo"),
            ["POST /pcs/{id:guid}/renombrar"] = () => NoExisteAsync("POST", $"/pcs/{PcB}/renombrar", new { nombre = "Nombre ficticio" }),
            ["GET /ordenes"] = async () =>
            {
                Assert.DoesNotContain(OrdenB.ToString(), (await a.EnviarAsync("GET", "/ordenes")).Cuerpo.ToString(), StringComparison.Ordinal);
                await NoExisteAsync("GET", $"/ordenes?sucursalId={SucursalB}");
            },
            ["DELETE /ordenes/{id:guid}"] = () => NoExisteAsync("DELETE", $"/ordenes/{OrdenB}"),
            ["GET /emergencias"] = async () =>
            {
                var r = await a.EnviarAsync("GET", "/emergencias");
                Assert.Equal(HttpStatusCode.OK, r.Estado);
                Assert.DoesNotContain(SucursalB.ToString(), r.Cuerpo.ToString(), StringComparison.Ordinal);
                Assert.DoesNotContain(EmergenciaB.ToString(), r.Cuerpo.ToString(), StringComparison.Ordinal);
            },
            ["GET /emergencias/{id:guid}"] = () => NoExisteAsync("GET", $"/emergencias/{EmergenciaB}"),
            ["POST /sucursales/{id:guid}/emergencia"] = () => NoExisteAsync("POST", $"/sucursales/{SucursalB}/emergencia", new { motivo = "Motivo ficticio 679b" }),
            ["POST /emergencias/{id:guid}/cerrar"] = () => NoExisteAsync("POST", $"/emergencias/{EmergenciaB}/cerrar", new { motivo = "Motivo ficticio 679b" }),
            ["GET /sucursales/{id:guid}/credenciales-emergencia"] = () => NoExisteAsync("GET", $"/sucursales/{SucursalB}/credenciales-emergencia"),
            ["PUT /sucursales/{id:guid}/credenciales-emergencia/{usuarioId:guid}"] = () =>
                NoExisteAsync("PUT", $"/sucursales/{SucursalB}/credenciales-emergencia/{cuentaB.UsuarioId}", new { contrasena = "otra frase ficticia de emergencia" }),
            ["DELETE /sucursales/{id:guid}/credenciales-emergencia/{usuarioId:guid}"] = () =>
                NoExisteAsync("DELETE", $"/sucursales/{SucursalB}/credenciales-emergencia/{cuentaB.UsuarioId}"),
            ["GET /cat/altas-urgentes"] = async () =>
            {
                var r = await a.EnviarAsync("GET", "/cat/altas-urgentes");
                Assert.Equal(HttpStatusCode.OK, r.Estado);
                Assert.DoesNotContain(AltaUrgenteB.ToString(), r.Cuerpo.ToString(), StringComparison.Ordinal);
                await NoExisteAsync("GET", $"/cat/altas-urgentes?sucursalId={SucursalB}");
                await NoExisteAsync("GET", $"/cat/altas-urgentes?empresaId={EmpresaB}");
            },
            ["GET /cat/altas-urgentes/{id:guid}"] = () => NoExisteAsync("GET", $"/cat/altas-urgentes/{AltaUrgenteB}"),

            // Adoptar y unir (IT-802): el alta de otra organización es 404 antes de leer el cuerpo, y sigue por revisar.
            ["POST /cat/altas-urgentes/{id:guid}/adoptar"] = async () =>
            {
                await NoExisteAsync("POST", $"/cat/altas-urgentes/{AltaUrgenteB}/adoptar", new { nombre = "No debe quedar", empresaId = EmpresaB });
                Assert.Equal("por_revisar", await c.EscalarAsync($"SELECT revision_estado FROM cat_concepto WHERE id = UUID_TO_BIN('{AltaUrgenteB}')"));
            },
            ["POST /cat/altas-urgentes/{id:guid}/unir"] = async () =>
            {
                await NoExisteAsync("POST", $"/cat/altas-urgentes/{AltaUrgenteB}/unir", new { sustitutoId = AltaUrgenteB, nota = "No debe quedar", empresaId = EmpresaB });
                Assert.Equal("Pieza urgente ajena", await c.EscalarAsync($"SELECT nombre FROM cat_concepto WHERE id = UUID_TO_BIN('{AltaUrgenteB}')"));
                Assert.Equal("por_revisar", await c.EscalarAsync($"SELECT revision_estado FROM cat_concepto WHERE id = UUID_TO_BIN('{AltaUrgenteB}')"));
            },

            // Versiones (IT-688, política de precios E9): el empresaId de otra organización no amplía el alcance.
            ["GET /versiones"] = () => NoExisteAsync("GET", $"/versiones?ambito=empresa&empresaId={EmpresaB}"),
            ["GET /versiones/borrador/diferencias"] = () => NoExisteAsync("GET", $"/versiones/borrador/diferencias?ambito=empresa&empresaId={EmpresaB}"),
            ["GET /versiones/{numero:long}/sucursales"] = () => NoExisteAsync("GET", $"/versiones/1/sucursales?ambito=empresa&empresaId={EmpresaB}"),

            // Publicar y restaurar (IT-701, E5): el empresaId de otra organización no amplía el alcance ni escribe nada en B.
            ["POST /versiones"] = () => NoExisteAsync("POST", $"/versiones?empresaId={EmpresaB}", new { ambito = "empresa", nota = "Ajena ficticia", huellaDelBorrador = new string('a', 64) }),
            ["POST /versiones/{numero:long}/restaurar"] = async () =>
            {
                await NoExisteAsync("POST", $"/versiones/1/restaurar?ambito=empresa&empresaId={EmpresaB}", new { nota = "Ajena ficticia" });
                Assert.Equal(0L, await c.EscalarAsync($"SELECT COUNT(*) FROM syn_version_publicada WHERE empresa_id = UUID_TO_BIN('{EmpresaB}')"));
            },
        };

        // §8.5, punto 3: una ruta del portal sin caso aquí (o un caso sin ruta) hace fallar la prueba.
        Assert.Equal(casos.Keys.Order(StringComparer.Ordinal), RutasDelPortal(c).Order(StringComparer.Ordinal));
        foreach (var caso in casos.Values)
        {
            await caso();
        }

        Assert.Equal("porEnlazar", await c.EscalarAsync($"SELECT estado FROM syn_sucursal_enlace WHERE sucursal_id = UUID_TO_BIN('{SucursalB}')"));
        Assert.Equal("enRevision", await c.EscalarAsync($"SELECT estado FROM syn_revision WHERE id = UUID_TO_BIN('{RevisionB}')"));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision'"));
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_orden"));
        Assert.Equal("activa", await c.EscalarAsync($"SELECT estado FROM syn_dispositivo WHERE id = UUID_TO_BIN('{PcB}')"));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'reasignar_sucursal'"));
        Assert.Equal("pendiente", await c.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = UUID_TO_BIN('{OrdenB}')"));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden'"));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_credencial_central"));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_sucursal WHERE empresa_id = UUID_TO_BIN('{EmpresaB}')"));
        Assert.Equal("Empresa Ficticia Uno", await c.EscalarAsync($"SELECT razon_social FROM core_empresa WHERE id = UUID_TO_BIN('{EmpresaB}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_SYN_81_con_la_sola_contrasena_ninguna_ruta_de_datos_del_portal_responde()
    {
        await using var c = await CentralAsync();
        var cuenta = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var n = await EntrarAsync(c, "dueno.a@ficticia.invalid", cuenta.Secreto, conFactor: false);
        var sinSesionDeDatos = new HashSet<string>(StringComparer.Ordinal) { "POST /sesiones", "POST /sesiones/segundo-factor", "DELETE /sesiones/actual", "GET /sesiones/actual", "POST /invitaciones/aceptar" };
        var rutas = RutasDelPortal(c).Except(sinSesionDeDatos).ToList();
        Assert.True(rutas.Count >= 13);
        foreach (var ruta in rutas)
        {
            var (metodo, plantilla) = (ruta.Split(' ')[0], ruta.Split(' ')[1].Replace("{id:guid}", SucursalA.ToString(), StringComparison.Ordinal)
                .Replace("{usuarioId:guid}", SucursalA.ToString(), StringComparison.Ordinal).Replace("{numero:long}", "1", StringComparison.Ordinal));
            var r = await n.EnviarAsync(metodo, plantilla, metodo is "POST" or "PUT" ? new { modo = "nueva", empresaId = EmpresaA, correo = "x@ficticia.invalid" } : null);
            Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{ruta}: {(int)r.Estado}");
            Assert.Equal("portal.segundo_factor.requerido", CodigoDeError(r));
        }

        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_sucursal_enlace"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT614_el_alcance_sale_de_los_roles_un_rol_de_sucursal_no_administra_otra_y_el_empresaId_no_amplia_nada()
    {
        await using var c = await CentralAsync();
        var permisos = new[] { "core.sucursal.administrar", "syn.enlace.administrar", "core.usuario.administrar" };

        // Rol de toda la empresa A1 (sin administrar la organización).
        var empresa = await CuentaAsync(c, OrganizacionA, "admin.empresa@ficticia.invalid", administra: false);
        await AsignarAsync(c, empresa.UsuarioId, EmpresaA, "empresa", EmpresaA, permisos);
        var e = await EntrarAsync(c, "admin.empresa@ficticia.invalid", empresa.Secreto);
        Assert.Equal([EmpresaA.ToString()], Ids((await e.EnviarAsync("GET", "/empresas")).Cuerpo));
        Assert.Equal(2, Ids((await e.EnviarAsync("GET", "/sucursales")).Cuerpo).Count);
        Assert.Equal(HttpStatusCode.OK, (await e.EnviarAsync("POST", $"/sucursales/{SucursalA}/codigo-enlace", new { modo = "nueva" })).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.EnviarAsync("POST", "/sucursales", new { empresaId = EmpresaA, codigo = "S9", nombre = "Sucursal Nueva" })).Estado);

        // Mutación 4: la otra empresa de la misma organización, pedida por empresaId, no existe para él.
        Assert.Equal(HttpStatusCode.NotFound, (await e.EnviarAsync("POST", "/sucursales", new { empresaId = OtraEmpresaA, codigo = "S8", nombre = "Sucursal Colada" })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.EnviarAsync("GET", $"/sucursales?empresaId={OtraEmpresaA}")).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.EnviarAsync("PUT", $"/empresas/{OtraEmpresaA}", new { razonSocial = "X", identificadorFiscal = "EMP2", moneda = "USD", zonaHoraria = "UTC", version = 1 })).Estado);
        Assert.Equal(0L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_sucursal WHERE empresa_id = UUID_TO_BIN('{OtraEmpresaA}')"));

        // Crear empresas e invitar administradores es de la organización entera.
        Assert.Equal("core.permiso.denegado", CodigoDeError(await e.EnviarAsync("POST", "/empresas", new { razonSocial = "Empresa Colada", identificadorFiscal = "EMP9", moneda = "USD", zonaHoraria = "UTC" })));
        Assert.Equal("core.permiso.denegado", CodigoDeError(await e.EnviarAsync("POST", "/invitaciones", new { correo = "colado@ficticia.invalid" })));

        // Mutación 3: un rol de sucursal (aunque traiga los permisos) no administra la suya ni ve la otra (DEC-099: exigen alcance de empresa).
        var sucursal = await CuentaAsync(c, OrganizacionA, "gerente@ficticia.invalid", administra: false);
        await AsignarAsync(c, sucursal.UsuarioId, EmpresaA, "sucursal", SucursalA, permisos);
        var s = await EntrarAsync(c, "gerente@ficticia.invalid", sucursal.Secreto);
        Assert.Equal("core.permiso.denegado", CodigoDeError(await s.EnviarAsync("POST", $"/sucursales/{SucursalA}/codigo-enlace", new { modo = "nueva" })));
        Assert.Equal("core.no_existe", CodigoDeError(await s.EnviarAsync("POST", $"/sucursales/{OtraSucursalA}/codigo-enlace", new { modo = "nueva" })));
        Assert.Equal("core.no_existe", CodigoDeError(await s.EnviarAsync("PUT", $"/sucursales/{OtraSucursalA}", new { nombre = "Cambio", version = 1 })));
        Assert.Equal("core.permiso.denegado", CodigoDeError(await s.EnviarAsync("PUT", $"/sucursales/{SucursalA}", new { nombre = "Cambio", version = 1 })));
        Assert.Empty(Ids((await s.EnviarAsync("GET", "/sucursales")).Cuerpo));
        Assert.Empty(Ids((await s.EnviarAsync("GET", "/empresas")).Cuerpo));

        // CP-SYN-88: el operador de la plataforma, aunque viva en la organización, no ve datos del negocio.
        var operador = await CuentaAsync(c, OrganizacionA, "operadora@ficticia.invalid", operador: true);
        Assert.Empty(Ids((await operador.Navegador.EnviarAsync("GET", "/empresas")).Cuerpo));
        Assert.Empty(Ids((await operador.Navegador.EnviarAsync("GET", "/sucursales")).Cuerpo));
        Assert.Equal("core.no_existe", CodigoDeError(await operador.Navegador.EnviarAsync("POST", $"/sucursales/{SucursalA}/codigo-enlace", new { modo = "nueva" })));
        Assert.Equal("core.no_existe", CodigoDeError(await operador.Navegador.EnviarAsync("PUT", $"/empresas/{EmpresaA}", new { razonSocial = "X", identificadorFiscal = "EMP1", moneda = "USD", zonaHoraria = "UTC", version = 1 })));
        Assert.Equal("core.permiso.denegado", CodigoDeError(await operador.Navegador.EnviarAsync("POST", "/invitaciones", new { correo = "colado@ficticia.invalid" })));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT656_una_ruta_que_pide_segundo_factor_reciente_no_se_lo_exige_despues_a_las_demas_del_grupo()
    {
        await using var c = await CentralAsync();
        var n = (await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid")).Navegador;
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));

        // Revocar pide repetir el factor; el filtro del grupo no debe quedar marcado para las demás rutas (variable capturada en el filtro).
        Assert.Equal("portal.sesion.confirmar", CodigoDeError(await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/revocar-enlace")));
        var codigo = await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/codigo-enlace", new { modo = "nueva" });
        Assert.True(codigo.Estado == HttpStatusCode.OK, $"{(int)codigo.Estado}: {codigo.Cuerpo}");
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("GET", "/sucursales/estado")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT614_codigo_de_enlace_suspender_y_revocar_que_repite_el_segundo_factor()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var n = dueno.Navegador;
        Assert.Equal("syn.enlace.modo_no_valido", CodigoDeError(await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/codigo-enlace", new { modo = "otro" })));
        var codigo = await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/codigo-enlace", new { modo = "nueva" });
        Assert.Equal(HttpStatusCode.OK, codigo.Estado);
        Assert.Equal("no-store", codigo.Encabezados.Valor("Cache-Control"));
        using var servidor = new ServidorDePrueba();
        Assert.Equal(HttpStatusCode.Created, (await c.AltaAsync(codigo.Cuerpo.GetProperty("codigo").GetString(), servidor.ClavePublica)).Estado);

        var suspendido = await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/suspender-enlace");
        Assert.Equal(HttpStatusCode.OK, suspendido.Estado);
        Assert.Equal("suspendido", suspendido.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/suspender-enlace")).Estado);
        Assert.Equal("core.no_existe", CodigoDeError(await n.EnviarAsync("POST", $"/sucursales/{OtraSucursalA}/suspender-enlace")));

        // Mutación 5: pasado el plazo de confirmación, revocar pide repetir el segundo factor y no cambia nada.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        Assert.Equal("portal.sesion.confirmar", CodigoDeError(await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/revocar-enlace")));
        Assert.Equal("suspendido", await c.EscalarAsync($"SELECT estado FROM syn_sucursal_enlace WHERE sucursal_id = UUID_TO_BIN('{SucursalA}')"));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp(c, dueno.Secreto) })).Estado);
        var revocado = await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/revocar-enlace");
        Assert.Equal(HttpStatusCode.OK, revocado.Estado);
        Assert.Equal("revocado", revocado.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("core.no_existe", CodigoDeError(await n.EnviarAsync("POST", $"/sucursales/{SucursalA}/revocar-enlace")));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'revocar' AND usuario_id = UUID_TO_BIN('{dueno.UsuarioId}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT614_invitacion_de_organizacion_repite_el_factor_es_de_un_solo_uso_y_vence()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM core_acceso_portal WHERE administra_organizacion = 1 AND es_operador = 0"));
        var invitada = await dueno.Navegador.EnviarAsync("POST", "/invitaciones", new { correo = "Socia@Ficticia.invalid" });
        Assert.Equal(HttpStatusCode.Created, invitada.Estado);
        var codigo = invitada.Cuerpo.GetProperty("codigo").GetString();
        Assert.Equal(dueno.UsuarioId.ToString(), await c.EscalarAsync("SELECT BIN_TO_UUID(invitado_por) FROM core_invitacion WHERE correo = 'socia@ficticia.invalid'"));
        Assert.Empty(await EscenarioCentral.TablasQueContienenAsync(c.Cadena, codigo!));

        var aceptar = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.Created, (await aceptar.EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Socia Ficticia", contrasena = Contrasena })).Estado);
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_acceso_portal a JOIN core_usuario u ON u.id = a.usuario_id WHERE a.correo = 'socia@ficticia.invalid' AND a.administra_organizacion = 1 AND u.organizacion_id = UUID_TO_BIN('{OrganizacionA}')"));

        // Mutación 6: usada o vencida no crea cuenta.
        Assert.Equal("portal.invitacion.no_valida", CodigoDeError(await aceptar.EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Otra", contrasena = Contrasena })));
        var vieja = await dueno.Navegador.EnviarAsync("POST", "/invitaciones", new { correo = "tarde@ficticia.invalid" });
        c.Reloj.Avanzar(TimeSpan.FromHours(73));
        Assert.Equal("portal.invitacion.no_valida", CodigoDeError(await aceptar.EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = vieja.Cuerpo.GetProperty("codigo").GetString(), nombre = "Tarde", contrasena = Contrasena })));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_acceso_portal WHERE correo = 'tarde@ficticia.invalid'"));

        // Invitar administradores pide repetir el segundo factor (§8.3).
        var otra = await EntrarAsync(c, "dueno.a@ficticia.invalid", dueno.Secreto);
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        Assert.Equal("portal.sesion.confirmar", CodigoDeError(await otra.EnviarAsync("POST", "/invitaciones", new { correo = "tercera@ficticia.invalid" })));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT614_el_comando_invitar_administrador_crea_la_organizacion_si_el_nombre_no_existe()
    {
        await using var c = await CentralAsync();
        void Configurar(Microsoft.AspNetCore.Builder.WebApplicationBuilder b)
        {
            b.Configuration["Plataforma:BaseDatos:CadenaConexion"] = c.Cadena;
            b.Configuration["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto;
            b.Configuration["Plataforma:Portal:LlaveDeSecretos"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            b.Configuration["Plataforma:Portal:ClaveAdicional"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        }

        using var salida = new StringWriter();
        using var errores = new StringWriter();
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await ComandosDelCentral.EjecutarAsync(["invitar-administrador", "--correo", "x@ficticia.invalid"], salida, errores, Configurar));
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await ComandosDelCentral.EjecutarAsync(
            ["invitar-administrador", "--correo", "x@ficticia.invalid", "--nombre", "Org Nueva", "--organizacion", OrganizacionA.ToString()], salida, errores, Configurar));
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await ComandosDelCentral.EjecutarAsync(["crear-operador", "--correo", "x@ficticia.invalid", "--nombre", "Org Nueva"], salida, errores, Configurar));
        Assert.Equal(ComandosDelCentral.Fallido, await ComandosDelCentral.EjecutarAsync(["invitar-administrador", "--correo", "x@ficticia.invalid", "--nombre", "Organización Ficticia"], salida, errores, Configurar));
        Assert.Equal(2L, await c.EscalarAsync("SELECT COUNT(*) FROM core_organizacion"));

        Assert.Equal(ComandosDelCentral.Correcto, await ComandosDelCentral.EjecutarAsync(["invitar-administrador", "--correo", "nueva@ficticia.invalid", "--nombre", "Organización Nueva Ficticia"], salida, errores, Configurar));
        var lineas = salida.ToString().Split('\n');
        var organizacion = lineas.First(l => l.StartsWith("Organización creada", StringComparison.Ordinal)).Split(": ")[1].Trim();
        var codigo = lineas.First(l => l.StartsWith("Invitación", StringComparison.Ordinal)).Split(": ")[1].Trim();
        Assert.Equal("Organización Nueva Ficticia", await c.EscalarAsync($"SELECT nombre FROM core_organizacion WHERE id = UUID_TO_BIN('{organizacion}')"));
        Assert.Equal("organizacion", await c.EscalarAsync($"SELECT tipo FROM core_invitacion WHERE organizacion_id = UUID_TO_BIN('{organizacion}')"));
        Assert.Equal(ComandosDelCentral.Correcto, await ComandosDelCentral.EjecutarAsync(["invitar-administrador", "--correo", "otra@ficticia.invalid", "--organizacion", OrganizacionB.ToString()], salida, errores, Configurar));

        // Quien acepta administra la organización nueva: empieza sin empresas y crea la primera.
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Dueña Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var n = await EntrarAsync(c, "nueva@ficticia.invalid", Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!));
        Assert.Empty(Ids((await n.EnviarAsync("GET", "/empresas")).Cuerpo));
        var creada = await n.EnviarAsync("POST", "/empresas", new { razonSocial = "Empresa Nueva Ficticia", identificadorFiscal = "EMPN", moneda = "USD", zonaHoraria = "UTC" });
        Assert.Equal(HttpStatusCode.Created, creada.Estado);
        Assert.Equal(organizacion, creada.Cuerpo.GetProperty("organizacionId").GetString());
        var empresa = creada.Cuerpo.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Created, (await n.EnviarAsync("POST", "/sucursales", new { empresaId = empresa, codigo = "M1", nombre = "Matriz" })).Estado);
        Assert.Single(Ids((await n.EnviarAsync("GET", "/sucursales")).Cuerpo));
    }
}

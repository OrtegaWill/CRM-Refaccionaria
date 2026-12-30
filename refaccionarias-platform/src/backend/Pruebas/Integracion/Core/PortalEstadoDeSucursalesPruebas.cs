using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-623 (SPEC-SYN-003 §6, §7.5 y §8.5; FR-SYN-012): estado de las sucursales en el portal. Estados por prioridad, datos sin informar en nulo, alcance de
/// la sesión (otra organización o fuera del alcance: 404; sin el permiso: 403) y las mutaciones 1 a 5 de la ficha (la 6 la cubre
/// <c>PortalAlcancePruebas.IT614_codigo_de_enlace_suspender_y_revocar_que_repite_el_segundo_factor</c>). Datos y llaves ficticios.
/// </summary>
public sealed class PortalEstadoDeSucursalesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid OtraEmpresaA = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid SucursalA = EscenarioDeSesion.SucursalId;
    private static readonly Guid OtraSucursalA = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000006230b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000006230b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000006230b3");

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string CodigoDeError((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private async Task<EscenarioCentral> CentralAsync(Action<IServiceCollection>? servicios = null)
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?>
        {
            ["Plataforma:Portal:IteracionesContrasena"] = "1000",
            ["Plataforma:Sincronizacion:Enlace:VersionMinima"] = "1.0.0",
        }, servicios: servicios);
        foreach (var sql in new[]
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{OrganizacionB}'), 'Organización Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{OrganizacionB}'), 'Empresa Ficticia Uno', 'EMP1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{SucursalB}'), UUID_TO_BIN('{EmpresaB}'), 'S1', 'Ajena Ficticia', UTC_TIMESTAMP(3))",
            $"UPDATE core_sucursal SET nombre = 'Norte Ficticia' WHERE id = UUID_TO_BIN('{SucursalA}')",
            $"UPDATE core_sucursal SET nombre = 'Sur Ficticia' WHERE id = UUID_TO_BIN('{OtraSucursalA}')",
        })
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return c;
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra = true, bool operador = false)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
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

    private static async Task<NavegadorDePortal> EntrarAsync(EscenarioCentral c, string correo, byte[] secreto, bool conFactor = true)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        if (conFactor)
        {
            var codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora));
            Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo })).Estado);
        }

        return n;
    }

    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, Guid empresa, string tipo, Guid alcance, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{empresa}'), 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), UUID_TO_BIN('{rol}'), '{tipo}', UUID_TO_BIN('{alcance}'), UTC_TIMESTAMP(3))");
    }

    private static string Latido(EscenarioCentral c, string version, long pendientes, string? disco = null) => string.Create(
        CultureInfo.InvariantCulture,
        $"{{\"epoca\":1,\"version\":\"{version}\",\"secuenciaActual\":10,\"pendientes\":{pendientes},\"versiones\":[],\"reloj\":\"{c.Reloj.Ahora.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff'Z'}\",\"disco\":{disco ?? "null"},\"respaldo\":null}}");

    private static async Task<JsonElement> EstadoAsync(NavegadorDePortal n, Guid sucursal)
    {
        var r = await n.EnviarAsync("GET", $"/sucursales/{sucursal}/estado");
        Assert.True(r.Estado == HttpStatusCode.OK, $"{(int)r.Estado}: {r.Cuerpo}");
        return r.Cuerpo;
    }

    private static string Estado(JsonElement e) => e.GetProperty("estado").GetString()!;

    private static List<string> Nombres(JsonElement lista) =>
        [.. lista.GetProperty("elementos").EnumerateArray().Select(e => e.GetProperty("nombre").GetString()!).Order(StringComparer.Ordinal)];

    /// <summary>Un rechazo no lleva el nombre de ninguna sucursal.</summary>
    private static void SinNombres(JsonElement cuerpo)
    {
        foreach (var nombre in new[] { "Norte Ficticia", "Sur Ficticia", "Ajena Ficticia" })
        {
            Assert.DoesNotContain(nombre, cuerpo.GetRawText(), StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT623_estados_por_prioridad_y_lo_no_informado_va_nulo()
    {
        await using var c = await CentralAsync();
        var n = (await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid")).Navegador;

        // Sin enlace: todo lo de la sucursal, nulo.
        var sin = await EstadoAsync(n, SucursalA);
        Assert.Equal("sinEnlace", Estado(sin));
        Assert.Equal(SucursalA.ToString(), sin.GetProperty("sucursalId").GetString());
        Assert.Equal("Norte Ficticia", sin.GetProperty("nombre").GetString());
        foreach (var campo in new[] { "enlace", "ultimaLlamada", "version", "pendientes", "disco", "respaldo", "desfaseSegundos", "alerta", "aplicadoHasta" })
        {
            Assert.Equal(JsonValueKind.Null, sin.GetProperty(campo).ValueKind);
        }

        // Enlazada sin haber llamado todavía: sin conexión, y mutación 5 (pendientes, disco y respaldo nulos, nunca 0).
        var (_, token, servidor) = await c.EnlaceConTokenAsync(SucursalA);
        using (servidor)
        {
            var nueva = await EstadoAsync(n, SucursalA);
            Assert.Equal("sinConexion", Estado(nueva));
            Assert.Equal("activo", nueva.GetProperty("enlace").GetString());
            Assert.Equal(JsonValueKind.Null, nueva.GetProperty("pendientes").ValueKind);
            Assert.Equal(JsonValueKind.Null, nueva.GetProperty("disco").ValueKind);

            // Latido con disco y sin respaldo: al día; lo informado tal cual, el respaldo sigue nulo.
            Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("latido", token, Latido(c, "1.2.0", 3, "{\"libreBytes\":7340032}"))).Estado);
            var alDia = await EstadoAsync(n, SucursalA);
            Assert.Equal("alDia", Estado(alDia));
            Assert.Equal("1.2.0", alDia.GetProperty("version").GetString());
            Assert.Equal(3, alDia.GetProperty("pendientes").GetInt64());
            Assert.Equal(7340032, alDia.GetProperty("disco").GetProperty("libreBytes").GetInt64());
            Assert.Equal(JsonValueKind.Null, alDia.GetProperty("respaldo").ValueKind);
            Assert.Equal(0, alDia.GetProperty("desfaseSegundos").GetInt32());
            Assert.False(alDia.GetProperty("desfaseMarcado").GetBoolean());
            Assert.Equal(c.Reloj.Ahora, alDia.GetProperty("ultimaLlamada").GetDateTimeOffset());

            // Mutación 3: la que dejó de llamar no sale al día (D1: 20 minutos).
            c.Reloj.Avanzar(TimeSpan.FromMinutes(19));
            Assert.Equal("alDia", Estado(await EstadoAsync(n, SucursalA)));
            c.Reloj.Avanzar(TimeSpan.FromMinutes(2));
            Assert.Equal("sinConexion", Estado(await EstadoAsync(n, SucursalA)));

            // Atrasada (D2): más de un lote (500) entre pendientes y lo recibido sin aplicar.
            Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("latido", token, Latido(c, "1.2.0", 500))).Estado);
            Assert.Equal("alDia", Estado(await EstadoAsync(n, SucursalA)));
            _ = await c.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET recibido_hasta = 1 WHERE sucursal_id = UUID_TO_BIN('{SucursalA}')");
            Assert.Equal("atrasada", Estado(await EstadoAsync(n, SucursalA)));

            // Actualización necesaria antes que atrasada (D3).
            _ = await c.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET version_aplicacion = '0.9.0' WHERE sucursal_id = UUID_TO_BIN('{SucursalA}')");
            Assert.Equal("actualizacionNecesaria", Estado(await EstadoAsync(n, SucursalA)));

            // Mutación 4: alerta, desfase marcado o revisión abierta dan con error, antes que todo lo demás.
            _ = await c.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET alerta = 'identidad_distinta' WHERE sucursal_id = UUID_TO_BIN('{SucursalA}')");
            var conAlerta = await EstadoAsync(n, SucursalA);
            Assert.Equal("conError", Estado(conAlerta));
            Assert.Equal("identidad_distinta", conAlerta.GetProperty("alerta").GetString());
            _ = await c.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET alerta = NULL, version_aplicacion = '1.2.0', recibido_hasta = 0, marca_desfase = 1 WHERE sucursal_id = UUID_TO_BIN('{SucursalA}')");
            Assert.Equal("conError", Estado(await EstadoAsync(n, SucursalA)));
            _ = await c.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET marca_desfase = 0 WHERE sucursal_id = UUID_TO_BIN('{SucursalA}')");
            Assert.Equal("alDia", Estado(await EstadoAsync(n, SucursalA)));
            _ = await c.EjecutarSqlAsync(
                "INSERT INTO syn_revision (id, empresa_id, sucursal_id, operacion_id, primera_secuencia, ultima_secuencia, estado, motivo, detenida_en, actualizado_en) VALUES "
                + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{EmpresaA}'), UUID_TO_BIN('{SucursalA}'), UUID_TO_BIN(UUID()), 1, 1, 'enEspera', 'falta', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
            Assert.Equal("alDia", Estado(await EstadoAsync(n, SucursalA)));
            _ = await c.EjecutarSqlAsync($"UPDATE syn_revision SET estado = 'enRevision', motivo = 'error' WHERE sucursal_id = UUID_TO_BIN('{SucursalA}')");
            var conRevision = await EstadoAsync(n, SucursalA);
            Assert.Equal("conError", Estado(conRevision));
            Assert.Equal(1, conRevision.GetProperty("revisionesAbiertas").GetInt64());

            // La lista trae las dos sucursales del alcance, cada una con su estado.
            var lista = (await n.EnviarAsync("GET", "/sucursales/estado")).Cuerpo.GetProperty("elementos").EnumerateArray()
                .ToDictionary(e => e.GetProperty("sucursalId").GetString()!, Estado, StringComparer.Ordinal);
            Assert.Equal(2, lista.Count);
            Assert.Equal("conError", lista[SucursalA.ToString()]);
            Assert.Equal("sinEnlace", lista[OtraSucursalA.ToString()]);
        }
    }

    /// <summary>IT-1319 (SPEC-SYN-002 §8.10; SC-039): la conciliación que cuadra quita el «con error» de la conciliación, y solo ese.</summary>
    [Fact(Timeout = 300_000)]
    public async Task AC_1319_7_al_cuadrar_la_conciliacion_la_sucursal_deja_de_verse_con_error()
    {
        await using var c = await CentralAsync(ModuloDeVentasDePrueba.Servicios(new()));
        _ = await c.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var n = (await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid")).Navegador;
        var (_, token, servidor) = await c.EnlaceConTokenAsync(SucursalA);
        using (servidor)
        {
            async Task ConciliarAsync(int ventas, string esperado)
            {
                var r = await c.ConTokenAsync(
                    "conciliaciones", token, $"{{\"dia\":\"2026-11-29\",\"modulos\":[{{\"modulo\":\"pruebad\",\"totales\":{{\"ventas\":{ventas},\"importe\":0}}}}]}}");
                Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
                Assert.Equal(esperado, r.Cuerpo.GetProperty("estado").GetString());
            }

            Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("latido", token, Latido(c, "1.2.0", 0))).Estado);
            await ConciliarAsync(1, "alerta");
            var conAlerta = await EstadoAsync(n, SucursalA);
            Assert.Equal(("conError", "alerta_conciliacion"), (Estado(conAlerta), conAlerta.GetProperty("alerta").GetString()));

            await ConciliarAsync(0, "cuadra");
            Assert.Equal("alDia", Estado(await EstadoAsync(n, SucursalA)));

            // Con otra causa (desfase marcado) sigue con error aunque la conciliación cuadre.
            await ConciliarAsync(1, "alerta");
            _ = await c.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET marca_desfase = 1 WHERE sucursal_id = UUID_TO_BIN('{SucursalA}')");
            await ConciliarAsync(0, "cuadra");
            var conDesfase = await EstadoAsync(n, SucursalA);
            Assert.Equal("conError", Estado(conDesfase));
            Assert.Equal(JsonValueKind.Null, conDesfase.GetProperty("alerta").ValueKind);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT623_otra_organizacion_fuera_del_alcance_sin_permiso_o_sin_segundo_factor_no_ven_el_estado()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        Assert.Equal("sinEnlace", Estado(await EstadoAsync(a.Navegador, SucursalA)));

        // Mutación 1: otra organización (404 sin datos) y lista sin lo ajeno.
        var b = (await CuentaAsync(c, OrganizacionB, "dueno.b@ficticia.invalid")).Navegador;
        var ajena = await b.EnviarAsync("GET", $"/sucursales/{SucursalA}/estado");
        Assert.Equal(HttpStatusCode.NotFound, ajena.Estado);
        Assert.Equal("core.no_existe", CodigoDeError(ajena));
        SinNombres(ajena.Cuerpo);
        var listaDeB = (await b.EnviarAsync("GET", "/sucursales/estado")).Cuerpo;
        Assert.Equal(["Ajena Ficticia"], Nombres(listaDeB));
        var deB = listaDeB.GetProperty("elementos").EnumerateArray().Select(e => e.GetProperty("sucursalId").GetString()).ToList();
        Assert.Equal([SucursalB.ToString()], deB);

        // Fuera del alcance en la misma organización: un rol de la otra empresa no ve las sucursales de la primera.
        var otra = await CuentaAsync(c, OrganizacionA, "otra.empresa@ficticia.invalid", administra: false);
        await AsignarAsync(c, otra.UsuarioId, OtraEmpresaA, "empresa", OtraEmpresaA, "syn.estado.consultar");
        var o = await EntrarAsync(c, "otra.empresa@ficticia.invalid", otra.Secreto);
        Assert.Equal("core.no_existe", CodigoDeError(await o.EnviarAsync("GET", $"/sucursales/{SucursalA}/estado")));
        Assert.Equal(0, (await o.EnviarAsync("GET", "/sucursales/estado")).Cuerpo.GetProperty("elementos").GetArrayLength());

        // Mutación 2: visible sin el permiso, 403; con rol de sucursal (el permiso exige alcance de empresa), 403 y lista vacía.
        var sinPermiso = await CuentaAsync(c, OrganizacionA, "sin.permiso@ficticia.invalid", administra: false);
        await AsignarAsync(c, sinPermiso.UsuarioId, EmpresaA, "empresa", EmpresaA, "core.sucursal.administrar");
        var s = await EntrarAsync(c, "sin.permiso@ficticia.invalid", sinPermiso.Secreto);
        Assert.Equal("core.permiso.denegado", CodigoDeError(await s.EnviarAsync("GET", $"/sucursales/{SucursalA}/estado")));
        Assert.Equal(0, (await s.EnviarAsync("GET", "/sucursales/estado")).Cuerpo.GetProperty("elementos").GetArrayLength());
        var gerente = await CuentaAsync(c, OrganizacionA, "gerente@ficticia.invalid", administra: false);
        await AsignarAsync(c, gerente.UsuarioId, EmpresaA, "sucursal", SucursalA, "syn.estado.consultar");
        var g = await EntrarAsync(c, "gerente@ficticia.invalid", gerente.Secreto);
        Assert.Equal("core.permiso.denegado", CodigoDeError(await g.EnviarAsync("GET", $"/sucursales/{SucursalA}/estado")));
        Assert.Equal(0, (await g.EnviarAsync("GET", "/sucursales/estado")).Cuerpo.GetProperty("elementos").GetArrayLength());

        // Con el permiso de empresa sí lo ve.
        var conPermiso = await CuentaAsync(c, OrganizacionA, "con.permiso@ficticia.invalid", administra: false);
        await AsignarAsync(c, conPermiso.UsuarioId, EmpresaA, "empresa", EmpresaA, "syn.estado.consultar");
        var p = await EntrarAsync(c, "con.permiso@ficticia.invalid", conPermiso.Secreto);
        Assert.Equal("sinEnlace", Estado(await EstadoAsync(p, SucursalA)));
        // IT-652 (SPEC-SYN-003 §7.5): con solo syn.estado.consultar llegan los nombres, sin core.sucursal.administrar.
        Assert.Equal(["Norte Ficticia", "Sur Ficticia"], Nombres((await p.EnviarAsync("GET", "/sucursales/estado")).Cuerpo));
        Assert.Equal("Norte Ficticia", (await EstadoAsync(p, SucursalA)).GetProperty("nombre").GetString());

        // IT-652, mutación 1: en la misma sesión, la sucursal visible sin el permiso de estado no entrega su nombre.
        var propia = Guid.Parse("00000000-0000-7000-8000-000000652001");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{propia}'), UUID_TO_BIN('{OtraEmpresaA}'), 'S9', 'Poniente Ficticia', UTC_TIMESTAMP(3))");
        var mixta = await CuentaAsync(c, OrganizacionA, "mixta@ficticia.invalid", administra: false);
        await AsignarAsync(c, mixta.UsuarioId, EmpresaA, "empresa", EmpresaA, "core.sucursal.administrar");
        await AsignarAsync(c, mixta.UsuarioId, OtraEmpresaA, "empresa", OtraEmpresaA, "syn.estado.consultar");
        var m = await EntrarAsync(c, "mixta@ficticia.invalid", mixta.Secreto);
        var listaMixta = (await m.EnviarAsync("GET", "/sucursales/estado")).Cuerpo;
        Assert.Equal(["Poniente Ficticia"], Nombres(listaMixta));
        SinNombres(listaMixta);
        var negada = await m.EnviarAsync("GET", $"/sucursales/{SucursalA}/estado");
        Assert.Equal("core.permiso.denegado", CodigoDeError(negada));
        SinNombres(negada.Cuerpo);

        // Sin segundo factor, ninguna de las dos responde.
        var solo = await EntrarAsync(c, "dueno.a@ficticia.invalid", a.Secreto, conFactor: false);
        Assert.Equal("portal.segundo_factor.requerido", CodigoDeError(await solo.EnviarAsync("GET", $"/sucursales/{SucursalA}/estado")));
        Assert.Equal("portal.segundo_factor.requerido", CodigoDeError(await solo.EnviarAsync("GET", "/sucursales/estado")));

        // El operador de la plataforma no ve el estado de ninguna.
        var operador = (await CuentaAsync(c, OrganizacionA, "operadora@ficticia.invalid", operador: true)).Navegador;
        Assert.Equal("core.no_existe", CodigoDeError(await operador.EnviarAsync("GET", $"/sucursales/{SucursalA}/estado")));
        Assert.Equal(0, (await operador.EnviarAsync("GET", "/sucursales/estado")).Cuerpo.GetProperty("elementos").GetArrayLength());
    }
}

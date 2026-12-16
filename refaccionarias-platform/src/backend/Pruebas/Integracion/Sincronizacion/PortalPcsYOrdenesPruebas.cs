using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-656 (SPEC-SYN-003 §6, filas PCs y Órdenes; SPEC-SYN-002 §10; CP-SYN-87): PCs de la sucursal y órdenes en el portal. Una sucursal real enlazada
/// con el central (la PC llega a la copia del central por su evento) y una organización B sembrada por SQL. Cubre las mutaciones 1 a 5 de la ficha.
/// Literales propios (L4); datos ficticios.
/// </summary>
public sealed class PortalPcsYOrdenesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid OtraEmpresaA = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000006560b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000006560b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000006560b3");
    private static readonly Guid PcB = Guid.Parse("00000000-0000-7000-8000-0000006560b4");
    private static readonly Guid OrdenB = Guid.Parse("00000000-0000-7000-8000-0000006560b5");
    private static readonly Guid Solicitante = Guid.Parse("00000000-0000-7000-8000-0000006560c1");

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto);

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc { get; } = pc;

        public EscenarioCentral C => E.Central;

        public async ValueTask DisposeAsync()
        {
            Pc.Dispose();
            await E.DisposeAsync();
        }
    }

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string CodigoDeError((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static List<string> Ids(JsonElement cuerpo) => [.. cuerpo.GetProperty("elementos").EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];

    /// <summary>S1 enlazada con una PC activa ya aplicada en el central, y una organización B con su sucursal, su PC y su orden.</summary>
    private async Task<Montaje> MontarAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-portal-1");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(pc.Id)} AND estado = 'activa'"));
        foreach (var sql in new[]
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Bin(OrganizacionB)}, 'Organización Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Bin(EmpresaB)}, {Bin(OrganizacionB)}, 'Empresa Ficticia Uno', 'EMP1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(SucursalB)}, {Bin(EmpresaB)}, 'S1', 'Ajena Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en) VALUES ({Bin(PcB)}, {Bin(EmpresaB)}, {Bin(SucursalB)}, 'caja-ajena', 'caja', 'activa', 'clave-ficticia', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))",
            OrdenSql(OrdenB, OrganizacionB, EmpresaB, SucursalB, TiposDeOrden.SuspenderPc, PcB, "pendiente", "DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY)"),
        })
        {
            _ = await e.Central.EjecutarSqlAsync(sql);
        }

        return new Montaje(e, pc);
    }

    private static string OrdenSql(Guid id, Guid organizacion, Guid empresa, Guid sucursal, string tipo, Guid pc, string estado, string venceEn) =>
        "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
        + $"VALUES ({Bin(id)}, {Bin(organizacion)}, {Bin(empresa)}, {Bin(sucursal)}, '{tipo}', JSON_OBJECT('dispositivoId', '{pc}'), {Bin(Solicitante)}, {venceEn}, '{estado}', UTC_TIMESTAMP(3))";

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra = true)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, organizacion, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return new Cuenta(n, usuario, secreto);
    }

    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, Guid empresa, string tipo, Guid alcance, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(empresa)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, '{tipo}', {Bin(alcance)}, UTC_TIMESTAMP(3))");
    }

    private static Task<long> OrdenesEnCentralAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden");

    private static Task<long> BitacorasDeOrdenAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden'");

    [Fact(Timeout = 300_000)]
    public async Task IT656_1_PCs_y_ordenes_se_cruzan_con_el_alcance_y_el_permiso_y_lo_ajeno_responde_404()
    {
        await using var m = await MontarAsync();
        var c = m.C;
        var a = (await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid")).Navegador;
        var b = (await CuentaAsync(c, OrganizacionB, "dueno.b@ficticia.invalid")).Navegador;

        // Lo propio: la PC con nombre, tipo, estado y activación; nunca la clave.
        var pcs = await a.EnviarAsync("GET", $"/sucursales/{S1}/pcs");
        Assert.Equal(HttpStatusCode.OK, pcs.Estado);
        var pc = Assert.Single(pcs.Cuerpo.GetProperty("elementos").EnumerateArray());
        Assert.Equal(m.Pc.Id.ToString(), pc.GetProperty("id").GetString());
        Assert.Equal(("caja-portal-1", "caja", "activa"), (pc.GetProperty("nombre").GetString(), pc.GetProperty("tipo").GetString(), pc.GetProperty("estado").GetString()));
        Assert.NotEqual(JsonValueKind.Null, pc.GetProperty("activadaEn").ValueKind);
        Assert.Equal(new[] { "activadaEn", "estado", "id", "nombre", "sucursalId", "tipo" }, pc.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        var clave = (string)(await c.EscalarAsync($"SELECT clave_publica FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)}"))!;
        Assert.DoesNotContain(clave, pcs.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.Empty(Ids((await a.EnviarAsync("GET", "/ordenes")).Cuerpo));

        // Mutación 1: otra organización no ve ni ordena sobre lo de A; A no alcanza lo de B; lo inexistente, igual.
        async Task NoExisteAsync(NavegadorDePortal n, string metodo, string ruta)
        {
            var r = await n.EnviarAsync(metodo, ruta);
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{metodo} {ruta}: {(int)r.Estado}");
            Assert.Equal("core.no_existe", CodigoDeError(r));
        }

        var ordenA = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender");
        Assert.Equal(HttpStatusCode.Accepted, ordenA.Estado);
        var ordenAId = ordenA.Cuerpo.GetProperty("id").GetString()!;
        foreach (var (metodo, ruta) in new[]
        {
            ("GET", $"/sucursales/{S1}/pcs"), ("POST", $"/pcs/{m.Pc.Id}/suspender"), ("POST", $"/pcs/{m.Pc.Id}/revocar"), ("GET", $"/ordenes?sucursalId={S1}"),
            ("DELETE", $"/ordenes/{ordenAId}"),
        })
        {
            await NoExisteAsync(b, metodo, ruta);
        }

        foreach (var (metodo, ruta) in new[]
        {
            ("GET", $"/sucursales/{SucursalB}/pcs"), ("POST", $"/pcs/{PcB}/suspender"), ("POST", $"/pcs/{PcB}/revocar"), ("GET", $"/ordenes?sucursalId={SucursalB}"),
            ("DELETE", $"/ordenes/{OrdenB}"), ("POST", $"/pcs/{Guid.CreateVersion7()}/suspender"), ("DELETE", $"/ordenes/{Guid.CreateVersion7()}"),
        })
        {
            await NoExisteAsync(a, metodo, ruta);
        }

        Assert.Equal([OrdenB.ToString()], Ids((await b.EnviarAsync("GET", "/ordenes")).Cuerpo));
        Assert.Equal([ordenAId], Ids((await a.EnviarAsync("GET", "/ordenes")).Cuerpo));
        Assert.Equal(2, await OrdenesEnCentralAsync(m));
        Assert.Equal("pendiente", await c.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(OrdenB)}"));

        // Mutación 1 dentro de la organización: un rol de la otra empresa no alcanza S1.
        var ajena = await CuentaAsync(c, OrganizacionA, "otra.empresa@ficticia.invalid", administra: false);
        await AsignarAsync(c, ajena.UsuarioId, OtraEmpresaA, "empresa", OtraEmpresaA, "syn.dispositivo.administrar", "syn.enlace.administrar");
        await NoExisteAsync(ajena.Navegador, "GET", $"/sucursales/{S1}/pcs");
        await NoExisteAsync(ajena.Navegador, "POST", $"/pcs/{m.Pc.Id}/suspender");
        await NoExisteAsync(ajena.Navegador, "DELETE", $"/ordenes/{ordenAId}");
        Assert.Empty(Ids((await ajena.Navegador.EnviarAsync("GET", "/ordenes")).Cuerpo));

        // Visible sin el permiso: 403, sin orden ni bitácora nuevas.
        var lector = await CuentaAsync(c, OrganizacionA, "lector@ficticia.invalid", administra: false);
        await AsignarAsync(c, lector.UsuarioId, EmpresaA, "empresa", EmpresaA, "syn.estado.consultar");
        foreach (var r in new[]
        {
            await lector.Navegador.EnviarAsync("GET", $"/sucursales/{S1}/pcs"),
            await lector.Navegador.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender"),
            await lector.Navegador.EnviarAsync("GET", "/ordenes"),
            await lector.Navegador.EnviarAsync("GET", $"/ordenes?sucursalId={S1}"),
            await lector.Navegador.EnviarAsync("DELETE", $"/ordenes/{ordenAId}"),
        })
        {
            Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, CodigoDeError(r)));
        }

        // Rol de la empresa con solo syn.dispositivo.administrar (que exige alcance de empresa, DEC-099): suspende PCs (la misma orden pendiente, D3),
        // pero no administra órdenes.
        var gerente = await CuentaAsync(c, OrganizacionA, "gerente@ficticia.invalid", administra: false);
        await AsignarAsync(c, gerente.UsuarioId, EmpresaA, "empresa", EmpresaA, "syn.dispositivo.administrar");
        var otraVez = await gerente.Navegador.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender");
        Assert.True(otraVez.Estado == HttpStatusCode.Accepted, $"{(int)otraVez.Estado}: {otraVez.Cuerpo}");
        Assert.Equal((HttpStatusCode.Accepted, ordenAId), (otraVez.Estado, otraVez.Cuerpo.GetProperty("id").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await gerente.Navegador.EnviarAsync("DELETE", $"/ordenes/{ordenAId}")).Estado);
        Assert.Equal(2, await OrdenesEnCentralAsync(m));
        Assert.Equal(1, await BitacorasDeOrdenAsync(m));
        Assert.Equal("pendiente", await c.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(Guid.Parse(ordenAId))}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT656_2_CP_SYN_87_ordenes_con_bitacora_y_segundo_factor_y_solo_se_cancela_lo_pendiente_vigente_y_sin_entregar()
    {
        await using var m = await MontarAsync();
        var c = m.C;
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var a = dueno.Navegador;

        // Suspender: 202 con la orden y bitácora con el usuario; repetirla devuelve la misma sin otra bitácora (D3).
        var suspender = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender");
        Assert.Equal(HttpStatusCode.Accepted, suspender.Estado);
        Assert.Equal(("suspenderPc", "pendiente", S1.ToString()), (suspender.Cuerpo.GetProperty("tipo").GetString(), suspender.Cuerpo.GetProperty("estado").GetString(), suspender.Cuerpo.GetProperty("sucursalId").GetString()));
        var suspenderId = Guid.Parse(suspender.Cuerpo.GetProperty("id").GetString()!);
        Assert.Equal(suspenderId.ToString(), (await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender")).Cuerpo.GetProperty("id").GetString());
        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'emitir' AND entidad_id = {Bin(suspenderId)} AND usuario_id = {Bin(dueno.UsuarioId)}"));
        Assert.Equal(1, await BitacorasDeOrdenAsync(m));

        // Mutación 5: revocar sin segundo factor reciente no emite; suspender no lo pide.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var sinFactor = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender");
        Assert.True(sinFactor.Estado == HttpStatusCode.Accepted, $"{(int)sinFactor.Estado}: {sinFactor.Cuerpo}");
        Assert.Equal("portal.sesion.confirmar", CodigoDeError(await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/revocar")));
        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'revocarPc'"));
        Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(dueno.Secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        var revocar = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/revocar");
        Assert.Equal(HttpStatusCode.Accepted, revocar.Estado);
        var revocarId = Guid.Parse(revocar.Cuerpo.GetProperty("id").GetString()!);
        Assert.Equal(2, await BitacorasDeOrdenAsync(m));

        // Lista y filtro de estado.
        Assert.Equal([revocarId.ToString(), suspenderId.ToString()], Ids((await a.EnviarAsync("GET", $"/ordenes?sucursalId={S1}&estado=pendiente")).Cuerpo));
        var malo = await a.EnviarAsync("GET", "/ordenes?estado=otroEstado");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.orden.estado_no_valido"), (malo.Estado, CodigoDeError(malo)));

        // Cancelar lo no entregado: cancelada con bitácora; otra vez, 409.
        var cancelada = await a.EnviarAsync("DELETE", $"/ordenes/{revocarId}");
        Assert.True(cancelada.Estado == HttpStatusCode.OK, $"{(int)cancelada.Estado}: {cancelada.Cuerpo}");
        Assert.Equal("cancelada", cancelada.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'cancelar' AND entidad_id = {Bin(revocarId)} AND usuario_id = {Bin(dueno.UsuarioId)}"));
        var otraVez = await a.EnviarAsync("DELETE", $"/ordenes/{revocarId}");
        Assert.Equal((HttpStatusCode.Conflict, "syn.orden.transicion_invalida"), (otraVez.Estado, CodigoDeError(otraVez)));
        Assert.Equal([revocarId.ToString()], Ids((await a.EnviarAsync("GET", "/ordenes?estado=cancelada")).Cuerpo));

        // Mutación 3: el latido entrega solo la pendiente y la marca entregada; la cancelada no llega a la sucursal.
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.LatidoAsync());
        Assert.Equal(1, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_orden_recibida WHERE id = {Bin(suspenderId)}"));
        Assert.Equal(0, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_orden_recibida WHERE id = {Bin(revocarId)}"));
        Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(suspenderId)} AND entregada_en IS NOT NULL"));
        Assert.Equal(0, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(revocarId)} AND entregada_en IS NOT NULL"));

        // Mutación 2: entregada, suspenderVenta o vencida no se cancelan; siguen igual y sin bitácora.
        var vencida = Guid.CreateVersion7();
        var venta = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync(OrdenSql(vencida, OrganizacionA, EmpresaA, S1, TiposDeOrden.SuspenderPc, m.Pc.Id, "pendiente", $"'{c.Reloj.Ahora.AddMinutes(-1).UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'"));
        _ = await c.EjecutarSqlAsync(OrdenSql(venta, OrganizacionA, EmpresaA, S1, TiposDeOrden.SuspenderVenta, m.Pc.Id, "pendiente", $"'{c.Reloj.Ahora.AddDays(1).UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'"));
        foreach (var id in new[] { suspenderId, venta, vencida })
        {
            var r = await a.EnviarAsync("DELETE", $"/ordenes/{id}");
            Assert.True(r.Estado == HttpStatusCode.Conflict, $"{id}: {(int)r.Estado}");
            Assert.Equal("syn.orden.transicion_invalida", CodigoDeError(r));
            Assert.Equal("pendiente", await c.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(id)}"));
        }

        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'cancelar'"));
        var vencidas = (await a.EnviarAsync("GET", "/ordenes?estado=vencida")).Cuerpo;
        Assert.Equal([vencida.ToString()], Ids(vencidas));
        Assert.Equal("vencida", vencidas.GetProperty("elementos")[0].GetProperty("estado").GetString());

        // Mutación 4: la sucursal no puede contestar «cancelada».
        var (_, token, servidor) = await c.EnlaceConTokenAsync(EscenarioDeSesion.OtraSucursalId);
        using var _s = servidor;
        var deOtra = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync(OrdenSql(deOtra, OrganizacionA, EmpresaA, EscenarioDeSesion.OtraSucursalId, TiposDeOrden.SuspenderPc, m.Pc.Id, "pendiente", "DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY)"));
        var contesta = await c.ConTokenAsync($"ordenes/{deOtra}/resultado", token, "{\"estado\":\"cancelada\"}");
        Assert.True(contesta.Estado == HttpStatusCode.UnprocessableEntity, $"{(int)contesta.Estado}: {contesta.Texto}");
        Assert.Equal("pendiente", await c.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(deOtra)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT656_3_una_orden_cancelada_ya_no_deja_fuera_a_la_pc_en_la_emergencia()
    {
        await using var m = await MontarAsync();
        var c = m.C;
        var a = (await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid")).Navegador;
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(S1)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");
        await using (var alcance = c.Servicios.CreateAsyncScope())
        {
            var abierta = await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>().EjecutarAsync(EscenarioCentral.Sesion, S1, "Servidor caído (prueba ficticia)", CancellationToken.None);
            Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);
        }

        async Task<string?> DesafioAsync(string origen)
        {
            await using var alcance = c.Servicios.CreateAsyncScope();
            return (await alcance.ServiceProvider.GetRequiredService<EmitirDesafioDeEmergencia>().EjecutarAsync(m.Pc.Id, origen, CancellationToken.None)).Valor.Desafio?.Desafio;
        }

        Assert.NotNull(await DesafioAsync("10.6.56.1"));
        var orden = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender");
        Assert.Equal(HttpStatusCode.Accepted, orden.Estado);
        Assert.Null(await DesafioAsync("10.6.56.2"));

        // La suspenderVenta de la emergencia aparece en la lista pero no se cancela (D2); la de la PC sí, y la PC vuelve a entrar.
        var ordenes = (await a.EnviarAsync("GET", $"/ordenes?sucursalId={S1}")).Cuerpo.GetProperty("elementos").EnumerateArray().ToList();
        Assert.Equal(["suspenderPc", "suspenderVenta"], ordenes.Select(o => o.GetProperty("tipo").GetString()!).Order(StringComparer.Ordinal));
        var venta = ordenes.Single(o => o.GetProperty("tipo").GetString() == "suspenderVenta").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.Conflict, (await a.EnviarAsync("DELETE", $"/ordenes/{venta}")).Estado);
        Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("DELETE", $"/ordenes/{orden.Cuerpo.GetProperty("id").GetString()}")).Estado);
        Assert.NotNull(await DesafioAsync("10.6.56.3"));
    }
}

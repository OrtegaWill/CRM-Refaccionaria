using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-694 (SPEC-SYN-002 §10, SPEC-SYN-003 §6; DEC-265): cajas de las PCs desde el portal. Central y sucursal en dos bases; las PCs y las cajas llegan a la
/// copia del central por sus eventos y el cambio vuelve por <c>pos.caja.actualizada</c>. Contrato con literales propios (L4), copiados de la ficha. Datos ficticios.
/// </summary>
public sealed class CajasDePcsDelPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc1, PcDePrueba pc2, string admin, string c1, string c2, NavegadorDePortal a) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc1 { get; } = pc1;

        public PcDePrueba Pc2 { get; } = pc2;

        public string Admin { get; } = admin;

        public string C1 { get; } = c1;

        public string C2 { get; } = c2;

        public NavegadorDePortal A { get; } = a;

        public EscenarioCentral C => E.Central;

        public async ValueTask DisposeAsync()
        {
            Pc1.Dispose();
            Pc2.Dispose();
            await E.DisposeAsync();
        }
    }

    private static string Bin(object id) => $"UUID_TO_BIN('{id}')";

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    /// <summary>S1 enlazada: PC1 en C1, PC2 sin caja y C2 libre, todo ya en la copia del central; y la cuenta del dueño de la organización.</summary>
    private async Task<Montaje> MontarAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" }, EscenarioCaja.Ajustes);
        var token = await e.Sucursal.AdministradorAsync();
        var pc1 = await e.Sucursal.NuevaPcActivaAsync(token, "caja-694a");
        var pc2 = await e.Sucursal.NuevaPcActivaAsync(token, "caja-694b");
        var admin = await e.Sucursal.ConPermisosAsync("admin-caja", EscenarioCaja.PermisosDeAdministrador);

        // La persona de la sucursal también existe en el central (las cajas y los turnos la nombran); aquí no viaja por sus eventos.
        var usuario = await e.Sucursal.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'admin-caja'");
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) "
            + $"VALUES ({Bin(usuario)}, {Bin(EscenarioDeSesion.OrganizacionId)}, 'admin-caja', 'Persona Ficticia', 'x', UTC_TIMESTAMP(3))");
        var c1 = await e.Sucursal.CajaAsync(admin, "C1", pc1.Id);
        var c2 = await e.Sucursal.CajaAsync(admin, "C2");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        return new Montaje(e, pc1, pc2, admin, c1, c2, await CuentaAsync(e.Central, "dueno.694@ficticia.invalid"));
    }

    private static async Task<NavegadorDePortal> CuentaAsync(EscenarioCentral c, string correo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    /// <summary>Persona de la empresa con un rol de empresa y solo <c>syn.estado.consultar</c> (sin administrar la organización), ya con sesión y segundo factor (IT-712).</summary>
    private static async Task<NavegadorDePortal> ConsultorAsync(EscenarioCentral c, string correo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
        _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = 'syn.estado.consultar'");
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = {Bin(rol)}"));
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'empresa', {Bin(EscenarioDeSesion.EmpresaId)}, UTC_TIMESTAMP(3))");
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    /// <summary>Envío de lo pendiente, latido (entrega), ejecución e informe en la sucursal, envío de los eventos y aplicación en el central.</summary>
    private static async Task SincronizarAsync(Montaje m)
    {
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.LatidoAsync());
        _ = await m.E.EnAlcanceAsync(p => p.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);
    }

    private static Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)> ReasignarAsync(Montaje m, PcDePrueba pc, string? caja) =>
        m.A.EnviarAsync("POST", $"/pcs/{pc.Id}/reasignar", new { cajaId = caja });

    private static async Task<string> PcEnCentralAsync(Montaje m, string caja) =>
        (string)(await m.C.EscalarAsync($"SELECT COALESCE(BIN_TO_UUID(pc_id), 'ninguna') FROM pos_caja WHERE id = {Bin(caja)}"))!;

    private static async Task<string> EstadoDeOrdenAsync(Montaje m, string id) => (string)(await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(id)}"))!;

    private static Task<long> OrdenesAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'reasignarPc'");

    [Fact(Timeout = 300_000)]
    public async Task IT694_4_listar_reasignar_y_quitar_de_punta_a_punta_la_copia_cambia_por_el_evento_de_la_caja()
    {
        await using var m = await MontarAsync();

        // GET /sucursales/{id}/cajas: contrato (L4) y contenido de la copia.
        var lista = await m.A.EnviarAsync("GET", $"/sucursales/{S1}/cajas");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var cajas = lista.Cuerpo.GetProperty("elementos").EnumerateArray().ToList();
        Assert.Equal([m.C1, m.C2], cajas.Select(c => c.GetProperty("id").GetString()));
        Assert.All(cajas, c => Assert.Equal(
            new[] { "activa", "clave", "dispositivoId", "id", "nombre", "turnoAbierto" }, c.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
        Assert.Equal(m.Pc1.Id.ToString(), cajas[0].GetProperty("dispositivoId").GetString());
        Assert.Equal(JsonValueKind.Null, cajas[1].GetProperty("dispositivoId").ValueKind);
        Assert.False(cajas[1].GetProperty("turnoAbierto").GetBoolean());

        // POST /pcs/{id}/reasignar → 202 (contrato L4). Reemplazar: la segunda cancela la primera, que no se entregó.
        var primera = await ReasignarAsync(m, m.Pc1, m.C2);
        Assert.True(primera.Estado == HttpStatusCode.Accepted, $"{(int)primera.Estado} {primera.Cuerpo}");
        Assert.Equal(new[] { "estado", "id", "sucursalId", "tipo", "venceEn" }, primera.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("reasignarPc", primera.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(S1.ToString(), primera.Cuerpo.GetProperty("sucursalId").GetString());
        m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        var segunda = await ReasignarAsync(m, m.Pc1, m.C2);
        Assert.Equal(HttpStatusCode.Accepted, segunda.Estado);
        var id = segunda.Cuerpo.GetProperty("id").GetString()!;
        Assert.NotEqual(primera.Cuerpo.GetProperty("id").GetString(), id);
        Assert.Equal("cancelada", await EstadoDeOrdenAsync(m, primera.Cuerpo.GetProperty("id").GetString()!));
        Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(id)} AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.cajaId')) = '{m.C2}'"));

        await SincronizarAsync(m);
        Assert.Equal("ejecutada", await EstadoDeOrdenAsync(m, id));
        Assert.Equal("ninguna", await PcEnCentralAsync(m, m.C1));
        Assert.Equal(m.Pc1.Id.ToString(), await PcEnCentralAsync(m, m.C2));

        // Quitar (null): la PC se queda sin caja en la sucursal y en la copia.
        var quitar = await ReasignarAsync(m, m.Pc1, null);
        Assert.Equal(HttpStatusCode.Accepted, quitar.Estado);
        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(quitar.Cuerpo.GetProperty("id").GetString()!)} AND JSON_TYPE(JSON_EXTRACT(cuerpo, '$.cajaId')) = 'NULL'"));
        await SincronizarAsync(m);
        Assert.Equal("ejecutada", await EstadoDeOrdenAsync(m, quitar.Cuerpo.GetProperty("id").GetString()!));
        Assert.Equal("ninguna", await PcEnCentralAsync(m, m.C2));
        Assert.Equal(0L, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM pos_caja WHERE pc_id = {Bin(m.Pc1.Id)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT694_5_la_previa_del_central_rechaza_sobre_la_copia_sin_emitir_orden()
    {
        await using var m = await MontarAsync();

        // Destino ocupada: no se intercambian PCs en silencio.
        var ocupada = await ReasignarAsync(m, m.Pc2, m.C1);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.caja.dispositivo_ya_asignado"), (ocupada.Estado, Codigo(ocupada)));

        // Caja de otra sucursal de la misma empresa (en la copia) o inexistente: 404.
        var ajena = Guid.CreateVersion7();
        _ = await m.C.EjecutarSqlAsync(
            $"INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, pc_id, activa, creado_en) VALUES ({Bin(ajena)}, {Bin(EscenarioDeSesion.EmpresaId)}, "
            + $"{Bin(EscenarioDeSesion.OtraSucursalId)}, 'X1', 'Caja ajena', NULL, 1, UTC_TIMESTAMP(3))");
        foreach (var caja in new[] { ajena, Guid.CreateVersion7() })
        {
            var r = await ReasignarAsync(m, m.Pc2, caja.ToString());
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (r.Estado, Codigo(r)));
        }

        // Destino inactiva en la copia.
        _ = await m.C.EjecutarSqlAsync($"UPDATE pos_caja SET activa = 0 WHERE id = {Bin(m.C2)}");
        var inactiva = await ReasignarAsync(m, m.Pc2, m.C2);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.caja.inactiva"), (inactiva.Estado, Codigo(inactiva)));
        _ = await m.C.EjecutarSqlAsync($"UPDATE pos_caja SET activa = 1 WHERE id = {Bin(m.C2)}");

        // Turno abierto (real, en la sucursal, llegado por su evento) en la caja destino.
        _ = await m.E.Sucursal.TurnoAsync(m.Admin, m.C2);
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);
        Assert.True((await m.A.EnviarAsync("GET", $"/sucursales/{S1}/cajas")).Cuerpo.GetProperty("elementos")[1].GetProperty("turnoAbierto").GetBoolean());
        var conTurno = await ReasignarAsync(m, m.Pc1, m.C2);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.caja.con_turno_abierto"), (conTurno.Estado, Codigo(conTurno)));

        // PC suspendida en la copia: 409.
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'suspendida' WHERE id = {Bin(m.Pc2.Id)}");
        var suspendida = await ReasignarAsync(m, m.Pc2, null);
        Assert.Equal((HttpStatusCode.Conflict, "syn.dispositivo.transicion_invalida"), (suspendida.Estado, Codigo(suspendida)));

        // Cuerpo sin cajaId o con un id mal formado: 400.
        Assert.Equal(HttpStatusCode.BadRequest, (await m.A.EnviarAsync("POST", $"/pcs/{m.Pc1.Id}/reasignar", new { })).Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await m.A.EnviarAsync("POST", $"/pcs/{m.Pc1.Id}/reasignar", new { cajaId = "no-es-un-id" })).Estado);

        Assert.Equal(0, await OrdenesAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT694_6_la_sucursal_vuelve_a_comprobar_turno_abierto_en_el_origen_aunque_la_copia_no_lo_sepa()
    {
        await using var m = await MontarAsync();
        var r = await ReasignarAsync(m, m.Pc1, m.C2);
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var id = r.Cuerpo.GetProperty("id").GetString()!;

        // El turno se abre en C1 (la caja de ORIGEN de PC1) después de emitir la orden y antes de que el central lo sepa.
        _ = await m.E.Sucursal.TurnoAsync(m.Admin, m.C1);
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.LatidoAsync());
        _ = await m.E.EnAlcanceAsync(p => p.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);

        Assert.Equal("rechazada", await EstadoDeOrdenAsync(m, id));
        Assert.Equal("pos.caja.con_turno_abierto", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(id)}"));
        Assert.Equal(m.Pc1.Id.ToString(), await PcEnCentralAsync(m, m.C1));
        Assert.Equal("ninguna", await PcEnCentralAsync(m, m.C2));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT712_3_BR_CORE_003_con_solo_consultar_el_estado_el_listado_y_reasignar_son_403_sin_orden_ni_bitacora()
    {
        await using var m = await MontarAsync();
        var consultor = await ConsultorAsync(m.C, "consultor.712@ficticia.invalid");
        var bitacoras = await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden'");

        var lista = await consultor.EnviarAsync("GET", $"/sucursales/{S1}/cajas");
        var reasignar = await consultor.EnviarAsync("POST", $"/pcs/{m.Pc1.Id}/reasignar", new { cajaId = (string?)null });

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (lista.Estado, Codigo(lista)));
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (reasignar.Estado, Codigo(reasignar)));
        Assert.Equal(0, await OrdenesAsync(m));
        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden"));
        Assert.Equal(bitacoras, await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden'"));
    }
}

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
/// IT-757 (SPEC-SYN-003 §6, BR-CORE-003; menores de IT-694 e IT-695): el 403 propio de <c>GET /sucursales/{id}/cajas</c>, <c>POST /pcs/{id}/reasignar</c> y
/// <c>GET /pcs/{id}/historial</c> sin <c>syn.dispositivo.administrar</c>, con control positivo del mismo permiso. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class PermisosDeRutasDePcsPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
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
        return new Montaje(e, pc1, pc2, admin, c1, c2, await CuentaAsync(e.Central, "dueno.757@ficticia.invalid"));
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

    /// <summary>Persona de la empresa con un rol de empresa y solo los permisos dados (sin administrar la organización), ya con sesión y segundo factor (IT-712).</summary>
    private static async Task<NavegadorDePortal> PersonaConPermisosAsync(EscenarioCentral c, string correo, params string[] permisos)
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
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        Assert.Equal((long)permisos.Length, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = {Bin(rol)}"));
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'empresa', {Bin(EscenarioDeSesion.EmpresaId)}, UTC_TIMESTAMP(3))");
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    private static Task<long> OrdenesAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'reasignarPc'");

    private static Task<long> BitacorasAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora");

    [Fact(Timeout = 300_000)]
    public async Task IT757_1_BR_CORE_003_listar_cajas_sin_syn_dispositivo_administrar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        var sin = await PersonaConPermisosAsync(m.C, "consultor.757a@ficticia.invalid", "syn.estado.consultar");
        var con = await PersonaConPermisosAsync(m.C, "gestor.757a@ficticia.invalid", "syn.dispositivo.administrar");

        var denegada = await sin.EnviarAsync("GET", $"/sucursales/{S1}/cajas");
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (denegada.Estado, Codigo(denegada)));
        Assert.False(denegada.Cuerpo.TryGetProperty("elementos", out _));

        var permitida = await con.EnviarAsync("GET", $"/sucursales/{S1}/cajas");
        Assert.True(permitida.Estado == HttpStatusCode.OK, $"{(int)permitida.Estado} {permitida.Cuerpo}");
        Assert.Equal([m.C1, m.C2], permitida.Cuerpo.GetProperty("elementos").EnumerateArray().Select(c => c.GetProperty("id").GetString()));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT757_2_BR_CORE_003_reasignar_sin_syn_dispositivo_administrar_403_sin_orden_ni_bitacora_y_con_el_permiso_202()
    {
        await using var m = await MontarAsync();
        var sin = await PersonaConPermisosAsync(m.C, "consultor.757b@ficticia.invalid", "syn.estado.consultar");
        var con = await PersonaConPermisosAsync(m.C, "gestor.757b@ficticia.invalid", "syn.dispositivo.administrar");
        var ordenes = await OrdenesAsync(m);
        var bitacoras = await BitacorasAsync(m);

        var denegada = await sin.EnviarAsync("POST", $"/pcs/{m.Pc2.Id}/reasignar", new { cajaId = m.C2 });

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (denegada.Estado, Codigo(denegada)));
        Assert.Equal((ordenes, bitacoras), (await OrdenesAsync(m), await BitacorasAsync(m)));
        Assert.Equal(0, await OrdenesAsync(m));

        var permitida = await con.EnviarAsync("POST", $"/pcs/{m.Pc2.Id}/reasignar", new { cajaId = m.C2 });
        Assert.True(permitida.Estado == HttpStatusCode.Accepted, $"{(int)permitida.Estado} {permitida.Cuerpo}");
        Assert.Equal(1, await OrdenesAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT757_3_BR_CORE_003_historial_sin_syn_dispositivo_administrar_403_y_con_el_permiso_200()
    {
        await using var m = await MontarAsync();
        var sin = await PersonaConPermisosAsync(m.C, "consultor.757c@ficticia.invalid", "syn.estado.consultar");
        var con = await PersonaConPermisosAsync(m.C, "gestor.757c@ficticia.invalid", "syn.dispositivo.administrar");

        var denegada = await sin.EnviarAsync("GET", $"/pcs/{m.Pc1.Id}/historial");
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (denegada.Estado, Codigo(denegada)));
        Assert.False(denegada.Cuerpo.TryGetProperty("elementos", out _));
        Assert.Contains("no-store", denegada.Encabezados.Valor("Cache-Control"), StringComparison.Ordinal);

        var permitida = await con.EnviarAsync("GET", $"/pcs/{m.Pc1.Id}/historial");
        Assert.True(permitida.Estado == HttpStatusCode.OK, $"{(int)permitida.Estado} {permitida.Cuerpo}");
        Assert.True(permitida.Cuerpo.TryGetProperty("elementos", out _));
    }
}

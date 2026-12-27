using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-825 (SPEC-SYN-003 §6: «409 si el enlace no está activo»): el portal no emite órdenes sobre un enlace <c>porEnlazar</c> ni <c>suspendido</c> (409, sin orden ni bitácora); sobre un enlace activo emite (202) y
/// sobre uno revocado responde 404, como hasta ahora. Se usa <c>suspender</c> de una PC activa. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class OrdenesSinEnlaceActivoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc, NavegadorDePortal a) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc { get; } = pc;

        public NavegadorDePortal A { get; } = a;

        public async ValueTask DisposeAsync()
        {
            Pc.Dispose();
            await E.DisposeAsync();
        }
    }

    /// <summary>S1 enlazada con una PC activa ya en la copia del central y el dueño de la organización con su segundo factor.</summary>
    private async Task<Montaje> MontarAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" },
            serviciosSucursal: s => s.AddScoped<Plataforma.Core.Contratos.ILicencias>(_ => new LicenciasDePrueba(new LicenciaDePrueba())));
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-825");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        return new Montaje(e, pc, await DuenoAsync(e.Central, "dueno.825@ficticia.invalid"));
    }

    private static async Task<NavegadorDePortal> DuenoAsync(EscenarioCentral c, string correo)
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

    private static Task<long> FilasAsync(Montaje m) =>
        m.E.EnCentralAsync("SELECT (SELECT COUNT(*) FROM syn_orden) * 1000 + (SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden')");

    private static Task EstadoDelEnlaceAsync(Montaje m, string desde, string hasta) =>
        m.E.Central.EjecutarSqlAsync($"UPDATE syn_sucursal_enlace SET estado = '{hasta}' WHERE sucursal_id = {Bin(S1)} AND estado = '{desde}'");

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task IT825_1_enlace_por_enlazar_o_suspendido_da_409_sin_orden_ni_bitacora_y_el_activo_emite()
    {
        await using var m = await MontarAsync();
        var filas = await FilasAsync(m);

        // Mutación 1: porEnlazar vuelve a emitir. Mutación 2: suspendido deja de rechazarse.
        foreach (var (estado, codigo) in new[] { ("porEnlazar", "syn.enlace.no_activo"), ("suspendido", "syn.enlace.suspendido") })
        {
            await EstadoDelEnlaceAsync(m, "activo", estado);
            var r = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender");
            Assert.True(r.Estado == HttpStatusCode.Conflict, $"{estado}: {(int)r.Estado} {r.Cuerpo}");
            Assert.Equal(codigo, Codigo(r));
            Assert.Equal(filas, await FilasAsync(m));
            await EstadoDelEnlaceAsync(m, estado, "activo");
        }

        var emitida = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender");
        Assert.True(emitida.Estado == HttpStatusCode.Accepted, $"{(int)emitida.Estado} {emitida.Cuerpo}");
        Assert.Equal("pendiente", emitida.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(filas + 1001, await FilasAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT825_2_enlace_revocado_da_404_sin_orden_ni_bitacora()
    {
        await using var m = await MontarAsync();
        var filas = await FilasAsync(m);
        await EstadoDelEnlaceAsync(m, "activo", "revocado");
        var r = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender");
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"{(int)r.Estado} {r.Cuerpo}");
        Assert.Equal(filas, await FilasAsync(m));
    }
}

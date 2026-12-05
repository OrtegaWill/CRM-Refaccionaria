using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>D-12 C1 (DEC-204, DEC-207; CP-TER-52): con el módulo deshabilitado su sección del historial se sigue entregando, en solo lectura.</summary>
public sealed class HistorialConModuloApagadoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed class SeccionQueAnota(string modulo, string permiso, int total) : ISeccionHistorialTercero
    {
        public List<Guid> Empresas { get; } = [];

        public string Modulo => modulo;

        public string Titulo => "Sección " + modulo;

        public string PermisoRequerido => permiso;

        public Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion)
        {
            Empresas.Add(empresaId);
            return Task.FromResult(new PaginaDeSeccion(total, total == 0 ? [] : [new ElementoDeHistorial("documento", Guid.NewGuid(), "F-1", DateTimeOffset.UnixEpoch, "Venta de prueba", 10m, "confirmado")]));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_TER_52_la_seccion_de_un_modulo_apagado_se_entrega_en_solo_lectura_y_con_su_permiso()
    {
        var ventas = new SeccionQueAnota("ven", PermisosDeTerceros.TerceroConsultar, 1);
        var finanzas = new SeccionQueAnota("fin", PermisosDeTerceros.TerceroBloquear, 1);
        var crm = new SeccionQueAnota("crm", PermisosDeTerceros.TerceroConsultar, 0);
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" }, null,
            s =>
            {
                s.AddSingleton<ISeccionHistorialTercero>(ventas);
                s.AddSingleton<ISeccionHistorialTercero>(finanzas);
                s.AddSingleton<ISeccionHistorialTercero>(crm);
            });
        var admin = await e.UsuarioAsync("admin");
        var lector = await e.UsuarioAsync("lector", PermisosDeTerceros.TerceroConsultar);
        var id = await e.TerceroOkAsync(admin, "Cliente con historia");
        var antes = await e.ObtenerAsync($"/api/v1/ter/terceros/{id}/historial", admin);
        Assert.All(antes.Cuerpo.GetProperty("secciones").EnumerateArray(), s => Assert.False(s.GetProperty("soloLectura").GetBoolean()));
        foreach (var modulo in new[] { "fin", "crm" })
        {
            await e.EjecutarAsync(
                "INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{modulo}', 0, UTC_TIMESTAMP(3)) ON DUPLICATE KEY UPDATE habilitado = 0");
        }

        var completa = await e.ObtenerAsync($"/api/v1/ter/terceros/{id}/historial", admin);
        var sinPermiso = await e.ObtenerAsync($"/api/v1/ter/terceros/{id}/historial", lector);

        Assert.True(completa.Estado == HttpStatusCode.OK, completa.Texto);
        var secciones = completa.Cuerpo.GetProperty("secciones").EnumerateArray().ToDictionary(s => s.GetProperty("modulo").GetString()!);
        Assert.Equal(["crm", "fin", "ven"], secciones.Keys.Order());
        Assert.True(secciones["fin"].GetProperty("soloLectura").GetBoolean());
        Assert.Equal(1, secciones["fin"].GetProperty("elementos").GetArrayLength());
        Assert.True(secciones["crm"].GetProperty("soloLectura").GetBoolean());
        Assert.Equal(0, secciones["crm"].GetProperty("total").GetInt32());
        Assert.False(secciones["ven"].GetProperty("soloLectura").GetBoolean());
        // Apagado y sin permiso: se omite, sin pista de que existe.
        Assert.DoesNotContain("\"fin\"", sinPermiso.Texto, StringComparison.Ordinal);
        Assert.All(finanzas.Empresas, x => Assert.Equal(EscenarioDeSesion.EmpresaId, x));
    }
}

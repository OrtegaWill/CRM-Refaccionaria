using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 puntos 6, 8 y 14: cuentas de <c>cola</c> y avisos de <c>GET /preparacion</c>. Códigos y cuentas escritos aquí (L4).</summary>
public sealed class AvisosDeColaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static async Task<JsonElement> PreparacionAsync(MundoDeTimbrado m, string nombre)
    {
        var usuario = await EscenarioFiscal.UsuarioAsync(m.E, nombre, "fis.comprobante.consultar");
        var r = await m.E.ObtenerAsync("/api/v1/fis/preparacion", usuario);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.Clone();
    }

    private static JsonElement? Aviso(JsonElement preparacion, string codigo) =>
        preparacion.GetProperty("avisos").EnumerateArray().Where(a => a.GetProperty("codigo").GetString() == codigo).Select(a => (JsonElement?)a).SingleOrDefault();

    [Fact(Timeout = 300_000)]
    public async Task Punto_8_cuenta_la_cola_y_avisa_atraso_atencion_y_detencion_solo_de_su_sucursal()
    {
        using var m = await MundoAsync();
        var limpia = await PreparacionAsync(m, "aviso-limpia");
        Assert.Equal(0, limpia.GetProperty("cola").GetProperty("pendientes").GetInt32());
        Assert.Equal(0, limpia.GetProperty("cola").GetProperty("porConfirmar").GetInt32());
        Assert.Null(Aviso(limpia, "fis.cola.atrasada"));
        Assert.Null(Aviso(limpia, "fis.cola.requiere_atencion"));
        Assert.Null(Aviso(limpia, "fis.cola.detenida"));

        var incierto = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(incierto), GuionDeTimbrado.TimbraYCorta);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        var enEspera = await m.ComprobanteAsync();
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET requiere_atencion = 1, atencion_motivo = 'prueba' WHERE id = UUID_TO_BIN('{incierto}')");

        var p = await PreparacionAsync(m, "aviso-cola");
        var cola = p.GetProperty("cola");
        Assert.Equal(1, cola.GetProperty("pendientes").GetInt32());
        Assert.Equal(1, cola.GetProperty("porConfirmar").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, cola.GetProperty("masAntiguaEn").ValueKind);
        Assert.Null(Aviso(p, "fis.cola.atrasada"));
        Assert.Equal(1, Aviso(p, "fis.cola.requiere_atencion")!.Value.GetProperty("comprobantes").GetInt32());

        // Doce horas y un minuto despues, solo la que quedo vieja cuenta como atrasada.
        await m.E.EjecutarAsync($"UPDATE fis_cola SET creado_en = creado_en - INTERVAL 721 MINUTE WHERE comprobante_id = UUID_TO_BIN('{enEspera}')");
        await m.E.EjecutarAsync("UPDATE fis_emisor SET cola_detenida = 1, cola_motivo = 'cuenta sin timbres'");
        p = await PreparacionAsync(m, "aviso-atraso");
        Assert.Equal(1, Aviso(p, "fis.cola.atrasada")!.Value.GetProperty("comprobantes").GetInt32());
        Assert.Equal(2, Aviso(p, "fis.cola.detenida")!.Value.GetProperty("comprobantes").GetInt32());
        Assert.Contains("cuenta sin timbres", Aviso(p, "fis.cola.detenida")!.Value.GetProperty("mensaje").GetString(), StringComparison.Ordinal);

        await using (var alcance = m.E.Servicios.CreateAsyncScope())
        {
            var detalle = await alcance.ServiceProvider.GetRequiredService<AvisosDeCola>().RevisarAsync(CancellationToken.None);
            Assert.Contains("fis.cola.atrasada", detalle, StringComparison.Ordinal);
            Assert.Contains("fis.cola.requiere_atencion", detalle, StringComparison.Ordinal);
            Assert.Contains("fis.cola.detenida", detalle, StringComparison.Ordinal);
        }

        // Aislamiento: lo que es de otra sucursal no se cuenta ni se avisa en esta.
        await m.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; UPDATE fis_cola SET sucursal_id = UUID_TO_BIN(UUID()); UPDATE fis_comprobante SET sucursal_id = UUID_TO_BIN(UUID()); SET FOREIGN_KEY_CHECKS = 1");
        p = await PreparacionAsync(m, "aviso-ajena");
        Assert.Equal(0, p.GetProperty("cola").GetProperty("pendientes").GetInt32());
        Assert.Equal(0, p.GetProperty("cola").GetProperty("porConfirmar").GetInt32());
        Assert.Null(Aviso(p, "fis.cola.atrasada"));
        Assert.Null(Aviso(p, "fis.cola.requiere_atencion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto_14_avisa_el_certificado_por_vencer_sin_impedir_facturar()
    {
        using var m = await MundoAsync();
        Assert.Null(Aviso(await PreparacionAsync(m, "cert-lejos"), "fis.certificado.por_vencer"));

        m.E.Reloj.Ahora = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
        await m.E.EjecutarAsync("UPDATE fis_certificado SET vigente_hasta = '2026-12-19 18:00:00' WHERE estado = 'activo'");
        var p = await PreparacionAsync(m, "cert-cerca");

        // T5: la pantalla recibe el umbral del parámetro (semilla 60).
        Assert.Equal(60, p.GetProperty("certificadoAlertaDias").GetInt32());
        var aviso = Aviso(p, "fis.certificado.por_vencer")!.Value;
        Assert.Equal(15, aviso.GetProperty("dias").GetInt32());
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero), aviso.GetProperty("vigenteHasta").GetDateTimeOffset());
        Assert.DoesNotContain(p.GetProperty("faltantes").EnumerateArray(), f => f.GetProperty("codigo").GetString() == "certificado");
    }

    private Task<MundoDeTimbrado> MundoAsync() => MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
}

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-416 (FX3): con id del proveedor, «verificar» no rearma aunque pasen 70 h con dos búsquedas sin encontrarlo (SPEC-FIS-002 §6.2.1 paso 2; menor del revisor de FX2). Y la lectura de lo
/// guardado que usa el adaptador para buscar por serie y folio (§6.2.1 paso 4). Literales propios (L4).
/// </summary>
public sealed class VerificarConIdDelProveedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Cancelar = "fis.factura.cancelar";

    [Fact(Timeout = 300_000)]
    public async Task Con_id_del_proveedor_dos_no_existe_pasadas_70_horas_no_rearman()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.CodigoDesconocido);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET requiere_atencion = 1, proveedor_documento_id = 'doc-fx3-0001' WHERE id = UUID_TO_BIN('{id}')");

        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        _ = await EscenarioFiscal.UsuarioAsync(m.E, "verifica", Cancelar);
        foreach (var espera in new[] { TimeSpan.Zero, TimeSpan.FromMinutes(11), TimeSpan.FromMinutes(11) })
        {
            m.E.Reloj.Avanzar(espera);
            var quien = await m.E.TokenDeAsync("verifica");
            var version = await m.E.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");
            var r = await m.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/fis/comprobantes/{id}/verificar", quien, new { version }, Guid.NewGuid().ToString());
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        }

        Assert.Equal(("porConfirmar", "porConfirmar"), (await m.EstadoAsync(id), await m.ColaAsync(id)));
        Assert.Equal(1, await m.E.ConsultarEscalarAsync<int>($"SELECT armado_numero FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.True(await m.E.ConsultarEscalarAsync<int>($"SELECT no_existe_veces FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{id}')") >= 2);
        Assert.Single(m.Espia.Enviadas);
    }

    [Fact(Timeout = 300_000)]
    public async Task Lo_guardado_para_buscar_es_serie_folio_receptor_y_total_del_comprobante()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        var guardado = new ComprobanteGuardadoEnSql(m.E.Servicios.GetRequiredService<IServiceScopeFactory>());

        var b = await guardado.LeerAsync(MundoDeTimbrado.Referencia(id), CancellationToken.None);

        Assert.NotNull(b);
        var esperado = (
            await m.E.ConsultarEscalarAsync<string>($"SELECT serie FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"),
            await m.E.ConsultarEscalarAsync<string>($"SELECT folio FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"),
            await m.E.ConsultarEscalarAsync<string>($"SELECT receptor_rfc FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"),
            await m.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(esperado, (b!.Serie, b.Folio, b.ReceptorRfc, b.Total));
        Assert.Null(await guardado.LeerAsync(new Plataforma.Fiscal.Aplicacion.Proveedores.ReferenciaDeEnvio("0123456789abcdef0123456789abcdef"), CancellationToken.None));
    }
}

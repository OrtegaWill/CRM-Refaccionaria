using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-594 (SPEC-FIS-002 §6.1, DEC-271): cuando sella el proveedor, el CSD vive en él y no se exige certificado local activo; con sello propio se sigue exigiendo. Todo inventado (L4).
/// </summary>
public sealed class FacturarSinCertificadoLocalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string EmisorEnProveedor = "mer_inventado_it594";

    private static async Task SinCertificadoAsync(MundoDeTimbrado m)
    {
        await m.E.EjecutarAsync("DELETE FROM fis_certificado");
        Assert.Equal(0, await m.E.ContarAsync("fis_certificado"));
    }

    private static async Task<List<string>> FaltantesAsync(MundoDeTimbrado m)
    {
        var r = await m.E.ObtenerAsync("/api/v1/fis/preparacion", m.F.Admin);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("faltantes").EnumerateArray().Select(x => x.GetProperty("codigo").GetString()!)];
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_594_1_si_sella_el_proveedor_se_factura_sin_certificado_local_y_la_preparacion_no_lo_pide()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s =>
        {
            s.RemoveAll<IProveedorTimbrado>();
            s.AddSingleton(p => new ProveedorQueSellaElProveedor(p.GetRequiredService<ProveedorEspia>()));
            s.AddSingleton<IProveedorTimbrado>(p => p.GetRequiredService<ProveedorQueSellaElProveedor>());
        });
        await m.E.EjecutarAsync(
            "INSERT INTO fis_credencial (id, empresa_id, proveedor, ambiente, emisor_en_proveedor, contenido_cifrado, nonce, etiqueta, version_llave, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'simulado', 'simulado', '{EmisorEnProveedor}', 0x00, REPEAT(0x00, 12), REPEAT(0x00, 16), 1, UTC_TIMESTAMP(3))");
        await SinCertificadoAsync(m);

        Assert.DoesNotContain("certificado", await FaltantesAsync(m));
        var id = Guid.CreateVersion7();
        var r = await m.FacturarAsync(await m.VentaCobradaAsync(), id);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante", $"id = UUID_TO_BIN('{id}') AND certificado_id IS NULL AND certificado_numero IS NULL"));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_xml", $"comprobante_id = UUID_TO_BIN('{id}') AND tipo = 'solicitud'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_594_2_con_sello_propio_y_sin_certificado_no_se_factura_y_la_preparacion_lo_pide()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await SinCertificadoAsync(m);

        Assert.Contains("certificado", await FaltantesAsync(m));
        var r = await m.FacturarAsync(await m.VentaCobradaAsync());

        Assert.Equal((422, "fis.certificado.no_disponible"), (r.Numero, r.Codigo));
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante"));
    }
}

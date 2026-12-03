using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Fiscal.EscenarioFiscal;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 punto 15 (IT-075): CP-FIS-78, la identidad de una versión de catálogos, su reactivación y la carga al arrancar. Catálogos inventados.</summary>
public sealed class VersionesDeCatalogoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioFiscal> EscenarioAsync(bool conCatalogos = true) => EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: conCatalogos);

    private static Task<string> VigenteAsync(EscenarioFiscal f) => f.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_catalogo_version WHERE estado = 'vigente'");

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_un_zip_corregido_del_mismo_original_entra_y_la_version_reemplazada_se_reactiva_solo_si_se_pide()
    {
        using var f = await EscenarioAsync(conCatalogos: false);
        var primero = Zip("original-corregido");
        var corregido = Zip("original-corregido", c => c["c_CodigoPostal"].Filas[0] = new FilaDePrueba("00001", "Descripción corregida"));
        var carga = await f.CargarAsync(primero);
        Assert.True(carga.EsCorrecto, carga.Error?.Mensaje);
        var vigente = await VigenteAsync(f);

        var correccion = await f.CargarAsync(corregido);

        Assert.True(correccion.EsCorrecto && !correccion.Valor.SinCambios, correccion.Error?.Mensaje);
        var vigenteCorregida = await VigenteAsync(f);
        Assert.NotEqual(vigente, vigenteCorregida);
        Assert.Equal("Descripción corregida", await DescripcionVigenteAsync(f));
        var filas = await f.E.ContarAsync("fis_catalogo_valor");

        // El arranque, con el ZIP viejo todavía configurado, no deshace la corrección.
        var alArrancar = await f.E.EnOperacionAsync(s => s.GetRequiredService<CargadorDeCatalogos>().CargarSinReactivarAsync(new MemoryStream(primero), CancellationToken.None));
        Assert.True(alArrancar.EsCorrecto && alArrancar.Valor.SinCambios, alArrancar.Error?.Mensaje);
        Assert.Equal("reemplazada", alArrancar.Valor.Estado);
        Assert.Equal(vigenteCorregida, await VigenteAsync(f));

        // Pedirlo sí la reactiva, sin volver a insertar sus filas.
        var reactivada = await f.CargarAsync(primero);

        Assert.True(reactivada.EsCorrecto && !reactivada.Valor.SinCambios, reactivada.Error?.Mensaje);
        Assert.Equal(vigente, await VigenteAsync(f));
        Assert.Equal("Código inventado", await DescripcionVigenteAsync(f));
        Assert.Equal((2L, filas), (await f.E.ContarAsync("fis_catalogo_version"), await f.E.ContarAsync("fis_catalogo_valor")));
        Assert.Equal(1, await f.E.ContarAsync("fis_catalogo_version", "estado = 'reemplazada'"));
    }

    private static Task<string> DescripcionVigenteAsync(EscenarioFiscal f) => f.E.ConsultarEscalarAsync<string>(
        "SELECT d.descripcion FROM fis_catalogo_valor d JOIN fis_catalogo_version v ON v.id = d.version_id WHERE v.estado = 'vigente' AND d.catalogo = 'c_CodigoPostal' AND d.clave = '00001'");

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_con_el_zip_en_la_configuracion_el_servidor_lo_carga_al_arrancar()
    {
        var carpeta = Directory.CreateTempSubdirectory("fis-arranque").FullName;
        try
        {
            var zip = Path.Combine(carpeta, "catalogos.zip");
            await File.WriteAllBytesAsync(zip, Zip("original-del-arranque"));

            using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Fiscal:CatalogosZip"] = zip });

            var vigentes = 0L;
            for (var i = 0; i < 600 && vigentes == 0; i++)
            {
                await Task.Delay(100);
                vigentes = await e.ContarAsync("fis_catalogo_version", "estado = 'vigente'");
            }

            Assert.Equal(1, vigentes);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }
}

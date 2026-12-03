using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Fiscal.EscenarioFiscal;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 punto 15 (IT-088): la fecha de publicación es parte de la identidad de una versión, y un reinicio con el ZIP viejo configurado no deshace una carga posterior.</summary>
public sealed class CargaAlArrancarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_el_mismo_contenido_con_otra_fecha_de_publicacion_es_otra_version()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: false);
        var original = Zip("original-con-fecha");
        var carga = await f.CargarAsync(original);
        Assert.True(carga.EsCorrecto, carga.Error?.Mensaje);

        var otraFecha = await f.CargarAsync(ConFecha(original, "2026-11-27"));

        Assert.True(otraFecha.EsCorrecto && !otraFecha.Valor.SinCambios, otraFecha.Error?.Mensaje);
        Assert.NotEqual(carga.Valor.VersionId, otraFecha.Valor.VersionId);
        Assert.Equal("2026-11-27", await f.E.ConsultarEscalarAsync<string>("SELECT DATE_FORMAT(publicado_en, '%Y-%m-%d') FROM fis_catalogo_version WHERE estado = 'vigente'"));
        Assert.Equal(2, await f.E.ContarAsync("fis_catalogo_version"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_al_reiniciar_con_el_ZIP_viejo_configurado_no_se_reactiva_la_version_reemplazada()
    {
        var carpeta = Directory.CreateTempSubdirectory("fis-reinicio").FullName;
        try
        {
            var ruta = Path.Combine(carpeta, "catalogos.zip");
            var viejo = Zip("original-viejo");
            await File.WriteAllBytesAsync(ruta, viejo);
            using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Fiscal:CatalogosZip"] = ruta });
            var arranque = Assert.IsAssignableFrom<BackgroundService>(e.Servicios.GetServices<IHostedService>().Single(s => s.GetType().Name == "CargaDeCatalogosAlArrancar"));
            await arranque.ExecuteTask!;
            var manual = await e.EnOperacionAsync(s => s.GetRequiredService<CargadorDeCatalogos>().CargarAsync(new MemoryStream(Zip("original-a-mano")), null, CancellationToken.None));
            Assert.True(manual.EsCorrecto && !manual.Valor.SinCambios, manual.Error?.Mensaje);

            await arranque.StopAsync(CancellationToken.None);
            await arranque.StartAsync(CancellationToken.None);
            await arranque.ExecuteTask!;

            Assert.Equal(manual.Valor.VersionId.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_catalogo_version WHERE estado = 'vigente'"));
            Assert.Equal(1, await e.ContarAsync("fis_catalogo_version", "estado = 'reemplazada'"));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private static byte[] ConFecha(byte[] zip, string publicadoEn)
    {
        using var memoria = new MemoryStream();
        memoria.Write(zip);
        using (var archivo = new ZipArchive(memoria, ZipArchiveMode.Update, leaveOpen: true))
        {
            JsonNode manifiesto;
            using (var lectura = archivo.GetEntry("manifiesto.json")!.Open())
            {
                manifiesto = JsonNode.Parse(lectura)!;
            }

            manifiesto["publicadoEn"] = publicadoEn;
            archivo.GetEntry("manifiesto.json")!.Delete();
            using var escritura = archivo.CreateEntry("manifiesto.json").Open();
            escritura.Write(Encoding.UTF8.GetBytes(manifiesto.ToJsonString()));
        }

        return memoria.ToArray();
    }
}

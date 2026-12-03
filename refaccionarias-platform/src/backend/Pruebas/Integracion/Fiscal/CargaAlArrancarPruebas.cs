using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plataforma.Anfitrion.Sucursal.Comandos;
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

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_el_comando_sin_reactivar_no_vuelve_atras_y_con_reactivar_si()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: false);
        var carpeta = Directory.CreateTempSubdirectory("fis-reactivar").FullName;
        try
        {
            async Task<string> ArchivoAsync(string nombre, byte[] zip)
            {
                var ruta = Path.Combine(carpeta, nombre + ".zip");
                await File.WriteAllBytesAsync(ruta, zip);
                return ruta;
            }

            Task<string> VigenteAsync() => f.E.ConsultarEscalarAsync<string>("SELECT DATE_FORMAT(publicado_en, '%Y-%m-%d') FROM fis_catalogo_version WHERE estado = 'vigente'");

            var delPaquete = await ArchivoAsync("paquete", Zip("original-del-paquete"));
            var aMano = await ArchivoAsync("a-mano", ConFecha(Zip("original-nuevo"), "2026-11-27"));
            var nuncaCargado = await ArchivoAsync("atrasado", ConFecha(Zip("original-atrasado"), "2026-11-01"));
            Assert.Equal(0, (await ComandoAsync(f, delPaquete)).Codigo);
            Assert.Equal(0, (await ComandoAsync(f, aMano)).Codigo);
            Assert.Equal("2026-11-27", await VigenteAsync());

            // Reinstalar o actualizar: ni la reemplazada ni una publicación anterior que nunca se cargó.
            foreach (var ruta in new[] { delPaquete, nuncaCargado })
            {
                var sinPedirlo = await ComandoAsync(f, ruta);
                Assert.True(sinPedirlo.Codigo == 0 && sinPedirlo.Texto.Contains("No se cambió nada; para volver a ellos agregue --reactivar", StringComparison.Ordinal), sinPedirlo.Texto);
                Assert.Equal("2026-11-27", await VigenteAsync());
            }

            Assert.Equal(2, await f.E.ContarAsync("fis_catalogo_version"));
            var otroArgumento = await ComandoAsync(f, delPaquete, "--forzar");
            Assert.True(otroArgumento.Codigo == 2 && otroArgumento.Texto.Contains("Uso: cargar-catalogos-fiscales <zip> [--reactivar]", StringComparison.Ordinal), otroArgumento.Texto);

            var reactivada = await ComandoAsync(f, delPaquete, "--reactivar");
            Assert.True(reactivada.Codigo == 0 && reactivada.Texto.Contains("Catálogos cargados", StringComparison.Ordinal), reactivada.Texto);
            Assert.Equal("2026-11-20", await VigenteAsync());
            Assert.Equal(0, (await ComandoAsync(f, nuncaCargado, "--reactivar")).Codigo);
            Assert.Equal("2026-11-01", await VigenteAsync());

            // Una publicación posterior entra sin pedir nada.
            var posterior = await ComandoAsync(f, await ArchivoAsync("posterior", ConFecha(Zip("original-posterior"), "2026-11-30")));
            Assert.True(posterior.Codigo == 0 && posterior.Texto.Contains("Catálogos cargados", StringComparison.Ordinal), posterior.Texto);
            Assert.Equal("2026-11-30", await VigenteAsync());
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private static async Task<(int Codigo, string Texto)> ComandoAsync(EscenarioFiscal f, params string[] resto)
    {
        var texto = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(["cargar-catalogos-fiscales", .. resto], texto, texto, c =>
        {
            c.Environment.EnvironmentName = "Production";
            _ = c.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = f.E.Cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            });
        });
        return (codigo, texto.ToString());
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

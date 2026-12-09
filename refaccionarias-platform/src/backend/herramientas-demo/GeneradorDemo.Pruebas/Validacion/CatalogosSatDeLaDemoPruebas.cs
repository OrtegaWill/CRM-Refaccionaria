using System.IO.Compression;
using System.Security.Cryptography;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>IT-471 (DEC-252): la huella del ZIP de catálogos del SAT se comprueba antes de cargar. Literales propios (L4); el ZIP y su ORIGEN.md son de la prueba.</summary>
public sealed class CatalogosSatDeLaDemoPruebas
{
    private const string Huella = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void CP_DEMO_471_La_huella_declarada_se_lee_de_ORIGEN()
    {
        var texto = "- SHA-256 del original: `AAAA`\n- SHA-256 del ZIP: `" + Huella.ToUpperInvariant() + "`\n- Catálogos: 17";
        Assert.Equal(Huella, CatalogosSatDeLaDemo.HuellaDeclarada(texto));
        Assert.Null(CatalogosSatDeLaDemo.HuellaDeclarada("- SHA-256 del original: `" + Huella + "`"));
    }

    [Fact]
    public void CP_DEMO_471_Localiza_el_ZIP_por_opcion_entorno_o_repositorio()
    {
        var migraciones = Path.Combine(Path.GetTempPath(), "plat", "database", "migrations");
        Assert.Equal("/x/a.zip", CatalogosSatDeLaDemo.Localizar("/x/a.zip", "/y/b.zip", migraciones));
        Assert.Equal("/y/b.zip", CatalogosSatDeLaDemo.Localizar(null, "/y/b.zip", migraciones));
        Assert.Equal(Path.Combine(Path.GetTempPath(), "plat", "instalador", "catalogos", "catalogos-sat.zip"), CatalogosSatDeLaDemo.Localizar(" ", null, migraciones));
    }

    [Fact(Timeout = 30_000)]
    public async Task CP_DEMO_471_Un_ZIP_que_no_coincide_con_su_huella_se_rechaza_y_uno_que_coincide_pasa()
    {
        var carpeta = Directory.CreateTempSubdirectory("demo-cat-").FullName;
        try
        {
            var zip = Path.Combine(carpeta, "catalogos-sat.zip");
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                await using var e = z.CreateEntry("manifiesto.json").Open();
                await e.WriteAsync("{}"u8.ToArray());
            }

            Assert.Contains("No existe", await CatalogosSatDeLaDemo.VerificarHuellaAsync(Path.Combine(carpeta, "otro.zip"), default), StringComparison.Ordinal);
            Assert.Contains("Falta ORIGEN.md", await CatalogosSatDeLaDemo.VerificarHuellaAsync(zip, default), StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(carpeta, "ORIGEN.md"), "- SHA-256 del ZIP: `" + Huella + "`\n");
            Assert.Contains("no coincide", await CatalogosSatDeLaDemo.VerificarHuellaAsync(zip, default), StringComparison.Ordinal);
            var real = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(zip))).ToLowerInvariant();
            await File.WriteAllTextAsync(Path.Combine(carpeta, "ORIGEN.md"), "- SHA-256 del ZIP: `" + real + "`\n");
            Assert.Null(await CatalogosSatDeLaDemo.VerificarHuellaAsync(zip, default));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }
}

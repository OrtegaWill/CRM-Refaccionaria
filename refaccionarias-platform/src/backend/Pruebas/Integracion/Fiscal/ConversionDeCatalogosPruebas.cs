using Plataforma.Herramientas.CatalogosSat;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Unitarias.Fiscal;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 punto 15 (IT-064): el ZIP que produce la herramienta <c>catalogos-sat</c> es el que carga el servidor. Libro inventado.</summary>
public sealed class ConversionDeCatalogosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_el_zip_de_la_herramienta_se_carga_y_deja_vigentes_sus_claves_y_columnas()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: false);
        using var zip = new MemoryStream();
        _ = ConversorDeCatalogos.Convertir(new MemoryStream(XlsSintetico.Completo().Escribir()), "libro-inventado.xls", new DateOnly(2026, 11, 20), zip);

        var carga = await f.CargarAsync(zip.ToArray());

        Assert.True(carga.EsCorrecto, carga.Error?.Mensaje);
        Assert.Equal("vigente", carga.Valor.Estado);
        Assert.Equal(22, carga.Valor.Filas);
        Assert.Equal("901,902", await f.E.ConsultarEscalarAsync<string>(
            "SELECT JSON_UNQUOTE(JSON_EXTRACT(atributos, '$.regimenes')) FROM fis_catalogo_valor WHERE catalogo = 'c_UsoCFDI' AND clave = 'U01'"));
        Assert.Equal(2L, await f.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_catalogo_valor WHERE catalogo = 'c_CodigoPostal'"));
    }
}

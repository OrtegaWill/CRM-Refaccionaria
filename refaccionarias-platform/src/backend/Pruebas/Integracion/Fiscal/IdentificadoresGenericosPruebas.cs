using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>DEC-115 punto 8 y SPEC-FIS-001 §6.1 (BR-TER-001): FIS aporta a TER los RFC genéricos (S8, regla 2.7.1.23); repetirlos no es duplicado. Literales escritos aquí (L4).</summary>
public sealed class IdentificadoresGenericosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task BR_TER_001_los_RFC_genericos_se_repiten_sin_ser_duplicado_y_los_demas_siguen_siendo_unicos()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await f.E.TiendaAsync();
        Task<RespuestaHttp> AltaAsync(string nombre, string rfc) =>
            f.E.PublicarAsync("/api/v1/ter/terceros", t.Admin, new { tipoPersona = "moral", nombre, identificadorFiscal = rfc, roles = new[] { "cliente" } });

        string[][] genericos = [["XAXX010101000", " xaxx010101000 ", "Mostrador Inventado", "Taller Ficticio"], ["XEXX010101000", "xexx010101000", "Importadora Supuesta", "Foraneo de Prueba"]];
        foreach (var caso in genericos)
        {
            var uno = await AltaAsync(caso[2], caso[0]);
            var dos = await AltaAsync(caso[3], caso[1]);
            Assert.True(uno.Estado == HttpStatusCode.Created, uno.Texto);
            Assert.True(dos.Estado == HttpStatusCode.Created, dos.Texto);

            var buscar = await f.E.PublicarAsync("/api/v1/ter/terceros/buscar-duplicados", t.Admin, new { identificadorFiscal = caso[0] });
            Assert.True(buscar.Estado == HttpStatusCode.OK, buscar.Texto);
            Assert.Equal(0, buscar.Cuerpo.GetProperty("coincidencias").GetArrayLength());
        }

        var propio = await AltaAsync("Compania Uno Inventada", "BBB010101BBA");
        var repetido = await AltaAsync("Distinta Razon Supuesta", "BBB010101BBA");
        Assert.True(propio.Estado == HttpStatusCode.Created, propio.Texto);
        Assert.Equal((HttpStatusCode.Conflict, "ter.tercero.identificador_fiscal_repetido"), (repetido.Estado, repetido.Codigo));
    }
}

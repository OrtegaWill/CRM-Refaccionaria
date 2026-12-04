using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 punto 5 (IT-090): los parámetros fiscales se listan aunque el contador no haya dado el valor.</summary>
public sealed class ParametrosFiscalesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_013_un_parametro_decimal_sin_valor_se_lista_como_nulo()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, token) = await e.AdminCore002Async();

        var lista = await e.ObtenerAsync("/api/v1/core/parametros?modulo=fis", token);

        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var tope = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(p => p.GetProperty("codigo").GetString() == "fis.ajuste_centavos_maximo");
        Assert.Equal("decimal", tope.GetProperty("tipo").GetString());
        Assert.Equal(JsonValueKind.Null, tope.GetProperty("valorPorOmision").ValueKind);
        Assert.Equal(JsonValueKind.Null, tope.GetProperty("valorEfectivo").ValueKind);
    }
}

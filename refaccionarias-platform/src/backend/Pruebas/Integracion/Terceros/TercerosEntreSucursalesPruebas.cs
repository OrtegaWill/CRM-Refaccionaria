using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>BR-TER-003: terceros y condiciones comerciales son de la empresa; desde otra sucursal se ven y se administran los mismos.</summary>
public sealed class TercerosEntreSucursalesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    [Fact(Timeout = 240_000)]
    public async Task BR_TER_003_el_tercero_y_sus_condiciones_son_los_mismos_desde_otra_sucursal_de_la_empresa()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var centro = await e.UsuarioAsync("centro");
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("norte", EscenarioTerceros.Todos);
        var id = await e.TerceroOkAsync(centro, "Flotilla Compartida", "FCO010101AB1", ["cliente"]);
        var ficha = $"/api/v1/ter/terceros/{id}";
        var condiciones = ficha + "/condiciones";
        var alta = await e.ReemplazarAsync(condiciones, centro, new { cliente = new { descuentoPorcentaje = 5m, descuentoTope = 15m, version = 0 }, motivo = "Acuerdo de prueba" });
        Assert.True(alta.Estado == HttpStatusCode.OK, alta.Texto);

        var vista = await e.DesdeLaSegundaAsync(HttpMethod.Get, ficha, norte);
        Assert.True(vista.Estado == HttpStatusCode.OK, vista.Texto);
        Assert.Equal("Flotilla Compartida", vista.Propiedad("nombre"));
        var lista = await e.DesdeLaSegundaAsync(HttpMethod.Get, "/api/v1/ter/terceros?texto=Flotilla", norte);
        Assert.Contains(id, lista.Texto, StringComparison.OrdinalIgnoreCase);
        var leidas = await e.DesdeLaSegundaAsync(HttpMethod.Get, condiciones, norte);
        Assert.True(leidas.Estado == HttpStatusCode.OK, leidas.Texto);
        Assert.Equal(5m, leidas.Cuerpo.GetProperty("cliente").GetProperty("descuentoPorcentaje").GetDecimal());
        Assert.Equal(15m, leidas.Cuerpo.GetProperty("cliente").GetProperty("descuentoTope").GetDecimal());

        // El identificador fiscal tampoco se repite desde la otra sucursal: no hay una ficha por sucursal.
        var repetido = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/ter/terceros", norte, new { tipoPersona = "moral", nombre = "Otro nombre", identificadorFiscal = "FCO010101AB1", confirmaDistinto = true });
        Assert.Equal("ter.tercero.identificador_fiscal_repetido", repetido.Codigo);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "identificador_fiscal_clave = 'FCO010101AB1'"));
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "posible_duplicado = 1"));

        // Se administra desde la segunda, con la versión que dejó la primera, y la primera ve el cambio.
        var version = leidas.Cuerpo.GetProperty("cliente").GetProperty("version").GetInt32();
        var cambio = await e.DesdeLaSegundaAsync(HttpMethod.Put, condiciones, norte, new { cliente = new { descuentoPorcentaje = 8m, descuentoTope = 15m, version }, motivo = "Ajuste desde la segunda" });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        Assert.Equal(8m, (await e.ObtenerAsync(condiciones, centro)).Cuerpo.GetProperty("cliente").GetProperty("descuentoPorcentaje").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "es_publico_general = 0"));
    }
}

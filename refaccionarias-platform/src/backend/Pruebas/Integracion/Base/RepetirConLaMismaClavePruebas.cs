using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// Uso de <see cref="RepetirConLaMismaClave"/> (P-20). El alta de un tercero sin identificador fiscal y confirmada como distinta no tiene
/// llave única que la detenga: si la ruta dejara de respetar la clave, quedarían dos fichas. Datos ficticios.
/// </summary>
public sealed class RepetirConLaMismaClavePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_idempotencia_P_20_repetir_el_alta_tras_perder_la_respuesta_no_duplica()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.UsuarioAsync("admin");

        var alta = await e.ExigirSinDuplicarAsync(
            HttpMethod.Post, "/api/v1/ter/terceros", token,
            new { tipoPersona = "moral", nombre = "Cliente sin respuesta", roles = new[] { "cliente" }, confirmaDistinto = true },
            "ter_tercero");

        Assert.Equal(201, alta.Numero);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "nombre = 'Cliente sin respuesta'"));
    }
}

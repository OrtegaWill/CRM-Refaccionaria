using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>SPEC-REP-001 §2.5 (IT-056 parte 2): <c>ITerceros.NombresAsync</c> trae los nombres en un lote, solo de la empresa, sin repetidos y más allá de un lote de 500. Datos ficticios.</summary>
public sealed class NombresDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task SPEC_REP_001_NombresAsync_devuelve_los_nombres_de_la_empresa_en_un_lote_y_omite_los_ajenos_e_inexistentes()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var uno = Guid.Parse(await e.TerceroOkAsync(admin, "Cliente Ficticio Uno 2417"));
        var dos = Guid.Parse(await e.TerceroOkAsync(admin, "Cliente Ficticio Dos 2417"));
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync($"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, estado, creado_en, version) SELECT UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), tipo_persona, 'Tercero de otra empresa', 'tercero de otra empresa', estado, creado_en, 1 FROM ter_tercero WHERE id = UUID_TO_BIN('{uno}')");
        await using var alcance = e.Servicios.CreateAsyncScope();
        var terceros = alcance.ServiceProvider.GetRequiredService<ITerceros>();

        var nombres = await terceros.NombresAsync(EscenarioDeSesion.EmpresaId, [uno, dos, uno, ajeno, Guid.CreateVersion7()], default);

        Assert.Equal(2, nombres.Count);
        Assert.Equal("Cliente Ficticio Uno 2417", nombres[uno]);
        Assert.Equal("Cliente Ficticio Dos 2417", nombres[dos]);
        Assert.Empty(await terceros.NombresAsync(EscenarioDeSesion.EmpresaId, [], default));
        var muchos = Enumerable.Range(0, 1200).Select(_ => Guid.CreateVersion7()).Append(dos).ToList();
        var delLote = await terceros.NombresAsync(EscenarioDeSesion.EmpresaId, muchos, default);
        Assert.Equal("Cliente Ficticio Dos 2417", Assert.Single(delLote).Value);
    }

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
}

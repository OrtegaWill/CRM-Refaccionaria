using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// El arnés conecta el servidor con la cuenta de operar (IT-055). «Nada que conceder» (base vacía, o ya concedida) no es «sin cuenta limitada»: no se vuelve a
/// administrador sin avisar. Solo la lista cerrada de <see cref="FabricaAnfitrion"/> lo hace.
/// </summary>
public sealed class CuentaDelArnesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string UsuarioDelServidor(FabricaAnfitrion fabrica) =>
        new MySqlConnectionStringBuilder(fabrica.Services.GetRequiredService<IConfiguration>()["Plataforma:BaseDatos:CadenaConexion"]!).UserID;

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_una_base_sin_nada_que_conceder_corre_con_la_cuenta_de_operar_no_con_administrador()
    {
        Assert.True(MySqlDesechable.ConDosCuentas, "Esta prueba solo tiene sentido con las dos cuentas del arnés.");
        var cadena = await MySql.CrearBaseVaciaAsync();
        var cuentas = MySql.CuentasDe(cadena)!;

        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        });

        Assert.Equal(cuentas.Usuario, UsuarioDelServidor(fabrica));
        Assert.NotEqual(new MySqlConnectionStringBuilder(cadena).UserID, UsuarioDelServidor(fabrica));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_una_base_ya_concedida_corre_con_la_cuenta_de_operar_no_con_administrador()
    {
        using var e = await Core.EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var cuentas = MySql.CuentasDe(e.Cadena)!;
        Assert.Equal(0, MySqlDesechable.ConcederAhora(e.Cadena, cuentas));

        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = e.Cadena,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        });

        Assert.Equal(cuentas.Usuario, UsuarioDelServidor(fabrica));
    }
}

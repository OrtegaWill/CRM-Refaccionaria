using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// <c>ISucursales.ListarActivasAsync</c> (IT-463, SPEC-INV-003 §5.1): solo las activas de la empresa pedida, en orden por nombre y luego por identificador.
/// Contra MySQL 8.4 real y los guiones reales de <c>core/0001</c>. Datos ficticios; literales propios (L4).
/// </summary>
public sealed class SucursalesActivasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly OrigenDelCambio Origen = new(EscenarioCore.UsuarioDeOrigen, Guid.Parse("00000000-0000-7000-8000-0000000000e1"));

    private static readonly DatosDeEmpresa Datos = new("Empresa Ficticia SA", "ABC 010101 XY1", "mxn", "America/Mexico_City", true);

    private static async Task<(Guid OrganizacionId, Guid EmpresaId)> EmpresaAsync(EscenarioCore e, string organizacion, string razonSocial, string rfc = "ABC 010101 XY1")
    {
        var org = (await e.EnOperacionAsync(s => s.GetRequiredService<RegistrarOrganizacion>().EjecutarAsync(organizacion, Origen, CancellationToken.None))).Valor;
        return (org.Id, await OtraEmpresaAsync(e, org.Id, razonSocial, rfc));
    }

    /// <summary>El identificador fiscal no se repite dentro de una organización: cada empresa de la misma organización lleva el suyo.</summary>
    private static async Task<Guid> OtraEmpresaAsync(EscenarioCore e, Guid organizacionId, string razonSocial, string rfc = "ABC 010101 XY1")
    {
        var emp = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearEmpresa>().EjecutarAsync(organizacionId, Datos with { RazonSocial = razonSocial, IdentificadorFiscal = rfc }, Origen, CancellationToken.None))).Valor;
        return emp.Id;
    }

    private static async Task<Guid> SucursalAsync(EscenarioCore e, Guid organizacionId, Guid empresaId, string codigo, string nombre)
    {
        var r = await e.EnOperacionAsync(s => s.GetRequiredService<CrearSucursal>().EjecutarAsync(organizacionId, empresaId, codigo, nombre, Origen, CancellationToken.None));
        return r.Valor.Id;
    }

    private static Task SuspenderAsync(EscenarioCore e, Guid empresaId, Guid sucursalId) =>
        e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(empresaId, sucursalId, Guid.Empty, Origen, CancellationToken.None));

    private static Task DarDeBajaAsync(EscenarioCore e, Guid empresaId, Guid sucursalId) =>
        e.EnOperacionAsync(s => s.GetRequiredService<DarDeBajaSucursal>().EjecutarAsync(empresaId, sucursalId, Guid.Empty, Origen, CancellationToken.None));

    private static Task<IReadOnlyList<SucursalConsultada>> ListarAsync(EscenarioCore e, Guid empresaId) =>
        e.EnOperacionAsync(s => s.GetRequiredService<ISucursales>().ListarActivasAsync(empresaId, CancellationToken.None));

    [Fact(Timeout = 120_000)]
    public async Task IT_463_lista_solo_las_activas_de_la_empresa_ordenadas_por_nombre()
    {
        using var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (org, empresa) = await EmpresaAsync(e, "Organización Ficticia", "Empresa Ficticia SA");
        await SucursalAsync(e, org, empresa, "M1", "Matriz");
        var centro = await SucursalAsync(e, org, empresa, "C1", "Centro");
        var norte = await SucursalAsync(e, org, empresa, "N1", "Norte");
        var sur = await SucursalAsync(e, org, empresa, "S1", "Sur");
        await SuspenderAsync(e, empresa, norte);
        await DarDeBajaAsync(e, empresa, sur);

        var lista = await ListarAsync(e, empresa);

        Assert.Equal(["Centro", "Matriz"], lista.Select(x => x.Nombre).ToArray());
        Assert.Equal(centro, lista[0].Id);
        Assert.All(lista, x => Assert.Equal(EstadoSucursal.Activa, x.Estado));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_463_no_incluye_sucursales_de_otra_empresa_ni_de_otra_organizacion()
    {
        using var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (org, empresa) = await EmpresaAsync(e, "Organización Ficticia", "Empresa Ficticia SA");
        var empresaHermana = await OtraEmpresaAsync(e, org, "Empresa Hermana SA", "BCD 010101 XY2");
        var (orgAjena, empresaDeOtraOrg) = await EmpresaAsync(e, "Organización Ajena", "Empresa de Otra Organización SA", "CDE 010101 XY3");
        await SucursalAsync(e, org, empresa, "M1", "Matriz");
        var otra = await SucursalAsync(e, org, empresaHermana, "O1", "Otra Ficticia");
        var ajena = await SucursalAsync(e, orgAjena, empresaDeOtraOrg, "A1", "Ajena Ficticia");

        var lista = await ListarAsync(e, empresa);

        Assert.Equal(["Matriz"], lista.Select(x => x.Nombre).ToArray());
        Assert.DoesNotContain(lista, x => x.Id == otra || x.Id == ajena);
        Assert.Equal(["Otra Ficticia"], (await ListarAsync(e, empresaHermana)).Select(x => x.Nombre).ToArray());
        Assert.Equal(["Ajena Ficticia"], (await ListarAsync(e, empresaDeOtraOrg)).Select(x => x.Nombre).ToArray());
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_463_vacia_si_la_empresa_no_tiene_activas_o_no_tiene_sucursales()
    {
        using var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (org, empresa) = await EmpresaAsync(e, "Organización Ficticia", "Empresa Ficticia SA");
        var (_, sinSucursales) = await EmpresaAsync(e, "Organización Vacía", "Empresa Sin Sucursales SA");
        var suspendida = await SucursalAsync(e, org, empresa, "P1", "Pausa");
        await SuspenderAsync(e, empresa, suspendida);

        Assert.Empty(await ListarAsync(e, empresa));
        Assert.Empty(await ListarAsync(e, sinSucursales));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_463_desempata_por_identificador_cuando_el_nombre_coincide()
    {
        using var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (org, empresa) = await EmpresaAsync(e, "Organización Ficticia", "Empresa Ficticia SA");
        var a = await SucursalAsync(e, org, empresa, "M1", "Mostrador");
        var b = await SucursalAsync(e, org, empresa, "M2", "Mostrador");
        var c = await SucursalAsync(e, org, empresa, "M3", "Mostrador");

        var ids = (await ListarAsync(e, empresa)).Select(x => x.Id).ToArray();

        // El orden de desempate es el de la cadena del identificador, el mismo que usa el servidor.
        Assert.Equal(new[] { a, b, c }.OrderBy(x => x.ToString(), StringComparer.Ordinal).ToArray(), ids);
    }
}

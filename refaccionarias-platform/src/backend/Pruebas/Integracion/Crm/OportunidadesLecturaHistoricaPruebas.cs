using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Crm.EscenarioOportunidades;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>DEC-212 (IT-417): con CRM apagado de verdad, las dos lecturas de oportunidades responden con su permiso y sin mostrar lo ajeno; lo demás de oportunidades y etapas sigue negado.</summary>
public sealed class OportunidadesLecturaHistoricaPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task DEC_212_con_CRM_apagado_la_lista_y_la_ficha_de_oportunidades_responden_con_permiso_sin_el_no_y_sin_datos_ajenos_y_las_escrituras_siguen_negadas()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        var et = await e.EtapasAsync(config);
        var lector = await e.GerenteOpAsync("lector");
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var cliente = await e.NuevoTerceroAsync(lector, "Cliente Uno Ficticio");
        var propia = await e.OportunidadOkAsync(lector, cliente, "Propia");
        var deOtraSucursal = await e.OportunidadOkAsync(lector, cliente, "De otra sucursal");
        var deOtraEmpresa = await e.OportunidadOkAsync(lector, cliente, "De otra empresa");
        await e.MoverAAsync(deOtraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await e.MoverAAsync(deOtraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        await ModulosApagados.DeshabilitarAsync(e, "crm");

        var lista = await e.ObtenerAsync("/api/v1/crm/oportunidades", lector.Token);
        var ficha = await e.ObtenerAsync(Ruta(propia), lector.Token);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal(HttpStatusCode.OK, ficha.Estado);
        Assert.Contains(propia, lista.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(deOtraSucursal, lista.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(deOtraEmpresa, lista.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Ruta(deOtraSucursal), lector.Token)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Ruta(deOtraEmpresa), lector.Token)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/crm/oportunidades", sinPermisos)).Estado);
        Assert.Equal("core.permiso.denegado", (await e.ObtenerAsync(Ruta(propia), sinPermisos)).Codigo);

        // Con el módulo apagado, nada se escribe y las etapas no se leen.
        var avanzar = await e.PublicarAsync(Ruta(propia, "avanzar"), lector.Token, new { etapaId = et.Propuesta, version = 1 });
        var etapas = await e.ObtenerAsync("/api/v1/crm/etapas", lector.Token);
        Assert.Equal(HttpStatusCode.Forbidden, avanzar.Estado);
        Assert.Equal("core.modulo.deshabilitado", avanzar.Codigo);
        Assert.Equal("core.modulo.deshabilitado", etapas.Codigo);
        Assert.Equal(0, await e.ContarAsync("crm_oportunidad_historial"));
    }
}

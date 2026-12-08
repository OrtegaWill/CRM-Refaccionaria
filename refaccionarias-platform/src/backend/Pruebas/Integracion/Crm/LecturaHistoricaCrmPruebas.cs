using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// Lecturas históricas de CRM con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-260).
/// Las 5 rutas «Sí» responden con su permiso y no sin él, sin mostrar lo ajeno (las interacciones son de la empresa; las tareas y el seguimiento,
/// además de la sucursal); todo lo demás de CRM sigue en 403 <c>core.modulo.deshabilitado</c>. Rutas y códigos con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaCrmPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    /// <summary>La lista aprobada de CRM (DEC-212): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/crm/interacciones",
        "/api/v1/crm/interacciones/{id:guid}",
        "/api/v1/crm/oportunidades",
        "/api/v1/crm/oportunidades/{id:guid}",
        "/api/v1/crm/seguimiento",
        "/api/v1/crm/tareas",
        "/api/v1/crm/tareas/{id:guid}",
    ];

    private sealed record Registros(string Interaccion, string Tarea, string Cotizacion);

    private static async Task<Registros> RegistrarAsync(EscenarioDeSesion e, EscenarioCrm.MundoCrm m, UsuarioCrm quien, string asunto)
    {
        var interaccion = await e.PublicarAsync("/api/v1/crm/interacciones", quien.Token, new { terceroId = m.Cliente, tipo = "llamada", resumen = "Resumen ficticio" });
        Assert.True(interaccion.Estado == HttpStatusCode.Created, interaccion.Texto);
        var tarea = await e.TareaOkAsync(quien, m.Cliente, asunto, 1);
        var (cotizacion, _) = await e.CotizarAsync(m, quien.Token);
        return new Registros(interaccion.Cuerpo.GetProperty("interaccion").GetProperty("id").GetString()!, tarea, cotizacion);
    }

    private static Task MoverAsync(EscenarioDeSesion e, Registros r, Guid empresa, Guid sucursal)
    {
        var destino = $"SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}')";
        return e.EjecutarAsync(
            $"SET foreign_key_checks = 0; UPDATE crm_interaccion {destino} WHERE id = UUID_TO_BIN('{r.Interaccion}'); UPDATE crm_tarea {destino} WHERE id = UUID_TO_BIN('{r.Tarea}'); "
            + $"UPDATE ven_cotizacion {destino} WHERE id = UUID_TO_BIN('{r.Cotizacion}'); SET foreign_key_checks = 1");
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_CRM_apagado_las_cinco_lecturas_responden_con_su_permiso_sin_el_no_y_sin_datos_ajenos()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync(vigenciaDias: 1);
        var lector = await e.UsuarioAsync("lector", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioCrm.CotizacionCrear, EscenarioCrm.CotizacionTodas);
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var propios = await RegistrarAsync(e, m, lector, "Tarea propia");
        var deOtraSucursal = await RegistrarAsync(e, m, lector, "Tarea de otra sucursal");
        var deOtraEmpresa = await RegistrarAsync(e, m, lector, "Tarea de otra empresa");
        await MoverAsync(e, deOtraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await MoverAsync(e, deOtraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        // Apagado de verdad (H4).
        await ModulosApagados.DeshabilitarAsync(e, "crm");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'crm' AND habilitado = 0"));

        var interacciones = $"/api/v1/crm/interacciones?terceroId={m.Cliente}";
        const string Seguimiento = "/api/v1/crm/seguimiento?vista=porVencer";
        foreach (var ruta in new[] { interacciones, $"/api/v1/crm/interacciones/{propios.Interaccion}", "/api/v1/crm/tareas", $"/api/v1/crm/tareas/{propios.Tarea}", Seguimiento })
        {
            var leida = await e.ObtenerAsync(ruta, lector.Token);
            Assert.True(leida.Estado == HttpStatusCode.OK, $"{ruta}: {leida.Numero} {leida.Texto}");

            var negada = await e.ObtenerAsync(ruta, sinPermisos);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }

        foreach (var (lista, propio, ajenos) in new[]
        {
            (interacciones, propios.Interaccion, new[] { deOtraEmpresa.Interaccion }),
            ("/api/v1/crm/tareas", propios.Tarea, new[] { deOtraSucursal.Tarea, deOtraEmpresa.Tarea }),
            ("/api/v1/crm/tareas?alcance=equipo", propios.Tarea, new[] { deOtraSucursal.Tarea, deOtraEmpresa.Tarea }),
            (Seguimiento, propios.Cotizacion, new[] { deOtraSucursal.Cotizacion, deOtraEmpresa.Cotizacion }),
        })
        {
            var texto = (await e.ObtenerAsync(lista, lector.Token)).Texto;
            Assert.True(texto.Contains(propio, StringComparison.Ordinal), $"{lista}: {texto}");
            Assert.All(ajenos, ajeno => Assert.DoesNotContain(ajeno, texto, StringComparison.Ordinal));
        }

        foreach (var ruta in new[]
        {
            $"/api/v1/crm/interacciones/{deOtraEmpresa.Interaccion}", $"/api/v1/crm/tareas/{deOtraSucursal.Tarea}", $"/api/v1/crm/tareas/{deOtraEmpresa.Tarea}",
        })
        {
            var ajena = await e.ObtenerAsync(ruta, lector.Token);
            Assert.True(ajena.Estado == HttpStatusCode.NotFound, $"{ruta}: {ajena.Numero} {ajena.Texto}");
        }

        // Todo lo demás de CRM (escrituras (H1), responsables, pendientes e indicadores (P4), etapas y escrituras de oportunidades (IT-417) y prospectos (IT-425) embudo (IT-435) y segmentos (IT-437)) sigue negado.
        Assert.Equal(27, await ModulosApagados.ExigirRutasNegadasAsync(e, lector.Token, "crm"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_las_rutas_marcadas_de_CRM_son_exactamente_las_siete_aprobadas()
    {
        using var e = await EscenarioAsync();

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/crm/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}

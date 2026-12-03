using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Reportes.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>IT-056 parte 4, correcciones de la revisión: permiso y alcance vigentes al descargar, módulo apagado, topes sin carrera y baja de la persona a media generación (SPEC-REP-001 §6.1 punto 4).</summary>
public sealed partial class ReportesExportacionPruebas
{
    private static string UnoDe(string _, Guid id, string columna) => $"SELECT {columna} FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')";

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_un_archivo_general_o_de_empresa_exige_el_permiso_general_vigente_aunque_conserve_el_propio_y_uno_propio_sigue_siendo_de_su_dueno()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var general = await EscenarioCatalogo.UsuarioAsync(c.E, "rebajada-general", "rep.ventas.consultar", "rep.ventas.consultar_propias");
        var deEmpresa = await EscenarioCatalogo.UsuarioAsync(c.E, "rebajada-empresa", "rep.ventas.consultar", "rep.ventas.consultar_propias");
        var propia = await EscenarioCatalogo.UsuarioAsync(c.E, "solo-propia", "rep.ventas.consultar_propias");

        var idGeneral = await EncolarAsync(c, general, "ventas");
        var idEmpresa = await EncolarAsync(c, deEmpresa, "ventas", extra: "&alcance=empresa");
        var idPropia = await EncolarAsync(c, propia, "ventas");
        while (await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion WHERE estado = 'pendiente'") > 0)
        {
            Assert.True(await ProcesarAsync(c));
        }

        Assert.Equal(0, await c.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM rep_exportacion WHERE id = UUID_TO_BIN('{idGeneral}') AND solo_usuario_id IS NOT NULL"));
        Assert.Equal(1, await c.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM rep_exportacion WHERE id = UUID_TO_BIN('{idPropia}') AND solo_usuario_id IS NOT NULL"));
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, general, idGeneral)).R.Estado);
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, deEmpresa, idEmpresa)).R.Estado);

        // Ahora solo tienen el permiso propio: el archivo general y el de toda la empresa dan 403.
        await c.E.EjecutarAsync(Revocar("rebajada-general", "rep.ventas.consultar"));
        await c.E.EjecutarAsync(Revocar("rebajada-empresa", "rep.ventas.consultar"));
        var g = await DescargarAsync(c, general, idGeneral);
        Assert.Equal(HttpStatusCode.Forbidden, g.R.Estado);
        Assert.Equal("core.permiso.denegado", g.R.Codigo);
        var e = await DescargarAsync(c, deEmpresa, idEmpresa);
        Assert.Equal(HttpStatusCode.Forbidden, e.R.Estado);
        Assert.Equal("core.permiso.denegado", e.R.Codigo);

        // El archivo propio sigue siendo de su dueño mientras conserve el permiso propio, y deja de serlo al perderlo.
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, propia, idPropia)).R.Estado);
        await c.E.EjecutarAsync(Revocar("solo-propia", "rep.ventas.consultar_propias"));
        Assert.Equal(HttpStatusCode.Forbidden, (await DescargarAsync(c, propia, idPropia)).R.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_6_con_el_modulo_apagado_no_se_consulta_ni_se_descarga_ni_se_genera_en_segundo_plano()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var lista = await EncolarAsync(c, c.Margen);
        var pendiente = await EncolarAsync(c, c.Margen, periodo: "desde=2026-06-02&hasta=2026-12-01");
        Assert.True(await ProcesarAsync(c));
        Assert.Equal("lista", await c.E.ConsultarEscalarAsync<string>(UnoDe("", lista, "estado")));

        await c.E.EjecutarAsync(
            $"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'ven', 0, UTC_TIMESTAMP(3)) ON DUPLICATE KEY UPDATE habilitado = 0");
        foreach (var r in new[] { await EstadoAsync(c, c.Margen, lista), (await DescargarAsync(c, c.Margen, lista)).R })
        {
            Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
            Assert.Equal("core.modulo.deshabilitado", r.Codigo);
        }

        // En segundo plano: la pendiente termina fallida con su motivo y sin archivo.
        Assert.True(await ProcesarAsync(c));
        Assert.Equal("fallida", await c.E.ConsultarEscalarAsync<string>(UnoDe("", pendiente, "estado")));
        Assert.Equal("core.modulo.deshabilitado", await c.E.ConsultarEscalarAsync<string>(UnoDe("", pendiente, "error_codigo")));
        Assert.Equal(0, await c.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM rep_exportacion WHERE id = UUID_TO_BIN('{pendiente}') AND archivo_id IS NOT NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_cinco_peticiones_simultaneas_con_filtros_distintos_dejan_como_maximo_tres_en_curso()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var respuestas = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => c.E.ObtenerAsync(Ruta("margenes", $"desde=2026-06-0{i}&hasta=2026-12-01&formato=xlsx"), c.Margen)));
        Assert.Equal(3, respuestas.Count(r => r.Estado == HttpStatusCode.Accepted));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Accepted), r => Assert.True(r.Estado is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity or HttpStatusCode.TooManyRequests, r.Texto));
        Assert.Equal(3, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion WHERE estado IN ('pendiente', 'procesando')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_al_terminar_la_vigesima_primera_caduca_la_mas_vieja_con_el_camino_de_la_caducidad()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var ids = new List<Guid>();
        for (var i = 1; i <= Exportacion.ListasMaximas + 1; i++)
        {
            c.E.Reloj.Avanzar(TimeSpan.FromMinutes(1));
            ids.Add(await EncolarAsync(c, c.Margen, periodo: $"desde=2026-06-{i:00}&hasta=2026-12-01"));
            Assert.True(await ProcesarAsync(c));
        }

        Assert.Equal(20, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion WHERE estado = 'lista'"));
        Assert.Equal("caducada", await c.E.ConsultarEscalarAsync<string>(UnoDe("", ids[0], "estado")));
        Assert.Equal(1, await EnBitacoraAsync(c, "caducar"));
        Assert.Equal(HttpStatusCode.Gone, (await DescargarAsync(c, c.Margen, ids[0])).R.Estado);
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, c.Margen, ids[^1])).R.Estado);
        Assert.Equal(21, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion"));   // la fila se conserva
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_si_la_persona_se_da_de_baja_mientras_se_genera_el_archivo_no_se_guarda_y_queda_fallida()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var id = await EncolarAsync(c, c.Margen);
        var archivosAntes = await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_archivo");
        var trabajo = await c.E.EnOperacionAsync(
            s => new ProcesarExportaciones(
                s.GetServices<IEjecutorDeReporte>(), s.GetRequiredService<RepositorioDeExportaciones>(), s.GetRequiredService<GeneradorDeArchivoDeReporte>(), s.GetRequiredService<IArchivosGenerados>(),
                new UsuariosQueSeDanDeBaja(s.GetRequiredService<IUsuarios>()), s.GetRequiredService<IModulosHabilitados>(), s.GetRequiredService<IAlcanceDeConsulta>(), s.GetRequiredService<IPeriodosDeReporte>(),
                s.GetRequiredService<IParametros>(), s.GetRequiredService<IConexionOperacion>(), s.GetRequiredService<ComandosSql>(), s.GetRequiredService<RegistroDeExportaciones>(), s.GetRequiredService<IReloj>())
                .ProcesarSiguienteAsync(CancellationToken.None));
        Assert.True(trabajo);
        Assert.Equal("fallida", await c.E.ConsultarEscalarAsync<string>(UnoDe("", id, "estado")));
        Assert.Equal("rep.exportacion.usuario_inactivo", await c.E.ConsultarEscalarAsync<string>(UnoDe("", id, "error_codigo")));
        Assert.Equal(archivosAntes, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_archivo"));
    }

    /// <summary>Activa al comprobar al empezar y dada de baja al comprobar de nuevo, antes de guardar el archivo.</summary>
    private sealed class UsuariosQueSeDanDeBaja(IUsuarios real) : IUsuarios
    {
        private int llamadas;

        public async Task<bool> ExisteActivoEnEmpresaAsync(Guid empresaId, Guid usuarioId, CancellationToken cancelacion) =>
            Interlocked.Increment(ref llamadas) == 1 && await real.ExisteActivoEnEmpresaAsync(empresaId, usuarioId, cancelacion);

        public Task<IReadOnlyDictionary<Guid, UsuarioResumen>> ObtenerAsync(IEnumerable<Guid> usuarioIds, CancellationToken cancelacion) => real.ObtenerAsync(usuarioIds, cancelacion);
    }
}

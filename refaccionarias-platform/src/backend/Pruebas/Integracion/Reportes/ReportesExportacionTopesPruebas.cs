using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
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

    private static readonly string[] PermisoDeVentas = ["rep.ventas.consultar"];

    /// <summary>Una sucursal más de la empresa (datos inventados).</summary>
    private static async Task<Guid> NuevaSucursalAsync(ConjuntoDeMargenes c, string codigo)
    {
        var id = Guid.NewGuid();
        await c.E.EjecutarAsync($"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{codigo}', 'Sucursal {codigo}', UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task AsignarAsync(ConjuntoDeMargenes c, Guid usuario, Guid rol, Guid sucursal)
    {
        var r = await c.E.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario, rol, TipoDeAlcance.Sucursal, sucursal, SolicitanteDePrueba.Con(PermisoDeVentas), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
    }

    private static Task QuitarAsync(ConjuntoDeMargenes c, Guid usuario, Guid sucursal) =>
        c.E.EjecutarAsync($"DELETE FROM core_asignacion_rol WHERE usuario_id = UUID_TO_BIN('{usuario}') AND alcance_id = UUID_TO_BIN('{sucursal}')");

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_un_archivo_de_empresa_se_descarga_solo_con_el_permiso_general_en_todas_las_sucursales_con_que_se_genero()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var (usuario, rol) = await c.E.CrearUsuarioConRolAsync("tres-sucursales", PermisoDeVentas, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var tercera = await NuevaSucursalAsync(c, "S9");
        await AsignarAsync(c, usuario.Id, rol.Id, EscenarioDeSesion.OtraSucursalId);
        await AsignarAsync(c, usuario.Id, rol.Id, tercera);
        var token = await c.E.TokenDeAsync("tres-sucursales");

        var id = await EncolarAsync(c, token, "ventas", extra: "&alcance=empresa");
        Assert.True(await ProcesarAsync(c));
        Assert.Equal("lista", await c.E.ConsultarEscalarAsync<string>(UnoDe("", id, "estado")));
        Assert.Equal(3, await c.E.ConsultarEscalarAsync<long>(UnoDe("", id, "JSON_LENGTH(sucursales_generadas)")));
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, token, id)).R.Estado);

        // Ahora solo conserva dos: baja datos de tres, se niega.
        await QuitarAsync(c, usuario.Id, tercera);
        var negada = await DescargarAsync(c, token, id);
        Assert.Equal(HttpStatusCode.Forbidden, negada.R.Estado);
        Assert.Equal("rep.alcance.no_permitido", negada.R.Codigo);

        // Se le devuelve: descarga. Con una sucursal más que entonces, también.
        await AsignarAsync(c, usuario.Id, rol.Id, tercera);
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, token, id)).R.Estado);
        await AsignarAsync(c, usuario.Id, rol.Id, await NuevaSucursalAsync(c, "S8"));
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(c, token, id)).R.Estado);

        // Un archivo de empresa sin lista guardada se niega.
        await c.E.EjecutarAsync($"UPDATE rep_exportacion SET sucursales_generadas = NULL WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal("rep.alcance.no_permitido", (await DescargarAsync(c, token, id)).R.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_si_pierde_el_permiso_o_las_sucursales_entre_pedir_y_generar_queda_fallida_sin_archivo()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var (de, _) = await c.E.CrearUsuarioConRolAsync("pierde-empresa", PermisoDeVentas, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var (deSucursal, _) = await c.E.CrearUsuarioConRolAsync("pierde-sucursal", PermisoDeVentas, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var tEmpresa = await c.E.TokenDeAsync("pierde-empresa");
        var tSucursal = await c.E.TokenDeAsync("pierde-sucursal");
        var idEmpresa = await EncolarAsync(c, tEmpresa, "ventas", extra: "&alcance=empresa");
        var idSucursal = await EncolarAsync(c, tSucursal, "ventas");
        await QuitarAsync(c, de.Id, EscenarioDeSesion.SucursalId);
        await QuitarAsync(c, deSucursal.Id, EscenarioDeSesion.SucursalId);
        Assert.True(await ProcesarAsync(c));
        Assert.True(await ProcesarAsync(c));
        foreach (var id in new[] { idEmpresa, idSucursal })
        {
            Assert.Equal("fallida", await c.E.ConsultarEscalarAsync<string>(UnoDe("", id, "estado")));
            Assert.Equal("rep.exportacion.permiso_perdido", await c.E.ConsultarEscalarAsync<string>(UnoDe("", id, "error_codigo")));
            Assert.Equal(0, await c.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}') AND archivo_id IS NOT NULL"));
        }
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
    public async Task AC_IT056_8_RP_1_si_falla_la_depuracion_de_las_que_sobran_la_recien_terminada_sigue_lista_y_se_descarga()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var ids = new List<Guid>();
        for (var i = 1; i <= Exportacion.ListasMaximas; i++)
        {
            c.E.Reloj.Avanzar(TimeSpan.FromMinutes(1));
            ids.Add(await EncolarAsync(c, c.Margen, periodo: $"desde=2026-06-{i:00}&hasta=2026-12-01"));
            Assert.True(await ProcesarAsync(c));
        }

        c.E.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var ultima = await EncolarAsync(c, c.Margen, periodo: "desde=2026-06-25&hasta=2026-12-01");
        var falla = await Assert.ThrowsAsync<IOException>(() => c.E.EnOperacionAsync(
            s => new ProcesarExportaciones(
                s.GetServices<IEjecutorDeReporte>(), s.GetRequiredService<RepositorioDeExportaciones>(), s.GetRequiredService<GeneradorDeArchivoDeReporte>(),
                new ArchivosQueFallanAlBorrarUnaVez(s.GetRequiredService<IArchivosGenerados>()),
                s.GetRequiredService<IUsuarios>(), s.GetRequiredService<IModulosHabilitados>(), s.GetRequiredService<IAlcanceDeConsulta>(), s.GetRequiredService<IPeriodosDeReporte>(),
                s.GetRequiredService<IParametros>(), s.GetRequiredService<IConexionOperacion>(), s.GetRequiredService<ComandosSql>(), s.GetRequiredService<RegistroDeExportaciones>(), s.GetRequiredService<IReloj>())
                .ProcesarSiguienteAsync(CancellationToken.None)));
        Assert.Equal("falla ficticia al depurar", falla.Message);

        Assert.Equal("lista", await c.E.ConsultarEscalarAsync<string>(UnoDe("", ultima, "estado")));
        var descarga = await DescargarAsync(c, c.Margen, ultima);
        Assert.Equal(HttpStatusCode.OK, descarga.R.Estado);
        Assert.NotEmpty(descarga.Bytes);

        // La siguiente que termina vuelve a depurar todo lo que sobra.
        c.E.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        _ = await EncolarAsync(c, c.Margen, periodo: "desde=2026-06-26&hasta=2026-12-01");
        Assert.True(await ProcesarAsync(c));
        Assert.Equal(20, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM rep_exportacion WHERE estado = 'lista'"));
        Assert.Equal("caducada", await c.E.ConsultarEscalarAsync<string>(UnoDe("", ids[0], "estado")));
        Assert.Equal("caducada", await c.E.ConsultarEscalarAsync<string>(UnoDe("", ids[1], "estado")));
    }

    /// <summary>El primer borrado de contenido falla (disco ficticio); los siguientes pasan al almacén de verdad.</summary>
    private sealed class ArchivosQueFallanAlBorrarUnaVez(IArchivosGenerados real) : IArchivosGenerados
    {
        private bool fallo;

        public Task<Guid> GuardarAsync(Guid empresaId, Guid sucursalId, Guid usuarioId, Stream contenido, string nombre, string tipo, CancellationToken cancelacion) =>
            real.GuardarAsync(empresaId, sucursalId, usuarioId, contenido, nombre, tipo, cancelacion);

        public Task<Stream?> AbrirAsync(Guid empresaId, Guid archivoId, CancellationToken cancelacion) => real.AbrirAsync(empresaId, archivoId, cancelacion);

        public Task BorrarContenidoAsync(Guid empresaId, Guid archivoId, CancellationToken cancelacion)
        {
            if (fallo)
            {
                return real.BorrarContenidoAsync(empresaId, archivoId, cancelacion);
            }

            fallo = true;
            return Task.FromException(new IOException("falla ficticia al depurar"));
        }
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

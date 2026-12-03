using System.Net;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Rutas de roles y del catálogo de permisos con <c>core.rol.administrar</c> (SPEC-CORE-001 §5 y §7; criterios 2, 4, 5 y 13 de
/// IT-011): roles de empresa, roles semilla que se copian y no se editan, y límites por permiso. Los datos son ficticios.
/// </summary>
public sealed class AdministracionDeRolesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Roles = "/api/v1/core/roles";

    /// <summary>Lo que trae el rol semilla: los tres de CORE, el de SYN (IT-018) y los cinco de CORE-002 (IT-021), ordenados.</summary>
    private static readonly string[] PermisosDelSemilla =
        [.. new[] { PermisosDeCore.RolAdministrar, PermisosDeCore.SucursalAdministrar, PermisosDeCore.UsuarioAdministrar, Plataforma.Sincronizacion.Contratos.PermisosDeSincronizacion.DispositivoAdministrar }
            .Concat(Transversales.EscenarioTransversal.PermisosDeCore002).Order(StringComparer.Ordinal)];

    private async Task<(EscenarioDeSesion Escenario, string Token)> NuevoAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.SembrarPermisoDePruebaAsync("prueba.descuento.manual", admiteLimite: true);
        await e.SembrarPermisoDePruebaAsync("prueba.cosa.leer");
        var (_, _, token) = await e.AdministradorConSesionAsync(
            "admin", null, ["prueba.descuento.manual", "prueba.cosa.leer", Plataforma.Sincronizacion.Contratos.PermisosDeSincronizacion.DispositivoAdministrar, .. Transversales.EscenarioTransversal.PermisosDeCore002]);
        return (e, token);
    }

    private static Guid Semilla(EscenarioDeSesion e) => Guid.Parse(e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_rol WHERE es_semilla = 1 AND nombre = 'Administrador de empresa'").GetAwaiter().GetResult());

    private static object[] Permisos(params (string Permiso, decimal? Limite)[] p) => [.. p.Select(x => (object)new { permiso = x.Permiso, limite = x.Limite })];

    [Fact]
    public async Task FR_CORE_008_el_catalogo_de_permisos_lista_los_de_core_con_modulo_y_descripcion()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.ObtenerAsync("/api/v1/core/permisos", token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var codigos = r.Cuerpo.EnumerateArray().Select(p => p.GetProperty("codigo").GetString()).ToList();
        Assert.Contains("core.sucursal.administrar", codigos);
        Assert.Contains("core.usuario.administrar", codigos);
        Assert.Contains("core.rol.administrar", codigos);
        Assert.Equal(["admiteLimite", "codigo", "descripcion", "modulo"], r.Cuerpo[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(codigos.Order(StringComparer.Ordinal), codigos);
    }

    [Fact]
    public async Task FR_CORE_007_los_roles_visibles_son_los_de_la_empresa_y_los_semilla_y_el_semilla_se_ve_con_sus_permisos()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        await e.PublicarAsync(Roles, token, new { nombre = "Aparte", permisos = Permisos() });

        var lista = await e.ObtenerAsync(Roles, token);
        var semilla = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(r => r.GetProperty("esSemilla").GetBoolean() && r.GetProperty("nombre").GetString() == "Administrador de empresa");
        var detalle = await e.ObtenerAsync($"{Roles}/{semilla.GetProperty("id").GetGuid()}", token);

        Assert.Equal("Administrador de empresa", semilla.GetProperty("nombre").GetString());
        Assert.Equal(JsonValueKindNulo, semilla.GetProperty("empresaId").ValueKind);
        Assert.Equal(
            // Desde IT-018 el rol semilla también trae el permiso de administrar PCs (hueco 5 de SC-010), y desde IT-021 los cinco de CORE-002.
            new[] { PermisosDeCore.RolAdministrar, PermisosDeCore.SucursalAdministrar, PermisosDeCore.UsuarioAdministrar, Plataforma.Sincronizacion.Contratos.PermisosDeSincronizacion.DispositivoAdministrar }
                .Concat(Transversales.EscenarioTransversal.PermisosDeCore002).Order(StringComparer.Ordinal),
            detalle.Cuerpo.GetProperty("permisos").EnumerateArray().Select(p => p.GetProperty("permiso").GetString()).Order(StringComparer.Ordinal));
        Assert.All(detalle.Cuerpo.GetProperty("permisos").EnumerateArray(), p => Assert.Equal(JsonValueKindNulo, p.GetProperty("limite").ValueKind));
        Assert.Contains(lista.Cuerpo.GetProperty("datos").EnumerateArray(), r => r.GetProperty("nombre").GetString() == "Aparte");
    }

    private const System.Text.Json.JsonValueKind JsonValueKindNulo = System.Text.Json.JsonValueKind.Null;

    [Fact]
    public async Task FR_CORE_007_crear_un_rol_con_permisos_y_limite_lo_guarda_en_la_empresa_de_la_sesion()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.PublicarAsync(Roles, token, new
        {
            nombre = " Vendedor Ficticio ",
            empresaId = EscenarioDeSesion.OtraEmpresaId,
            esSemilla = true,
            permisos = Permisos(("prueba.descuento.manual", 7.5m), ("prueba.cosa.leer", null)),
        });

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(EscenarioDeSesion.EmpresaId, r.Cuerpo.GetProperty("empresaId").GetGuid());
        Assert.False(r.Cuerpo.GetProperty("esSemilla").GetBoolean());
        Assert.Equal("Vendedor Ficticio", r.Cuerpo.GetProperty("nombre").GetString());
        var id = r.Cuerpo.GetProperty("id").GetGuid();
        Assert.Equal(2, await e.ContarAsync("core_rol_permiso", $"rol_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(7.5m, await e.ConsultarEscalarAsync<decimal>($"SELECT limite FROM core_rol_permiso rp JOIN core_permiso p ON p.id = rp.permiso_id WHERE rp.rol_id = UUID_TO_BIN('{id}') AND p.codigo = 'prueba.descuento.manual'"));
        var detalle = await e.ObtenerAsync($"{Roles}/{id}", token);
        Assert.Equal(7.5m, detalle.Cuerpo.GetProperty("permisos").EnumerateArray().Single(p => p.GetProperty("permiso").GetString() == "prueba.descuento.manual").GetProperty("limite").GetDecimal());
    }

    [Fact]
    public async Task FR_CORE_008_un_permiso_que_no_existe_repetido_o_un_limite_que_no_admite_se_rechazan_con_422_y_su_detalle()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var inexistente = await e.PublicarAsync(Roles, token, new { nombre = "A", permisos = Permisos(("prueba.nada.hacer", null)) });
        var repetido = await e.PublicarAsync(Roles, token, new { nombre = "B", permisos = Permisos(("prueba.cosa.leer", null), ("prueba.cosa.leer", null)) });
        var limiteNoAdmitido = await e.PublicarAsync(Roles, token, new { nombre = "C", permisos = Permisos(("prueba.cosa.leer", 5m)) });
        var negativo = await e.PublicarAsync(Roles, token, new { nombre = "D", permisos = Permisos(("prueba.descuento.manual", -1m)) });
        var todoMal = await e.PublicarAsync(Roles, token, new { nombre = " ", permisos = Permisos(("prueba.nada.hacer", null)) });

        Assert.All(new[] { inexistente, repetido, limiteNoAdmitido, negativo, todoMal }, r =>
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.datos_invalidos", r.Codigo);
        });
        Assert.Contains("prueba.nada.hacer", inexistente.Texto, StringComparison.Ordinal);
        Assert.Equal(["nombre", "permisos"], todoMal.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d => d.GetProperty("campo").GetString()).Order(StringComparer.Ordinal));
        Assert.Equal(0, await e.ContarAsync("core_rol", "es_semilla = 0 AND nombre IN ('A', 'B', 'C', 'D')"));
    }

    [Fact]
    public async Task FR_CORE_007_el_nombre_del_rol_es_unico_en_la_empresa()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        await e.PublicarAsync(Roles, token, new { nombre = "Único" });

        var repetido = await e.PublicarAsync(Roles, token, new { nombre = "ÚNICO" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetido.Estado);
        Assert.Equal("core.rol.nombre_repetido", repetido.Codigo);
    }

    [Fact]
    public async Task FR_CORE_007_editar_un_rol_reemplaza_su_nombre_y_su_conjunto_de_permisos_y_sube_la_version()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var creado = (await e.PublicarAsync(Roles, token, new { nombre = "Original", permisos = Permisos(("prueba.cosa.leer", null)) })).Cuerpo;
        var id = creado.GetProperty("id").GetGuid();

        var r = await e.ReemplazarAsync($"{Roles}/{id}", token, new { version = 1, nombre = "Nuevo", permisos = Permisos(("prueba.descuento.manual", 3m)) });

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(2, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("Nuevo", r.Cuerpo.GetProperty("nombre").GetString());
        var permisos = r.Cuerpo.GetProperty("permisos").EnumerateArray().ToList();
        Assert.Equal("prueba.descuento.manual", Assert.Single(permisos).GetProperty("permiso").GetString());
        Assert.Equal(1, await e.ContarAsync("core_rol_permiso", $"rol_id = UUID_TO_BIN('{id}')"));
    }

    [Fact]
    public async Task FR_CORE_007_editar_con_una_version_vieja_responde_409_y_no_cambia_nada()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var id = (await e.PublicarAsync(Roles, token, new { nombre = "Original", permisos = Permisos(("prueba.cosa.leer", null)) })).Cuerpo.GetProperty("id").GetGuid();
        await e.ReemplazarAsync($"{Roles}/{id}", token, new { version = 1, nombre = "Segundo", permisos = Permisos(("prueba.cosa.leer", null)) });

        var vieja = await e.ReemplazarAsync($"{Roles}/{id}", token, new { version = 1, nombre = "Tercero", permisos = Permisos() });

        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal("Segundo", await e.ConsultarEscalarAsync<string>($"SELECT nombre FROM core_rol WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("core_rol_permiso", $"rol_id = UUID_TO_BIN('{id}')"));
    }

    [Fact]
    public async Task SPEC_CORE_001_7_un_rol_semilla_no_se_edita_responde_409_y_queda_intacto()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var semilla = Semilla(e);
        var antes = await e.VolcarAsync("core_rol") + await e.VolcarAsync("core_rol_permiso");

        var r = await e.ReemplazarAsync($"{Roles}/{semilla}", token, new { version = 1, nombre = "Cambiado", permisos = Permisos() });

        Assert.Equal(HttpStatusCode.Conflict, r.Estado);
        Assert.Equal("conflicto", r.Tipo);
        Assert.Equal("core.rol.semilla_no_editable", r.Codigo);
        Assert.Equal(antes, await e.VolcarAsync("core_rol") + await e.VolcarAsync("core_rol_permiso"));
    }

    [Fact]
    public async Task SPEC_CORE_001_7_copiar_un_rol_semilla_crea_un_rol_de_la_empresa_con_los_mismos_permisos_y_el_original_no_cambia()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var semilla = Semilla(e);
        var versionAntes = await e.ConsultarEscalarAsync<int>($"SELECT version FROM core_rol WHERE id = UUID_TO_BIN('{semilla}')");

        var copia = await e.PublicarAsync($"{Roles}/{semilla}/copiar", token, new { nombre = "Administrador propio" });

        Assert.Equal(HttpStatusCode.Created, copia.Estado);
        var id = copia.Cuerpo.GetProperty("id").GetGuid();
        Assert.NotEqual(semilla, id);
        Assert.Equal(EscenarioDeSesion.EmpresaId, copia.Cuerpo.GetProperty("empresaId").GetGuid());
        Assert.False(copia.Cuerpo.GetProperty("esSemilla").GetBoolean());
        Assert.Equal(
            PermisosDelSemilla,
            copia.Cuerpo.GetProperty("permisos").EnumerateArray().Select(p => p.GetProperty("permiso").GetString()).Order(StringComparer.Ordinal));
        Assert.Equal(versionAntes, await e.ConsultarEscalarAsync<int>($"SELECT version FROM core_rol WHERE id = UUID_TO_BIN('{semilla}')"));
        Assert.Equal(PermisosDelSemilla.Length, await e.ContarAsync("core_rol_permiso", $"rol_id = UUID_TO_BIN('{semilla}')"));

        // La copia sí se edita; la semilla sigue igual.
        var edicion = await e.ReemplazarAsync($"{Roles}/{id}", token, new { version = 1, nombre = "Administrador propio", permisos = Permisos(("prueba.cosa.leer", null)) });
        Assert.Equal(HttpStatusCode.OK, edicion.Estado);
        Assert.Equal(PermisosDelSemilla.Length, await e.ContarAsync("core_rol_permiso", $"rol_id = UUID_TO_BIN('{semilla}')"));
    }

    [Fact]
    public async Task SPEC_CORE_001_7_copiar_con_un_nombre_repetido_o_vacio_responde_422_y_un_rol_de_otra_empresa_404()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var semilla = Semilla(e);
        await e.PublicarAsync($"{Roles}/{semilla}/copiar", token, new { nombre = "Copia" });
        var (_, rolDeB) = await e.CrearAdministradorAsync("admin-b", EscenarioDeSesion.OtraEmpresaId);

        var repetido = await e.PublicarAsync($"{Roles}/{semilla}/copiar", token, new { nombre = "copia" });
        var vacio = await e.PublicarAsync($"{Roles}/{semilla}/copiar", token, new { nombre = " " });
        var ajeno = await e.PublicarAsync($"{Roles}/{rolDeB.Id}/copiar", token, new { nombre = "Robado" });

        Assert.Equal("core.rol.nombre_repetido", repetido.Codigo);
        Assert.Equal("core.datos_invalidos", vacio.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.Estado);
        Assert.Equal(0, await e.ContarAsync("core_rol", "nombre = 'Robado'"));
    }

    [Fact]
    public async Task US_CORE_004_un_usuario_con_una_copia_del_administrador_semilla_obtiene_sus_permisos_de_punta_a_punta()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var semilla = Semilla(e);
        var copia = (await e.PublicarAsync($"{Roles}/{semilla}/copiar", token, new { nombre = "Administrador propio" })).Cuerpo.GetProperty("id").GetGuid();
        var alta = (await e.PublicarAsync("/api/v1/core/usuarios", token, new { nombreAcceso = "nuevo.admin", nombre = "Nueva Persona" })).Cuerpo;
        var usuario = alta.GetProperty("id").GetGuid();
        var asignacion = await e.PublicarAsync($"/api/v1/core/usuarios/{usuario}/asignaciones", token, new { rolId = copia, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId });
        Assert.Equal(HttpStatusCode.Created, asignacion.Estado);

        var inicio = await e.IniciarCorrectamenteAsync("nuevo.admin", alta.GetProperty("contrasenaTemporal").GetString()!);
        var permisos = await e.ObtenerAsync("/api/v1/core/sesiones/permisos", inicio.Tokens.TokenAcceso);

        Assert.True(inicio.DebeCambiarContrasena);
        Assert.Equal(
            PermisosDelSemilla,
            permisos.Cuerpo.GetProperty("permisos").EnumerateArray().Select(p => p.GetProperty("permiso").GetString()));
    }

    [Fact]
    public async Task FR_CORE_007_un_rol_no_se_borra_porque_la_ruta_no_existe()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.EliminarAsync($"{Roles}/{Semilla(e)}", token);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, r.Estado);
    }
}

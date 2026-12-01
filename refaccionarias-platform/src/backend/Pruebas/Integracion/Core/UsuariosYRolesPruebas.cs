using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Casos de uso de usuario, rol y asignación contra MySQL 8.4 real y los guiones reales de <c>core/0002</c> (SPEC-CORE-001
/// paso 3; IT-005, tarea T2). Los datos son ficticios.
/// </summary>
public sealed class UsuariosYRolesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Organizacion = EscenarioDeSesion.OrganizacionId;

    private Task<EscenarioDeSesion> NuevoEscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Task<Resultado<UsuarioDto>> CrearAsync(EscenarioDeSesion e, string? acceso, string? nombre = "Persona Ficticia", string? contrasena = EscenarioDeSesion.Contrasena, Guid? organizacion = null, Guid? empresa = null) =>
        e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>()
            .EjecutarAsync(organizacion ?? Organizacion, empresa ?? EscenarioDeSesion.EmpresaId, acceso, nombre, contrasena, OrigenDelCambio.Anonimo, CancellationToken.None));

    private static Task<Resultado<RolDetalleDto>> CrearRolAsync(EscenarioDeSesion e, string? nombre, Guid? empresa = null) =>
        e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>()
            .EjecutarAsync(Organizacion, empresa ?? EscenarioDeSesion.EmpresaId, new DatosDeRol(nombre, null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None));

    private static Task<Resultado<AsignacionRolDto>> AsignarAsync(
        EscenarioDeSesion e, Guid usuario, Guid rol, TipoDeAlcance tipo, Guid alcance, Guid? organizacion = null, Guid? empresaDeLaSesion = null) =>
        e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>()
            .EjecutarAsync(organizacion ?? Organizacion, empresaDeLaSesion ?? EscenarioDeSesion.EmpresaId, usuario, rol, tipo, alcance, SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None));

    // ---- crear usuario ----

    [Fact]
    public async Task FR_CORE_004_crear_un_usuario_lo_guarda_activo_con_la_contrasena_derivada_y_obligado_a_cambiarla()
    {
        using var e = await NuevoEscenarioAsync();

        var resultado = await CrearAsync(e, "  ana.ficticia  ", "Ana Ficticia");

        Assert.True(resultado.EsCorrecto);
        var usuario = resultado.Valor;
        Assert.Equal("ana.ficticia", usuario.NombreAcceso);
        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);
        Assert.True(usuario.DebeCambiarContrasena);
        Assert.Equal(Organizacion, usuario.OrganizacionId);
        Assert.Equal(1, usuario.Version);
        Assert.Equal(usuario.Id.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario"));
        Assert.Equal(16, await e.ConsultarEscalarAsync<int>("SELECT LENGTH(id) FROM core_usuario"));
        Assert.Equal("activo", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<int>("SELECT intentos_fallidos FROM core_usuario"));
        Assert.True(DerivacionDeContrasena.Verificar(EscenarioDeSesion.Contrasena, await e.ConsultarEscalarAsync<string>("SELECT resumen_contrasena FROM core_usuario")));
    }

    [Fact]
    public async Task FR_CORE_004_la_respuesta_de_crear_un_usuario_no_lleva_la_contrasena_ni_su_resumen()
    {
        using var e = await NuevoEscenarioAsync();

        var usuario = (await CrearAsync(e, "ana")).Valor;
        var texto = System.Text.Json.JsonSerializer.Serialize(usuario);

        Assert.DoesNotContain(EscenarioDeSesion.Contrasena, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("PBKDF2", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("resumen", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(typeof(UsuarioDto).GetProperties(), p => p.Name.Contains("Contrasena", StringComparison.Ordinal) && p.Name != "DebeCambiarContrasena");
    }

    [Theory]
    [InlineData("ana")]
    [InlineData("ANA")]
    [InlineData("Ana")]
    public async Task P7_el_nombre_de_acceso_es_unico_en_la_organizacion_sin_distinguir_mayusculas(string repetido)
    {
        using var e = await NuevoEscenarioAsync();
        await CrearAsync(e, "ana");

        var resultado = await CrearAsync(e, repetido);

        Assert.Equal(ErroresCore.CodigoNombreAccesoRepetido, resultado.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_usuario"));
    }

    [Fact]
    public async Task P7_el_mismo_nombre_de_acceso_si_puede_estar_en_otra_organizacion()
    {
        using var e = await NuevoEscenarioAsync();
        var otra = (await e.EnOperacionAsync(s => s.GetRequiredService<RegistrarOrganizacion>().EjecutarAsync("Otra Organización", OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        await CrearAsync(e, "ana");

        var resultado = await CrearAsync(e, "ana", organizacion: otra.Id);

        Assert.True(resultado.EsCorrecto);
        Assert.Equal(2, await e.ContarAsync("core_usuario"));
    }

    [Fact]
    public async Task P7_la_base_distingue_acentos_en_el_nombre_de_acceso_y_no_mayusculas()
    {
        using var e = await NuevoEscenarioAsync();
        await CrearAsync(e, "jose");

        Assert.True((await CrearAsync(e, "josé")).EsCorrecto);
        Assert.Equal(ErroresCore.CodigoNombreAccesoRepetido, (await CrearAsync(e, "JOSE")).Error!.Codigo);
    }

    [Fact]
    public async Task FR_CORE_005_P7_una_contrasena_corta_se_rechaza_sin_guardar_nada_y_se_reportan_todos_los_errores()
    {
        using var e = await NuevoEscenarioAsync();

        var resultado = await CrearAsync(e, " ", " ", "corta");

        Assert.Equal(ErroresCore.CodigoDatosInvalidos, resultado.Error!.Codigo);
        Assert.Equal(["nombreAcceso", "nombre"], resultado.Error.Detalle.Select(d => d.Campo));
        Assert.Equal(0, await e.ContarAsync("core_usuario"));

        var corta = await CrearAsync(e, "ana", "Ana", "corta");

        Assert.Equal(ErroresCore.CodigoContrasenaNoCumplePolitica, corta.Error!.Codigo);
        Assert.Equal(["contrasena"], corta.Error.Detalle.Select(d => d.Campo));
        Assert.Equal(0, await e.ContarAsync("core_usuario"));
    }

    [Fact]
    public async Task FR_CORE_005_el_minimo_de_la_contrasena_sale_de_la_configuracion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:LongitudMinimaContrasena"] = "16" });

        var corta = (await CrearAsync(e, "ana", contrasena: "contrasena-1234")).Error!;
        Assert.Equal(ErroresCore.CodigoContrasenaNoCumplePolitica, corta.Codigo);
        Assert.Equal(["contrasena"], corta.Detalle.Select(d => d.Campo));
        Assert.True((await CrearAsync(e, "ana", contrasena: "contrasena-12345")).EsCorrecto);
    }

    [Fact]
    public async Task BR_CORE_001_crear_un_usuario_en_una_organizacion_que_no_existe_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();

        var resultado = await CrearAsync(e, "ana", organizacion: Guid.NewGuid());

        Assert.Equal(ErroresCore.CodigoNoExiste, resultado.Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_usuario"));
    }

    // ---- estados ----

    [Fact]
    public async Task FR_CORE_004_bloquear_desbloquear_y_desactivar_cambian_el_estado_y_la_version()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = (await CrearAsync(e, "ana")).Valor;
        var admin = new OrigenDelCambio(usuario.Id, null);

        var bloqueado = await e.EnOperacionAsync(s => s.GetRequiredService<BloquearUsuario>().EjecutarAsync(Organizacion, EscenarioDeSesion.EmpresaId, usuario.Id, admin, CancellationToken.None));
        Assert.Equal(EstadoDeUsuario.Bloqueado, bloqueado.Valor.Estado);
        Assert.Equal(2, bloqueado.Valor.Version);
        Assert.Equal(ErroresCore.CodigoTransicionDeUsuarioInvalida, (await e.EnOperacionAsync(s => s.GetRequiredService<BloquearUsuario>().EjecutarAsync(Organizacion, EscenarioDeSesion.EmpresaId, usuario.Id, admin, CancellationToken.None))).Error!.Codigo);

        var desbloqueado = await e.EnOperacionAsync(s => s.GetRequiredService<DesbloquearUsuario>().EjecutarAsync(Organizacion, EscenarioDeSesion.EmpresaId, usuario.Id, admin, CancellationToken.None));
        Assert.Equal(EstadoDeUsuario.Activo, desbloqueado.Valor.Estado);

        var desactivado = await e.EnOperacionAsync(s => s.GetRequiredService<DesactivarUsuario>().EjecutarAsync(Organizacion, EscenarioDeSesion.EmpresaId, usuario.Id, admin, CancellationToken.None));
        Assert.Equal(EstadoDeUsuario.Desactivado, desactivado.Valor.Estado);
        Assert.Equal("desactivado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario"));
        Assert.Equal(usuario.Id.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(actualizado_por) FROM core_usuario"));
        Assert.Equal(4, await e.ConsultarEscalarAsync<int>("SELECT version FROM core_usuario"));
        Assert.False((await e.EnOperacionAsync(s => s.GetRequiredService<DesbloquearUsuario>().EjecutarAsync(Organizacion, EscenarioDeSesion.EmpresaId, usuario.Id, admin, CancellationToken.None))).EsCorrecto);
    }

    [Fact]
    public async Task BR_CORE_001_cambiar_el_estado_de_un_usuario_de_otra_organizacion_se_trata_como_inexistente()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = (await CrearAsync(e, "ana")).Valor;

        var resultado = await e.EnOperacionAsync(s => s.GetRequiredService<BloquearUsuario>().EjecutarAsync(Guid.NewGuid(), EscenarioDeSesion.EmpresaId, usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None));

        Assert.Equal(ErroresCore.CodigoNoExiste, resultado.Error!.Codigo);
        Assert.Equal("activo", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario"));
    }

    // ---- roles ----

    [Fact]
    public async Task FR_CORE_007_crear_un_rol_lo_guarda_en_su_empresa_y_su_nombre_es_unico_en_ella()
    {
        using var e = await NuevoEscenarioAsync();

        var rol = await CrearRolAsync(e, "  Administrador  ");
        var repetido = await CrearRolAsync(e, "ADMINISTRADOR");
        var enOtraEmpresa = await CrearRolAsync(e, "Administrador", EscenarioDeSesion.OtraEmpresaId);

        Assert.True(rol.EsCorrecto);
        Assert.Equal("Administrador", rol.Valor.Nombre);
        Assert.False(rol.Valor.EsSemilla);
        Assert.Equal(ErroresCore.CodigoNombreDeRolRepetido, repetido.Error!.Codigo);
        Assert.True(enOtraEmpresa.EsCorrecto);
        Assert.Equal(2, await e.ContarAsync("core_rol", "es_semilla = 0"));
    }

    [Fact]
    public async Task BR_CORE_001_crear_un_rol_en_una_empresa_de_otra_organizacion_o_con_nombre_vacio_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();

        Assert.Equal(ErroresCore.CodigoNoExiste, (await CrearRolAsync(e, "Rol", Guid.NewGuid())).Error!.Codigo);
        Assert.Equal(ErroresCore.CodigoDatosInvalidos, (await CrearRolAsync(e, " ")).Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_rol", "es_semilla = 0"));
    }

    // ---- asignaciones ----

    [Theory]
    [InlineData(TipoDeAlcance.Empresa, "empresa")]
    [InlineData(TipoDeAlcance.Sucursal, "sucursal")]
    public async Task FR_CORE_004_asignar_un_rol_con_alcance_de_empresa_o_sucursal_lo_guarda(TipoDeAlcance tipo, string nombre)
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = (await CrearAsync(e, "ana")).Valor;
        var rol = (await CrearRolAsync(e, "Rol")).Valor;
        var alcance = tipo switch
        {
            TipoDeAlcance.Organizacion => Organizacion,
            TipoDeAlcance.Empresa => EscenarioDeSesion.EmpresaId,
            _ => EscenarioDeSesion.OtraSucursalId,
        };

        var resultado = await AsignarAsync(e, usuario.Id, rol.Id, tipo, alcance);

        Assert.True(resultado.EsCorrecto);
        Assert.Equal(1, await e.ContarAsync("core_asignacion_rol", $"tipo_alcance = '{nombre}' AND alcance_id = UUID_TO_BIN('{alcance}') AND usuario_id = UUID_TO_BIN('{usuario.Id}')"));
    }

    [Fact]
    public async Task FR_CORE_004_la_misma_asignacion_no_se_repite_pero_el_mismo_rol_puede_tener_otro_alcance()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = (await CrearAsync(e, "ana")).Valor;
        var rol = (await CrearRolAsync(e, "Rol")).Valor;
        await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);

        var repetida = await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var otraSucursal = await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId);

        Assert.Equal(ErroresCore.CodigoAsignacionRepetida, repetida.Error!.Codigo);
        Assert.True(otraSucursal.EsCorrecto);
        Assert.Equal(2, await e.ContarAsync("core_asignacion_rol"));
    }

    [Fact]
    public async Task BR_CORE_001_asignar_con_un_alcance_usuario_o_rol_de_otra_organizacion_se_trata_como_inexistente()
    {
        using var e = await NuevoEscenarioAsync();
        var otra = (await e.EnOperacionAsync(s => s.GetRequiredService<RegistrarOrganizacion>().EjecutarAsync("Otra Organización", OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var otraEmpresa = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearEmpresa>().EjecutarAsync(
            otra.Id, new DatosDeEmpresa("Empresa Ajena", "AJENA1", "USD", "UTC", true), OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var otraSucursal = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearSucursal>().EjecutarAsync(otra.Id, otraEmpresa.Id, "AJ", "Sucursal Ajena", OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var usuario = (await CrearAsync(e, "ana")).Valor;
        var usuarioAjeno = (await CrearAsync(e, "ana", organizacion: otra.Id)).Valor;
        var rol = (await CrearRolAsync(e, "Rol")).Valor;

        var alcances = new[]
        {
            await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Organizacion, otra.Id),
            await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Empresa, otraEmpresa.Id),
            await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Sucursal, otraSucursal.Id),
            await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Sucursal, Guid.NewGuid()),
            await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Empresa, EscenarioDeSesion.SucursalId),
            await AsignarAsync(e, usuarioAjeno.Id, rol.Id, TipoDeAlcance.Organizacion, Organizacion),
            await AsignarAsync(e, usuario.Id, Guid.NewGuid(), TipoDeAlcance.Organizacion, Organizacion),
            await AsignarAsync(e, usuario.Id, rol.Id, TipoDeAlcance.Organizacion, Organizacion, organizacion: otra.Id),
        };

        Assert.All(alcances, r => Assert.Equal(ErroresCore.CodigoNoExiste, r.Error!.Codigo));
        Assert.Equal(0, await e.ContarAsync("core_asignacion_rol"));
    }

    // ---- llaves foráneas de origen (IT-004 P7, criterio 2) ----

    [Fact]
    public async Task AC_IT005_2_las_tablas_de_it004_ya_exigen_que_creado_por_y_actualizado_por_sean_usuarios_que_existen()
    {
        using var e = await NuevoEscenarioAsync();
        var inexistente = new OrigenDelCambio(Guid.NewGuid(), null);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => e.EnOperacionAsync(s => s.GetRequiredService<RegistrarOrganizacion>()
            .EjecutarAsync("Organización Nueva", inexistente, CancellationToken.None)));

        Assert.Contains("fk_core_organizacion_creado_por", ex.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("core_organizacion"));
    }

    [Fact]
    public async Task AC_IT005_2_con_un_usuario_que_existe_el_origen_se_guarda()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = (await CrearAsync(e, "ana")).Valor;

        var org = await e.EnOperacionAsync(s => s.GetRequiredService<RegistrarOrganizacion>()
            .EjecutarAsync("Organización Nueva", new OrigenDelCambio(usuario.Id, null), CancellationToken.None));

        Assert.True(org.EsCorrecto);
        Assert.Equal(usuario.Id.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(creado_por) FROM core_organizacion WHERE nombre = 'Organización Nueva'"));
    }
}

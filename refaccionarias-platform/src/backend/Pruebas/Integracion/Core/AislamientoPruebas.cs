using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Aislamiento por empresa y por organización en cada ruta de administración (BR-CORE-001 y 002; FR-CORE-018; SPEC-CORE-001 §7 y
/// §10; criterio 5 de IT-011). Usa <see cref="PlantillaDeAislamiento"/>: un recurso ajeno responde 404, igual que uno inexistente,
/// y nada cambia. Las dos direcciones: el administrador de la empresa uno contra la dos, y el de la dos contra la uno. Los datos
/// son ficticios.
/// </summary>
public sealed class AislamientoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string TerminalDeB = "terminal-de-la-empresa-b-ficticia";

    /// <summary>Todo lo que existe, de tres dueños: la empresa uno (la del administrador), la dos (misma organización) y otra organización.</summary>
    private sealed record Mundo(
        EscenarioDeSesion E,
        string TokenA,
        string TokenB,
        Guid UsuarioPropio,
        Guid RolA,
        Guid RolB,
        Guid RolO2,
        Guid EmpresaO2,
        Guid SucursalO2,
        Guid UsuarioO2,
        Guid UsuarioMultiple,
        Guid AsignacionEnA,
        Guid AsignacionEnB) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    private async Task<Mundo> NuevoMundoAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        e.Verificador.Conocer(TerminalDeB, new(Guid.NewGuid(), EscenarioDeSesion.SucursalDeOtraEmpresaId, EstadoDeDispositivo.Activo));
        var (_, rolA, tokenA) = await e.AdministradorConSesionAsync("admin-a");
        var (_, rolB) = await e.CrearAdministradorAsync("admin-b", EscenarioDeSesion.OtraEmpresaId);
        var tokenB = (await e.IniciarAsync("admin-b", dispositivo: TerminalDeB)).Valor.Sesion!.Tokens.TokenAcceso;

        // Otra organización con su empresa, sucursal, usuario y rol.
        var o2 = (await e.EnOperacionAsync(s => s.GetRequiredService<RegistrarOrganizacion>().EjecutarAsync("Otra Organización", OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var empresaO2 = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearEmpresa>().EjecutarAsync(
            o2.Id, new DatosDeEmpresa("Empresa Ajena", "AJENA1", "USD", "UTC", true), OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var sucursalO2 = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearSucursal>().EjecutarAsync(
            o2.Id, empresaO2.Id, "AJ", "Sucursal Ajena", OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var usuarioO2 = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
            o2.Id, "ajeno", "Persona Ajena", EscenarioDeSesion.Contrasena, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var rolO2 = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            o2.Id, empresaO2.Id, new DatosDeRol("Rol Ajeno", null), OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            o2.Id, empresaO2.Id, usuarioO2.Id, rolO2.Id, TipoDeAlcance.Empresa, empresaO2.Id, OrigenDelCambio.Anonimo, CancellationToken.None));

        // Un usuario de la organización con una asignación en la empresa uno y otra en la dos.
        var multiple = await e.CrearUsuarioAsync("multiple", alcance: null);
        var rolEnA = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol("Rol de múltiple en A", null), OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var rolEnB = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, new DatosDeRol("Rol de múltiple en B", null), OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var enA = (await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, multiple.Id, rolEnA.Id, TipoDeAlcance.Empresa, EscenarioDeSesion.EmpresaId, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var enB = (await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, multiple.Id, rolEnB.Id, TipoDeAlcance.Empresa, EscenarioDeSesion.OtraEmpresaId, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        return new Mundo(e, tokenA, tokenB, multiple.Id, rolA.Id, rolB.Id, rolO2.Id, empresaO2.Id, sucursalO2.Id, usuarioO2.Id, multiple.Id, enA.Id, enB.Id);
    }

    private static Func<HttpMethod, string, object?, Task<RespuestaDeAislamiento>> Enviador(Mundo m, string token, string? terminal = EscenarioDeSesion.LaDeDesarrollo) =>
        async (metodo, ruta, cuerpo) =>
        {
            var r = await m.E.EnviarAsync(metodo, ruta, token, cuerpo, terminal);
            return new RespuestaDeAislamiento(r.Numero, r.Texto);
        };

    private static Func<Task<string>> Fotografia(Mundo m) => async () =>
        string.Concat(await Task.WhenAll(new[] { "core_empresa", "core_sucursal", "core_usuario", "core_rol", "core_rol_permiso", "core_asignacion_rol" }.Select(m.E.VolcarAsync)));

    private const string Base = "/api/v1/core";

    private static readonly object CuerpoDeEmpresa = new { razonSocial = "Cambiada", identificadorFiscal = "CAMBIADA", moneda = "USD", zonaHoraria = "UTC", preciosConImpuesto = true, version = 1 };

    private static OperacionSobreRecurso[] OperacionesDeEmpresas() =>
    [
        new("GET /empresas/{id}", HttpMethod.Get, id => $"{Base}/empresas/{id}"),
        new("PUT /empresas/{id}", HttpMethod.Put, id => $"{Base}/empresas/{id}", _ => CuerpoDeEmpresa),
    ];

    private static OperacionSobreRecurso[] OperacionesDeSucursales() =>
    [
        new("GET /sucursales/{id}", HttpMethod.Get, id => $"{Base}/sucursales/{id}"),
        new("PUT /sucursales/{id}", HttpMethod.Put, id => $"{Base}/sucursales/{id}", _ => new { version = 1, nombre = "Cambiada" }),
        new("POST /sucursales/{id}/suspender", HttpMethod.Post, id => $"{Base}/sucursales/{id}/suspender", _ => new { }),
        new("POST /sucursales/{id}/reactivar", HttpMethod.Post, id => $"{Base}/sucursales/{id}/reactivar", _ => new { }),
        new("POST /sucursales/{id}/baja", HttpMethod.Post, id => $"{Base}/sucursales/{id}/baja", _ => new { }),
    ];

    private static OperacionSobreRecurso[] OperacionesDeUsuarios(Mundo m) =>
    [
        new("GET /usuarios/{id}", HttpMethod.Get, id => $"{Base}/usuarios/{id}"),
        new("PUT /usuarios/{id}", HttpMethod.Put, id => $"{Base}/usuarios/{id}", _ => new { version = 1, nombre = "Cambiado" }),
        new("POST /usuarios/{id}/bloquear", HttpMethod.Post, id => $"{Base}/usuarios/{id}/bloquear", _ => new { }),
        new("POST /usuarios/{id}/desbloquear", HttpMethod.Post, id => $"{Base}/usuarios/{id}/desbloquear", _ => new { }),
        new("POST /usuarios/{id}/desactivar", HttpMethod.Post, id => $"{Base}/usuarios/{id}/desactivar", _ => new { }),
        new("POST /usuarios/{id}/reactivar", HttpMethod.Post, id => $"{Base}/usuarios/{id}/reactivar", _ => new { }),
        new("GET /usuarios/{id}/asignaciones", HttpMethod.Get, id => $"{Base}/usuarios/{id}/asignaciones"),
        new("POST /usuarios/{id}/asignaciones", HttpMethod.Post, id => $"{Base}/usuarios/{id}/asignaciones", _ => new { rolId = m.RolA, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId }),
    ];

    private static OperacionSobreRecurso[] OperacionesDeRoles() =>
    [
        new("GET /roles/{id}", HttpMethod.Get, id => $"{Base}/roles/{id}"),
        new("PUT /roles/{id}", HttpMethod.Put, id => $"{Base}/roles/{id}", _ => new { version = 1, nombre = "Cambiado", permisos = Array.Empty<object>() }),
        new("POST /roles/{id}/copiar", HttpMethod.Post, id => $"{Base}/roles/{id}/copiar", _ => new { nombre = "Copia robada" }),
    ];

    // ---- la empresa uno contra la dos y contra otra organización ----

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_una_empresa_ajena_responde_404_igual_que_una_inexistente_y_nada_cambia()
    {
        using var m = await NuevoMundoAsync();
        var enviar = Enviador(m, m.TokenA);
        string[] ajenas = [EscenarioDeSesion.OtraEmpresaId.ToString(), m.EmpresaO2.ToString()];

        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, OperacionesDeEmpresas(), ajenas, EscenarioDeSesion.EmpresaId.ToString());
        await PlantillaDeAislamiento.ExigirQueNadaCambioAsync(enviar, OperacionesDeEmpresas(), ajenas, Fotografia(m));
    }

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_una_sucursal_ajena_responde_404_en_consultar_editar_suspender_reactivar_y_dar_de_baja()
    {
        using var m = await NuevoMundoAsync();
        var enviar = Enviador(m, m.TokenA);
        string[] ajenas = [EscenarioDeSesion.SucursalDeOtraEmpresaId.ToString(), m.SucursalO2.ToString()];

        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, OperacionesDeSucursales(), ajenas, EscenarioDeSesion.OtraSucursalId.ToString());
        await PlantillaDeAislamiento.ExigirQueNadaCambioAsync(enviar, OperacionesDeSucursales(), ajenas, Fotografia(m));
    }

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_un_usuario_de_otra_organizacion_responde_404_en_cada_ruta_de_usuarios()
    {
        using var m = await NuevoMundoAsync();
        var enviar = Enviador(m, m.TokenA);
        string[] ajenos = [m.UsuarioO2.ToString()];

        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, OperacionesDeUsuarios(m), ajenos, m.UsuarioPropio.ToString());
        await PlantillaDeAislamiento.ExigirQueNadaCambioAsync(enviar, OperacionesDeUsuarios(m), ajenos, Fotografia(m));
    }

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_un_rol_de_otra_empresa_u_otra_organizacion_responde_404_al_consultar_editar_y_copiar()
    {
        using var m = await NuevoMundoAsync();
        var enviar = Enviador(m, m.TokenA);
        string[] ajenos = [m.RolB.ToString(), m.RolO2.ToString()];

        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, OperacionesDeRoles(), ajenos, m.RolA.ToString());
        await PlantillaDeAislamiento.ExigirQueNadaCambioAsync(enviar, OperacionesDeRoles(), ajenos, Fotografia(m));
    }

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_una_asignacion_de_un_rol_de_otra_empresa_no_se_ve_ni_se_quita_desde_esta()
    {
        using var m = await NuevoMundoAsync();
        var enviar = Enviador(m, m.TokenA);
        var operaciones = new[] { new OperacionSobreRecurso("DELETE /usuarios/{multiple}/asignaciones/{id}", HttpMethod.Delete, id => $"{Base}/usuarios/{m.UsuarioMultiple}/asignaciones/{id}") };

        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, operaciones, [m.AsignacionEnB.ToString()], m.AsignacionEnA.ToString());
    }

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_quitar_una_asignacion_a_un_usuario_de_otra_organizacion_responde_404()
    {
        using var m = await NuevoMundoAsync();
        var enviar = Enviador(m, m.TokenA);
        var operaciones = new[] { new OperacionSobreRecurso("DELETE /usuarios/{id}/asignaciones/{asignacion}", HttpMethod.Delete, id => $"{Base}/usuarios/{id}/asignaciones/{m.AsignacionEnA}") };

        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, operaciones, [m.UsuarioO2.ToString()], m.UsuarioMultiple.ToString());
    }

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_asignar_un_rol_o_un_alcance_ajenos_responde_404_igual_que_uno_inexistente()
    {
        using var m = await NuevoMundoAsync();
        var enviar = Enviador(m, m.TokenA);
        var conRol = new[]
        {
            new OperacionSobreRecurso(
                "POST /usuarios/{propio}/asignaciones con rol ajeno", HttpMethod.Post, _ => $"{Base}/usuarios/{m.UsuarioPropio}/asignaciones",
                id => new { rolId = id, tipoAlcance = "empresa", alcanceId = EscenarioDeSesion.EmpresaId }),
        };
        var conSucursal = new[]
        {
            new OperacionSobreRecurso(
                "POST /usuarios/{propio}/asignaciones con sucursal ajena", HttpMethod.Post, _ => $"{Base}/usuarios/{m.UsuarioPropio}/asignaciones",
                id => new { rolId = m.RolA, tipoAlcance = "sucursal", alcanceId = id }),
        };
        var conEmpresa = new[]
        {
            new OperacionSobreRecurso(
                "POST /usuarios/{propio}/asignaciones con empresa ajena", HttpMethod.Post, _ => $"{Base}/usuarios/{m.UsuarioPropio}/asignaciones",
                id => new { rolId = m.RolA, tipoAlcance = "empresa", alcanceId = id }),
        };

        // Un rol con identificador propio no repite una asignación existente: el control usa un rol que el usuario aún no tiene.
        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, conRol, [m.RolB.ToString(), m.RolO2.ToString()], m.RolA.ToString());
        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, conSucursal, [m.SucursalO2.ToString()], EscenarioDeSesion.OtraSucursalId.ToString());
        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, conEmpresa, [m.EmpresaO2.ToString()], EscenarioDeSesion.EmpresaId.ToString());
        await PlantillaDeAislamiento.ExigirQueNadaCambioAsync(enviar, conRol, [m.RolB.ToString(), m.RolO2.ToString()], Fotografia(m));
    }

    // ---- la empresa dos contra la uno y contra otra organización ----

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_el_administrador_de_la_otra_empresa_tampoco_ve_ni_toca_lo_de_la_primera()
    {
        using var m = await NuevoMundoAsync();
        var enviar = Enviador(m, m.TokenB, TerminalDeB);
        string[] empresasAjenas = [EscenarioDeSesion.EmpresaId.ToString(), m.EmpresaO2.ToString()];
        string[] sucursalesAjenas = [EscenarioDeSesion.SucursalId.ToString(), EscenarioDeSesion.OtraSucursalId.ToString(), m.SucursalO2.ToString()];
        string[] rolesAjenos = [m.RolA.ToString(), m.RolO2.ToString()];
        // La sucursal propia sobre la que se prueba el control no puede ser la de la sesión: darla de baja cerraría la sesión.
        var propia = (await m.E.EnviarAsync(HttpMethod.Post, $"{Base}/sucursales", m.TokenB, new { codigo = "S4", nombre = "Cuatro" }, TerminalDeB)).Cuerpo.GetProperty("id").GetGuid();

        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, OperacionesDeEmpresas(), empresasAjenas, EscenarioDeSesion.OtraEmpresaId.ToString());
        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, OperacionesDeSucursales(), sucursalesAjenas, propia.ToString());
        await PlantillaDeAislamiento.ExigirNoEncontradoAsync(enviar, OperacionesDeRoles(), rolesAjenos, m.RolB.ToString());
        await PlantillaDeAislamiento.ExigirQueNadaCambioAsync(enviar, OperacionesDeSucursales(), sucursalesAjenas, Fotografia(m));
        await PlantillaDeAislamiento.ExigirQueNadaCambioAsync(enviar, OperacionesDeRoles(), rolesAjenos, Fotografia(m));
    }

    // ---- las listas ----

    [Fact]
    public async Task AC_IT011_5_BR_CORE_001_las_listas_solo_traen_lo_de_la_empresa_y_la_organizacion_de_la_sesion()
    {
        using var m = await NuevoMundoAsync();

        var sucursalesA = await m.E.ObtenerAsync($"{Base}/sucursales", m.TokenA);
        var sucursalesB = await m.E.EnviarAsync(HttpMethod.Get, $"{Base}/sucursales", m.TokenB, dispositivo: TerminalDeB);
        var rolesA = await m.E.ObtenerAsync($"{Base}/roles", m.TokenA);
        var usuarios = await m.E.ObtenerAsync($"{Base}/usuarios?tamano=200", m.TokenA);

        Assert.Equal(["S1", "S2"], sucursalesA.Cuerpo.GetProperty("datos").EnumerateArray().Select(s => s.GetProperty("codigo").GetString()));
        Assert.Equal(["S3"], sucursalesB.Cuerpo.GetProperty("datos").EnumerateArray().Select(s => s.GetProperty("codigo").GetString()));
        var nombresDeRoles = rolesA.Cuerpo.GetProperty("datos").EnumerateArray().Select(r => r.GetProperty("nombre").GetString()).ToList();
        Assert.DoesNotContain("Rol Ajeno", nombresDeRoles);
        Assert.DoesNotContain("Rol de múltiple en B", nombresDeRoles);
        Assert.Contains("Rol de múltiple en A", nombresDeRoles);
        Assert.Contains("Administrador de empresa", nombresDeRoles);
        var accesos = usuarios.Cuerpo.GetProperty("datos").EnumerateArray().Select(u => u.GetProperty("nombreAcceso").GetString()).ToList();
        Assert.DoesNotContain("ajeno", accesos);
        Assert.Contains("multiple", accesos);
    }

    [Fact]
    public async Task AC_IT011_5_BR_CORE_002_crear_en_la_empresa_o_la_organizacion_de_la_sesion_ignora_lo_que_diga_el_cuerpo()
    {
        using var m = await NuevoMundoAsync();

        var sucursal = await m.E.PublicarAsync($"{Base}/sucursales", m.TokenA, new { codigo = "X1", nombre = "X", empresaId = m.EmpresaO2 });
        var rol = await m.E.PublicarAsync($"{Base}/roles", m.TokenA, new { nombre = "Y", empresaId = m.EmpresaO2 });
        var usuario = await m.E.PublicarAsync($"{Base}/usuarios", m.TokenA, new { nombreAcceso = "z", nombre = "Z", contrasena = EscenarioDeSesion.Contrasena, organizacionId = Guid.NewGuid() });

        Assert.Equal(EscenarioDeSesion.EmpresaId, sucursal.Cuerpo.GetProperty("empresaId").GetGuid());
        Assert.Equal(EscenarioDeSesion.EmpresaId, rol.Cuerpo.GetProperty("empresaId").GetGuid());
        Assert.Equal(EscenarioDeSesion.OrganizacionId, usuario.Cuerpo.GetProperty("organizacionId").GetGuid());
        Assert.Equal(0, await m.E.ContarAsync("core_sucursal", $"empresa_id = UUID_TO_BIN('{m.EmpresaO2}') AND codigo = 'X1'"));
    }

    // ---- menor 4 de IT-004: la empresa de una sucursal nueva se acota a la organización ----

    [Fact]
    public async Task IT004_menor_4_crear_una_sucursal_en_una_empresa_de_otra_organizacion_se_trata_como_inexistente()
    {
        using var m = await NuevoMundoAsync();

        var resultado = await m.E.EnOperacionAsync(s => s.GetRequiredService<CrearSucursal>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, m.EmpresaO2, "ROBO", "Robada", OrigenDelCambio.Anonimo, CancellationToken.None));

        Assert.Equal(ErroresCore.CodigoNoExiste, resultado.Error!.Codigo);
        Assert.Equal(0, await m.E.ContarAsync("core_sucursal", "codigo = 'ROBO'"));
    }
}

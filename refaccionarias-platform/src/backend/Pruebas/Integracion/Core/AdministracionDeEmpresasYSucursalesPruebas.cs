using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Rutas de organización, empresas y sucursales con <c>core.sucursal.administrar</c> (SPEC-CORE-001 §5; criterios 3, 6 y 13 de
/// IT-011), incluida la baja definitiva de una sucursal (DEC-075). Los datos son ficticios.
/// </summary>
public sealed class AdministracionDeEmpresasYSucursalesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Sucursales = "/api/v1/core/sucursales";
    private const string Empresas = "/api/v1/core/empresas";

    private async Task<(EscenarioDeSesion Escenario, string Token)> NuevoAsync(ImpedimentoDePrueba? impedimento = null)
    {
        var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, servicios: impedimento is null ? null : s => s.AddSingleton<IImpedimentoSuspension>(impedimento));
        var (_, _, token) = await e.AdministradorConSesionAsync();
        return (e, token);
    }

    // ---- organización y empresas ----

    [Fact]
    public async Task FR_CORE_001_la_organizacion_de_la_sesion_se_consulta_sin_recibirla_de_nadie()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.ObtenerAsync("/api/v1/core/organizacion", token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(EscenarioDeSesion.OrganizacionId, r.Cuerpo.GetProperty("id").GetGuid());
        Assert.Equal("Organización Ficticia", r.Cuerpo.GetProperty("nombre").GetString());
    }

    [Fact]
    public async Task FR_CORE_002_la_lista_de_empresas_solo_trae_la_de_la_sesion_aunque_la_organizacion_tenga_mas()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var lista = await e.ObtenerAsync(Empresas, token);
        var propia = await e.ObtenerAsync($"{Empresas}/{EscenarioDeSesion.EmpresaId}", token);

        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var unica = Assert.Single(lista.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(EscenarioDeSesion.EmpresaId, unica.GetProperty("id").GetGuid());
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("EMP1", propia.Cuerpo.GetProperty("identificadorFiscal").GetString());
        Assert.Equal(3, await e.ContarAsync("core_sucursal"));
        Assert.Equal(2, await e.ContarAsync("core_empresa"));
    }

    [Fact]
    public async Task FR_CORE_002_crear_una_empresa_responde_201_con_ubicacion_en_la_organizacion_de_la_sesion_y_sin_aceptar_otra()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.PublicarAsync(Empresas, token, new
        {
            razonSocial = "Empresa Nueva",
            identificadorFiscal = "emp 3",
            moneda = "usd",
            zonaHoraria = "UTC",
            preciosConImpuesto = true,
            organizacionId = Guid.NewGuid(),
        });

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var id = r.Cuerpo.GetProperty("id").GetGuid();
        Assert.Equal($"/api/v1/core/empresas/{id}", r.Original.Headers.Location?.OriginalString);
        Assert.Equal(EscenarioDeSesion.OrganizacionId, r.Cuerpo.GetProperty("organizacionId").GetGuid());
        Assert.Equal("EMP3", r.Cuerpo.GetProperty("identificadorFiscal").GetString());
        Assert.Equal(1, await e.ContarAsync("core_empresa", $"razon_social = 'Empresa Nueva' AND organizacion_id = UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}')"));
    }

    [Fact]
    public async Task FR_CORE_002_las_validaciones_de_empresa_responden_422_con_el_detalle_de_cada_campo()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var invalida = await e.PublicarAsync(Empresas, token, new { razonSocial = " ", identificadorFiscal = "", moneda = "pesos", zonaHoraria = "no-existe" });
        var repetida = await e.PublicarAsync(Empresas, token, new { razonSocial = "Otra", identificadorFiscal = "emp1", moneda = "USD", zonaHoraria = "UTC" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalida.Estado);
        Assert.Equal("regla-negocio", invalida.Tipo);
        Assert.Equal("core.datos_invalidos", invalida.Codigo);
        Assert.Equal(
            ["identificadorFiscal", "moneda", "razonSocial", "zonaHoraria"],
            invalida.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d => d.GetProperty("campo").GetString()).Order(StringComparer.Ordinal));
        Assert.Equal("core.empresa.identificador_fiscal_repetido", repetida.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal(2, await e.ContarAsync("core_empresa"));
    }

    [Fact]
    public async Task FR_CORE_002_editar_la_empresa_exige_la_version_y_un_cambio_viejo_responde_409()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var ruta = $"{Empresas}/{EscenarioDeSesion.EmpresaId}";
        var cuerpo = new { razonSocial = "Razón Nueva", identificadorFiscal = "EMP1", moneda = "USD", zonaHoraria = "UTC", preciosConImpuesto = true, version = 1 };

        var primera = await e.ReemplazarAsync(ruta, token, cuerpo);
        var vieja = await e.ReemplazarAsync(ruta, token, cuerpo with { razonSocial = "Otra Razón" });
        var sinVersion = await e.EnviarAsync(HttpMethod.Put, ruta, token, new { razonSocial = "Sin versión" });

        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        Assert.Equal(2, primera.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("conflicto", vieja.Tipo);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.BadRequest, sinVersion.Estado);
        Assert.Equal("Razón Nueva", await e.ConsultarEscalarAsync<string>($"SELECT razon_social FROM core_empresa WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')"));
    }

    // ---- sucursales ----

    [Fact]
    public async Task FR_CORE_003_crear_una_sucursal_la_deja_en_la_empresa_de_la_sesion_aunque_el_cliente_mande_otra()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.PublicarAsync(Sucursales, token, new { codigo = " norte ", nombre = "Norte Ficticia", empresaId = EscenarioDeSesion.OtraEmpresaId });

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal($"/api/v1/core/sucursales/{r.Cuerpo.GetProperty("id").GetGuid()}", r.Original.Headers.Location?.OriginalString);
        Assert.Equal(EscenarioDeSesion.EmpresaId, r.Cuerpo.GetProperty("empresaId").GetGuid());
        Assert.Equal("activa", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("norte", r.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(0, await e.ContarAsync("core_sucursal", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') AND nombre = 'Norte Ficticia'"));
    }

    [Fact]
    public async Task FR_CORE_003_el_codigo_repetido_no_distingue_mayusculas_y_los_datos_invalidos_responden_422()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var repetido = await e.PublicarAsync(Sucursales, token, new { codigo = "s1", nombre = "Otra" });
        var invalido = await e.PublicarAsync(Sucursales, token, new { codigo = "", nombre = " " });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetido.Estado);
        Assert.Equal("core.sucursal.codigo_repetido", repetido.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalido.Estado);
        Assert.Equal("core.datos_invalidos", invalido.Codigo);
        Assert.Equal(2, await e.ContarAsync("core_sucursal", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')"));
    }

    [Fact]
    public async Task FR_CORE_003_la_lista_de_sucursales_es_la_de_la_empresa_de_la_sesion_y_se_pagina()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var todas = await e.ObtenerAsync(Sucursales, token);
        var paginaUno = await e.ObtenerAsync($"{Sucursales}?pagina=1&tamano=1", token);
        var paginaDos = await e.ObtenerAsync($"{Sucursales}?pagina=2&tamano=1", token);

        Assert.Equal(["S1", "S2"], todas.Cuerpo.GetProperty("datos").EnumerateArray().Select(s => s.GetProperty("codigo").GetString()));
        Assert.Equal(2, todas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["S1"], paginaUno.Cuerpo.GetProperty("datos").EnumerateArray().Select(s => s.GetProperty("codigo").GetString()));
        Assert.Equal(["S2"], paginaDos.Cuerpo.GetProperty("datos").EnumerateArray().Select(s => s.GetProperty("codigo").GetString()));
        Assert.Equal((2, 1, 2), (paginaDos.Cuerpo.GetProperty("pagina").GetInt32(), paginaDos.Cuerpo.GetProperty("tamano").GetInt32(), paginaDos.Cuerpo.GetProperty("total").GetInt32()));
    }

    [Theory]
    [InlineData("pagina=0")]
    [InlineData("pagina=-1")]
    [InlineData("pagina=abc")]
    [InlineData("tamano=0")]
    [InlineData("tamano=1.5")]
    public async Task Catalogo_una_pagina_que_no_es_un_entero_positivo_responde_400(string consulta)
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.ObtenerAsync($"{Sucursales}?{consulta}", token);

        Assert.Equal(HttpStatusCode.BadRequest, r.Estado);
        Assert.Equal("peticion-mal-formada", r.Tipo);
    }

    [Fact]
    public async Task Catalogo_el_tamano_de_pagina_no_pasa_de_200()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.ObtenerAsync($"{Sucursales}?tamano=5000", token);

        Assert.Equal(200, r.Cuerpo.GetProperty("tamano").GetInt32());
    }

    [Fact]
    public async Task FR_CORE_003_editar_una_sucursal_cambia_solo_el_nombre_y_exige_la_version()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var ruta = $"{Sucursales}/{EscenarioDeSesion.OtraSucursalId}";

        var cambio = await e.ReemplazarAsync(ruta, token, new { version = 1, nombre = "Nombre Nuevo", codigo = "OTRO" });
        var viejo = await e.ReemplazarAsync(ruta, token, new { version = 1, nombre = "Otro Más" });

        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        Assert.Equal("Nombre Nuevo", cambio.Cuerpo.GetProperty("nombre").GetString());
        Assert.Equal("S2", cambio.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.Conflict, viejo.Estado);
        Assert.Equal("core.version_obsoleta", viejo.Codigo);
    }

    [Fact]
    public async Task FR_CORE_003_suspender_y_reactivar_cambian_el_estado_y_una_transicion_invalida_responde_409()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var ruta = $"{Sucursales}/{EscenarioDeSesion.OtraSucursalId}";

        var reactivarActiva = await e.PublicarAsync($"{ruta}/reactivar", token);
        var suspendida = await e.PublicarAsync($"{ruta}/suspender", token);
        var suspenderOtraVez = await e.PublicarAsync($"{ruta}/suspender", token);
        var reactivada = await e.PublicarAsync($"{ruta}/reactivar", token);

        Assert.Equal(HttpStatusCode.Conflict, reactivarActiva.Estado);
        Assert.Equal("core.sucursal.transicion_invalida", reactivarActiva.Codigo);
        Assert.Equal("suspendida", suspendida.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Conflict, suspenderOtraVez.Estado);
        Assert.Equal("activa", reactivada.Cuerpo.GetProperty("estado").GetString());
    }

    [Fact]
    public async Task SPEC_CORE_001_6_suspender_se_impide_con_los_motivos_de_otros_modulos_y_responde_422()
    {
        var impedimento = new ImpedimentoDePrueba { Motivos = ["Hay un turno abierto (ficticio)."] };
        var (e, token) = await NuevoAsync(impedimento);
        using var _ = e;

        var r = await e.PublicarAsync($"{Sucursales}/{EscenarioDeSesion.OtraSucursalId}/suspender", token);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("core.sucursal.suspension_impedida", r.Codigo);
        Assert.Equal("Hay un turno abierto (ficticio).", r.Cuerpo.GetProperty("detalle")[0].GetProperty("mensaje").GetString());
        Assert.Equal("activa", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_sucursal WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
    }

    // ---- criterio 6: baja definitiva (DEC-075) ----

    private static string Ruta(Guid id, string accion = "") => $"{Sucursales}/{id}{accion}";

    [Fact]
    public async Task AC_IT011_6_DEC_075_dar_de_baja_una_sucursal_la_deja_en_baja_y_con_todos_sus_datos()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var antes = await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(codigo, '|', nombre) FROM core_sucursal WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");

        var r = await e.PublicarAsync(Ruta(EscenarioDeSesion.OtraSucursalId, "/baja"), token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal("baja", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(2, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("baja", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_sucursal WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
        Assert.Equal(antes, await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(codigo, '|', nombre) FROM core_sucursal WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
        var consultada = await e.ObtenerAsync(Ruta(EscenarioDeSesion.OtraSucursalId), token);
        Assert.Equal(HttpStatusCode.OK, consultada.Estado);
        Assert.Equal("baja", consultada.Cuerpo.GetProperty("estado").GetString());
    }

    [Fact]
    public async Task AC_IT011_6_DEC_075_una_sucursal_de_baja_no_se_reactiva_no_se_edita_no_se_suspende_ni_se_da_de_baja_otra_vez()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var id = EscenarioDeSesion.OtraSucursalId;
        await e.PublicarAsync(Ruta(id, "/baja"), token);
        var instantanea = await e.VolcarAsync("core_sucursal");

        var intentos = new[]
        {
            await e.PublicarAsync(Ruta(id, "/reactivar"), token),
            await e.PublicarAsync(Ruta(id, "/suspender"), token),
            await e.PublicarAsync(Ruta(id, "/baja"), token),
            await e.ReemplazarAsync(Ruta(id), token, new { version = 2, nombre = "Nombre Nuevo" }),
        };

        Assert.All(intentos, r =>
        {
            Assert.Equal(HttpStatusCode.Conflict, r.Estado);
            Assert.Equal("conflicto", r.Tipo);
            Assert.Equal("core.sucursal.transicion_invalida", r.Codigo);
        });
        Assert.Equal(instantanea, await e.VolcarAsync("core_sucursal"));
    }

    [Fact]
    public async Task AC_IT011_6_DEC_075_una_sucursal_de_baja_no_se_borra_porque_la_ruta_no_existe_y_sigue_en_la_base()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var id = EscenarioDeSesion.OtraSucursalId;
        await e.PublicarAsync(Ruta(id, "/baja"), token);

        var borrar = await e.EliminarAsync(Ruta(id), token);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, borrar.Estado);
        Assert.Equal(1, await e.ContarAsync("core_sucursal", $"id = UUID_TO_BIN('{id}') AND estado = 'baja'"));
        Assert.Equal(3, await e.ContarAsync("core_sucursal"));
    }

    [Fact]
    public async Task AC_IT011_6_DEC_075_una_sucursal_de_baja_no_recibe_operaciones_sus_sesiones_caen_y_no_se_abre_otra()
    {
        var (e, admin) = await NuevoAsync();
        using var _ = e;
        // Ana opera en la sucursal uno; un administrador de la empresa le da de baja la sucursal.
        await e.CrearUsuarioConRolAsync("ana", [], Plataforma.Core.Dominio.TipoDeAlcance.Sucursal);
        var token = await e.TokenDeAsync("ana");
        await e.LiberarDelCambioDeContrasenaAsync(Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'ana'")));
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/core/sesiones/permisos", token)).Estado);
        var sesionesAntes = await e.ContarAsync("core_sesion");

        // Por la ruta, la sucursal de la propia sesión no se da de baja (DEC-091, punto 3): lo hace el caso de uso, como lo haría un
        // administrador desde otra sucursal.
        var baja = await e.EnOperacionAsync(s => s.GetRequiredService<Plataforma.Core.Aplicacion.DarDeBajaSucursal>().EjecutarAsync(
            EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Guid.Empty, Plataforma.Core.Dominio.OrigenDelCambio.Anonimo, CancellationToken.None));

        Assert.True(baja.EsCorrecto);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync("/api/v1/core/sesiones/permisos", token)).Estado);
        Assert.Equal(Plataforma.Core.Aplicacion.RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
        Assert.True(await e.ContarAsync("core_sesion") >= sesionesAntes);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'sucursal_no_activa'"));
    }

    [Fact]
    public async Task AC_IT011_6_DEC_075_el_contrato_para_otros_modulos_dice_que_una_sucursal_de_baja_no_acepta_operaciones()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        await e.PublicarAsync(Ruta(EscenarioDeSesion.OtraSucursalId, "/baja"), token);

        var consultada = await e.EnOperacionAsync(s => s.GetRequiredService<ISucursales>()
            .ConsultarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, CancellationToken.None));

        Assert.Equal(EstadoSucursal.Baja, consultada!.Estado);
        Assert.False(consultada.AceptaOperaciones);
    }

    [Fact]
    public async Task AC_IT011_6_DEC_075_una_sucursal_suspendida_tambien_pasa_a_baja()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        await e.PublicarAsync(Ruta(EscenarioDeSesion.OtraSucursalId, "/suspender"), token);

        var r = await e.PublicarAsync(Ruta(EscenarioDeSesion.OtraSucursalId, "/baja"), token);

        Assert.Equal("baja", r.Cuerpo.GetProperty("estado").GetString());
    }

    [Fact]
    public async Task AC_IT011_6_la_baja_de_una_sucursal_activa_se_impide_con_los_mismos_motivos_que_la_suspension()
    {
        var impedimento = new ImpedimentoDePrueba { Motivos = ["Hay una orden en proceso (ficticio)."] };
        var (e, token) = await NuevoAsync(impedimento);
        using var _ = e;

        var r = await e.PublicarAsync(Ruta(EscenarioDeSesion.OtraSucursalId, "/baja"), token);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("core.sucursal.suspension_impedida", r.Codigo);
        Assert.Equal("activa", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM core_sucursal WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
        Assert.Equal(EscenarioDeSesion.OtraSucursalId, impedimento.UltimaSucursalConsultada);
    }

    // ---- criterio 3: una ruta administrativa exige su permiso ----

    [Fact]
    public async Task AC_IT011_3_quien_administra_usuarios_o_roles_pero_no_sucursales_no_entra_a_las_rutas_de_sucursales()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.CrearAdministradorAsync("solo-usuarios", null, PermisosDeCore.UsuarioAdministrar, PermisosDeCore.RolAdministrar);
        var token = await e.TokenDeAsync("solo-usuarios");

        foreach (var ruta in new[] { Sucursales, Empresas, "/api/v1/core/organizacion" })
        {
            var r = await e.ObtenerAsync(ruta, token);
            Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
            Assert.Equal("core.permiso.denegado", r.Codigo);
        }

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/core/usuarios", token)).Estado);
    }
}

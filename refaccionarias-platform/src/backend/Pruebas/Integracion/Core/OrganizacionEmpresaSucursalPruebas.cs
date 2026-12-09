using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Casos de uso de organización, empresa y sucursal contra MySQL 8.4 real y los guiones reales de <c>core/0001</c>
/// (SPEC-CORE-001 paso 2; IT-004). Los datos son ficticios.
/// </summary>
public sealed class OrganizacionEmpresaSucursalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly OrigenDelCambio Origen = new(EscenarioCore.UsuarioDeOrigen, Guid.Parse("00000000-0000-7000-8000-0000000000d1"));

    private static readonly DatosDeEmpresa DatosValidos = new("Empresa Ficticia SA", "ABC 010101 XY1", "mxn", "America/Mexico_City", true);

    private Task<EscenarioCore> NuevoEscenarioAsync() => EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Task<Resultado<OrganizacionDto>> RegistrarOrganizacionAsync(EscenarioCore e, string nombre) =>
        e.EnOperacionAsync(s => s.GetRequiredService<RegistrarOrganizacion>().EjecutarAsync(nombre, Origen, CancellationToken.None));

    private static Task<Resultado<EmpresaDto>> CrearEmpresaAsync(EscenarioCore e, Guid organizacionId, DatosDeEmpresa datos) =>
        e.EnOperacionAsync(s => s.GetRequiredService<CrearEmpresa>().EjecutarAsync(organizacionId, datos, Origen, CancellationToken.None));

    /// <summary>La organización de la empresa; si la empresa no existe, una que tampoco existe (IT-004, menor 4: la empresa se acota a la organización).</summary>
    private static async Task<Guid> OrganizacionDeAsync(EscenarioCore e, Guid empresaId) =>
        Guid.Parse(await e.ConsultarEscalarAsync<string>($"SELECT COALESCE((SELECT BIN_TO_UUID(organizacion_id) FROM core_empresa WHERE id = UUID_TO_BIN('{empresaId}')), UUID())"));

    private static async Task<Resultado<SucursalDto>> CrearSucursalAsync(EscenarioCore e, Guid empresaId, string codigo, string nombre = "Sucursal Ficticia")
    {
        var organizacionId = await OrganizacionDeAsync(e, empresaId);
        return await e.EnOperacionAsync(s => s.GetRequiredService<CrearSucursal>().EjecutarAsync(organizacionId, empresaId, codigo, nombre, Origen, CancellationToken.None));
    }

    private static async Task<(OrganizacionDto Organizacion, EmpresaDto Empresa)> OrganizacionConEmpresaAsync(EscenarioCore e, string nombre = "Organización Ficticia")
    {
        var organizacion = (await RegistrarOrganizacionAsync(e, nombre)).Valor;
        var empresa = (await CrearEmpresaAsync(e, organizacion.Id, DatosValidos)).Valor;
        return (organizacion, empresa);
    }

    // ---- organización (FR-CORE-001) ----

    [Fact]
    public async Task FR_CORE_001_registrar_una_organizacion_la_guarda_con_identificador_binario_y_columnas_de_origen()
    {
        using var e = await NuevoEscenarioAsync();

        var resultado = await RegistrarOrganizacionAsync(e, "  Organización Ficticia  ");

        Assert.True(resultado.EsCorrecto);
        Assert.Equal("Organización Ficticia", resultado.Valor.Nombre);
        Assert.Equal(1, resultado.Valor.Version);
        var id = resultado.Valor.Id;
        Assert.Equal(id.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_organizacion"));
        Assert.Equal(16, await e.ConsultarEscalarAsync<int>("SELECT LENGTH(id) FROM core_organizacion"));
        Assert.Equal(Origen.UsuarioId.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(creado_por) FROM core_organizacion"));
        Assert.Equal(Origen.DispositivoId.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(dispositivo_id) FROM core_organizacion"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<int>("SELECT COUNT(*) FROM core_organizacion WHERE ABS(TIMESTAMPDIFF(SECOND, creado_en, UTC_TIMESTAMP(3))) < 60"));
    }

    [Fact]
    public async Task AC_SYN_K1_09_m2_dos_organizaciones_con_el_mismo_nombre_se_registran_por_la_aplicacion()
    {
        using var e = await NuevoEscenarioAsync();
        var primera = await RegistrarOrganizacionAsync(e, "Organización Ficticia");

        var segunda = await RegistrarOrganizacionAsync(e, "ORGANIZACIÓN FICTICIA");

        Assert.True(primera.EsCorrecto);
        Assert.True(segunda.EsCorrecto, segunda.Error?.Codigo);
        Assert.NotEqual(primera.Valor.Id, segunda.Valor.Id);
        Assert.Equal(2, await e.ContarAsync("core_organizacion"));
    }

    [Fact]
    public async Task AC_SYN_M4_05_la_primera_empresa_registrada_es_la_duena_de_la_organizacion_y_la_segunda_no_la_cambia()
    {
        using var e = await NuevoEscenarioAsync();
        var organizacion = (await RegistrarOrganizacionAsync(e, "Organización Ficticia")).Valor;
        Assert.Equal(0, await e.ContarAsync("core_organizacion WHERE empresa_duena_id IS NOT NULL"));

        var primera = (await CrearEmpresaAsync(e, organizacion.Id, DatosValidos)).Valor;
        var segunda = (await CrearEmpresaAsync(e, organizacion.Id, DatosValidos with { IdentificadorFiscal = "XYZ 020202 AB2", RazonSocial = "Otra Empresa Ficticia" })).Valor;

        Assert.NotEqual(primera.Id, segunda.Id);
        Assert.Equal(primera.Id.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(empresa_duena_id) FROM core_organizacion"));
    }

    [Fact]
    public async Task FR_CORE_001_un_nombre_vacio_se_rechaza_con_su_campo()
    {
        using var e = await NuevoEscenarioAsync();

        var resultado = await RegistrarOrganizacionAsync(e, "   ");

        Assert.Equal(ErroresCore.CodigoDatosInvalidos, resultado.Error!.Codigo);
        Assert.Contains(resultado.Error.Detalle, d => d.Campo == "nombre");
        Assert.Equal(0, await e.ContarAsync("core_organizacion"));
    }

    // ---- empresa (FR-CORE-002, criterio 8) ----

    [Fact]
    public async Task AC_IT004_8_el_identificador_fiscal_se_guarda_sin_espacios_y_en_mayusculas()
    {
        using var e = await NuevoEscenarioAsync();
        var organizacion = (await RegistrarOrganizacionAsync(e, "Organización Ficticia")).Valor;

        var empresa = await CrearEmpresaAsync(e, organizacion.Id, DatosValidos);

        Assert.True(empresa.EsCorrecto);
        Assert.Equal("ABC010101XY1", empresa.Valor.IdentificadorFiscal);
        Assert.Equal("MXN", empresa.Valor.Moneda);
        Assert.Equal("ABC010101XY1", await e.ConsultarEscalarAsync<string>("SELECT identificador_fiscal FROM core_empresa"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<int>("SELECT precios_con_impuesto FROM core_empresa"));
    }

    [Fact]
    public async Task AC_IT004_8_el_identificador_fiscal_no_se_repite_dentro_de_la_organizacion_aunque_cambie_su_escritura()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, _) = await OrganizacionConEmpresaAsync(e);

        var repetida = await CrearEmpresaAsync(e, organizacion.Id, DatosValidos with { RazonSocial = "Otra Razón", IdentificadorFiscal = "abc010101xy1" });

        Assert.False(repetida.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoIdentificadorFiscalRepetido, repetida.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_empresa"));
    }

    [Fact]
    public async Task AC_IT004_8_el_mismo_identificador_fiscal_si_puede_estar_en_otra_organizacion()
    {
        using var e = await NuevoEscenarioAsync();
        await OrganizacionConEmpresaAsync(e);
        var otra = (await RegistrarOrganizacionAsync(e, "Otra Organización Ficticia")).Valor;

        var empresa = await CrearEmpresaAsync(e, otra.Id, DatosValidos);

        Assert.True(empresa.EsCorrecto);
        Assert.Equal(2, await e.ContarAsync("core_empresa"));
    }

    [Theory]
    [InlineData("moneda", "PESOS", "America/Mexico_City")]
    [InlineData("moneda", "M1N", "America/Mexico_City")]
    [InlineData("moneda", "", "America/Mexico_City")]
    [InlineData("zonaHoraria", "MXN", "Mexico/Inventada")]
    [InlineData("zonaHoraria", "MXN", "Central Standard Time")]
    [InlineData("zonaHoraria", "MXN", "")]
    public async Task AC_IT004_8_una_moneda_o_zona_horaria_invalida_se_rechaza_sin_guardar_nada(string campo, string moneda, string zona)
    {
        using var e = await NuevoEscenarioAsync();
        var organizacion = (await RegistrarOrganizacionAsync(e, "Organización Ficticia")).Valor;

        var resultado = await CrearEmpresaAsync(e, organizacion.Id, DatosValidos with { Moneda = moneda, ZonaHoraria = zona });

        Assert.False(resultado.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoDatosInvalidos, resultado.Error!.Codigo);
        Assert.Contains(resultado.Error.Detalle, d => d.Campo == campo);
        Assert.Equal(0, await e.ContarAsync("core_empresa"));
    }

    [Fact]
    public async Task Crear_una_empresa_en_una_organizacion_inexistente_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();

        var resultado = await CrearEmpresaAsync(e, Guid.NewGuid(), DatosValidos);

        Assert.Equal(ErroresCore.CodigoNoExiste, resultado.Error!.Codigo);
    }

    [Fact]
    public async Task FR_CORE_002_editar_una_empresa_guarda_los_cambios_la_version_y_quien_los_hizo()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, empresa) = await OrganizacionConEmpresaAsync(e);
        var editor = new OrigenDelCambio(EscenarioCore.OtroUsuarioDeOrigen, null);

        var editada = await e.EnOperacionAsync(s => s.GetRequiredService<EditarEmpresa>().EjecutarAsync(
            organizacion.Id, empresa.Id, empresa.Version, DatosValidos with { RazonSocial = "Razón Nueva SA", PreciosConImpuesto = false }, editor, CancellationToken.None));

        Assert.True(editada.EsCorrecto);
        Assert.Equal(2, editada.Valor.Version);
        Assert.Equal("Razón Nueva SA", editada.Valor.RazonSocial);
        Assert.Equal(editor.UsuarioId.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(actualizado_por) FROM core_empresa"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<int>("SELECT COUNT(*) FROM core_empresa WHERE actualizado_en IS NOT NULL AND version = 2 AND precios_con_impuesto = 0"));
        Assert.Equal(Origen.UsuarioId.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(creado_por) FROM core_empresa"));
    }

    [Fact]
    public async Task FR_CORE_002_editar_una_empresa_con_una_version_vieja_se_rechaza_y_no_cambia_nada()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, empresa) = await OrganizacionConEmpresaAsync(e);
        await e.EnOperacionAsync(s => s.GetRequiredService<EditarEmpresa>().EjecutarAsync(
            organizacion.Id, empresa.Id, 1, DatosValidos with { RazonSocial = "Primera" }, Origen, CancellationToken.None));

        var vieja = await e.EnOperacionAsync(s => s.GetRequiredService<EditarEmpresa>().EjecutarAsync(
            organizacion.Id, empresa.Id, 1, DatosValidos with { RazonSocial = "Segunda" }, Origen, CancellationToken.None));

        Assert.Equal(ErroresCore.CodigoVersionObsoleta, vieja.Error!.Codigo);
        Assert.Equal("Primera", await e.ConsultarEscalarAsync<string>("SELECT razon_social FROM core_empresa"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>("SELECT version FROM core_empresa"));
    }

    [Fact]
    public async Task AC_IT004_8_editar_una_empresa_con_el_identificador_fiscal_de_otra_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, _) = await OrganizacionConEmpresaAsync(e);
        var segunda = (await CrearEmpresaAsync(e, organizacion.Id, DatosValidos with { RazonSocial = "Segunda", IdentificadorFiscal = "ZZZ999999AA9" })).Valor;

        var resultado = await e.EnOperacionAsync(s => s.GetRequiredService<EditarEmpresa>().EjecutarAsync(
            organizacion.Id, segunda.Id, segunda.Version, DatosValidos, Origen, CancellationToken.None));

        Assert.Equal(ErroresCore.CodigoIdentificadorFiscalRepetido, resultado.Error!.Codigo);
        Assert.Equal("ZZZ999999AA9", await e.ConsultarEscalarAsync<string>("SELECT identificador_fiscal FROM core_empresa WHERE razon_social = 'Segunda'"));
    }

    [Fact]
    public async Task Editar_una_empresa_sin_cambios_no_sube_la_version()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, empresa) = await OrganizacionConEmpresaAsync(e);

        var resultado = await e.EnOperacionAsync(s => s.GetRequiredService<EditarEmpresa>().EjecutarAsync(
            organizacion.Id, empresa.Id, empresa.Version, DatosValidos, Origen, CancellationToken.None));

        Assert.True(resultado.EsCorrecto);
        Assert.Equal(1, resultado.Valor.Version);
        Assert.Equal(1, await e.ConsultarEscalarAsync<int>("SELECT version FROM core_empresa"));
    }

    [Fact]
    public async Task BR_CORE_001_una_empresa_de_otra_organizacion_no_existe_para_quien_pregunta()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        var otra = (await RegistrarOrganizacionAsync(e, "Otra Organización Ficticia")).Valor;

        var consulta = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultasDeOrganizacion>().ObtenerEmpresaAsync(otra.Id, empresa.Id, CancellationToken.None));
        var edicion = await e.EnOperacionAsync(s => s.GetRequiredService<EditarEmpresa>().EjecutarAsync(
            otra.Id, empresa.Id, empresa.Version, DatosValidos with { RazonSocial = "Intrusa" }, Origen, CancellationToken.None));
        var lista = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultasDeOrganizacion>().ListarEmpresasAsync(otra.Id, CancellationToken.None));

        Assert.Equal(ErroresCore.CodigoNoExiste, consulta.Error!.Codigo);
        Assert.Equal(ErroresCore.CodigoNoExiste, edicion.Error!.Codigo);
        Assert.Empty(lista);
        Assert.Equal("Empresa Ficticia SA", await e.ConsultarEscalarAsync<string>("SELECT razon_social FROM core_empresa"));
    }

    [Fact]
    public async Task Las_consultas_por_identificador_y_por_lista_devuelven_lo_guardado()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, empresa) = await OrganizacionConEmpresaAsync(e);
        var sucursal = (await CrearSucursalAsync(e, empresa.Id, "MATRIZ", "Matriz Ficticia")).Valor;
        await CrearSucursalAsync(e, empresa.Id, "NORTE", "Norte Ficticia");

        var consultas = await e.EnOperacionAsync(s => Task.FromResult(s.GetRequiredService<ConsultasDeOrganizacion>()));
        var organizaciones = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultasDeOrganizacion>().ListarOrganizacionesAsync(CancellationToken.None));
        var empresas = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultasDeOrganizacion>().ListarEmpresasAsync(organizacion.Id, CancellationToken.None));
        var sucursales = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultasDeOrganizacion>().ListarSucursalesAsync(empresa.Id, CancellationToken.None));
        var unaOrganizacion = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultasDeOrganizacion>().ObtenerOrganizacionAsync(organizacion.Id, CancellationToken.None));
        var unaSucursal = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultasDeOrganizacion>().ObtenerSucursalAsync(empresa.Id, sucursal.Id, CancellationToken.None));

        Assert.NotNull(consultas);
        Assert.Equal([organizacion.Id], organizaciones.Select(o => o.Id));
        Assert.Equal([empresa.Id], empresas.Select(x => x.Id));
        Assert.Equal(["MATRIZ", "NORTE"], sucursales.Select(x => x.Codigo));
        Assert.Equal("Organización Ficticia", unaOrganizacion.Valor.Nombre);
        Assert.Equal("Matriz Ficticia", unaSucursal.Valor.Nombre);
        Assert.Equal(ErroresCore.CodigoNoExiste, (await e.EnOperacionAsync(s => s.GetRequiredService<ConsultasDeOrganizacion>().ObtenerOrganizacionAsync(Guid.NewGuid(), CancellationToken.None))).Error!.Codigo);
    }

    // ---- sucursal (FR-CORE-003, criterio 9) ----

    [Fact]
    public async Task AC_IT004_9_una_sucursal_nueva_nace_activa()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);

        var sucursal = await CrearSucursalAsync(e, empresa.Id, " MATRIZ ", "Matriz Ficticia");

        Assert.True(sucursal.EsCorrecto);
        Assert.Equal("MATRIZ", sucursal.Valor.Codigo);
        Assert.Equal(EstadoSucursal.Activa, sucursal.Valor.Estado);
        Assert.Equal("activa", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_sucursal"));
    }

    [Fact]
    public async Task AC_IT004_9_el_codigo_de_sucursal_no_se_repite_dentro_de_la_empresa()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        await CrearSucursalAsync(e, empresa.Id, "MATRIZ");

        var repetida = await CrearSucursalAsync(e, empresa.Id, "matriz");

        Assert.False(repetida.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoCodigoSucursalRepetido, repetida.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_sucursal"));
    }

    [Fact]
    public async Task AC_IT004_9_el_mismo_codigo_si_puede_estar_en_otra_empresa()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, primera) = await OrganizacionConEmpresaAsync(e);
        var segunda = (await CrearEmpresaAsync(e, organizacion.Id, DatosValidos with { IdentificadorFiscal = "ZZZ999999AA9" })).Valor;
        await CrearSucursalAsync(e, primera.Id, "MATRIZ");

        var resultado = await CrearSucursalAsync(e, segunda.Id, "MATRIZ");

        Assert.True(resultado.EsCorrecto);
    }

    [Fact]
    public async Task Crear_una_sucursal_en_una_empresa_inexistente_o_con_datos_vacios_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);

        var sinEmpresa = await CrearSucursalAsync(e, Guid.NewGuid(), "MATRIZ");
        var vacia = await CrearSucursalAsync(e, empresa.Id, " ", "");

        Assert.Equal(ErroresCore.CodigoNoExiste, sinEmpresa.Error!.Codigo);
        Assert.Equal(ErroresCore.CodigoDatosInvalidos, vacia.Error!.Codigo);
        Assert.Equal(["codigo", "nombre"], vacia.Error.Detalle.Select(d => d.Campo));
        Assert.Equal(0, await e.ContarAsync("core_sucursal"));
    }

    [Fact]
    public async Task AC_IT004_9_suspender_una_activa_y_reactivar_una_suspendida_funciona_y_cada_cambio_sube_la_version()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        var sucursal = (await CrearSucursalAsync(e, empresa.Id, "MATRIZ")).Valor;

        var suspendida = await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, Guid.Empty, Origen, CancellationToken.None));
        Assert.True(suspendida.EsCorrecto);
        Assert.Equal(EstadoSucursal.Suspendida, suspendida.Valor.Estado);
        Assert.Equal(2, suspendida.Valor.Version);
        Assert.Equal("suspendida", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_sucursal"));

        var reactivada = await e.EnOperacionAsync(s => s.GetRequiredService<ReactivarSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, Origen, CancellationToken.None));
        Assert.True(reactivada.EsCorrecto);
        Assert.Equal(EstadoSucursal.Activa, reactivada.Valor.Estado);
        Assert.Equal(3, reactivada.Valor.Version);
        Assert.Equal("activa", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_sucursal"));
    }

    [Fact]
    public async Task AC_IT004_9_suspender_una_suspendida_o_reactivar_una_activa_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        var sucursal = (await CrearSucursalAsync(e, empresa.Id, "MATRIZ")).Valor;

        var reactivarActiva = await e.EnOperacionAsync(s => s.GetRequiredService<ReactivarSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, Origen, CancellationToken.None));
        await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, Guid.Empty, Origen, CancellationToken.None));
        var suspenderSuspendida = await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, Guid.Empty, Origen, CancellationToken.None));

        Assert.Equal(ErroresCore.CodigoTransicionInvalida, reactivarActiva.Error!.Codigo);
        Assert.Equal(ErroresCore.CodigoTransicionInvalida, suspenderSuspendida.Error!.Codigo);
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>("SELECT version FROM core_sucursal"));
    }

    [Fact]
    public async Task AC_IT004_9_suspender_cuando_un_modulo_lo_impide_se_rechaza_con_sus_motivos_y_no_cambia_nada()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        var sucursal = (await CrearSucursalAsync(e, empresa.Id, "MATRIZ")).Valor;
        e.Impedimento.Motivos = ["Hay turnos abiertos.", "Hay órdenes en proceso."];

        var resultado = await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, Guid.Empty, Origen, CancellationToken.None));

        Assert.False(resultado.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoSuspensionImpedida, resultado.Error!.Codigo);
        Assert.Equal(["Hay turnos abiertos.", "Hay órdenes en proceso."], resultado.Error.Detalle.Select(d => d.Mensaje));
        Assert.Equal(sucursal.Id, e.Impedimento.UltimaSucursalConsultada);
        Assert.Equal("activa", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_sucursal"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<int>("SELECT version FROM core_sucursal"));

        // Cuando el impedimento desaparece, la misma suspensión procede.
        e.Impedimento.Motivos = [];
        var despues = await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, Guid.Empty, Origen, CancellationToken.None));
        Assert.True(despues.EsCorrecto);
    }

    [Fact]
    public async Task AC_IT004_9_editar_una_sucursal_con_una_version_vieja_se_rechaza_y_con_la_vigente_funciona()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        var sucursal = (await CrearSucursalAsync(e, empresa.Id, "MATRIZ")).Valor;
        var primera = await e.EnOperacionAsync(s => s.GetRequiredService<EditarSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, 1, "Nombre Uno", Origen, CancellationToken.None));
        Assert.True(primera.EsCorrecto);
        Assert.Equal(2, primera.Valor.Version);

        var vieja = await e.EnOperacionAsync(s => s.GetRequiredService<EditarSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, 1, "Nombre Dos", Origen, CancellationToken.None));

        Assert.Equal(ErroresCore.CodigoVersionObsoleta, vieja.Error!.Codigo);
        Assert.Equal("Nombre Uno", await e.ConsultarEscalarAsync<string>("SELECT nombre FROM core_sucursal"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>("SELECT version FROM core_sucursal"));
    }

    [Fact]
    public async Task Un_cambio_concurrente_entre_la_lectura_y_el_guardado_se_detecta_por_la_version_de_la_base()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        var sucursal = (await CrearSucursalAsync(e, empresa.Id, "MATRIZ")).Valor;

        await e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var repositorio = s.GetRequiredService<IRepositorioSucursales>();
            return await operacion.EjecutarAsync(
                async ct =>
                {
                    var leida = (await repositorio.BuscarParaModificarAsync(empresa.Id, sucursal.Id, ct))!;
                    Assert.True(leida.Editar(leida.Version, "Mi cambio", DateTimeOffset.UtcNow, Origen).EsCorrecto);

                    // Otro proceso guarda su cambio después de la lectura y antes de este guardado.
                    await using var otra = new MySqlConnector.MySqlConnection(e.Cadena);
                    await otra.OpenAsync(ct);
                    await new MySqlConnector.MySqlCommand("UPDATE core_sucursal SET nombre = 'Cambio ajeno', version = version + 1", otra).ExecuteNonQueryAsync(ct);

                    await Assert.ThrowsAsync<ConflictoDeVersionException>(() => repositorio.GuardarAsync(ct));
                    return Resultado.Correcto();
                },
                CancellationToken.None);
        });

        Assert.Equal("Cambio ajeno", await e.ConsultarEscalarAsync<string>("SELECT nombre FROM core_sucursal"));
    }

    [Fact]
    public async Task Una_llave_unica_repetida_que_pasa_la_verificacion_previa_se_traduce_a_conflicto_de_unicidad()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        await CrearSucursalAsync(e, empresa.Id, "MATRIZ");

        await e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var repositorio = s.GetRequiredService<IRepositorioSucursales>();
            return await operacion.EjecutarAsync(
                async ct =>
                {
                    var duplicada = Sucursal.Crear(Guid.NewGuid(), empresa.Id, "MATRIZ", "Otra", DateTimeOffset.UtcNow, Origen).Valor;
                    await Assert.ThrowsAsync<ConflictoDeUnicidadException>(() => repositorio.AgregarAsync(duplicada, ct));
                    return Resultado.Fallo(new ErrorRegla("prueba.revertir", "Se revierte."));
                },
                CancellationToken.None);
        });

        Assert.Equal(1, await e.ContarAsync("core_sucursal"));
    }

    [Fact]
    public async Task BR_CORE_001_una_sucursal_de_otra_empresa_no_existe_para_quien_pregunta()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, primera) = await OrganizacionConEmpresaAsync(e);
        var segunda = (await CrearEmpresaAsync(e, organizacion.Id, DatosValidos with { IdentificadorFiscal = "ZZZ999999AA9" })).Valor;
        var sucursal = (await CrearSucursalAsync(e, primera.Id, "MATRIZ")).Valor;

        var suspension = await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(segunda.Id, sucursal.Id, Guid.Empty, Origen, CancellationToken.None));
        var edicion = await e.EnOperacionAsync(s => s.GetRequiredService<EditarSucursal>().EjecutarAsync(segunda.Id, sucursal.Id, 1, "Intrusa", Origen, CancellationToken.None));

        Assert.Equal(ErroresCore.CodigoNoExiste, suspension.Error!.Codigo);
        Assert.Equal(ErroresCore.CodigoNoExiste, edicion.Error!.Codigo);
        Assert.Equal("activa", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_sucursal"));
    }

    // ---- contrato ISucursales (criterio 10) ----

    [Fact]
    public async Task AC_IT004_10_el_contrato_de_sucursales_devuelve_el_estado_de_una_sucursal_existente()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        var sucursal = (await CrearSucursalAsync(e, empresa.Id, "MATRIZ", "Matriz Ficticia")).Valor;

        var activa = await e.EnOperacionAsync(s => s.GetRequiredService<ISucursales>().ConsultarAsync(empresa.Id, sucursal.Id, CancellationToken.None));
        await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>().EjecutarAsync(empresa.Id, sucursal.Id, Guid.Empty, Origen, CancellationToken.None));
        var suspendida = await e.EnOperacionAsync(s => s.GetRequiredService<ISucursales>().ConsultarAsync(empresa.Id, sucursal.Id, CancellationToken.None));

        Assert.Equal(new SucursalConsultada(sucursal.Id, empresa.Id, "MATRIZ", "Matriz Ficticia", EstadoSucursal.Activa), activa);
        Assert.True(activa!.AceptaOperaciones);
        Assert.Equal(EstadoSucursal.Suspendida, suspendida!.Estado);
        Assert.False(suspendida.AceptaOperaciones);
    }

    [Fact]
    public async Task AC_IT004_10_el_contrato_de_sucursales_no_distingue_una_inexistente_de_una_de_otra_empresa()
    {
        using var e = await NuevoEscenarioAsync();
        var (organizacion, primera) = await OrganizacionConEmpresaAsync(e);
        var segunda = (await CrearEmpresaAsync(e, organizacion.Id, DatosValidos with { IdentificadorFiscal = "ZZZ999999AA9" })).Valor;
        var sucursal = (await CrearSucursalAsync(e, primera.Id, "MATRIZ")).Valor;

        var deOtraEmpresa = await e.EnOperacionAsync(s => s.GetRequiredService<ISucursales>().ConsultarAsync(segunda.Id, sucursal.Id, CancellationToken.None));
        var inexistente = await e.EnOperacionAsync(s => s.GetRequiredService<ISucursales>().ConsultarAsync(primera.Id, Guid.NewGuid(), CancellationToken.None));

        Assert.Null(deOtraEmpresa);
        Assert.Null(inexistente);
    }

    // ---- BR-CORE-005: sin borrado físico ----

    [Fact]
    public async Task BR_CORE_005_la_base_no_permite_borrar_una_organizacion_con_empresas_ni_una_empresa_con_sucursales()
    {
        using var e = await NuevoEscenarioAsync();
        var (_, empresa) = await OrganizacionConEmpresaAsync(e);
        await CrearSucursalAsync(e, empresa.Id, "MATRIZ");

        await Assert.ThrowsAsync<MySqlConnector.MySqlException>(() => e.ConsultarEscalarAsync<int>("DELETE FROM core_empresa"));
        await Assert.ThrowsAsync<MySqlConnector.MySqlException>(() => e.ConsultarEscalarAsync<int>("DELETE FROM core_organizacion"));
        Assert.Equal(1, await e.ContarAsync("core_empresa"));
    }
}

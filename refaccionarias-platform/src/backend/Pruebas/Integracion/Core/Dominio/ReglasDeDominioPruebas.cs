using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core.Dominio;

/// <summary>
/// Reglas puras de organización, empresa y sucursal (SPEC-CORE-001 §6 y §7; IT-004 P5 y P6). No tocan la base.
/// Están en este proyecto porque el de pruebas unitarias aún no referencia el dominio de CORE (ver el reporte de IT-004).
/// </summary>
public sealed class ReglasDeDominioPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly OrigenDelCambio Origen = new(Guid.Parse("00000000-0000-7000-8000-0000000000a1"), null);

    private static Empresa EmpresaValida() =>
        Empresa.Crear(Guid.NewGuid(), Guid.NewGuid(), "Empresa Ficticia", "abc 010101 xy1", "mxn", "America/Mexico_City", true, Ahora, Origen).Valor;

    private static Sucursal SucursalValida() =>
        Sucursal.Crear(Guid.NewGuid(), Guid.NewGuid(), "MATRIZ", "Matriz Ficticia", Ahora, Origen).Valor;

    // ---- identificador fiscal (P6) ----

    [Theory]
    [InlineData("abc010101xy1", "ABC010101XY1")]
    [InlineData(" abc 010101 xy1 ", "ABC010101XY1")]
    [InlineData("ABC\t010101\nXY1", "ABC010101XY1")]
    [InlineData("xaxx010101000", "XAXX010101000")]
    public void AC_IT004_8_el_identificador_fiscal_se_normaliza_sin_espacios_y_en_mayusculas(string captura, string esperado)
    {
        var errores = new List<Plataforma.Compartido.DetalleError>();

        Assert.Equal(esperado, Validaciones.IdentificadorFiscal(captura, errores));
        Assert.Empty(errores);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AC_IT004_8_el_identificador_fiscal_es_obligatorio(string? captura)
    {
        var resultado = Empresa.Crear(Guid.NewGuid(), Guid.NewGuid(), "Empresa", captura, "MXN", "America/Mexico_City", false, Ahora, Origen);

        Assert.False(resultado.EsCorrecto);
        Assert.Contains(resultado.Error!.Detalle, d => d.Campo == "identificadorFiscal");
    }

    [Fact]
    public void AC_IT004_8_el_nucleo_no_valida_el_formato_del_identificador_fiscal_porque_es_del_pais()
    {
        // P6: cualquier texto no vacío es aceptable para CORE; el formato lo valida quien conoce el país.
        var resultado = Empresa.Crear(Guid.NewGuid(), Guid.NewGuid(), "Empresa", "no-tiene-forma-conocida", "MXN", "America/Mexico_City", false, Ahora, Origen);

        Assert.True(resultado.EsCorrecto);
        Assert.Equal("NO-TIENE-FORMA-CONOCIDA", resultado.Valor.IdentificadorFiscal);
    }

    // ---- moneda y zona horaria (P6) ----

    [Theory]
    [InlineData("MXN")]
    [InlineData("usd")]
    [InlineData(" eur ")]
    public void AC_IT004_8_una_moneda_de_tres_letras_se_acepta_en_mayusculas(string captura)
    {
        var errores = new List<Plataforma.Compartido.DetalleError>();

        Assert.Equal(captura.Trim().ToUpperInvariant(), Validaciones.Moneda(captura, errores));
        Assert.Empty(errores);
    }

    [Theory]
    [InlineData("")]
    [InlineData("MX")]
    [InlineData("MXNN")]
    [InlineData("M1N")]
    [InlineData("PESOS")]
    [InlineData("€")]
    public void AC_IT004_8_una_moneda_que_no_es_de_tres_letras_se_rechaza(string captura)
    {
        var errores = new List<Plataforma.Compartido.DetalleError>();

        _ = Validaciones.Moneda(captura, errores);

        Assert.Equal("moneda", Assert.Single(errores).Campo);
    }

    [Theory]
    [InlineData("America/Mexico_City")]
    [InlineData("America/Tijuana")]
    [InlineData("Europe/Madrid")]
    [InlineData("UTC")]
    public void AC_IT004_8_una_zona_horaria_iana_conocida_se_acepta(string zona)
    {
        Assert.True(Validaciones.EsZonaIanaConocida(zona));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Mexico")]
    [InlineData("Mexico/Inventada")]
    [InlineData("Central Standard Time")]
    [InlineData("America/")]
    [InlineData("../etc/passwd")]
    public void AC_IT004_8_una_zona_horaria_que_no_es_iana_o_no_existe_se_rechaza(string zona)
    {
        Assert.False(Validaciones.EsZonaIanaConocida(zona));
    }

    [Fact]
    public void AC_IT004_8_una_empresa_con_varios_datos_invalidos_los_reporta_todos_a_la_vez()
    {
        var resultado = Empresa.Crear(Guid.NewGuid(), Guid.NewGuid(), " ", "", "XX", "Nada/Nada", false, Ahora, Origen);

        Assert.Equal(ErroresCore.CodigoDatosInvalidos, resultado.Error!.Codigo);
        Assert.Equal(["razonSocial", "identificadorFiscal", "moneda", "zonaHoraria"], resultado.Error.Detalle.Select(d => d.Campo));
    }

    [Fact]
    public void Los_textos_no_pueden_pasar_de_su_longitud()
    {
        var larga = new string('x', 201);

        Assert.False(Organizacion.Crear(Guid.NewGuid(), larga, Ahora, Origen).EsCorrecto);
        Assert.False(Sucursal.Crear(Guid.NewGuid(), Guid.NewGuid(), new string('c', 51), "Nombre", Ahora, Origen).EsCorrecto);
        Assert.False(Empresa.Crear(Guid.NewGuid(), Guid.NewGuid(), larga, "X1", "MXN", "UTC", false, Ahora, Origen).EsCorrecto);
    }

    // ---- columnas de origen y cambio ----

    [Fact]
    public void Una_entidad_nueva_guarda_quien_y_cuando_la_creo_y_empieza_en_la_version_1()
    {
        var empresa = EmpresaValida();

        Assert.Equal(1, empresa.Version);
        Assert.Equal(Ahora, empresa.CreadoEn);
        Assert.Equal(Origen.UsuarioId, empresa.CreadoPor);
        Assert.Null(empresa.ActualizadoEn);
        Assert.True(empresa.Activo);
    }

    [Fact]
    public void Cada_cambio_incrementa_la_version_y_guarda_quien_y_cuando()
    {
        var empresa = EmpresaValida();
        var editor = new OrigenDelCambio(Guid.Parse("00000000-0000-7000-8000-0000000000b2"), null);
        var luego = Ahora.AddMinutes(5);

        var resultado = empresa.Editar(1, "Razón Nueva", "ABC010101XY1", "MXN", "America/Mexico_City", true, luego, editor);

        Assert.True(resultado.EsCorrecto);
        Assert.Equal(2, empresa.Version);
        Assert.Equal(luego, empresa.ActualizadoEn);
        Assert.Equal(editor.UsuarioId, empresa.ActualizadoPor);
        Assert.Equal(Origen.UsuarioId, empresa.CreadoPor);
    }

    [Fact]
    public void Editar_con_una_version_distinta_a_la_actual_se_rechaza_sin_cambiar_nada()
    {
        var empresa = EmpresaValida();

        var resultado = empresa.Editar(7, "Otra", "ABC010101XY1", "MXN", "America/Mexico_City", true, Ahora, Origen);

        Assert.Equal(ErroresCore.CodigoVersionObsoleta, resultado.Error!.Codigo);
        Assert.Equal("Empresa Ficticia", empresa.RazonSocial);
        Assert.Equal(1, empresa.Version);
    }

    [Fact]
    public void Una_edicion_invalida_no_cambia_nada_ni_sube_la_version()
    {
        var empresa = EmpresaValida();

        var resultado = empresa.Editar(1, "Otra", "ABC010101XY1", "PESOS", "America/Mexico_City", true, Ahora, Origen);

        Assert.Equal(ErroresCore.CodigoDatosInvalidos, resultado.Error!.Codigo);
        Assert.Equal("Empresa Ficticia", empresa.RazonSocial);
        Assert.Equal(1, empresa.Version);
    }

    // ---- sucursal (P5, SPEC-CORE-001 §5) ----

    [Fact]
    public void Una_sucursal_nueva_nace_activa()
    {
        Assert.Equal(EstadoSucursal.Activa, SucursalValida().Estado);
    }

    [Fact]
    public void AC_IT004_9_suspender_una_activa_la_deja_suspendida_y_reactivarla_la_deja_activa()
    {
        var sucursal = SucursalValida();

        Assert.True(sucursal.Suspender(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoSucursal.Suspendida, sucursal.Estado);
        Assert.True(sucursal.Reactivar(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoSucursal.Activa, sucursal.Estado);
        Assert.Equal(3, sucursal.Version);
    }

    [Fact]
    public void AC_IT004_9_no_se_puede_suspender_una_suspendida_ni_reactivar_una_activa()
    {
        var sucursal = SucursalValida();

        var reactivar = sucursal.Reactivar(Ahora, Origen);
        sucursal.Suspender(Ahora, Origen);
        var suspender = sucursal.Suspender(Ahora, Origen);

        Assert.Equal(ErroresCore.CodigoTransicionInvalida, reactivar.Error!.Codigo);
        Assert.Equal(ErroresCore.CodigoTransicionInvalida, suspender.Error!.Codigo);
        Assert.Equal(2, sucursal.Version);
    }

    [Theory]
    [InlineData(EstadoSucursal.Activa, "activa")]
    [InlineData(EstadoSucursal.Suspendida, "suspendida")]
    [InlineData(EstadoSucursal.Baja, "baja")]
    public void Los_tres_estados_de_la_sucursal_se_guardan_con_su_texto_y_vuelven_iguales(EstadoSucursal estado, string texto)
    {
        Assert.Equal(texto, Sucursal.NombreDeEstado(estado));
        Assert.Equal(estado, Sucursal.EstadoDeNombre(texto));
    }

    [Fact]
    public void La_baja_no_tiene_operacion_hasta_que_el_negocio_la_defina()
    {
        // P5: solo existen Suspender y Reactivar. Esta prueba falla si alguien agrega una operación de baja sin decisión.
        var operaciones = typeof(Sucursal).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).Order(StringComparer.Ordinal);

        Assert.Equal(["Editar", "Reactivar", "Suspender"], operaciones);
    }

    [Fact]
    public void Editar_una_sucursal_sin_cambiar_el_nombre_no_sube_la_version_y_con_otro_nombre_si()
    {
        var sucursal = SucursalValida();

        Assert.True(sucursal.Editar(1, "Matriz Ficticia", Ahora, Origen).EsCorrecto);
        Assert.Equal(1, sucursal.Version);
        Assert.True(sucursal.Editar(1, "Matriz Nueva", Ahora, Origen).EsCorrecto);
        Assert.Equal(2, sucursal.Version);
        Assert.Equal("MATRIZ", sucursal.Codigo);
    }

    [Fact]
    public void Editar_una_sucursal_con_version_vieja_se_rechaza()
    {
        var sucursal = SucursalValida();
        sucursal.Editar(1, "Matriz Nueva", Ahora, Origen);

        var resultado = sucursal.Editar(1, "Matriz Vieja", Ahora, Origen);

        Assert.Equal(ErroresCore.CodigoVersionObsoleta, resultado.Error!.Codigo);
        Assert.Equal("Matriz Nueva", sucursal.Nombre);
    }

    [Fact]
    public void Un_estado_desconocido_de_la_base_no_se_acepta_en_silencio()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Sucursal.EstadoDeNombre("cerrada"));
    }

    [Fact]
    public void La_sucursal_solo_acepta_operaciones_si_esta_activa()
    {
        Assert.True(new SucursalConsultada(Guid.NewGuid(), Guid.NewGuid(), "A", "A", EstadoSucursal.Activa).AceptaOperaciones);
        Assert.False(new SucursalConsultada(Guid.NewGuid(), Guid.NewGuid(), "A", "A", EstadoSucursal.Suspendida).AceptaOperaciones);
        Assert.False(new SucursalConsultada(Guid.NewGuid(), Guid.NewGuid(), "A", "A", EstadoSucursal.Baja).AceptaOperaciones);
    }

    [Fact]
    public void El_rechazo_por_impedimento_lleva_cada_motivo_como_detalle()
    {
        var error = ErroresCore.SuspensionImpedida(["Hay turnos abiertos.", "Hay órdenes en proceso."]);

        Assert.Equal(ErroresCore.CodigoSuspensionImpedida, error.Codigo);
        Assert.Equal(["Hay turnos abiertos.", "Hay órdenes en proceso."], error.Detalle.Select(d => d.Mensaje));
    }
}

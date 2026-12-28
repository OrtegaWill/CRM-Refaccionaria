using Plataforma.Sincronizacion.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Sincronizacion;

/// <summary>Transiciones de estado de una PC (DEC-094, ADR-016 punto 6) y reglas del código y del desafío. Funciones puras.</summary>
public sealed class DispositivoPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Empresa = Guid.Parse("00000000-0000-7000-8000-00000000f002");
    private static readonly Guid Sucursal = Guid.Parse("00000000-0000-7000-8000-00000000f003");
    private static readonly OrigenDelCambio Origen = OrigenDelCambio.Servidor;
    private static readonly ClavePublica Clave = ClavePublica.Crear("EC", "P-256", "4UTWK_P1LgnY2RG1iBw1D38BzRioSBA-6rjA-DU3CdM", "FUOs1lAU_mTGYsc9UpybzNSMPY-s9FT0sIaDRBtOn48")!;

    private static Dispositivo Pendiente() => Dispositivo.Registrar(Guid.NewGuid(), Empresa, Sucursal, " Caja 1 ", "caja", Ahora, Origen).Valor;

    private static Dispositivo Activa()
    {
        var pc = Pendiente();
        Assert.True(pc.Activar(Clave, new DescripcionDePc("equipo", "Chrome 140", "Windows"), Ahora, Origen).EsCorrecto);
        return pc;
    }

    [Fact]
    public void SPEC_SYN_001_7_una_PC_registrada_queda_pendiente_sin_clave_y_con_el_nombre_recortado()
    {
        var pc = Pendiente();

        Assert.Equal(EstadoDePc.Pendiente, pc.Estado);
        Assert.Equal("Caja 1", pc.Nombre);
        Assert.Null(pc.ClavePublica);
        Assert.Equal(1, pc.Version);
    }

    [Theory]
    [InlineData("", "caja")]
    [InlineData("   ", "caja")]
    [InlineData("Caja", "")]
    public void SPEC_SYN_001_7_nombre_y_tipo_son_obligatorios(string nombre, string tipo)
    {
        var resultado = Dispositivo.Registrar(Guid.NewGuid(), Empresa, Sucursal, nombre, tipo, Ahora, Origen);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal(ErroresSincronizacion.CodigoDatosInvalidos, resultado.Error!.Codigo);
    }

    [Fact]
    public void SPEC_SYN_001_7_el_nombre_no_pasa_de_100_caracteres()
    {
        Assert.False(Dispositivo.Registrar(Guid.NewGuid(), Empresa, Sucursal, new string('a', 101), "caja", Ahora, Origen).EsCorrecto);
        Assert.True(Dispositivo.Registrar(Guid.NewGuid(), Empresa, Sucursal, new string('a', 100), "caja", Ahora, Origen).EsCorrecto);
    }

    [Fact]
    public void ADR_016_1_activar_guarda_la_clave_publica_y_la_descripcion_y_deja_la_PC_activa()
    {
        var pc = Activa();

        Assert.Equal(EstadoDePc.Activa, pc.Estado);
        Assert.Equal(Clave.Jwk, pc.ClavePublica);
        Assert.Equal("Chrome 140", pc.Navegador);
        Assert.Equal("Windows", pc.Sistema);
        Assert.Equal(Ahora, pc.ActivadaEn);
        Assert.Equal(2, pc.Version);
    }

    [Fact]
    public void DEC_094_suspender_y_reactivar_son_reversibles_y_cada_cambio_sube_la_version()
    {
        var pc = Activa();

        Assert.True(pc.Suspender(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoDePc.Suspendida, pc.Estado);
        Assert.True(pc.Reactivar(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoDePc.Activa, pc.Estado);
        Assert.Equal(4, pc.Version);
    }

    [Fact]
    public void DEC_094_revocar_es_definitivo_y_no_admite_ninguna_otra_transicion()
    {
        var pc = Activa();
        Assert.True(pc.Revocar(Ahora, Origen).EsCorrecto);

        foreach (var resultado in new[] { pc.Revocar(Ahora, Origen), pc.Suspender(Ahora, Origen), pc.Reactivar(Ahora, Origen), pc.Activar(Clave, new DescripcionDePc(null, null, null), Ahora, Origen) })
        {
            Assert.False(resultado.EsCorrecto);
            Assert.Equal(ErroresSincronizacion.CodigoTransicionInvalida, resultado.Error!.Codigo);
        }

        Assert.Equal(EstadoDePc.Revocada, pc.Estado);
    }

    [Fact]
    public void SPEC_SYN_001_7_las_transiciones_fuera_de_la_tabla_dan_transicion_invalida()
    {
        var pendiente = Pendiente();
        var activa = Activa();

        Assert.Equal(ErroresSincronizacion.CodigoTransicionInvalida, pendiente.Suspender(Ahora, Origen).Error!.Codigo);
        Assert.Equal(ErroresSincronizacion.CodigoTransicionInvalida, pendiente.Reactivar(Ahora, Origen).Error!.Codigo);
        Assert.Equal(ErroresSincronizacion.CodigoTransicionInvalida, activa.Reactivar(Ahora, Origen).Error!.Codigo);
        Assert.Equal(ErroresSincronizacion.CodigoTransicionInvalida, activa.Activar(Clave, new DescripcionDePc(null, null, null), Ahora, Origen).Error!.Codigo);
    }

    [Fact]
    public void SPEC_SYN_001_7_una_PC_pendiente_se_puede_revocar_y_nunca_se_activa_despues()
    {
        var pc = Pendiente();

        Assert.True(pc.Revocar(Ahora, Origen).EsCorrecto);
        Assert.False(pc.Activar(Clave, new DescripcionDePc(null, null, null), Ahora, Origen).EsCorrecto);
    }

    [Fact]
    public void SPEC_SYN_001_7_el_codigo_tiene_8_digitos_y_vive_15_minutos()
    {
        for (var i = 0; i < 200; i++)
        {
            Assert.True(CodigoActivacion.TieneForma(CodigoActivacion.GenerarTexto()));
        }

        var codigo = CodigoActivacion.Crear(Guid.NewGuid(), Guid.NewGuid(), "01234567", Ahora, Origen);

        Assert.True(codigo.Vigente(Ahora.AddMinutes(14)));
        Assert.False(codigo.Vigente(Ahora.AddMinutes(15)));
        Assert.Equal(32, codigo.Resumen.Length);
        Assert.DoesNotContain("01234567", Convert.ToHexString(codigo.Resumen), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("1234567a")]
    [InlineData("")]
    [InlineData(null)]
    public void SPEC_SYN_001_7_un_codigo_que_no_son_8_digitos_no_tiene_forma(string? texto)
    {
        Assert.False(CodigoActivacion.TieneForma(texto));
    }

    [Theory]
    [InlineData("caja", "movil", false)]
    [InlineData("movil", "caja", false)]
    [InlineData("caja", "mostrador", false)]
    [InlineData("tableta", "movil", false)]
    [InlineData("caja", "movil", true)]
    [InlineData("caja", "mostrador", true)]
    public void IT_1118_D1_una_PC_ya_autorizada_no_cambia_de_tipo_ni_de_nombre_en_la_misma_edicion(string tipo, string otro, bool suspendida)
    {
        var pc = Autorizada(tipo, suspendida);
        var version = pc.Version;

        var resultado = pc.Editar("Otro nombre", otro, Ahora, Origen);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal("syn.dispositivo.tipo_fijo", resultado.Error!.Codigo);
        Assert.Equal("El tipo de una PC ya autorizada no se puede cambiar.", resultado.Error.Mensaje);
        Assert.Equal(("Caja 1", tipo, version), (pc.Nombre, pc.Tipo, pc.Version));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IT_1118_D1_una_PC_autorizada_admite_el_mismo_tipo_o_solo_el_nombre(bool suspendida)
    {
        var pc = Autorizada("caja", suspendida);
        var version = pc.Version;

        Assert.True(pc.Editar("Caja 2", "caja", Ahora, Origen).EsCorrecto);
        Assert.True(pc.Editar("Caja 3", null, Ahora, Origen).EsCorrecto);

        Assert.Equal(("Caja 3", "caja", version + 2), (pc.Nombre, pc.Tipo, pc.Version));
    }

    [Fact]
    public void IT_1118_D1_una_pendiente_si_cambia_de_tipo()
    {
        var pc = Pendiente();

        Assert.True(pc.Editar(null, "movil", Ahora, Origen).EsCorrecto);

        Assert.Equal(("movil", 2), (pc.Tipo, pc.Version));
    }

    private static Dispositivo Autorizada(string tipo, bool suspendida)
    {
        var pc = Dispositivo.Registrar(Guid.NewGuid(), Empresa, Sucursal, "Caja 1", tipo, Ahora, Origen).Valor;
        Assert.True(pc.Activar(Clave, new DescripcionDePc("equipo", "Chrome 140", "Windows"), Ahora, Origen).EsCorrecto);
        if (suspendida)
        {
            Assert.True(pc.Suspender(Ahora, Origen).EsCorrecto);
        }

        return pc;
    }

    [Fact]
    public void SPEC_SYN_001_5_el_desafio_son_32_bytes_en_base64url_y_vive_60_segundos()
    {
        var texto = Desafio.GenerarTexto();
        var desafio = Desafio.Crear(Guid.NewGuid(), Guid.NewGuid(), texto, "192.0.2.1", Ahora);

        Assert.Equal(43, texto.Length);
        Assert.True(Desafio.TieneForma(texto));
        Assert.Equal(Ahora.AddSeconds(60), desafio.VenceEn);
        Assert.NotEqual(texto, Desafio.GenerarTexto());
        Assert.False(Desafio.TieneForma(texto + "="));
    }
}

using Plataforma.Sincronizacion.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Sincronizacion;

/// <summary>
/// «Autorizar de nuevo» una PC con la huella de su equipo (ADR-018, decisiones 1, 2 y 7; IT-841). Funciones puras, sin certificados ni
/// llaves reales: las huellas son bytes fijos de prueba.
/// </summary>
public sealed class AutorizarDeNuevoDispositivoPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Empresa = Guid.Parse("00000000-0000-7000-8000-00000000f002");
    private static readonly Guid Sucursal = Guid.Parse("00000000-0000-7000-8000-00000000f003");
    private static readonly OrigenDelCambio Origen = OrigenDelCambio.Servidor;
    private static readonly DescripcionDePc Descripcion = new("equipo", "Edge 140", "Windows");
    private static readonly ClavePublica Clave = ClavePublica.Crear("EC", "P-256", "4UTWK_P1LgnY2RG1iBw1D38BzRioSBA-6rjA-DU3CdM", "FUOs1lAU_mTGYsc9UpybzNSMPY-s9FT0sIaDRBtOn48")!;

    private static HuellaDeEquipo Huella(byte relleno) => HuellaDeEquipo.Crear(Enumerable.Repeat(relleno, HuellaDeEquipo.Longitud).ToArray())!;

    private static Dispositivo Pendiente() => Dispositivo.Registrar(Guid.NewGuid(), Empresa, Sucursal, "Caja 1", "caja", Ahora, Origen).Valor;

    private static Dispositivo ActivaConHuella(byte relleno)
    {
        var pc = Pendiente();
        Assert.True(pc.AutorizarConHuella(Huella(relleno), ProteccionDeLlave.Software, Descripcion, Ahora, Origen).EsCorrecto);
        return pc;
    }

    private static Dispositivo Revocada()
    {
        var pc = ActivaConHuella(1);
        Assert.True(pc.Revocar(Ahora, Origen).EsCorrecto);
        return pc;
    }

    private static void AfirmarAutorizada(Dispositivo pc, Guid id, byte relleno, ProteccionDeLlave proteccion, int versionAntes)
    {
        Assert.Equal(EstadoDePc.Activa, pc.Estado);
        Assert.Equal(id, pc.Id);
        Assert.Equal("Caja 1", pc.Nombre);
        Assert.Equal("caja", pc.Tipo);
        Assert.Equal(Empresa, pc.EmpresaId);
        Assert.Equal(Sucursal, pc.SucursalId);
        Assert.True(pc.UsaHuella);
        Assert.Equal(Huella(relleno).Bytes, pc.Huella); // la huella nueva, no la anterior (M-314-4)
        Assert.Equal(proteccion, pc.Proteccion);
        Assert.Equal(Ahora.AddHours(1), pc.ActivadaEn);
        Assert.Equal(versionAntes + 1, pc.Version);
    }

    [Fact]
    public void ADR_018_2_desde_pendiente_queda_activa_con_la_huella_y_el_mismo_id_nombre_y_tipo()
    {
        var pc = Pendiente();
        var id = pc.Id;

        var resultado = pc.AutorizarConHuella(Huella(7), ProteccionDeLlave.Tpm, Descripcion, Ahora.AddHours(1), Origen);

        Assert.True(resultado.EsCorrecto);
        AfirmarAutorizada(pc, id, 7, ProteccionDeLlave.Tpm, 1);
        Assert.Null(pc.ClavePublica);
        Assert.Equal("equipo", pc.NombreDeclarado);
        Assert.Equal("Edge 140", pc.Navegador);
        Assert.Equal("Windows", pc.Sistema);
    }

    [Fact]
    public void ADR_018_2_desde_activa_cambia_la_huella_por_la_nueva_y_conserva_la_identidad_de_la_PC()
    {
        var pc = ActivaConHuella(1);
        var id = pc.Id;
        var version = pc.Version;

        var resultado = pc.AutorizarConHuella(Huella(2), ProteccionDeLlave.Software, Descripcion, Ahora.AddHours(1), Origen);

        Assert.True(resultado.EsCorrecto);
        AfirmarAutorizada(pc, id, 2, ProteccionDeLlave.Software, version);
    }

    [Fact]
    public void ADR_018_2_desde_revocada_vuelve_activa_con_la_huella_nueva_y_el_mismo_id()
    {
        var pc = Revocada();
        var id = pc.Id;
        var version = pc.Version;

        var resultado = pc.AutorizarConHuella(Huella(3), ProteccionDeLlave.Tpm, Descripcion, Ahora.AddHours(1), Origen);

        Assert.True(resultado.EsCorrecto);
        AfirmarAutorizada(pc, id, 3, ProteccionDeLlave.Tpm, version);
    }

    [Fact]
    public void ADR_018_7_desde_suspendida_responde_transicion_invalida_y_no_cambia_nada()
    {
        var pc = ActivaConHuella(1);
        Assert.True(pc.Suspender(Ahora, Origen).EsCorrecto);
        var version = pc.Version;

        var resultado = pc.AutorizarConHuella(Huella(2), ProteccionDeLlave.Tpm, Descripcion, Ahora.AddHours(1), Origen);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal("syn.dispositivo.transicion_invalida", resultado.Error!.Codigo);
        Assert.Equal(EstadoDePc.Suspendida, pc.Estado);
        Assert.Equal(Huella(1).Bytes, pc.Huella);
        Assert.Equal(ProteccionDeLlave.Software, pc.Proteccion);
        Assert.Equal(version, pc.Version);
    }

    [Fact]
    public void AC_IT861b_6_una_PC_admite_proteccion_enclave_y_la_guarda_como_enclave()
    {
        var pc = ActivaConHuella(1);
        var version = pc.Version;

        var resultado = pc.AutorizarConHuella(Huella(4), ProteccionDeLlave.Enclave, Descripcion, Ahora.AddHours(1), Origen);

        Assert.True(resultado.EsCorrecto);
        AfirmarAutorizada(pc, pc.Id, 4, ProteccionDeLlave.Enclave, version);
        Assert.Equal("enclave", ProteccionDeLlaves.Nombre(pc.Proteccion!.Value));
    }

    [Theory]
    [InlineData("llavero")]
    [InlineData("Enclave")]
    [InlineData("enclave ")]
    public void AC_IT861b_7_llavero_y_variantes_de_enclave_no_son_un_nombre_de_proteccion(string nombre) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ProteccionDeLlaves.DeNombre(nombre));

    [Fact]
    public void ADR_018_1_una_PC_no_admite_proteccion_archivo_y_no_cambia_nada()
    {
        var pc = ActivaConHuella(1);
        var version = pc.Version;

        var resultado = pc.AutorizarConHuella(Huella(2), ProteccionDeLlave.Archivo, Descripcion, Ahora.AddHours(1), Origen);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal("syn.datos_invalidos", resultado.Error!.Codigo);
        Assert.Equal(Huella(1).Bytes, pc.Huella);
        Assert.Equal(ProteccionDeLlave.Software, pc.Proteccion);
        Assert.Equal(version, pc.Version);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(99)]
    public void ADR_018_1_una_proteccion_fuera_de_rango_es_error_de_dominio_y_no_una_excepcion(int valor)
    {
        var pc = Pendiente();

        var resultado = pc.AutorizarConHuella(Huella(2), (ProteccionDeLlave)valor, Descripcion, Ahora, Origen);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal("syn.datos_invalidos", resultado.Error!.Codigo);
        Assert.Equal(EstadoDePc.Pendiente, pc.Estado);
        Assert.Null(pc.Huella);
        Assert.Null(pc.Proteccion);
    }

    [Fact]
    public void ADR_018_2_autorizar_de_nuevo_una_activa_con_la_misma_huella_y_proteccion_no_cambia_ActivadaEn_ni_la_version()
    {
        var pc = ActivaConHuella(1);
        var activadaEn = pc.ActivadaEn;
        var version = pc.Version;

        var resultado = pc.AutorizarConHuella(Huella(1), ProteccionDeLlave.Software, new DescripcionDePc("otro", "Chrome", "Linux"), Ahora.AddHours(5), Origen);

        Assert.True(resultado.EsCorrecto);
        Assert.Equal(activadaEn, pc.ActivadaEn);
        Assert.Equal(version, pc.Version);
        Assert.Equal(Huella(1).Bytes, pc.Huella);
    }

    [Fact]
    public void ADR_018_2_la_misma_huella_con_otra_proteccion_si_es_un_cambio()
    {
        var pc = ActivaConHuella(1);
        var version = pc.Version;

        Assert.True(pc.AutorizarConHuella(Huella(1), ProteccionDeLlave.Tpm, Descripcion, Ahora.AddHours(1), Origen).EsCorrecto);

        Assert.Equal(ProteccionDeLlave.Tpm, pc.Proteccion);
        Assert.Equal(Ahora.AddHours(1), pc.ActivadaEn);
        Assert.Equal(version + 1, pc.Version);
    }

    [Fact]
    public void ADR_018_2_la_misma_huella_en_una_revocada_si_la_activa_de_nuevo()
    {
        var pc = Revocada();
        var huellaAnterior = pc.Huella;
        var version = pc.Version;

        Assert.True(pc.AutorizarConHuella(Huella(1), ProteccionDeLlave.Software, Descripcion, Ahora.AddHours(1), Origen).EsCorrecto);

        Assert.Equal(EstadoDePc.Activa, pc.Estado);
        Assert.Equal(version + 1, pc.Version);
        Assert.NotNull(huellaAnterior);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(64)]
    public void ADR_018_1_una_huella_de_otro_largo_no_se_crea(int largo)
    {
        Assert.Null(HuellaDeEquipo.Crear(new byte[largo]));
    }

    [Fact]
    public void ADR_018_1_una_huella_nula_no_se_crea_y_una_de_32_bytes_si_y_es_una_copia()
    {
        Assert.Null(HuellaDeEquipo.Crear(null));
        var origen = Enumerable.Repeat((byte)9, 32).ToArray();

        var huella = HuellaDeEquipo.Crear(origen)!;
        origen[0] = 0;
        huella.Bytes[1] = 0;

        Assert.Equal(Enumerable.Repeat((byte)9, 32).ToArray(), huella.Bytes);
        Assert.Equal(Huella(9), huella);
        Assert.NotEqual(Huella(8), huella);
    }

    [Fact]
    public void DEC_315_P3_autorizar_de_nuevo_conserva_la_clave_publica_del_metodo_anterior()
    {
        var pc = Pendiente();
        Assert.True(pc.Activar(Clave, Descripcion, Ahora, Origen).EsCorrecto);

        Assert.True(pc.AutorizarConHuella(Huella(4), ProteccionDeLlave.Software, Descripcion, Ahora, Origen).EsCorrecto);

        Assert.Equal(Clave.Jwk, pc.ClavePublica);
        Assert.Equal(Huella(4).Bytes, pc.Huella);
    }

    [Fact]
    public void ADR_018_11_una_PC_del_metodo_anterior_no_usa_huella()
    {
        var pc = Pendiente();
        Assert.True(pc.Activar(Clave, Descripcion, Ahora, Origen).EsCorrecto);

        Assert.False(pc.UsaHuella);
        Assert.Null(pc.Huella);
        Assert.Null(pc.Proteccion);
    }

    [Theory]
    [InlineData(ProteccionDeLlave.Tpm, "tpm")]
    [InlineData(ProteccionDeLlave.Software, "software")]
    [InlineData(ProteccionDeLlave.Archivo, "archivo")]
    [InlineData(ProteccionDeLlave.Enclave, "enclave")]
    public void ADR_018_1_la_proteccion_se_guarda_con_los_cuatro_nombres_de_la_base(ProteccionDeLlave proteccion, string nombre)
    {
        Assert.Equal(nombre, ProteccionDeLlaves.Nombre(proteccion));
        Assert.Equal(proteccion, ProteccionDeLlaves.DeNombre(nombre));
    }
}

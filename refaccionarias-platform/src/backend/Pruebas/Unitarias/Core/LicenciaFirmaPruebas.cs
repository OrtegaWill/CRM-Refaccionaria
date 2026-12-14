using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Core.Dominio.Licencias;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>IT-585 (SPEC-SYN-004 §6 y §9.1): formato, cadena raíz a emisión, llaves anuladas, organización y número.</summary>
public sealed class LicenciaFirmaPruebas : IDisposable
{
    private readonly LicenciaEmisorDePrueba _emisor = new();

    public void Dispose() => _emisor.Dispose();

    private VerificacionDeLicencia Verificar(string archivo, long? instalado = null, Guid? organizacion = null, string[]? anuladas = null) =>
        new VerificadorDeLicencia(_emisor.Raices).Verificar(
            archivo, new ContextoDeVerificacion(organizacion ?? LicenciaEmisorDePrueba.Organizacion, instalado, anuladas ?? []));

    [Fact]
    public void CP_SYN_103_una_licencia_bien_firmada_se_lee_completa()
    {
        var r = Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento()));

        Assert.True(r.EsValida, r.Explicacion);
        var licencia = r.Licencia!;
        Assert.Equal(7, licencia.Numero);
        Assert.Equal(LicenciaEmisorDePrueba.Organizacion, licencia.OrganizacionId);
        var derecho = Assert.Single(licencia.Derechos);
        Assert.Equal(new Derecho(TipoDeDerecho.Limite, "pcs", 5, new AlcanceDeDerecho(NivelDeAlcance.Organizacion, LicenciaEmisorDePrueba.Organizacion),
            ModalidadDeDerecho.Renta, new DateOnly(2026, 12, 15), new DateOnly(2027, 1, 14), 0), derecho);
        Assert.Equal("Llame a soporte", licencia.Contacto);
    }

    [Fact]
    public void CP_SYN_103_un_caracter_cambiado_en_el_documento_se_rechaza()
    {
        var archivo = _emisor.Archivo(LicenciaEmisorDePrueba.Documento());
        using var sobre = JsonDocument.Parse(archivo);
        var documento = Base64Url.DecodeFromChars(sobre.RootElement.GetProperty("documento").GetString());
        var alterado = Encoding.UTF8.GetString(documento).Replace("\"valor\":5", "\"valor\":9", StringComparison.Ordinal);
        Assert.NotEqual(Encoding.UTF8.GetString(documento), alterado);
        var otroArchivo = archivo.Replace(Base64Url.EncodeToString(documento), Base64Url.EncodeToString(Encoding.UTF8.GetBytes(alterado)), StringComparison.Ordinal);

        var r = Verificar(otroArchivo);

        Assert.False(r.EsValida);
        Assert.Equal(MotivoDeRechazo.NoValida, r.Motivo);
        Assert.Equal("core.licencia.no_valida", CodigosDeLicencia.De(r.Motivo!.Value));
        Assert.Contains("firma", r.Explicacion, StringComparison.Ordinal);
    }

    [Fact]
    public void CP_SYN_103_firmada_por_otra_llave_o_con_la_firma_cambiada_se_rechaza()
    {
        using var intrusa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.False(Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(), firmaDelDocumento: intrusa)).EsValida);

        var archivo = _emisor.Archivo(LicenciaEmisorDePrueba.Documento());
        using var sobre = JsonDocument.Parse(archivo);
        var firma = sobre.RootElement.GetProperty("firma").GetString()!;
        var bytes = Base64Url.DecodeFromChars(firma);
        bytes[10] ^= 0x01;
        Assert.False(Verificar(archivo.Replace(firma, Base64Url.EncodeToString(bytes), StringComparison.Ordinal)).EsValida);
    }

    [Fact]
    public void IT585_la_llave_de_emision_debe_estar_firmada_por_una_raiz_y_la_de_reserva_vale()
    {
        using var intrusa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var ajena = Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(), firmaDeLaLlave: intrusa));
        Assert.False(ajena.EsValida);
        Assert.Contains("raíz", ajena.Explicacion, StringComparison.Ordinal);

        Assert.True(Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(), firmaDeLaLlave: _emisor.Reserva)).EsValida);
        Assert.False(new VerificadorDeLicencia([]).Verificar(
            _emisor.Archivo(LicenciaEmisorDePrueba.Documento()), new ContextoDeVerificacion(LicenciaEmisorDePrueba.Organizacion, null, [])).EsValida);
    }

    [Fact]
    public void IT585_una_llave_de_emision_anulada_no_firma_aunque_la_lista_venga_con_la_licencia_o_ya_se_conozca()
    {
        var conLista = Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(), anuladas: [_emisor.LlaveId]));
        Assert.False(conLista.EsValida);
        Assert.Contains("anulada", conLista.Explicacion, StringComparison.Ordinal);

        Assert.False(Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento()), anuladas: [_emisor.LlaveId]).EsValida);
        Assert.True(Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(), anuladas: ["otra"])).EsValida);

        // La lista de anuladas solo la firma la raíz: una que firmó otro no se acepta.
        using var intrusa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.False(Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(), anuladas: ["otra"], firmaDeAnuladas: intrusa)).EsValida);
    }

    [Fact]
    public void IT585_la_lista_de_anuladas_con_formato_distinto_de_1_se_rechaza_aunque_la_firme_la_raiz()
    {
        var r = Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(), anuladas: ["otra"], formatoDeAnuladas: 2));

        Assert.False(r.EsValida);
        Assert.Contains("anuladas", r.Explicacion, StringComparison.Ordinal);
    }

    [Fact]
    public void IT585_una_llave_de_256_bits_que_no_es_P256_no_vale_como_raiz()
    {
        ECDsa otra;
        try
        {
            otra = ECDsa.Create(ECCurve.CreateFromValue("1.3.132.0.10")); // secp256k1
        }
        catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException)
        {
            return; // La plataforma (macOS) no conoce la curva: tampoco podría leer una llave de ella.
        }

        using (otra)
        {
            var r = new VerificadorDeLicencia([LicenciaEmisorDePrueba.Publica(otra)]).Verificar(
                _emisor.Archivo(LicenciaEmisorDePrueba.Documento(), firmaDeLaLlave: otra),
                new ContextoDeVerificacion(LicenciaEmisorDePrueba.Organizacion, null, []));

            Assert.Equal(256, otra.KeySize);
            Assert.False(r.EsValida);
            Assert.Contains("raíz", r.Explicacion, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void IT585_vale_lo_emitido_mientras_la_llave_era_valida_y_no_lo_emitido_fuera()
    {
        _emisor.LlaveHasta = LicenciaEmisorDePrueba.Emision.AddDays(1);
        Assert.True(Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento())).EsValida);

        var despues = Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(emitidaEn: LicenciaEmisorDePrueba.Emision.AddDays(2))));
        Assert.False(despues.EsValida);
        Assert.Contains("vigencia", despues.Explicacion, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(6, null, true)]
    [InlineData(6, 6L, true)]
    [InlineData(8, 7L, true)]
    [InlineData(7, 7L, true)]
    [InlineData(6, 7L, false)]
    public void CP_SYN_104_el_numero_solo_sube(long numero, long? instalado, bool valida)
    {
        var r = Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(numero)), instalado);

        Assert.Equal(valida, r.EsValida);
        if (!valida)
        {
            Assert.Equal(MotivoDeRechazo.NumeroAnterior, r.Motivo);
            Assert.Equal("core.licencia.numero_anterior", CodigosDeLicencia.De(r.Motivo!.Value));
        }
    }

    [Fact]
    public void CP_SYN_108_una_licencia_de_otra_organizacion_se_rechaza()
    {
        var r = Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(organizacion: Guid.Parse("0e000000-0000-0000-0000-000000000586"))));

        Assert.False(r.EsValida);
        Assert.Equal(MotivoDeRechazo.NoValida, r.Motivo);
        Assert.Contains("otra organización", r.Explicacion, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no es json")]
    [InlineData("[]")]
    [InlineData("{\"documento\":\"e30\",\"firma\":\"AAAA\"}")]
    public void IT585_un_archivo_danado_se_rechaza_sin_excepcion(string archivo) =>
        Assert.Equal(MotivoDeRechazo.NoValida, Verificar(archivo).Motivo);

    [Fact]
    public void IT585_formato_distinto_de_1_o_derecho_invalido_se_rechazan_aunque_esten_firmados()
    {
        Assert.Contains("formato", Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(formato: 2))).Explicacion, StringComparison.Ordinal);

        var sinGracia = "[{\"tipo\":\"modulo\",\"codigo\":\"ven\",\"alcance\":{\"nivel\":\"organizacion\",\"id\":\"" + LicenciaEmisorDePrueba.Organizacion
            + "\"},\"modalidad\":\"renta\",\"desde\":\"2026-12-15\"}]";
        Assert.Contains("derecho 1", Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(derechos: sinGracia))).Explicacion, StringComparison.Ordinal);

        var alReves = "[{\"tipo\":\"modulo\",\"codigo\":\"ven\",\"alcance\":{\"nivel\":\"organizacion\",\"id\":\"" + LicenciaEmisorDePrueba.Organizacion
            + "\"},\"modalidad\":\"renta\",\"desde\":\"2026-12-15\",\"hasta\":\"2026-12-01\",\"graciaDias\":0}]";
        Assert.False(Verificar(_emisor.Archivo(LicenciaEmisorDePrueba.Documento(derechos: alReves))).EsValida);
    }
}

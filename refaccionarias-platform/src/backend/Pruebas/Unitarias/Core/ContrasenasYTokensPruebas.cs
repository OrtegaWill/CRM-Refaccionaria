using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>
/// Derivación de contraseñas (BR-CORE-010, PS-08, IT-005 P3) y tokens opacos (IT-005 P2). Las iteraciones son bajas
/// a propósito: la derivación real usa la configuración, y estas pruebas ejercitan el mismo código.
/// </summary>
public sealed class ContrasenasYTokensPruebas
{
    private const int Iteraciones = 1000;
    private const string Contrasena = "contrasena-ficticia-123";

    // ---- contraseñas ----

    [Fact]
    public void PS_08_una_contrasena_correcta_se_verifica_y_una_incorrecta_no()
    {
        var guardado = DerivacionDeContrasena.Derivar(Contrasena, Iteraciones);

        Assert.True(DerivacionDeContrasena.Verificar(Contrasena, guardado));
        Assert.False(DerivacionDeContrasena.Verificar(Contrasena + "x", guardado));
        Assert.False(DerivacionDeContrasena.Verificar(string.Empty, guardado));
        Assert.False(DerivacionDeContrasena.Verificar(Contrasena.ToUpperInvariant(), guardado));
    }

    [Fact]
    public void PS_08_el_texto_guardado_lleva_algoritmo_iteraciones_y_sal_y_no_contiene_la_contrasena()
    {
        var guardado = DerivacionDeContrasena.Derivar(Contrasena, 1234);

        var campos = guardado.Split('$');
        Assert.Equal(["PBKDF2-SHA256", "1234"], campos[..2]);
        Assert.Equal(DerivacionDeContrasena.LongitudSal, Convert.FromBase64String(campos[2]).Length);
        Assert.Equal(DerivacionDeContrasena.LongitudDerivacion, Convert.FromBase64String(campos[3]).Length);
        Assert.DoesNotContain(Contrasena, guardado, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(Contrasena)), guardado, StringComparison.Ordinal);
        Assert.Equal(1234, DerivacionDeContrasena.IteracionesGuardadas(guardado));
    }

    [Fact]
    public void PS_08_la_misma_contrasena_deriva_siempre_a_un_texto_distinto_por_la_sal()
    {
        var textos = Enumerable.Range(0, 20).Select(_ => DerivacionDeContrasena.Derivar(Contrasena, Iteraciones)).ToList();

        Assert.Equal(20, textos.Distinct().Count());
        Assert.Equal(20, textos.Select(t => t.Split('$')[2]).Distinct().Count());
        Assert.All(textos, t => Assert.True(DerivacionDeContrasena.Verificar(Contrasena, t)));
    }

    [Fact]
    public void PS_08_la_derivacion_coincide_con_un_vector_de_prueba_conocido_de_pbkdf2_hmac_sha256()
    {
        // Vector publicado: contraseña "password", sal "salt", una iteración, 32 bytes.
        const string Esperado = "120fb6cffcf8b32c43e7225256c4f837a86548c92ccc35480805987cb70be17b";
        var guardado = string.Join(
            '$', "PBKDF2-SHA256", "1", Convert.ToBase64String("salt"u8.ToArray()), Convert.ToBase64String(Convert.FromHexString(Esperado)));

        Assert.True(DerivacionDeContrasena.Verificar("password", guardado));
        Assert.False(DerivacionDeContrasena.Verificar("Password", guardado));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("texto-plano")]
    [InlineData("PBKDF2-SHA256$1000$AAAA")]
    [InlineData("PBKDF2-SHA1$1000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("PBKDF2-SHA256$0$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("PBKDF2-SHA256$-5$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("PBKDF2-SHA256$99999999999$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("PBKDF2-SHA256$1000$no-es-base64$AAAA")]
    [InlineData("PBKDF2-SHA256$1000$$")]
    public void Un_texto_guardado_con_otra_forma_nunca_coincide(string? guardado)
    {
        Assert.False(DerivacionDeContrasena.Verificar(Contrasena, guardado));
        Assert.Null(DerivacionDeContrasena.IteracionesGuardadas(guardado));
    }

    [Fact]
    public void Una_contrasena_derivada_con_otras_iteraciones_sigue_verificandose_con_las_suyas()
    {
        var vieja = DerivacionDeContrasena.Derivar(Contrasena, 1000);
        var nueva = DerivacionDeContrasena.Derivar(Contrasena, 2000);

        Assert.True(DerivacionDeContrasena.Verificar(Contrasena, vieja));
        Assert.True(DerivacionDeContrasena.Verificar(Contrasena, nueva));
        Assert.Equal(1000, DerivacionDeContrasena.IteracionesGuardadas(vieja));
    }

    [Fact]
    public void Verificar_contra_nadie_siempre_es_falso_y_gasta_una_derivacion_completa()
    {
        // P3: si el usuario no existe se deriva de todos modos. Lo que se protege es que el relleno NO se salte la derivación:
        // sin ella costaría casi cero. Por eso solo se exige una cota inferior (la mitad de una verificación real), nunca una
        // superior: la carga de la máquina solo puede inflar un tiempo, no abaratarlo. Se alternan las dos medidas y se toma el
        // mejor de varias repeticiones de cada una, que es lo menos sensible al ruido de otras pruebas en paralelo.
        const int Muchas = 200_000;
        const int Repeticiones = 7;
        var guardado = DerivacionDeContrasena.Derivar(Contrasena, Muchas);

        Assert.False(DerivacionDeContrasena.VerificarContraNadie(Contrasena, Muchas));

        var real = double.MaxValue;
        var relleno = double.MaxValue;
        for (var i = 0; i < Repeticiones; i++)
        {
            real = Math.Min(real, Medir(() => DerivacionDeContrasena.Verificar("otra-contrasena", guardado)));
            relleno = Math.Min(relleno, Medir(() => DerivacionDeContrasena.VerificarContraNadie("otra-contrasena", Muchas)));
        }

        Assert.True(relleno >= real * 0.5, $"El relleno tardó {relleno:F2} ms y una verificación real {real:F2} ms: el relleno no está derivando.");
    }

    private static double Medir(Action accion)
    {
        var inicio = Stopwatch.GetTimestamp();
        accion();
        return Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
    }

    [Theory]
    [InlineData(null, 10, 1)]
    [InlineData("", 10, 1)]
    [InlineData("corta", 10, 1)]
    [InlineData("123456789", 10, 1)]
    public void P7_una_contrasena_mas_corta_que_el_minimo_se_rechaza(string? contrasena, int minimo, int errores)
    {
        var lista = new List<Plataforma.Compartido.DetalleError>();

        PoliticaDeContrasena.Validar("contrasena", contrasena, minimo, lista);

        Assert.Equal(errores, lista.Count);
        Assert.Equal("contrasena", lista[0].Campo);
    }

    [Fact]
    public void P7_el_minimo_es_configurable_y_hay_un_maximo_para_no_derivar_textos_enormes()
    {
        var lista = new List<Plataforma.Compartido.DetalleError>();

        PoliticaDeContrasena.Validar("c", "1234567890", 10, lista);
        PoliticaDeContrasena.Validar("c", "12345678", 8, lista);
        Assert.Empty(lista);

        PoliticaDeContrasena.Validar("c", new string('x', PoliticaDeContrasena.LongitudMaxima + 1), 10, lista);
        Assert.Single(lista);
    }

    // ---- tokens ----

    [Fact]
    public void P2_un_token_son_32_bytes_en_base64_para_url_y_se_guarda_solo_su_resumen_sha256()
    {
        var (token, resumen) = TokenOpaco.Generar();

        Assert.Equal(TokenOpaco.LongitudTexto, token.Length);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), resumen);
        Assert.Equal(32, resumen.Length);
        Assert.True(TokenOpaco.TieneForma(token));
        Assert.Equal(resumen, TokenOpaco.Resumir(token));
    }

    [Fact]
    public void P2_los_tokens_no_se_repiten()
    {
        var tokens = Enumerable.Range(0, 2000).Select(_ => TokenOpaco.Generar().Token).ToHashSet();

        Assert.Equal(2000, tokens.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("corto")]
    [InlineData("%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Lo_que_no_puede_ser_un_token_se_descarta_antes_de_tocar_la_base(string? texto)
    {
        Assert.False(TokenOpaco.TieneForma(texto));
    }
}

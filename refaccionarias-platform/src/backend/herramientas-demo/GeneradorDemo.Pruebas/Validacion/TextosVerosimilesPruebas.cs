using System.IO.Compression;
using Plataforma.Herramientas.GeneradorDemo.Validacion;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// IT-718 (D3 a D7): las listas de <c>Datos/*.json</c> sin base de datos. Nombres de persona únicos y fuera de la lista de vetados, localidades con
/// código postal que existe en el catálogo del SAT, y listas de textos del taller y del catálogo con la variedad que pide la ficha.
/// IT-720 (DEC-291): RFC y teléfonos de <see cref="DatosVerosimiles"/>. Literales propios (L4).
/// </summary>
public sealed class TextosVerosimilesPruebas
{
    /// <summary>Nombres que no pueden aparecer: el que se quitó de la lista por parecer real, y figuras públicas.</summary>
    private static readonly string[] Vetados =
    [
        "Lorena Bautista Carrillo", "Carlos Slim Helú", "Andrés Manuel López Obrador", "Claudia Sheinbaum Pardo", "Luis Miguel Gallego Basteri",
    ];

    private static IEnumerable<string> NombresGenerados(int semilla) =>
        Enumerable.Range(0, 40).Select(n => MaestrosDeTerceros.NombreDePersona(n, semilla))
            .Concat(Enumerable.Range(500, 20).Select(n => MaestrosDeTerceros.NombreDePersona(n, semilla)))
            .Concat(Enumerable.Range(600, 20).Select(n => MaestrosDeTerceros.NombreDePersona(n, semilla)))
            .Concat(Enumerable.Range(1000, 260).Select(n => MaestrosDeTerceros.NombreDePersona(n, semilla)));

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(2026)]
    public void IT718_6_Los_nombres_completos_son_unicos_y_ninguno_esta_vetado(int semilla)
    {
        var personal = DatosDeLaDemo.Actual.Personal().Select(p => p.Nombre);
        var todos = NombresGenerados(semilla).Concat(personal).ToList();
        Assert.Equal(todos.Count, todos.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Empty(todos.Intersect(Vetados, StringComparer.OrdinalIgnoreCase));
        Assert.DoesNotContain(todos, n => n.Contains("demo", StringComparison.OrdinalIgnoreCase) || n.Contains("ejemplo", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void IT718_6_Las_listas_traen_la_variedad_pedida()
    {
        var t = DatosDeLaDemo.Actual;
        Assert.True(t.ListaDeTerceros("nombresDePila").Length >= 30);
        Assert.True(t.ListaDeTerceros("apellidos").Length >= 40);
        Assert.True(t.ListaDeTerceros("puestos").Length >= 8);
        Assert.True(t.ListaDeTerceros("clientesMorales").Length >= 20);
        Assert.True(NombresGenerados(1).Select(n => n).Distinct().Count() >= 40);
        // D7: textos del taller con variedad.
        Assert.True(t.Lista("taller.hallazgo").Length >= 12);
        Assert.True(t.Lista("taller.motivos").Length >= 12);
        foreach (var lista in new[] { "taller.sintomas", "taller.calidad", "taller.terminado", "taller.pausa" })
        {
            Assert.True(t.Lista(lista).Length >= 6, lista);
        }
    }

    [Fact]
    public void IT718_1_Los_accesos_son_inicial_y_apellido_sin_demo_y_hay_cuatro_mecanicos()
    {
        var personal = DatosDeLaDemo.Actual.Personal();
        Assert.Equal(15, personal.Count);
        Assert.Equal(personal.Count, personal.Select(p => p.Acceso).Distinct().Count());
        Assert.All(personal, p => Assert.Matches("^[a-z]{4,20}$", p.Acceso));
        Assert.DoesNotContain(personal, p => p.Acceso.Contains("demo", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("relizondo", DatosDeLaDemo.Actual.Acceso("demo.admin"));
        Assert.Equal(1, personal.Count(p => p.Desactivado));
        Assert.Equal(4, personal.Count(p => p.Rol == "Mecánico"));
        Assert.Equal(MaestrosDeTaller.Mecanicos.Length, personal.Count(p => p.Rol == "Mecánico"));
        // Inicial del nombre de pila.
        Assert.All(personal, p => Assert.Equal(p.Acceso[0], char.ToLowerInvariant(p.Nombre[0])));
    }

    private static string RutaDelZip()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidata = Path.Combine(d.FullName, "instalador", "catalogos", "catalogos-sat.zip");
            if (File.Exists(candidata))
            {
                return candidata;
            }
        }

        throw new InvalidOperationException("No se encontró instalador/catalogos/catalogos-sat.zip.");
    }

    /// <summary>Estado por los dos primeros dígitos del código postal (el SAT publica el estado por clave, no por nombre; esta tabla es de la prueba).</summary>
    private static readonly Dictionary<string, string[]> PrefijosPorEstado = new()
    {
        ["Aguascalientes"] = ["20"],
        ["Coahuila"] = ["25", "26", "27"],
        ["Guanajuato"] = ["36", "37", "38"],
        ["Hidalgo"] = ["42", "43"],
        ["Jalisco"] = ["44", "45", "46", "47", "48", "49"],
        ["México"] = ["50", "51", "52", "53", "54", "55", "56", "57"],
        ["Nuevo León"] = ["64", "65", "66", "67"],
        ["Querétaro"] = ["76"],
        ["San Luis Potosí"] = ["78", "79"],
    };

    [Fact]
    public void IT718_3_Cada_localidad_es_real_su_codigo_postal_esta_en_el_catalogo_del_SAT_y_coincide_con_su_estado()
    {
        var localidades = DatosDeLaDemo.Actual.Terceros.GetProperty("localidades").EnumerateArray().ToList();
        Assert.True(localidades.Count >= 8);
        using var zip = ZipFile.OpenRead(RutaDelZip());
        using var lector = new StreamReader(zip.GetEntry("c_CodigoPostal.csv")!.Open());
        var existentes = new HashSet<string>(StringComparer.Ordinal);
        for (var linea = lector.ReadLine(); linea is not null; linea = lector.ReadLine())
        {
            var clave = linea.Split(',')[0].Trim('"');
            if (clave.Length == 5)
            {
                existentes.Add(clave);
            }
        }

        foreach (var l in localidades)
        {
            var cp = l.GetProperty("cp").GetString()!;
            var estado = l.GetProperty("estado").GetString()!;
            Assert.Contains(cp, existentes);
            Assert.True(PrefijosPorEstado.TryGetValue(estado, out var prefijos), "estado sin prefijos en la prueba: " + estado);
            Assert.Contains(cp[..2], prefijos!);
            Assert.DoesNotContain("ejemplo", l.GetProperty("municipio").GetString()!, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual("00000", cp);
        }
    }

    [Fact]
    public void IT718_4_Cada_plantilla_del_catalogo_trae_detalles_y_ninguno_dice_prueba_ni_ficticio()
    {
        var c = DatosDeLaDemo.Actual.Catalogo;
        var plantillas = c.GetProperty("familias").EnumerateArray().SelectMany(f => f.GetProperty("plantillas").EnumerateArray()).Concat(c.GetProperty("altoValor").EnumerateArray()).ToList();
        Assert.True(plantillas.Count >= 67);
        foreach (var p in plantillas)
        {
            var detalles = p.GetProperty("detalles").EnumerateArray().Select(x => x.GetString()!).ToList();
            Assert.True(detalles.Count >= 3, p.GetProperty("base").GetString());
            Assert.DoesNotContain(detalles, d => d.Contains("prueba", StringComparison.OrdinalIgnoreCase) || d.Contains("ficticio", StringComparison.OrdinalIgnoreCase) || d.Contains("ejemplo", StringComparison.OrdinalIgnoreCase));
        }
    }

    private static readonly int[] Semillas = [1, 7, 2026];

    [Fact]
    public void IT720_RFC_El_digito_verificador_sigue_el_modulo_11_del_SAT()
    {
        // El emisor y los receptores de prueba del SAT (Datos/terceros.json) traen dígito válido: validan el algoritmo, de 12 y de 13.
        var fiscal = DatosDeLaDemo.Actual.Terceros.GetProperty("fiscal");
        var delSat = fiscal.GetProperty("receptores").EnumerateArray().Select(r => r.GetProperty("rfc").GetString()!).Append(fiscal.GetProperty("emisor").GetProperty("rfc").GetString()!).ToList();
        Assert.Contains(delSat, r => r.Length == 12);
        Assert.Contains(delSat, r => r.Length == 13);
        Assert.All(delSat, r => Assert.True(DatosVerosimiles.TieneDigitoValido(r), r));
        Assert.All(delSat, r => Assert.False(DatosVerosimiles.TieneDigitoValido(r[..^1] + (r[^1] == '5' ? '6' : '5')), r));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(2026)]
    public void IT720_RFC_Estructura_valida_digito_incorrecto_y_unicos(int semilla)
    {
        var moral = Enumerable.Range(0, 300).Select(n => DatosVerosimiles.Rfc(true, n, semilla)).ToList();
        var fisica = Enumerable.Range(0, 300).Select(n => DatosVerosimiles.Rfc(false, n, semilla)).ToList();
        Assert.All(moral, r => Assert.Equal(12, r.Length));
        Assert.All(fisica, r => Assert.Equal(13, r.Length));
        Assert.All(moral.Concat(fisica), r =>
        {
            Assert.True(DatosVerosimiles.EsEstructuraValida(r), r);
            Assert.False(DatosVerosimiles.TieneDigitoValido(r), r);
            Assert.NotEqual("XAXX010101000", r);
            Assert.DoesNotContain("XAXX", r, StringComparison.Ordinal);
        });
        var todos = moral.Concat(fisica).ToList();
        Assert.Equal(todos.Count, todos.Distinct().Count());
    }

    [Fact]
    public void IT720_RFC_Misma_semilla_mismos_valores_y_otra_semilla_otros()
    {
        Assert.Equal(DatosVerosimiles.Rfc(true, 12, 7), DatosVerosimiles.Rfc(true, 12, 7));
        Assert.Equal(DatosVerosimiles.Telefono(12, 7), DatosVerosimiles.Telefono(12, 7));
        Assert.NotEqual(DatosVerosimiles.Rfc(true, 12, 7), DatosVerosimiles.Rfc(true, 12, 8));
        Assert.NotEqual(DatosVerosimiles.Telefono(12, 7), DatosVerosimiles.Telefono(12, 8));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(2026)]
    public void IT720_TEL_Diez_digitos_local_que_empieza_en_cero_sin_cinco_ceros_y_unicos(int semilla)
    {
        var telefonos = Enumerable.Range(0, 1500).Select(n => DatosVerosimiles.Telefono(n, semilla)).ToList();
        Assert.All(telefonos, t =>
        {
            Assert.Matches("^[0-9]{10}$", t);
            Assert.Equal('0', t[3]);
            Assert.False(t.StartsWith("0000", StringComparison.Ordinal), t);
            Assert.DoesNotContain("00000", t, StringComparison.Ordinal);
            Assert.DoesNotMatch(ReglasDeConsistencia.PatronDeTelefonoDeCeros, t);
        });
        Assert.Equal(telefonos.Count, telefonos.Distinct().Count());
    }

    [Fact]
    public void IT720_RC16_Delatan_el_generico_y_el_digito_valido_pero_no_el_incorrecto_ni_los_del_sat()
    {
        var delSat = new HashSet<string> { "AAA010101AAA" };
        var valido = "AAA010101AA" + DatosVerosimiles.DigitoVerificador("AAA010101AA");
        Assert.True(DatosVerosimiles.TieneDigitoValido(valido));
        var incorrecto = DatosVerosimiles.Rfc(true, 3, 1);
        Assert.Equal(0, DatosVerosimiles.CuantosDelatan([incorrecto, DatosVerosimiles.Rfc(false, 3, 1)], delSat));
        Assert.Equal(1, DatosVerosimiles.CuantosDelatan([incorrecto, "XAXX010101000"], delSat));
        Assert.Equal(1, DatosVerosimiles.CuantosDelatan([incorrecto, valido], delSat));
        Assert.Equal(0, DatosVerosimiles.CuantosDelatan([valido], new HashSet<string> { valido }));
        Assert.True(Validador.TelefonosVerosimiles);
    }
}

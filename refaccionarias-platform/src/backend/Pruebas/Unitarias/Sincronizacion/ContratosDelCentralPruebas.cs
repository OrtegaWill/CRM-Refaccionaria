using System.Xml.Linq;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Sincronizacion;

/// <summary>IT-406 (SYN-01), criterios 2 y 11: contratos de §7.2 congelados, fronteras del central y cliente del enlace solo HTTPS. Literales propios (L4).</summary>
public sealed class ContratosDelCentralPruebas
{
    private static string Backend()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Plataforma.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("No se encontró Plataforma.sln.");
    }

    private static string[] Miembros(Type tipo) =>
        [.. tipo.GetMembers().Select(m => m.MemberType == System.Reflection.MemberTypes.Method
                ? $"{((System.Reflection.MethodInfo)m).ReturnType.Name} {m.Name}({string.Join(", ", ((System.Reflection.MethodInfo)m).GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})"
                : $"{m.MemberType} {m.Name}")
            .Order(StringComparer.Ordinal)];

    [Fact]
    public void IT406_2_los_miembros_de_las_cinco_interfaces_son_los_de_la_especificacion()
    {
        Assert.Equal(
            ["IReadOnlyList`1 Claves(SobreDeEvento sobre)", "IReadOnlyList`1 get_Tipos()", "IReadOnlyList`1 get_Versiones()", "Property Tipos", "Property Versiones", "Task`1 AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)"],
            Miembros(typeof(IAplicadorDeEvento)));
        Assert.Equal(
            ["Int32 get_DeVersion()", "Property DeVersion", "Property Tipo", "String Convertir(String datos)", "String get_Tipo()"],
            Miembros(typeof(IConversorDeEvento)));
        Assert.Equal(
            ["Property Ambito", "String get_Ambito()", "Task ActivarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)", "Task`1 ExportarAsync(Guid empresaId, CancellationToken cancelacion)", "Task`1 ValidarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)"],
            Miembros(typeof(ISeccionDeVersion)));
        Assert.Equal(
            ["IAsyncEnumerable`1 ExportarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)", "Property Modulo", "String get_Modulo()", "Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)", "Task`1 TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)"],
            Miembros(typeof(IExportadorDeLineaBase)));
        Assert.Equal(
            ["Property Tipo", "String get_Tipo()", "Task`1 EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)"],
            Miembros(typeof(IOrdenDelCentral)));
    }

    [Fact]
    public void IT406_2_el_sobre_lleva_epoca_y_operacion_y_la_aplicacion_tiene_cuatro_resultados()
    {
        Assert.Equal(
            ["Id", "Tipo", "Version", "OrganizacionId", "EmpresaId", "SucursalId", "DispositivoId", "UsuarioId", "OperacionId", "Epoca", "Secuencia", "Ocurrio", "Datos"],
            typeof(SobreDeEvento).GetConstructors().Single().GetParameters().Select(p => p.Name));
        Assert.Equal(["Aplicado", "Falta", "OtraEmpresa", "Error"], Enum.GetNames<TipoDeAplicacion>());
    }

    [Fact]
    public void IT406_2_el_central_no_referencia_la_sucursal_ni_un_modulo_a_un_anfitrion_ni_core_contratos_a_un_modulo()
    {
        var raiz = Backend();
        static IEnumerable<string> Referencias(string csproj) =>
            XDocument.Load(csproj).Descendants("ProjectReference").Select(r => Path.GetFileName((string)r.Attribute("Include")!));

        Assert.True(File.Exists(Path.Combine(raiz, "Anfitrion.Central", "Plataforma.Anfitrion.Central.csproj")));
        Assert.DoesNotContain("Plataforma.Anfitrion.Sucursal.csproj", Referencias(Path.Combine(raiz, "Anfitrion.Central", "Plataforma.Anfitrion.Central.csproj")));
        foreach (var csproj in Directory.EnumerateFiles(Path.Combine(raiz, "Modulos"), "*.csproj", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain(Referencias(csproj), r => r.StartsWith("Plataforma.Anfitrion.", StringComparison.Ordinal));
        }

        Assert.Equal(["Plataforma.Compartido.csproj"], Referencias(Path.Combine(raiz, "Modulos", "Core", "Core.Contratos", "Plataforma.Core.Contratos.csproj")));
        Assert.DoesNotContain("using Plataforma.", File.ReadAllText(Path.Combine(raiz, "Modulos", "Core", "Core.Contratos", "Sincronizacion.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void IT406_11_ningun_codigo_de_sincronizacion_ni_del_central_ignora_el_certificado()
    {
        var raiz = Backend();
        var fuentes = Directory.EnumerateFiles(Path.Combine(raiz, "Modulos", "Sincronizacion"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(raiz, "Anfitrion.Central"), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        Assert.Contains(fuentes, f => File.ReadAllText(f).Contains("class ClienteDelCentral", StringComparison.Ordinal));
        foreach (var fuente in fuentes)
        {
            var texto = File.ReadAllText(fuente);
            Assert.DoesNotContain("ServerCertificateCustomValidationCallback", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("RemoteCertificateValidationCallback", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("DangerousAcceptAnyServerCertificateValidator", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("VerificationFlags", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("AllowUnknownCertificateAuthority", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("VerificationTime", texto, StringComparison.Ordinal);
            // La única opción TLS permitida: acota en qué autoridades se confía, no salta la validación (IT-1265).
            Assert.DoesNotContain("SslOptions", texto.Replace("SslOptions.CertificateChainPolicy", "", StringComparison.Ordinal), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("http://central.prueba.invalid")]
    [InlineData("ftp://central.prueba.invalid")]
    [InlineData("central.prueba.invalid")]
    [InlineData("")]
    public async Task IT406_11_una_url_que_no_es_https_se_rechaza_antes_de_llamar(string url)
    {
        var cliente = new ClienteQueCuenta();
        var resultado = await new EnlazarSucursal(null!, cliente, null!, null!, null!).EjecutarAsync(url, "12345678", CancellationToken.None);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal("syn.enlace.url_no_segura", resultado.Error!.Codigo);
        Assert.Equal(0, cliente.Llamadas);
    }

    private sealed class ClienteQueCuenta : IClienteDelCentral
    {
        public int Llamadas { get; private set; }

        public Task<RespuestaDeAltaDelCentral> AltaAsync(Uri central, PeticionDeAltaAlCentral peticion, CancellationToken cancelacion)
        {
            Llamadas++;
            return Task.FromResult(new RespuestaDeAltaDelCentral(null, 500, null));
        }

        public Task<RespuestaDelCentral> LlamarAsync(Uri central, string ruta, string? token, string cuerpoJson, CancellationToken cancelacion)
        {
            Llamadas++;
            throw new InvalidOperationException("Esta prueba no debe llamar al central.");
        }
    }
}

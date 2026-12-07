using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// AC-SYN-03 (FR-SYN-002, NFR-DIS-01): enrolar sin internet. La prueba no corta la red de la máquina: comprueba que el enrolamiento lo resuelve entero el servidor de la
/// sucursal con su base. Todo cliente HTTP creado por la fábrica falla y se cuenta, y los ensamblados de SYN no referencian clientes de red. Datos ficticios.
/// </summary>
public sealed class ActivacionSinInternetPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed class Salidas
    {
        public int Intentos;
    }

    private sealed class SinInternet(Salidas salidas) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref salidas.Intentos);
            throw new HttpRequestException("Sin internet (prueba AC-SYN-03).");
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_03_sin_internet_el_administrador_genera_el_codigo_y_la_terminal_queda_activa()
    {
        var salidas = new Salidas();
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, servicios: s => s.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => new SinInternet(salidas))));
        var token = await e.AdministradorAsync();

        using var pc = await e.NuevaPcActivaAsync(token, "Caja sin internet");

        var registrada = await e.ObtenerAsync(EscenarioSincronizacion.RutaDe(pc.Id.ToString()), token);
        Assert.Equal("activa", registrada.Propiedad("estado"));
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarConPcAsync("ana", await e.PruebaAsync(pc), pc.Id.ToString());
        Assert.True(sesion.Estado == HttpStatusCode.OK, "AC-SYN-03: " + sesion.Texto);
        Assert.Equal(0, salidas.Intentos);

        var ensamblados = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name!.StartsWith("Plataforma.Sincronizacion.", StringComparison.Ordinal)).ToList();
        Assert.True(ensamblados.Count >= 3, "AC-SYN-03: no se cargaron los ensamblados de SYN");
        string[] deRed = ["System.Net.Http", "System.Net.Sockets", "System.Net.NameResolution", "System.Net.Mail"];

        // AC-SYN-03 precisado (DEC-240): el enrolamiento de PC (SPEC-SYN-001) no usa red. El enlace con el central (SPEC-SYN-002 §7) es HTTPS por
        // definición y vive solo en Infraestructura; ahí la red la usan únicamente los tipos del cliente del enlace, y la activación de PC no los conoce.
        const string Infraestructura = "Plataforma.Sincronizacion.Infraestructura";
        Assert.Empty(ensamblados.Where(a => a.GetName().Name != Infraestructura)
            .SelectMany(a => a.GetReferencedAssemblies().Where(r => deRed.Contains(r.Name)).Select(r => $"{a.GetName().Name} -> {r.Name}")));
        var infraestructura = ensamblados.Single(a => a.GetName().Name == Infraestructura);
        Assert.Equal(
            ["ClienteDelCentral", "IManejadorDelCentral", "ManejadorDelCentral"],
            infraestructura.GetTypes().Where(t => TiposQueUsa(t).Any(u => deRed.Contains(u.Assembly.GetName().Name))).Select(Externo).Distinct().Order(StringComparer.Ordinal));

        var aplicacion = ensamblados.Single(a => a.GetName().Name == "Plataforma.Sincronizacion.Aplicacion");
        string[] delEnlace = ["IClienteDelCentral", "IManejadorDelCentral", "ClienteDelCentral", "ManejadorDelCentral", "EnlazarSucursal", "IAlmacenDeClaveDelEnlace"];
        string[] deActivacion = ["ActivarDispositivo", "EmitirDesafio", "VerificadorDePosesion", "IdentificarDispositivo", "GenerarCodigoDeLaPrimeraPc"];
        foreach (var nombre in deActivacion)
        {
            var tipo = aplicacion.GetTypes().Single(t => t.Name == nombre);
            Assert.DoesNotContain(TiposQueUsa(tipo).Select(u => u.Name), delEnlace.Contains);
        }
    }

    private const System.Reflection.BindingFlags Todo =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;

    /// <summary>El tipo que declara a <paramref name="tipo"/> en el nivel de arriba (las máquinas de estado async cuentan para su método).</summary>
    private static string Externo(Type tipo) => tipo.DeclaringType is { } d ? Externo(d) : tipo.Name;

    /// <summary>Los tipos que usa un tipo en su firma, sus campos (también los de sus máquinas de estado), sus constructores, métodos y variables locales.</summary>
    private static IEnumerable<Type> TiposQueUsa(Type tipo)
    {
        IEnumerable<Type> Desplegar(Type t) => t.IsGenericType ? t.GetGenericArguments().SelectMany(Desplegar).Prepend(t) : t.HasElementType ? Desplegar(t.GetElementType()!) : [t];
        var metodos = tipo.GetMethods(Todo).Cast<System.Reflection.MethodBase>().Concat(tipo.GetConstructors(Todo)).ToList();
        return new[] { tipo.BaseType }.OfType<Type>()
            .Concat(tipo.GetInterfaces())
            .Concat(tipo.GetFields(Todo).Select(f => f.FieldType))
            .Concat(tipo.GetProperties(Todo).Select(p => p.PropertyType))
            .Concat(metodos.SelectMany(m => m.GetParameters().Select(p => p.ParameterType)))
            .Concat(metodos.OfType<System.Reflection.MethodInfo>().Select(m => m.ReturnType))
            .Concat(metodos.SelectMany(m => m.GetMethodBody()?.LocalVariables.Select(v => v.LocalType) ?? []))
            .Concat(tipo.GetNestedTypes(Todo).SelectMany(TiposQueUsa))
            .SelectMany(Desplegar);
    }
}

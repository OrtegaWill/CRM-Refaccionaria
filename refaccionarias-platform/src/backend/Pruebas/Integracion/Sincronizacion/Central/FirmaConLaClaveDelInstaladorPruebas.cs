using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// Prueba solo en Linux: en Windows se omite con su motivo (la cadena de claves de los instaladores de Linux usa <c>openssl</c> y <c>bash</c>).
/// En Linux no se omite nunca: si faltan <c>openssl</c> o <c>bash</c>, la prueba falla.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class HechoEnLinuxAttribute : FactAttribute
{
    public HechoEnLinuxAttribute()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            Skip = "la cadena de claves de los instaladores de Linux se prueba en Linux";
        }
    }
}

/// <summary>
/// IT-1202 (SPEC-INS-002 §7 CA-4; SPEC-SYN-002 §8.5): una sucursal activa una versión firmada por el central con la clave que generan los
/// instaladores, no con una clave de .NET. La privada y la pública salen de los mismos comandos de <c>instalador/central/instalar.sh</c>
/// (<c>openssl genpkey</c> y <c>openssl pkey -pubout</c>) y la base64 de <c>leer_clave_publica</c> de <c>instalador/linux/lib/comun.sh</c>.
/// Ningún literal de clave; datos ficticios.
/// </summary>
public sealed class FirmaConLaClaveDelInstaladorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ambito = AmbitosDeVersion.Automotriz;

    private sealed record ParejaDelInstalador(string Privada, string Publica, string Directorio);

    private sealed record Pareja(SucursalEnlazada E, EstadoDeSeccionesDePrueba Central, EstadoDeSeccionesDePrueba Sucursal) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => E.DisposeAsync();
    }

    private static async Task<(int Salida, string Texto)> CorrerAsync(string programa, IEnumerable<string> argumentos, string? cwd = null)
    {
        var inicio = new ProcessStartInfo(programa) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = cwd ?? Directory.GetCurrentDirectory() };
        foreach (var a in argumentos)
        {
            inicio.ArgumentList.Add(a);
        }

        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se pudo iniciar " + programa);
        var salida = proceso.StandardOutput.ReadToEndAsync();
        var error = proceso.StandardError.ReadToEndAsync();
        await proceso.WaitForExitAsync();
        return (proceso.ExitCode, (await salida).Trim());
    }

    /// <summary>Genera la pareja como el instalador del central (instalar.sh): <c>genpkey</c> EC P-256 y <c>pkey -pubout</c>, en una carpeta temporal propia.</summary>
    private static async Task<ParejaDelInstalador> GenerarAsync(string directorio, string nombre)
    {
        var privada = Path.Combine(directorio, nombre + ".key");
        var publica = Path.Combine(directorio, nombre + ".pub");
        var (g, textoG) = await CorrerAsync("openssl", ["genpkey", "-algorithm", "EC", "-pkeyopt", "ec_paramgen_curve:P-256", "-out", privada]);
        Assert.True(g == 0, "openssl genpkey: " + textoG);
        var (p, textoP) = await CorrerAsync("openssl", ["pkey", "-in", privada, "-pubout", "-out", publica]);
        Assert.True(p == 0, "openssl pkey -pubout: " + textoP);
        return new ParejaDelInstalador(privada, publica, directorio);
    }

    private static Task<(int Salida, string Texto)> LeerClavePublicaAsync(string archivo)
    {
        var comun = Path.Combine(RaizDelRepositorio.Raiz(), "instalador", "linux", "lib", "comun.sh");
        return CorrerAsync("bash", ["-c", ". \"$1\"; leer_clave_publica \"$2\"", "bash", comun, archivo]);
    }

    private static string CarpetaTemporal()
    {
        var d = Path.Combine(Path.GetTempPath(), "it1202-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(d);
        return d;
    }

    private async Task<Pareja> CrearAsync(string archivoDeClaveDelCentral, string publicaDeLaSucursal)
    {
        var central = new EstadoDeSeccionesDePrueba();
        var sucursal = new EstadoDeSeccionesDePrueba();
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            central: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Versiones:ArchivoDeClaveDeFirma"] = archivoDeClaveDelCentral },
            sucursal: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Versiones:ClavePublicaDeFirma"] = publicaDeLaSucursal },
            serviciosCentral: s =>
            {
                SeccionDePrueba.Servicios(central)(s);
                ModuloDeVentasDePrueba.Servicios(new())(s);
            },
            serviciosSucursal: s =>
            {
                SeccionDePrueba.Servicios(sucursal)(s);
                ModuloDeVentasDePrueba.Servicios(new())(s);
            });
        await e.Sucursal.EjecutarAsync(SeccionDePrueba.TablaDePrecios);
        _ = await e.Central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        await e.Sucursal.EjecutarAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var pareja = new Pareja(e, central, sucursal);
        var tomada = await e.EnAlcanceAsync(s => s.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        Assert.Equal(VueltaDeLineaBase.Aceptada, (await e.EnAlcanceAsync(s => s.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None))).Vuelta);
        return pareja;
    }

    private static async Task PublicarAsync(Pareja p)
    {
        await using var alcance = p.E.Central.Servicios.CreateAsyncScope();
        var r = await alcance.ServiceProvider.GetRequiredService<PublicarVersion>().EjecutarAsync(EscenarioCentral.Sesion, Ambito, "Precios de prueba", CancellationToken.None);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
    }

    private static async Task<VueltaDeVersiones> LatidoYBajarAsync(Pareja p)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        return await p.E.EnAlcanceAsync(s => s.GetRequiredService<BajarVersiones>().EjecutarAsync(CancellationToken.None));
    }

    private static Task<string?> PrecioAsync(Pareja p, string seccion) =>
        p.E.Sucursal.ConsultarEscalarAsync<string?>($"SELECT CAST(precio AS CHAR) FROM prueba_precio WHERE seccion = '{seccion}'");

    [HechoEnLinux(Timeout = 240_000)]
    public async Task CA_INS2_4_con_la_pareja_de_los_instaladores_la_sucursal_activa_la_version_y_cambia_los_precios()
    {
        var d = CarpetaTemporal();
        try
        {
            var par = await GenerarAsync(d, "firma");
            var (salida, base64) = await LeerClavePublicaAsync(par.Publica);
            Assert.True(salida == 0 && base64.Length > 0, "leer_clave_publica salió con " + salida + ": " + base64);

            await using var p = await CrearAsync(par.Privada, base64);
            await PublicarAsync(p);

            Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(p));
            Assert.Equal("11.25", await PrecioAsync(p, "A"));
            Assert.Equal("22.75", await PrecioAsync(p, "B"));
            Assert.Equal(1, await p.E.Sucursal.ConsultarEscalarAsync<int>($"SELECT COUNT(*) FROM syn_version_recibida WHERE ambito = '{Ambito}' AND numero = 1 AND estado = 'activa'"));
        }
        finally
        {
            Directory.Delete(d, recursive: true);
        }
    }

    [HechoEnLinux(Timeout = 240_000)]
    public async Task CA_INS2_4_con_la_privada_de_otra_pareja_de_los_instaladores_la_sucursal_rechaza_y_no_activa_nada()
    {
        var d = CarpetaTemporal();
        try
        {
            var delCentral = await GenerarAsync(d, "central");
            var otra = await GenerarAsync(d, "otra");
            var (salida, publicaDeOtra) = await LeerClavePublicaAsync(otra.Publica);
            Assert.True(salida == 0 && publicaDeOtra.Length > 0, "leer_clave_publica salió con " + salida + ": " + publicaDeOtra);

            await using var p = await CrearAsync(delCentral.Privada, publicaDeOtra);
            await PublicarAsync(p);

            Assert.Equal(VueltaDeVersiones.Rechazada, await LatidoYBajarAsync(p));
            Assert.Null(await PrecioAsync(p, "A"));
            Assert.Equal(0, await p.E.Sucursal.ConsultarEscalarAsync<int>("SELECT COUNT(*) FROM syn_version_recibida WHERE estado = 'activa'"));
            Assert.Equal(VueltaDeVersiones.AlDia, await LatidoYBajarAsync(p));
            var motivo = (string?)await p.E.Central.EscalarAsync($"SELECT motivo FROM syn_version_sucursal WHERE ambito = '{Ambito}' AND numero = 1 AND estado = 'rechazada'");
            Assert.StartsWith("syn.version.firma_no_valida", motivo, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(d, recursive: true);
        }
    }

    [HechoEnLinux(Timeout = 240_000)]
    public async Task CA_INS2_4_el_instalador_rechaza_una_llave_privada_como_clave_publica_y_la_sucursal_no_recibe_nada()
    {
        var d = CarpetaTemporal();
        try
        {
            var par = await GenerarAsync(d, "firma");

            var (salida, texto) = await LeerClavePublicaAsync(par.Privada);

            Assert.Equal(2, salida);
            Assert.Equal(string.Empty, texto);

            // El instalador no escribe nada en la configuración de la sucursal: queda sin pública y toda versión se rechaza.
            await using var p = await CrearAsync(par.Privada, texto);
            await PublicarAsync(p);
            Assert.Equal(VueltaDeVersiones.Rechazada, await LatidoYBajarAsync(p));
            Assert.Null(await PrecioAsync(p, "A"));
            Assert.Equal(0, await p.E.Sucursal.ConsultarEscalarAsync<int>("SELECT COUNT(*) FROM syn_version_recibida WHERE estado = 'activa'"));
        }
        finally
        {
            Directory.Delete(d, recursive: true);
        }
    }
}

using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>Lo que controla cada lado de las secciones de prueba: el contenido que exporta cada sección, los motivos de validación y cuál falla al activar.</summary>
public sealed class EstadoDeSeccionesDePrueba
{
    public Dictionary<string, string> Precios { get; } = new(StringComparer.Ordinal) { ["A"] = "11.25", ["B"] = "22.75" };

    public List<string> Motivos { get; } = [];

    public string? FallarAlActivar { get; set; }
}

/// <summary>
/// Sección de versión solo de pruebas (IT-503), de ámbito <c>automotriz</c> para no mezclarse con la de CORE (<c>empresa</c>). Exporta
/// <c>{ seccion, precio }</c> y al activar escribe en <c>prueba_precio</c> por la conexión de la operación (la transacción que abre SYN). Datos ficticios.
/// </summary>
internal sealed class SeccionDePrueba(string nombre, EstadoDeSeccionesDePrueba estado, IConexionOperacion operacion) : ISeccionDeVersion
{
    public const string TablaDePrecios = "CREATE TABLE prueba_precio (seccion VARCHAR(4) PRIMARY KEY, precio DECIMAL(14,2) NOT NULL)";

    public string Ambito => AmbitosDeVersion.Automotriz;

    public Task<BloqueDeVersion> ExportarAsync(Guid empresaId, CancellationToken cancelacion) =>
        Task.FromResult(new BloqueDeVersion(Ambito, "{\"seccion\":\"" + nombre + "\",\"precio\":" + estado.Precios[nombre] + "}"));

    public Task<IReadOnlyList<string>> ValidarAsync(BloqueDeVersion bloque, CancellationToken cancelacion) =>
        Task.FromResult<IReadOnlyList<string>>(EsMio(bloque) ? [.. estado.Motivos] : []);

    public async Task ActivarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)
    {
        if (!EsMio(bloque))
        {
            return;
        }

        if (estado.FallarAlActivar == nombre)
        {
            throw new InvalidOperationException("prueba.activacion: la sección " + nombre + " no pudo activar.");
        }

        var precio = JsonElement.Parse(bloque.Contenido).GetProperty("precio").GetDecimal();
        _ = await new ComandosSql(operacion).EjecutarAsync(
            "INSERT INTO prueba_precio (seccion, precio) VALUES (@s, @p) ON DUPLICATE KEY UPDATE precio = @p", cancelacion, ("@s", nombre), ("@p", precio));
    }

    private bool EsMio(BloqueDeVersion bloque) => JsonElement.Parse(bloque.Contenido).GetProperty("seccion").GetString() == nombre;

    public static Action<IServiceCollection> Servicios(EstadoDeSeccionesDePrueba estado) => s =>
    {
        // El orden de registro es el orden de las partes: A es la parte 1 y B la 2.
        s.AddScoped<ISeccionDeVersion>(p => new SeccionDePrueba("A", estado, p.GetRequiredService<IConexionOperacion>()));
        s.AddScoped<ISeccionDeVersion>(p => new SeccionDePrueba("B", estado, p.GetRequiredService<IConexionOperacion>()));
    };
}

/// <summary>
/// IT-503 (SYN-05): versiones completas (SPEC-SYN-002 §8.5 y §8.6 paso 6; CP-SYN-66; SPEC-SYN-003 CP-SYN-89 y CP-SYN-90). Central y sucursal en dos
/// bases; la clave de firma se genera al correr (nunca literal). Precios ficticios con decimales propios (L4, L42).
/// </summary>
public sealed class VersionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ambito = AmbitosDeVersion.Automotriz;

    private sealed record Pareja(SucursalEnlazada E, EstadoDeSeccionesDePrueba Central, EstadoDeSeccionesDePrueba Sucursal, string Archivo) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await E.DisposeAsync();
            File.Delete(Archivo);
        }
    }

    /// <summary>
    /// Pareja enlazada en modo «adoptar». Con <paramref name="lineaBaseAceptada"/>, la sucursal toma y sube su línea base y el central la acepta
    /// (§8.6 pasos 3 a 5), como antes de publicar la versión 1; sin ella, nada se activa (pasos 5 y 6).
    /// </summary>
    private async Task<Pareja> CrearAsync(bool conClaveEnElCentral = true, string? publicaDeLaSucursal = null, bool lineaBaseAceptada = true)
    {
        using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var archivo = Path.Combine(Path.GetTempPath(), "it503-" + Guid.NewGuid().ToString("N") + ".pem");
        if (conClaveEnElCentral)
        {
            await File.WriteAllTextAsync(archivo, clave.ExportPkcs8PrivateKeyPem());
        }

        var central = new EstadoDeSeccionesDePrueba();
        var sucursal = new EstadoDeSeccionesDePrueba();
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            central: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Versiones:ArchivoDeClaveDeFirma"] = archivo },
            sucursal: new Dictionary<string, string?>
            {
                ["Plataforma:Sincronizacion:Versiones:ClavePublicaDeFirma"] = publicaDeLaSucursal ?? Convert.ToBase64String(clave.ExportSubjectPublicKeyInfo()),
            },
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
        var pareja = new Pareja(e, central, sucursal, archivo);
        if (lineaBaseAceptada)
        {
            Assert.Equal(VueltaDeLineaBase.Aceptada, await AceptarLineaBaseAsync(pareja));
        }

        return pareja;
    }

    private static async Task<VueltaDeLineaBase> AceptarLineaBaseAsync(Pareja p)
    {
        var tomada = await TomarLineaBaseAsync(p);
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        return (await p.E.EnAlcanceAsync(s => s.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None))).Vuelta;
    }

    private static Task<Resultado<LineaBaseTomada>> TomarLineaBaseAsync(Pareja p) =>
        p.E.EnAlcanceAsync(s => s.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));

    private static async Task<Resultado<VersionPublicadaDto>> PublicarAsync(Pareja p, SesionDelPortal? sesion = null)
    {
        await using var alcance = p.E.Central.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<PublicarVersion>().EjecutarAsync(sesion ?? EscenarioCentral.Sesion, Ambito, "Precios de prueba", CancellationToken.None);
    }

    private static Task<VueltaDeVersiones> BajarAsync(Pareja p) => p.E.EnAlcanceAsync(s => s.GetRequiredService<BajarVersiones>().EjecutarAsync(CancellationToken.None));

    private static async Task<VueltaDeVersiones> LatidoYBajarAsync(Pareja p)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        return await BajarAsync(p);
    }

    private static Task<string?> PrecioAsync(Pareja p, string seccion) =>
        p.E.Sucursal.ConsultarEscalarAsync<string?>($"SELECT CAST(precio AS CHAR) FROM prueba_precio WHERE seccion = '{seccion}'");

    private static Task<string?> EstadoRecibidaAsync(Pareja p, long numero) =>
        p.E.Sucursal.ConsultarEscalarAsync<string?>($"SELECT estado FROM syn_version_recibida WHERE ambito = '{Ambito}' AND numero = {numero.ToString(CultureInfo.InvariantCulture)}");

    [Fact(Timeout = 240_000)]
    public async Task IT503_1_con_linea_base_aceptada_publicar_bajar_y_activar_en_una_transaccion_informa_al_central_y_pasa_la_propiedad()
    {
        await using var p = await CrearAsync();
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'aceptada'"));
        var publicada = await PublicarAsync(p);
        Assert.True(publicada.EsCorrecto, publicada.Error?.Codigo);
        Assert.Equal(1, publicada.Valor.Numero);
        Assert.Equal(2, publicada.Valor.Partes);

        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(p));
        Assert.Equal("11.25", await PrecioAsync(p, "A"));
        Assert.Equal("22.75", await PrecioAsync(p, "B"));
        Assert.Equal("activa", await EstadoRecibidaAsync(p, 1));

        // §8.6 paso 6: el enlace «adoptar» (el del escenario), con su línea base aceptada, pasa la propiedad al central, con bitácora.
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND propiedad_central_en IS NOT NULL"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'propiedad_central'"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'version_activada'"));

        // La vuelta siguiente no baja nada otra vez; el latido informa la activa y el central la guarda para el portal.
        Assert.Equal(VueltaDeVersiones.AlDia, await LatidoYBajarAsync(p));
        Assert.Equal(1, await p.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_version_sucursal WHERE ambito = '{Ambito}' AND numero = 1 AND estado = 'activa'"));
        Assert.Equal(1, await p.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'version' AND accion = 'publicar'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_2_CP_SYN_66_descarga_cortada_sigue_con_la_anterior_y_reanuda_sin_volver_a_bajar_lo_que_tenia()
    {
        await using var p = await CrearAsync();
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(p));

        p.Central.Precios["A"] = "13.41";
        p.Central.Precios["B"] = "24.93";
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        p.E.Red.CortarSi = r => r.RequestUri!.AbsolutePath.EndsWith("/versiones/automotriz/2/partes/2", StringComparison.Ordinal);
        Assert.Equal(VueltaDeVersiones.Falla, await LatidoYBajarAsync(p));
        Assert.Equal("descargando", await EstadoRecibidaAsync(p, 2));
        Assert.Equal("11.25", await PrecioAsync(p, "A"));

        p.E.Red.CortarSi = null;
        var antes = p.E.Red.LlamadasA("/versiones/automotriz/2/partes/1");
        Assert.Equal(VueltaDeVersiones.Activada, await BajarAsync(p));
        Assert.Equal(antes, p.E.Red.LlamadasA("/versiones/automotriz/2/partes/1"));
        Assert.Equal("13.41", await PrecioAsync(p, "A"));
        Assert.Equal("24.93", await PrecioAsync(p, "B"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_3_CP_SYN_90_firma_de_otra_clave_se_rechaza_no_activa_nada_y_el_central_ve_el_motivo()
    {
        using var otra = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await using var p = await CrearAsync(publicaDeLaSucursal: Convert.ToBase64String(otra.ExportSubjectPublicKeyInfo()));
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        Assert.Equal(VueltaDeVersiones.Rechazada, await LatidoYBajarAsync(p));
        Assert.Equal("rechazada", await EstadoRecibidaAsync(p, 1));
        Assert.Null(await PrecioAsync(p, "A"));
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_version_recibida_parte"));
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE propiedad_central_en IS NOT NULL"));

        // No se reintenta la misma, y el latido le dice al central por qué.
        Assert.Equal(VueltaDeVersiones.AlDia, await LatidoYBajarAsync(p));
        var motivo = (string?)await p.E.Central.EscalarAsync($"SELECT motivo FROM syn_version_sucursal WHERE ambito = '{Ambito}' AND numero = 1 AND estado = 'rechazada'");
        Assert.StartsWith("syn.version.firma_no_valida", motivo, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_4_sin_publica_configurada_en_la_sucursal_toda_version_se_rechaza()
    {
        await using var p = await CrearAsync(publicaDeLaSucursal: string.Empty);
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        Assert.Equal(VueltaDeVersiones.Rechazada, await LatidoYBajarAsync(p));
        Assert.Null(await PrecioAsync(p, "A"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_5_si_una_seccion_falla_al_activar_no_queda_nada_de_las_otras_y_sigue_la_anterior()
    {
        await using var p = await CrearAsync();
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(p));

        p.Central.Precios["A"] = "15.67";
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        p.Sucursal.FallarAlActivar = "B";
        Assert.Equal(VueltaDeVersiones.Rechazada, await LatidoYBajarAsync(p));

        // A se escribió antes que B dentro de la transacción: con B fallida, A conserva el precio de la versión 1.
        Assert.Equal("11.25", await PrecioAsync(p, "A"));
        Assert.Equal("rechazada", await EstadoRecibidaAsync(p, 2));
        Assert.Equal("activa", await EstadoRecibidaAsync(p, 1));
        var motivo = await p.E.Sucursal.ConsultarEscalarAsync<string?>("SELECT motivo FROM syn_version_recibida WHERE numero = 2");
        Assert.StartsWith("syn.version.activacion_fallida", motivo, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_6_motivos_de_validacion_rechazan_sin_activar()
    {
        await using var p = await CrearAsync();
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        p.Sucursal.Motivos.Add("prueba.referencia: falta el producto 7");
        Assert.Equal(VueltaDeVersiones.Rechazada, await LatidoYBajarAsync(p));
        Assert.Null(await PrecioAsync(p, "A"));
        var motivo = await p.E.Sucursal.ConsultarEscalarAsync<string?>("SELECT motivo FROM syn_version_recibida WHERE numero = 1");
        Assert.Contains("prueba.referencia: falta el producto 7", motivo, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_7_CP_SYN_89_restaurar_publica_un_numero_nuevo_con_el_contenido_anterior_y_un_numero_menor_no_se_baja()
    {
        await using var p = await CrearAsync();
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(p));
        p.Central.Precios["A"] = "19.03";
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(p));
        Assert.Equal("19.03", await PrecioAsync(p, "A"));

        await using (var alcance = p.E.Central.Servicios.CreateAsyncScope())
        {
            var restaurada = await alcance.ServiceProvider.GetRequiredService<PublicarVersion>().RestaurarAsync(EscenarioCentral.Sesion, Ambito, 1, "Deshacer", CancellationToken.None);
            Assert.True(restaurada.EsCorrecto, restaurada.Error?.Codigo);
            Assert.Equal(3, restaurada.Valor.Numero);
            Assert.Equal(1, restaurada.Valor.RestauradaDe);
        }

        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(p));
        Assert.Equal("11.25", await PrecioAsync(p, "A"));

        // Un anuncio con un número menor o igual al activo no se baja (el número nunca baja).
        await p.E.Sucursal.EjecutarAsync("UPDATE syn_enlace SET versiones_disponibles = JSON_ARRAY(JSON_OBJECT('ambito', 'automotriz', 'numero', 2))");
        var llamadas = p.E.Red.Llamadas;
        Assert.Equal(VueltaDeVersiones.AlDia, await BajarAsync(p));
        Assert.Equal(llamadas, p.E.Red.Llamadas);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_8_la_version_de_otra_empresa_no_se_sirve_y_un_indice_de_otra_empresa_se_rechaza_aunque_su_firma_sea_valida()
    {
        await using var p = await CrearAsync();
        var otra = new SesionDelPortal(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, EscenarioCentral.AdministradorId);
        Assert.True((await PublicarAsync(p, otra)).EsCorrecto);

        // El latido no la anuncia (es de otra empresa); aunque la sucursal la pida, el central responde 404.
        Assert.Equal(VueltaDeVersiones.AlDia, await LatidoYBajarAsync(p));
        await p.E.Sucursal.EjecutarAsync("UPDATE syn_enlace SET versiones_disponibles = JSON_ARRAY(JSON_OBJECT('ambito', 'automotriz', 'numero', 1))");
        Assert.Equal(VueltaDeVersiones.Falla, await BajarAsync(p));
        Assert.Null(await PrecioAsync(p, "A"));

        // Se cambia en la base del central la empresa de la fila, no el índice firmado: la sucursal lo baja, la firma vale y aun así lo rechaza.
        _ = await p.E.Central.EjecutarSqlAsync($"UPDATE syn_version_publicada SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        Assert.Equal(VueltaDeVersiones.Rechazada, await BajarAsync(p));
        var motivo = await p.E.Sucursal.ConsultarEscalarAsync<string?>("SELECT motivo FROM syn_version_recibida WHERE numero = 1");
        Assert.StartsWith("syn.version.indice_no_valido: es de otra empresa", motivo, StringComparison.Ordinal);
        Assert.Null(await PrecioAsync(p, "A"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_9_una_parte_alterada_en_el_central_no_cuadra_con_su_resumen_firmado_y_se_rechaza()
    {
        await using var p = await CrearAsync();
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        _ = await p.E.Central.EjecutarSqlAsync("UPDATE syn_version_publicada_parte SET contenido = '{\"seccion\":\"B\",\"precio\":0.01}' WHERE numero = 2");
        Assert.Equal(VueltaDeVersiones.Rechazada, await LatidoYBajarAsync(p));
        Assert.Null(await PrecioAsync(p, "A"));
        Assert.StartsWith("syn.version.resumen_distinto", await p.E.Sucursal.ConsultarEscalarAsync<string?>("SELECT motivo FROM syn_version_recibida WHERE numero = 1"), StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_10_sin_clave_de_firma_el_central_no_publica_nada_y_dos_publicaciones_a_la_vez_no_repiten_numero()
    {
        await using (var sin = await CrearAsync(conClaveEnElCentral: false))
        {
            var r = await PublicarAsync(sin);
            Assert.False(r.EsCorrecto);
            Assert.Equal("syn.version.sin_clave_de_firma", r.Error!.Codigo);
            Assert.Equal(0, await sin.E.EnCentralAsync("SELECT COUNT(*) FROM syn_version_publicada"));
            Assert.Equal(0, await sin.E.EnCentralAsync("SELECT COUNT(*) FROM syn_version_contador"));
        }

        await using var p = await CrearAsync();
        var a = PublicarAsync(p);
        var b = PublicarAsync(p);
        var numeros = (await Task.WhenAll(a, b)).Select(x => x.Valor.Numero).Order().ToArray();
        Assert.Equal([1L, 2L], numeros);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_11_SPEC_SYN_002_8_6_sin_linea_base_aceptada_no_se_activa_ni_cambia_la_propiedad()
    {
        await using var p = await CrearAsync(lineaBaseAceptada: false);
        Assert.True((await PublicarAsync(p)).EsCorrecto);

        // Sin línea base: la versión se baja y valida, pero no se activa; la propiedad no cambia y no hay bitácora de activación.
        Assert.Equal(VueltaDeVersiones.EsperaLineaBase, await LatidoYBajarAsync(p));
        Assert.Equal("validada", await EstadoRecibidaAsync(p, 1));
        Assert.Null(await PrecioAsync(p, "A"));
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE propiedad_central_en IS NOT NULL"));
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion IN ('propiedad_central', 'version_activada')"));

        // Con la línea base tomada pero sin resolver (no conciliada por el central), tampoco.
        Assert.True((await TomarLineaBaseAsync(p)).EsCorrecto);
        Assert.Equal(VueltaDeVersiones.EsperaLineaBase, await BajarAsync(p));
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE propiedad_central_en IS NOT NULL"));

        // Aceptada por el central: la misma versión validada se activa en la vuelta siguiente, sin volver a bajarla, y la propiedad cambia.
        Assert.Equal(VueltaDeLineaBase.Aceptada, (await p.E.EnAlcanceAsync(s => s.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None))).Vuelta);
        var partes = p.E.Red.LlamadasA("/versiones/automotriz/1/partes/1");
        Assert.Equal(VueltaDeVersiones.Activada, await BajarAsync(p));
        Assert.Equal(partes, p.E.Red.LlamadasA("/versiones/automotriz/1/partes/1"));
        Assert.Equal("11.25", await PrecioAsync(p, "A"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE propiedad_central_en IS NOT NULL"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'propiedad_central'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT503_12_la_parte_de_una_version_de_otra_empresa_responde_404_por_la_ruta_del_enlace()
    {
        await using var p = await CrearAsync(lineaBaseAceptada: false);
        var (_, token, _) = await p.E.Central.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        var otra = new SesionDelPortal(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, EscenarioCentral.AdministradorId);
        Assert.True((await PublicarAsync(p, otra)).EsCorrecto);

        Assert.Equal(HttpStatusCode.NotFound, (await p.E.Central.ConTokenAsync(HttpMethod.Get, "versiones/automotriz/1/partes/1", token, "{}")).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await p.E.Central.ConTokenAsync(HttpMethod.Get, "versiones/automotriz/1", token, "{}")).Estado);

        // Testigo: la de su propia empresa sí se sirve por la misma ruta.
        Assert.True((await PublicarAsync(p)).EsCorrecto);
        var propia = await p.E.Central.ConTokenAsync(HttpMethod.Get, "versiones/automotriz/1/partes/1", token, "{}");
        Assert.Equal(HttpStatusCode.OK, propia.Estado);
        Assert.Contains("11.25", propia.Cuerpo.GetProperty("contenido").GetString(), StringComparison.Ordinal);
    }
}

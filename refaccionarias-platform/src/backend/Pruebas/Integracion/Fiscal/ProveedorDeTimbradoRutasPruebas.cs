using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Fiscal.EscenarioFiscal;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-427 (SPEC-FIS-002 §5.2): guardar y probar la credencial del proveedor. Todas las llaves son falsas y propias de la prueba (L4); «probar» usa el proveedor simulado, nunca la red.
/// </summary>
public sealed class ProveedorDeTimbradoRutasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string LlavePruebas = "sk_test_falsa-427-aaaa1111";
    private const string LlaveProduccion = "sk_live_falsa-427-bbbb2222";
    private const string Ruta = "/api/v1/fis/emisor/proveedor";

    private Task<EscenarioFiscal> EscenarioAsync(bool conLlaveMaestra = true, ProveedorConClave? proveedor = null) =>
        EscenarioFiscal.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, conLlaveMaestra,
            servicios: s =>
            {
                s.RemoveAll<IProveedorTimbrado>();
                s.AddSingleton<IProveedorTimbrado>(proveedor ?? new ProveedorConClave(new ProveedorSimulado(new RelojAjustable(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero)))));
            });

    private static Task<Plataforma.Pruebas.Integracion.Core.RespuestaHttp> PonerAsync(EscenarioFiscal f, object cuerpo, string clave) =>
        f.E.EnviarAsync(HttpMethod.Put, Ruta, f.Admin, cuerpo, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", clave));

    private static object Cuerpo(string ambiente = "pruebas", string llave = LlavePruebas, string proveedor = "cfdiexpress", int? version = null, string? emisorEnProveedor = null) =>
        new { proveedor, ambiente, credencial = new { llaveApi = llave }, version, emisorEnProveedor };

    [Fact(Timeout = 180_000)]
    public async Task CP_427_1_guardar_responde_solo_estado_y_la_llave_queda_cifrada()
    {
        using var f = await EscenarioAsync();
        var r = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo());
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("cfdiexpress", r.Cuerpo.GetProperty("proveedor").GetString());
        Assert.Equal("pruebas", r.Cuerpo.GetProperty("ambiente").GetString());
        Assert.True(r.Cuerpo.GetProperty("configurada").GetBoolean());
        Assert.Equal(1, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.True(r.Cuerpo.TryGetProperty("actualizadaEn", out _));
        Assert.Equal(6, r.Cuerpo.EnumerateObject().Count());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.Cuerpo.GetProperty("emisorEnProveedor").ValueKind);
        var leida = await f.E.EnOperacionAsync(s => s.GetRequiredService<AdministrarCredenciales>().LeerAsync(EscenarioDeSesion.EmpresaId, "cfdiexpress", "pruebas", CancellationToken.None));
        Assert.Equal(LlavePruebas, Encoding.UTF8.GetString(leida!));

        var otra = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(llave: "sk_test_falsa-427-nueva", version: 1));
        Assert.True(otra.Estado == HttpStatusCode.OK, otra.Texto);
        Assert.Equal(2, otra.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(1, await f.E.ContarAsync("fis_credencial"));

        // IT-592: el emisor en el proveedor se guarda junto a la credencial y una petición sin él lo conserva.
        var conEmisor = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(version: 2, emisorEnProveedor: "mer_inventado_592"));
        Assert.Equal("mer_inventado_592", conEmisor.Cuerpo.GetProperty("emisorEnProveedor").GetString());
        var sinEmisor = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(version: 3));
        Assert.Equal("mer_inventado_592", sinEmisor.Cuerpo.GetProperty("emisorEnProveedor").GetString());
        var malo = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(version: 4, emisorEnProveedor: "mer|x"));
        Assert.Equal(422, malo.Numero);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_427_2_la_llave_no_sale_en_respuestas_registro_bitacora_idempotencia_ni_base()
    {
        using var f = await EscenarioAsync();
        f.E.Registro.Limpiar();
        var respuestas = new List<string>
        {
            (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(llave: "sk_live_falsa-427-mala"))).Texto, // prefijo de otro ambiente
            (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(proveedor: "otro", llave: LlavePruebas))).Texto,
            (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(ambiente: "simulado", llave: LlavePruebas))).Texto,
            (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(llave: LlavePruebas, version: 9))).Texto, // versión obsoleta
        };
        var guardada = await PonerAsync(f, Cuerpo(), "clave-427-guardar-1");
        Assert.Equal(HttpStatusCode.OK, guardada.Estado);
        respuestas.Add(guardada.Texto);
        respuestas.Add((await PonerAsync(f, Cuerpo(), "clave-427-guardar-1")).Texto); // repetición
        respuestas.Add((await PonerAsync(f, Cuerpo("produccion", LlaveProduccion), "clave-427-guardar-2")).Texto);
        respuestas.Add((await f.E.PublicarAsync(Ruta + "/probar", f.Admin, new { ambiente = "pruebas" })).Texto);
        await f.EmisorOkAsync();
        respuestas.Add((await f.E.ObtenerAsync("/api/v1/fis/emisor", f.Admin)).Texto);
        respuestas.Add((await f.E.ObtenerAsync("/api/v1/fis/preparacion", f.Admin)).Texto);

        var tablas = new List<string>();
        await using (var conexion = new MySqlConnector.MySqlConnection(f.E.Cadena))
        {
            await conexion.OpenAsync();
            await using var lector = await new MySqlConnector.MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        Assert.True(await f.E.ContarAsync("core_bitacora", "entidad = 'fis_credencial' AND accion IN ('guardar', 'probar')") >= 3);
        Assert.True(await f.E.ContarAsync("core_idempotencia") >= 2, "La prueba debe dejar filas de idempotencia para poder revisarlas.");
        var idempotencia = await f.E.VolcarAsync("core_idempotencia");
        var volcado = new StringBuilder();
        foreach (var tabla in tablas)
        {
            _ = volcado.Append(await f.E.VolcarAsync($"`{tabla}`"));
        }

        var registro = string.Join('\n', f.E.Registro.Lineas.Select(l => l.Mensaje + " " + string.Join(' ', l.Propiedades.Values) + " " + l.Excepcion));
        var prohibidos = new List<string>();
        foreach (var llave in new[] { LlavePruebas, LlaveProduccion, "sk_live_falsa-427-mala" })
        {
            var bytes = Encoding.UTF8.GetBytes(llave);
            prohibidos.AddRange([llave, Convert.ToBase64String(bytes), Convert.ToHexString(bytes)]);
        }

        foreach (var (lugar, texto) in new[] { ("respuestas", string.Join('\n', respuestas)), ("registro", registro), ("volcado", volcado.ToString()) })
        {
            foreach (var secreto in prohibidos)
            {
                Assert.False(texto.Contains(secreto, StringComparison.OrdinalIgnoreCase), $"La llave aparece en {lugar} (posición {prohibidos.IndexOf(secreto)}).");
            }
        }

        foreach (var secreto in prohibidos)
        {
            Assert.False(idempotencia.Contains(secreto, StringComparison.OrdinalIgnoreCase), "La llave aparece en core_idempotencia.");
        }

        Assert.DoesNotContain("llaveApi", string.Join('\n', respuestas), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("llaveApi", await f.E.VolcarAsync("core_bitacora"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_427_3_sin_sesion_o_sin_el_permiso_responde_401_o_403()
    {
        using var f = await EscenarioAsync();
        var sinPermiso = await UsuarioAsync(f.E, "nopuede", Claves, Facturar, Consultar);
        foreach (var (metodo, ruta) in new[] { ("PUT", Ruta), ("POST", Ruta + "/probar") })
        {
            Assert.Equal((ruta, 401), (ruta, (await f.E.EnviarAsync(new HttpMethod(metodo), ruta, null, Cuerpo())).Numero));
            Assert.Equal((ruta, 403), (ruta, (await f.E.EnviarAsync(new HttpMethod(metodo), ruta, sinPermiso, Cuerpo())).Numero));
        }

        Assert.Equal(0, await f.E.ContarAsync("fis_credencial"));
    }

    /// <summary>Vacío si el emisor no tiene proveedor.</summary>
    private static Task<string> ProveedorDelEmisorAsync(EscenarioFiscal f) =>
        f.E.ConsultarEscalarAsync<string>("SELECT COALESCE(proveedor, '') FROM fis_emisor");

    private static async Task<List<string?>> FaltantesAsync(EscenarioFiscal f) =>
        [.. (await f.E.ObtenerAsync("/api/v1/fis/preparacion", f.Admin)).Cuerpo.GetProperty("faltantes").EnumerateArray().Select(x => x.GetProperty("codigo").GetString())];

    [Fact(Timeout = 180_000)]
    public async Task CP_594_3_guardar_la_llave_deja_a_cfdiexpress_como_proveedor_del_emisor_con_bitacora()
    {
        using var f = await EscenarioAsync();

        // Sin emisor capturado se guarda la llave y no hay proveedor que fijar.
        var sinEmisor = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo());
        Assert.True(sinEmisor.Estado == HttpStatusCode.OK, sinEmisor.Texto);

        await f.EmisorOkAsync();
        Assert.Equal(string.Empty, await ProveedorDelEmisorAsync(f));
        Assert.Contains("proveedor", await FaltantesAsync(f));
        var version = await f.E.ConsultarEscalarAsync<int>("SELECT version FROM fis_emisor");

        var r = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(version: 1, emisorEnProveedor: "mer_inventado_594"));
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("cfdiexpress", await ProveedorDelEmisorAsync(f));
        Assert.Equal(version + 1, await f.E.ConsultarEscalarAsync<int>("SELECT version FROM fis_emisor"));
        Assert.Equal(1, await f.E.ContarAsync("core_bitacora", "entidad = 'fis_emisor' AND accion = 'proveedor'"));
        var emisor = await f.E.ObtenerAsync("/api/v1/fis/emisor", f.Admin);
        Assert.Equal("cfdiexpress", emisor.Cuerpo.GetProperty("proveedor").GetString());
        Assert.DoesNotContain("proveedor", await FaltantesAsync(f));

        // Volver a guardar la llave no reescribe al emisor ni repite la bitácora.
        Assert.Equal(HttpStatusCode.OK, (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(version: 2))).Estado);
        Assert.Equal(version + 1, await f.E.ConsultarEscalarAsync<int>("SELECT version FROM fis_emisor"));
        Assert.Equal(1, await f.E.ContarAsync("core_bitacora", "entidad = 'fis_emisor' AND accion = 'proveedor'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_594_4_sin_permiso_o_con_la_llave_rechazada_no_cambia_el_proveedor_del_emisor()
    {
        using var f = await EscenarioAsync();
        await f.EmisorOkAsync();
        var sinPermiso = await UsuarioAsync(f.E, "nopuede594", Claves, Facturar, Consultar);

        Assert.Equal(403, (await f.E.EnviarAsync(HttpMethod.Put, Ruta, sinPermiso, Cuerpo())).Numero);
        Assert.Equal(422, (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(llave: "sk_live_falsa-594"))).Numero);
        Assert.Equal(409, (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(version: 7))).Numero);

        Assert.Equal(string.Empty, await ProveedorDelEmisorAsync(f));
        Assert.Equal(0, await f.E.ContarAsync("core_bitacora", "entidad = 'fis_emisor' AND accion = 'proveedor'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_427_4_ambiente_o_proveedor_fuera_del_catalogo_se_rechazan_sin_guardar()
    {
        using var f = await EscenarioAsync();
        foreach (var ambiente in new[] { "simulado", "", "desarrollo" })
        {
            var r = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(ambiente));
            Assert.Equal((422, "core.datos_invalidos"), (r.Numero, r.Codigo));
            var p = await f.E.PublicarAsync(Ruta + "/probar", f.Admin, new { ambiente });
            Assert.Equal((422, "core.datos_invalidos"), (p.Numero, p.Codigo));
        }

        var otro = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(proveedor: "otro"));
        Assert.Equal((422, "fis.proveedor.no_admitido"), (otro.Numero, otro.Codigo));
        Assert.Equal(0, await f.E.ContarAsync("fis_credencial"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_427_5_sin_llave_o_con_prefijo_de_otro_ambiente_es_credencial_incompleta()
    {
        using var f = await EscenarioAsync();
        foreach (var cuerpo in new object[]
        {
            new { proveedor = "cfdiexpress", ambiente = "pruebas" },
            new { proveedor = "cfdiexpress", ambiente = "pruebas", credencial = new { llaveApi = "" } },
            Cuerpo("pruebas", LlaveProduccion),
            Cuerpo("produccion", LlavePruebas),
            Cuerpo("pruebas", "sk_test_"),
        })
        {
            var r = await f.E.ReemplazarAsync(Ruta, f.Admin, cuerpo);
            Assert.Equal((422, "fis.proveedor.credencial_incompleta"), (r.Numero, r.Codigo));
        }

        Assert.Equal(0, await f.E.ContarAsync("fis_credencial"));
        Assert.Equal(HttpStatusCode.OK, (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo("produccion", LlaveProduccion))).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_427_6_sin_llave_maestra_no_se_guarda()
    {
        using var f = await EscenarioAsync(conLlaveMaestra: false);
        var r = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo());
        Assert.Equal((422, "fis.certificado.no_disponible"), (r.Numero, r.Codigo));
        Assert.Equal(0, await f.E.ContarAsync("fis_credencial"));
    }

    [Theory(Timeout = 180_000)]
    [InlineData("correcta")]
    [InlineData("cuentaDetenida")]
    [InlineData("noSeSabe")]
    public async Task CP_427_7_probar_traduce_el_resultado_sin_timbrar_ni_cambiar_la_credencial(string esperado)
    {
        var simulador = new ProveedorSimulado(new RelojAjustable(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero))) { SinRed = esperado == "noSeSabe", CuentaSinTimbres = esperado == "cuentaDetenida" };
        var proveedor = new ProveedorConClave(simulador);
        using var f = await EscenarioAsync(proveedor: proveedor);
        var sinGuardar = await f.E.PublicarAsync(Ruta + "/probar", f.Admin, new { ambiente = "pruebas" });
        Assert.Equal(("noSeSabe", HttpStatusCode.OK), (sinGuardar.Cuerpo.GetProperty("resultado").GetString(), sinGuardar.Estado));
        Assert.Equal(0, proveedor.Llamadas);
        Assert.Equal(HttpStatusCode.OK, (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo())).Estado);
        var antes = await f.E.VolcarAsync("fis_credencial");
        var bitacoras = await f.E.ContarAsync("core_bitacora", "accion = 'probar'");

        var r = await f.E.PublicarAsync(Ruta + "/probar", f.Admin, new { ambiente = "pruebas" });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(esperado, r.Cuerpo.GetProperty("resultado").GetString());
        Assert.False(string.IsNullOrWhiteSpace(r.Cuerpo.GetProperty("mensaje").GetString()));
        Assert.Equal(1, proveedor.Probadas);
        Assert.Equal(0, proveedor.Llamadas); // nunca timbra, busca, cancela ni consulta
        Assert.Equal(antes, await f.E.VolcarAsync("fis_credencial"));
        Assert.Equal(0, await f.E.ContarAsync("fis_comprobante"));
        Assert.Equal(bitacoras + 1, await f.E.ContarAsync("core_bitacora", "accion = 'probar'"));
        Assert.Equal(1, await f.E.ContarAsync("core_bitacora", $"accion = 'probar' AND valores_nuevos LIKE '%{esperado}%' AND valores_nuevos LIKE '%pruebas%'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_427_7_sin_adaptador_probar_responde_proveedor_no_configurado()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: false, servicios: s => s.RemoveAll<IProveedorTimbrado>());
        var r = await f.E.PublicarAsync(Ruta + "/probar", f.Admin, new { ambiente = "pruebas" });
        Assert.Equal((422, "fis.proveedor.no_configurado"), (r.Numero, r.Codigo));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_427_8_el_emisor_dice_configurada_y_la_fecha_por_ambiente_y_la_version_vieja_se_rechaza()
    {
        using var f = await EscenarioAsync();
        await f.EmisorOkAsync();
        var vacio = (await f.E.ObtenerAsync("/api/v1/fis/emisor", f.Admin)).Cuerpo.GetProperty("credenciales").EnumerateArray().ToList();
        Assert.Equal(["pruebas", "produccion"], vacio.Select(x => x.GetProperty("ambiente").GetString()));
        Assert.All(vacio, x => Assert.False(x.GetProperty("configurada").GetBoolean()));

        Assert.Equal(HttpStatusCode.OK, (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo())).Estado);
        var emisor = await f.E.ObtenerAsync("/api/v1/fis/emisor", f.Admin);
        var credenciales = emisor.Cuerpo.GetProperty("credenciales").EnumerateArray().ToDictionary(x => x.GetProperty("ambiente").GetString()!);
        Assert.True(credenciales["pruebas"].GetProperty("configurada").GetBoolean());
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, credenciales["pruebas"].GetProperty("actualizadaEn").ValueKind);
        Assert.False(credenciales["produccion"].GetProperty("configurada").GetBoolean());
        Assert.Equal(5, credenciales["pruebas"].EnumerateObject().Count()); // proveedor, ambiente, configurada, actualizadaEn y emisorEnProveedor (no secreto): nada más

        var vieja = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo(version: 7));
        Assert.Equal((409, "core.version_obsoleta"), (vieja.Numero, vieja.Codigo));
        var primera = await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo("produccion", LlaveProduccion, version: 1));
        Assert.Equal((409, "core.version_obsoleta"), (primera.Numero, primera.Codigo)); // no hay fila de producción que corregir
    }
    [Fact(Timeout = 180_000)]
    public async Task CP_427_9_repetir_el_guardado_con_la_misma_clave_devuelve_lo_mismo_sin_otro_cambio()
    {
        using var f = await EscenarioAsync();
        var primera = await PonerAsync(f, Cuerpo(), "clave-427-repetida");
        Assert.True(primera.Estado == HttpStatusCode.OK, primera.Texto);
        var repetida = await PonerAsync(f, Cuerpo(), "clave-427-repetida");
        Assert.Equal((primera.Estado, primera.Texto), (repetida.Estado, repetida.Texto));
        Assert.Equal(1, repetida.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(1, await f.E.ContarAsync("core_bitacora", "entidad = 'fis_credencial' AND accion = 'guardar'"));
        Assert.Equal(1, await f.E.ConsultarEscalarAsync<int>("SELECT version FROM fis_credencial"));
        Assert.Equal(1, await f.E.ContarAsync("core_idempotencia"));

        // Otra clave sí es otro guardado.
        var otra = await PonerAsync(f, Cuerpo(version: 1), "clave-427-otra");
        Assert.Equal(2, otra.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(2, await f.E.ContarAsync("core_bitacora", "entidad = 'fis_credencial' AND accion = 'guardar'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_427_10_si_falla_la_bitacora_de_probar_la_operacion_falla()
    {
        using var f = await EscenarioFiscal.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            servicios: s =>
            {
                s.RemoveAll<IProveedorTimbrado>();
                s.AddSingleton<IProveedorTimbrado>(new ProveedorConClave(new ProveedorSimulado(new RelojAjustable(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero)))));
                var original = s.Last(d => d.ServiceType == typeof(Plataforma.Core.Contratos.IBitacora));
                s.Add(ServiceDescriptor.Describe(
                    typeof(Plataforma.Core.Contratos.IBitacora),
                    p => new BitacoraQueFallaAlProbar((Plataforma.Core.Contratos.IBitacora)(original.ImplementationInstance ?? original.ImplementationFactory?.Invoke(p) ?? ActivatorUtilities.CreateInstance(p, original.ImplementationType!))),
                    original.Lifetime));
            });
        Assert.Equal(HttpStatusCode.OK, (await f.E.ReemplazarAsync(Ruta, f.Admin, Cuerpo())).Estado);
        var r = await f.E.PublicarAsync(Ruta + "/probar", f.Admin, new { ambiente = "pruebas" });
        Assert.NotEqual(HttpStatusCode.OK, r.Estado);
        Assert.Equal(0, await f.E.ContarAsync("core_bitacora", "accion = 'probar'"));
    }
}

internal sealed class BitacoraQueFallaAlProbar(Plataforma.Core.Contratos.IBitacora real) : Plataforma.Core.Contratos.IBitacora
{
    public Task RegistrarAsync(Plataforma.Core.Contratos.EntradaDeBitacora entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return entrada.Accion == "probar" ? throw new InvalidOperationException("Falla simulada de la bitácora.") : real.RegistrarAsync(entrada, cancelacion);
    }
}

/// <summary>El simulador con la clave del proveedor real: así el servidor lo encuentra por «cfdiexpress». Cuenta lo que se le pide.</summary>
internal sealed class ProveedorConClave(ProveedorSimulado real) : IProveedorTimbrado
{
    private int _llamadas;
    private int _probadas;

    /// <summary>Todo lo que no es probar: timbrar, buscar, cancelar, consultar o descargar.</summary>
    public int Llamadas => Volatile.Read(ref _llamadas);

    public int Probadas => Volatile.Read(ref _probadas);

    public string Clave => AdministrarProveedor.ClaveCfdiExpress;

    public bool EsDeDesarrollo => real.EsDeDesarrollo;

    public CapacidadesDeProveedor Capacidades => real.Capacidades;

    public Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c)
    {
        _ = Interlocked.Increment(ref _llamadas);
        return real.TimbrarAsync(s, c);
    }

    public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c)
    {
        _ = Interlocked.Increment(ref _llamadas);
        return real.BuscarAsync(r, c);
    }

    public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c)
    {
        _ = Interlocked.Increment(ref _llamadas);
        return real.CancelarAsync(s, c);
    }

    public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c)
    {
        _ = Interlocked.Increment(ref _llamadas);
        return real.ConsultarEstadoAsync(d, c);
    }

    public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c)
    {
        _ = Interlocked.Increment(ref _llamadas);
        return real.DescargarAsync(uuid, tipo, c);
    }

    public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c)
    {
        _ = Interlocked.Increment(ref _probadas);
        return real.ProbarAsync(c);
    }
}

using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-1221: aislamiento de la línea base entre enlaces (BR-CORE-002; SPEC-SYN-002 §7.1, §8.6). Una línea base real abierta por el enlace B, llamada con el
/// token del enlace A, responde el 404 uniforme en abrir, subir parte y cerrar, y no cambia nada. B es otra sucursal de la misma empresa o una sucursal de
/// otra empresa. Importes y corte con literales propios y distintivos (L4, L42); datos ficticios.
/// </summary>
public sealed class LineaBaseDeOtroEnlacePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string NoExiste = "syn.linea_base.no_existe";

    private static readonly Guid LineaPropia = Guid.Parse("00000000-0000-7000-8000-0000001221a1");
    private static readonly Guid LineaAjena = Guid.Parse("00000000-0000-7000-8000-0000001221b1");
    private static readonly Guid Inexistente = Guid.Parse("00000000-0000-7000-8000-0000001221ff");

    [Theory(Timeout = 240_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC_1221_1_abrir_con_el_id_de_la_linea_base_de_otro_enlace_responde_404_y_no_cambia_nada(bool otraEmpresa)
    {
        await using var e = await EscenarioAsync(otraEmpresa);

        // Un id libre no es un rechazo en la apertura (crea la línea propia, como en la preparación del escenario; el id es un Guid v7 que no se adivina).
        // La referencia del «no existe» es la de subir una parte y cerrar con el mismo id ajeno, y ninguna de las tres llamadas escribe.
        var (r, cambios) = await ConFotoAsync(e.Central, async () => (
            Abrir: await e.Central.ConTokenAsync("linea-base", e.TokenA, AperturaAjena(LineaAjena)),
            Parte: await e.Central.ConTokenAsync(HttpMethod.Put, $"linea-base/{LineaAjena}/partes/2", e.TokenA, Parte(2, VentasDeB2(e))),
            Cierre: await e.Central.ConTokenAsync($"linea-base/{LineaAjena}/cerrar", e.TokenA, "{}")));

        ExigirNoExiste(e, r.Abrir, r.Parte);
        ExigirNoExiste(e, r.Abrir, r.Cierre);
        Assert.Empty(cambios);

        // La apertura propia sigue aceptada: cada uno reanuda la suya y ve solo sus partes.
        var propiaDeA = await e.Central.ConTokenAsync("linea-base", e.TokenA, Apertura(LineaPropia, 3, 1, 1, "101.00"));
        var propiaDeB = await e.Central.ConTokenAsync("linea-base", e.TokenB, AperturaAjena(LineaAjena));
        Assert.Equal(HttpStatusCode.OK, propiaDeA.Estado);
        Assert.Equal("[]", propiaDeA.Cuerpo.GetProperty("recibidas").GetRawText());
        Assert.Equal(HttpStatusCode.OK, propiaDeB.Estado);
        Assert.Equal("[1]", propiaDeB.Cuerpo.GetProperty("recibidas").GetRawText());

        await ExigirControlDeAmbosAsync(e, faltaLaParteDosDeB: true);
    }

    [Theory(Timeout = 240_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC_1221_1_subir_una_parte_a_la_linea_base_de_otro_enlace_responde_404_y_no_cambia_nada(bool otraEmpresa)
    {
        await using var e = await EscenarioAsync(otraEmpresa);

        // La parte 2 falta en B (se insertaría) y la 1 ya está, aquí con otro contenido (diría «parte distinta»).
        foreach (var (numero, contenido) in new[] { (2, VentasDeB2(e)), (1, VentasDeB2(e)) })
        {
            var (ajena, cambios) = await ConFotoAsync(
                e.Central, () => e.Central.ConTokenAsync(HttpMethod.Put, $"linea-base/{LineaAjena}/partes/{numero}", e.TokenA, Parte(numero, contenido)));
            var inexistente = await e.Central.ConTokenAsync(HttpMethod.Put, $"linea-base/{Inexistente}/partes/{numero}", e.TokenA, Parte(numero, contenido));

            ExigirNoExiste(e, ajena, inexistente);
            Assert.Empty(cambios);
        }

        await ExigirControlDeAmbosAsync(e, faltaLaParteDosDeB: true);
    }

    [Theory(Timeout = 240_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AC_1221_1_cerrar_la_linea_base_de_otro_enlace_responde_404_y_no_cambia_nada(bool otraEmpresa)
    {
        await using var e = await EscenarioAsync(otraEmpresa);

        // B ya subió todo: solo le falta cerrar, así que un cierre ajeno tendría efecto.
        Assert.Equal(HttpStatusCode.OK, (await SubirParteDosDeBAsync(e)).Estado);

        var (ajena, cambios) = await ConFotoAsync(e.Central, () => e.Central.ConTokenAsync($"linea-base/{LineaAjena}/cerrar", e.TokenA, "{}"));
        var inexistente = await e.Central.ConTokenAsync($"linea-base/{Inexistente}/cerrar", e.TokenA, "{}");

        ExigirNoExiste(e, ajena, inexistente);
        Assert.Empty(cambios);

        await ExigirControlDeAmbosAsync(e, faltaLaParteDosDeB: false);
    }

    /// <summary>A con su línea abierta sin partes; B con la suya abierta (2 partes, 3 ventas por 2417.63, corte 7041) y la parte 1 subida.</summary>
    private async Task<Escenario> EscenarioAsync(bool otraEmpresa)
    {
        var central = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: ModuloDeVentasDePrueba.Servicios(new()));
        _ = await central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var sucursalB = EscenarioDeSesion.OtraSucursalId;
        var sesionB = EscenarioCentral.Sesion;
        if (otraEmpresa)
        {
            sucursalB = EscenarioDeSesion.SucursalDeOtraEmpresaId;
            sesionB = sesionB with { EmpresaId = EscenarioDeSesion.OtraEmpresaId };
            _ = await central.EjecutarSqlAsync(
                $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{sucursalB}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'S3', 'Sucursal Tres', UTC_TIMESTAMP(3))");
        }

        var (_, tokenA, servidorA) = await central.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        var (tokenB, servidorB) = await EnlazarAsync(central, sesionB, sucursalB);
        var e = new Escenario(central, tokenA, tokenB, sucursalB, servidorA, servidorB);

        Assert.Equal(HttpStatusCode.OK, (await central.ConTokenAsync("linea-base", tokenA, Apertura(LineaPropia, 3, 1, 1, "101.00"))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await central.ConTokenAsync("linea-base", tokenB, AperturaAjena(LineaAjena))).Estado);
        var primera = "[" + Venta(0xb1, sucursalB, 1000.21m) + "," + Venta(0xb2, sucursalB, 1000.30m) + "]";
        Assert.Equal(HttpStatusCode.OK, (await central.ConTokenAsync(HttpMethod.Put, $"linea-base/{LineaAjena}/partes/1", tokenB, Parte(1, primera))).Estado);
        Assert.Equal("abierta|2|1|sin cerrar", await FilaDeLineaAsync(central, LineaAjena));
        return e;
    }

    private static async Task<(string Token, ServidorDePrueba Servidor)> EnlazarAsync(EscenarioCentral central, SesionDelPortal sesion, Guid sucursal)
    {
        if (sesion == EscenarioCentral.Sesion)
        {
            var (_, token, propio) = await central.EnlaceConTokenAsync(sucursal);
            return (token, propio);
        }

        // La sucursal de otra empresa: el código lo emite una sesión del portal de esa empresa.
        string codigo;
        await using (var alcance = central.Servicios.CreateAsyncScope())
        {
            var emitido = await alcance.ServiceProvider.GetRequiredService<GenerarCodigoDeEnlace>()
                .EjecutarAsync(sesion, sucursal, "adoptar", CancellationToken.None);
            Assert.True(emitido.EsCorrecto, emitido.Error?.Codigo);
            codigo = emitido.Valor.Codigo;
        }

        var servidor = new ServidorDePrueba();
        var alta = await central.AltaAsync(codigo, servidor.ClavePublica);
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var enlaceId = Guid.Parse(alta.Cuerpo.GetProperty("enlaceId").GetString()!);
        var desafio = await central.DesafioAsync(enlaceId);
        var acceso = await central.AccesoAsync(enlaceId, desafio, servidor.Firmar(desafio));
        return (acceso.Cuerpo.GetProperty("token").GetString()!, servidor);
    }

    /// <summary>El 404 uniforme, igual byte a byte (sin la correlación) al de la referencia, y sin datos de la línea de B.</summary>
    private static void ExigirNoExiste(
        Escenario e, (HttpStatusCode Estado, string Texto, System.Text.Json.JsonElement Cuerpo) ajena,
        (HttpStatusCode Estado, string Texto, System.Text.Json.JsonElement Cuerpo) referencia)
    {
        Assert.Equal(HttpStatusCode.NotFound, ajena.Estado);
        Assert.Equal(NoExiste, ajena.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.NotFound, referencia.Estado);
        Assert.Equal(NoExiste, referencia.Cuerpo.GetProperty("codigo").GetString());

        var cuerpo = SinCorrelacion(ajena.Texto);
        Assert.Equal(SinCorrelacion(referencia.Texto), cuerpo);
        foreach (var dato in new[] { "7041", "2417.63", e.SucursalB.ToString(), e.SucursalB.ToString("N"), LineaAjena.ToString() })
        {
            Assert.DoesNotContain(dato, cuerpo, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string SinCorrelacion(string texto)
    {
        var cuerpo = JsonNode.Parse(texto)!.AsObject();
        Assert.True(cuerpo.Remove("correlacion"));
        return cuerpo.ToJsonString();
    }

    /// <summary>AC-1221-3: B completa y cierra su línea como siempre, y A la suya; cada sucursal queda con sus ventas y su corte.</summary>
    private static async Task ExigirControlDeAmbosAsync(Escenario e, bool faltaLaParteDosDeB)
    {
        if (faltaLaParteDosDeB)
        {
            Assert.Equal(HttpStatusCode.OK, (await SubirParteDosDeBAsync(e)).Estado);
        }

        var cierreB = await e.Central.ConTokenAsync($"linea-base/{LineaAjena}/cerrar", e.TokenB, "{}");
        Assert.Equal(HttpStatusCode.OK, cierreB.Estado);
        Assert.Equal(7041, cierreB.Cuerpo.GetProperty("corte").GetInt64());

        var propia = "[" + Venta(0xa1, EscenarioDeSesion.SucursalId, 101.00m) + "]";
        Assert.Equal(HttpStatusCode.OK, (await e.Central.ConTokenAsync(HttpMethod.Put, $"linea-base/{LineaPropia}/partes/1", e.TokenA, Parte(1, propia))).Estado);
        var cierreA = await e.Central.ConTokenAsync($"linea-base/{LineaPropia}/cerrar", e.TokenA, "{}");
        Assert.Equal(HttpStatusCode.OK, cierreA.Estado);
        Assert.Equal(3, cierreA.Cuerpo.GetProperty("corte").GetInt64());

        Assert.Equal("101.00", await VentasDeAsync(e.Central, EscenarioDeSesion.SucursalId));
        Assert.Equal("2417.63", await VentasDeAsync(e.Central, e.SucursalB));
    }

    private static Task<(HttpStatusCode Estado, string Texto, System.Text.Json.JsonElement Cuerpo)> SubirParteDosDeBAsync(Escenario e) =>
        e.Central.ConTokenAsync(HttpMethod.Put, $"linea-base/{LineaAjena}/partes/2", e.TokenB, Parte(2, VentasDeB2(e)));

    private static string VentasDeB2(Escenario e) => "[" + Venta(0xb3, e.SucursalB, 417.12m) + "]";

    private static string Venta(int n, Guid sucursal, decimal importe) =>
        ModuloDeVentasDePrueba.Cuerpo(Guid.Parse("00000000-0000-7000-8000-" + (0x12210000 + n).ToString("x12", CultureInfo.InvariantCulture)), sucursal, importe, "2026-11-29");

    private static string AperturaAjena(Guid id) => Apertura(id, 7041, 2, 3, "2417.63");

    private static string Apertura(Guid id, long corte, int partes, int ventas, string importe) =>
        "{\"id\":\"" + id + "\",\"epoca\":1,\"corte\":" + corte.ToString(CultureInfo.InvariantCulture) + ",\"partes\":" + partes.ToString(CultureInfo.InvariantCulture)
        + ",\"totales\":[{\"modulo\":\"pruebad\",\"totales\":{\"ventas\":" + ventas.ToString(CultureInfo.InvariantCulture) + ",\"importe\":" + importe + "}}]}";

    private static string Parte(int numero, string contenido) =>
        "{\"modulo\":\"pruebad\",\"numero\":" + numero.ToString(CultureInfo.InvariantCulture) + ",\"resumen\":\"" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(contenido)))
        + "\",\"contenido\":" + System.Text.Json.JsonSerializer.Serialize(contenido) + "}";

    private static async Task<string?> FilaDeLineaAsync(EscenarioCentral c, Guid id) =>
        Convert.ToString(await c.EscalarAsync($"SELECT CONCAT_WS('|', estado, partes, version, IFNULL(cerrada_en, 'sin cerrar')) FROM syn_linea_base WHERE id = UUID_TO_BIN('{id}')"), CultureInfo.InvariantCulture);

    private static async Task<string?> VentasDeAsync(EscenarioCentral c, Guid sucursal) =>
        Convert.ToString(await c.EscalarAsync($"SELECT SUM(importe) FROM prueba_venta WHERE sucursal_id = UUID_TO_BIN('{sucursal}')"), CultureInfo.InvariantCulture);

    /// <summary>AC-1221-2: ejecuta la llamada y dice qué tablas cambiaron en filas o en <c>CHECKSUM TABLE</c> (todas salvo <c>core_idempotencia</c>, que no es del recurso).</summary>
    private static async Task<(T Resultado, IReadOnlyList<string> Cambios)> ConFotoAsync<T>(EscenarioCentral c, Func<Task<T>> llamada)
    {
        var antes = await FotoAsync(c);
        var resultado = await llamada();
        var despues = await FotoAsync(c);
        return (resultado, [.. antes.Keys.Union(despues.Keys).Where(t => antes.GetValueOrDefault(t) != despues.GetValueOrDefault(t))]);
    }

    private static async Task<SortedDictionary<string, (long Filas, long Suma)>> FotoAsync(EscenarioCentral c)
    {
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var comando = new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion))
        await using (var lector = await comando.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        foreach (var esperada in new[] { "syn_linea_base", "syn_linea_base_parte", "syn_estado_sucursal", "prueba_venta", "core_bitacora" })
        {
            Assert.Contains(esperada, tablas);
        }

        var foto = new SortedDictionary<string, (long, long)>(StringComparer.Ordinal);
        foreach (var tabla in tablas.Where(t => t != "core_idempotencia"))
        {
            await using var contar = new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion);
            var filas = Convert.ToInt64(await contar.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var sumar = new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion);
            await using var suma = await sumar.ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla] = (filas, suma.IsDBNull(1) ? 0 : suma.GetInt64(1));
        }

        return foto;
    }

    private sealed record Escenario(EscenarioCentral Central, string TokenA, string TokenB, Guid SucursalB, ServidorDePrueba ServidorA, ServidorDePrueba ServidorB) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            ServidorA.Dispose();
            ServidorB.Dispose();
            await Central.DisposeAsync();
        }
    }
}

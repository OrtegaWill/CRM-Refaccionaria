using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-1051 (SPEC-SYN-001 §7; ADR-018, decisión 2): una PC tiene a lo más un código vigente, aunque se pidan varios a la vez desde la sucursal o por orden del
/// central. La carrera es forzada: una conexión aparte retiene la fila de la PC, las peticiones se detienen en la base y solo entonces se suelta. Literales
/// propios (L4); datos ficticios.
/// </summary>
public sealed class GenerarCodigoConcurrentePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string De(string id) => $"pc_id = UUID_TO_BIN('{id}')";

    private static string Vigente(EscenarioDeSesion e, string id) =>
        $"{De(id)} AND usado_en IS NULL AND vence_en > '{e.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'";

    private static string Resumen(string codigo) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(codigo)));

    private static async Task<string> RegistradaAsync(EscenarioDeSesion e, string admin, string nombre)
    {
        var registrada = await e.RegistrarAsync(admin, nombre);
        Assert.Equal(HttpStatusCode.Created, registrada.Estado);
        return registrada.Propiedad("id")!;
    }

    /// <summary>Retiene la fila de la PC hasta que se suelta la transacción.</summary>
    private static async Task<MySqlConnection> RetenerPcAsync(EscenarioDeSesion e, string id)
    {
        var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand($"START TRANSACTION; SELECT id FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}') FOR UPDATE", conexion);
        Assert.NotNull(await comando.ExecuteScalarAsync());
        return conexion;
    }

    private static async Task SoltarAsync(MySqlConnection conexion)
    {
        await using var comando = new MySqlCommand("COMMIT", conexion);
        _ = await comando.ExecuteNonQueryAsync();
    }

    /// <summary>Espera a que haya <paramref name="cuantas"/> consultas de SYN detenidas en esta base; falla limpia si no llegan (DEC-103).</summary>
    private static async Task EsperarDetenidasAsync(EscenarioDeSesion e, int cuantas)
    {
        await using var observador = new MySqlConnection(e.Cadena);
        await observador.OpenAsync();
        await using var consulta = new MySqlCommand(
            "SELECT COUNT(*) FROM information_schema.processlist WHERE db = DATABASE() AND id <> CONNECTION_ID() AND command = 'Query' AND time >= 1 AND info LIKE '%syn\\_%'",
            observador);
        var limite = DateTime.UtcNow.AddSeconds(20);
        while (Convert.ToInt32(await consulta.ExecuteScalarAsync(), CultureInfo.InvariantCulture) < cuantas)
        {
            Assert.True(DateTime.UtcNow < limite, $"No se detuvieron {cuantas} peticiones en la base.");
            await Task.Delay(50);
        }
    }

    private static async Task<ResultadoDeOrden> AltaPorOrdenAsync(EscenarioDeSesion e, string id, string codigo)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        var p = alcance.ServiceProvider;
        var contexto = p.GetRequiredService<ContextoDeOrdenDelCentral>();
        contexto.OrganizacionId = EscenarioDeSesion.OrganizacionId;
        contexto.EmpresaId = EscenarioDeSesion.EmpresaId;
        contexto.SucursalId = EscenarioDeSesion.SucursalId;
        var orden = p.GetServices<IOrdenDelCentral>().Single(o => o.Tipo == "altaPc");
        var cuerpo = $$"""{"dispositivoId":"{{id}}","nombre":"Caja 1","tipo":"caja","resumen":"{{Resumen(codigo)}}","venceEn":"{{e.Reloj.Ahora.AddMinutes(15):O}}"}""";
        return (await p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await orden.EjecutarAsync(new OrdenDelCentral(Guid.CreateVersion7(), "altaPc", cuerpo, null), ct)),
            CancellationToken.None)).Valor;
    }

    [Theory(Timeout = 240_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IT1051_1_dos_peticiones_simultaneas_responden_201_y_dejan_un_solo_codigo_vigente(bool conCodigoPrevio)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var id = await RegistradaAsync(e, admin, "Caja 1");
        if (conCodigoPrevio)
        {
            Assert.Equal(HttpStatusCode.Created, (await e.GenerarCodigoAsync(admin, id)).Estado);
        }

        await using var retenida = await RetenerPcAsync(e, id);
        var tareas = Enumerable.Range(0, 2).Select(_ => Task.Run(() => e.GenerarCodigoAsync(admin, id))).ToArray();
        await EsperarDetenidasAsync(e, 2);
        Assert.All(tareas, t => Assert.False(t.IsCompleted, "Una petición terminó sin esperar la fila de la PC."));
        await SoltarAsync(retenida);
        var respuestas = await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(90));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Created], respuestas.Select(r => r.Estado));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", Vigente(e, id)));
        Assert.Equal(conCodigoPrevio ? 3L : 2L, await e.ContarAsync("syn_codigo_activacion", De(id)));

        // El vigente es uno de los dos entregados; el otro ya no sirve y el vigente activa la PC.
        var vigente = await e.ConsultarEscalarAsync<string>($"SELECT HEX(resumen) FROM syn_codigo_activacion WHERE {Vigente(e, id)}");
        var codigos = respuestas.Select(r => r.Propiedad("codigo")!).ToList();
        var sirve = Assert.Single(codigos, c => Resumen(c) == vigente);
        var anulado = Assert.Single(codigos, c => c != sirve);
        using var pc = new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave());
        var rechazo = await e.ActivarAsync(anulado, pc);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.activacion.no_valida"), (rechazo.Estado, rechazo.Codigo));
        Assert.Equal(HttpStatusCode.Created, (await e.ActivarAsync(sirve, pc)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1051_2_generar_en_la_sucursal_y_la_orden_altaPc_del_central_a_la_vez_dejan_un_solo_codigo_vigente()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var id = await RegistradaAsync(e, admin, "Caja 1");

        // La orden llega cuando la emisión de la sucursal ya espera en la fila de la PC: corre después y debe ver y anular su código.
        await using var retenida = await RetenerPcAsync(e, id);
        var local = Task.Run(() => e.GenerarCodigoAsync(admin, id));
        await EsperarDetenidasAsync(e, 1);
        var orden = Task.Run(() => AltaPorOrdenAsync(e, id, "10511051"));
        await EsperarDetenidasAsync(e, 2);
        await SoltarAsync(retenida);

        Assert.Equal(HttpStatusCode.Created, (await local.WaitAsync(TimeSpan.FromSeconds(90))).Estado);
        var resultado = await orden.WaitAsync(TimeSpan.FromSeconds(90));
        Assert.Equal(("ejecutada", (string?)null), (resultado.Estado, resultado.Detalle));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", Vigente(e, id)));
        Assert.Equal(2L, await e.ContarAsync("syn_codigo_activacion", De(id)));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1051_3_generar_mientras_se_usa_el_codigo_vigente_no_se_cruza_con_la_activacion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var id = await RegistradaAsync(e, admin, "Caja 1");
        var previo = (await e.GenerarCodigoAsync(admin, id)).Propiedad("codigo")!;
        using var pc = new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave());

        // Primero espera la emisión y después la activación: si la emisión tomara la PC antes que el código, las dos se cruzarían (1213).
        await using var retenida = await RetenerPcAsync(e, id);
        var generar = Task.Run(() => e.GenerarCodigoAsync(admin, id));
        await EsperarDetenidasAsync(e, 1);
        var activar = Task.Run(() => e.ActivarAsync(previo, pc));
        await EsperarDetenidasAsync(e, 2);
        await SoltarAsync(retenida);

        var generado = await generar.WaitAsync(TimeSpan.FromSeconds(90));
        var activacion = await activar.WaitAsync(TimeSpan.FromSeconds(90));
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity), (generado.Estado, activacion.Estado));
        Assert.Equal("syn.activacion.no_valida", activacion.Codigo);
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", Vigente(e, id)));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{id}') AND estado = 'pendiente'"));
    }
}

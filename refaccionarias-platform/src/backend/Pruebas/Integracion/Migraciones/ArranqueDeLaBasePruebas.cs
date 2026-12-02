using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// Endurecimiento del arranque (IT-015, punto 10; DEC-063; ADR-014 D5): reintentos acotados al conectar con MySQL y modo «solo
/// verificar» de las migraciones en producción.
/// </summary>
public sealed class ArranqueDeLaBasePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>
    /// Un reenviador TCP hacia el MySQL real que empieza apagado: mientras no se enciende, nadie escucha en su puerto y conectarse es
    /// rechazar. Simula una base que todavía no responde cuando el servidor arranca.
    /// </summary>
    private sealed class BaseIntermitente : IAsyncDisposable
    {
        private readonly string _servidor;
        private readonly int _puertoReal;
        private readonly List<Task> _tareas = [];
        private readonly CancellationTokenSource _fin = new();
        private TcpListener? _escucha;

        public BaseIntermitente(string servidor, int puertoReal)
        {
            _servidor = servidor;
            _puertoReal = puertoReal;
            using var libre = new TcpListener(IPAddress.Loopback, 0);
            libre.Start();
            Puerto = ((IPEndPoint)libre.LocalEndpoint).Port;
        }

        public int Puerto { get; }

        public bool Encendida => _escucha is not null;

        public void Encender()
        {
            _escucha = new TcpListener(IPAddress.Loopback, Puerto);
            _escucha.Start();
            _tareas.Add(Task.Run(AceptarAsync));
        }

        private async Task AceptarAsync()
        {
            try
            {
                while (!_fin.IsCancellationRequested)
                {
                    var cliente = await _escucha!.AcceptTcpClientAsync(_fin.Token);
                    _tareas.Add(Task.Run(() => ReenviarAsync(cliente)));
                }
            }
            catch (OperationCanceledException)
            {
                // Fin de la prueba.
            }
        }

        private async Task ReenviarAsync(TcpClient cliente)
        {
            using (cliente)
            using (var real = new TcpClient())
            {
                try
                {
                    await real.ConnectAsync(_servidor, _puertoReal, _fin.Token);
                    var a = cliente.GetStream();
                    var b = real.GetStream();
                    await Task.WhenAny(a.CopyToAsync(b, _fin.Token), b.CopyToAsync(a, _fin.Token));
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    // Una conexión que se corta al apagar la prueba.
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _fin.CancelAsync();
            _escucha?.Stop();
            try
            {
                await Task.WhenAll(_tareas);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
                // Ya no importa.
            }

            _fin.Dispose();
        }
    }

    private async Task<(string CadenaAlProxy, BaseIntermitente Proxy)> BaseTrasUnProxyAsync()
    {
        var real = await MySql.CrearBaseVaciaAsync();
        var proxy = new BaseIntermitente(MySql.Servidor, MySql.Puerto);
        var cadena = new MySqlConnectionStringBuilder(real) { Server = "127.0.0.1", Port = (uint)proxy.Puerto, ConnectionTimeout = 3 }.ConnectionString;
        return (cadena, proxy);
    }

    // ---- reintentos acotados ----

    [Fact(Timeout = 60_000)] // DEC-103: si se cuelga (p. ej. con reintentos sin tope), falla por su cuenta a los 60 s
    public async Task AC_IT015_10_con_la_base_caida_al_principio_se_reintenta_y_se_conecta_cuando_aparece()
    {
        var (cadena, proxy) = await BaseTrasUnProxyAsync();
        await using var _ = proxy;
        var esperas = 0;
        var reintentos = new ReintentosDeConexion(
            5,
            TimeSpan.FromMilliseconds(10),
            (_, _) =>
            {
                esperas++;
                if (esperas == 2)
                {
                    proxy.Encender();
                }

                return Task.CompletedTask;
            });

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema(), reintentos).EjecutarAsync([DeclaracionCore.Declaracion]);

        // Los dos primeros intentos fallaron (con la base apagada), el tercero conectó y migró.
        Assert.Equal(2, esperas);
        Assert.Equal(["core:0001", "core:0002", "core:0003", "core:0004", "core:0005", "core:0006", "core:0007", "core:0008", "core:0009"], aplicadas);
    }

    [Fact(Timeout = 60_000)] // DEC-103: si se cuelga (p. ej. con reintentos sin tope), falla por su cuenta a los 60 s
    public async Task AC_IT015_10_los_reintentos_son_acotados_y_al_agotarse_sube_el_error_original()
    {
        var (cadena, proxy) = await BaseTrasUnProxyAsync();
        await using var _ = proxy;
        var esperas = 0;
        var reintentos = new ReintentosDeConexion(4, TimeSpan.Zero, (_, _) =>
        {
            esperas++;
            return Task.CompletedTask;
        });

        var error = await Assert.ThrowsAsync<MySqlException>(() =>
            new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema(), reintentos).EjecutarAsync([DeclaracionCore.Declaracion]));

        // Cuatro intentos en total: tres esperas entre ellos, y ninguna después del último.
        Assert.Equal(3, esperas);
        Assert.True(error.IsTransient);
    }

    [Fact(Timeout = 60_000)] // DEC-103: si se cuelga (p. ej. con reintentos sin tope), falla por su cuenta a los 60 s
    public async Task AC_IT015_10_un_fallo_que_no_es_de_conexion_no_se_reintenta()
    {
        var real = await MySql.CrearBaseVaciaAsync();
        var mala = new MySqlConnectionStringBuilder(real) { Password = "no-es-esta" }.ConnectionString;
        var esperas = 0;
        var reintentos = new ReintentosDeConexion(5, TimeSpan.Zero, (_, _) =>
        {
            esperas++;
            return Task.CompletedTask;
        });

        await Assert.ThrowsAsync<MySqlException>(() =>
            new EjecutorMigraciones(mala, RutaDeMigracionesDelProducto, new RelojSistema(), reintentos).EjecutarAsync([DeclaracionCore.Declaracion]));

        Assert.Equal(0, esperas);
    }

    [Fact]
    public async Task AC_IT015_10_el_servidor_espera_a_la_base_al_arrancar_en_lugar_de_abortar()
    {
        var (cadena, proxy) = await BaseTrasUnProxyAsync();
        await using var _ = proxy;
        // La base «aparece» medio segundo después de arrancar; el servidor reintenta cada segundo.
        var aparece = Task.Run(async () =>
        {
            await Task.Delay(500);
            proxy.Encender();
        });
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            ["Plataforma:Migraciones:ReintentosDeConexion"] = "6",
            ["Plataforma:Migraciones:EsperaEntreReintentosSegundos"] = "1",
        });

        using var cliente = fabrica.CreateClient();
        await aparece;

        Assert.True(proxy.Encendida);
        // Los guiones de CORE que trae el producto (no una cuenta fija): todos aplicados, en orden y sin huecos.
        var guionesDeCore = Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "*.sql").Count();
        Assert.Equal(Enumerable.Range(1, guionesDeCore).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)), await Leer(cadena, "SELECT orden FROM core_migracion ORDER BY orden"));
    }

    [Fact(Timeout = 60_000)] // DEC-103: si se cuelga (p. ej. con reintentos sin tope), falla por su cuenta a los 60 s
    public async Task AC_IT015_10_si_la_base_nunca_aparece_el_servidor_no_arranca_despues_de_sus_reintentos()
    {
        var (cadena, proxy) = await BaseTrasUnProxyAsync();
        await using var _ = proxy;
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            ["Plataforma:Migraciones:ReintentosDeConexion"] = "3",
            ["Plataforma:Migraciones:EsperaEntreReintentosSegundos"] = "0",
        });

        Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());
    }

    // ---- solo verificar (producción) ----

    private static string RutaSinElUltimo()
    {
        var destino = Directory.CreateTempSubdirectory("plataforma-core-sin-ultimo-").FullName;
        Directory.CreateDirectory(Path.Combine(destino, "core"));
        foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "*.sql").Where(g => !Path.GetFileName(g).StartsWith("0005_", StringComparison.Ordinal) && !Path.GetFileName(g).StartsWith("0006_", StringComparison.Ordinal) && !Path.GetFileName(g).StartsWith("0007_", StringComparison.Ordinal) && !Path.GetFileName(g).StartsWith("0008_", StringComparison.Ordinal) && !Path.GetFileName(g).StartsWith("0009_", StringComparison.Ordinal)))
        {
            File.Copy(guion, Path.Combine(destino, "core", Path.GetFileName(guion)));
        }

        return destino;
    }

    private static async Task<List<string>> Leer(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private sealed class TerminalReal : IVerificadorDispositivo
    {
        public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion) => Task.FromResult<DispositivoVerificado?>(null);
    }

    private static FabricaAnfitrion EnProduccion(string cadena, string ruta) =>
        new FabricaAnfitrion().ConEntorno("Production").ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = ruta,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Migraciones:ReintentosDeConexion"] = "2",
            ["Plataforma:Migraciones:EsperaEntreReintentosSegundos"] = "0",
        }).ConServicios(s => s.AddSingleton<IVerificadorDispositivo, TerminalReal>());

    [Fact]
    public async Task AC_IT015_10_en_produccion_con_las_migraciones_apagadas_solo_verifica_y_no_migra()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        await new EjecutorMigraciones(cadena, RutaSinElUltimo(), new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);

        // Falta core:0005: el servidor no arranca, dice cuál falta y no la aplica.
        using var fabrica = EnProduccion(cadena, RutaDeMigracionesDelProducto);
        var error = Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());

        Assert.Contains("core:0005", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(["1", "2", "3", "4"], await Leer(cadena, "SELECT orden FROM core_migracion ORDER BY orden"));
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'core_bitacora'"));
    }

    [Fact]
    public async Task AC_IT015_10_en_produccion_una_base_vacia_tampoco_se_migra_sola_y_el_mensaje_lista_lo_que_falta()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();

        using var fabrica = EnProduccion(cadena, RutaDeMigracionesDelProducto);
        var error = Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());

        Assert.Contains("core:0001", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("core:0004", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
    }

    [Fact]
    public async Task AC_IT015_10_en_produccion_con_todo_aplicado_arranca_y_no_toca_la_base()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema())
            .EjecutarAsync([DeclaracionCore.Declaracion, Plataforma.Sincronizacion.Contratos.DeclaracionSincronizacion.Declaracion, Plataforma.Catalogo.Contratos.DeclaracionCatalogo.Declaracion, Plataforma.Terceros.Contratos.DeclaracionTerceros.Declaracion, Plataforma.Inventarios.Contratos.DeclaracionInventarios.Declaracion]);
        var antes = await Leer(cadena, "SELECT orden, nombre, huella, aplicada_en FROM core_migracion ORDER BY orden");

        using var fabrica = EnProduccion(cadena, RutaDeMigracionesDelProducto);
        using var cliente = fabrica.CreateClient();

        Assert.Equal(antes, await Leer(cadena, "SELECT orden, nombre, huella, aplicada_en FROM core_migracion ORDER BY orden"));
    }

    [Fact]
    public async Task AC_IT015_10_en_produccion_un_guion_aplicado_que_cambio_impide_arrancar()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var ruta = Directory.CreateTempSubdirectory("plataforma-core-copia-").FullName;
        Directory.CreateDirectory(Path.Combine(ruta, "core"));
        foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, "core"), "*.sql"))
        {
            File.Copy(guion, Path.Combine(ruta, "core", Path.GetFileName(guion)));
        }

        await new EjecutorMigraciones(cadena, ruta, new RelojSistema()).EjecutarAsync([DeclaracionCore.Declaracion]);
        var primero = Directory.EnumerateFiles(Path.Combine(ruta, "core"), "0001_*.sql").Single();
        await File.AppendAllTextAsync(primero, "\n-- cambiado después de aplicarse\n");

        using var fabrica = EnProduccion(cadena, ruta);
        var error = Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());

        Assert.Contains("0001_", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("modificado", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AC_IT015_10_en_desarrollo_con_las_migraciones_apagadas_no_toca_la_base_ni_la_verifica()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        });

        using var cliente = fabrica.CreateClient();

        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
    }

    [Fact(Timeout = 60_000)] // DEC-103: si se cuelga (p. ej. con reintentos sin tope), falla por su cuenta a los 60 s
    public async Task AC_IT015_10_en_produccion_si_la_base_no_responde_al_verificar_se_reintenta_y_luego_no_arranca()
    {
        var (cadena, proxy) = await BaseTrasUnProxyAsync();
        await using var _ = proxy;

        using var fabrica = EnProduccion(cadena, RutaDeMigracionesDelProducto);

        Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());
    }
}

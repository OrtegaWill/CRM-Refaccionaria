using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-727b (SYN-04, DEC-265): línea base de la historia previa al enlazar en modo «adoptar» (SPEC-SYN-002 §8.6 pasos 3 a 6; CP-SYN-71). Corre los comandos
/// reales <c>enlazar-central</c>, <c>subir-linea-base</c> y <c>abandonar-linea-base</c> contra un central simulado, con identificadores iguales. Datos ficticios;
/// literales propios (L4).
/// </summary>
public sealed class LineaBaseAlAdoptarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Retencion = "linea_base_pendiente";
    private const string Detenido = "SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND envio_detenido = 'linea_base_pendiente'";
    private const string Recibido = "SELECT COALESCE(recibido_hasta, 0) FROM syn_enlace WHERE vigente = 1";

    private sealed class Adopcion : IAsyncDisposable
    {
        private readonly string _carpeta;

        private Adopcion(EscenarioCentral central, EscenarioDeSesion sucursal, EstadoDeExportadorDePrueba estadoSucursal, EstadoDeExportadorDePrueba estadoCentral, string carpeta)
        {
            Central = central;
            Sucursal = sucursal;
            EstadoSucursal = estadoSucursal;
            EstadoCentral = estadoCentral;
            _carpeta = carpeta;
            Archivo = Path.Combine(carpeta, "enlace.key");
        }

        public EscenarioCentral Central { get; }

        public EscenarioDeSesion Sucursal { get; }

        public EstadoDeExportadorDePrueba EstadoSucursal { get; }

        public EstadoDeExportadorDePrueba EstadoCentral { get; }

        public string Archivo { get; }

        public RedSimulada Red => Central.Red;

        public static async Task<Adopcion> CrearAsync(MySqlDesechable mysql, string migraciones, int ventasPrevias)
        {
            var estadoCentral = new EstadoDeExportadorDePrueba { FilasPorBloque = 10 };
            var estadoSucursal = new EstadoDeExportadorDePrueba { FilasPorBloque = 10 };
            var central = await EscenarioCentral.CrearAsync(mysql, migraciones, servicios: ModuloDeVentasDePrueba.Servicios(estadoCentral));
            _ = await central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
            var carpeta = Directory.CreateTempSubdirectory("it727b-clave-").FullName;
            var delEnlace = central.ServiciosDeSucursal();
            var delModulo = ModuloDeVentasDePrueba.Servicios(estadoSucursal);
            var sucursal = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(
                mysql, migraciones,
                new Dictionary<string, string?>
                {
                    ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = Path.Combine(carpeta, "enlace.key"),
                    ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
                },
                servicios: x =>
                {
                    delEnlace(x);
                    delModulo(x);
                }));
            await sucursal.EjecutarAsync(ModuloDeVentasDePrueba.TablaDeVentas);
            var adopcion = new Adopcion(central, sucursal, estadoSucursal, estadoCentral, carpeta);
            for (var n = 1; n <= ventasPrevias; n++)
            {
                _ = await adopcion.EnAlcanceAsync(async s =>
                {
                    await LineaBasePruebas.VenderAsync(s, n);
                    return 0;
                });
            }

            return adopcion;
        }

        public async Task<T> EnAlcanceAsync<T>(Func<IServiceProvider, Task<T>> trabajo)
        {
            await using var alcance = Sucursal.Servicios.CreateAsyncScope();
            return await trabajo(alcance.ServiceProvider);
        }

        /// <summary>Corre el comando del servidor (el punto de entrada real) con el mismo entorno de la sucursal y las tareas automáticas apagadas.</summary>
        public async Task<(int Salida, string Texto, string Errores)> ComandoAsync(params string[] args)
        {
            using var salida = new StringWriter();
            using var errores = new StringWriter();
            var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, Entorno);
            return (codigo, salida.ToString(), errores.ToString());
        }

        public Task<(int Salida, string Texto, string Errores)> EnlazarAsync(string codigo) =>
            ComandoAsync("enlazar-central", "--url", EscenarioCentral.Url, "--codigo", codigo);

        private void Entorno(WebApplicationBuilder constructor)
        {
            constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = Sucursal.Cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = Archivo,
                ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
                ["Plataforma:Sincronizacion:LineaBase:ConciliacionAutomatica"] = "false",
            });
            Central.ServiciosDeSucursal()(constructor.Services);
            ModuloDeVentasDePrueba.Servicios(EstadoSucursal)(constructor.Services);
            constructor.Services.AddSingleton<IReloj>(Central.Reloj);
        }

        public Task<VueltaDelEnlace> VueltaAsync() => EnAlcanceAsync(p => p.GetRequiredService<EnviarAlCentral>().EjecutarAsync(CancellationToken.None));

        public Task<VueltaDelEnlace> LatidoAsync() => EnAlcanceAsync(p => p.GetRequiredService<EnviarLatido>().EjecutarAsync(CancellationToken.None));

        public async Task<long> EnCentralAsync(string sql) => Convert.ToInt64(await Central.EscalarAsync(sql), CultureInfo.InvariantCulture);

        public Task<long> EnSucursalAsync(string sql) => Sucursal.ConsultarEscalarAsync<long>(sql);

        public async ValueTask DisposeAsync()
        {
            Sucursal.Dispose();
            await Central.DisposeAsync();
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    private Task<Adopcion> CrearAsync(int ventasPrevias) => Adopcion.CrearAsync(MySql, RutaDeMigracionesDelProducto, ventasPrevias);

    private static async Task EnlazarAdoptandoAsync(Adopcion a, string modo = "adoptar")
    {
        var codigo = await a.Central.CodigoAsync(EscenarioDeSesion.SucursalId, modo);
        var (salida, texto, errores) = await a.EnlazarAsync(codigo.Codigo);
        Assert.True(salida == 0, errores + texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task L1_BR_SYN_enlazar_adoptando_retiene_el_envio_el_latido_sale_y_no_viaja_ningun_evento_de_la_historia_previa()
    {
        await using var a = await CrearAsync(50);

        var codigo = await a.Central.CodigoAsync(EscenarioDeSesion.SucursalId);
        var (salida, texto, errores) = await a.EnlazarAsync(codigo.Codigo);

        Assert.True(salida == 0, errores);
        Assert.Contains("subir-linea-base", texto, StringComparison.Ordinal);
        Assert.Contains("no se envían eventos", texto, StringComparison.Ordinal);
        Assert.Equal(1, await a.EnSucursalAsync(Detenido));
        Assert.Equal(50, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));

        Assert.Equal(VueltaDelEnlace.Detenida, await a.VueltaAsync());
        Assert.Equal(VueltaDelEnlace.Enviada, await a.LatidoAsync());

        Assert.Equal(0, a.Red.LlamadasA("/eventos"));
        Assert.Equal(0, await a.EnSucursalAsync(Recibido));
        Assert.Equal(0, await a.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(1, a.Red.LlamadasA("/latido"));
    }

    [Fact(Timeout = 300_000)]
    public async Task L2_CP_SYN_71_aceptada_el_central_queda_en_el_corte_y_la_venta_nueva_viaja_desde_corte_mas_uno_sin_faltar_ni_duplicar()
    {
        await using var a = await CrearAsync(50);
        await EnlazarAdoptandoAsync(a);

        var (salida, texto, errores) = await a.ComandoAsync("subir-linea-base");

        Assert.True(salida == 0, errores + texto);
        Assert.Contains("corte 50", texto, StringComparison.Ordinal);
        Assert.Contains("aceptada", texto, StringComparison.Ordinal);
        Assert.Equal(50, await a.EnCentralAsync("SELECT recibido_hasta FROM syn_estado_sucursal"));
        Assert.Equal(50, await a.EnCentralAsync("SELECT aplicado_hasta FROM syn_estado_sucursal"));
        Assert.Equal(50, await a.EnSucursalAsync(Recibido));
        Assert.Equal(0, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE envio_detenido IS NOT NULL"));
        Assert.Equal(50, await a.EnCentralAsync("SELECT COUNT(*) FROM prueba_venta"));

        _ = await a.EnAlcanceAsync(async s =>
        {
            await LineaBasePruebas.VenderAsync(s, 51);
            return 0;
        });
        Assert.Equal(VueltaDelEnlace.Enviada, await a.VueltaAsync());
        _ = await a.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        Assert.Equal(51, await a.EnCentralAsync("SELECT MIN(secuencia) FROM syn_bandeja_entrada"));
        Assert.Equal(1, await a.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(1, await a.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'aplicado'"));
        Assert.Equal(51, await a.EnCentralAsync("SELECT COUNT(DISTINCT id) FROM prueba_venta"));
        Assert.Equal(51, await a.EnCentralAsync("SELECT COUNT(*) FROM prueba_venta"));
        Assert.All(a.Red.Lotes, l => Assert.Equal(200, l.Estado));

        // Repetir el comando con la línea base ya aceptada no es un error.
        var otra = await a.ComandoAsync("subir-linea-base");
        Assert.True(otra.Salida == 0, otra.Errores);
        Assert.Contains("ya estaba aceptada", otra.Texto, StringComparison.Ordinal);
        Assert.Equal(1, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base"));
    }

    [Fact(Timeout = 300_000)]
    public async Task L3_la_subida_cortada_a_la_mitad_continua_con_la_misma_instantanea_y_termina_aceptada()
    {
        await using var a = await CrearAsync(50);
        await EnlazarAdoptandoAsync(a);
        a.Red.CortarSi = r => r.Method == HttpMethod.Put && r.RequestUri!.AbsolutePath.EndsWith("/partes/3", StringComparison.Ordinal);

        var primera = await a.ComandoAsync("subir-linea-base");

        Assert.NotEqual(0, primera.Salida);
        Assert.Contains("reanudar", primera.Errores, StringComparison.Ordinal);
        Assert.Equal(1, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'preparada'"));
        Assert.Equal(1, await a.EnSucursalAsync(Detenido));
        var idPreparada = await a.Sucursal.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM syn_linea_base");

        a.Red.CortarSi = null;
        var segunda = await a.ComandoAsync("subir-linea-base");

        Assert.True(segunda.Salida == 0, segunda.Errores + segunda.Texto);
        Assert.Contains("se reanuda", segunda.Texto, StringComparison.Ordinal);
        Assert.Equal(1, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base"));
        Assert.Equal(idPreparada, await a.Sucursal.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM syn_linea_base WHERE estado = 'aceptada'"));
        var puestas = a.Red.Rutas.Where(r => r.Contains("/partes/", StringComparison.Ordinal)).Select(r => r[(r.LastIndexOf('/') + 1)..]).ToArray();
        Assert.Single(puestas, "1");
        Assert.Single(puestas, "2");
        Assert.Equal(2, puestas.Count(x => x == "3"));
        Assert.Equal(50, await a.EnCentralAsync("SELECT COUNT(*) FROM prueba_venta"));
        Assert.Equal(50, await a.EnSucursalAsync(Recibido));
    }

    [Fact(Timeout = 300_000)]
    public async Task L4_un_exportador_que_no_cuadra_rechaza_con_codigo_distinto_de_cero_el_envio_sigue_retenido_y_abandonar_permite_tomar_una_nueva()
    {
        await using var a = await CrearAsync(12);
        await EnlazarAdoptandoAsync(a);
        a.EstadoCentral.DiferenciaEnLosTotales = 1m;

        var rechazada = await a.ComandoAsync("subir-linea-base");

        Assert.NotEqual(0, rechazada.Salida);
        Assert.Contains("rechazada", rechazada.Errores, StringComparison.Ordinal);
        Assert.Contains("pruebad", rechazada.Errores, StringComparison.Ordinal);
        Assert.Equal(1, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'rechazada'"));
        Assert.Equal(1, await a.EnSucursalAsync(Detenido));
        Assert.Equal(VueltaDelEnlace.Detenida, await a.VueltaAsync());
        Assert.Equal(0, a.Red.LlamadasA("/eventos"));
        Assert.Equal(0, await a.EnSucursalAsync(Recibido));

        // Otra toma, cortada a la mitad, queda preparada: abandonarla deja la retención y la siguiente toma una nueva.
        a.EstadoCentral.DiferenciaEnLosTotales = 0m;
        a.Red.CortarSi = r => r.Method == HttpMethod.Put && r.RequestUri!.AbsolutePath.EndsWith("/partes/2", StringComparison.Ordinal);
        Assert.NotEqual(0, (await a.ComandoAsync("subir-linea-base")).Salida);
        Assert.Equal(1, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'preparada'"));
        a.Red.CortarSi = null;

        var abandono = await a.ComandoAsync("abandonar-linea-base");

        Assert.Equal(0, abandono.Salida);
        Assert.Equal(1, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'abandonada'"));
        Assert.Equal(0, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'preparada'"));
        Assert.Equal(1, await a.EnSucursalAsync(Detenido));
        Assert.Equal(VueltaDelEnlace.Detenida, await a.VueltaAsync());

        var nueva = await a.ComandoAsync("subir-linea-base");

        Assert.True(nueva.Salida == 0, nueva.Errores + nueva.Texto);
        Assert.DoesNotContain("se reanuda", nueva.Texto, StringComparison.Ordinal);
        Assert.Equal(3, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base"));
        Assert.Equal(1, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'aceptada'"));
        Assert.Equal(0, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE envio_detenido IS NOT NULL"));
        Assert.Equal(12, await a.EnSucursalAsync(Recibido));
    }

    [Fact(Timeout = 300_000)]
    public async Task L5_un_enlace_nueva_no_queda_retenido_y_subir_linea_base_se_niega_con_un_mensaje_claro()
    {
        await using var a = await CrearAsync(3);
        await EnlazarAdoptandoAsync(a, "nueva");

        Assert.Equal(0, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE envio_detenido IS NOT NULL"));
        var sube = await a.ComandoAsync("subir-linea-base");

        Assert.NotEqual(0, sube.Salida);
        Assert.Contains("adoptar", sube.Errores, StringComparison.Ordinal);
        Assert.Contains("syn.linea_base.no_aplica", sube.Errores, StringComparison.Ordinal);
        Assert.Equal(0, await a.EnSucursalAsync("SELECT COUNT(*) FROM syn_linea_base"));
        Assert.Equal(VueltaDelEnlace.Enviada, await a.VueltaAsync());
        Assert.Equal(3, await a.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
    }

    [Fact(Timeout = 300_000)]
    public async Task L6_suspender_y_reactivar_el_enlace_desde_el_portal_no_quita_la_retencion()
    {
        await using var a = await CrearAsync(5);
        await EnlazarAdoptandoAsync(a);
        var enlace = await a.Sucursal.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM syn_enlace");

        Assert.True((await a.Central.CambiarAsync("suspender", Guid.Parse(enlace))).EsCorrecto);
        _ = await a.LatidoAsync();
        _ = await a.VueltaAsync();
        Assert.Equal("suspendido", await a.Sucursal.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace"));
        Assert.True((await a.Central.CambiarAsync("reactivar", Guid.Parse(enlace))).EsCorrecto);
        _ = await a.LatidoAsync();
        _ = await a.LatidoAsync();

        Assert.Equal("enlazado", await a.Sucursal.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace"));
        Assert.Equal(Retencion, await a.Sucursal.ConsultarEscalarAsync<string>("SELECT envio_detenido FROM syn_enlace"));
        Assert.Equal(VueltaDelEnlace.Detenida, await a.VueltaAsync());
        Assert.Equal(0, a.Red.LlamadasA("/eventos"));
        Assert.Equal(0, await a.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
    }
}

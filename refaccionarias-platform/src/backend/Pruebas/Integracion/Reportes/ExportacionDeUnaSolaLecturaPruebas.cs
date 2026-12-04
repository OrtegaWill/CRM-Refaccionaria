using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Reportes.Aplicacion;
using Plataforma.Reportes.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-079, SPEC-REP-001 §6.1 punto 4: un reporte que compone en memoria se lee una sola vez al exportar, y sale lo mismo que pidiéndolo por partes. Se compara sobre el conjunto de caja, cartera e
/// inventario con partes de una fila, para que haya varias aun con pocos datos.
/// </summary>
public sealed partial class ConjuntoCompletoDeCajaCarteraEInventarioPruebas
{
    private static readonly string[] SinAgrupar = [""];

    [Fact(Timeout = 600_000)]
    public async Task IT_079_los_reportes_que_componen_en_memoria_se_leen_una_vez_y_dan_las_mismas_filas_y_totales_que_por_partes()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var casos = new (string Reporte, string[] Agrupar)[]
        {
            ("existencias", SinAgrupar), ("por-agotarse", SinAgrupar), ("sin-movimiento", SinAgrupar), ("kardex-resumido", SinAgrupar), ("negativos", SinAgrupar), ("reservas", SinAgrupar),
            ("cartera", SinAgrupar), ("cobros", ["formaPago", "dia", "caja", "cajero", "turno"]), ("ventas", ["caja", "formaPago"]),
        };
        var hoy = DateOnly.Parse(w.Hoy, CultureInfo.InvariantCulture);
        var conVariasFilas = 0;

        foreach (var (reporte, agrupaciones) in casos)
        {
            foreach (var agrupar in agrupaciones)
            {
                var comparadas = await w.E.EnOperacionAsync(async s =>
                {
                    var registrado = s.GetServices<IEjecutorDeReporte>().Single(x => x.Definicion.Clave == reporte);
                    // Sin petición no hay sesión: los reportes que preguntan permisos o autorizadores reciben unos de prueba.
                    IEjecutorDeReporte real = reporte switch
                    {
                        "cobros" => ActivatorUtilities.CreateInstance<ReporteDeCobros>(s, new ConcedeTodo()),
                        "ventas" => ActivatorUtilities.CreateInstance<ReporteDeVentas>(s, new ConcedeTodo()),
                        "negativos" => ActivatorUtilities.CreateInstance<ReporteDeNegativos>(s, new SinResoluciones()),
                        _ => registrado,
                    };
                    var d = real.Definicion;
                    var grupo = agrupar.Length > 0 ? agrupar : null;
                    PeriodoDeReporte? periodo = d.Tiempo == TiempoDeReporte.Periodo
                        ? await s.GetRequiredService<IPeriodosDeReporte>().ResolverAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, hoy, hoy, CancellationToken.None)
                        : null;
                    var contexto = new ContextoDeEjecucion(
                        d, new SesionActual(Guid.Empty, Guid.Empty, Guid.Empty, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Guid.Empty, false),
                        new AlcanceDeReporte(EscenarioDeSesion.EmpresaId, [EscenarioDeSesion.SucursalId], null, true), periodo, grupo,
                        reporte == "sin-movimiento" ? new Dictionary<string, string> { ["dias"] = "30" } : new Dictionary<string, string>(), new PaginaDeReporte(0, int.MaxValue, d.OrdenDe(grupo)));

                    // Como antes: una ejecución por parte, saltando filas.
                    var porPartes = new List<IReadOnlyDictionary<string, object?>>();
                    ResultadoDeEjecucion parte;
                    do
                    {
                        var r = await real.EjecutarAsync(contexto with { Pagina = contexto.Pagina with { Saltar = porPartes.Count, Tomar = 1 } }, CancellationToken.None);
                        Assert.True(r.EsCorrecto, $"{reporte} {agrupar} {d.OrdenDe(grupo)}: {r.Error?.Mensaje} {string.Join(";", r.Error?.Detalle.Select(x => x.Campo + " " + x.Mensaje) ?? [])}");
                        parte = r.Valor;
                        porPartes.AddRange(parte.Datos);
                    }
                    while (parte.Datos.Count > 0 && porPartes.Count < parte.Total);

                    var contado = new Contado(real);
                    var juntas = new List<IReadOnlyDictionary<string, object?>>();
                    ResultadoDeEjecucion? inicio = null;
                    var recorrido = await s.GetRequiredService<EjecucionDeReportes>().RecorrerAsync(
                        contado, contexto, false, [EscenarioDeSesion.SucursalId], null, 1,
                        r =>
                        {
                            inicio = r;
                            return Task.FromResult(true);
                        },
                        filas =>
                        {
                            Assert.Single(filas);
                            juntas.AddRange(filas);
                            return Task.CompletedTask;
                        },
                        CancellationToken.None);

                    Assert.True(recorrido.EsCorrecto, recorrido.Error?.Mensaje);
                    Assert.Equal(1, contado.Veces);
                    Assert.Equal(porPartes.Count, recorrido.Valor);
                    Assert.Equal(Texto(porPartes), Texto(juntas));
                    Assert.Equal(Texto(parte.Totales), Texto(inicio!.Totales));
                    Assert.Equal(Texto(parte.Columnas), Texto(inicio.Columnas));
                    Assert.Equal(Texto(parte.Avisos), Texto(inicio.Avisos));
                    Assert.Equal(parte.Total, inicio.Total);
                    return juntas.Count;
                });
                conVariasFilas += comparadas > 1 ? 1 : 0;
            }
        }

        Assert.True(conVariasFilas >= 6, $"Solo {conVariasFilas} casos tuvieron más de una parte.");
    }

    private static string Texto(object valor) => JsonSerializer.Serialize(valor);

    private sealed class Contado(IEjecutorDeReporte real) : IEjecutorDeReporte
    {
        public int Veces { get; private set; }

        public DefinicionDeReporte Definicion => real.Definicion;

        public bool ComponeEnMemoria(string? agrupar) => real.ComponeEnMemoria(agrupar);

        public Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
        {
            Veces++;
            return real.EjecutarAsync(contexto, cancelacion);
        }
    }

    private sealed class SinResoluciones : IAutorizaciones
    {
        public Task<Resultado<Guid>> ExigirAsync(PeticionDeAutorizacion peticion, CancellationToken cancelacion) => throw new NotSupportedException();

        public Task<ResolucionDeAutorizacion?> ResolucionAsync(Guid autorizacionId, CancellationToken cancelacion) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, ResolucionDeAutorizacion>> ResolucionesAsync(IReadOnlyCollection<Guid> autorizacionIds, CancellationToken cancelacion) =>
            Task.FromResult<IReadOnlyDictionary<Guid, ResolucionDeAutorizacion>>(new Dictionary<Guid, ResolucionDeAutorizacion>());
    }

    private sealed class ConcedeTodo : IPermisos
    {
        public Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion) => throw new NotSupportedException();

        public Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) => Task.FromResult(true);
    }
}

using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;
using Plataforma.Taller.Contratos;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// Indicadores del taller para su panel (IT-581, REP OC-32; SPEC-TAL-005 §5.2 y §7 PA-4 y PA-5; US-REP-005, CP-REP-54). Solo lectura (BR-REP-001): todo sale de <see cref="IConsultasTaller"/>, en una
/// transacción de solo lectura y con la empresa y la sucursal de la sesión. El contrato no comprueba permisos: aquí se exige <c>rep.taller.consultar</c> y, para los importes, <c>tal.importe.consultar</c>.
/// </summary>
public sealed class ConsultarTaller(
    IPermisos permisos,
    IModulosHabilitados modulos,
    IParametros parametros,
    IPeriodosDeReporte periodos,
    IConfiguracionDeEmpresa empresa,
    EjecucionDeReportes ejecucion,
    IZonaDeLaSucursal zona,
    IReloj reloj,
    IConsultasTaller? taller = null)
{
    public const string ModuloDelTaller = "tal";

    private static readonly TimeSpan LimiteEnLinea = TimeSpan.FromSeconds(30);

    public async Task<Resultado<object>> ConsultarAsync(SesionActual sesion, IReadOnlyDictionary<string, string> parametrosDePeticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(parametrosDePeticion);
        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        if (!concedidos.Tiene(PermisosDeReportes.TallerConsultar))
        {
            return Resultado.Fallo<object>(ErroresReportes.PermisoDenegado());
        }

        if (taller is null || !await modulos.EstaHabilitadoAsync(ModuloDelTaller, sesion, cancelacion))
        {
            return Resultado.Fallo<object>(ErroresReportes.ModuloDeshabilitado());
        }

        var hoy = await zona.FechaLocalAsync(reloj.Ahora, cancelacion);
        var desde = ConsultarReportes.Fecha(parametrosDePeticion, "desde");
        var hasta = ConsultarReportes.Fecha(parametrosDePeticion, "hasta");
        if (desde is null && hasta is null)
        {
            (desde, hasta) = (new DateOnly(hoy.Year, hoy.Month, 1), hoy);
        }

        var maximo = await parametros.ObtenerAsync(ParametrosDeReportes.PeriodoMaximoDias, cancelacion);
        var dias = maximo.EsCorrecto ? maximo.Valor.Entero : 93;
        var fechas = ReglasDeReporte.ValidarPeriodo(desde, hasta, dias, dias);
        if (!fechas.EsCorrecto)
        {
            return Resultado.Fallo<object>(fechas.Error!);
        }

        var periodo = await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, fechas.Valor.Desde, fechas.Valor.Hasta, cancelacion);
        var alcance = new AlcanceDeReporte(sesion.EmpresaId, [sesion.SucursalId], null, false);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
        limite.CancelAfter(LimiteEnLinea);
        try
        {
            var (abiertas, terminadas, pendientes, cumplimiento) = await ejecucion.EnTransaccionDeLecturaAsync(
                async () => (
                    await taller.OrdenesAbiertasAsync(alcance, limite.Token),
                    await taller.OrdenesTerminadasAsync(alcance, periodo, limite.Token),
                    await taller.PendientesDeAutorizacionAsync(alcance, limite.Token),
                    await taller.CumplimientoDeFechasAsync(alcance, periodo, limite.Token)),
                limite.Token);
            var moneda = await empresa.MonedaAsync(sesion.EmpresaId, cancelacion);
            var conImporte = concedidos.Tiene(PermisosDeTaller.ImporteConsultar);
            var avisos = new List<AvisoDeReporte>();
            var numero = new Dictionary<string, object?> { ["numero"] = pendientes.Numero };
            if (conImporte)
            {
                // Las monedas no se suman (regla de REP): el total es el de la moneda de la empresa y lo demás se avisa.
                numero["importe"] = pendientes.Elementos.Where(x => x.Moneda == moneda).Sum(x => x.Importe);
                var otras = pendientes.Elementos.Where(x => x.Moneda != moneda).Select(x => x.Moneda).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
                if (otras.Count > 0)
                {
                    avisos.Add(new AvisoDeReporte("rep.taller.otras_monedas", string.Create(CultureInfo.InvariantCulture, $"El importe solo suma {moneda}; hay presupuestos en {string.Join(", ", otras)}.")));
                }
            }

            numero["elementos"] = pendientes.Elementos.Select(x => Elemento(x, conImporte)).ToList();
            return Resultado.Correcto<object>(new Dictionary<string, object?>
            {
                ["hoy"] = hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["periodo"] = new { desde = periodo.Desde, hasta = periodo.Hasta, zona = periodo.Zona },
                ["generadoEn"] = reloj.Ahora,
                ["moneda"] = moneda,
                ["abiertas"] = abiertas.Select(x => new { estado = x.Estado, total = x.Numero }).ToList(),
                ["terminadas"] = terminadas,
                ["pendientes"] = numero,
                ["cumplimiento"] = new
                {
                    numerador = cumplimiento.ATiempo,
                    denominador = cumplimiento.ConFecha,
                    razon = cumplimiento.Razon is { } r ? Math.Round(r, 4, MidpointRounding.AwayFromZero) : (decimal?)null,
                },
                ["avisos"] = avisos,
            });
        }
        catch (OperationCanceledException) when (!cancelacion.IsCancellationRequested)
        {
            return Resultado.Fallo<object>(ErroresReportes.ConsultaDemasiadoAmplia());
        }
    }

    private static Dictionary<string, object?> Elemento(PendienteDeAutorizacion x, bool conImporte)
    {
        var fila = new Dictionary<string, object?>
        {
            ["presupuestoId"] = x.PresupuestoId,
            ["ordenId"] = x.OrdenId,
            ["folio"] = x.Folio,
            ["cliente"] = x.Cliente,
            ["enviadoEn"] = x.EnviadoEn,
            ["dias"] = x.Dias,
        };
        if (conImporte)
        {
            fila["importe"] = x.Importe;
            fila["moneda"] = x.Moneda;
        }

        return fila;
    }
}

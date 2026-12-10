using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// Rangos de antigüedad configurados (DN-R-02, pendiente de dato): texto «1-30,31-60,61+» en el parámetro <c>rep.antiguedad.rangos</c>. Cada rango es <c>desde-hasta</c> (ambos incluidos) y solo el último puede ser abierto (<c>desde+</c>);
/// van en orden, sin traslaparse y sin huecos (cada uno empieza en el fin del anterior más uno); el primero empieza en 1 o más. Vacío, mal formado o con más de <see cref="ReportesDePagarDefinidos.MaximoDeRangos"/> rangos es «sin rangos»: nunca se inventa uno.
/// </summary>
internal static class RangosDeAntiguedadConfigurados
{
    public static IReadOnlyList<RangoDeAntiguedad>? Interpretar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var partes = texto.Split(',', StringSplitOptions.TrimEntries);
        if (partes.Length > ReportesDePagarDefinidos.MaximoDeRangos)
        {
            return null;
        }

        var rangos = new List<RangoDeAntiguedad>(partes.Length);
        var anterior = 0;
        for (var i = 0; i < partes.Length; i++)
        {
            var p = partes[i];
            RangoDeAntiguedad rango;
            if (p.EndsWith('+'))
            {
                if (i != partes.Length - 1 || !Entero(p[..^1], out var d))
                {
                    return null;
                }

                rango = new RangoDeAntiguedad(d, null);
            }
            else
            {
                var extremos = p.Split('-', StringSplitOptions.TrimEntries);
                if (extremos.Length != 2 || !Entero(extremos[0], out var d) || !Entero(extremos[1], out var h) || h < d)
                {
                    return null;
                }

                rango = new RangoDeAntiguedad(d, h);
            }

            // Contiguos: cada rango empieza donde termina el anterior más uno (ni hueco ni traslape); el primero, en 1 o más.
            if (rango.Desde < 1 || (i > 0 && rango.Desde != anterior + 1))
            {
                return null;
            }

            anterior = rango.Hasta ?? int.MaxValue;
            rangos.Add(rango);
        }

        return rangos;
    }

    public static string Titulo(RangoDeAntiguedad r) => r.Hasta is { } h ? $"{r.Desde} a {h} días" : $"{r.Desde} días o más";

    private static bool Entero(string t, out int valor) => int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out valor) && valor <= 36_500;
}

/// <summary><c>por-pagar</c> (§5.1): saldo por proveedor con vencido y por vencer; el saldo a favor va aparte y no se resta. Al momento (hoy de la sucursal). FIN calcula; REP ordena y pagina.</summary>
public sealed class ReporteDePorPagar(IConsultasPorPagar porPagar, IZonaDeLaSucursal zona, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDePagarDefinidos.PorPagar;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), reloj.Ahora, cancelacion);
        var filas = await porPagar.PorPagarAsync(contexto.Alcance, hoy, new FiltroDeProveedoresPorPagar(contexto.Identificador("proveedorId"), contexto.Texto("soloVencidos") is "true" or "True" or "1"), cancelacion);
        var datos = filas.Select(f => new Dictionary<string, object?>
        {
            ["proveedor"] = f.Proveedor,
            ["documentos"] = f.Documentos,
            ["saldo"] = f.Saldo,
            ["porVencer"] = f.PorVencer,
            ["vencido"] = f.Vencido,
            ["diasMaximo"] = f.DiasMaximo,
            ["saldoAFavor"] = f.SaldoAFavor,
            ["proveedorId"] = f.ProveedorId,
        }).ToList();
        var totales = new Dictionary<string, object?>
        {
            ["proveedores"] = filas.Count,
            ["documentos"] = filas.Sum(f => f.Documentos),
            ["saldo"] = filas.Sum(f => f.Saldo),
            ["porVencer"] = filas.Sum(f => f.PorVencer),
            ["vencido"] = filas.Sum(f => f.Vencido),
            ["saldoAFavor"] = filas.Sum(f => f.SaldoAFavor),
        };
        return Resultado.Correcto(new ResultadoDeEjecucion(Definicion.ColumnasDe(null), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "vencido", "proveedor"), totales, datos.Count, []));
    }
}

/// <summary>
/// <c>antiguedad</c> (§5.1, CP-REP-57): saldo por proveedor (<c>tipo=pagar</c>, por omisión) o cliente (<c>tipo=cobrar</c>, exige además <c>rep.caja.consultar</c>) en los rangos de días de vencido, al momento o a una fecha de corte.
/// La decisión del coordinador sobre el corte: fija los días de vencido y excluye documentos posteriores, pero el saldo es el vigente. Sin rangos configurados, 422 <c>rep.antiguedad.sin_rangos</c>.
/// </summary>
public sealed class ReporteDeAntiguedad(IConsultasPorPagar porPagar, IParametros parametros, IZonaDeLaSucursal zona, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDePagarDefinidos.Antiguedad;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var tipo = contexto.Texto("tipo") ?? TiposDeAntiguedad.Pagar;
        if (tipo is not TiposDeAntiguedad.Pagar and not TiposDeAntiguedad.Cobrar)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("tipo", "Use pagar o cobrar."));
        }

        if (tipo == TiposDeAntiguedad.Cobrar && !contexto.TienePermiso(PermisosDeReportes.CajaConsultar))
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.PermisoDenegado());
        }

        var sucursal = ComposicionDeReportes.SucursalEjecutada(contexto);
        var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, sucursal, reloj.Ahora, cancelacion);
        var corte = hoy;
        if (contexto.Texto("corte") is { } texto)
        {
            if (!DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out corte))
            {
                throw new PeticionDeReporteMalFormadaException();
            }

            if (corte > hoy)
            {
                return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("corte", "No puede ser futura."));
            }
        }

        var configurado = await parametros.ObtenerAsync(ParametrosDeReportes.RangosDeAntiguedad, sucursal, cancelacion);
        if (!configurado.EsCorrecto || RangosDeAntiguedadConfigurados.Interpretar(configurado.Valor.Valor) is not { } rangos)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.AntiguedadSinRangos());
        }

        var filas = await porPagar.AntiguedadAsync(contexto.Alcance, corte, rangos, tipo, cancelacion);
        var datos = new List<Dictionary<string, object?>>(filas.Count);
        var porRango = new decimal[rangos.Count];
        foreach (var f in filas)
        {
            var fila = new Dictionary<string, object?> { ["tercero"] = f.Tercero, ["terceroId"] = f.TerceroId, ["porVencer"] = f.PorVencer };
            for (var i = 0; i < rangos.Count; i++)
            {
                fila[ReportesDePagarDefinidos.ClaveDeRango(i + 1)] = f.PorRango[i];
                porRango[i] += f.PorRango[i];
            }

            fila["fueraDeRango"] = f.FueraDeRango;
            fila["saldo"] = f.Saldo;
            datos.Add(fila);
        }

        var totales = new Dictionary<string, object?>
        {
            ["terceros"] = filas.Count,
            ["saldo"] = filas.Sum(f => f.Saldo),
            ["porVencer"] = filas.Sum(f => f.PorVencer),
            ["fueraDeRango"] = filas.Sum(f => f.FueraDeRango),
        };
        for (var i = 0; i < rangos.Count; i++)
        {
            totales[ReportesDePagarDefinidos.ClaveDeRango(i + 1)] = porRango[i];
        }

        var columnas = new List<ColumnaDeReporte> { new("tercero", tipo == TiposDeAntiguedad.Pagar ? "Proveedor" : "Cliente", "texto"), new("porVencer", "Por vencer", "importe") };
        columnas.AddRange(rangos.Select((r, i) => new ColumnaDeReporte(ReportesDePagarDefinidos.ClaveDeRango(i + 1), RangosDeAntiguedadConfigurados.Titulo(r), "importe", SinOrden: true)));
        columnas.Add(new("fueraDeRango", "Vencido fuera de rangos", "importe"));
        columnas.Add(new("saldo", "Saldo", "importe"));
        return Resultado.Correcto(new ResultadoDeEjecucion(columnas, ComposicionDeReportes.Pagina(datos, contexto.Pagina, "saldo", "tercero"), totales, datos.Count, []));
    }
}

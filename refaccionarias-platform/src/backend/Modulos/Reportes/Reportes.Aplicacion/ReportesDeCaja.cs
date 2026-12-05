using System.Globalization;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Reportes.Aplicacion;

internal static class ReglasDeCaja
{
    public const string PermisoAutorizarDiferencia = "pos.corte.autorizar_diferencia";

    /// <summary>Con alcance propio el cajero es siempre la sesión; pedir el de otra persona es 403.</summary>
    public static Resultado<T>? CajeroAjeno<T>(ContextoDeEjecucion contexto) =>
        contexto.Alcance.SoloUsuarioId is { } yo && contexto.Parametros.TryGetValue("cajeroId", out var pedido) && !(Guid.TryParse(pedido, out var g) && g == yo)
            ? Resultado.Fallo<T>(ErroresReportes.PermisoDenegado())
            : null;

    public static ErrorRegla TurnosAbiertos() =>
        new("rep.ventas.turnos_abiertos", "Hay turnos abiertos en el periodo. Por el corte a ciegas, este desglose solo está disponible con el permiso de autorizar diferencias o cuando todos los turnos estén cortados.");
}

/// <summary><c>cortes</c> (§2.4). Un turno abierto o reabierto sale sin esperado, declarado ni diferencia para todos: el reporte no calcula el esperado en vivo.</summary>
public sealed class ReporteDeCortes(IConsultasCaja caja, IUsuarios usuarios, IResolucionesParaReportes autorizaciones) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeCajaDefinidos.Cortes;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ReglasDeCaja.CajeroAjeno<ResultadoDeEjecucion>(contexto) is { } ajeno)
        {
            return ajeno;
        }

        var filtro = new FiltroDeCortes(contexto.Identificador("cajaId"), contexto.Identificador("cajeroId"), contexto.Texto("soloConDiferencia") is "true" or "True" or "1");
        var r = await caja.CortesAsync(contexto.Alcance, contexto.Periodo!, filtro, contexto.Pagina, cancelacion);
        var resoluciones = await autorizaciones.ResolucionesAsync(contexto.Sesion.EmpresaId, contexto.Sesion.SucursalId, [.. r.Filas.Where(f => f.AutorizacionId is not null).Select(f => f.AutorizacionId!.Value).Distinct()], cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, r.Filas.SelectMany(f => new Guid?[] { f.CajeroId, f.CortadoPorId }).Concat(resoluciones.Values.Select(x => (Guid?)x.AutorizadorId)), cancelacion);
        var datos = r.Filas.Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["caja"] = f.Caja,
            ["cajero"] = ArmadoDeFilas.Persona(personas, f.CajeroId),
            ["estado"] = f.Estado,
            ["abiertoEn"] = f.AbiertoEn,
            ["cerradoEn"] = f.CerradoEn,
            ["fondoInicial"] = f.FondoInicial,
            ["esperado"] = f.Esperado,
            ["declarado"] = f.Declarado,
            ["diferencia"] = f.Diferencia,
            ["tolerancia"] = f.Tolerancia,
            ["autorizador"] = f.AutorizacionId is { } a && resoluciones.TryGetValue(a, out var x) ? ArmadoDeFilas.Persona(personas, x.AutorizadorId) : null,
            ["cortadoPor"] = ArmadoDeFilas.Persona(personas, f.CortadoPorId),
            ["motivo"] = f.Motivo,
            ["declaraciones"] = f.Declaraciones,
            ["reaperturas"] = f.Reaperturas,
            ["formas"] = f.Formas.Select(x => new { forma = x.Forma, declarado = x.Declarado, esperado = x.Esperado, diferencia = x.Diferencia }).ToList(),
            ["turnoId"] = f.TurnoId,
            ["cajaId"] = f.CajaId,
        }).ToList();
        var t = r.Totales;
        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, null, datos, new() { ["turnos"] = t.Turnos, ["turnosAbiertos"] = t.TurnosAbiertos, ["esperado"] = t.Esperado, ["declarado"] = t.Declarado, ["diferencia"] = t.Diferencia, ["faltantes"] = t.Faltantes, ["sobrantes"] = t.Sobrantes }, r.Total));
    }
}

/// <summary><c>cobros</c> (§2.4). Corte a ciegas: sin <c>pos.corte.autorizar_diferencia</c> los pagos de turnos abiertos se excluyen y se avisa cuántos turnos.</summary>
public sealed class ReporteDeCobros(IConsultasCaja caja, IUsuarios usuarios, IFormasDePago formas) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeCajaDefinidos.Cobros;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ReglasDeCaja.CajeroAjeno<ResultadoDeEjecucion>(contexto) is { } ajeno)
        {
            return ajeno;
        }

        var agrupar = contexto.Agrupar!;
        var agrupacion = agrupar switch { "dia" => AgrupacionDeCobros.Dia, "caja" => AgrupacionDeCobros.Caja, "cajero" => AgrupacionDeCobros.Cajero, "turno" => AgrupacionDeCobros.Turno, _ => AgrupacionDeCobros.FormaPago };
        var incluir = contexto.TienePermiso(ReglasDeCaja.PermisoAutorizarDiferencia);
        var filtro = new FiltroDeCobros(agrupacion, contexto.Texto("formaPagoId"), contexto.Identificador("cajaId"), contexto.Identificador("cajeroId"), incluir);
        var (filas, t) = await caja.CobrosAsync(contexto.Alcance, contexto.Periodo!, filtro, cancelacion);
        var personas = agrupacion == AgrupacionDeCobros.Cajero ? await ArmadoDeFilas.PersonasAsync(usuarios, filas.Select(f => f.GrupoId), cancelacion) : new Dictionary<Guid, UsuarioResumen>();
        var tz = ZonasHorarias.Buscar(contexto.Periodo!.Zona) ?? throw new TimeZoneNotFoundException(contexto.Periodo!.Zona);
        var datos = new List<Dictionary<string, object?>>();
        foreach (var f in filas)
        {
            var fila = new Dictionary<string, object?>
            {
                ["operaciones"] = f.Operaciones,
                ["cobrado"] = f.Cobrado,
                ["devuelto"] = f.Devuelto,
                ["neto"] = f.Neto,
                ["deVentas"] = f.DeVentas,
                ["deAbonos"] = f.DeAbonos,
                ["cambioEntregado"] = f.CambioEntregado,
            };
            switch (agrupacion)
            {
                case AgrupacionDeCobros.FormaPago:
                    fila["formaPago"] = (await formas.ObtenerAsync(contexto.Alcance.EmpresaId, f.Clave!, cancelacion))?.Descripcion ?? f.Clave;
                    fila["formaPagoId"] = f.Clave;
                    break;
                case AgrupacionDeCobros.Dia:
                    fila["dia"] = f.Dia;
                    break;
                case AgrupacionDeCobros.Caja:
                    fila["caja"] = f.Grupo;
                    fila["cajaId"] = f.GrupoId;
                    break;
                case AgrupacionDeCobros.Cajero:
                    fila["cajero"] = ArmadoDeFilas.Persona(personas, f.GrupoId);
                    break;
                default:
                    fila["turno"] = $"{f.Grupo} · {TimeZoneInfo.ConvertTime(f.AbiertoEn!.Value, tz).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";
                    fila["abiertoEn"] = f.AbiertoEn;
                    fila["turnoId"] = f.GrupoId;
                    break;
            }

            datos.Add(fila);
        }

        var avisos = t.TurnosAbiertosExcluidos > 0
            ? new List<AvisoDeReporte> { new("rep.caja.turnos_abiertos_excluidos", $"No se incluyen los pagos de {t.TurnosAbiertosExcluidos.ToString(CultureInfo.InvariantCulture)} turno(s) abierto(s): el corte es a ciegas.") }
            : [];
        var totales = new Dictionary<string, object?>
        {
            ["operaciones"] = t.Operaciones,
            ["cobrado"] = t.Cobrado,
            ["devuelto"] = t.Devuelto,
            ["neto"] = t.Neto,
            ["deVentas"] = t.DeVentas,
            ["deAbonos"] = t.DeAbonos,
            ["cambioEntregado"] = t.CambioEntregado,
        };
        var pagina = ComposicionDeReportes.Pagina(datos, contexto.Pagina);
        return Resultado.Correcto(new ResultadoDeEjecucion(Definicion.ColumnasDe(agrupar), pagina, totales, datos.Count, avisos));
    }
}

/// <summary><c>cartera</c> (§2.4): al momento, por cliente con adeudo. Límite y saldo a favor son informativos y no se restan del saldo.
/// El saldo incluye los saldos iniciales y <c>saldoDeSaldosIniciales</c> dice cuánto es de ellos (SPEC-FIN-001 T-SI-4).</summary>
public sealed class ReporteDeCartera(IConsultasCartera cartera, IZonaDeLaSucursal zona, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeCajaDefinidos.Cartera;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), reloj.Ahora, cancelacion);
        var filas = await cartera.CarteraAsync(contexto.Alcance, hoy, new FiltroDeCartera(contexto.Identificador("clienteId"), contexto.Texto("soloVencidos") is "true" or "True" or "1"), cancelacion);
        var datos = filas.Select(f => new Dictionary<string, object?>
        {
            ["cliente"] = f.Cliente,
            ["documentos"] = f.Documentos,
            ["saldo"] = f.Saldo,
            ["saldoDeSaldosIniciales"] = f.SaldoDeSaldosIniciales,
            ["porVencer"] = f.PorVencer,
            ["vencido"] = f.Vencido,
            ["diasMaximo"] = f.DiasMaximo,
            ["limite"] = f.Limite,
            ["saldoAFavor"] = f.SaldoAFavor,
            ["clienteId"] = f.ClienteId,
        }).ToList();
        var totales = new Dictionary<string, object?>
        {
            ["clientes"] = filas.Count,
            ["documentos"] = filas.Sum(f => f.Documentos),
            ["saldo"] = filas.Sum(f => f.Saldo),
            ["saldoDeSaldosIniciales"] = filas.Sum(f => f.SaldoDeSaldosIniciales),
            ["porVencer"] = filas.Sum(f => f.PorVencer),
            ["vencido"] = filas.Sum(f => f.Vencido),
            ["saldoAFavor"] = filas.Sum(f => f.SaldoAFavor),
        };
        return Resultado.Correcto(new ResultadoDeEjecucion(Definicion.ColumnasDe(null), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "saldo", "cliente"), totales, datos.Count, []));
    }
}

/// <summary>
/// Ventas por caja y por forma de pago (§2.2). Por caja: VEN devuelve por turno y REP agrupa en memoria con la caja de cada turno; una corrección va a la caja del documento original. Por forma de pago:
/// <c>cobradoNeto</c> de POS y una fila final «Sin movimiento de caja» = venta neta − Σ formas; con turnos abiertos y sin <c>pos.corte.autorizar_diferencia</c> es 422 (corte a ciegas).
/// </summary>
internal static class VentasConCaja
{
    public static async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(
        ContextoDeEjecucion contexto, DefinicionDeReporte definicion, IConsultasVentas ventas, IConsultasCaja caja, IFormasDePago formas, CancellationToken cancelacion)
    {
        var agrupar = contexto.Agrupar!;
        var cajaId = contexto.Identificador("cajaId");
        IReadOnlyList<Guid>? turnos = null;
        if (cajaId is { } c)
        {
            turnos = await caja.TurnosDeCajaAsync(contexto.Alcance, c, cancelacion);
            if (turnos.Count == 0)
            {
                return Resultado.Correcto(ArmadoDeFilas.Armar(definicion, agrupar, [], Cero(), 0));
            }
        }

        if (agrupar == "formaPago")
        {
            return await PorFormaAsync(contexto, definicion, ventas, caja, formas, cancelacion);
        }

        var vendedor = contexto.VendedorId;
        var agrupacion = agrupar == "caja" ? AgrupacionDeVentas.Turno : AgrupacionDeVentas.Dia;
        var filtro = new FiltroDeVentas(agrupacion, vendedor, turnos, contexto.Identificador("clienteId"), contexto.Identificador("conceptoId"), contexto.Texto("marca"), contexto.Texto("categoria"));
        var r = await ventas.VentasAsync(contexto.Alcance, contexto.Periodo!, filtro, new PaginaDeReporte(0, int.MaxValue, null), cancelacion);
        var porTurno = (await caja.TurnosAsync(contexto.Alcance, [.. r.Filas.Where(f => f.GrupoId is not null).Select(f => f.GrupoId!.Value)], cancelacion)).ToDictionary(t => t.TurnoId);
        var grupos = r.Filas.GroupBy(f => f.GrupoId is { } g && porTurno.TryGetValue(g, out var t) ? (Id: (Guid?)t.CajaId, Nombre: t.CajaNombre) : (Id: null, Nombre: "Sin caja"));
        var datos = grupos.Select(g => new Dictionary<string, object?>
        {
            ["caja"] = g.Key.Nombre,
            ["cajaId"] = g.Key.Id,
            ["documentos"] = g.Sum(f => f.Documentos),
            ["ventaBruta"] = g.Sum(f => f.VentaBruta),
            ["cancelado"] = g.Sum(f => f.Cancelado),
            ["devuelto"] = g.Sum(f => f.Devuelto),
            ["ventaNeta"] = g.Sum(f => f.VentaNeta),
            ["impuestos"] = g.Sum(f => f.Impuestos),
            ["ventaNetaSinImpuesto"] = g.Sum(f => f.VentaNetaSinImpuesto),
        }).ToList();
        var t = r.Totales;
        var totales = new Dictionary<string, object?>
        {
            ["documentos"] = t.Documentos,
            ["ventaBruta"] = t.VentaBruta,
            ["cancelado"] = t.Cancelado,
            ["devuelto"] = t.Devuelto,
            ["ventaNeta"] = t.VentaNeta,
            ["impuestos"] = t.Impuestos,
            ["ventaNetaSinImpuesto"] = t.VentaNetaSinImpuesto,
            ["redondeo"] = t.Redondeo,
        };
        return Resultado.Correcto(ArmadoDeFilas.Armar(definicion, agrupar, [.. ComposicionDeReportes.Pagina(datos, contexto.Pagina, "caja")], totales, datos.Count));
    }

    public static Dictionary<string, object?> Cero() => new() { ["documentos"] = 0L, ["ventaBruta"] = 0m, ["cancelado"] = 0m, ["devuelto"] = 0m, ["ventaNeta"] = 0m, ["impuestos"] = 0m, ["ventaNetaSinImpuesto"] = 0m, ["redondeo"] = 0m };

    private static async Task<Resultado<ResultadoDeEjecucion>> PorFormaAsync(
        ContextoDeEjecucion contexto, DefinicionDeReporte definicion, IConsultasVentas ventas, IConsultasCaja caja, IFormasDePago formas, CancellationToken cancelacion)
    {
        // Exige el permiso general de caja, no se combina con otro filtro ni con el alcance propio.
        if (contexto.Alcance.SoloUsuarioId is not null || !contexto.TienePermiso(PermisosDeReportes.CajaConsultar))
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.PermisoDenegado());
        }

        foreach (var otro in new[] { "vendedorId", "clienteId", "conceptoId", "marca", "categoria", "cajaId" })
        {
            if (contexto.Texto(otro) is not null)
            {
                return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos(otro, "La agrupación por forma de pago no se combina con otro filtro."));
            }
        }

        var autoriza = contexto.TienePermiso(ReglasDeCaja.PermisoAutorizarDiferencia);
        if (!autoriza && await caja.TurnosAbiertosAsync(contexto.Alcance, contexto.Periodo!, cancelacion) > 0)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ReglasDeCaja.TurnosAbiertos());
        }

        var total = await ventas.VentasAsync(contexto.Alcance, contexto.Periodo!, new FiltroDeVentas(AgrupacionDeVentas.Dia), new PaginaDeReporte(0, 1, null), cancelacion);
        var (porForma, _) = await caja.CobrosAsync(contexto.Alcance, contexto.Periodo!, new FiltroDeCobros(AgrupacionDeCobros.FormaPago, null, null, null, true, "ven.documento"), cancelacion);
        var datos = new List<Dictionary<string, object?>>();
        foreach (var f in porForma)
        {
            datos.Add(new Dictionary<string, object?> { ["formaPago"] = (await formas.ObtenerAsync(contexto.Alcance.EmpresaId, f.Clave!, cancelacion))?.Descripcion ?? f.Clave, ["cobradoNeto"] = f.Neto });
        }

        var ordenadas = ComposicionDeReportes.Pagina(datos, new PaginaDeReporte(0, int.MaxValue, contexto.Pagina.Orden ?? "-cobradoNeto"), "formaPago");
        var cobrado = porForma.Sum(f => f.Neto);
        var filas = new List<IReadOnlyDictionary<string, object?>>(ordenadas) { new Dictionary<string, object?> { ["formaPago"] = "Sin movimiento de caja", ["cobradoNeto"] = total.Totales.VentaNeta - cobrado } };
        var pag = filas.Skip(contexto.Pagina.Saltar).Take(contexto.Pagina.Tomar).ToList();
        return Resultado.Correcto(ArmadoDeFilas.Armar(definicion, "formaPago", pag, new Dictionary<string, object?> { ["ventaNeta"] = total.Totales.VentaNeta, ["cobradoNeto"] = cobrado, ["sinMovimiento"] = total.Totales.VentaNeta - cobrado }, filas.Count));
    }
}

using System.Globalization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Cruce en memoria con la clasificación de CAT, orden y página de los reportes que arma REP con todas las filas de un módulo (SPEC-REP-001 §5, composición).</summary>
internal static class ComposicionDeReportes
{
    public static async Task<List<(T Fila, ClasificacionDeConcepto C)>> ClasificarAsync<T>(IConsultasCatalogo catalogo, ContextoDeEjecucion contexto, IReadOnlyList<T> filas, Func<T, Guid> concepto, CancellationToken cancelacion)
    {
        var clasificaciones = (await catalogo.ClasificacionAsync(contexto.Alcance.EmpresaId, [.. filas.Select(concepto).Distinct()], cancelacion)).ToDictionary(c => c.ConceptoId);
        var categoria = contexto.Identificador("categoriaId");
        var marca = contexto.Identificador("marcaId");
        var q = contexto.Texto("q");
        var resultado = new List<(T, ClasificacionDeConcepto)>();
        foreach (var f in filas)
        {
            if (!clasificaciones.TryGetValue(concepto(f), out var c)
                || (categoria is not null && c.CategoriaId != categoria)
                || (marca is not null && c.MarcaId != marca)
                || (q is not null && !c.Codigo.Contains(q, StringComparison.OrdinalIgnoreCase) && !c.Nombre.Contains(q, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            resultado.Add((f, c));
        }

        return resultado;
    }

    public static Dictionary<string, object?> Base(ClasificacionDeConcepto c, string almacen, Guid almacenId) => new()
    {
        ["almacen"] = almacen,
        ["codigo"] = c.Codigo,
        ["nombre"] = c.Nombre,
        ["categoria"] = c.Categoria ?? "Sin categoría",
        ["marca"] = c.Marca ?? "Sin marca",
        ["unidad"] = c.UnidadClave,
        ["conceptoId"] = c.ConceptoId,
        ["almacenId"] = almacenId,
    };

    /// <summary>Ordena por la clave pedida (con <c>-</c> descendente), desempata por código y almacén, y devuelve la página.</summary>
    public static List<IReadOnlyDictionary<string, object?>> Pagina(List<Dictionary<string, object?>> filas, PaginaDeReporte pagina, params string[] desempates)
    {
        var orden = pagina.Orden ?? "codigo";
        var descendente = orden.StartsWith('-');
        var clave = descendente ? orden[1..] : orden;
        var texto = StringComparer.Create(CultureInfo.InvariantCulture, true);
        int Comparar(object? a, object? b) => (a, b) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            (string x, string y) => texto.Compare(x, y),
            (IComparable x, _) => x.CompareTo(b),
            _ => 0,
        };
        var ordenadas = filas.Order(Comparer<Dictionary<string, object?>>.Create((x, y) =>
        {
            var r = Comparar(x.GetValueOrDefault(clave), y.GetValueOrDefault(clave));
            if (descendente)
            {
                r = -r;
            }

            if (r != 0)
            {
                return r;
            }

            foreach (var d in desempates.Length == 0 ? ["codigo", "almacen"] : desempates)
            {
                r = Comparar(x.GetValueOrDefault(d), y.GetValueOrDefault(d));
                if (r != 0)
                {
                    return descendente ? -r : r;
                }
            }

            return Comparar((x.GetValueOrDefault("id") ?? x.GetValueOrDefault("almacenId") ?? x.GetValueOrDefault("clienteId") ?? x.GetValueOrDefault("turnoId") ?? x.GetValueOrDefault("cajaId"))?.ToString(), (y.GetValueOrDefault("id") ?? y.GetValueOrDefault("almacenId") ?? y.GetValueOrDefault("clienteId") ?? y.GetValueOrDefault("turnoId") ?? y.GetValueOrDefault("cajaId"))?.ToString());
        }));
        return [.. ordenadas.Skip(pagina.Saltar).Take(pagina.Tomar).Select(f => (IReadOnlyDictionary<string, object?>)f)];
    }

    public static IReadOnlyList<ColumnaDeReporte> Columnas(DefinicionDeReporte d, bool conCosto, params string[] omitir) =>
        [.. d.ColumnasDe(null).Where(c => (conCosto || !c.EsCosto) && !omitir.Contains(c.Clave))];

    /// <summary>La sucursal que se ejecuta: con alcance de empresa, cada pasada trae una sola; si no, la de la sesión.</summary>
    public static Guid SucursalEjecutada(ContextoDeEjecucion contexto) => contexto.Alcance.SucursalIds.Count == 1 ? contexto.Alcance.SucursalIds[0] : contexto.Sesion.SucursalId;

    public static AlcanceDeReporte ParaModulo(ContextoDeEjecucion contexto) => contexto.Alcance;

    public static FiltroDeInventarioParaReporte FiltroDeInventario(ContextoDeEjecucion contexto, bool incluirCero = false)
    {
        var tipo = contexto.Texto("tipoAlmacen");
        return new(contexto.Identificador("almacenId"), tipo is null ? null : (tipo == "noVendible" ? "no_vendible" : tipo), contexto.Identificador("conceptoId"), incluirCero);
    }

    public static Resultado<ResultadoDeEjecucion>? FiltroInvalido(ContextoDeEjecucion contexto)
    {
        var tipo = contexto.Texto("tipoAlmacen");
        return tipo is not null and not "vendible" and not "noVendible"
            ? Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("tipoAlmacen", "Use vendible o noVendible."))
            : null;
    }
}

/// <summary><c>existencias</c> (§2.3): al momento o al cierre de una fecha local. Valor por fila a centavos; negativas con signo. El costo solo llega a quien tiene <c>cat.costo.consultar</c>.</summary>
public sealed class ReporteDeExistencias(IConsultasInventario inventario, IConsultasCatalogo catalogo, IPeriodosDeReporte periodos, IZonaDeLaSucursal zona, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeInventarioDefinidos.Existencias;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ComposicionDeReportes.FiltroInvalido(contexto) is { } invalido)
        {
            return invalido;
        }

        DateTimeOffset? corte = null;
        if (contexto.Texto("fecha") is { } texto)
        {
            if (!DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
            {
                throw new PeticionDeReporteMalFormadaException();
            }

            var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), reloj.Ahora, cancelacion);
            if (fecha > hoy)
            {
                return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("fecha", "No puede ser futura."));
            }

            // El cierre de ese día local: el inicio del día siguiente en la zona de la sucursal, nunca el día UTC.
            corte = (await periodos.ResolverAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), fecha, fecha, cancelacion)).FinExcluido;
        }

        var incluirCero = contexto.Texto("incluirCero") is "true" or "True" or "1";
        var conCosto = contexto.Alcance.ConCosto;
        var filas = await inventario.ExistenciasAsync(contexto.Alcance, ComposicionDeReportes.FiltroDeInventario(contexto, incluirCero), corte, cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        decimal positivo = 0m, negativo = 0m, transito = 0m;
        var sinCosto = new HashSet<Guid>();
        var negativas = 0;
        var datos = new List<Dictionary<string, object?>>(clasificadas.Count);
        foreach (var (f, c) in clasificadas)
        {
            var fila = ComposicionDeReportes.Base(c, f.Almacen, f.AlmacenId);
            fila["existencia"] = f.Existencia;
            if (corte is null)
            {
                fila["reservado"] = f.Reservado;
                fila["disponible"] = f.Disponible;
                fila["enTransito"] = f.EnTransito;
            }

            fila["negativa"] = f.Negativa;
            negativas += f.Negativa ? 1 : 0;
            if (conCosto)
            {
                var costo = f.CostoPromedio ?? 0m;
                var valor = ReglasDeReporte.ACentavos(f.Existencia * costo);
                fila["costoPromedio"] = f.CostoPromedio;
                fila["valor"] = valor;
                positivo += valor > 0 ? valor : 0m;
                negativo += valor < 0 ? valor : 0m;
                transito += ReglasDeReporte.ACentavos((f.EnTransito ?? 0m) * costo);
                if (f.Existencia != 0 && costo <= 0)
                {
                    _ = sinCosto.Add(f.ConceptoId);
                }
            }

            datos.Add(fila);
        }

        var totales = new Dictionary<string, object?> { ["productos"] = datos.Count, ["negativas"] = negativas };
        if (conCosto)
        {
            totales["valor"] = positivo + negativo;
            totales["valorPositivo"] = positivo;
            totales["valorNegativo"] = negativo;
            if (corte is null)
            {
                totales["valorEnTransito"] = transito;
            }

            totales["sinCosto"] = sinCosto.Count;
        }

        var columnas = ComposicionDeReportes.Columnas(Definicion, conCosto, corte is null ? [] : ["reservado", "disponible", "enTransito"]);
        return Resultado.Correcto(new ResultadoDeEjecucion(columnas, ComposicionDeReportes.Pagina(datos, contexto.Pagina), totales, datos.Count, []));
    }
}

public sealed class ReporteDePorAgotarse(IConsultasInventario inventario, IConsultasCatalogo catalogo) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeInventarioDefinidos.PorAgotarse;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ComposicionDeReportes.FiltroInvalido(contexto) is { } invalido)
        {
            return invalido;
        }

        var r = await inventario.PorAgotarseAsync(contexto.Alcance, ComposicionDeReportes.FiltroDeInventario(contexto), cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, r.Filas, f => f.ConceptoId, cancelacion);
        var datos = clasificadas.Select(x =>
        {
            var fila = ComposicionDeReportes.Base(x.C, x.Fila.Almacen, x.Fila.AlmacenId);
            fila["existencia"] = x.Fila.Existencia;
            fila["disponible"] = x.Fila.Disponible;
            fila["enTransito"] = x.Fila.EnTransito;
            fila["minimo"] = x.Fila.Minimo;
            fila["puntoReorden"] = x.Fila.PuntoReorden;
            fila["maximo"] = x.Fila.Maximo;
            fila["sugerido"] = x.Fila.Sugerido;
            return fila;
        }).ToList();
        // El aviso respeta los mismos filtros que la lista, también los de CAT (categoría, marca y texto).
        var sinPunto = (await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, r.ConceptosSinPuntoDeReorden, c => c, cancelacion)).Count;
        List<AvisoDeReporte> avisos = sinPunto > 0
            ? [new("rep.inventario.sin_punto_reorden", $"{sinPunto.ToString(CultureInfo.InvariantCulture)} productos con existencia no tienen punto de reorden y no aparecen.")]
            : [];
        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, false), ComposicionDeReportes.Pagina(datos, contexto.Pagina), new Dictionary<string, object?> { ["productos"] = datos.Count }, datos.Count, avisos));
    }
}

/// <summary><c>sin-movimiento</c>: existencia mayor que cero sin salida de venta ni de consumo en los últimos <c>dias</c> días locales (hoy cuenta). Traspasos, mermas y ajustes no son rotación.</summary>
public sealed class ReporteDeSinMovimiento(IConsultasInventario inventario, IConsultasCatalogo catalogo, IPeriodosDeReporte periodos, IZonaDeLaSucursal zona, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeInventarioDefinidos.SinMovimiento;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ComposicionDeReportes.FiltroInvalido(contexto) is { } invalido)
        {
            return invalido;
        }

        var textoDias = contexto.Texto("dias");
        if (textoDias is null || !int.TryParse(textoDias, NumberStyles.None, CultureInfo.InvariantCulture, out var dias) || dias is < 1 or > 3650)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("dias", "Indique de 1 a 3,650 días."));
        }

        var conCosto = contexto.Alcance.ConCosto;
        var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), reloj.Ahora, cancelacion);
        var primerDia = hoy.AddDays(-(dias - 1));
        var ventana = await periodos.ResolverAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), primerDia, primerDia, cancelacion);
        var tz = ZonasHorarias.Buscar(ventana.Zona) ?? throw new TimeZoneNotFoundException(ventana.Zona);
        var filas = await inventario.SinMovimientoAsync(contexto.Alcance, ComposicionDeReportes.FiltroDeInventario(contexto), ventana.Inicio, cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        decimal valorTotal = 0m;
        var datos = new List<Dictionary<string, object?>>();
        foreach (var (f, c) in clasificadas)
        {
            var fila = ComposicionDeReportes.Base(c, f.Almacen, f.AlmacenId);
            fila["existencia"] = f.Existencia;
            fila["ultimaSalida"] = f.UltimaSalida;
            fila["ultimaEntrada"] = f.UltimaEntrada;
            fila["diasSinSalida"] = f.UltimaSalida is { } s ? hoy.DayNumber - DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(s, tz).DateTime).DayNumber : null;
            if (conCosto)
            {
                var valor = ReglasDeReporte.ACentavos(f.Existencia * (f.CostoPromedio ?? 0m));
                fila["valor"] = valor;
                valorTotal += valor;
            }

            datos.Add(fila);
        }

        var totales = new Dictionary<string, object?> { ["productos"] = datos.Count };
        if (conCosto)
        {
            totales["valor"] = valorTotal;
        }

        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, conCosto), ComposicionDeReportes.Pagina(datos, contexto.Pagina), totales, datos.Count, []));
    }
}

public sealed class ReporteDeKardexResumido(IConsultasInventario inventario, IConsultasCatalogo catalogo) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeInventarioDefinidos.KardexResumido;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ComposicionDeReportes.FiltroInvalido(contexto) is { } invalido)
        {
            return invalido;
        }

        var filas = await inventario.KardexResumidoAsync(contexto.Alcance, ComposicionDeReportes.FiltroDeInventario(contexto), contexto.Periodo!, cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        var datos = clasificadas.Select(x =>
        {
            var fila = ComposicionDeReportes.Base(x.C, x.Fila.Almacen, x.Fila.AlmacenId);
            fila["inicial"] = x.Fila.Inicial;
            fila["entradas"] = x.Fila.Entradas;
            fila["salidas"] = x.Fila.Salidas;
            fila["final"] = x.Fila.Final;
            return fila;
        }).ToList();
        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, false), ComposicionDeReportes.Pagina(datos, contexto.Pagina), new Dictionary<string, object?> { ["productos"] = datos.Count }, datos.Count, []));
    }
}

public sealed class ReporteDeNegativos(IConsultasInventario inventario, IConsultasCatalogo catalogo, IResolucionesParaReportes autorizaciones, IUsuarios usuarios) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeInventarioDefinidos.Negativos;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ComposicionDeReportes.FiltroInvalido(contexto) is { } invalido)
        {
            return invalido;
        }

        var filas = await inventario.NegativosAsync(contexto.Alcance, ComposicionDeReportes.FiltroDeInventario(contexto), cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        var resoluciones = await autorizaciones.ResolucionesAsync(contexto.Sesion.EmpresaId, contexto.Sesion.SucursalId, [.. clasificadas.Where(x => x.Fila.AutorizacionId is not null).Select(x => x.Fila.AutorizacionId!.Value).Distinct()], cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, resoluciones.Values.Select(r => (Guid?)r.AutorizadorId), cancelacion);
        var datos = clasificadas.Select(x =>
        {
            var fila = ComposicionDeReportes.Base(x.C, x.Fila.Almacen, x.Fila.AlmacenId);
            fila["id"] = x.Fila.Id;
            fila["fecha"] = x.Fila.Fecha;
            fila["cantidad"] = x.Fila.Cantidad;
            fila["regularizada"] = x.Fila.Regularizada;
            fila["pendiente"] = x.Fila.Pendiente;
            fila["autorizador"] = x.Fila.AutorizacionId is { } a && resoluciones.TryGetValue(a, out var r) ? ArmadoDeFilas.Persona(personas, r.AutorizadorId) : null;
            fila["existenciaActual"] = x.Fila.ExistenciaActual;
            return fila;
        }).ToList();
        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, false), ComposicionDeReportes.Pagina(datos, contexto.Pagina), new Dictionary<string, object?> { ["registros"] = datos.Count }, datos.Count, []));
    }
}

public sealed class ReporteDeReservas(IConsultasInventario inventario, IConsultasCatalogo catalogo, IUsuarios usuarios, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeInventarioDefinidos.Reservas;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ComposicionDeReportes.FiltroInvalido(contexto) is { } invalido)
        {
            return invalido;
        }

        var filas = await inventario.ReservasAsync(contexto.Alcance, ComposicionDeReportes.FiltroDeInventario(contexto), reloj.Ahora, cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, clasificadas.Select(x => x.Fila.CreadaPor), cancelacion);
        var datos = clasificadas.Select(x =>
        {
            var fila = ComposicionDeReportes.Base(x.C, x.Fila.Almacen, x.Fila.AlmacenId);
            fila["id"] = x.Fila.Id;
            fila["fecha"] = x.Fila.Fecha;
            fila["origenTipo"] = x.Fila.OrigenTipo;
            fila["origenId"] = x.Fila.OrigenId.ToString();
            fila["cantidad"] = x.Fila.Cantidad;
            fila["consumida"] = x.Fila.Consumida;
            fila["pendiente"] = x.Fila.Pendiente;
            fila["vigenteHasta"] = x.Fila.VigenteHasta;
            fila["vencida"] = x.Fila.Vencida;
            fila["creadaPor"] = ArmadoDeFilas.Persona(personas, x.Fila.CreadaPor);
            return fila;
        }).ToList();
        var totales = new Dictionary<string, object?> { ["reservas"] = datos.Count, ["vencidas"] = clasificadas.Count(x => x.Fila.Vencida) };
        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, false), ComposicionDeReportes.Pagina(datos, contexto.Pagina), totales, datos.Count, []));
    }
}

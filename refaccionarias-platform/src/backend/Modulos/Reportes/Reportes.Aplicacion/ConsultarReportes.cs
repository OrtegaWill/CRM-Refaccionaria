using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Un parámetro de la petición que no tiene la forma esperada (fecha, número o identificador ilegible): 400.</summary>
public sealed class PeticionDeReporteMalFormadaException : Exception
{
    public PeticionDeReporteMalFormadaException()
        : base("Fecha, número o identificador ilegible.")
    {
    }
}

/// <summary>
/// Lista y consulta de reportes (SPEC-REP-001 §6.1). Solo lectura (BR-REP-001): la consulta corre completa en una transacción de solo lectura con vista consistente, de modo que filas y
/// totales salen del mismo instante, y se cancela a los 30 segundos. Ninguna ruta acepta empresa ni sucursal: salen de la sesión.
/// </summary>
public sealed class ConsultarReportes(
    IEnumerable<IEjecutorDeReporte> ejecutores,
    IEnumerable<IFuenteDeOpciones> fuentes,
    IPermisos permisos,
    IModulosHabilitados modulos,
    IParametros parametros,
    IPeriodosDeReporte periodos,
    IAlcanceDeConsulta alcances,
    IConfiguracionDeEmpresa empresa,
    ISucursales sucursalesDeLaEmpresa,
    ComandosSql sql,
    IReloj reloj)
{
    private const string CostoConsultar = "cat.costo.consultar";
    private static readonly string[] Formatos = ["json"];
    private static readonly TimeSpan LimiteEnLinea = TimeSpan.FromSeconds(30);

    public async Task<Resultado<object>> ListarAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var lista = new List<object>();
        foreach (var d in ejecutores.Select(e => e.Definicion).OrderBy(d => d.Grupo, StringComparer.Ordinal).ThenBy(d => d.Clave, StringComparer.Ordinal))
        {
            if (!PuedeAbrir(concedidos, d) || !await modulos.EstaHabilitadoAsync(d.Modulo, sesion, cancelacion))
            {
                continue;
            }

            lista.Add(new
            {
                reporte = d.Clave,
                titulo = d.Titulo,
                grupo = d.Grupo,
                tiempo = d.Tiempo == TiempoDeReporte.Periodo ? "periodo" : "momento",
                filtros = d.Filtros.Select(f => new { clave = f.Clave, titulo = f.Titulo, tipo = f.Tipo, obligatorio = f.Obligatorio, opciones = f.Opciones, conOpciones = fuentes.Any(x => x.Atiende(d, f.Clave)) }),
                agrupaciones = d.Agrupaciones.Count == 0 ? null : d.Agrupaciones,
                totales = d.TotalesPropios.Where(t => !t.EsCosto || concedidos.Tiene(CostoConsultar)).Select(t => new { clave = t.Clave, titulo = t.Titulo, tipo = t.Tipo }),
                formatos = Formatos,
                admiteEmpresa = DefinicionDeReporte.AdmiteEmpresa && concedidos.Tiene(d.PermisoGeneral),
            });
        }

        return Resultado.Correcto<object>(new { datos = lista });
    }

    private static bool PuedeAbrir(ConjuntoDePermisos concedidos, DefinicionDeReporte d) =>
        concedidos.Tiene(d.PermisoGeneral) || (d.PermisoPropio is not null && concedidos.Tiene(d.PermisoPropio));

    /// <summary>Ejecuta un reporte. Lanza <see cref="PeticionDeReporteMalFormadaException"/> si un parámetro no tiene la forma esperada.</summary>
    public async Task<Resultado<object>> ConsultarAsync(SesionActual sesion, string clave, IReadOnlyDictionary<string, string> parametrosDePeticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(parametrosDePeticion);
        var ejecutor = ejecutores.FirstOrDefault(e => e.Definicion.Clave == clave);
        if (ejecutor is null)
        {
            return Resultado.Fallo<object>(ErroresReportes.NoExiste());
        }

        var d = ejecutor.Definicion;
        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var general = concedidos.Tiene(d.PermisoGeneral);
        if (!PuedeAbrir(concedidos, d))
        {
            return Resultado.Fallo<object>(ErroresReportes.PermisoDenegado());
        }

        if (!await modulos.EstaHabilitadoAsync(d.Modulo, sesion, cancelacion))
        {
            return Resultado.Fallo<object>(ErroresReportes.ModuloDeshabilitado());
        }

        // Alcance propio: el filtro de persona es siempre el usuario de la sesión; pedir el de otra persona es 403.
        Guid? soloUsuario = general ? null : sesion.UsuarioId;
        if (soloUsuario is not null && parametrosDePeticion.TryGetValue("vendedorId", out var pedido) && !(Guid.TryParse(pedido, out var g) && g == sesion.UsuarioId))
        {
            return Resultado.Fallo<object>(ErroresReportes.PermisoDenegado());
        }

        var alcanceDeEmpresa = parametrosDePeticion.TryGetValue("alcance", out var alc) && alc == "empresa";
        IReadOnlyList<Guid> sucursales = [sesion.SucursalId];
        if (alcanceDeEmpresa)
        {
            sucursales = await alcances.SucursalesConPermisoAsync(sesion.UsuarioId, sesion.EmpresaId, general ? d.PermisoGeneral : d.PermisoPropio!, cancelacion);
            if (sucursales.Count == 0 || !general)
            {
                return Resultado.Fallo<object>(ErroresReportes.AlcanceNoPermitido());
            }
        }

        var agrupar = d.Agrupaciones.Count == 0 ? null : (parametrosDePeticion.TryGetValue("agrupar", out var a) && a.Length > 0 ? a : d.AgrupacionPorOmision);
        if (agrupar is not null && !d.Agrupaciones.Contains(agrupar, StringComparer.Ordinal))
        {
            return Resultado.Fallo<object>(ErroresReportes.DatosInvalidos("agrupar", "La agrupación no existe en este reporte."));
        }

        var columnas = d.ColumnasDe(agrupar).Where(c => !c.EsCosto || concedidos.Tiene(CostoConsultar)).ToList();
        var ordenables = columnas.Where(c => c.Tipo != "persona" && c.Clave != "caja" && !c.SinOrden).Select(c => c.Clave).ToList();
        var orden = ReglasDeReporte.ValidarOrden(parametrosDePeticion.GetValueOrDefault("orden"), d.OrdenDe(agrupar), ordenables);
        if (!orden.EsCorrecto)
        {
            return Resultado.Fallo<object>(orden.Error!);
        }

        var pagina = Entero(parametrosDePeticion, "pagina", 1);
        var tamano = Entero(parametrosDePeticion, "tamano", ReglasDeReporte.TamanoPorOmision);
        if (pagina < 1 || tamano < 1)
        {
            throw new PeticionDeReporteMalFormadaException();
        }

        tamano = Math.Min(tamano, ReglasDeReporte.TamanoMaximo);

        PeriodoDeReporte? periodo = null;
        if (d.Tiempo == TiempoDeReporte.Periodo)
        {
            var maximo = await ParametroAsync(ParametrosDeReportes.PeriodoMaximoDias, 93, cancelacion);
            var maximoExportacion = await ParametroAsync(ParametrosDeReportes.PeriodoMaximoExportacionDias, 1100, cancelacion);
            var fechas = ReglasDeReporte.ValidarPeriodo(Fecha(parametrosDePeticion, "desde"), Fecha(parametrosDePeticion, "hasta"), maximo, maximoExportacion);
            if (!fechas.EsCorrecto)
            {
                return Resultado.Fallo<object>(fechas.Error!);
            }

            periodo = await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, fechas.Valor.Desde, fechas.Valor.Hasta, cancelacion);
        }

        var conCosto = concedidos.Tiene(CostoConsultar);
        var alcance = new AlcanceDeReporte(sesion.EmpresaId, sucursales, soloUsuario, conCosto);
        var paginaPedida = new PaginaDeReporte((pagina - 1) * tamano, tamano, orden.Valor.Descendente ? "-" + orden.Valor.Clave : orden.Valor.Clave);
        var contexto = new ContextoDeEjecucion(d, sesion, alcance, periodo, agrupar, parametrosDePeticion, paginaPedida);

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
        limite.CancelAfter(LimiteEnLinea);
        Resultado<ResultadoDeEjecucion> ejecucion;
        try
        {
            ejecucion = await EnTransaccionDeLecturaAsync(
                () => alcanceDeEmpresa ? EjecutarPorSucursalAsync(ejecutor, contexto, sucursales, string.IsNullOrEmpty(parametrosDePeticion.GetValueOrDefault("orden")) ? null : orden.Valor, limite.Token) : ejecutor.EjecutarAsync(contexto, limite.Token), limite.Token);
        }
        catch (OperationCanceledException) when (!cancelacion.IsCancellationRequested)
        {
            return Resultado.Fallo<object>(ErroresReportes.ConsultaDemasiadoAmplia());
        }

        if (!ejecucion.EsCorrecto)
        {
            return Resultado.Fallo<object>(ejecucion.Error!);
        }

        var r = conCosto ? ejecucion.Valor : SinCosto(d, ejecucion.Valor);
        return Resultado.Correcto<object>(new Dictionary<string, object?>
        {
            ["reporte"] = d.Clave,
            ["periodo"] = periodo is null ? null : new { desde = periodo.Desde, hasta = periodo.Hasta, zona = periodo.Zona },
            ["alcance"] = alcanceDeEmpresa ? "empresa" : "sucursal",
            ["generadoEn"] = reloj.Ahora,
            ["moneda"] = await empresa.MonedaAsync(sesion.EmpresaId, cancelacion),
            ["agrupar"] = agrupar,
            ["columnas"] = r.Columnas.Select(c => new { clave = c.Clave, titulo = c.Titulo, tipo = c.Tipo }),
            ["datos"] = r.Datos,
            ["totales"] = r.Totales,
            ["avisos"] = r.Avisos,
            ["pagina"] = pagina,
            ["tamano"] = tamano,
            ["total"] = r.Total,
        });
    }

    /// <summary>
    /// Alcance de empresa (§6.1 punto 1): cada sucursal cubierta se ejecuta con su propio alcance y el resultado agrega la columna <c>sucursal</c> (primera). Con un orden pedido, las filas se ordenan entre
    /// todas las sucursales (el desempate es la sucursal y después el orden natural); sin él, van por sucursal (por nombre) y en su orden natural. La página se corta al final, sobre todas las filas.
    /// Los totales se juntan según la declaración de cada uno: se suman, se recalculan o se piden de todo el alcance; uno sin declarar es un error de programación.
    /// </summary>
    private async Task<Resultado<ResultadoDeEjecucion>> EjecutarPorSucursalAsync(
        IEjecutorDeReporte ejecutor, ContextoDeEjecucion contexto, IReadOnlyList<Guid> sucursales, (string Clave, bool Descendente)? ordenPedido, CancellationToken cancelacion)
    {
        var conocidas = new List<SucursalConsultada>();
        foreach (var id in sucursales)
        {
            if (await sucursalesDeLaEmpresa.ConsultarAsync(contexto.Sesion.EmpresaId, id, cancelacion) is { } s)
            {
                conocidas.Add(s);
            }
        }

        var datos = new List<IReadOnlyDictionary<string, object?>>();
        var porSucursal = new List<IReadOnlyDictionary<string, object?>>();
        var avisos = new List<AvisoDeReporte>();
        IReadOnlyList<ColumnaDeReporte> columnas = [];
        foreach (var s in conocidas.OrderBy(x => x.Nombre, StringComparer.Ordinal).ThenBy(x => x.Id))
        {
            var propio = contexto with { Alcance = contexto.Alcance with { SucursalIds = [s.Id] }, Pagina = contexto.Pagina with { Saltar = 0, Tomar = int.MaxValue } };
            var r = await ejecutor.EjecutarAsync(propio, cancelacion);
            if (!r.EsCorrecto)
            {
                return r;
            }

            columnas = r.Valor.Columnas;
            foreach (var fila in r.Valor.Datos)
            {
                datos.Add(new Dictionary<string, object?>(fila) { ["sucursal"] = s.Nombre });
            }

            porSucursal.Add(r.Valor.Totales);
            avisos.AddRange(r.Valor.Avisos.Where(a => !avisos.Contains(a)));
        }

        var totales = JuntarTotales(contexto.Definicion, porSucursal);
        if (contexto.Definicion.TotalesDeclarados.Any(t => t.Naturaleza == NaturalezaDeTotal.DeTodoElAlcance && totales.ContainsKey(t.Clave)))
        {
            var conjunto = await ejecutor.EjecutarAsync(contexto with { Alcance = contexto.Alcance with { SucursalIds = [.. conocidas.Select(x => x.Id)] }, Pagina = contexto.Pagina with { Saltar = 0, Tomar = 1 } }, cancelacion);
            if (!conjunto.EsCorrecto)
            {
                return conjunto;
            }

            foreach (var t in contexto.Definicion.TotalesDeclarados.Where(t => t.Naturaleza == NaturalezaDeTotal.DeTodoElAlcance && totales.ContainsKey(t.Clave)))
            {
                totales[t.Clave] = conjunto.Valor.Totales.GetValueOrDefault(t.Clave);
            }
        }

        var ordenadas = Ordenar(contexto, datos, ordenPedido);
        var pagina = ordenadas.Skip(contexto.Pagina.Saltar).Take(contexto.Pagina.Tomar).ToList();
        return Resultado.Correcto(new ResultadoDeEjecucion([new ColumnaDeReporte("sucursal", "Sucursal", "texto"), .. columnas], pagina, totales, datos.Count, avisos));
    }

    /// <summary>
    /// Orden global del alcance de empresa. En <c>mas-vendidos</c> el <c>lugar</c> es el del conjunto de todas las sucursales (por importe o por cantidad, según <c>por</c>), y ese es también el orden natural.
    /// </summary>
    private static List<IReadOnlyDictionary<string, object?>> Ordenar(ContextoDeEjecucion contexto, List<IReadOnlyDictionary<string, object?>> datos, (string Clave, bool Descendente)? ordenPedido)
    {
        if (contexto.Definicion.Clave == "mas-vendidos")
        {
            var metrica = contexto.Texto("por") == "cantidad" ? "cantidadNeta" : "ventaNeta";
            var lugar = 0;
            var clasificadas = Ordenado(datos, metrica, descendente: true).Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>(f) { ["lugar"] = ++lugar }).ToList();
            return ordenPedido is { } p ? Ordenado(clasificadas, p.Clave, p.Descendente) : clasificadas;
        }

        return ordenPedido is { } o ? Ordenado(datos, o.Clave, o.Descendente) : datos;
    }

    // OrderBy es estable: lo que empata conserva el orden de entrada (sucursal por nombre y, dentro de ella, su orden natural).
    private static List<IReadOnlyDictionary<string, object?>> Ordenado(IEnumerable<IReadOnlyDictionary<string, object?>> filas, string clave, bool descendente)
    {
        var comparador = Comparer<object?>.Create(CompararValores);
        return (descendente ? filas.OrderByDescending(f => f.GetValueOrDefault(clave), comparador) : filas.OrderBy(f => f.GetValueOrDefault(clave), comparador)).ToList();
    }

    private static int CompararValores(object? x, object? y) =>
        (x, y) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            (string a, string b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase),
            (IComparable a, _) when x.GetType() == y.GetType() => a.CompareTo(y),
            (decimal or long or int, decimal or long or int) => Convert.ToDecimal(x, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(y, CultureInfo.InvariantCulture)),
            _ => string.Compare(Convert.ToString(x, CultureInfo.InvariantCulture), Convert.ToString(y, CultureInfo.InvariantCulture), StringComparison.Ordinal),
        };

    /// <summary>Junta los totales de varias sucursales según su declaración. Un total sin declarar lanza: un porcentaje o un máximo sumado en silencio daría una cifra falsa.</summary>
    public static Dictionary<string, object?> JuntarTotales(DefinicionDeReporte d, IEnumerable<IReadOnlyDictionary<string, object?>> porSucursal)
    {
        var declarados = d.TotalesDeclarados.ToDictionary(t => t.Clave, StringComparer.Ordinal);
        var totales = new Dictionary<string, object?>();
        foreach (var sucursal in porSucursal)
        {
            foreach (var (clave, valor) in sucursal)
            {
                if (!declarados.TryGetValue(clave, out var t))
                {
                    throw new InvalidOperationException($"El total '{clave}' del reporte '{d.Clave}' no declara si se suma o se deriva.");
                }

                if (t.Naturaleza == NaturalezaDeTotal.Suma)
                {
                    totales[clave] = totales.TryGetValue(clave, out var previo) ? SumarTotal(previo, valor) : valor;
                }
                else
                {
                    totales[clave] = null;
                }
            }
        }

        foreach (var t in d.TotalesDeclarados.Where(t => t.Naturaleza == NaturalezaDeTotal.Derivado && totales.ContainsKey(t.Clave)))
        {
            totales[t.Clave] = t.Formula!(totales);
        }

        return totales;
    }

    /// <summary>
    /// Sin <c>cat.costo.consultar</c> el costo no viaja en ninguna parte: ni columnas, ni filas, ni totales, ni avisos (§6.1 punto 3). El módulo dueño ya recibió <c>ConCosto: false</c> y no lo lee; aquí se
    /// quita lo que aun así llegara, por si un reporte nuevo lo olvida.
    /// </summary>
    private static ResultadoDeEjecucion SinCosto(DefinicionDeReporte d, ResultadoDeEjecucion r)
    {
        var claves = d.ClavesDeCosto;
        if (claves.Count == 0)
        {
            return r;
        }

        return r with
        {
            Columnas = [.. r.Columnas.Where(c => !c.EsCosto && !claves.Contains(c.Clave))],
            Datos = [.. r.Datos.Select(f => (IReadOnlyDictionary<string, object?>)f.Where(x => !claves.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value))],
            Totales = r.Totales.Where(x => !claves.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value),
            Avisos = [.. r.Avisos.Where(a => !a.Codigo.Contains("costo", StringComparison.OrdinalIgnoreCase))],
        };
    }

    private static object? SumarTotal(object? x, object? y) =>
        (x, y) switch
        {
            (decimal a, decimal b) => a + b,
            (long a, long b) => a + b,
            (int a, int b) => a + b,
            (null, _) => y,
            (_, null) => x,
            _ => throw new InvalidOperationException("Un total que se suma debe ser numérico."),
        };

    private async Task<int> ParametroAsync(string codigo, int omision, CancellationToken cancelacion)
    {
        var r = await parametros.ObtenerAsync(codigo, cancelacion);
        return r.EsCorrecto ? r.Valor.Entero : omision;
    }

    /// <summary>Vista consistente y de solo lectura: filas, totales y páginas salen del mismo instante (§6.1 punto 1).</summary>
    private async Task<T> EnTransaccionDeLecturaAsync<T>(Func<Task<T>> trabajo, CancellationToken cancelacion)
    {
        await sql.EjecutarAsync("SET TRANSACTION ISOLATION LEVEL REPEATABLE READ", cancelacion);
        await sql.EjecutarAsync("START TRANSACTION READ ONLY", cancelacion);
        try
        {
            return await trabajo();
        }
        finally
        {
            await sql.EjecutarAsync("COMMIT", CancellationToken.None);
        }
    }

    private static int Entero(IReadOnlyDictionary<string, string> p, string clave, int omision) =>
        p.TryGetValue(clave, out var v) && v.Length > 0 ? (int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new PeticionDeReporteMalFormadaException()) : omision;

    private static DateOnly? Fecha(IReadOnlyDictionary<string, string> p, string clave) =>
        p.TryGetValue(clave, out var v) && v.Length > 0
            ? (DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : throw new PeticionDeReporteMalFormadaException())
            : null;
}

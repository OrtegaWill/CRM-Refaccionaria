using System.Globalization;
using Microsoft.Extensions.Configuration;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// La ejecución común de un reporte (SPEC-REP-001 §6.1 puntos 1 y 4): en línea, por sucursal para <c>alcance=empresa</c> y por partes para una exportación. No lee la sesión: la usan también la
/// consulta en pantalla y la tarea en segundo plano. Toda ejecución corre en una transacción de solo lectura con vista consistente.
/// </summary>
public sealed class EjecucionDeReportes(ISucursales sucursalesDeLaEmpresa, ComandosSql sql, IConfiguration configuracion)
{
    /// <summary>Filas que se juntan en memoria con <c>alcance=empresa</c> (el orden global exige tenerlas todas). Se puede cambiar con <c>Reportes:AlcanceDeEmpresa:FilasMaximas</c>; se midió con 200,000 filas (IT-056 parte 4).</summary>
    public const int FilasMaximasDelAlcanceDeEmpresa = 100_000;

    private int TopeDeFilas => Math.Max(configuracion.GetValue("Reportes:AlcanceDeEmpresa:FilasMaximas", FilasMaximasDelAlcanceDeEmpresa), 1);

    /// <summary>Una página o el reporte completo en línea (con <c>alcance=empresa</c>, sobre todas las sucursales cubiertas).</summary>
    public Task<Resultado<ResultadoDeEjecucion>> EjecutarEnLineaAsync(
        IEjecutorDeReporte ejecutor, ContextoDeEjecucion contexto, bool alcanceDeEmpresa, IReadOnlyList<Guid> sucursales, (string Clave, bool Descendente)? ordenPedido, CancellationToken cancelacion) =>
        EnTransaccionDeLecturaAsync(() => alcanceDeEmpresa ? EjecutarPorSucursalAsync(ejecutor, contexto, sucursales, ordenPedido, cancelacion) : ejecutor.EjecutarAsync(contexto, cancelacion), cancelacion);

    /// <summary>
    /// Recorre el reporte completo por partes de <paramref name="tamanoDePagina"/> filas, todas en una misma transacción de solo lectura (filas y totales del mismo instante). Los reportes que ya componen en
    /// memoria se ejecutan una sola vez; de los demás, una sola sucursal nunca tiene más de una parte en memoria. Con <c>alcance=empresa</c> el orden entre sucursales exige juntarlas (límite conocido). <paramref name="alIniciar"/> recibe las columnas, los totales y el
    /// total de filas antes de la primera parte y devuelve falso para no seguir (por ejemplo, si son demasiadas).
    /// </summary>
    public Task<Resultado<int>> RecorrerAsync(
        IEjecutorDeReporte ejecutor, ContextoDeEjecucion contexto, bool alcanceDeEmpresa, IReadOnlyList<Guid> sucursales, (string Clave, bool Descendente)? ordenPedido, int tamanoDePagina,
        Func<ResultadoDeEjecucion, Task<bool>> alIniciar, Func<IReadOnlyList<IReadOnlyDictionary<string, object?>>, Task> alRecibir, CancellationToken cancelacion) =>
        EnTransaccionDeLecturaAsync(
            async () =>
            {
                var conCosto = contexto.Alcance.ConCosto;
                ResultadoDeEjecucion Depurar(ResultadoDeEjecucion r) => conCosto ? r : SinCosto(contexto.Definicion, r);
                if (alcanceDeEmpresa || ejecutor.ComponeEnMemoria(contexto.Agrupar))
                {
                    var completo = contexto with { Pagina = contexto.Pagina with { Saltar = 0, Tomar = int.MaxValue } };
                    var todo = alcanceDeEmpresa ? await EjecutarPorSucursalAsync(ejecutor, completo, sucursales, ordenPedido, cancelacion) : await ejecutor.EjecutarAsync(completo, cancelacion);
                    if (!todo.EsCorrecto)
                    {
                        return Resultado.Fallo<int>(todo.Error!);
                    }

                    var d = Depurar(todo.Valor);
                    if (!await alIniciar(d))
                    {
                        return Resultado.Correcto(0);
                    }

                    for (var i = 0; i < d.Datos.Count; i += tamanoDePagina)
                    {
                        await alRecibir([.. d.Datos.Skip(i).Take(tamanoDePagina)]);
                    }

                    return Resultado.Correcto(d.Datos.Count);
                }

                var hechas = 0;
                for (var saltar = 0; ; saltar += tamanoDePagina)
                {
                    var r = await ejecutor.EjecutarAsync(contexto with { Pagina = contexto.Pagina with { Saltar = saltar, Tomar = tamanoDePagina } }, cancelacion);
                    if (!r.EsCorrecto)
                    {
                        return Resultado.Fallo<int>(r.Error!);
                    }

                    var d = Depurar(r.Valor);
                    if (saltar == 0 && !await alIniciar(d))
                    {
                        return Resultado.Correcto(0);
                    }

                    if (d.Datos.Count > 0)
                    {
                        await alRecibir(d.Datos);
                    }

                    hechas += d.Datos.Count;
                    if (d.Datos.Count < tamanoDePagina || hechas >= d.Total)
                    {
                        return Resultado.Correcto(hechas);
                    }
                }
            },
            cancelacion);

    /// <summary>
    /// Alcance de empresa (§6.1 punto 1): cada sucursal cubierta se ejecuta con su propio alcance y el resultado agrega la columna <c>sucursal</c> (primera). Con un orden pedido, las filas se ordenan entre
    /// todas las sucursales (el desempate es la sucursal y después el orden natural); sin él, van por sucursal (por nombre) y en su orden natural. La página se corta al final, sobre todas las filas.
    /// Los totales se juntan según la declaración de cada uno: se suman, se recalculan o se piden de todo el alcance; uno sin declarar es un error de programación.
    /// </summary>
    internal async Task<Resultado<ResultadoDeEjecucion>> EjecutarPorSucursalAsync(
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
        var tope = TopeDeFilas;
        long total = 0;
        foreach (var s in conocidas.OrderBy(x => x.Nombre, StringComparer.Ordinal).ThenBy(x => x.Id))
        {
            // Nunca se pide más de lo que cabe: una sucursal que se pasa del tope no se carga completa.
            var propio = contexto with { Alcance = contexto.Alcance with { SucursalIds = [s.Id] }, Pagina = contexto.Pagina with { Saltar = 0, Tomar = (int)Math.Min(int.MaxValue, tope - datos.Count + 1L) } };
            var r = await ejecutor.EjecutarAsync(propio, cancelacion);
            if (!r.EsCorrecto)
            {
                return r;
            }

            total += r.Valor.Total;
            if (total > tope)
            {
                return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.AlcanceDemasiadasFilas(total, tope));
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
    public static ResultadoDeEjecucion SinCosto(DefinicionDeReporte d, ResultadoDeEjecucion r)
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


    /// <summary>Vista consistente y de solo lectura: filas, totales y páginas salen del mismo instante (§6.1 punto 1).</summary>
    internal async Task<T> EnTransaccionDeLecturaAsync<T>(Func<Task<T>> trabajo, CancellationToken cancelacion)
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
}

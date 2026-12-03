using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 2, SPEC-REP-001 §2.3 y §6.1 punto 5: las consultas de existencias a una fecha, sin movimiento y kardex resumido (reescritas para el volumen) dan las MISMAS cifras que la definición
/// directa: se calcula en memoria, desde el libro, con una secuencia al azar de semilla fija con negativos, traspasos, conteos y movimientos con la misma marca de tiempo. Datos ficticios.
/// </summary>
public sealed class ConsultasDeInventarioEquivalenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mov(Guid Concepto, Guid Almacen, string Tipo, int Sentido, decimal Cantidad, decimal Existencia, decimal Costo, DateTime En, int Orden);

    private static readonly string[] Entradas = ["entrada_compra", "entrada_traspaso", "entrada_apertura", "entrada_ajuste", "ajuste_conteo", "entrada_devolucion_cliente"];
    private static readonly string[] Salidas = ["salida_venta", "salida_traspaso", "salida_consumo_orden", "salida_merma", "salida_ajuste", "ajuste_conteo"];

    /// <summary>Cada consulta en su propio alcance de servicios, como una petición.</summary>
    private sealed class EnAlcance(EscenarioDeSesion e)
    {
        public Task<IReadOnlyList<FilaDeExistencia>> ExistenciasAsync(AlcanceDeReporte a, FiltroDeInventarioParaReporte f, DateTimeOffset c, CancellationToken t) => e.EnOperacionAsync(s => s.GetRequiredService<IConsultasInventario>().ExistenciasAsync(a, f, c, t));

        public Task<IReadOnlyList<FilaDeKardexResumido>> KardexResumidoAsync(AlcanceDeReporte a, FiltroDeInventarioParaReporte f, PeriodoDeReporte p, CancellationToken t) => e.EnOperacionAsync(s => s.GetRequiredService<IConsultasInventario>().KardexResumidoAsync(a, f, p, t));

        public Task<IReadOnlyList<FilaSinMovimiento>> SinMovimientoAsync(AlcanceDeReporte a, FiltroDeInventarioParaReporte f, DateTimeOffset d, CancellationToken t) => e.EnOperacionAsync(s => s.GetRequiredService<IConsultasInventario>().SinMovimientoAsync(a, f, d, t));
    }

    private static string Primera<TV>(Dictionary<(Guid, Guid), TV> esperado, Dictionary<(Guid, Guid), TV> real)
    {
        foreach (var (k, v) in esperado.OrderBy(x => x.Key))
        {
            if (!real.TryGetValue(k, out var r) || !EqualityComparer<TV>.Default.Equals(v, r))
            {
                return $"{k.Item1.ToString()[^4..]}/{k.Item2.ToString()[^4..]} esperado {v} real {(real.TryGetValue(k, out var q) ? q?.ToString() : "ausente")}";
            }
        }

        return "sobran filas: " + string.Join(", ", real.Keys.Except(esperado.Keys).Take(2));
    }

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Fecha(DateTime f) => f.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_las_consultas_de_existencias_a_fecha_sin_movimiento_y_kardex_dan_las_cifras_de_la_definicion_directa()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var e = m.E;
        var empresa = EscenarioDeSesion.EmpresaId;
        var sucursal = EscenarioDeSesion.SucursalId;
        var principal = Guid.Parse(m.T.Almacen);
        var almacenes = new List<Guid> { principal };
        foreach (var (clave, tipo) in new[] { ("EQ2", "vendible"), ("EQ3", "no_vendible") })
        {
            var id = Guid.CreateVersion7();
            almacenes.Add(id);
            await e.EjecutarAsync($"INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en) VALUES ({Bin(id)}, {Bin(empresa)}, {Bin(sucursal)}, '{clave}', 'Almacén {clave}', '{tipo}', 1, UTC_TIMESTAMP(3))");
        }

        var conceptos = new List<Guid>();
        for (var i = 0; i < 14; i++)
        {
            conceptos.Add(Guid.Parse(await e.ProductoAsync(m.T, "EQ-" + i.ToString(CultureInfo.InvariantCulture), 10m + i)));
        }

        var azar = new Random(20261203);
        var horas = Enumerable.Range(0, 9).Select(h => new DateTime(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc).AddHours(h * 7)).ToArray();
        var movimientos = new List<Mov>();
        var orden = 0;
        foreach (var concepto in conceptos)
        {
            foreach (var almacen in almacenes.Where(_ => azar.Next(3) > 0))
            {
                var cuantos = azar.Next(1, 14);
                var existencia = 0m;
                for (var k = 0; k < cuantos; k++)
                {
                    var entra = azar.Next(2) == 0;
                    var cantidad = azar.Next(1, 40) + (azar.Next(4) * 0.25m);
                    existencia += entra ? cantidad : -cantidad;
                    var tipo = entra ? Entradas[azar.Next(Entradas.Length)] : Salidas[azar.Next(Salidas.Length)];
                    movimientos.Add(new Mov(concepto, almacen, tipo, entra ? 1 : -1, cantidad, existencia, 5m + (azar.Next(900) / 100m) + 0.07m, horas[azar.Next(horas.Length)], orden++));
                }
            }
        }

        // Se inserta en un orden al azar: la secuencia, no la hora, desempata las marcas iguales. La secuencia de cada fila es el lugar en que entró.
        var insertados = movimientos.OrderBy(_ => azar.Next()).ToList();
        var secuencia = new Dictionary<int, int>();
        var n = 0;
        foreach (var x in insertados)
        {
            n++;
            secuencia[x.Orden] = n;
            var origen = Guid.CreateVersion7();
            await e.EjecutarAsync(
                "INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en) "
                + $"VALUES ({Bin(Guid.CreateVersion7())}, {Bin(empresa)}, {Bin(sucursal)}, {Bin(x.Concepto)}, {Bin(x.Almacen)}, '{x.Tipo}', {x.Sentido}, {x.Cantidad.ToString(CultureInfo.InvariantCulture)}, {x.Costo.ToString(CultureInfo.InvariantCulture)}, 'equivalencia', {Bin(origen)}, {Bin(origen)}, "
                + $"{x.Existencia.ToString(CultureInfo.InvariantCulture)}, {x.Costo.ToString(CultureInfo.InvariantCulture)}, '{Fecha(x.En)}')");
        }

        // Un saldo por par, con la existencia del último movimiento en el orden de entrada (los cero y los negativos incluidos) y el costo del producto.
        var pares = movimientos.GroupBy(x => (x.Concepto, x.Almacen)).ToList();
        foreach (var par in pares)
        {
            var existencia = par.OrderBy(x => secuencia[x.Orden]).Last().Existencia;
            await e.EjecutarAsync(
                $"INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, actualizado_en) VALUES ({Bin(Guid.CreateVersion7())}, {Bin(empresa)}, {Bin(sucursal)}, {Bin(par.Key.Concepto)}, {Bin(par.Key.Almacen)}, {existencia.ToString(CultureInfo.InvariantCulture)}, UTC_TIMESTAMP(3))");
        }

        var tipos = almacenes.Zip(new[] { "vendible", "vendible", "no_vendible" }).ToDictionary(z => z.First, z => z.Second);
        var inicio = new DateTimeOffset(horas[2], TimeSpan.Zero);
        var corte = new DateTimeOffset(horas[5], TimeSpan.Zero); // una marca que sí tiene movimientos: la comparación es estricta
        var fin = new DateTimeOffset(horas[8], TimeSpan.Zero);
        var periodo = new PeriodoDeReporte(DateOnly.FromDateTime(inicio.UtcDateTime), DateOnly.FromDateTime(fin.UtcDateTime), "UTC", [new DiaDelPeriodo(DateOnly.FromDateTime(inicio.UtcDateTime), inicio, fin)]);
        // Filtros combinados: un producto que sí se movió en ese almacén, y uno que sí se movió en algún almacén de ese tipo (si no hubiera ninguno, la comparación no probaría nada).
        var enElAlmacen = pares.First(p => p.Key.Almacen == almacenes[1]).Key.Concepto;
        var enUnVendible = pares.First(p => tipos[p.Key.Almacen] == "vendible").Key.Concepto;
        var filtros = new[]
        {
            new FiltroDeInventarioParaReporte(), new FiltroDeInventarioParaReporte(IncluirCero: true), new FiltroDeInventarioParaReporte(AlmacenId: almacenes[1]),
            new FiltroDeInventarioParaReporte(TipoAlmacen: "no_vendible", IncluirCero: true), new FiltroDeInventarioParaReporte(ConceptoId: conceptos[3], IncluirCero: true),
            new FiltroDeInventarioParaReporte(AlmacenId: almacenes[1], ConceptoId: enElAlmacen, IncluirCero: true), new FiltroDeInventarioParaReporte(TipoAlmacen: "vendible", ConceptoId: enUnVendible, IncluirCero: true),
        };
        var cortes = new[] { corte, new DateTimeOffset(horas[0], TimeSpan.Zero), new DateTimeOffset(horas[8].AddDays(1), TimeSpan.Zero) };
        var consultas = new EnAlcance(e);
        var errores = new List<string>();

        IEnumerable<Mov> Antes(DateTimeOffset f) => movimientos.Where(x => x.En < f.UtcDateTime);
        bool Pasa(FiltroDeInventarioParaReporte f, Guid concepto, Guid almacen) =>
            (f.AlmacenId is null || f.AlmacenId == almacen) && (f.TipoAlmacen is null || f.TipoAlmacen == tipos[almacen]) && (f.ConceptoId is null || f.ConceptoId == concepto);
        Mov Ultimo(IEnumerable<Mov> lista) => lista.OrderBy(x => x.En).ThenBy(x => secuencia[x.Orden]).Last();

        foreach (var conCosto in new[] { true, false })
        {
            var alcance = new AlcanceDeReporte(empresa, [sucursal], null, conCosto);
            foreach (var filtro in filtros)
            {
                foreach (var f in cortes)
                {
                    var esperado = new Dictionary<(Guid, Guid), (decimal Ex, decimal? Costo)>();
                    foreach (var par in pares.Where(p => Pasa(filtro, p.Key.Concepto, p.Key.Almacen)))
                    {
                        var previos = Antes(f).Where(x => x.Concepto == par.Key.Concepto && x.Almacen == par.Key.Almacen).ToList();
                        if (previos.Count == 0)
                        {
                            continue;
                        }

                        var ex = Ultimo(previos).Existencia;
                        if (ex == 0 && !filtro.IncluirCero)
                        {
                            continue;
                        }

                        esperado[(par.Key.Concepto, par.Key.Almacen)] = (ex, conCosto ? Ultimo(Antes(f).Where(x => x.Concepto == par.Key.Concepto)).Costo : null);
                    }

                    var real = (await consultas.ExistenciasAsync(alcance, filtro, f, CancellationToken.None)).ToDictionary(x => (x.ConceptoId, x.AlmacenId), x => (x.Existencia, x.CostoPromedio));
                    if (!esperado.OrderBy(x => x.Key).SequenceEqual(real.OrderBy(x => x.Key)))
                    {
                        errores.Add($"existencias costo={conCosto} filtro={filtro} corte={f:O}: esperadas {esperado.Count}, reales {real.Count}; difiere {Primera(esperado, real)}");
                    }
                }

                var k = (await consultas.KardexResumidoAsync(alcance, filtro, periodo, CancellationToken.None)).ToDictionary(x => (x.ConceptoId, x.AlmacenId), x => (x.Inicial, x.Entradas, x.Salidas, x.Final));
                var ke = new Dictionary<(Guid, Guid), (decimal, decimal, decimal, decimal)>();
                foreach (var par in pares.Where(p => Pasa(filtro, p.Key.Concepto, p.Key.Almacen)))
                {
                    var previos = Antes(inicio).Where(x => x.Concepto == par.Key.Concepto && x.Almacen == par.Key.Almacen).ToList();
                    var ini = previos.Count == 0 ? 0m : Ultimo(previos).Existencia;
                    var delPeriodo = par.Where(x => x.En >= inicio.UtcDateTime && x.En < fin.UtcDateTime).ToList();
                    var ent = delPeriodo.Where(x => x.Sentido == 1).Sum(x => x.Cantidad);
                    var sal = delPeriodo.Where(x => x.Sentido == -1).Sum(x => x.Cantidad);
                    if (ini != 0 || ent != 0 || sal != 0)
                    {
                        ke[(par.Key.Concepto, par.Key.Almacen)] = (ini, ent, sal, ini + ent - sal);
                    }
                }

                if (!ke.OrderBy(x => x.Key).SequenceEqual(k.OrderBy(x => x.Key)))
                {
                    errores.Add($"kardex costo={conCosto} filtro={filtro}: esperadas {ke.Count}, reales {k.Count}; difiere {Primera(ke, k)}");
                }

                foreach (var desde in new[] { new DateTimeOffset(horas[4], TimeSpan.Zero), new DateTimeOffset(horas[8].AddDays(1), TimeSpan.Zero) })
                {
                    var se = new Dictionary<(Guid, Guid), (DateTimeOffset?, DateTimeOffset?)>();
                    foreach (var par in pares.Where(p => Pasa(filtro, p.Key.Concepto, p.Key.Almacen)))
                    {
                        var saldo = par.OrderBy(x => secuencia[x.Orden]).Last().Existencia;
                        var salida = par.Where(x => x.Tipo is "salida_venta" or "salida_consumo_orden").Select(x => (DateTime?)x.En).Max();
                        var entrada = par.Where(x => x.Sentido == 1).Select(x => (DateTime?)x.En).Max();
                        if (saldo > 0 && (salida is null || salida < desde.UtcDateTime))
                        {
                            se[(par.Key.Concepto, par.Key.Almacen)] = (salida is null ? null : new DateTimeOffset(salida.Value, TimeSpan.Zero), entrada is null ? null : new DateTimeOffset(entrada.Value, TimeSpan.Zero));
                        }
                    }

                    var sr = (await consultas.SinMovimientoAsync(alcance, filtro, desde, CancellationToken.None)).ToDictionary(x => (x.ConceptoId, x.AlmacenId), x => (x.UltimaSalida, x.UltimaEntrada));
                    if (!se.OrderBy(x => x.Key).SequenceEqual(sr.OrderBy(x => x.Key)))
                    {
                        errores.Add($"sin movimiento costo={conCosto} filtro={filtro} desde={desde:O}: esperadas {se.Count}, reales {sr.Count}; difiere {Primera(se, sr)}");
                    }
                }
            }
        }

        Assert.True(errores.Count == 0, string.Join("\n", errores.Take(6)));
        Assert.True(pares.Count > 15 && movimientos.Any(x => x.Existencia < 0) && movimientos.GroupBy(x => (x.Concepto, x.Almacen, x.En)).Any(g => g.Count() > 1));
    }
}

using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Caja.Aplicacion.Sincronizacion;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-655 (SPEC-SYN-002 §7.2, §8.6 pasos 3 a 5 y §8.10; BR-CORE-001; CP-SYN-71): línea base y totales de conciliación de CAJA. La sucursal (base B) exporta y el central
/// (base A) carga. Literales propios (L4); datos 100 % ficticios. Sucursal S1 (la que viaja) y S2, de la misma empresa; zona America/Mexico_City (UTC-6).
/// </summary>
public sealed class LineaBaseDeCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string O1 = "00000000-0000-7000-8000-000055000001";
    private const string E1 = "00000000-0000-7000-8000-000055000002";
    private const string S1 = "00000000-0000-7000-8000-000055000003";
    private const string S2 = "00000000-0000-7000-8000-000055000004";
    private const string U1 = "00000000-0000-7000-8000-000055000005";
    private const string X = "00000000-0000-7000-8000-0000550000ff";
    private const string C = "'2026-03-10 18:00:00.000'";

    private static readonly ContextoDeCarga Contexto = new(Guid.Parse(O1), Guid.Parse(E1), Guid.Parse(S1));

    private static readonly string[] Tablas =
        ["pos_caja", "pos_turno", "pos_movimiento_caja", "pos_corte", "pos_corte_forma", "pos_pago", "pos_abono_cobrado", "pos_anticipo_cobrado"];

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static string G(int n) => $"00000000-0000-7000-8000-000055{n:x6}";

    private static string N(int n) => Id(G(n));

    private static string Fila(string sucursal) => $"{Id(E1)}, {Id(sucursal)}";

    private static List<string> Nucleo() =>
    [
        $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia POS', 1, {C})",
        "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
            + $"({Id(E1)}, {Id(O1)}, 'Empresa Ficticia POS', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {C})",
        $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(S1)}, {Id(E1)}, 'LP1', 'Sucursal ficticia uno', {C}), ({Id(S2)}, {Id(E1)}, 'LP2', 'Sucursal ficticia dos', {C})",
        $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(U1)}, {Id(O1)}, 'ficticio.pos', 'Persona Ficticia', 'x', {C})",
    ];

    private static string Pago(int n, string sucursal, int turno, string forma, decimal importe, decimal cambio, string? compensa, string en) =>
        "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, referencia, pagado_tipo, pagado_id, compensa_a_id, creado_en, creado_por) VALUES "
        + string.Create(CultureInfo.InvariantCulture, $"({N(n)}, {Fila(sucursal)}, {N(turno)}, '{forma}', {importe}, {cambio}, {(forma == "tarjeta" ? "'APR-655'" : "NULL")}, 'ven.documento', {Id(X)}, ")
        + $"{(compensa is null ? "NULL" : Id(compensa))}, '{en}', {Id(U1)})";

    /// <summary>
    /// Una fila o más de cada tabla de CAJA en S1 y lo mismo, más corto, en S2. El reembolso (0x501) tiene un identificador MENOR que el pago que compensa (0x5a1). Los pagos:
    /// día local 10: efectivo 170 con cambio 20, tarjeta 50 y el reembolso de 30 (03:00 UTC del 11); día local 11: efectivo 10.
    /// </summary>
    private static List<string> CajaDeLaSucursal() =>
    [
        "INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, pc_id, activa, creado_en, creado_por, version) VALUES "
            + $"({N(0x101)}, {Fila(S1)}, 'K1', 'Caja ficticia uno', NULL, 1, {C}, {Id(U1)}, 3), ({N(0x102)}, {Fila(S2)}, 'K1', 'Caja ficticia de S2', NULL, 1, {C}, {Id(U1)}, 1)",
        "INSERT INTO pos_turno (id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, cerrado_en, fondo_inicial, reaperturas, creado_en, creado_por, version) VALUES "
            + $"({N(0x201)}, {Fila(S1)}, {N(0x101)}, {Id(U1)}, 'cerrado', {C}, '2026-03-11 19:00:00.000', 50.25, 1, {C}, {Id(U1)}, 4), "
            + $"({N(0x202)}, {Fila(S2)}, {N(0x102)}, {Id(U1)}, 'abierto', {C}, NULL, 999.00, 0, {C}, {Id(U1)}, 1)",
        "INSERT INTO pos_movimiento_caja (id, empresa_id, sucursal_id, turno_id, tipo, importe, motivo_id, observaciones, creado_en, creado_por) VALUES "
            + $"({N(0x301)}, {Fila(S1)}, {N(0x201)}, 'entrada', 20.17, {Id(X)}, 'Cambio ficticio', {C}, {Id(U1)}), "
            + $"({N(0x302)}, {Fila(S1)}, {N(0x201)}, 'retiro', 5.00, {Id(X)}, NULL, '2026-03-11 18:00:00.000', {Id(U1)}), "
            + $"({N(0x303)}, {Fila(S2)}, {N(0x202)}, 'entrada', 777.00, {Id(X)}, NULL, {C}, {Id(U1)})",
        "INSERT INTO pos_corte (id, empresa_id, sucursal_id, turno_id, tipo, estado, diferencia_total, tolerancia, declaraciones, observaciones, motivo, anulado_por, anulado_en, anulado_motivo, creado_en, creado_por) VALUES "
            + $"({N(0x401)}, {Fila(S1)}, {N(0x201)}, 'corte', 'anulado', -1.50, 0, 2, NULL, NULL, {Id(U1)}, '2026-03-11 18:30:00.000', 'Faltó un retiro', '2026-03-11 18:10:00.000', {Id(U1)}), "
            + $"({N(0x402)}, {Fila(S1)}, {N(0x201)}, 'corte', 'vigente', 0, 0, 1, 'Cuadra', NULL, NULL, NULL, NULL, '2026-03-11 19:00:00.000', {Id(U1)})",
        "INSERT INTO pos_corte_forma (id, empresa_id, sucursal_id, corte_id, forma_pago_id, declarado, esperado, diferencia) VALUES "
            + $"({N(0x411)}, {Fila(S1)}, {N(0x401)}, 'efectivo', 194.42, 195.92, -1.50), ({N(0x412)}, {Fila(S1)}, {N(0x402)}, 'efectivo', 190.42, 190.42, 0), "
            + $"({N(0x413)}, {Fila(S1)}, {N(0x402)}, 'tarjeta', 50.00, 50.00, 0)",
        Pago(0x5a1, S1, 0x201, "efectivo", 170m, 20m, null, "2026-03-10 18:00:00.123"),
        Pago(0x5a2, S1, 0x201, "tarjeta", 50m, 0m, null, "2026-03-10 18:00:00.123"),
        Pago(0x501, S1, 0x201, "efectivo", -30m, 0m, G(0x5a1), "2026-03-11 03:00:00.000"),
        Pago(0x5a4, S1, 0x201, "efectivo", 10m, 0m, null, "2026-03-11 18:00:00.000"),
        Pago(0x5b1, S2, 0x202, "efectivo", 888m, 0m, null, "2026-03-10 18:00:00.000"),
        "INSERT INTO pos_abono_cobrado (id, empresa_id, sucursal_id, turno_id, folio, tercero_id, tercero_nombre, moneda, importe, cambio, saldo_restante, aplicaciones, creado_en, creado_por) VALUES "
            + $"({N(0x601)}, {Fila(S1)}, {N(0x201)}, 'AB-1', {Id(X)}, 'Cliente «ficticio»', 'MXN', 41.07, 0, 12.50, '[{{\"documentoId\": \"{X}\", \"importe\": 41.07}}]', {C}, {Id(U1)})",
        "INSERT INTO pos_anticipo_cobrado (id, empresa_id, sucursal_id, turno_id, folio, cliente_id, cliente_nombre, moneda, importe, cambio, origen_tipo, origen_id, creado_en, creado_por) VALUES "
            + $"({N(0x701)}, {Fila(S1)}, {N(0x201)}, 'AN-1', {Id(X)}, 'Cliente ficticio', 'MXN', 75.50, 4.50, 'ven.cotizacion', {Id(X)}, {C}, {Id(U1)})",
    ];

    private static async Task SqlAsync(EscenarioCore e, IEnumerable<string> sentencias)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var sql in sentencias)
        {
            _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        }
    }

    private async Task<EscenarioCore> BaseAsync(params IEnumerable<string>[] datos)
    {
        var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await SqlAsync(e, [.. Nucleo(), .. datos.SelectMany(d => d)]);
        return e;
    }

    private static Task<T> ConExportadorAsync<T>(EscenarioCore e, Func<IExportadorDeLineaBase, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeCaja>().Single()));

    private static Task<List<BloqueDeLineaBase>> ExportarAsync(EscenarioCore e) =>
        ConExportadorAsync(e, async x =>
        {
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(Guid.Parse(E1), Guid.Parse(S1), CancellationToken.None))
            {
                bloques.Add(b);
            }

            return bloques;
        });

    private static Task<TotalesDeModulo> TotalesAsync(EscenarioCore e, DateOnly desde, DateOnly hasta) =>
        ConExportadorAsync(e, x => x.TotalesAsync(Guid.Parse(S1), desde, hasta, CancellationToken.None));

    /// <summary>Carga los bloques en UNA transacción, como el cierre de la línea base: si un bloque lanza, no queda nada.</summary>
    private static Task CargarAsync(EscenarioCore e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeCaja>().Single();
            _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    foreach (var b in bloques)
                    {
                        await exportador.CargarAsync(b, contexto, ct);
                    }

                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return 0;
        });

    private static string TablaDe(BloqueDeLineaBase b) => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString()!;

    /// <summary>Todo lo de S1, fila por fila y con todas las columnas.</summary>
    private static async Task<List<string>> FotoAsync(EscenarioCore e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} WHERE sucursal_id = {Id(S1)} ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(tabla + "|" + string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }
        }

        return filas;
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_8_6_POS_01_la_linea_base_viaja_en_orden_de_carga_se_carga_igual_y_repetir_no_cambia_nada()
    {
        // 501 movimientos: dos bloques.
        var muchos = "SET SESSION cte_max_recursion_depth = 5000; INSERT INTO pos_movimiento_caja (id, empresa_id, sucursal_id, turno_id, tipo, importe, motivo_id, creado_en) "
            + "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 499) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000559', LPAD(HEX(i), 5, '0'))), {Fila(S1)}, {N(0x201)}, 'entrada', 0.01, {Id(X)}, {C} FROM n";
        using var sucursal = await BaseAsync(CajaDeLaSucursal(), [muchos]);
        using var central = await BaseAsync();

        var bloques = await ExportarAsync(sucursal);

        Assert.Equal(Enumerable.Range(1, bloques.Count), bloques.Select(b => b.Numero));
        Assert.All(bloques, b => Assert.Equal("pos", b.Modulo));
        Assert.Equal(Tablas, bloques.Select(TablaDe).Distinct());
        Assert.Equal([500, 1], bloques.Where(b => TablaDe(b) == "pos_movimiento_caja").Select(b => JsonElement.Parse(b.Contenido).GetProperty("filas").GetArrayLength()));

        // Los pagos que compensan van en un bloque posterior a los originales, aunque su identificador sea menor.
        var pagos = bloques.Where(b => TablaDe(b) == "pos_pago").ToList();
        Assert.Equal(2, pagos.Count);
        Assert.DoesNotContain(G(0x501), pagos[0].Contenido, StringComparison.Ordinal);
        Assert.Contains(G(0x501), pagos[1].Contenido, StringComparison.Ordinal);

        // Nada de S2.
        Assert.All(new[] { 0x102, 0x202, 0x303, 0x5b1 }.Select(G), id => Assert.All(bloques, b => Assert.DoesNotContain(id, b.Contenido, StringComparison.Ordinal)));

        // Ninguna columna se queda atrás: cada bloque trae exactamente las columnas no calculadas de su tabla.
        foreach (var bloque in bloques)
        {
            var enviadas = JsonElement.Parse(bloque.Contenido).GetProperty("filas")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal);
            var delEsquema = await sucursal.ConsultarEscalarAsync<string>(
                $"SELECT GROUP_CONCAT(column_name ORDER BY BINARY column_name SEPARATOR ',') FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{TablaDe(bloque)}' AND extra NOT LIKE '%GENERATED%'");
            Assert.Equal(delEsquema, string.Join(',', enviadas));
        }

        await CargarAsync(central, bloques, Contexto);

        var foto = await FotoAsync(sucursal);
        Assert.Equal(foto, await FotoAsync(central));
        var totales = await TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal(totales.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales);
        Assert.Equal(
            (1m, 1m, 501m, 2m, 3m, 4m, 1m, 1m),
            (totales.Totales["filas.pos_caja"], totales.Totales["filas.pos_turno"], totales.Totales["filas.pos_movimiento_caja"], totales.Totales["filas.pos_corte"],
                totales.Totales["filas.pos_corte_forma"], totales.Totales["filas.pos_pago"], totales.Totales["filas.pos_abono_cobrado"], totales.Totales["filas.pos_anticipo_cobrado"]));

        // CP-SYN-71 (mutación 3): cargar dos veces no cambia nada.
        await CargarAsync(central, bloques, Contexto);
        Assert.Equal(foto, await FotoAsync(central));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_8_6_POS_02_lo_que_el_central_ya_tiene_por_los_eventos_no_se_duplica_ni_se_pisa()
    {
        using var sucursal = await BaseAsync(CajaDeLaSucursal());
        using var central = await BaseAsync();
        var bloques = await ExportarAsync(sucursal);
        await CargarAsync(central, bloques.Where(b => TablaDe(b) is "pos_caja" or "pos_turno" or "pos_corte"), Contexto);

        // El aplicador (IT-653) ya avanzó la caja y dio id propio a un renglón del corte vigente.
        await SqlAsync(central, [
            $"UPDATE pos_caja SET nombre = 'Nombre posterior', version = 4 WHERE id = {N(0x101)}",
            $"INSERT INTO pos_corte_forma (id, empresa_id, sucursal_id, corte_id, forma_pago_id, declarado, esperado, diferencia) VALUES ({N(0x4c1)}, {Fila(S1)}, {N(0x402)}, 'tarjeta', 50.00, 50.00, 0)",
        ]);

        await CargarAsync(central, bloques, Contexto);

        Assert.Equal("Nombre posterior", await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM pos_caja WHERE id = {N(0x101)}"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM pos_corte_forma WHERE corte_id = {N(0x402)} AND forma_pago_id = 'tarjeta'"));
        Assert.Equal(4L, await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM pos_pago"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_un_bloque_de_otra_sucursal_un_id_ajeno_o_pagos_sin_turno_se_rechazan_completos()
    {
        using var sucursal = await BaseAsync(CajaDeLaSucursal());
        using var central = await BaseAsync();
        var bloques = await ExportarAsync(sucursal);
        var cajas = bloques.Single(b => TablaDe(b) == "pos_caja");
        var turnos = bloques.Single(b => TablaDe(b) == "pos_turno");
        var pagos = bloques.First(b => TablaDe(b) == "pos_pago");

        async Task RechazaAsync(IEnumerable<BloqueDeLineaBase> carga, ContextoDeCarga contexto, string motivo)
        {
            var antes = await FotoAsync(central);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, carga, contexto));
            Assert.StartsWith("pos.linea_base.rechazada", error.Message, StringComparison.Ordinal);
            Assert.Contains(motivo, error.Message, StringComparison.Ordinal);
            Assert.Equal(antes, await FotoAsync(central));
        }

        // Los pagos no entran antes que su turno, ni el turno antes que su caja.
        await RechazaAsync([cajas, pagos, turnos], Contexto, "no se ha cargado");
        await RechazaAsync([turnos], Contexto, "no se ha cargado");

        // El bloque es de S1 y quien lo sube es S2, o es de otra empresa; o trae una sola fila de S2.
        await RechazaAsync([cajas], Contexto with { SucursalId = Guid.Parse(S2) }, "otra empresa o sucursal");
        await RechazaAsync([cajas], Contexto with { EmpresaId = Guid.Parse(X) }, "otra empresa o sucursal");
        var mezclado = pagos.Contenido.Replace($"\"id\":\"{G(0x5a2)}\",\"empresa_id\":\"{E1}\",\"sucursal_id\":\"{S1}\"", $"\"id\":\"{G(0x5a2)}\",\"empresa_id\":\"{E1}\",\"sucursal_id\":\"{S2}\"", StringComparison.Ordinal);
        Assert.NotEqual(pagos.Contenido, mezclado);
        await RechazaAsync([cajas, turnos, pagos with { Contenido = mezclado }], Contexto, "otra empresa o sucursal");

        // En el central el identificador de la caja ya es de S2; y el turno que cuelga de ella tampoco entra.
        await SqlAsync(central, [$"INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, creado_en) VALUES ({N(0x101)}, {Fila(S2)}, 'K9', 'Caja ajena', {C})"]);
        await RechazaAsync([cajas], Contexto, "un identificador ya es de otra");
        await RechazaAsync([turnos], Contexto, "apunta a una fila de otra empresa o sucursal");

        // Un formato o una tabla desconocidos (un central anterior que no conoce la tabla, D3) no escriben nada.
        var desconocida = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, [cajas with { Contenido = cajas.Contenido.Replace("\"pos_caja\"", "\"pos_venta_espera\"", StringComparison.Ordinal) }], Contexto));
        Assert.Equal("pos.linea_base.formato_no_soportado", desconocida.Message);
    }

    [Fact(Timeout = 240_000)]
    public async Task SYN_002_8_10_los_totales_dan_pagos_por_forma_y_movimientos_por_tipo_por_dia_local_y_detectan_un_pago_que_falta()
    {
        using var sucursal = await BaseAsync(CajaDeLaSucursal());

        // El reembolso de las 03:00 UTC del 11 es del 10 en la sucursal.
        var dia10 = await TotalesAsync(sucursal, new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 10));
        Assert.Equal("pos", dia10.Modulo);
        Assert.Equal(
            new SortedDictionary<string, decimal>(StringComparer.Ordinal)
            {
                ["pagos"] = 3m,
                ["importePagos"] = 170m,
                ["pagos.efectivo"] = 2m,
                ["importePagos.efectivo"] = 120m,
                ["pagos.tarjeta"] = 1m,
                ["importePagos.tarjeta"] = 50m,
                ["movimientos"] = 1m,
                ["movimientos.entrada"] = 1m,
                ["importeMovimientos.entrada"] = 20.17m,
            },
            new SortedDictionary<string, decimal>(dia10.Totales.ToDictionary(), StringComparer.Ordinal));
        var dia11 = await TotalesAsync(sucursal, new DateOnly(2026, 3, 11), new DateOnly(2026, 3, 11));
        Assert.Equal(
            (1m, 10m, 1m, 10m, 1m, 5m),
            (dia11.Totales["pagos"], dia11.Totales["importePagos"], dia11.Totales["pagos.efectivo"], dia11.Totales["importePagos.efectivo"], dia11.Totales["movimientos.retiro"], dia11.Totales["importeMovimientos.retiro"]));

        var todo = await TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal(
            (4m, 180m, 50.25m, 434.84m, 41.07m, 75.50m),
            (todo.Totales["pagos"], todo.Totales["importePagos"], todo.Totales["fondoInicial"], todo.Totales["declaradoEnCortes"], todo.Totales["importeAbonosCobrados"], todo.Totales["importeAnticiposCobrados"]));

        // Mutación 5: el central al que le falta el pago del 11 no concilia, ni ese día ni en el historial.
        using var central = await BaseAsync();
        await CargarAsync(central, await ExportarAsync(sucursal), Contexto);
        await SqlAsync(central, [$"DELETE FROM pos_pago WHERE id = {N(0x5a4)}"]);
        Assert.Empty(ComparadorDeTotales.Comparar("pos", dia10.Totales, (await TotalesAsync(central, new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 10))).Totales));
        Assert.Contains(
            ComparadorDeTotales.Comparar("pos", dia11.Totales, (await TotalesAsync(central, new DateOnly(2026, 3, 11), new DateOnly(2026, 3, 11))).Totales),
            d => d.Total == "importePagos.efectivo" && d.Sucursal == 10m);
        Assert.Contains(ComparadorDeTotales.Comparar("pos", todo.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales), d => d.Total == "filas.pos_pago");
    }

    private sealed class DespuesDelCorte : IObservadorDeLineaBase
    {
        public Func<Task>? Hacer { get; set; }

        public Task DespuesDelCorteAsync(long corte, CancellationToken cancelacion) => Hacer?.Invoke() ?? Task.CompletedTask;
    }

    [Fact(Timeout = 400_000)]
    public async Task CP_SYN_71_con_cobros_reales_en_curso_ningun_turno_ni_pago_falta_ni_se_cuenta_dos_veces_alrededor_del_corte()
    {
        var gancho = new DespuesDelCorte();
        await using var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, sucursal: EscenarioInventarios.Ajustes, serviciosSucursal: s => s.AddSingleton<IObservadorDeLineaBase>(gancho));
        var s = e.Sucursal;

        // La sucursal operaba antes del enlace: con el enlace vigente CAT no deja escribir, así que se aparta mientras se dan de alta los datos.
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var tienda = await s.TiendaAsync();
        var admin = await s.ConPermisosAsync("adminpos", EscenarioCaja.PermisosDeAdministrador);
        await s.FormasAsync(admin);
        var jefe = await s.ConPermisosAsync("jefepos", [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(EscenarioCaja.PermisosDeSupervisor).Distinct()]);
        var producto = await s.ProductoAsync(tienda, "LBP-1", 100m, existencia: 40m);
        var caja = await s.CajaAsync(admin, "K655");
        var m = new MarcoDeCobro(s, tienda, admin, jefe, jefe, jefe, caja, caja, producto);
        var motivo = await EscenarioCaja.MotivoAsync(s, admin, "M655");

        async Task CobrarAsync(decimal efectivo)
        {
            var r = await m.VenderAsync(jefe, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", efectivo), MarcoDeCobro.Pago("tarjeta", 100m - efectivo, "APR-655")]);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        }

        Task<int> VersionAsync(string turno) => s.ConsultarEscalarAsync<int>($"SELECT version FROM pos_turno WHERE id = UUID_TO_BIN('{turno}')");

        // Un turno completo antes del enlace (con su corte) y otro abierto.
        var primero = await s.TurnoAsync(jefe, caja, 50.25m);
        await CobrarAsync(30m);
        Assert.Equal(HttpStatusCode.Created, (await s.MovimientoAsync(jefe, primero, "entrada", 20.17m, motivo)).Estado);
        var corte = await s.CorteAsync(jefe, primero, await VersionAsync(primero), 100.42m, 70m);
        Assert.True(corte.Estado == HttpStatusCode.Created, corte.Texto);
        var segundo = await s.TurnoAsync(jefe, caja, 10m);
        await CobrarAsync(40m);
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = UUID_TO_BIN('{e.EnlaceId}')");

        // Un cobro justo después del corte de la línea base: no viaja en ella, sí en los eventos.
        gancho.Hacer = () => CobrarAsync(60m);
        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);
        const string Pagos = "SELECT COUNT(*) FROM pos_pago";
        Assert.Equal((6, 4), (await e.EnSucursalAsync(Pagos), await e.EnCentralAsync(Pagos)));

        // Después del enlace: se cierra el turno que venía de antes y uno nuevo se abre sobre la caja anterior al enlace (mutación 4: no queda en Falta).
        var cierre = await s.CorteAsync(jefe, segundo, await VersionAsync(segundo), 0m, 0m);
        Assert.True(cierre.Estado == HttpStatusCode.Created, cierre.Texto);
        _ = await s.TurnoAsync(jefe, caja, 5m);
        await CobrarAsync(25m);

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        foreach (var consulta in new[]
        {
            Pagos, "SELECT COUNT(*) FROM pos_turno", "SELECT COUNT(*) FROM pos_corte", "SELECT COUNT(*) FROM pos_movimiento_caja", "SELECT CAST(SUM(importe - cambio) * 100 AS SIGNED) FROM pos_pago",
            "SELECT CAST(SUM(fondo_inicial) * 100 AS SIGNED) FROM pos_turno", "SELECT COUNT(*) FROM pos_turno WHERE estado = 'abierto'",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE tipo LIKE 'pos.%' AND estado <> 'aplicado'"));
    }
}

using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Terceros.Contratos;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-172 e IT-173 (D-34, DEC-194; FR-TER-009): volumen de la sección «Ventas y devoluciones» de la ficha del cliente. Solo con <c>PLATAFORMA_VOLUMEN_HISTORIAL=1</c> (no en la CI).
/// Supuesto técnico para medir, no dato del cliente: 1,000,000 de ventas en dos años y cerca de 20,000 devoluciones en una sucursal; «público en general» con 400,000, un cliente
/// grande con 50,000, uno frecuente con 5,000 y uno típico con 500. IT-173: mide el producto (consulta reescrita e índice <c>ven/0012</c>) en páginas cercanas y lejanas y con
/// filtro de fechas; sin el índice mide la consulta anterior y comprueba que ambas devuelven el mismo total y la misma página; mide el costo de escritura y el tamaño del índice.
/// No afirma tiempos: no hay cifra aprobada para esta sección. Datos ficticios.
/// </summary>
public sealed class VolumenDeHistorialDelClientePruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Documentos = 1_000_000;
    private const int Repeticiones = 7;
    private const int Tamano = 20;
    private const string Titulo = "Ventas y devoluciones";
    private const string Indice = "ix_ven_documento_empresa_id_sucursal_id_cliente_id_creado_en";
    private const int Escritas = 20_000;
    private const int Sueltas = 500;
    private const int Rondas = 3;
    private const int TamanoDeLote = 50_000;
    private const int PlazoDeCargaEnSegundos = 300;

    /// <summary>La meta propuesta de «listas y sección del historial» (SPEC-CRM-001 §13). Solo referencia: no es de esta sección.</summary>
    private const double ReferenciaMs = 500;

    [Fact(Timeout = 570_000)]
    public async Task CP_TER_52_FR_TER_009_volumen_de_ventas_y_devoluciones_en_la_ficha_del_cliente()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_HISTORIAL") != "1")
        {
            return;
        }

        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var jefe = await EscenarioCatalogo.UsuarioAsync(e, "jefe_ventas", [.. EscenarioVentas.Todos, "rep.ventas.consultar"]);
        var clientes = new (string Nombre, string Id)[]
        {
            ("publico en general (400000)", await e.ClienteAsync(m.T, "Publico ficticio de mostrador")),
            ("grande (50000)", await e.ClienteAsync(m.T, "Cliente ficticio grande")),
            ("frecuente (5000)", await e.ClienteAsync(m.T, "Cliente ficticio frecuente")),
            ("tipico (500)", await e.ClienteAsync(m.T, "Cliente ficticio tipico")),
        };
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        var guardia = Stopwatch.StartNew();
        await CargarAsync(e, m, [.. clientes.Select(c => c.Id)], empresa, sucursal);
        salida.WriteLine(FormattableString.Invariant(
            $"Carga {guardia.Elapsed.TotalSeconds:F0} s; documentos {await e.ContarAsync("ven_documento")}; devoluciones {await e.ContarAsync("ven_devolucion")}"));

        var cajero = await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM core_usuario WHERE nombre_acceso = 'cajero'");
        var usuarios = new (string Nombre, string Token, string? Propio)[] { ("con rep.ventas.consultar", jefe, null), ("alcance propio", m.Cajero, cajero) };
        var hoy = new DateTimeOffset(DateTimeOffset.UtcNow.Date, TimeSpan.Zero);
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();

        // 1) DESPUÉS: el producto, con su consulta y el índice de la migración.
        var medidos = new List<Caso>();
        foreach (var (quien, token, propio) in usuarios)
        {
            // El de más ventas va al final: lo primero que se mide tras la carga sale inflado por lo que la base todavía está escribiendo.
            foreach (var (nombre, id) in clientes.Reverse())
            {
                var primera = await SeccionAsync(e, token, id, null, null, 1);
                var ultima = (primera.Total + Tamano - 1) / Tamano;
                var casos = new (string Nombre, int Pagina, DateTimeOffset? Desde, DateTimeOffset? Hasta)[]
                {
                    ("pagina 1", 1, null, null), ("pagina 10", 10, null, null), ("pagina media", (ultima + 1) / 2, null, null), ("ultima pagina", ultima, null, null),
                    ("ultimos 30 dias", 1, hoy.AddDays(-30), null), ("30 dias de hace un año", 1, hoy.AddDays(-395), hoy.AddDays(-365)),
                };
                foreach (var (caso, pagina, desde, hasta) in casos)
                {
                    PaginaDeSeccion? obtenida = null;
                    var (mediana, peor) = await MedirAsync(async () => obtenida = await SeccionAsync(e, token, id, desde, hasta, pagina));
                    Anotar("DESPUES seccion", $"{quien} | {nombre} | {caso} (pagina {pagina}, total {obtenida!.Total})", mediana, peor);
                    medidos.Add(new Caso(quien, nombre, id, propio, caso, pagina, desde, hasta, obtenida.Total, [.. obtenida.Elementos.Select(x => x.Id)]));
                }

                var ruta = $"/api/v1/ter/terceros/{id}/historial?modulo=ven&tamano={Tamano}";
                var (m1, p1) = await MedirAsync(async () =>
                {
                    var r = await e.ObtenerAsync(ruta, token);
                    Assert.True(r.Estado == System.Net.HttpStatusCode.OK, r.Texto);
                    var seccion = r.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("titulo").GetString() == Titulo);
                    Assert.False(seccion.TryGetProperty("error", out _), r.Texto);
                });
                Anotar("DESPUES ruta", $"{quien} | {nombre} | modulo=ven", m1, p1);
            }
        }

        // Planes de la consulta nueva (copia del SQL del producto; su resultado se compara con el de la sección).
        foreach (var c in medidos.Where(c => c.Propio is null && (c.Id == clientes[0].Id || c.Id == clientes[3].Id) && c.Nombre is "pagina 1" or "ultima pagina"))
        {
            var (cuenta, lista) = SqlNuevo(empresa, sucursal, c);
            Assert.Equal(c.Ids, await IdsAsync(conexion, lista));
            await PlanAsync(conexion, $"NUEVA cuenta | {c.Cliente} | {c.Nombre}", cuenta);
            await PlanAsync(conexion, $"NUEVA pagina | {c.Cliente} | {c.Nombre}", lista);
        }

        // La consulta nueva directa, sin la sección alrededor: lo comparable con la anterior.
        foreach (var c in medidos)
        {
            var (cuenta, lista) = SqlNuevo(empresa, sucursal, c);
            var total = 0;
            var ids = new List<Guid>();
            var (mc, pc) = await MedirAsync(
                async () =>
                {
                    total = Convert.ToInt32(await EscalarAsync(conexion, cuenta), CultureInfo.InvariantCulture);
                    ids = await IdsAsync(conexion, lista);
                },
                3);
            Anotar("DESPUES consulta", $"{c.Quien} | {c.Cliente} | {c.Nombre} (pagina {c.Pagina}, total {total})", mc, pc);
            Assert.Equal(c.Total, total);
            Assert.Equal(c.Ids, ids);
        }

        // 2) ANTES: sin el índice, la consulta anterior. Mismo total y misma página que el producto en cada caso.
        await LargaAsync(e, $"DROP INDEX {Indice} ON ven_documento");
        await LargaAsync(e, "ANALYZE TABLE ven_documento");
        foreach (var c in medidos)
        {
            var (cuenta, lista) = SqlAnterior(empresa, sucursal, c);
            var total = 0;
            var ids = new List<Guid>();
            var (mc, pc) = await MedirAsync(
                async () =>
                {
                    total = Convert.ToInt32(await EscalarAsync(conexion, cuenta), CultureInfo.InvariantCulture);
                    ids = await IdsAsync(conexion, lista);
                },
                c.Nombre is "pagina 10" or "pagina media" && c.Id == clientes[0].Id ? 1 : 3);
            Anotar("ANTES consulta", $"{c.Quien} | {c.Cliente} | {c.Nombre} (pagina {c.Pagina}, total {total})", mc, pc);
            Assert.Equal(c.Total, total);
            Assert.Equal(c.Ids, ids);
        }

        // 3) Costo de escritura del índice: las mismas inserciones sin él y con él, repartidas entre los clientes; lo insertado se borra tras cada ronda.
        var sin = await EscribirAsync(e, empresa, sucursal);
        var bytesSin = await TamanoDeIndicesAsync(e);
        var creacion = Stopwatch.StartNew();
        await LargaAsync(e, await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "ven", "0012_indice_del_historial_del_cliente.sql")));
        var segundosDeCreacion = creacion.Elapsed.TotalSeconds;
        await LargaAsync(e, "ANALYZE TABLE ven_documento");
        var bytesCon = await TamanoDeIndicesAsync(e);
        var con = await EscribirAsync(e, empresa, sucursal);
        salida.WriteLine(FormattableString.Invariant($"ESCRITURA crear el indice sobre 1,000,000: {segundosDeCreacion:F1} s; indices de ven_documento {bytesSin / 1048576.0:F0} MB sin, {bytesCon / 1048576.0:F0} MB con"));
        salida.WriteLine(FormattableString.Invariant($"ESCRITURA lote de {Escritas}: sin {sin.Lote:F0} ms, con {con.Lote:F0} ms (mediana de {Rondas} rondas)"));
        salida.WriteLine(FormattableString.Invariant($"ESCRITURA una por transaccion: sin {sin.Suelta:F2} ms, con {con.Suelta:F2} ms (mediana de {Rondas} rondas de {Sueltas})"));

        void Anotar(string momento, string caso, double mediana, double peor) => salida.WriteLine(FormattableString.Invariant(
            $"MEDIDA {momento} | {caso}: mediana {mediana:F0} ms, peor {peor:F0} ms | {(peor <= ReferenciaMs ? "dentro" : "FUERA")} de {ReferenciaMs:F0} ms"));
    }

    private sealed record Caso(string Quien, string Cliente, string Id, string? Propio, string Nombre, int Pagina, DateTimeOffset? Desde, DateTimeOffset? Hasta, int Total, List<Guid> Ids);

    private static async Task<(double Lote, double Suelta)> EscribirAsync(EscenarioDeSesion e, string empresa, string sucursal)
    {
        // El cliente y el vendedor se copian de una venta ya cargada al azar del número: así las entradas caen por todo el índice.
        string Insertar(string donde) =>
            "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, "
            + "total, importe_pagado, saldo_por_pagar, fecha_local, huella, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), {empresa}, {sucursal}, 'ESC-', n.i, CONCAT('ESC-', LPAD(n.i, 7, '0')), v.cliente_id, v.cliente_nombre, v.vendedor_id, 'USD', 1, 100, 0, 16, 116, 116, 0, "
            + $"CURRENT_DATE, REPEAT('a', 64), UTC_TIMESTAMP(3) FROM numeros_prueba n JOIN ven_documento v ON v.id = n.id WHERE {donde}";
        const string Borrar = "DELETE FROM ven_documento WHERE empresa_id = {0} AND sucursal_id = {1} AND folio_serie = 'ESC-'";
        var lotes = new List<double>();
        var sueltas = new List<double>();
        for (var ronda = 0; ronda < Rondas; ronda++)
        {
            var reloj = Stopwatch.StartNew();
            await LargaAsync(e, "SET foreign_key_checks = 0; " + Insertar($"n.i <= {Escritas}"));
            lotes.Add(reloj.Elapsed.TotalMilliseconds);
            await LargaAsync(e, string.Format(CultureInfo.InvariantCulture, Borrar, empresa, sucursal));
            reloj.Restart();
            for (var i = 1; i <= Sueltas; i++)
            {
                await LargaAsync(e, "SET foreign_key_checks = 0; " + Insertar(FormattableString.Invariant($"n.i = {i * 37}")));
            }

            sueltas.Add(reloj.Elapsed.TotalMilliseconds / Sueltas);
            await LargaAsync(e, string.Format(CultureInfo.InvariantCulture, Borrar, empresa, sucursal));
        }

        lotes.Sort();
        sueltas.Sort();
        return (lotes[Rondas / 2], sueltas[Rondas / 2]);
    }

    private static async Task<long> TamanoDeIndicesAsync(EscenarioDeSesion e) => Convert.ToInt64(
        await e.ConsultarEscalarAsync<object>("SET SESSION information_schema_stats_expiry = 0; SELECT index_length FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'ven_documento'"),
        CultureInfo.InvariantCulture);

    /// <summary>Carga en lotes. De cada 2,000 documentos: 800 de público en general, 100 del grande, 10 del frecuente, 1 del típico y el resto entre mil clientes sin ficha.</summary>
    private static async Task CargarAsync(EscenarioDeSesion e, MundoDeCorrecciones m, string[] clientes, string empresa, string sucursal)
    {
        await LargaAsync(e, "CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await LargaAsync(e,
            "INSERT INTO numeros_prueba (i, id) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + "SELECT a.i + (b.i - 1) * 1000, UUID_TO_BIN(UUID(), 1) FROM n a CROSS JOIN n b");
        var cliente = $"CASE WHEN n.i MOD 2000 < 800 THEN UUID_TO_BIN('{clientes[0]}') WHEN n.i MOD 2000 < 900 THEN UUID_TO_BIN('{clientes[1]}') "
            + $"WHEN n.i MOD 2000 < 910 THEN UUID_TO_BIN('{clientes[2]}') WHEN n.i MOD 2000 = 910 THEN UUID_TO_BIN('{clientes[3]}') ELSE UNHEX(MD5(CONCAT('cliente', n.i MOD 2000 DIV 2, '-', n.i DIV 2000 MOD 2))) END";
        // Una de cada diez ventas es del cajero: es lo que ve quien solo tiene alcance propio.
        const string Vendedor = "(SELECT id FROM core_usuario WHERE nombre_acceso = IF(CRC32(CONCAT('v', n.i)) MOD 10 = 0, 'cajero', 'admin'))";
        const string Fecha = "DATE_SUB(UTC_TIMESTAMP(3), INTERVAL (1000000 - n.i) * 63 SECOND)";
        for (var desde = 1; desde <= Documentos; desde += TamanoDeLote)
        {
            var rango = $"n.i BETWEEN {desde} AND {desde + TamanoDeLote - 1}";
            await LargaAsync(e,
                "SET unique_checks = 0; SET foreign_key_checks = 0; "
                + "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, "
                + "total, importe_pagado, saldo_por_pagar, fecha_local, huella, creado_en) "
                + $"SELECT n.id, {empresa}, {sucursal}, 'VOL-', n.i, CONCAT('VOL-', LPAD(n.i, 7, '0')), {cliente}, 'Cliente ficticio de volumen', {Vendedor}, 'USD', 1, 100, 0, 16, 116, 116, 0, "
                + $"DATE({Fecha}), REPEAT('a', 64), {Fecha} FROM numeros_prueba n WHERE {rango}");
        }

        // Devoluciones: una de cada cincuenta ventas, repartidas por todos los clientes.
        await LargaAsync(e,
            "SET unique_checks = 0; SET foreign_key_checks = 0; "
            + "INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_caja, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, n.id, 'VDV-', n.i, CONCAT('VDV-', LPAD(n.i, 7, '0')), 'saldoFavor', UUID_TO_BIN('{m.MotivoDevolver}'), 116, 116, "
            + $"{Fecha} + INTERVAL 1 SECOND FROM numeros_prueba n WHERE CRC32(CONCAT('d', n.i)) MOD 50 = 0");
        await LargaAsync(e, "ANALYZE TABLE ven_documento, ven_devolucion");
    }

    /// <summary>Las sentencias de preparación (carga, índice, estadísticas) pasan del plazo por omisión de 30 s cuando el servidor va cargado: plazo propio, solo de la prueba.</summary>
    private static async Task LargaAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = PlazoDeCargaEnSegundos };
        await orden.ExecuteNonQueryAsync();
    }

    private static string FiltroVentas(string empresa, string sucursal, Caso c) =>
        $"v.empresa_id = {empresa} AND v.sucursal_id = {sucursal} AND v.cliente_id = UUID_TO_BIN('{c.Id}')" + Fechas("v", c)
        + (c.Propio is null ? string.Empty : $" AND v.vendedor_id = UUID_TO_BIN('{c.Propio}')");

    private static string FiltroDevoluciones(string empresa, string sucursal, Caso c) =>
        $"d.empresa_id = {empresa} AND d.sucursal_id = {sucursal} AND o.cliente_id = UUID_TO_BIN('{c.Id}')" + Fechas("d", c);

    private static string Fechas(string alias, Caso c) =>
        (c.Desde is { } d ? FormattableString.Invariant($" AND {alias}.creado_en >= '{d.UtcDateTime:yyyy-MM-dd HH:mm:ss}'") : string.Empty)
        + (c.Hasta is { } h ? FormattableString.Invariant($" AND {alias}.creado_en < '{h.UtcDateTime:yyyy-MM-dd HH:mm:ss}'") : string.Empty);

    private const string ColumnasVenta = "SELECT 'venta' AS tipo, v.id, v.folio, v.creado_en, v.total AS importe, v.estado, v.saldo_por_pagar AS saldo, '' AS venta_folio FROM ven_documento v";

    private const string ColumnasDevolucion = "SELECT 'devolucion' AS tipo, d.id, d.folio, d.creado_en, d.importe, 'registrada' AS estado, 0 AS saldo, o.folio AS venta_folio FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id";

    private const string Columnas = "SELECT h.tipo, h.id, h.folio, h.creado_en, h.importe, h.estado, h.saldo, h.venta_folio";

    private static long Desplazamiento(Caso c) => (c.Pagina - 1L) * Tamano;

    /// <summary>El SQL de <c>HistorialDeDocumentos</c> antes de IT-173: unión completa, se cuenta y se ordena entera. Los dos usuarios medidos ven devoluciones.</summary>
    private static (string Cuenta, string Lista) SqlAnterior(string empresa, string sucursal, Caso c)
    {
        var union = $"{ColumnasVenta} WHERE {FiltroVentas(empresa, sucursal, c)} UNION ALL {ColumnasDevolucion} WHERE {FiltroDevoluciones(empresa, sucursal, c)}";
        return ($"SELECT COUNT(*) FROM ({union}) h", $"{Columnas} FROM ({union}) h ORDER BY h.creado_en DESC, h.id DESC LIMIT {Tamano} OFFSET {Desplazamiento(c)}");
    }

    /// <summary>El de IT-173: dos conteos sumados; cada lado, solo con la llave del orden, ordenado y recortado (desplazamiento + tamaño) antes de unir, y lo demás se lee de la página.</summary>
    private static (string Cuenta, string Lista) SqlNuevo(string empresa, string sucursal, Caso c)
    {
        var ventas = FiltroVentas(empresa, sucursal, c);
        var devoluciones = $"{FiltroDevoluciones(empresa, sucursal, c)} AND o.empresa_id = {empresa} AND o.sucursal_id = {sucursal}";
        var tope = Desplazamiento(c) + Tamano;
        var cuenta = $"SELECT (SELECT COUNT(*) FROM ven_documento v WHERE {ventas}) + (SELECT COUNT(*) FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE {devoluciones})";
        var llaves = $"(SELECT 'venta' AS tipo, v.id, v.creado_en FROM ven_documento v WHERE {ventas} ORDER BY v.creado_en DESC, v.id DESC LIMIT {tope}) "
            + $"UNION ALL (SELECT 'devolucion', d.id, d.creado_en FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE {devoluciones} ORDER BY d.creado_en DESC, d.id DESC LIMIT {tope})";
        var lista = "SELECT k.tipo, k.id, COALESCE(v.folio, d.folio), k.creado_en, COALESCE(v.total, d.importe), COALESCE(v.estado, 'registrada'), COALESCE(v.saldo_por_pagar, 0), COALESCE(o.folio, '') "
            + $"FROM (SELECT h.tipo, h.id, h.creado_en FROM ({llaves}) h ORDER BY h.creado_en DESC, h.id DESC LIMIT {Tamano} OFFSET {Desplazamiento(c)}) k "
            + $"LEFT JOIN ven_documento v ON k.tipo = 'venta' AND v.id = k.id AND v.empresa_id = {empresa} AND v.sucursal_id = {sucursal} "
            + $"LEFT JOIN ven_devolucion d ON k.tipo = 'devolucion' AND d.id = k.id AND d.empresa_id = {empresa} AND d.sucursal_id = {sucursal} "
            + $"LEFT JOIN ven_documento o ON o.id = d.documento_id AND o.empresa_id = {empresa} AND o.sucursal_id = {sucursal} ORDER BY k.creado_en DESC, k.id DESC";
        return (cuenta, lista);
    }

    private static async Task<PaginaDeSeccion> SeccionAsync(EscenarioDeSesion e, string token, string cliente, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina)
    {
        var r = await e.ComoAsync(token, async s => Resultado.Correcto(await s.GetServices<ISeccionHistorialTercero>().Single(x => x.Titulo == Titulo)
            .ObtenerAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(cliente), desde, hasta, pagina, Tamano, CancellationToken.None)));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor;
    }

    private static async Task<(double Mediana, double Peor)> MedirAsync(Func<Task> accion, int repeticiones = Repeticiones)
    {
        var tiempos = new List<double>();
        // Con más de un segundo por vuelta bastan tres: la corrida entera cabe en diez minutos.
        for (var i = 0; i < repeticiones && !(i >= 3 && tiempos.Min() > 1000); i++)
        {
            var reloj = Stopwatch.StartNew();
            await accion();
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        tiempos.Sort();
        return (tiempos[tiempos.Count / 2], tiempos[^1]);
    }

    private static async Task<object?> EscalarAsync(MySqlConnection conexion, string sql)
    {
        await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 120 };
        return await orden.ExecuteScalarAsync();
    }

    private static async Task<List<Guid>> IdsAsync(MySqlConnection conexion, string sql)
    {
        await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = 120 };
        await using var lector = await orden.ExecuteReaderAsync();
        var ids = new List<Guid>();
        while (await lector.ReadAsync())
        {
            // Esta conexión es directa, sin el formato de Guid del producto: el BINARY(16) se lee en su orden.
            ids.Add(lector.GetValue(1) is byte[] b ? new Guid(b, bigEndian: true) : lector.GetGuid(1));
        }

        return ids;
    }

    private async Task PlanAsync(MySqlConnection conexion, string nombre, string sql) =>
        salida.WriteLine($"PLAN {nombre}\n{Convert.ToString(await EscalarAsync(conexion, "EXPLAIN ANALYZE " + sql), CultureInfo.InvariantCulture)}");
}

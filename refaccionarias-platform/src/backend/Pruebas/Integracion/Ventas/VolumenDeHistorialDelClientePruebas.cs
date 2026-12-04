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
/// IT-172 (D-34, DEC-194; FR-TER-009): volumen de la sección «Ventas y devoluciones» de la ficha del cliente. Solo con <c>PLATAFORMA_VOLUMEN_HISTORIAL=1</c> (no en la CI).
/// Supuesto técnico para medir, no dato del cliente: 1,000,000 de ventas en dos años y cerca de 20,000 devoluciones en una sucursal; «público en general» con 400,000, un cliente
/// grande con 50,000, uno frecuente con 5,000 y uno típico con 500. Mide la sección del producto y la ruta, saca el plan de sus consultas y mide como propuesta (sin cambiar el
/// producto) una consulta reescrita y un índice creado solo en la base desechable. No afirma tiempos: no hay cifra aprobada para esta sección. Datos ficticios.
/// </summary>
public sealed class VolumenDeHistorialDelClientePruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Documentos = 1_000_000;
    private const int Repeticiones = 7;
    private const int Tamano = 20;
    private const string Titulo = "Ventas y devoluciones";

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
        var hace30 = DateTimeOffset.UtcNow.Date.AddDays(-30);
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();

        // 1) El producto tal como está: la sección en proceso y la ruta de la ficha.
        var referencia = new Dictionary<string, (int Total, List<Guid> Ids)>();
        foreach (var (quien, token, _) in usuarios)
        {
            foreach (var (nombre, id) in clientes)
            {
                foreach (var (caso, pagina, desde) in new (string, int, DateTimeOffset?)[] { ("pagina 1", 1, null), ("pagina 10", 10, null), ("ultimos 30 dias", 1, new DateTimeOffset(hace30, TimeSpan.Zero)) })
                {
                    PaginaDeSeccion? obtenida = null;
                    var (mediana, peor) = await MedirAsync(async () => obtenida = await SeccionAsync(e, token, id, desde, pagina));
                    referencia[$"{quien}|{nombre}|{caso}"] = (obtenida!.Total, [.. obtenida.Elementos.Select(x => x.Id)]);
                    Anotar("ACTUAL seccion", $"{quien} | {nombre} | {caso} (total {obtenida.Total})", mediana, peor);
                }

                var ruta = $"/api/v1/ter/terceros/{id}/historial?modulo=ven&tamano={Tamano}";
                var (m1, p1) = await MedirAsync(async () =>
                {
                    var r = await e.ObtenerAsync(ruta, token);
                    Assert.True(r.Estado == System.Net.HttpStatusCode.OK, r.Texto);
                    var seccion = r.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("titulo").GetString() == Titulo);
                    Assert.False(seccion.TryGetProperty("error", out _), r.Texto);
                });
                Anotar("ACTUAL ruta", $"{quien} | {nombre} | modulo=ven", m1, p1);
            }
        }

        // 2) Plan de las consultas actuales (copia del SQL de HistorialDeDocumentos; el paso 3 comprueba que cada variante devuelve el mismo total y la misma página que el producto).
        foreach (var (nombre, id) in new[] { clientes[0], clientes[3] })
        {
            var (cuenta, lista) = SqlActual(empresa, sucursal, id, null);
            await PlanAsync(conexion, $"ACTUAL cuenta | {nombre}", cuenta);
            await PlanAsync(conexion, $"ACTUAL pagina | {nombre}", lista);
        }

        // 3) Propuestas, solo en esta base desechable: consulta reescrita sin índice y, después, con índices.
        async Task ProponerAsync(string momento, Func<string, string, string, string?, (string Cuenta, string Lista)> armar, bool conPlan)
        {
            foreach (var (quien, _, propio) in usuarios)
            {
                foreach (var (nombre, id) in clientes)
                {
                    var (cuenta, lista) = armar(empresa, sucursal, id, propio);
                    var total = 0;
                    var ids = new List<Guid>();
                    var (mc, pc) = await MedirAsync(async () => total = Convert.ToInt32(await EscalarAsync(conexion, cuenta), CultureInfo.InvariantCulture));
                    var (ml, pl) = await MedirAsync(async () => ids = await IdsAsync(conexion, lista));
                    Anotar(momento, $"{quien} | {nombre} | cuenta {mc:F0} + pagina {ml:F0}", mc + ml, pc + pl);
                    var esperado = referencia[$"{quien}|{nombre}|pagina 1"];
                    Assert.Equal(esperado.Total, total);
                    Assert.Equal(esperado.Ids, ids);
                    if (conPlan && propio is null && (id == clientes[0].Id || id == clientes[3].Id))
                    {
                        await PlanAsync(conexion, $"{momento} cuenta | {nombre}", cuenta);
                        await PlanAsync(conexion, $"{momento} pagina | {nombre}", lista);
                    }
                }
            }
        }

        await ProponerAsync("PROPUESTA A (reescrita, sin indice)", SqlReescrito, true);

        await e.EjecutarAsync("CREATE INDEX ix_prueba_historial ON ven_documento (empresa_id, sucursal_id, cliente_id, creado_en, id, vendedor_id)");
        await e.EjecutarAsync("ANALYZE TABLE ven_documento");
        await ProponerAsync("PROPUESTA B (SQL actual, con indice)", SqlActual, false);
        await ProponerAsync("PROPUESTA C (reescrita, con indice)", SqlReescrito, true);

        void Anotar(string momento, string caso, double mediana, double peor) => salida.WriteLine(FormattableString.Invariant(
            $"MEDIDA {momento} | {caso}: mediana {mediana:F0} ms, peor {peor:F0} ms | {(peor <= ReferenciaMs ? "dentro" : "FUERA")} de {ReferenciaMs:F0} ms"));
    }

    /// <summary>Carga en lotes. De cada 2,000 documentos: 800 de público en general, 100 del grande, 10 del frecuente, 1 del típico y el resto entre mil clientes sin ficha.</summary>
    private static async Task CargarAsync(EscenarioDeSesion e, MundoDeCorrecciones m, string[] clientes, string empresa, string sucursal)
    {
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY, id BINARY(16) NOT NULL)");
        await e.EjecutarAsync(
            "INSERT INTO numeros_prueba (i, id) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) "
            + "SELECT a.i + (b.i - 1) * 1000, UUID_TO_BIN(UUID(), 1) FROM n a CROSS JOIN n b");
        var cliente = $"CASE WHEN n.i MOD 2000 < 800 THEN UUID_TO_BIN('{clientes[0]}') WHEN n.i MOD 2000 < 900 THEN UUID_TO_BIN('{clientes[1]}') "
            + $"WHEN n.i MOD 2000 < 910 THEN UUID_TO_BIN('{clientes[2]}') WHEN n.i MOD 2000 = 910 THEN UUID_TO_BIN('{clientes[3]}') ELSE UNHEX(MD5(CONCAT('cliente', n.i MOD 2000 DIV 2, '-', n.i DIV 2000 MOD 2))) END";
        // Una de cada diez ventas es del cajero: es lo que ve quien solo tiene alcance propio.
        const string Vendedor = "(SELECT id FROM core_usuario WHERE nombre_acceso = IF(CRC32(CONCAT('v', n.i)) MOD 10 = 0, 'cajero', 'admin'))";
        const string Fecha = "DATE_SUB(UTC_TIMESTAMP(3), INTERVAL (1000000 - n.i) * 63 SECOND)";
        for (var desde = 1; desde <= Documentos; desde += 100_000)
        {
            var rango = $"n.i BETWEEN {desde} AND {desde + 99_999}";
            await e.EjecutarAsync(
                "SET unique_checks = 0; SET foreign_key_checks = 0; "
                + "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, "
                + "total, importe_pagado, saldo_por_pagar, fecha_local, huella, creado_en) "
                + $"SELECT n.id, {empresa}, {sucursal}, 'VOL-', n.i, CONCAT('VOL-', LPAD(n.i, 7, '0')), {cliente}, 'Cliente ficticio de volumen', {Vendedor}, 'USD', 1, 100, 0, 16, 116, 116, 0, "
                + $"DATE({Fecha}), REPEAT('a', 64), {Fecha} FROM numeros_prueba n WHERE {rango}");
        }

        // Devoluciones: una de cada cincuenta ventas, repartidas por todos los clientes.
        await e.EjecutarAsync(
            "SET unique_checks = 0; SET foreign_key_checks = 0; "
            + "INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_caja, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID(), 1), {empresa}, {sucursal}, n.id, 'VDV-', n.i, CONCAT('VDV-', LPAD(n.i, 7, '0')), 'saldoFavor', UUID_TO_BIN('{m.MotivoDevolver}'), 116, 116, "
            + $"{Fecha} + INTERVAL 1 SECOND FROM numeros_prueba n WHERE CRC32(CONCAT('d', n.i)) MOD 50 = 0");
        await e.EjecutarAsync("ANALYZE TABLE ven_documento, ven_devolucion");
    }

    private static string FiltroVentas(string empresa, string sucursal, string cliente, string? propio) =>
        $"v.empresa_id = {empresa} AND v.sucursal_id = {sucursal} AND v.cliente_id = UUID_TO_BIN('{cliente}')" + (propio is null ? string.Empty : $" AND v.vendedor_id = UUID_TO_BIN('{propio}')");

    private static string FiltroDevoluciones(string empresa, string sucursal, string cliente) =>
        $"d.empresa_id = {empresa} AND d.sucursal_id = {sucursal} AND o.cliente_id = UUID_TO_BIN('{cliente}')";

    private const string ColumnasVenta = "SELECT 'venta' AS tipo, v.id, v.folio, v.creado_en, v.total AS importe, v.estado, v.saldo_por_pagar AS saldo, '' AS venta_folio FROM ven_documento v";

    private const string ColumnasDevolucion = "SELECT 'devolucion' AS tipo, d.id, d.folio, d.creado_en, d.importe, 'registrada' AS estado, 0 AS saldo, o.folio AS venta_folio FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id";

    /// <summary>El SQL de <c>HistorialDeDocumentos</c> hoy: unión completa, se cuenta y se ordena entera. Los dos usuarios medidos ven devoluciones.</summary>
    private static (string Cuenta, string Lista) SqlActual(string empresa, string sucursal, string cliente, string? propio)
    {
        var union = $"{ColumnasVenta} WHERE {FiltroVentas(empresa, sucursal, cliente, propio)} UNION ALL {ColumnasDevolucion} WHERE {FiltroDevoluciones(empresa, sucursal, cliente)}";
        return ($"SELECT COUNT(*) FROM ({union}) h", $"SELECT h.tipo, h.id, h.folio, h.creado_en, h.importe, h.estado, h.saldo, h.venta_folio FROM ({union}) h ORDER BY h.creado_en DESC, h.id DESC LIMIT {Tamano} OFFSET 0");
    }

    /// <summary>La reescritura propuesta: dos conteos sumados y cada lado ordenado y recortado (desplazamiento + tamaño) antes de unir.</summary>
    private static (string Cuenta, string Lista) SqlReescrito(string empresa, string sucursal, string cliente, string? propio)
    {
        var ventas = FiltroVentas(empresa, sucursal, cliente, propio);
        var devoluciones = FiltroDevoluciones(empresa, sucursal, cliente);
        var cuenta = $"SELECT (SELECT COUNT(*) FROM ven_documento v WHERE {ventas}) + (SELECT COUNT(*) FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE {devoluciones})";
        var lista = $"SELECT h.tipo, h.id, h.folio, h.creado_en, h.importe, h.estado, h.saldo, h.venta_folio FROM (({ColumnasVenta} WHERE {ventas} ORDER BY v.creado_en DESC, v.id DESC LIMIT {Tamano}) "
            + $"UNION ALL ({ColumnasDevolucion} WHERE {devoluciones} ORDER BY d.creado_en DESC, d.id DESC LIMIT {Tamano})) h ORDER BY h.creado_en DESC, h.id DESC LIMIT {Tamano}";
        return (cuenta, lista);
    }

    private static async Task<PaginaDeSeccion> SeccionAsync(EscenarioDeSesion e, string token, string cliente, DateTimeOffset? desde, int pagina)
    {
        var r = await e.ComoAsync(token, async s => Resultado.Correcto(await s.GetServices<ISeccionHistorialTercero>().Single(x => x.Titulo == Titulo)
            .ObtenerAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(cliente), desde, null, pagina, Tamano, CancellationToken.None)));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor;
    }

    private static async Task<(double Mediana, double Peor)> MedirAsync(Func<Task> accion)
    {
        var tiempos = new List<double>();
        // Con más de un segundo por vuelta bastan tres: la corrida entera cabe en diez minutos.
        for (var i = 0; i < Repeticiones && !(i >= 3 && tiempos.Min() > 1000); i++)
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

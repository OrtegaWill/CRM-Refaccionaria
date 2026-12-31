using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;
using Xunit.Abstractions;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-780 (SPEC-SYN-002 §8.3 y SPEC-FIN-001): un abono real de FIN, aplicado a muchos documentos, contra el tope de <c>filas</c> del central (IT-680; 5,000 filas
/// y 1,048,576 bytes, literales propios, L4). El evento no se arma a mano: lo produce la sucursal con la API de FIN y se toma tal como lo deja la bandeja de salida.
/// Mide cuántos documentos caben; por debajo del tope el central copia el abono completo; por encima la operación entera va a revisión sin escribir nada.
/// Datos ficticios.
/// </summary>
public sealed class AbonoContraElTopeDeFilasPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int TopeDeFilas = 5_000;
    private const int TopeDeBytes = 1_048_576;

    /// <summary>
    /// Un lote entero cabe: el abono grande es un solo evento y el límite del lote (1 MiB) no es lo que se mide aquí. Se asigna tras el arranque: por
    /// configuración, un valor mayor que el tope de la ruta no deja arrancar (IT-1251). El servidor de pruebas no aplica ese tope.
    /// </summary>
    private static void SinTopeDeLote(EscenarioCentral c) => c.Servicios.GetRequiredService<IOptions<OpcionesDelEnlace>>().Value.BytesPorLote = 67_108_864;

    private sealed record EventoSalido(string Tipo, int Version, string Cuerpo, Guid Operacion);

    /// <summary>La sucursal con un cliente, <c>n</c> ventas a crédito y un abono que las liquida todas. Importes con centavos distintivos.</summary>
    private sealed class Sucursal(EscenarioDeSesion e, Guid abono, Guid operacionDelAbono, decimal total, IReadOnlyList<EventoSalido> eventos) : IDisposable
    {
        public EscenarioDeSesion E { get; } = e;

        public Guid Abono { get; } = abono;

        public Guid OperacionDelAbono { get; } = operacionDelAbono;

        public decimal Total { get; } = total;

        public IReadOnlyList<EventoSalido> Eventos { get; } = eventos;

        public void Dispose() => E.Dispose();
    }

    private async Task<Sucursal> ProducirAsync(int n)
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente Ficticio 780"), 50_000_000m, 30);
        decimal total = 0;
        for (var i = 1; i <= n; i++)
        {
            var importe = 100m + (i % 97) + (i % 89 / 100m) + 0.01m;
            total += importe;
            _ = await e.VentaConFolioAsync(admin, cliente, importe, i);
        }

        var abonoId = Guid.CreateVersion7();
        var abono = await e.AbonarAsync(admin, cliente, total, abonoId: abonoId);
        Assert.True(abono.EsCorrecto, abono.Error?.Codigo);
        Assert.Equal(n, await e.ConsultarEscalarAsync<int>($"SELECT COUNT(*) FROM fin_abono_aplicacion WHERE origen_id = UUID_TO_BIN('{abonoId}')"));

        var eventos = new List<EventoSalido>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        // Dos lecturas: ordenar el abono grande (cientos de KB de JSON) junto con los demás agota la memoria de ordenamiento de MySQL. El abono es el último.
        foreach (var (filtro, orden) in new[] { ("tipo LIKE 'fin.%' AND tipo <> 'fin.abono.registrado'", " ORDER BY secuencia"), ("tipo = 'fin.abono.registrado'", string.Empty) })
        {
            await using var lector = await new MySqlCommand(
                "SELECT tipo, version_tipo, CAST(cuerpo AS CHAR), operacion_id FROM syn_bandeja_salida WHERE " + filtro + orden, conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                eventos.Add(new EventoSalido(lector.GetString(0), lector.GetInt32(1), lector.GetString(2), lector.GetGuid(3)));
            }
        }

        var operacion = eventos.Single(x => x.Tipo == "fin.abono.registrado").Operacion;
        return new Sucursal(e, abonoId, operacion, total, eventos);
    }

    /// <summary>Filas (suma de todas las listas de <c>filas</c>) y bytes UTF-8 de <c>filas</c> del evento, como los cuenta el central (literal propio).</summary>
    private static (long Filas, int Bytes) Medida(string cuerpo)
    {
        var filas = JsonElement.Parse(cuerpo).GetProperty("filas");
        var cuantas = filas.EnumerateObject().Where(t => t.Value.ValueKind == JsonValueKind.Array).Sum(t => (long)t.Value.GetArrayLength());
        return (cuantas, System.Text.Encoding.UTF8.GetByteCount(filas.GetRawText()));
    }

    private static List<EventoDePrueba> ComoLote(Sucursal s) => [.. s.Eventos.Select(x => new EventoDePrueba(x.Tipo, x.Cuerpo, x.Operacion, x.Version))];

    /// <summary>
    /// Lo que el central ya tiene cuando llega una sucursal (terceros y usuarios): se copian de la base de la sucursal. Nada de FIN ni de SYN. Es lo mismo que hace <c>AplicacionDeFinanzasPruebas</c>, que vacía solo las tablas de FIN.
    /// </summary>
    private static async Task CopiarReferenciasAsync(Sucursal s, EscenarioCentral c)
    {
        var origen = new MySqlConnectionStringBuilder(s.E.Cadena).Database;
        var destino = new MySqlConnectionStringBuilder(c.Cadena).Database;
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = @b AND table_type = 'BASE TABLE' AND (table_name LIKE 'ter\\_%' OR table_name = 'core_usuario')", conexion)
        { Parameters = { new("@b", origen) } }.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        _ = await new MySqlCommand("SET FOREIGN_KEY_CHECKS = 0", conexion).ExecuteNonQueryAsync();
        foreach (var tabla in tablas)
        {
            // Sin las columnas generadas: MySQL no deja escribirlas.
            var columnas = new List<string>();
            await using (var lector = await new MySqlCommand(
                "SELECT column_name FROM information_schema.columns WHERE table_schema = @b AND table_name = @t AND extra NOT LIKE '%GENERATED%' ORDER BY ordinal_position", conexion)
            { Parameters = { new("@b", origen), new("@t", tabla) } }.ExecuteReaderAsync())
            {
                while (await lector.ReadAsync())
                {
                    columnas.Add("`" + lector.GetString(0) + "`");
                }
            }

            var lista = string.Join(", ", columnas);
            _ = await new MySqlCommand($"INSERT IGNORE INTO `{destino}`.`{tabla}` ({lista}) SELECT {lista} FROM `{origen}`.`{tabla}`", conexion).ExecuteNonQueryAsync();
        }

        _ = await new MySqlCommand("SET FOREIGN_KEY_CHECKS = 1", conexion).ExecuteNonQueryAsync();
    }

    /// <summary>Envía al central lo que dejó la sucursal, en lotes de 200 eventos con secuencia continua, y aplica hasta vaciar.</summary>
    private static async Task<(int Aplicadas, int Detenidas)> EnviarYAplicarAsync(EscenarioCentral c, string token, Sucursal s)
    {
        var lote = ComoLote(s);
        for (var desde = 0; desde < lote.Count; desde += 200)
        {
            await EnviarAsync(c, token, S1, desde + 1, lote.Skip(desde).Take(200).ToList());
        }

        return await AplicarTodoAsync(c);
    }

    /// <summary>Vueltas de aplicación (cada una toma un tramo de la bandeja) hasta que ya no haya nada que aplicar. Detenidas: las de la última vuelta que detuvo algo.</summary>
    private static async Task<(int Aplicadas, int Detenidas)> AplicarTodoAsync(EscenarioCentral c)
    {
        int aplicadas = 0, detenidas = 0;
        for (var vuelta = 0; vuelta < 50; vuelta++)
        {
            var v = await c.AplicarAsync(S1);
            aplicadas += v.Aplicadas;
            detenidas = Math.Max(detenidas, v.Detenidas);
            if (v.Aplicadas == 0)
            {
                break;
            }
        }

        return (aplicadas, detenidas);
    }

    /// <summary>Lo que el central tiene de cobranza: conteos y sumas de las tres tablas de cobranza; igual antes y después de aplicar otra vez.</summary>
    private static async Task<string> FotoAsync(EscenarioCentral c) =>
        string.Join(
            "|",
            await NumeroAsync(c, "SELECT COUNT(*) FROM fin_abono"), await TextoAsync(c, "SELECT SUM(importe) FROM fin_abono"),
            await NumeroAsync(c, "SELECT COUNT(*) FROM fin_abono_aplicacion"), await TextoAsync(c, "SELECT SUM(importe) FROM fin_abono_aplicacion"),
            await NumeroAsync(c, "SELECT COUNT(*) FROM fin_documento_cobrar"), await TextoAsync(c, "SELECT SUM(saldo) FROM fin_documento_cobrar"));

    [Fact(Timeout = 900_000)]
    public async Task IT780_1_medicion_el_evento_del_abono_crece_en_linea_recta_con_los_documentos_aplicados()
    {
        var medidas = new Dictionary<int, (long Filas, int Bytes)>();
        foreach (var n in new[] { 100, 500, 1_000 })
        {
            using var s = await ProducirAsync(n);
            var abono = s.Eventos.Single(x => x.Tipo == "fin.abono.registrado");
            medidas[n] = Medida(abono.Cuerpo);
            salida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"N={n}: {medidas[n].Filas} filas y {medidas[n].Bytes} bytes"));
        }

        // Recta por los extremos; la de en medio debe caer en ella con ±5 %.
        var (bytesPorDocumento, bytesBase) = Recta(medidas[100].Bytes, medidas[1_000].Bytes);
        var (filasPorDocumento, filasBase) = Recta(medidas[100].Filas, medidas[1_000].Filas);
        Assert.InRange(medidas[500].Bytes, (bytesBase + (500 * bytesPorDocumento)) * 0.95, (bytesBase + (500 * bytesPorDocumento)) * 1.05);
        Assert.InRange(medidas[500].Filas, (filasBase + (500 * filasPorDocumento)) * 0.95, (filasBase + (500 * filasPorDocumento)) * 1.05);

        var porBytes = (int)Math.Floor((TopeDeBytes - bytesBase) / bytesPorDocumento);
        var porFilas = (int)Math.Floor((TopeDeFilas - filasBase) / filasPorDocumento);
        var maximo = Math.Min(porBytes, porFilas);
        salida.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"IT-780 N máximo medido: {maximo} documentos por abono (por bytes {porBytes} a {bytesPorDocumento:F1} bytes cada uno; por filas {porFilas} a {filasPorDocumento:F2} filas cada uno)."));
        Assert.True(maximo > 100 && maximo < 1_000, $"N máximo medido: {maximo} (por bytes {porBytes}, por filas {porFilas}).");
    }

    private static (double PorDocumento, double Base) Recta(double en100, double en1000)
    {
        var pendiente = (en1000 - en100) / 900;
        return (pendiente, en100 - (100 * pendiente));
    }

    [Fact(Timeout = 900_000)]
    public async Task IT780_2_por_debajo_del_tope_el_central_copia_el_abono_completo_y_aplicar_otra_vez_no_cambia_nada()
    {
        const int n = 200;
        using var s = await ProducirAsync(n);
        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        SinTopeDeLote(c);
        await CopiarReferenciasAsync(s, c);
        var medida = Medida(s.Eventos.Single(x => x.Tipo == "fin.abono.registrado").Cuerpo);
        Assert.True(medida.Filas < TopeDeFilas && medida.Bytes < TopeDeBytes, $"{medida.Filas} filas y {medida.Bytes} bytes");

        var vuelta = await EnviarYAplicarAsync(c, token, s);

        Assert.Equal(0, vuelta.Detenidas);
        Assert.Equal(n + 2, vuelta.Aplicadas);
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_revision"));
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM fin_abono WHERE id = UUID_TO_BIN('{s.Abono}')"));
        Assert.Equal(s.Total.ToString("F2", CultureInfo.InvariantCulture), await TextoAsync(c, $"SELECT importe FROM fin_abono WHERE id = UUID_TO_BIN('{s.Abono}')"));
        Assert.Equal(n, await NumeroAsync(c, $"SELECT COUNT(*) FROM fin_abono_aplicacion WHERE origen_id = UUID_TO_BIN('{s.Abono}')"));
        Assert.Equal(s.Total.ToString("F2", CultureInfo.InvariantCulture), await TextoAsync(c, "SELECT SUM(importe) FROM fin_abono_aplicacion"));
        Assert.Equal(n, await NumeroAsync(c, "SELECT COUNT(*) FROM fin_documento_cobrar WHERE saldo = 0"));
        Assert.Equal(n, await NumeroAsync(c, "SELECT COUNT(*) FROM fin_documento_cobrar"));

        // Reproceso forzado: las llaves son los identificadores globales y nada cambia.
        var antes = await FotoAsync(c);
        _ = await c.EjecutarSqlAsync("UPDATE syn_bandeja_entrada SET estado = 'recibido', aplicado_en = NULL");
        var otraVez = await AplicarTodoAsync(c);
        Assert.Equal(n + 2, otraVez.Aplicadas);
        Assert.Equal(0, otraVez.Detenidas);
        Assert.Equal(antes, await FotoAsync(c));
    }

    /// <summary>Con N por encima del medido (IT780_1: unos 880 documentos), el abono rebasa el tope de bytes aunque no el de filas.</summary>
    private const int DocumentosPorEncima = 1_000;

    [Fact(Timeout = 900_000)]
    public async Task IT780_3_por_encima_del_tope_la_operacion_entera_va_a_revision_sin_escribir_y_conserva_el_abono()
    {
        using var s = await ProducirAsync(DocumentosPorEncima);
        var abono = s.Eventos.Single(x => x.Tipo == "fin.abono.registrado");
        var medida = Medida(abono.Cuerpo);
        Assert.True(medida.Filas > TopeDeFilas || medida.Bytes > TopeDeBytes, $"El abono de {DocumentosPorEncima} documentos mide {medida.Filas} filas y {medida.Bytes} bytes: no rebasa el tope.");

        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        SinTopeDeLote(c);
        await CopiarReferenciasAsync(s, c);

        var vuelta = await EnviarYAplicarAsync(c, token, s);

        // Se aplica todo lo demás (la línea de crédito y los documentos, cada uno su operación); el abono, ni una fila.
        Assert.Equal(1, vuelta.Detenidas);
        Assert.Equal(DocumentosPorEncima + 1, vuelta.Aplicadas);
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM fin_abono"));
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM fin_abono_aplicacion"));
        Assert.Equal(DocumentosPorEncima, await NumeroAsync(c, "SELECT COUNT(*) FROM fin_documento_cobrar WHERE saldo = importe"));
        Assert.Equal(DocumentosPorEncima, await NumeroAsync(c, "SELECT COUNT(*) FROM fin_documento_cobrar"));

        // La revisión conserva la operación del abono (y con ella sus eventos), para que alguien la atienda: nada se pierde.
        var operacion = $"UUID_TO_BIN('{s.OperacionDelAbono}')";
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM syn_revision WHERE operacion_id = {operacion}"));
        Assert.Equal(1, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_revision"));
        Assert.Equal("enRevision", await TextoAsync(c, $"SELECT estado FROM syn_revision WHERE operacion_id = {operacion}"));
        Assert.Equal("error", await TextoAsync(c, $"SELECT motivo FROM syn_revision WHERE operacion_id = {operacion}"));
        Assert.StartsWith(
            string.Create(CultureInfo.InvariantCulture, $"syn.aplicacion.filas_excede_el_tope: {medida.Filas} filas y {medida.Bytes} bytes"),
            await TextoAsync(c, $"SELECT detalle FROM syn_revision WHERE operacion_id = {operacion}"));
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM syn_bandeja_entrada WHERE operacion_id = {operacion} AND estado = 'enRevision' AND INSTR(CAST(cuerpo AS CHAR), '{s.Abono}') > 0"));
    }
}

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using MySqlConnector;
using Plataforma.Caja.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Sdk;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-1094 (BR-CORE-001, BR-CORE-002, BR-CORE-003; SPEC-POS-001 §5.1): las rutas de POS por identificador con un recurso real de OTRA EMPRESA (misma sucursal), de OTRA SUCURSAL (misma
/// empresa) y de OTRO CAJERO (misma empresa y sucursal), cada variante por separado. La fila se mueve por SQL con las llaves foráneas activas. Sin efecto: conteo y <c>CHECKSUM TABLE</c> de
/// todas las tablas (incluye estado y versión de la caja y del turno) salvo <c>core_idempotencia</c>, que guarda la respuesta de toda escritura con clave, también el 404: es el registro de
/// la petición, no un efecto. Las ventas en espera son de IT-995. Literales propios (L4); datos ficticios.
/// </summary>
public sealed partial class RutasDeCajaAjenasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Api = "/api/v1/pos";

    /// <summary>Lo que cuelga de un turno: se mueve con él. La caja se queda: un turno ajeno en una caja propia aísla el filtro del turno.</summary>
    private static readonly string[] HijasDelTurno = ["pos_movimiento_caja", "pos_pago", "pos_corte", "pos_corte_intento"];

    private sealed record Variante(string Nombre, string Columna, Guid Ajeno, Guid Propio);

    private static readonly Variante[] Variantes =
    [
        new("otra empresa, misma sucursal", "empresa_id", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.EmpresaId),
        new("otra sucursal, misma empresa", "sucursal_id", EscenarioDeSesion.OtraSucursalId, EscenarioDeSesion.SucursalId),
    ];

    private sealed record Caso(string Nombre, HttpStatusCode Control, Func<string, Task<RespuestaHttp>> Llamada);

    // ---- mover y comprobar ----

    /// <summary>Mueve la fila y comprueba que quedó realmente con ese dueño (una fila, ese valor).</summary>
    private static async Task MoverAsync(EscenarioDeSesion e, string tabla, string id, string columna, Guid valor)
    {
        await e.EjecutarAsync($"UPDATE {tabla} SET {columna} = UUID_TO_BIN('{valor}') WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal(1, await e.ContarAsync(tabla, $"id = UUID_TO_BIN('{id}') AND {columna} = UUID_TO_BIN('{valor}')"));
    }

    private static async Task MoverTurnoAsync(EscenarioDeSesion e, string turno, string columna, Guid valor)
    {
        await MoverAsync(e, "pos_turno", turno, columna, valor);
        foreach (var hija in HijasDelTurno)
        {
            await e.EjecutarAsync($"UPDATE {hija} SET {columna} = UUID_TO_BIN('{valor}') WHERE turno_id = UUID_TO_BIN('{turno}')");
        }
    }

    /// <summary>Ejecuta la llamada (lectura o escritura) y exige las mismas filas y el mismo <c>CHECKSUM TABLE</c> antes y después.</summary>
    private static async Task<(T Resultado, IReadOnlyList<string> Cambios)> ConFotoAsync<T>(EscenarioDeSesion e, Func<Task<T>> llamada)
    {
        var antes = await FotoAsync(e);
        var resultado = await llamada();
        var despues = await FotoAsync(e);
        return (resultado, [.. antes.Keys.Union(despues.Keys).Where(t => antes.GetValueOrDefault(t) != despues.GetValueOrDefault(t))]);
    }

    private static async Task<SortedDictionary<string, (long Filas, long Suma)>> FotoAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        foreach (var esperada in new[] { "pos_caja", "pos_turno", "pos_movimiento_caja", "pos_corte", "pos_corte_intento", "pos_pago", "ven_documento", "syn_bandeja_salida", "core_bitacora" })
        {
            Assert.Contains(esperada, tablas);
        }

        var foto = new SortedDictionary<string, (long, long)>(StringComparer.Ordinal);
        foreach (var tabla in tablas.Where(t => t != "core_idempotencia"))
        {
            var filas = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla] = (filas, suma.IsDBNull(1) ? 0 : suma.GetInt64(1));
        }

        return foto;
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12}|00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}|\"(traceId|correlacionId)\":\"[^\"]*\"")]
    private static partial Regex Variable();

    private static string SinIdentificadores(string texto) => Variable().Replace(texto, "#");

    private static Task<RespuestaHttp> EscribirAsync(EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, object cuerpo) =>
        e.ConClaveAsync(metodo, ruta, token, cuerpo, Guid.NewGuid().ToString());

    /// <summary>404 <c>core.no_existe</c>, con el mismo cuerpo que un identificador inexistente y sin cambiar ninguna tabla.</summary>
    private static async Task ExigirNoExisteAsync(EscenarioDeSesion e, string caso, string id, Func<string, Task<RespuestaHttp>> llamada)
    {
        var (r, cambios) = await ConFotoAsync(e, () => llamada(id));
        var inexistente = await llamada(Guid.CreateVersion7().ToString());
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"{caso}: esperado 404, llegó {r.Numero} {r.Texto}");
        Assert.True(r.Codigo == "core.no_existe", $"{caso}: esperado core.no_existe, llegó {r.Codigo}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        Assert.Equal(SinIdentificadores(inexistente.Texto), SinIdentificadores(r.Texto));
        Assert.True(cambios.Count == 0, $"{caso}: escribió en {string.Join(", ", cambios)}");
    }

    private static async Task ExigirControlAsync(string caso, HttpStatusCode esperado, Task<RespuestaHttp> llamada)
    {
        var control = await llamada;
        Assert.True(control.Estado == esperado, $"control propio de {caso}: esperado {(int)esperado}, llegó {control.Numero} {control.Texto}");
    }

    /// <summary>El recurso pasa a ser ajeno y la llamada es un 404 sin efecto; devuelto a su sitio, la misma llamada (mismo cuerpo) funciona: el 404 solo lo explica el filtro.</summary>
    private static async Task ExigirAjenoAsync(EscenarioDeSesion e, Variante v, string id, Func<Guid, Task> mover, params Caso[] casos)
    {
        var fallas = new List<string>();
        foreach (var caso in casos)
        {
            await mover(v.Ajeno);
            string? falla = null;
            try
            {
                await ExigirNoExisteAsync(e, $"BR-CORE-00{(v.Columna == "empresa_id" ? 1 : 2)}: {caso.Nombre}, {v.Nombre}", id, caso.Llamada);
            }
            catch (XunitException ex)
            {
                // Se junta la falla de cada caso: así se ve cuáles rutas dejó pasar el filtro, y no solo la primera.
                falla = ex.Message.Length > 200 ? ex.Message[..200] : ex.Message;
                fallas.Add(falla);
            }

            await mover(v.Propio);
            if (falla is null)
            {
                await ExigirControlAsync($"{caso.Nombre}, {v.Nombre}", caso.Control, caso.Llamada(id));
            }
        }

        Assert.True(fallas.Count == 0, string.Join(Environment.NewLine, fallas));
    }

    private static async Task<string[]> TextosAsync(EscenarioDeSesion e, string token, string[] rutas)
    {
        var textos = new string[rutas.Length];
        for (var i = 0; i < rutas.Length; i++)
        {
            var r = await e.ObtenerAsync(rutas[i], token);
            Assert.True(r.Estado == HttpStatusCode.OK, $"{rutas[i]}: {r.Numero} {r.Texto}");
            textos[i] = r.Texto;
        }

        return textos;
    }

    /// <summary>Con la fila ajena presente el cuerpo (datos y totales) es idéntico al de antes de que existiera; devuelta a su sitio, cambia: la fila sí habría salido.</summary>
    private static async Task ExigirMismoCuerpoAsync(EscenarioDeSesion e, string token, string[] rutas, string[] sola, Func<Variante, Guid, Task> mover)
    {
        foreach (var v in Variantes)
        {
            await mover(v, v.Ajeno);
            var (con, cambios) = await ConFotoAsync(e, () => TextosAsync(e, token, rutas));
            await mover(v, v.Propio);
            for (var i = 0; i < rutas.Length; i++)
            {
                Assert.True(sola[i] == con[i], $"BR-CORE-00{(v.Columna == "empresa_id" ? 1 : 2)}: {rutas[i]} con {v.Nombre}: esperado {sola[i]}, llegó {con[i]}");
            }

            Assert.True(cambios.Count == 0, $"{v.Nombre}: leer escribió en {string.Join(", ", cambios)}");
        }

        var control = await TextosAsync(e, token, rutas);
        for (var i = 0; i < rutas.Length; i++)
        {
            Assert.True(sola[i] != control[i], $"control de {rutas[i]}: la fila propia agregada debía cambiar la respuesta");
        }
    }

    // ---- escenario ----

    /// <summary>Quien puede todo sobre un turno de la sucursal: ve los de todos, corta con diferencia y reabre. Así ningún 404 se explica por la persona ni por un permiso.</summary>
    private static Task<string> EncargadoAsync(MarcoDeCobro m) =>
        m.E.ConPermisosAsync("encargadopos", [.. MarcoDeCobro.PermisosDeCobrador, PermisosDeCaja.CorteAutorizarDiferencia, PermisosDeCaja.TurnoReabrir]);

    private static Task<int> VersionAsync(EscenarioDeSesion e, string turno) => e.ConsultarEscalarAsync<int>($"SELECT version FROM pos_turno WHERE id = UUID_TO_BIN('{turno}')");

    private static object Movimiento(string motivo, string tipo, decimal importe) => new { movimientoId = Guid.CreateVersion7(), tipo, importe, motivoId = motivo };

    private static object Arqueo() => new { arqueoId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 13.57m } } };

    private static object Corte(int version, decimal efectivo, string? motivo = null) =>
        new { corteId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = efectivo } }, version, motivo };

    /// <summary>Un renglón de <c>pos_pago</c> de ese documento, escrito directo: positivo (cobro) o negativo (reembolso de <paramref name="compensa"/>).</summary>
    private static async Task<string> PagoDirectoAsync(EscenarioDeSesion e, string turno, string documento, decimal importe, string? compensa = null)
    {
        var id = Guid.CreateVersion7().ToString();
        await e.EjecutarAsync(
            "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, estado, pagado_tipo, pagado_id, compensa_a_id, creado_en) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN('{turno}'), 'efectivo', "
            + $"{importe.ToString(CultureInfo.InvariantCulture)}, 0, 'confirmado', 'ven.documento', UUID_TO_BIN('{documento}'), {(compensa is null ? "NULL" : $"UUID_TO_BIN('{compensa}')")}, UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task<string> VentaCobradaAsync(MarcoDeCobro m, string token, Guid pago)
    {
        var documento = Guid.CreateVersion7().ToString();
        var r = await m.VenderAsync(token, documento, 100m, [MarcoDeCobro.Pago("efectivo", 100m, id: pago)]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return documento;
    }

    // ---- variantes 1 y 2: otra empresa, otra sucursal ----

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_leer_y_cambiar_una_caja_ajena_es_404_sin_efecto_y_no_sale_en_la_lista()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        string[] listas = [$"{Api}/cajas", $"{Api}/cajas?activa=true"];
        var sola = await TextosAsync(e, m.Admin, listas);
        Assert.Contains("\"total\":2", sola[0], StringComparison.Ordinal);
        var caja = await e.CajaAsync(m.Admin, "C3");
        await ExigirMismoCuerpoAsync(e, m.Admin, listas, sola, (v, valor) => MoverAsync(e, "pos_caja", caja, v.Columna, valor));

        foreach (var v in Variantes)
        {
            var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM pos_caja WHERE id = UUID_TO_BIN('{caja}')");
            await ExigirAjenoAsync(
                e, v, caja, valor => MoverAsync(e, "pos_caja", caja, v.Columna, valor),
                new Caso("GET caja", HttpStatusCode.OK, id => e.ObtenerAsync($"{Api}/cajas/{id}", m.Admin)),
                new Caso("PUT caja", HttpStatusCode.OK, id => EscribirAsync(e, HttpMethod.Put, $"{Api}/cajas/{id}", m.Admin, new { nombre = "Caja " + v.Columna, activa = true, version })));
        }
    }

    [Fact(Timeout = 480_000)]
    public async Task BR_CORE_001_002_leer_operar_cortar_y_reabrir_un_turno_ajeno_es_404_sin_efecto()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var encargado = await EncargadoAsync(m);
        var motivo = await e.MotivoAsync(m.Admin);
        var turno = await m.TurnoAbiertoAsync(encargado, m.Caja1, 50m);
        var ruta = (string id) => $"{Api}/turnos/{id}";
        foreach (var v in Variantes)
        {
            Task Mover(Guid valor) => MoverTurnoAsync(e, turno, v.Columna, valor);
            var entrada = Movimiento(motivo, "entrada", 7.31m);
            var retiro = Movimiento(motivo, "retiro", 3.17m);
            var arqueo = Arqueo();
            var corte = Corte(await VersionAsync(e, turno), 41.93m);
            await ExigirAjenoAsync(
                e, v, turno, Mover,
                new Caso("GET turno", HttpStatusCode.OK, id => e.ObtenerAsync(ruta(id), encargado)),
                new Caso("GET movimientos", HttpStatusCode.OK, id => e.ObtenerAsync(ruta(id) + "/movimientos", encargado)),
                new Caso("POST movimiento (entrada)", HttpStatusCode.Created, id => EscribirAsync(e, HttpMethod.Post, ruta(id) + "/movimientos", encargado, entrada)),
                new Caso("POST movimiento (retiro)", HttpStatusCode.Created, id => EscribirAsync(e, HttpMethod.Post, ruta(id) + "/movimientos", encargado, retiro)),
                new Caso("POST arqueo", HttpStatusCode.Created, id => EscribirAsync(e, HttpMethod.Post, ruta(id) + "/arqueo", encargado, arqueo)),
                new Caso("POST corte", HttpStatusCode.Created, id => EscribirAsync(e, HttpMethod.Post, ruta(id) + "/corte", encargado, corte)));

            var deEsteTurno = $"turno_id = UUID_TO_BIN('{turno}')";
            Assert.Equal(1, await e.ContarAsync("pos_turno", $"id = UUID_TO_BIN('{turno}') AND estado = 'cerrado'"));
            Assert.Equal(1, await e.ContarAsync("pos_corte", $"{deEsteTurno} AND tipo = 'corte' AND estado = 'vigente'"));

            // El 404 de la reapertura deja el corte vigente y el turno cerrado (la foto lo compara); devuelto, se reabre y el corte queda anulado.
            var reapertura = new { motivo = "Motivo ficticio de reapertura", version = await VersionAsync(e, turno) };
            await ExigirAjenoAsync(
                e, v, turno, Mover, new Caso("POST reabrir", HttpStatusCode.OK, id => EscribirAsync(e, HttpMethod.Post, ruta(id) + "/reabrir", encargado, reapertura)));
            Assert.Equal(1, await e.ContarAsync("pos_turno", $"id = UUID_TO_BIN('{turno}') AND estado = 'abierto'"));
            Assert.Equal(0, await e.ContarAsync("pos_corte", $"{deEsteTurno} AND tipo = 'corte' AND estado = 'vigente'"));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_la_lista_de_turnos_no_trae_ni_cuenta_los_ajenos()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var encargado = await EncargadoAsync(m);
        var propio = await m.TurnoAbiertoAsync(encargado, m.Caja1, 50m);
        string[] rutas = [$"{Api}/turnos", $"{Api}/turnos?estado=abierto", $"{Api}/turnos?cajaId={m.Caja2}"];
        var sola = await TextosAsync(e, encargado, rutas);
        Assert.Contains(propio, sola[0], StringComparison.Ordinal);
        Assert.Contains("\"total\":1", sola[0], StringComparison.Ordinal);
        Assert.Contains("\"total\":0", sola[2], StringComparison.Ordinal);

        var ajeno = await m.TurnoAbiertoAsync(m.Otro, m.Caja2, 24.17m);
        await ExigirMismoCuerpoAsync(e, encargado, rutas, sola, (v, valor) => MoverTurnoAsync(e, ajeno, v.Columna, valor));
    }

    /// <summary>
    /// Un movimiento o un pago ajeno bajo un turno propio (un dato que nunca debería existir, pero que el filtro de la propia tabla debe tapar): no se lista, no se cuenta y no suma al esperado.
    /// Es la única forma de ejercer el filtro de <c>pos_movimiento_caja</c>: con el turno ajeno, la ruta ya respondió 404 antes.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_un_movimiento_o_un_pago_ajeno_bajo_un_turno_propio_no_se_lista_ni_suma()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var encargado = await EncargadoAsync(m);
        var motivo = await e.MotivoAsync(m.Admin);
        var turno = await m.TurnoAbiertoAsync(encargado, m.Caja1, 50m);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(encargado, turno, "entrada", 7.31m, motivo)).Estado);
        string[] rutas = [$"{Api}/turnos/{turno}/movimientos", $"{Api}/turnos/{turno}"];
        var sola = await TextosAsync(e, encargado, rutas);
        Assert.Contains("\"total\":1", sola[0], StringComparison.Ordinal);
        Assert.Contains("57.31", sola[1], StringComparison.Ordinal);

        var movimiento = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(encargado, turno, "entrada", 24.17m, motivo, movimiento)).Estado);
        await ExigirMismoCuerpoAsync(e, encargado, rutas, sola, (v, valor) => MoverAsync(e, "pos_movimiento_caja", movimiento.ToString(), v.Columna, valor));

        string[] detalle = [rutas[1]];
        var sinPago = await TextosAsync(e, encargado, detalle);
        var pago = await PagoDirectoAsync(e, turno, Guid.CreateVersion7().ToString(), 63.41m);
        await ExigirMismoCuerpoAsync(e, encargado, detalle, sinPago, (v, valor) => MoverAsync(e, "pos_pago", pago, v.Columna, valor));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_un_pago_o_un_documento_ajeno_es_404_en_pagos_comprobantes_y_reembolsables()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var pago = Guid.CreateVersion7();
        var documento = await VentaCobradaAsync(m, m.Cajero, pago);
        foreach (var v in Variantes)
        {
            await ExigirAjenoAsync(
                e, v, pago.ToString(), valor => MoverAsync(e, "pos_pago", pago.ToString(), v.Columna, valor),
                new Caso("GET pago", HttpStatusCode.OK, id => e.ObtenerAsync($"{Api}/pagos/{id}", m.Cajero)));
            await ExigirAjenoAsync(
                e, v, documento, valor => MoverAsync(e, "ven_documento", documento, v.Columna, valor),
                new Caso("GET comprobante", HttpStatusCode.OK, id => e.ObtenerAsync($"{Api}/comprobantes/{id}", m.Cajero)),
                new Caso("GET comprobante copia", HttpStatusCode.OK, id => e.ObtenerAsync($"{Api}/comprobantes/{id}?copia=true", m.Cajero)),
                new Caso("GET pagos reembolsables", HttpStatusCode.OK, id => e.ObtenerAsync($"{Api}/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId={id}", m.Cajero)));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_los_pagos_y_reembolsos_ajenos_de_un_documento_propio_no_salen_ni_restan()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var turno = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var pago = Guid.CreateVersion7();
        var documento = await VentaCobradaAsync(m, m.Cajero, pago);
        var reembolsables = $"{Api}/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId={documento}";
        string[] rutas = [reembolsables, $"{Api}/comprobantes/{documento}"];
        var sola = await TextosAsync(e, m.Cajero, rutas);
        var unico = Assert.Single((await e.ObtenerAsync(reembolsables, m.Cajero)).Cuerpo.GetProperty("pagos").EnumerateArray());
        Assert.Equal(0m, unico.GetProperty("reembolsado").GetDecimal());
        Assert.Equal(100m, unico.GetProperty("reembolsable").GetDecimal());

        // Un reembolso ajeno que compensa el pago propio: si contara, dejaría 57.59 por devolver.
        var reembolso = await PagoDirectoAsync(e, turno, documento, -42.41m, pago.ToString());
        await ExigirMismoCuerpoAsync(e, m.Cajero, rutas, sola, (v, valor) => MoverAsync(e, "pos_pago", reembolso, v.Columna, valor));

        // Otro pago ajeno del mismo documento.
        var conReembolso = await TextosAsync(e, m.Cajero, rutas);
        var otroPago = await PagoDirectoAsync(e, turno, documento, 24.17m);
        await ExigirMismoCuerpoAsync(e, m.Cajero, rutas, conReembolso, (v, valor) => MoverAsync(e, "pos_pago", otroPago, v.Columna, valor));

        // El turno de quien consulta, movido a otra empresa o sucursal, no cuenta como su turno abierto.
        Assert.True((await e.ObtenerAsync(reembolsables, m.Cajero)).Cuerpo.GetProperty("turnoActual").GetProperty("abierto").GetBoolean());
        foreach (var v in Variantes)
        {
            await MoverAsync(e, "pos_turno", turno, v.Columna, v.Ajeno);
            var r = await e.ObtenerAsync(reembolsables, m.Cajero);
            var actual = await e.ObtenerAsync($"{Api}/turnos/actual", m.Cajero);
            await MoverAsync(e, "pos_turno", turno, v.Columna, v.Propio);
            Assert.True(r.Estado == HttpStatusCode.OK && !r.Cuerpo.GetProperty("turnoActual").GetProperty("abierto").GetBoolean(), $"{v.Nombre}: {r.Numero} {r.Texto}");
            Assert.True(actual.Estado == HttpStatusCode.NotFound && actual.Codigo == "pos.turno.no_abierto", $"turno actual, {v.Nombre}: {actual.Numero} {actual.Texto}");
        }

        Assert.Equal(turno, (await e.ObtenerAsync($"{Api}/turnos/actual", m.Cajero)).Propiedad("id"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_los_pendientes_de_cobro_no_traen_ni_cuentan_documentos_ajenos()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var propio = await m.PendienteAsync(m.Cajero);
        string[] rutas = [$"{Api}/pendientes-cobro"];
        var sola = await TextosAsync(e, m.Cajero, rutas);
        Assert.Contains(propio, sola[0], StringComparison.Ordinal);
        Assert.Contains("\"total\":1", sola[0], StringComparison.Ordinal);
        var ajeno = await m.PendienteAsync(m.Cajero, 2m);
        await ExigirMismoCuerpoAsync(e, m.Cajero, rutas, sola, (v, valor) => MoverAsync(e, "ven_documento", ajeno, v.Columna, valor));
    }

    // ---- variante 3: otro cajero de la misma empresa y sucursal ----

    /// <summary>
    /// «El cajero ve y opera solo su turno» (SPEC-POS-001 §5.1 y §9): el de otra persona es 404 al leerlo y al cortarlo, y 422 <c>BR-POS-001</c> al moverle dinero o arquearlo; en la lista no
    /// sale aunque lo pida por <c>cajeroId</c>. El comprobante y los pendientes de cobro son de la sucursal, no de la persona: no entran aquí.
    /// </summary>
    [Fact(Timeout = 480_000)]
    public async Task BR_CORE_003_el_turno_y_el_pago_de_otro_cajero_no_se_leen_ni_se_operan()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var motivo = await e.MotivoAsync(m.Admin);
        var otroId = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'otropos'");
        var propio = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1, 50m);
        string[] listas = [$"{Api}/turnos", $"{Api}/turnos?cajeroId={otroId}", $"{Api}/turnos?cajaId={m.Caja2}"];
        var sola = await TextosAsync(e, m.Cajero, listas);
        Assert.Contains(propio, sola[1], StringComparison.Ordinal);

        var ajeno = await m.TurnoAbiertoAsync(m.Otro, m.Caja2, 24.17m);
        var pago = Guid.CreateVersion7();
        _ = await VentaCobradaAsync(m, m.Otro, pago);
        var ruta = $"{Api}/turnos/{ajeno}";

        // Lista: exactamente la de antes de que existiera el turno ajeno.
        var (con, cambios) = await ConFotoAsync(e, () => TextosAsync(e, m.Cajero, listas));
        for (var i = 0; i < listas.Length; i++)
        {
            Assert.True(sola[i] == con[i], $"BR-CORE-003: {listas[i]} con el turno de otro cajero: esperado {sola[i]}, llegó {con[i]}");
        }

        Assert.Empty(cambios);
        Assert.Equal(propio, (await e.ObtenerAsync($"{Api}/turnos/actual", m.Cajero)).Propiedad("id"));

        // Leer y cortar: 404, igual que uno inexistente.
        var entrada = Movimiento(motivo, "entrada", 7.31m);
        var retiro = Movimiento(motivo, "retiro", 3.17m);
        var arqueo = Arqueo();
        var version = await VersionAsync(e, ajeno);
        var corte = Corte(version, 128.31m, "Motivo ficticio");
        await ExigirNoExisteAsync(e, "GET turno de otro cajero", ajeno, id => e.ObtenerAsync($"{Api}/turnos/{id}", m.Cajero));
        await ExigirNoExisteAsync(e, "GET movimientos de otro cajero", ajeno, id => e.ObtenerAsync($"{Api}/turnos/{id}/movimientos", m.Cajero));
        await ExigirNoExisteAsync(e, "POST corte de otro cajero", ajeno, id => EscribirAsync(e, HttpMethod.Post, $"{Api}/turnos/{id}/corte", m.Cajero, corte));
        await ExigirNoExisteAsync(e, "GET pago de otro cajero", pago.ToString(), id => e.ObtenerAsync($"{Api}/pagos/{id}", m.Cajero));

        // Mover dinero o arquear: 422 BR-POS-001, sin efecto.
        foreach (var (nombre, final, cuerpo) in new[] { ("entrada", "/movimientos", entrada), ("retiro", "/movimientos", retiro), ("arqueo", "/arqueo", arqueo) })
        {
            var (r, tocadas) = await ConFotoAsync(e, () => EscribirAsync(e, HttpMethod.Post, ruta + final, m.Cajero, cuerpo));
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Codigo == "BR-POS-001", $"{nombre} en el turno de otro cajero: {r.Numero} {r.Texto}");
            Assert.True(tocadas.Count == 0, $"{nombre}: escribió en {string.Join(", ", tocadas)}");
        }

        // Su dueño sí puede con los mismos cuerpos; quien ve todos corta el ajeno solo con motivo (DEC-149).
        await ExigirControlAsync("GET turno", HttpStatusCode.OK, e.ObtenerAsync(ruta, m.Otro));
        await ExigirControlAsync("GET movimientos", HttpStatusCode.OK, e.ObtenerAsync(ruta + "/movimientos", m.Otro));
        await ExigirControlAsync("GET pago", HttpStatusCode.OK, e.ObtenerAsync($"{Api}/pagos/{pago}", m.Otro));
        await ExigirControlAsync("entrada", HttpStatusCode.Created, EscribirAsync(e, HttpMethod.Post, ruta + "/movimientos", m.Otro, entrada));
        await ExigirControlAsync("retiro", HttpStatusCode.Created, EscribirAsync(e, HttpMethod.Post, ruta + "/movimientos", m.Otro, retiro));
        await ExigirControlAsync("arqueo", HttpStatusCode.Created, EscribirAsync(e, HttpMethod.Post, ruta + "/arqueo", m.Otro, arqueo));
        Assert.Equal(2, (await e.ObtenerAsync($"{Api}/turnos", m.Supervisor)).Cuerpo.GetProperty("total").GetInt32());

        var (sinMotivo, tocadasSinMotivo) = await ConFotoAsync(e, () => EscribirAsync(e, HttpMethod.Post, ruta + "/corte", m.Supervisor, Corte(version, 128.31m)));
        Assert.True(sinMotivo.Estado == HttpStatusCode.UnprocessableEntity && sinMotivo.Codigo == "pos.turno.motivo_requerido", $"{sinMotivo.Numero} {sinMotivo.Texto}");
        Assert.Empty(tocadasSinMotivo);
        await ExigirControlAsync("corte del supervisor con motivo", HttpStatusCode.Created, EscribirAsync(e, HttpMethod.Post, ruta + "/corte", m.Supervisor, corte));

        // Ya cerrado, el turno ajeno sigue sin existir para el cajero, y reabrir es de quien tiene pos.turno.reabrir (BR-POS-004).
        await ExigirNoExisteAsync(e, "GET turno cerrado de otro cajero", ajeno, id => e.ObtenerAsync($"{Api}/turnos/{id}", m.Cajero));
        var reapertura = new { motivo = "Motivo ficticio de reapertura", version = await VersionAsync(e, ajeno) };
        var negada = await EscribirAsync(e, HttpMethod.Post, ruta + "/reabrir", m.Cajero, reapertura);
        Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"reabrir sin permiso: {negada.Numero} {negada.Texto}");
        Assert.Equal(1, await e.ContarAsync("pos_turno", $"id = UUID_TO_BIN('{ajeno}') AND estado = 'cerrado' AND reaperturas = 0"));
        Assert.Equal(1, await e.ContarAsync("pos_corte", $"turno_id = UUID_TO_BIN('{ajeno}') AND tipo = 'corte' AND estado = 'vigente'"));
        await ExigirControlAsync("reabrir del supervisor", HttpStatusCode.OK, EscribirAsync(e, HttpMethod.Post, ruta + "/reabrir", m.Supervisor, reapertura));
    }
}

using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Errores;
using Plataforma.Caja.Aplicacion;
using Plataforma.Caja.Aplicacion.Sincronizacion;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-833 (SPEC-SYN-002 §7.3 «regla del evento completo»): los eventos <c>pos.*</c> llevan <c>filas</c> con las filas completas, leídas en la transacción del hecho, y el central las copia
/// idénticas al origen (los ids de los renglones del corte y el rastro de declaraciones incluidos; los importes nunca se recalculan). La misma base hace de sucursal y, vaciada, de central.
/// Tipos de evento, tablas y columnas con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class EventosDeCajaConFilasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Creacion = "creado_en, creado_por, dispositivo_id";
    private const string Auditoria = Creacion + ", actualizado_en, actualizado_por, version";

    private static readonly string[] Tablas =
        ["pos_corte_forma", "pos_corte_intento", "pos_corte", "pos_pago", "pos_movimiento_caja", "pos_abono_cobrado", "pos_anticipo_cobrado", "pos_venta_espera", "pos_turno", "pos_caja"];

    private static readonly string[] Fotos =
    [
        $"SELECT id, empresa_id, sucursal_id, clave, nombre, pc_id, activa, {Auditoria} FROM pos_caja ORDER BY id",
        $"SELECT id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, cerrado_en, fondo_inicial, reaperturas, {Auditoria} FROM pos_turno ORDER BY id",
        $"SELECT id, empresa_id, sucursal_id, turno_id, tipo, importe, motivo_id, observaciones, {Creacion} FROM pos_movimiento_caja ORDER BY id",
        "SELECT id, empresa_id, sucursal_id, turno_id, tipo, estado, diferencia_total, tolerancia, autorizacion_id, declaraciones, observaciones, motivo, anulado_por, anulado_en, anulado_motivo, "
        + $"{Auditoria} FROM pos_corte ORDER BY id",
        "SELECT id, empresa_id, sucursal_id, corte_id, forma_pago_id, declarado, esperado, diferencia FROM pos_corte_forma ORDER BY id",
        "SELECT id, empresa_id, sucursal_id, turno_id, valor_solicitado, HEX(huella_declaracion), creado_en, creado_por FROM pos_corte_intento ORDER BY id",
        "SELECT id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, referencia, estado, pagado_tipo, pagado_id, compensa_a_id, "
        + $"{Creacion} FROM pos_pago ORDER BY id",
    ];

    private static async Task<List<string>> FotoAsync(EscenarioDeSesion e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var consulta in Fotos)
        {
            await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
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

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'pos.%' ORDER BY secuencia",
            conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
                await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9)));
        }

        return sobres;
    }

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonObject> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!.AsObject();
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static JsonElement Filas(SobreDeEvento sobre) => JsonElement.Parse(sobre.Datos).GetProperty("filas");

    private static int Cuantas(SobreDeEvento sobre, string tabla) => Filas(sobre).TryGetProperty(tabla, out var l) ? l.GetArrayLength() : 0;

    private static async Task<int> VersionDelTurnoAsync(MarcoDeCobro m, string turno) =>
        await m.E.ConsultarEscalarAsync<int>($"SELECT version FROM pos_turno WHERE id = UUID_TO_BIN('{turno}')");

    /// <summary>
    /// Una sucursal con: la caja registrada y cambiada, un turno con fondo, una entrada, un arqueo, una venta cobrada con efectivo (con cambio) y tarjeta, otra cobrada y cancelada con
    /// reembolso, el corte, la reapertura (anula el corte) y el corte nuevo; y, en la otra caja, un cajero que declara mal (queda su intento) y después corta bien.
    /// </summary>
    private async Task<MarcoDeCobro> OperarAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var jefe = await e.ConPermisosAsync(
            "jefe",
            [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(EscenarioCaja.PermisosDeSupervisor).Concat(["ven.venta.cancelar"]).Distinct()]);
        var gerente = await e.ConPermisosAsync("gerente", "ven.cancelacion.autorizar");
        var cancelar = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{cancelar}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'C833', 'Motivo C833', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        var motivoCaja = await e.MotivoAsync(m.Admin, "M833");

        var cambio = await e.ReemplazarAsync($"/api/v1/pos/cajas/{m.Caja1}", m.Admin, new { nombre = "Caja de mostrador", version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);

        var turno = await e.TurnoAsync(jefe, m.Caja1, 50.25m);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(jefe, turno, "entrada", 20.17m, motivoCaja)).Estado);
        var arqueo = await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/arqueo", jefe, new { arqueoId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 61.13m } } });
        Assert.True(arqueo.Estado == HttpStatusCode.Created, arqueo.Texto);

        var venta = await m.VenderAsync(jefe, EscenarioVentas.NuevoId(), 200m, [MarcoDeCobro.Pago("efectivo", 170m), MarcoDeCobro.Pago("tarjeta", 50m, "APR-833")], cantidad: 2m);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);

        var cancelada = EscenarioVentas.NuevoId();
        var otra = await m.VenderAsync(jefe, cancelada, 100m, [MarcoDeCobro.Pago("efectivo", 100m)]);
        Assert.True(otra.Estado == HttpStatusCode.Created, otra.Texto);
        var pagoOtra = otra.Cuerpo.GetProperty("pagos")[0].GetProperty("pagoId").GetString()!;
        object Cancelacion(string[]? autorizaciones) => new
        {
            tipo = "cancelacion",
            operacionId = EscenarioVentas.NuevoId(),
            documentoId = cancelada,
            motivoId = cancelar,
            observaciones = "Prueba",
            version = otra.Cuerpo.GetProperty("version").GetInt32(),
            reembolsos = new[] { new { pagoId = Guid.CreateVersion7(), compensaAPagoId = pagoOtra, formaPagoId = "efectivo", importe = 100m, referencia = (string?)null } },
            autorizacionIds = autorizaciones,
        };
        var pedida = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", jefe, Cancelacion(null), null);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", gerente, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var reembolso = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", jefe, Cancelacion([solicitud]), null);
        Assert.True(reembolso.Estado == HttpStatusCode.Created, reembolso.Texto);

        var corte = await e.CorteAsync(jefe, turno, await VersionDelTurnoAsync(m, turno), 200.13m, 50m);
        Assert.True(corte.Estado == HttpStatusCode.Created, corte.Texto);
        var reabre = await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/reabrir", jefe, new { motivo = "Faltó un retiro", version = await VersionDelTurnoAsync(m, turno) });
        Assert.True(reabre.Estado == HttpStatusCode.OK, reabre.Texto);
        var otroCorte = await e.CorteAsync(jefe, turno, await VersionDelTurnoAsync(m, turno), 190.13m, 50m);
        Assert.True(otroCorte.Estado == HttpStatusCode.Created, otroCorte.Texto);

        var turnoDelCajero = await e.TurnoAsync(m.Cajero, m.Caja2, 30m);
        var mal = await e.CorteAsync(m.Cajero, turnoDelCajero, 1, 5m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, mal.Estado);
        var aprobada2 = await e.PublicarAsync($"/api/v1/core/autorizaciones/{mal.Propiedad("solicitudId")}/aprobar", m.Supervisor, new { motivo = "Se recontó" });
        Assert.True(aprobada2.Estado == HttpStatusCode.OK, aprobada2.Texto);
        var bien = await e.CorteAsync(m.Cajero, turnoDelCajero, 1, 5m, autorizacion: Guid.Parse(mal.Propiedad("solicitudId")!));
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        return m;
    }

    [Fact(Timeout = 60_000)]
    public async Task Los_eventos_de_caja_publican_las_filas_completas_y_el_central_obtiene_filas_identicas_con_ids_de_renglon_e_intentos()
    {
        using var m = await OperarAsync();
        var e = m.E;
        var sobres = await BandejaAsync(e);

        Assert.All(sobres, s => Assert.True(JsonElement.Parse(s.Datos).TryGetProperty("filas", out _), s.Tipo));
        Assert.All(sobres.Where(s => s.Tipo is "pos.caja.registrada" or "pos.caja.actualizada"), s => Assert.Equal(1, Cuantas(s, "pos_caja")));
        var arqueos = sobres.Where(s => s.Tipo == "pos.arqueo.registrado").ToList();
        Assert.Single(arqueos);
        Assert.All(arqueos, s => Assert.Equal((1, 1), (Cuantas(s, "pos_corte"), Cuantas(s, "pos_corte_forma"))));
        Assert.All(arqueos, s => Assert.DoesNotMatch("esperado|diferencia", s.Datos));
        var cerrados = sobres.Where(s => s.Tipo == "pos.turno.cerrado").ToList();
        Assert.Equal(3, cerrados.Count);
        Assert.All(cerrados, s => Assert.Equal((1, 1), (Cuantas(s, "pos_turno"), Cuantas(s, "pos_corte"))));
        Assert.All(cerrados, s => Assert.True(Cuantas(s, "pos_corte_forma") >= 1));
        var formas = cerrados.SelectMany(s => Filas(s).GetProperty("pos_corte_forma").EnumerateArray().Select(f => f.GetProperty("id").GetString()!)).ToList();
        Assert.Equal(formas.Count, await e.ContarAsync("pos_corte_forma", "id IN (" + string.Join(", ", formas.Select(f => $"UUID_TO_BIN('{f}')")) + ")"));
        Assert.Equal(1, cerrados.Count(s => Cuantas(s, "pos_corte_intento") == 1));
        Assert.Equal(1, await e.ContarAsync("pos_corte_intento"));
        Assert.Equal(1, sobres.Count(s => s.Tipo == "pos.turno.reabierto" && Cuantas(s, "pos_turno") == 1 && Cuantas(s, "pos_corte") == 1));

        var efectivo = sobres.Where(s => s.Tipo == "pos.pago.registrado").SelectMany(s => Filas(s).GetProperty("pos_pago").EnumerateArray())
            .Single(f => f.GetProperty("importe").GetDecimal() == 170m);
        Assert.Equal(20m, efectivo.GetProperty("cambio").GetDecimal());
        Assert.False(string.IsNullOrEmpty(efectivo.GetProperty("creado_por").GetString()));
        var devuelto = sobres.Single(s => s.Tipo == "pos.pago.devuelto");
        Assert.Equal(-100m, Filas(devuelto).GetProperty("pos_pago")[0].GetProperty("importe").GetDecimal());

        var origen = await FotoAsync(e);
        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        Assert.Equal(origen, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("pos_pago", "forma_pago_id = 'efectivo' AND importe = 170 AND cambio = 20"));
        var delIntento = cerrados.SelectMany(s => Filas(s).TryGetProperty("pos_corte_intento", out var l) ? l.EnumerateArray() : []).Single();
        Assert.Equal(1, await e.ContarAsync("pos_corte_intento", $"id = UUID_TO_BIN('{delIntento.GetProperty("id").GetString()}') AND valor_solicitado = {delIntento.GetProperty("valor_solicitado").GetDecimal().ToString(CultureInfo.InvariantCulture)}"));
        Assert.True(delIntento.GetProperty("valor_solicitado").GetDecimal() > 0m);
        Assert.Equal(1, await e.ContarAsync("pos_corte", "tipo = 'corte' AND estado = 'anulado' AND anulado_motivo = 'Faltó un retiro' AND anulado_por IS NOT NULL"));
        var delReabierto = Filas(sobres.Single(s => s.Tipo == "pos.turno.reabierto")).GetProperty("pos_corte")[0];
        Assert.Equal(1, await e.ContarAsync("pos_corte", $"id = UUID_TO_BIN('{delReabierto.GetProperty("id").GetString()}') AND version = {delReabierto.GetProperty("version").GetInt64()}"));

        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        Assert.Equal(origen, await FotoAsync(e));
    }

    [Fact(Timeout = 60_000)]
    public async Task Un_evento_de_antes_sin_filas_se_sigue_aplicando_con_su_cuerpo_y_uno_alterado_o_ajeno_va_a_error_sin_escribir()
    {
        using var m = await OperarAsync();
        var e = m.E;
        var sobres = await BandejaAsync(e);
        var pagos = await e.ContarAsync("pos_pago");
        await VaciarAsync(e);

        // Sin filas: el cuerpo de siempre. Los importes salen igual; los renglones del corte llevan ids del central y el rastro de intentos no viaja.
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, Con(sobre, c => Assert.True(c.Remove("filas"))));
        }

        Assert.Equal(pagos, await e.ContarAsync("pos_pago"));
        Assert.Equal(1, await e.ContarAsync("pos_pago", "forma_pago_id = 'efectivo' AND importe = 170 AND cambio = 20"));
        Assert.Equal(0, await e.ContarAsync("pos_corte_intento"));
        await VaciarAsync(e);

        var anteriores = sobres.TakeWhile(s => s.Tipo != "pos.pago.registrado").ToList();
        foreach (var sobre in anteriores)
        {
            await AplicadoAsync(e, sobre);
        }

        var pago = sobres.First(s => s.Tipo == "pos.pago.registrado");

        // Una tabla que el evento no lleva, una fila de otra sucursal o un importe que no es el de la fila: Error, sin escribir nada.
        var ajena = await AplicarAsync(e, Con(pago, c => c["filas"]!.AsObject()["pos_corte"] = new JsonArray()));
        var deOtraSucursal = await AplicarAsync(e, Con(pago, c => c["filas"]!["pos_pago"]![0]!["sucursal_id"] = Guid.CreateVersion7().ToString()));
        var otroImporte = await AplicarAsync(e, Con(pago, c => c["importe"] = 1m));
        var otroCambio = await AplicarAsync(e, Con(pago, c => c["filas"]!["pos_pago"]![0]!["cambio"] = 1m));
        Assert.All(new[] { ajena, deOtraSucursal, otroImporte, otroCambio }, r => Assert.Equal(TipoDeAplicacion.Error, r.Tipo));
        Assert.Equal(0, await e.ContarAsync("pos_pago"));

        await AplicadoAsync(e, pago);
        Assert.Equal(1, await e.ContarAsync("pos_pago"));
    }

    [Fact(Timeout = 60_000)]
    public async Task BR_POS_001_el_arqueo_a_ciegas_con_diferencia_y_el_corte_con_otra_autorizacion_van_a_error_sin_escribir()
    {
        using var m = await OperarAsync();
        var e = m.E;
        var sobres = await BandejaAsync(e);
        await VaciarAsync(e);

        // El arqueo es a ciegas: ni la fila del corte ni su renglon pueden traer diferencia.
        var arqueo = sobres.Single(s => s.Tipo == "pos.arqueo.registrado");
        foreach (var s in sobres.TakeWhile(s => s != arqueo))
        {
            await AplicadoAsync(e, s);
        }

        var conDiferencia = await AplicarAsync(e, Con(arqueo, c => c["filas"]!["pos_corte"]![0]!["diferencia_total"] = 1m));
        var renglonConDiferencia = await AplicarAsync(e, Con(arqueo, c => c["filas"]!["pos_corte_forma"]![0]!["diferencia"] = 1m));
        Assert.All(new[] { conDiferencia, renglonConDiferencia }, r => Assert.Equal(TipoDeAplicacion.Error, r.Tipo));
        Assert.Equal(0, await e.ContarAsync("pos_corte"));
        await AplicadoAsync(e, arqueo);
        await VaciarAsync(e);

        // El corte: la autorizacion de la fila es la del cuerpo.
        var cerrado = sobres.First(s => s.Tipo == "pos.turno.cerrado" && JsonNode.Parse(s.Datos)!["corte"]!["autorizacionId"] is not null);
        foreach (var s in sobres.TakeWhile(s => s != cerrado))
        {
            await AplicadoAsync(e, s);
        }

        var otraAutorizacion = await AplicarAsync(e, Con(cerrado, c => c["filas"]!["pos_corte"]![0]!["autorizacion_id"] = Guid.CreateVersion7().ToString()));
        Assert.Equal(TipoDeAplicacion.Error, otraAutorizacion.Tipo);
        Assert.Equal(0, await e.ContarAsync("pos_corte", $"id = '{JsonNode.Parse(cerrado.Datos)!["corteId"]}'"));
    }

    [Fact(Timeout = 60_000)]
    public async Task Un_evento_que_pasa_del_tope_falla_con_un_error_claro_y_no_se_trunca()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        using var _ = e;
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var turno = await e.TurnoAsync(admin, await e.CajaAsync(admin), 10m);
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 10000; INSERT INTO pos_corte_intento (id, empresa_id, sucursal_id, turno_id, valor_solicitado, creado_en) "
            + $"WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 5100) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN('{turno}'), i, UTC_TIMESTAMP(3) FROM n");
        var antes = await e.ContarAsync("syn_bandeja_salida");

        var error = await Assert.ThrowsAsync<EventoDeCajaExcedeElTopeException>(() => e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                await s.GetRequiredService<RegistroDeCambios>().EventoAsync(
                    new Actor(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Guid.CreateVersion7(), null), "pos.turno.cerrado", new { turnoId = Guid.Parse(turno), corteId = (Guid?)null }, ct);
                return Resultado.Correcto();
            },
            CancellationToken.None)));

        Assert.Contains("pos.evento.filas_excede_el_tope", error.Message, StringComparison.Ordinal);
        Assert.Equal(antes, await e.ContarAsync("syn_bandeja_salida"));
    }

    [Fact(Timeout = 60_000)]
    public async Task Las_filas_del_evento_son_las_que_el_hecho_escribio_en_la_misma_transaccion_antes_de_confirmar()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        using var escena = e;
        _ = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var usuario = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario ORDER BY id LIMIT 1");
        var caja = Guid.CreateVersion7();
        var turno = Guid.CreateVersion7();
        var movimiento = Guid.CreateVersion7();

        // La caja y el turno se escriben directo: la preparación no publica eventos, para que solo la publicación del caso pase por lo que se prueba.
        await e.EjecutarAsync(
            $"INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('{caja}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'C833B', 'Caja 833', UTC_TIMESTAMP(3)); "
            + $"INSERT INTO pos_turno (id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, fondo_inicial, creado_en) VALUES (UUID_TO_BIN('{turno}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN('{caja}'), UUID_TO_BIN('{usuario}'), 'abierto', UTC_TIMESTAMP(3), 10, UTC_TIMESTAMP(3))");

        Exception? error = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var sql = s.GetRequiredService<ComandosSql>();
                _ = await sql.EjecutarAsync(
                    "INSERT INTO pos_movimiento_caja (id, empresa_id, sucursal_id, turno_id, tipo, importe, motivo_id, creado_en) VALUES (@id, @e, @s, @t, 'entrada', 12.34, @m, UTC_TIMESTAMP(3))",
                    ct, ("@id", movimiento), ("@e", EscenarioDeSesion.EmpresaId), ("@s", EscenarioDeSesion.SucursalId), ("@t", turno), ("@m", Guid.CreateVersion7()));
                error = await Record.ExceptionAsync(() => s.GetRequiredService<RegistroDeCambios>().EventoAsync(
                    new Actor(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Guid.CreateVersion7(), null), "pos.movimiento.registrado",
                    new { movimientoId = movimiento, turnoId = turno, importe = 12.34m }, ct));
                return Resultado.Correcto();
            },
            CancellationToken.None));

        // Publicar dentro de la transacción no falla y el evento trae la fila que esa misma transacción escribió (aún sin confirmar cuando se leyó).
        Assert.Null(error);
        var cuerpo = await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'pos.movimiento.registrado'");
        var fila = JsonElement.Parse(cuerpo).GetProperty("filas").GetProperty("pos_movimiento_caja")[0];
        Assert.Equal(movimiento.ToString(), fila.GetProperty("id").GetString());
        Assert.Equal(12.34m, fila.GetProperty("importe").GetDecimal());
        Assert.Equal(turno.ToString(), fila.GetProperty("turno_id").GetString());
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_833b_SYN_002_7_3_el_tope_de_filas_de_pos_responde_422_de_regla_con_su_codigo_y_no_500()
    {
        var contexto = new DefaultHttpContext();
        contexto.Response.Body = new MemoryStream();
        var excepcion = new EventoDeCajaExcedeElTopeException("pos.evento.filas_excede_el_tope: pos.turno.cerrado no cabe.");
        await new ManejoErroresMiddleware(_ => throw excepcion, NullLogger<ManejoErroresMiddleware>.Instance).InvokeAsync(contexto);
        contexto.Response.Body.Position = 0;
        var cuerpo = JsonNode.Parse(await new StreamReader(contexto.Response.Body).ReadToEndAsync())!;
        Assert.Equal(422, contexto.Response.StatusCode);
        Assert.Equal("regla-negocio", (string)cuerpo["tipo"]!);
        Assert.Equal("pos.evento.filas_excede_el_tope", (string)cuerpo["codigo"]!);
    }
}

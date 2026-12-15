using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-653 (SPEC-SYN-002 §8.3 y §14 paso 4; CP-SYN-63): el central aplica los eventos <c>pos.*</c>. Hace de central la misma base, vaciadas las tablas de Caja: usuarios y sucursales ya están,
/// como en el central cuando llega una sucursal. Nombres de eventos y campos, literales propios (L4). Datos ficticios.
/// </summary>
public sealed class AplicacionDeCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Tablas =
        ["pos_corte_forma", "pos_corte_intento", "pos_corte", "pos_pago", "pos_movimiento_caja", "pos_abono_cobrado", "pos_anticipo_cobrado", "pos_venta_espera", "pos_turno", "pos_caja"];

    private static readonly string[] TiposDeCaja =
    [
        "pos.caja.registrada", "pos.caja.actualizada", "pos.turno.abierto", "pos.turno.cerrado", "pos.turno.reabierto", "pos.movimiento.registrado", "pos.arqueo.registrado",
        "pos.pago.registrado", "pos.pago.devuelto",
    ];

    /// <summary>Lo que los eventos deben reconstruir. Sin los identificadores propios de los renglones del corte.</summary>
    private static readonly Dictionary<string, string> Consultas = new()
    {
        ["cajas"] = "SELECT id, empresa_id, sucursal_id, clave, nombre, pc_id, activa, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version FROM pos_caja ORDER BY id",
        ["turnos"] = "SELECT id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, cerrado_en, fondo_inicial, reaperturas, creado_en, creado_por, dispositivo_id, actualizado_en, "
            + "actualizado_por, version FROM pos_turno ORDER BY id",
        ["movimientos"] = "SELECT id, empresa_id, sucursal_id, turno_id, tipo, importe, motivo_id, observaciones, creado_en, creado_por, dispositivo_id FROM pos_movimiento_caja ORDER BY id",
        ["cortes"] = "SELECT id, empresa_id, sucursal_id, turno_id, tipo, estado, diferencia_total, tolerancia, autorizacion_id, declaraciones, observaciones, motivo, anulado_por, anulado_en, "
            + "anulado_motivo, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version FROM pos_corte ORDER BY id",
        ["formas"] = "SELECT empresa_id, sucursal_id, corte_id, forma_pago_id, declarado, esperado, diferencia FROM pos_corte_forma ORDER BY corte_id, forma_pago_id",
        ["pagos"] = "SELECT id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, referencia, estado, pagado_tipo, pagado_id, compensa_a_id, creado_en, creado_por, dispositivo_id "
            + "FROM pos_pago ORDER BY id",
    };

    private static async Task<List<string>> LeerAsync(EscenarioDeSesion e, string consulta)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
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

        return filas;
    }

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        foreach (var (nombre, consulta) in Consultas)
        {
            foto[nombre] = await LeerAsync(e, consulta);
        }

        return foto;
    }

    private static void AssertIguales(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> real)
    {
        foreach (var (nombre, filas) in esperada)
        {
            Assert.True(filas.SequenceEqual(real[nombre]), $"{nombre}:\nesperado\n{string.Join('\n', filas)}\nreal\n{string.Join('\n', real[nombre])}");
        }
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

    private static Task<IReadOnlyList<ReferenciaDeEvento>> ClavesAsync(EscenarioDeSesion e, SobreDeEvento sobre) =>
        e.EnOperacionAsync(s => Task.FromResult(s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).Claves(sobre)));

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static Guid Campo(SobreDeEvento s, string nombre) => Guid.Parse((string)JsonNode.Parse(s.Datos)![nombre]!);

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private sealed record Operado(MarcoDeCobro M, string Turno, string VentaCobrada);

    private static async Task<int> VersionDelTurnoAsync(MarcoDeCobro m, string turno) =>
        await m.E.ConsultarEscalarAsync<int>($"SELECT version FROM pos_turno WHERE id = UUID_TO_BIN('{turno}')");

    /// <summary>
    /// Una sucursal con: la caja registrada y cambiada, un turno con fondo, una entrada, un arqueo, una venta cobrada con efectivo (con cambio) y tarjeta, otra cobrada y cancelada con
    /// reembolso, el corte, la reapertura (anula el corte) y el corte nuevo.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var jefe = await e.ConPermisosAsync(
            "jefe",
            [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(EscenarioCaja.PermisosDeSupervisor).Concat(["ven.venta.cancelar"]).Distinct()]);
        var gerente = await e.ConPermisosAsync("gerente", "ven.cancelacion.autorizar");
        var cancelar = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{cancelar}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'C653', 'Motivo C653', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        var motivoCaja = await e.MotivoAsync(m.Admin, "M653");

        var cambio = await e.ReemplazarAsync($"/api/v1/pos/cajas/{m.Caja1}", m.Admin, new { nombre = "Caja de mostrador", version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);

        var turno = await e.TurnoAsync(jefe, m.Caja1, 50.25m);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(jefe, turno, "entrada", 20.17m, motivoCaja)).Estado);
        var arqueo = await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/arqueo", jefe, new { arqueoId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 61.13m } } });
        Assert.True(arqueo.Estado == HttpStatusCode.Created, arqueo.Texto);

        var cobrada = EscenarioVentas.NuevoId();
        var venta = await m.VenderAsync(jefe, cobrada, 200m, [MarcoDeCobro.Pago("efectivo", 170m), MarcoDeCobro.Pago("tarjeta", 50m, "APR-653")], cantidad: 2m);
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
        return new Operado(m, turno, cobrada);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_SYN_63_cada_evento_de_caja_tiene_aplicador_en_el_central_y_una_venta_cobrada_no_queda_en_revision_sin_aplicador()
    {
        var o = await OperarAsync();
        using var m = o.M;
        var sobres = await BandejaAsync(m.E);
        Assert.Equal(TiposDeCaja.Order(StringComparer.Ordinal), sobres.Select(s => s.Tipo).Distinct().Order(StringComparer.Ordinal));

        // Sin aplicador, SYN manda la operación a revisión «sinAplicador» (AplicacionEnElCentral: CatalogoDeAplicadores.Preparar).
        var sinAplicador = await m.E.EnOperacionAsync(s => Task.FromResult(
            TiposDeCaja.Where(t => !s.GetServices<IAplicadorDeEvento>().Any(a => a.Tipos.Contains(t, StringComparer.Ordinal))).ToList()));
        Assert.Empty(sinAplicador);
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_CP_SYN_63_el_central_reconstruye_la_caja_con_los_eventos_y_aplicarlos_dos_veces_no_cambia_nada()
    {
        var o = await OperarAsync();
        using var m = o.M;
        var e = m.E;
        var foto = await FotoAsync(e);
        Assert.Equal((2, 1, 1, 3, 4), (foto["cajas"].Count, foto["turnos"].Count, foto["movimientos"].Count, foto["cortes"].Count, foto["pagos"].Count));
        var sobres = await BandejaAsync(e);

        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));

        // La venta cobrada quedó completa: sus dos pagos, con el cambio; el reembolso es negativo y compensa al pago original; la reapertura anuló el primer corte.
        Assert.Equal(1, await e.ContarAsync("pos_pago", $"pagado_id = UUID_TO_BIN('{o.VentaCobrada}') AND forma_pago_id = 'efectivo' AND importe = 170 AND cambio = 20"));
        Assert.Equal(1, await e.ContarAsync("pos_pago", $"pagado_id = UUID_TO_BIN('{o.VentaCobrada}') AND forma_pago_id = 'tarjeta' AND importe = 50 AND referencia = 'APR-653'"));
        Assert.Equal(1, await e.ContarAsync("pos_pago", "importe = -100 AND compensa_a_id IS NOT NULL AND compensa_a_id IN (SELECT id FROM (SELECT id FROM pos_pago WHERE importe = 100) x)"));
        Assert.Equal(1, await e.ContarAsync("pos_corte", "tipo = 'corte' AND estado = 'anulado' AND anulado_motivo = 'Faltó un retiro' AND anulado_por IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("pos_corte", "tipo = 'corte' AND estado = 'vigente'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_lo_que_no_ha_llegado_espera_la_version_solo_avanza_y_otra_empresa_no_se_toca()
    {
        var o = await OperarAsync();
        using var m = o.M;
        var e = m.E;
        var sobres = await BandejaAsync(e);
        var caja1 = Guid.Parse(m.Caja1);
        var turno = Guid.Parse(o.Turno);
        var registrada = sobres.Single(s => s.Tipo == "pos.caja.registrada" && Campo(s, "cajaId") == caja1);
        var actualizada = sobres.Single(s => s.Tipo == "pos.caja.actualizada");
        var abierto = sobres.Single(s => s.Tipo == "pos.turno.abierto");
        var movimiento = sobres.Single(s => s.Tipo == "pos.movimiento.registrado");
        var arqueo = sobres.Single(s => s.Tipo == "pos.arqueo.registrado");
        var pagos = sobres.Where(s => s.Tipo == "pos.pago.registrado").ToList();
        var original = pagos.Single(s => JsonNode.Parse(s.Datos)!["importe"]!.GetValue<decimal>() == 100m);
        var devuelto = sobres.Single(s => s.Tipo == "pos.pago.devuelto");
        var cerrados = sobres.Where(s => s.Tipo == "pos.turno.cerrado").ToList();
        var reabierto = sobres.Single(s => s.Tipo == "pos.turno.reabierto");
        await VaciarAsync(e);

        // Sin la caja, el turno espera; sin el turno, lo que cuelga de él; sin el pago original, el reembolso; sin el corte, la reapertura (D1: sin filas de relleno).
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("pos.caja", caja1)), Par(await AplicarAsync(e, actualizada)));
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("pos.caja", caja1)), Par(await AplicarAsync(e, abierto)));
        await AplicadoAsync(e, registrada);
        foreach (var sobre in new[] { movimiento, arqueo, original, devuelto, cerrados[0], reabierto })
        {
            Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("pos.turno", turno)), Par(await AplicarAsync(e, sobre)));
        }

        await AplicadoAsync(e, abierto);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("pos.pago", Campo(devuelto, "compensaAId"))), Par(await AplicarAsync(e, devuelto)));
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("pos.corte", Guid.Parse((string)JsonNode.Parse(reabierto.Datos)!["corteAnulado"]!["corteId"]!))), Par(await AplicarAsync(e, reabierto)));
        Assert.Equal(0, await e.ContarAsync("pos_pago") + await e.ContarAsync("pos_corte") + await e.ContarAsync("pos_movimiento_caja"));

        // El reabierto llega y después un cerrado viejo repetido: gana la versión mayor y el corte anulado no vuelve a vigente.
        await AplicadoAsync(e, cerrados[0]);
        await AplicadoAsync(e, reabierto);
        await AplicadoAsync(e, cerrados[0]);
        Assert.Equal(1, await e.ContarAsync("pos_turno", "estado = 'abierto' AND reaperturas = 1 AND cerrado_en IS NULL"));
        Assert.Equal(1, await e.ContarAsync("pos_corte", "estado = 'anulado'"));
        Assert.Equal(0, await e.ContarAsync("pos_corte", "estado = 'vigente'"));

        // La caja: el cambio llega, y un registrada repetido (versión 1) no lo regresa.
        await AplicadoAsync(e, actualizada);
        await AplicadoAsync(e, registrada);
        Assert.Equal(1, await e.ContarAsync("pos_caja", "nombre = 'Caja de mostrador' AND version = 2"));

        // Un reembolso sin pago original o con signo positivo no se escribe: va a revisión.
        await AplicadoAsync(e, original);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Con(devuelto, c => c["importe"] = 100m))).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Con(devuelto, c => c["compensaAId"] = null))).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, Con(original, c => c["importe"] = -100m))).Tipo);
        await AplicadoAsync(e, devuelto);
        Assert.Equal(1, await e.ContarAsync("pos_pago", "importe = -100 AND compensa_a_id IS NOT NULL"));

        // Con otra empresa u otra sucursal nada se toca.
        var foto = await FotoAsync(e);
        foreach (var sobre in new[] { registrada, actualizada, abierto, movimiento, arqueo, original, devuelto, cerrados[1], reabierto })
        {
            foreach (var ajeno in new[] { sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId }, sobre with { SucursalId = EscenarioDeSesion.OtraSucursalId } })
            {
                var r = await AplicarAsync(e, ajeno);
                Assert.True(r.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {r.Tipo} {r.Detalle}");
            }
        }

        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(0, await e.ContarAsync("pos_pago", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') OR sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_claves_caja_turno_y_pago_para_que_lo_posterior_espere_detras()
    {
        var o = await OperarAsync();
        using var m = o.M;
        var sobres = await BandejaAsync(m.E);
        var turno = new ReferenciaDeEvento("pos.turno", Guid.Parse(o.Turno));
        var caja = new ReferenciaDeEvento("pos.caja", Guid.Parse(m.Caja1));
        Assert.Contains(caja, await ClavesAsync(m.E, sobres.Single(s => s.Tipo == "pos.caja.actualizada")));
        Assert.Contains(caja, await ClavesAsync(m.E, sobres.Single(s => s.Tipo == "pos.turno.abierto")));
        foreach (var s in sobres.Where(s => s.Tipo.StartsWith("pos.turno.", StringComparison.Ordinal) || s.Tipo is "pos.movimiento.registrado" or "pos.arqueo.registrado" or "pos.pago.registrado"))
        {
            Assert.Contains(turno, await ClavesAsync(m.E, s));
        }

        var devuelto = sobres.Single(s => s.Tipo == "pos.pago.devuelto");
        var claves = await ClavesAsync(m.E, devuelto);
        Assert.Contains(new ReferenciaDeEvento("pos.pago", Campo(devuelto, "pagoId")), claves);
        Assert.Contains(new ReferenciaDeEvento("pos.pago", Campo(devuelto, "compensaAId")), claves);
        Assert.Empty(await ClavesAsync(m.E, devuelto with { Datos = "no es json" }));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_SYN_63_el_anfitrion_central_real_registra_el_aplicador_de_cada_evento_de_caja()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var alcance = c.Servicios.CreateAsyncScope();
        var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();
        var sinAplicador = TiposDeCaja.Where(t => !aplicadores.Any(a => a.Tipos.Contains(t, StringComparer.Ordinal))).ToList();
        Assert.Empty(sinAplicador);
    }

    private static (TipoDeAplicacion, ReferenciaDeEvento) Par(ResultadoDeAplicacion r) => (r.Tipo, r.Referencia!);
}

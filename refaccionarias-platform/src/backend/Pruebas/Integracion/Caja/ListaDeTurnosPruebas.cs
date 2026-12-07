using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-376 (C4, P-14): la lista de turnos arma sus renglones en lote. Da lo mismo que antes y que la consulta de un turno, para cada quien ve lo mismo que antes
/// (corte a ciegas, FR-POS-007; turnos ajenos, SPEC-POS-001 §5.1 T5) y el número de consultas ya no crece con los renglones. Datos ficticios.
/// </summary>
public sealed class ListaDeTurnosPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private sealed record Turnos(MarcoDeCobro M, string Cerrado, string Abierto, string DeAyer, string Motivo);

    private async Task<Turnos> EscenarioAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var motivo = await e.MotivoAsync(m.Admin);

        // Turno cerrado del cajero: fondo 100, efectivo 250 con cambio 50, tarjeta 80.25 y una entrada de 30.
        var cerrado = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1, 100m);
        await e.PagoAsync(cerrado, "efectivo", 250m, 50m);
        await e.PagoAsync(cerrado, "tarjeta", 80.25m);
        await MovimientoAsync(e, m.Cajero, cerrado, "entrada", 30m, motivo);
        var corte = await e.CorteAsync(m.Cajero, cerrado, 1, 330m, 80.25m);
        Assert.True(corte.Estado == HttpStatusCode.Created || corte.Estado == HttpStatusCode.OK, corte.Texto);

        // Turno abierto del mismo cajero: efectivo 50 + 40 - 10 + 20 = 100; vales 5; el reembolso de tarjeta resta y no cuenta como cobro.
        var abierto = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1, 50m);
        await MovimientoAsync(e, m.Cajero, abierto, "entrada", 40m, motivo);
        await MovimientoAsync(e, m.Cajero, abierto, "salida", 10m, motivo);
        await e.PagoAsync(abierto, "efectivo", 20m);
        await e.PagoAsync(abierto, "vales", 5m);
        await e.PagoAsync(abierto, "tarjeta", -3m);

        // Turno de otra persona, abierto desde dos días antes y sin cobros.
        var deAyer = await m.TurnoAbiertoAsync(m.Otro, m.Caja2, 20m);
        await e.EjecutarAsync($"UPDATE pos_turno SET abierto_en = abierto_en - INTERVAL 2 DAY WHERE id = UUID_TO_BIN('{deAyer}')");

        // Pendientes capturados: dos del cajero y uno del otro.
        _ = await m.PendienteAsync(m.Cajero);
        _ = await m.PendienteAsync(m.Cajero);
        _ = await m.PendienteAsync(m.Otro);
        return new Turnos(m, cerrado, abierto, deAyer, motivo);
    }

    private static async Task MovimientoAsync(EscenarioDeSesion e, string token, string turno, string tipo, decimal importe, string motivo)
    {
        var r = await e.MovimientoAsync(token, turno, tipo, importe, motivo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    private static async Task<IReadOnlyDictionary<string, JsonElement>> ListaAsync(EscenarioDeSesion e, string token, string consulta = "")
    {
        var r = await e.ObtenerAsync("/api/v1/pos/turnos" + consulta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(t => t.GetProperty("id").GetString()!);
    }

    private static string Resumen(JsonElement t)
    {
        var resumen = t.GetProperty("resumen");
        var esperado = resumen.TryGetProperty("esperado", out var lista)
            ? string.Join(',', lista.EnumerateArray().Select(x => x.GetProperty("formaPagoId").GetString() + "=" + x.GetProperty("importe").GetDecimal().ToString("0.00", CultureInfo.InvariantCulture)))
            : "oculto";
        return string.Join(
            '|', t.GetProperty("caja").GetProperty("clave").GetString(), t.GetProperty("cajero").GetProperty("nombre").GetString(), t.GetProperty("estado").GetString(),
            t.GetProperty("deDiaAnterior").GetBoolean(), resumen.GetProperty("cobros").GetInt32(), resumen.GetProperty("pendientesCapturados").GetInt32(), esperado);
    }

    /// <summary>Cada renglón de la lista es, byte por byte, lo que responde la consulta de ese turno a la misma persona.</summary>
    private static async Task IgualQueLaConsultaAsync(EscenarioDeSesion e, string token, IReadOnlyDictionary<string, JsonElement> lista)
    {
        foreach (var (id, renglon) in lista)
        {
            var uno = await e.ObtenerAsync("/api/v1/pos/turnos/" + id, token);
            Assert.True(uno.Estado == HttpStatusCode.OK, uno.Texto);
            Assert.Equal(uno.Cuerpo.GetRawText(), renglon.GetRawText());
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_POS_007_la_lista_de_turnos_da_lo_mismo_y_oculta_lo_mismo_a_cada_quien()
    {
        var t = await EscenarioAsync();
        var (m, e) = (t.M, t.M.E);
        using var marco = m;
        const string Cerrado = "C1|Persona cajeropos|cerrado|False|2|2|efectivo=330.00,tarjeta=80.25";
        const string Abierto = "C1|Persona cajeropos|abierto|False|2|2|";
        const string DeAyer = "C2|Persona otropos|abierto|True|0|1|";

        var deSupervisor = await ListaAsync(e, m.Supervisor);
        Assert.Equal(3, deSupervisor.Count);
        Assert.Equal(Cerrado, Resumen(deSupervisor[t.Cerrado]));
        Assert.Equal(Abierto + "efectivo=100.00,tarjeta=-3.00,vales=5.00", Resumen(deSupervisor[t.Abierto]));
        Assert.Equal(DeAyer + "efectivo=20.00", Resumen(deSupervisor[t.DeAyer]));
        await IgualQueLaConsultaAsync(e, m.Supervisor, deSupervisor);

        // El cajero ve solo los suyos, aunque pida los de otro; el esperado del abierto no sale.
        var deCajero = await ListaAsync(e, m.Cajero);
        Assert.Equal(new[] { t.Cerrado, t.Abierto }.Order(), deCajero.Keys.Order());
        Assert.Equal(Cerrado, Resumen(deCajero[t.Cerrado]));
        Assert.Equal(Abierto + "oculto", Resumen(deCajero[t.Abierto]));
        await IgualQueLaConsultaAsync(e, m.Cajero, deCajero);

        var deOtro = await ListaAsync(e, m.Otro);
        Assert.Equal([t.DeAyer], deOtro.Keys);
        Assert.Equal(DeAyer + "oculto", Resumen(deOtro[t.DeAyer]));
        await IgualQueLaConsultaAsync(e, m.Otro, deOtro);

        // Sin renglones no falla.
        Assert.Empty(await ListaAsync(e, m.Supervisor, "?estado=cerrado&cajaId=" + m.Caja2));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_los_pendientes_de_la_misma_persona_en_otra_sucursal_o_empresa_no_se_cuentan()
    {
        var t = await EscenarioAsync();
        var (m, e) = (t.M, t.M.E);
        using var marco = m;
        var antes = await ListaAsync(e, m.Supervisor);
        var cajeroId = antes[t.Abierto].GetProperty("cajero").GetProperty("id").GetString();

        // La tercera combinación (otra empresa con la sucursal de la sesión) no ocurre en datos sanos: aísla el filtro de empresa, que si no queda tapado por el de sucursal.
        var ajenos = new[]
        {
            (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId),
            (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId),
            (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId),
        };
        foreach (var (numero, (empresa, sucursal)) in ajenos.Index())
        {
            await e.EjecutarAsync(
                "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, "
                + "saldo_por_pagar, fecha_local, huella, creado_en) VALUES "
                + $"(UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), 'XXV-', {numero + 1}, 'XXV-00000{numero + 1}', UUID_TO_BIN(UUID()), 'Cliente ajeno', "
                + $"UUID_TO_BIN('{cajeroId}'), 'USD', 1, 100, 0, 0, 100, 100, '2026-11-30', REPEAT('a', 64), UTC_TIMESTAMP(3))");
        }

        Assert.Equal(3, await e.ContarAsync("ven_documento", "folio_serie = 'XXV-' AND estado = 'confirmado' AND a_credito = 0 AND saldo_por_pagar > 0"));
        var despues = await ListaAsync(e, m.Supervisor);
        Assert.Equal(2, despues[t.Abierto].GetProperty("resumen").GetProperty("pendientesCapturados").GetInt32());
        Assert.Equal(2, despues[t.Cerrado].GetProperty("resumen").GetProperty("pendientesCapturados").GetInt32());
        Assert.Equal(1, despues[t.DeAyer].GetProperty("resumen").GetProperty("pendientesCapturados").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT376_el_dia_anterior_de_la_lista_se_decide_en_la_zona_de_la_empresa_y_no_en_UTC()
    {
        var t = await EscenarioAsync();
        var (m, e) = (t.M, t.M.E);
        using var marco = m;

        // El reloj marca el 30 a las 12:00 UTC (06:00 en la zona, UTC-6). Los dos turnos se abren el 30 en UTC; a las 05:59 en la zona todavía era el 29.
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'America/Mexico_City' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        await e.EjecutarAsync($"UPDATE pos_turno SET abierto_en = '2026-11-30 05:59:00' WHERE id = UUID_TO_BIN('{t.Abierto}')");
        await e.EjecutarAsync($"UPDATE pos_turno SET abierto_en = '2026-11-30 06:01:00' WHERE id = UUID_TO_BIN('{t.DeAyer}')");

        var lista = await ListaAsync(e, m.Supervisor);

        Assert.True(lista[t.Abierto].GetProperty("deDiaAnterior").GetBoolean());
        Assert.False(lista[t.DeAyer].GetProperty("deDiaAnterior").GetBoolean());
    }

    /// <summary>Las órdenes que el controlador de MySQL ejecuta contra la base de esta prueba (la de nadie más) mientras corre la acción.</summary>
    private static async Task<int> ConsultasAsync(EscenarioDeSesion e, Func<Task> accion)
    {
        var baseDeDatos = new MySqlConnectionStringBuilder(e.Cadena).Database;
        var vistas = new ConcurrentQueue<string>();
        using var oyente = new ActivityListener
        {
            ShouldListenTo = origen => origen.Name == "MySqlConnector",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a =>
            {
                // El envío al central (IT-411) corre en segundo plano contra la misma base: su lectura de syn_enlace y su candado (GET_LOCK/RELEASE_LOCK) caen a veces
                // dentro de la medición (+3 en la CI) y no son de la petición. Se excluyen por su texto; las consultas de la petición (incluida syn_dispositivo) se cuentan.
                var texto = a.GetTagItem("db.statement") as string ?? string.Empty;
                var deSegundoPlano = texto.Contains("syn_enlace", StringComparison.Ordinal) || texto.Contains("_LOCK(", StringComparison.Ordinal);
                if (!deSegundoPlano && a.OperationName == "Execute" && a.TagObjects.Any(x => string.Equals(x.Value as string, baseDeDatos, StringComparison.Ordinal)))
                {
                    vistas.Enqueue(a.OperationName);
                }
            },
        };
        ActivitySource.AddActivityListener(oyente);
        await accion();
        return vistas.Count;
    }

    [Fact(Timeout = 240_000)]
    public async Task IT376_el_numero_de_consultas_de_la_lista_no_crece_con_los_renglones()
    {
        var t = await EscenarioAsync();
        var (m, e) = (t.M, t.M.E);
        using var marco = m;

        async Task<(int Supervisor, int Cajero)> MedirAsync(int renglones, int propios)
        {
            var supervisor = await ConsultasAsync(e, async () => Assert.Equal(renglones, (await ListaAsync(e, m.Supervisor)).Count));
            var cajero = await ConsultasAsync(e, async () => Assert.Equal(propios, (await ListaAsync(e, m.Cajero)).Count));
            salida.WriteLine($"{renglones} renglones: supervisor {supervisor} órdenes; cajero ({propios} renglones) {cajero} órdenes.");
            return (supervisor, cajero);
        }

        var pocos = await MedirAsync(3, 2);
        Assert.True(pocos.Supervisor > 0 && pocos.Cajero > 0, "No se contó ninguna orden.");

        // Cuatro turnos cerrados más y, del supervisor, otro abierto en una caja nueva: otra persona y otra caja.
        var turno = t.Abierto;
        var efectivo = 100m;
        for (var i = 0; i < 4; i++)
        {
            await e.EjecutarAsync($"DELETE FROM pos_pago WHERE turno_id = UUID_TO_BIN('{turno}') AND forma_pago_id <> 'efectivo'");
            var corte = await e.CorteAsync(m.Cajero, turno, 1, efectivo, 0m);
            Assert.True(corte.Estado == HttpStatusCode.Created || corte.Estado == HttpStatusCode.OK, corte.Texto);
            turno = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1, 10m);
            efectivo = 10m;
        }

        _ = await m.TurnoAbiertoAsync(m.Supervisor, await e.CajaAsync(m.Admin, "C3"), 1m);

        var muchos = await MedirAsync(8, 6);
        Assert.Equal(pocos, muchos);
    }
}

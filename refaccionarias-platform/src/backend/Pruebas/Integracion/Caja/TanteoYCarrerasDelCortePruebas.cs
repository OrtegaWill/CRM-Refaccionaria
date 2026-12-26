using System.Net;
using System.Text.Json;
using Plataforma.Caja.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// DEC-157 (el corte a ciegas no se puede tantear) y carreras del corte con traslape real contra un cobro y un abono en curso (SPEC-POS-001 §5.1; IT-045, correcciones 1 y 2).
/// Datos ficticios; los literales son propios (L4).
/// </summary>
public sealed class TanteoYCarrerasDelCortePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Admin, string Cajero, string Supervisor, string Caja);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var cajero = await e.ConPermisosAsync("cajero", EscenarioCaja.PermisosDeCajero);
        var supervisor = await e.ConPermisosAsync("supervisor", EscenarioCaja.PermisosDeSupervisor);
        return new Marco(e, admin, cajero, supervisor, await e.CajaAsync(admin));
    }

    private static Task<RespuestaHttp> CortarAsync(EscenarioDeSesion e, string token, string turno, decimal efectivo, Guid? autorizacion = null, string? clave = null) =>
        e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/pos/turnos/{turno}/corte", token,
            new { corteId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = efectivo } }, version = 1, autorizacionId = autorizacion }, clave ?? "corte-" + Guid.NewGuid());

    private static string Forma(RespuestaHttp r) =>
        string.Join(",", r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)) + "|" + r.Cuerpo.GetProperty("accion").GetString() + "|" + r.Cuerpo.GetProperty("reservada").GetBoolean();

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC157_una_busqueda_de_declaraciones_nunca_obtiene_un_201_ni_una_respuesta_distinta_aunque_una_cuadre()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);

        // Los arqueos son a ciegas: ni el esperado ni la diferencia, cuadren o no.
        var arqueos = new List<RespuestaHttp>();
        foreach (var importe in new[] { 0m, 100m, 500m })
        {
            arqueos.Add(await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/arqueo", m.Cajero, new { arqueoId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe } } }));
        }

        Assert.All(arqueos, a =>
        {
            Assert.Equal(HttpStatusCode.Created, a.Estado);
            Assert.False(a.Cuerpo.TryGetProperty("esperado", out var x) && x.ValueKind == JsonValueKind.Array);
            Assert.False(a.Cuerpo.TryGetProperty("diferencia", out var y) && y.ValueKind == JsonValueKind.Array);
        });

        // Búsqueda binaria por el cajero: 100 es lo esperado y cuadra. Cada intento con otro corteId y otra clave de idempotencia; ninguno es 201 y todos responden igual.
        var respuestas = new List<(decimal Importe, RespuestaHttp R)>();
        foreach (var importe in new[] { 500m, 250m, 125m, 62.5m, 93.75m, 109.38m, 100m, 100m, 99.99m, 100.01m, 0m, 100m })
        {
            respuestas.Add((importe, await CortarAsync(e, m.Cajero, turno, importe)));
        }

        Assert.All(respuestas, x => Assert.Equal(HttpStatusCode.PreconditionRequired, x.R.Estado));
        Assert.Single(respuestas.Select(x => Forma(x.R)).Distinct());
        Assert.Equal(0, await e.ContarAsync("pos_corte", "tipo = 'corte'"));
        Assert.Equal("abierto", (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Cajero)).Propiedad("estado"));
        // El rastro sobrevivió a cada 428.
        Assert.Equal(respuestas.Count, await e.ContarAsync("pos_corte_intento"));

        // Quien autoriza ve que esa declaración cuadra y la aprueba; solo sirve para ella.
        var cuadra = respuestas.First(x => x.Importe == 100m).R;
        var solicitud = cuadra.Propiedad("solicitudId")!;
        Assert.Equal(0m, (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", m.Supervisor)).Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Supervisor, new { motivo = "Se recontó" })).Estado);
        Assert.Equal("core.autorizacion.no_valida", (await CortarAsync(e, m.Cajero, turno, 99m, Guid.Parse(solicitud))).Codigo);
        var cierre = await CortarAsync(e, m.Cajero, turno, 100m, Guid.Parse(solicitud));
        Assert.Equal(HttpStatusCode.Created, cierre.Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC157_repetir_la_misma_declaracion_ya_autorizada_no_cambia_aunque_se_haya_probado_otra()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        var primera = await CortarAsync(e, m.Cajero, turno, 40m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, primera.Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{primera.Propiedad("solicitudId")}/aprobar", m.Supervisor, new { motivo = "Faltante aceptado" })).Estado);

        // Otra distinta que cuadra pide su propia autorización; la primera sigue sirviendo.
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await CortarAsync(e, m.Cajero, turno, 100m)).Estado);
        var cierre = await CortarAsync(e, m.Cajero, turno, 40m, Guid.Parse(primera.Propiedad("solicitudId")!));
        Assert.Equal(HttpStatusCode.Created, cierre.Estado);
        Assert.Equal(-60m, cierre.Cuerpo.GetProperty("corte").GetProperty("diferenciaTotal").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC157_declaraciones_simultaneas_tras_una_con_diferencia_ninguna_obtiene_201_y_quien_puede_autorizar_no_queda_afectado()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await CortarAsync(e, m.Cajero, turno, 10m)).Estado);

        var juntas = await Task.WhenAll(new[] { 100m, 20m, 100m, 30m, 100m, 40m }.Select(i => CortarAsync(e, m.Cajero, turno, i)));
        Assert.All(juntas, r => Assert.Equal(HttpStatusCode.PreconditionRequired, r.Estado));
        Assert.Single(juntas.Select(Forma).Distinct());
        Assert.Equal(7, await e.ContarAsync("pos_corte_intento"));

        // Desde cero y a la vez: solo una declaración que cuadra y gane el turno puede cerrar, y ninguna con diferencia.
        var otro = await e.TurnoAsync(m.Admin, await e.CajaAsync(m.Admin, "C2"), 100m);
        var desdeCero = await Task.WhenAll(new[] { 50m, 60m, 100m, 70m, 80m, 90m }.Select(i => CortarAsync(e, m.Admin, otro, i)));
        var cerro = desdeCero.Count(r => r.Estado == HttpStatusCode.Created);
        Assert.True(cerro <= 1);

        // Si cerró la que cuadra, las demás ya encuentran otra versión del turno (o son víctimas de un interbloqueo: 409 reintentable); si no, todas piden autorización.
        Assert.All(desdeCero.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.True(cerro == 1 ? (r.Codigo == "core.version_obsoleta" || (r.Estado == HttpStatusCode.Conflict && r.Codigo == "core.operacion.reintentable")) : r.Estado == HttpStatusCode.PreconditionRequired, r.Texto));
    }

    private static async Task EsperarBloqueosAsync(EscenarioDeSesion e, int cuantos, params Task<RespuestaHttp>?[] vigiladas)
    {
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < limite)
        {
            if (await e.ConsultarEscalarAsync<long>(
                "SELECT (SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id WHERE t.trx_state = 'LOCK WAIT' AND p.db = DATABASE())"
                + " + (SELECT COUNT(*) FROM information_schema.processlist WHERE db = DATABASE() AND command = 'Query' AND time >= 1 AND info LIKE '%pos_turno%FOR UPDATE%')") >= cuantos)
            {
                return;
            }

            await Task.Delay(50);
        }

        var diagnostico = await e.ConsultarEscalarAsync<string>(
            "SELECT COALESCE(GROUP_CONCAT(CONCAT(t.trx_state, ':', COALESCE(LEFT(t.trx_query, 90), '-')) SEPARATOR ' ## '), 'ninguna') FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id WHERE p.db = DATABASE()");
        Assert.Fail("No se alcanzó el traslape esperado: nadie quedó esperando un bloqueo. " + diagnostico + " " + string.Join(" | ", vigiladas.Select(v => v is { IsCompleted: true } ? v.Result.Estado + " " + v.Result.Texto : "en curso")));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_cobro_en_curso_y_corte_traslapados_el_efectivo_esperado_cuadra_al_centavo_gane_quien_gane()
    {
        var fallas = new Fallas();
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var e = m.E;
        var turno = await m.TurnoAbiertoAsync(m.Supervisor, m.Caja1, 100m);
        Task<RespuestaHttp>? corte = null;
        var traslape = "nunca corrió el gancho";

        // El cobro tiene el turno tomado (FOR SHARE) cuando llega el corte: el corte espera de verdad y entra después, con el cobro completo.
        fallas.AntesDeLasSalidas = async () =>
        {
            corte = e.PublicarAsync(
                $"/api/v1/pos/turnos/{turno}/corte", m.Admin,
                new { corteId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 200m } }, version = 1, motivo = "Cierre del día" });
            try
            {
                await EsperarBloqueosAsync(e, 1, corte);
                traslape = "ok";
            }
            catch (Xunit.Sdk.XunitException ex)
            {
                traslape = ex.Message;
            }
        };
        var venta = await m.VenderAsync(m.Supervisor, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)]);
        fallas.AntesDeLasSalidas = null;
        var cierre = await corte!;

        Assert.Equal("ok", traslape);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.True(cierre.Estado == HttpStatusCode.Created, cierre.Texto);
        Assert.Equal(200m, cierre.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));
        Assert.Equal(0m, cierre.Cuerpo.GetProperty("corte").GetProperty("diferenciaTotal").GetDecimal());
        Assert.Equal(100m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe - cambio) FROM pos_pago"));
    }

    private sealed record ContextoDeAbono(MarcoDeCobro M, string Fin, string Abonador, string Cliente, string Turno);

    private async Task<ContextoDeAbono> PrepararAbonoAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        await e.SerieDeAbonosAsync(fin);
        var abonador = await e.ConPermisosAsync("abonador", [.. EscenarioCaja.PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar, PermisosDeFinanzas.AbonoRegistrar]);
        var cliente = await e.ClienteAsync(fin, "Flotilla Ficticia del Sur");
        await e.LineaOkAsync(fin, cliente, 1000m, 30);
        var turno = await m.TurnoAbiertoAsync(abonador, m.Caja1, 100m);
        var venta = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/ventas", abonador,
            new { documentoId = EscenarioVentas.NuevoId(), clienteId = cliente, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = m.Producto, cantidad = 5m } }, totalEsperado = 500m, aCredito = true },
            "cred-" + Guid.NewGuid());
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        return new ContextoDeAbono(m, fin, abonador, cliente, turno);
    }

    private static Task<RespuestaHttp> AbonarAsync(ContextoDeAbono c, decimal importe) =>
        c.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", c.Abonador,
            new { documentoTipo = "fin.abono", documentoId = Guid.CreateVersion7(), pagos = new[] { MarcoDeCobro.Pago("efectivo", importe) }, abono = new { terceroId = c.Cliente } }, "ab-" + Guid.NewGuid());

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_abonos_y_corte_a_la_vez_el_efectivo_esperado_cuadra_al_centavo_con_los_abonos_que_entraron()
    {
        var c = await PrepararAbonoAsync();
        using var m = c.M;
        var e = m.E;

        // Seis abonos de 50 y el corte salen juntos: el corte espera al turno que tienen los abonos en vuelo; cada abono entra completo en el corte o no entra.
        var abonos = Enumerable.Range(0, 6).Select(_ => AbonarAsync(c, 50m)).ToList();
        var corte = e.CorteAsync(c.Abonador, c.Turno, 1, 100m);
        var resultados = await Task.WhenAll(abonos);
        var k = await corte;

        Assert.True(k.Estado == HttpStatusCode.Created, k.Texto);
        var entraron = resultados.Count(r => r.Estado == HttpStatusCode.Created);
        Assert.All(resultados.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal("BR-POS-001", r.Codigo));
        Assert.Equal(100m + (50m * entraron), k.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));
        Assert.Equal(entraron, await e.ContarAsync("pos_pago", "pagado_tipo = 'fin.abono'"));
        Assert.Equal(entraron, await e.ContarAsync("pos_abono_cobrado"));
        Assert.Equal(500m - (50m * entraron), (await e.ObtenerAsync($"/api/v1/fin/creditos/{c.Cliente}", c.Fin)).Cuerpo.GetProperty("saldo").GetDecimal());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_abono_con_el_turno_ya_cortado_no_deja_pago_ni_abono_y_lo_esperado_no_cambia()
    {
        var c = await PrepararAbonoAsync();
        using var m = c.M;
        var e = m.E;
        var corte = await e.CorteAsync(c.Abonador, c.Turno, 1, 100m);
        Assert.Equal(HttpStatusCode.Created, corte.Estado);

        var abono = await AbonarAsync(c, 200m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-POS-001"), (abono.Estado, abono.Codigo));
        Assert.Equal(0, await e.ContarAsync("pos_pago"));
        Assert.Equal(0, await e.ContarAsync("pos_abono_cobrado"));
        Assert.Equal(500m, (await e.ObtenerAsync($"/api/v1/fin/creditos/{c.Cliente}", c.Fin)).Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(100m, corte.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));
    }
}

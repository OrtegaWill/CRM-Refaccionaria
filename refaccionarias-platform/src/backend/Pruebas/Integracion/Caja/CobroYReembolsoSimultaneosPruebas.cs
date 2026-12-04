using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-145 (auditoría de dinero del 2026-12-04, H1; SPEC-POS-001 §5.1, SPEC-SYN-002 §13.1): el cobro de un documento pendiente y la cancelación con reembolso del mismo documento, a la vez y
/// en cajas distintas, toman los bloqueos en el mismo orden (documento antes que pagos) y no se interbloquean. Datos ficticios; rutas y códigos con literales propios (L4).
/// </summary>
public sealed class CobroYReembolsoSimultaneosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task AC_POS_H1_un_cobro_y_una_cancelacion_con_reembolso_del_mismo_documento_a_la_vez_no_se_interbloquean_y_el_cobro_que_llego_primero_gana()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var atiende = await e.ConPermisosAsync("atiende", [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(["ven.venta.cancelar"]).Distinct()]);
        var gerente = await e.ConPermisosAsync("gerente", "ven.cancelacion.autorizar");
        var motivo = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'H1', 'Motivo H1', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        _ = await m.TurnoAbiertoAsync(atiende, m.Caja2, 100m);

        // Documento pendiente de 200 con un primer pago de 100 en la caja 1: le queda saldo y tiene algo que reembolsar.
        var doc = await m.PendienteAsync(m.Cajero, 2m);
        var primero = await m.CobrarAsync(m.Cajero, doc, [MarcoDeCobro.Pago("efectivo", 100m)]);
        Assert.True(primero.Estado == HttpStatusCode.Created, primero.Texto);
        var p1 = primero.Cuerpo.GetProperty("pagos")[0].GetProperty("pagoId").GetString()!;
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')");
        object Cancelacion(string[]? autorizaciones) => new
        {
            tipo = "cancelacion",
            operacionId = EscenarioVentas.NuevoId(),
            documentoId = doc,
            motivoId = motivo,
            observaciones = "Prueba H1",
            version,
            reembolsos = new[] { new { pagoId = Guid.CreateVersion7(), compensaAPagoId = p1, formaPagoId = "efectivo", importe = 100m, referencia = (string?)null } },
            autorizacionIds = autorizaciones,
        };
        var pedida = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", atiende, Cancelacion(null), null);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", gerente, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);

        // El cobro se detiene 4 s justo al insertar su pago (un disparador). Con el orden de la auditoría (pago antes que documento) la cancelación tomaría el documento y esperaría
        // ese renglón, mientras el cobro esperaría el documento: bloqueo mutuo (1213). Con documento antes que pagos, la cancelación solo espera a que el cobro confirme.
        await e.EjecutarAsync("CREATE TRIGGER prueba_h1_pausa AFTER INSERT ON pos_pago FOR EACH ROW BEGIN IF NEW.importe > 0 THEN DO SLEEP(4); END IF; END");
        var cobro = m.CobrarAsync(m.Cajero, doc, [MarcoDeCobro.Pago("efectivo", 100m)]);
        var limite = DateTime.UtcNow.AddSeconds(30);
        // ID <> CONNECTION_ID(): esta misma consulta contiene el texto buscado y, sin excluirse, se encontraría a sí misma y soltaría la cancelación antes de la pausa.
        while (await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE DB = DATABASE() AND ID <> CONNECTION_ID() AND (INFO LIKE '%INSERT INTO pos_pago%' OR INFO LIKE '%SLEEP(4)%')") == 0)
        {
            Assert.False(cobro.IsCompleted, cobro.IsCompleted ? "El cobro terminó sin detenerse: " + (await cobro).Texto : string.Empty);
            Assert.True(DateTime.UtcNow < limite, "El cobro no llegó a insertar su pago.");
            await Task.Delay(50);
        }

        var cancelacion = e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", atiende, Cancelacion([solicitud]), "h1-cancelar");
        var resultados = await Task.WhenAll(cobro, cancelacion).WaitAsync(TimeSpan.FromSeconds(90));
        await e.EjecutarAsync("DROP TRIGGER prueba_h1_pausa");

        // Ganó el cobro, que tomó el documento primero; la cancelación se rechaza limpia (sin 5xx ni «reintentable») y no devuelve dinero.
        Assert.True(resultados[0].Estado == HttpStatusCode.Created, resultados[0].Texto);
        Assert.True(resultados[1].Estado != HttpStatusCode.Created && (int)resultados[1].Estado < 500, resultados[1].Texto);
        Assert.NotEqual("core.operacion.reintentable", resultados[1].Codigo);
        Assert.Equal(0, await e.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal(200m, await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(importe - cambio), 0) FROM pos_pago"));
        Assert.Equal(("confirmado", 0m), (await e.ConsultarEscalarAsync<string>($"SELECT estado FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')"),
            await e.ConsultarEscalarAsync<decimal>($"SELECT saldo_por_pagar FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')")));
    }
}

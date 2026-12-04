using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>SPEC-FIS-001 §6.1, contrato C2 (<c>IPagosRecibidosDeDocumento</c>, publicado por VEN e implementado por POS), llamado sin sesión. Datos ficticios (L4).</summary>
public sealed class PagosRecibidosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;
    private static readonly Guid Sucursal = EscenarioDeSesion.SucursalId;

    private static Task<IReadOnlyList<PagoRecibidoDeDocumento>> PagosAsync(MarcoDeCobro m, Guid empresa, Guid sucursal, params string[] documentos) =>
        m.E.EnOperacionAsync(s => s.GetRequiredService<IPagosRecibidosDeDocumento>().PorDocumentosAsync(empresa, sucursal, [.. documentos.Select(Guid.Parse)], CancellationToken.None));

    [Fact(Timeout = 240_000)]
    public async Task C2_cada_pago_recibido_sale_con_su_forma_neto_de_cambio_solo_de_ventas_de_la_empresa_y_sucursal_pedidas()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var mixta = EscenarioVentas.NuevoId();
        // 40.25 con tarjeta y 70 en efectivo sobre 100: el cambio es 10.25.
        var r = await m.VenderAsync(m.Cajero, mixta, 100m, [MarcoDeCobro.Pago("tarjeta", 40.25m, "APR-001"), MarcoDeCobro.Pago("efectivo", 70m)]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var otra = EscenarioVentas.NuevoId();
        var r2 = await m.VenderAsync(m.Cajero, otra, 100m, [MarcoDeCobro.Pago("vales", 100m)]);
        Assert.True(r2.Estado == HttpStatusCode.Created, r2.Texto);
        var sinPagos = await m.PendienteAsync(m.Cajero);
        var noPedida = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await m.VenderAsync(m.Cajero, noPedida, 100m, [MarcoDeCobro.Pago("efectivo", 100m)])).Estado);

        // Un reembolso (renglón negativo) y un pago de otro tipo de documento con el mismo identificador: ninguno es un pago recibido de la venta.
        const string Copia = "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, estado, pagado_tipo, pagado_id, compensa_a_id, creado_en) "
            + "SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, turno_id, forma_pago_id, ";
        await m.E.EjecutarAsync(Copia + $"-5.55, 0, estado, pagado_tipo, pagado_id, id, creado_en FROM pos_pago WHERE pagado_id = UUID_TO_BIN('{otra}')");
        await m.E.EjecutarAsync(Copia + $"7.77, 0, estado, 'fin.abono', pagado_id, NULL, creado_en FROM pos_pago WHERE pagado_id = UUID_TO_BIN('{otra}') AND importe > 0");

        var pagos = await PagosAsync(m, Empresa, Sucursal, mixta, otra, sinPagos);

        Assert.Equal(
            new[] { (mixta, "efectivo", 59.75m), (mixta, "tarjeta", 40.25m), (otra, "vales", 100m) }.Order(),
            pagos.Select(p => (p.DocumentoId.ToString(), p.FormaPagoId, p.ImporteNeto)).Order());
        Assert.Empty(await PagosAsync(m, Empresa, Sucursal));
        Assert.Empty(await PagosAsync(m, EscenarioDeSesion.OtraEmpresaId, Sucursal, mixta, otra));
        Assert.Empty(await PagosAsync(m, Empresa, EscenarioDeSesion.OtraSucursalId, mixta, otra));
    }
}

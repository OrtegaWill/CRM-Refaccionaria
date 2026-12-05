using System.Globalization;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-322: criterios de aceptación de E1 con el escenario y las cifras literales de <c>criterios-aceptacion.md</c> (AC-CORE-02, AC-CORE-03 y AC-VEN-08).
/// Datos ficticios; rutas, códigos y estados van escritos aquí con literales propios (L4).
/// </summary>
public sealed class CriteriosLiteralesE1Pruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task AC_CORE_02_una_venta_que_indica_otra_sucursal_se_registra_en_la_de_la_sesion_o_se_rechaza_y_nunca_en_la_otra()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var centro = EscenarioDeSesion.SucursalId;
        var norte = EscenarioDeSesion.OtraSucursalId;
        await e.EjecutarAsync($"UPDATE core_sucursal SET nombre = 'Centro' WHERE id = UUID_TO_BIN('{centro}')");
        await e.EjecutarAsync($"UPDATE core_sucursal SET nombre = 'Norte' WHERE id = UUID_TO_BIN('{norte}')");

        // Dado un cajero con sesión en la sucursal "Centro".
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        Assert.Equal(0, await e.ContarAsync("core_sesion", $"estado = 'activa' AND sucursal_id = UUID_TO_BIN('{norte}')"));

        // Cuando envía una venta indicando en los datos la sucursal "Norte".
        var documentoId = EscenarioVentas.NuevoId();
        var cuerpo = new
        {
            documentoId,
            sucursalId = norte,
            lineas = new[] { new { lineaId = documentoId, conceptoId = m.Producto, cantidad = 1m, sucursalId = norte } },
            totalEsperado = 100m,
            aCredito = false,
            pagos = new[] { MarcoDeCobro.Pago("efectivo", 100m) },
        };
        var r = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero, cuerpo, null);

        // Entonces la venta se registra en "Centro" o se rechaza.
        var registrada = r.Estado == HttpStatusCode.Created;
        Assert.True(registrada || r.Numero is >= 400 and < 500, r.Texto);
        var esperadas = registrada ? 1 : 0;
        Assert.Equal(esperadas, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documentoId}') AND sucursal_id = UUID_TO_BIN('{centro}')"));
        Assert.Equal(esperadas, await e.ContarAsync("pos_pago", $"pagado_id = UUID_TO_BIN('{documentoId}') AND sucursal_id = UUID_TO_BIN('{centro}')"));
        Assert.Equal(esperadas, await e.ContarAsync("inv_movimiento", $"origen_id = UUID_TO_BIN('{documentoId}') AND sucursal_id = UUID_TO_BIN('{centro}')"));

        // Y nunca se registra en "Norte".
        foreach (var tabla in new[] { "ven_documento", "pos_pago", "inv_movimiento" })
        {
            Assert.Equal(0, await e.ContarAsync(tabla, $"sucursal_id = UUID_TO_BIN('{norte}')"));
        }

        // Control: sin indicar otra sucursal la venta sí procede; un rechazo de arriba no puede deberse a que la tienda no pudiera vender.
        if (!registrada)
        {
            var normal = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)]);
            Assert.True(normal.Estado == HttpStatusCode.Created, normal.Texto);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_CORE_03_supervisor_con_limite_15_autoriza_10_y_la_linea_guarda_solicitante_autorizador_motivo_y_hora()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "LIT-CORE-03", 100m, existencia: 5m);

        // Dado un vendedor con límite de descuento manual de 5 % y un supervisor con permiso de autorizar descuentos hasta 15 %.
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", EscenarioVentas.PermisosDeVender, new Dictionary<string, decimal> { ["ven.descuento.manual"] = 5m });
        _ = await e.UsuarioConLimitesAsync("supervisor15", ["ven.descuento.autorizar"], new Dictionary<string, decimal> { ["ven.descuento.autorizar"] = 15m });
        var idVendedor = await IdDeAsync(e, "vendedor");
        var idSupervisor = await IdDeAsync(e, "supervisor15");

        // Cuando el vendedor aplica 10 % a una línea.
        var documentoId = EscenarioVentas.NuevoId();
        LineaDePrueba[] lineas = [new(producto, 1m, DescuentoManual: 10m)];
        var pedidaEn = e.Reloj.Ahora;
        var pedida = await e.VenderAsync(vendedor, documentoId, lineas, 90m);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        Assert.Equal(("ven.descuento.autorizar", 10m, 5m), (pedida.Propiedad("accion"), pedida.Cuerpo.GetProperty("valorSolicitado").GetDecimal(), pedida.Cuerpo.GetProperty("limiteUsuario").GetDecimal()));
        var solicitud = pedida.Propiedad("solicitudId")!;

        // Y el supervisor lo autoriza con sus credenciales, en la terminal del vendedor.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        var autorizadaEn = e.Reloj.Ahora;
        const string Motivo = "Cliente frecuente de prueba";
        var aprobada = await e.PublicarAsync(
            $"/api/v1/core/autorizaciones/{solicitud}/aprobar", vendedor, new { motivo = Motivo, credenciales = new { nombreAcceso = "supervisor15", contrasena = EscenarioDeSesion.Contrasena } });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var confirmada = await e.VenderAsync(vendedor, documentoId, lineas, 90m, autorizacionId: solicitud);
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);

        // Entonces la línea queda con 10 %.
        var linea = Assert.Single((await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", vendedor)).Cuerpo.GetProperty("lineas").EnumerateArray());
        Assert.Equal(("manual", 10m), (linea.GetProperty("descuento").GetProperty("tipo").GetString(), linea.GetProperty("descuento").GetProperty("porcentaje").GetDecimal()));
        var amparo = Assert.Single(linea.GetProperty("autorizaciones").EnumerateArray());
        Assert.Equal((solicitud, "Persona supervisor15"), (amparo.GetProperty("autorizacionId").GetString(), amparo.GetProperty("autorizador").GetProperty("nombre").GetString()));

        // Y se registra solicitante, autorizador, motivo, fecha y hora (con la autorización ligada a esa línea).
        Assert.Equal(1, await e.ContarAsync(
            "ven_documento_linea_autorizacion",
            $"linea_id = UUID_TO_BIN('{lineas[0].Id}') AND autorizacion_id = UUID_TO_BIN('{solicitud}') AND autorizador_id = UUID_TO_BIN('{idSupervisor}')"));
        Assert.Equal(1, await e.ContarAsync(
            "core_autorizacion",
            $"id = UUID_TO_BIN('{solicitud}') AND solicitante_id = UUID_TO_BIN('{idVendedor}') AND autorizador_id = UUID_TO_BIN('{idSupervisor}') AND motivo = '{Motivo}' "
            + $"AND solicitada_en = '{Fecha(pedidaEn)}' AND resuelta_en = '{Fecha(autorizadaEn)}' AND autoautorizada = 0 AND estado = 'usada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_08_cancelar_dos_piezas_pagadas_en_efectivo_las_regresa_reembolsa_en_el_turno_actual_y_conserva_el_folio()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var atiende = await e.ConPermisosAsync("atiende", [.. MarcoDeCobro.PermisosDeCobrador, "ven.venta.cancelar"]);
        var supervisor = await e.ConPermisosAsync("supervisorcancela", "ven.cancelacion.autorizar");
        var motivoId = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            "INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{motivoId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'CAN', 'Motivo de prueba', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        var turnoDeLaVenta = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);

        // Dada una venta confirmada de 2 piezas pagada en efectivo.
        var documentoId = EscenarioVentas.NuevoId();
        var venta = await m.VenderAsync(m.Cajero, documentoId, 200m, [MarcoDeCobro.Pago("efectivo", 200m)], cantidad: 2m);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        var pago = Assert.Single(venta.Cuerpo.GetProperty("pagos").EnumerateArray()).GetProperty("pagoId").GetString()!;
        var version = venta.Cuerpo.GetProperty("version").GetInt32();
        var folio = (await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", m.Cajero)).Propiedad("folio");
        Assert.False(string.IsNullOrWhiteSpace(folio));
        Assert.Equal(48m, await e.ExistenciaAsync(m.Producto, m.T.Almacen));
        var turnoActual = await m.TurnoAbiertoAsync(atiende, m.Caja2, 500m);

        // Cuando el supervisor autoriza su cancelación con motivo.
        var operacionId = EscenarioVentas.NuevoId();
        var pagoDevuelto = Guid.CreateVersion7();
        object Cancelacion(string[]? autorizaciones) => new
        {
            tipo = "cancelacion",
            operacionId,
            documentoId,
            motivoId,
            observaciones = "Prueba",
            version,
            reembolsos = new[] { new { pagoId = pagoDevuelto, compensaAPagoId = pago, formaPagoId = "efectivo", importe = 200m } },
            autorizacionIds = autorizaciones,
        };

        var pedida = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", atiende, Cancelacion(null), null);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        Assert.Equal("ven.cancelacion.autorizar", pedida.Propiedad("accion"));
        var autorizacion = pedida.Propiedad("solicitudId")!;
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{autorizacion}/aprobar", supervisor, new { motivo = "Cancelación autorizada en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var r = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", atiende, Cancelacion([autorizacion]), null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(1, await e.ContarAsync(
            "core_autorizacion",
            $"id = UUID_TO_BIN('{autorizacion}') AND autorizador_id = UUID_TO_BIN('{await IdDeAsync(e, "supervisorcancela")}') AND motivo IS NOT NULL AND estado = 'usada'"));
        Assert.Equal(1, await e.ContarAsync("ven_cancelacion", $"documento_id = UUID_TO_BIN('{documentoId}') AND motivo_id = UUID_TO_BIN('{motivoId}') AND autorizacion_id = UUID_TO_BIN('{autorizacion}')"));

        // Entonces existe una entrada de 2 piezas que referencia la salida original.
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_cliente'"));
        Assert.Equal(1, await e.ContarAsync(
            "inv_movimiento entrada JOIN inv_movimiento salida ON salida.id = entrada.compensa_a_id",
            $"entrada.tipo = 'entrada_devolucion_cliente' AND entrada.sentido = 1 AND entrada.cantidad = 2 AND salida.tipo = 'salida_venta' AND salida.origen_id = UUID_TO_BIN('{documentoId}') "
            + "AND salida.cantidad = 2 AND salida.concepto_id = entrada.concepto_id AND salida.almacen_id = entrada.almacen_id"));
        Assert.Equal(50m, await e.ExistenciaAsync(m.Producto, m.T.Almacen));

        // Y existe la devolución del pago en el turno actual; el pago original y el turno de la venta no cambian.
        Assert.Equal(1, await e.ContarAsync(
            "pos_pago",
            $"importe = -200.00 AND forma_pago_id = 'efectivo' AND turno_id = UUID_TO_BIN('{turnoActual}') AND compensa_a_id = UUID_TO_BIN('{pago}') AND pagado_id = UUID_TO_BIN('{documentoId}')"));
        Assert.Equal(1, await e.ContarAsync("pos_pago", $"importe = 200.00 AND turno_id = UUID_TO_BIN('{turnoDeLaVenta}') AND pagado_id = UUID_TO_BIN('{documentoId}')"));
        Assert.Equal(2, await e.ContarAsync("pos_pago"));
        Assert.Equal(200m, await EfectivoEsperadoAsync(m, turnoDeLaVenta));
        Assert.Equal(300m, await EfectivoEsperadoAsync(m, turnoActual));

        // Y la venta conserva su folio con estado cancelada.
        var detalle = await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", m.Cajero);
        Assert.Equal((folio, "cancelado"), (detalle.Propiedad("folio"), detalle.Propiedad("estado")));
    }

    private static Task<string> IdDeAsync(EscenarioDeSesion e, string nombreAcceso) =>
        e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = '{nombreAcceso}'");

    private static string Fecha(DateTimeOffset momento) => momento.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private static async Task<decimal> EfectivoEsperadoAsync(MarcoDeCobro m, string turno) =>
        (await m.E.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo");
}

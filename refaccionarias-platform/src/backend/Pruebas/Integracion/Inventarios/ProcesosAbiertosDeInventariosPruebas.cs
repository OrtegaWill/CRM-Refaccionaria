using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-224, CM-1 (BR-CORE-008; arquitectura-modular §6): INV no se deshabilita con traspasos, conteos o reservas abiertos; IT-247 (DEC-212, N-08) suma ajustes
/// solicitados y negativos pendientes. Cada estado se prueba por separado, con literales propios (L4).
/// Datos ficticios.
/// </summary>
public sealed class ProcesosAbiertosDeInventariosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Task<IReadOnlyList<string>> AbiertosAsync(EscenarioDeSesion e, Guid? empresa = null) =>
        e.EnOperacionAsync(s => s.GetServices<IProcesosAbiertos>().Single(p => p.Modulo == "inv").DescribirAsync(empresa ?? EscenarioDeSesion.EmpresaId, CancellationToken.None));

    [Fact(Timeout = 240_000)]
    public async Task CM_1_BR_CORE_008_INV_declara_traspasos_conteos_y_reservas_abiertos_y_no_se_deshabilita_hasta_cerrarlos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var modulos = await e.UsuarioConLimiteAsync("modulos", [PermisosDeCore.ModuloHabilitar], null);
        await e.SerieAsync(admin, "inv.traspaso");
        await e.SerieAsync(admin, "inv.conteo");
        var origen = await e.AlmacenAsync(admin, "BODEGA");
        var destino = await e.AlmacenAsync(admin, "MOSTRADOR");
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "CM1-P");
        Assert.True((await e.EntradaAsync(admin, producto, origen, 10m, 8m)).EsCorrecto);
        Assert.Empty(await AbiertosAsync(e));

        // Traspaso: abierto en todo estado que no sea final.
        var traspaso = await e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = origen, almacenDestinoId = destino, lineas = new[] { new { conceptoId = producto, cantidad = 1 } } });
        Assert.True(traspaso.Estado == HttpStatusCode.Created, traspaso.Texto);
        foreach (var estado in new[] { "solicitado", "autorizado", "enviado", "recibido_parcial", "recibido" })
        {
            await e.EjecutarAsync($"UPDATE inv_traspaso SET estado = '{estado}'");
            Assert.Equal(["1 traspaso(s) de inventario sin cerrar."], await AbiertosAsync(e));
        }

        foreach (var estado in new[] { "rechazado", "cerrado" })
        {
            await e.EjecutarAsync($"UPDATE inv_traspaso SET estado = '{estado}'");
            Assert.Empty(await AbiertosAsync(e));
        }

        // Conteo: abierto, o cerrado en espera de autorización.
        var conteo = await e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = origen, tipo = "completo" });
        Assert.True(conteo.Estado == HttpStatusCode.Created, conteo.Texto);
        foreach (var estado in new[] { "abierto", "cerrado" })
        {
            await e.EjecutarAsync($"UPDATE inv_conteo SET estado = '{estado}'");
            Assert.Equal(["1 conteo(s) de inventario sin autorizar ni cancelar."], await AbiertosAsync(e));
        }

        foreach (var estado in new[] { "autorizado", "cancelado" })
        {
            await e.EjecutarAsync($"UPDATE inv_conteo SET estado = '{estado}'");
            Assert.Empty(await AbiertosAsync(e));
        }

        // Reserva: solo la activa.
        var reserva = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(
            new OrigenDocumento("prueba.linea", Guid.CreateVersion7(), Guid.CreateVersion7()), Guid.Parse(producto), Guid.Parse(origen), 2m, null, false, CancellationToken.None));
        Assert.True(reserva.EsCorrecto, reserva.Error?.Mensaje);
        Assert.Equal(["1 reserva(s) de inventario activa(s)."], await AbiertosAsync(e));

        // N-08 (DEC-212): un ajuste solicitado, venga de donde venga (también el de un traspaso cerrado con diferencia), está abierto hasta autorizarse o rechazarse.
        await e.EjecutarAsync("UPDATE inv_reserva SET estado = 'liberada'");
        var ajuste = await e.PublicarAsync("/api/v1/inv/ajustes", admin, new { clase = "ajuste", almacenId = origen, motivoId = await e.MotivoAsync(admin), lineas = new[] { new { conceptoId = producto, sentido = -1, cantidad = 1 } } });
        Assert.True(ajuste.Estado == HttpStatusCode.Created, ajuste.Texto);
        Assert.Equal(["1 ajuste(s) de inventario sin autorizar ni rechazar."], await AbiertosAsync(e));
        foreach (var estado in new[] { "autorizado", "rechazado" })
        {
            await e.EjecutarAsync($"UPDATE inv_ajuste SET estado = '{estado}'");
            Assert.Empty(await AbiertosAsync(e));
        }

        // N-08 (DEC-212): una existencia negativa pendiente de regularizar está abierta, aunque ya esté regularizada en parte.
        await e.EjecutarAsync(
            "INSERT INTO inv_negativo_pendiente (id, empresa_id, sucursal_id, concepto_id, almacen_id, cantidad, cantidad_regularizada, movimiento_id, estado, creado_en, version) "
            + "SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, concepto_id, almacen_id, 2, 1, id, 'pendiente', creado_en, 1 FROM inv_movimiento LIMIT 1");
        Assert.Equal(["1 existencia(s) negativa(s) pendiente(s) de regularizar."], await AbiertosAsync(e));
        await e.EjecutarAsync("UPDATE inv_negativo_pendiente SET cantidad_regularizada = cantidad, estado = 'regularizado'");
        Assert.Empty(await AbiertosAsync(e));

        // Aislamiento (BR-CORE-001): con las cinco consultas con algo abierto a la vez, otra empresa no ve ninguno.
        await e.EjecutarAsync("UPDATE inv_reserva SET estado = 'activa'");
        await e.EjecutarAsync("UPDATE inv_ajuste SET estado = 'solicitado'");
        await e.EjecutarAsync("UPDATE inv_negativo_pendiente SET cantidad_regularizada = 0, estado = 'pendiente'");
        await e.EjecutarAsync("UPDATE inv_traspaso SET estado = 'enviado'");
        await e.EjecutarAsync("UPDATE inv_conteo SET estado = 'abierto'");
        Assert.Equal(
            [
                "1 traspaso(s) de inventario sin cerrar.", "1 conteo(s) de inventario sin autorizar ni cancelar.", "1 reserva(s) de inventario activa(s).",
                "1 ajuste(s) de inventario sin autorizar ni rechazar.", "1 existencia(s) negativa(s) pendiente(s) de regularizar.",
            ],
            await AbiertosAsync(e));
        Assert.Empty(await AbiertosAsync(e, EscenarioDeSesion.OtraEmpresaId));
        await e.EjecutarAsync("UPDATE inv_traspaso SET estado = 'cerrado'");
        await e.EjecutarAsync("UPDATE inv_conteo SET estado = 'cancelado'");
        await e.EjecutarAsync("UPDATE inv_ajuste SET estado = 'rechazado'");
        await e.EjecutarAsync("UPDATE inv_negativo_pendiente SET cantidad_regularizada = cantidad, estado = 'regularizado'");

        // Por la ruta: 422 con el detalle y el módulo sigue habilitado; COM, que requiere INV, se apaga antes.
        var com = await e.PublicarAsync("/api/v1/core/modulos/com/deshabilitar", modulos);
        Assert.True(com.Estado == HttpStatusCode.OK, com.Texto);
        var rechazo = await e.PublicarAsync("/api/v1/core/modulos/inv/deshabilitar", modulos);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("core.modulo.procesos_abiertos", rechazo.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_modulo_habilitado", "modulo = 'inv' AND habilitado = 0"));

        await e.EjecutarAsync("UPDATE inv_reserva SET estado = 'liberada'");
        Assert.Empty(await AbiertosAsync(e));
        await e.EjecutarAsync("UPDATE inv_reserva SET estado = 'consumida'");
        var apagado = await e.PublicarAsync("/api/v1/core/modulos/inv/deshabilitar", modulos);
        Assert.True(apagado.Estado == HttpStatusCode.OK, apagado.Texto);
    }
}

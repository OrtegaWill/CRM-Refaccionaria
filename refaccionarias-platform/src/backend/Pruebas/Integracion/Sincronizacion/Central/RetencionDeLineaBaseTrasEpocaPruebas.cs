using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-733 (DEC-265, SPEC-SYN-002 §8.6 y §8.9; corrige el riesgo de la revisión de IT-727b): la retención <c>linea_base_pendiente</c> sobrevive a
/// <c>nueva-epoca</c> y no la pisa un motivo de detención del latido. Datos ficticios; literales propios (L4).
/// </summary>
public sealed class RetencionDeLineaBaseTrasEpocaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Retencion = "UPDATE syn_enlace SET envio_detenido = 'linea_base_pendiente'";

    [Fact(Timeout = 180_000)]
    public async Task BR_SYN_IT733_1_nueva_epoca_conserva_la_retencion_y_ningun_evento_viaja()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.EventosAsync(1, 5, porOperacion: 1);
        await e.Sucursal.EjecutarAsync(Retencion);

        var r = await e.EnAlcanceAsync(p => p.GetRequiredService<AbrirEpocaNueva>().EjecutarAsync(null, CancellationToken.None));

        Assert.Equal(5, r.Renumerados);
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND epoca = 2 AND envio_detenido = 'linea_base_pendiente'"));
        Assert.Equal(VueltaDelEnlace.Detenida, await e.VueltaAsync());
        Assert.Equal(0, e.Red.LlamadasA("/eventos"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(5, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_SYN_IT733_2_nueva_epoca_sigue_quitando_cualquier_otro_motivo()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.Sucursal.EjecutarAsync("UPDATE syn_enlace SET envio_detenido = 'identidad_distinta'");

        _ = await e.EnAlcanceAsync(p => p.GetRequiredService<AbrirEpocaNueva>().EjecutarAsync(null, CancellationToken.None));

        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND envio_detenido IS NULL"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_SYN_IT733_3_el_latido_que_detiene_por_otro_motivo_no_pisa_la_retencion_y_deja_bitacora()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.Sucursal.EjecutarAsync(Retencion);
        await e.Central.EjecutarSqlAsync("UPDATE syn_sucursal_enlace SET epoca = 2");

        Assert.Equal(VueltaDelEnlace.Detenida, await e.LatidoAsync());

        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND envio_detenido = 'linea_base_pendiente'"));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'envio_detenido_epoca'"));

        // Otro latido con el mismo 409 bajo la retención: ni toca la fila ni repite la bitácora.
        Assert.Equal(VueltaDelEnlace.Detenida, await e.LatidoAsync());
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'envio_detenido_epoca'"));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND envio_detenido = 'linea_base_pendiente'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_SYN_IT733_4_sin_retencion_el_latido_si_detiene_por_el_motivo()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.Central.EjecutarSqlAsync("UPDATE syn_sucursal_enlace SET epoca = 2");

        Assert.Equal(VueltaDelEnlace.Detenida, await e.LatidoAsync());

        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND envio_detenido = 'epoca'"));
    }
}

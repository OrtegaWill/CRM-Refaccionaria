using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>BR-CORE-007: lo que queda en la bandeja de salida lleva identificador propio y su origen: empresa, sucursal, terminal, usuario, momento y versión.</summary>
public sealed class OrigenDeLoQueSalePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_007_cada_evento_de_una_venta_cobrada_y_de_un_alta_en_otra_sucursal_lleva_su_origen_completo()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("norte", EscenarioTerceros.Todos);
        var previos = await e.ConsultarEscalarAsync<long>("SELECT COALESCE(MAX(secuencia), 0) FROM syn_bandeja_salida");
        var momento = e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);

        var venta = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)]);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        var deLaVenta = $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND secuencia > {previos}";
        var cajero = $"(SELECT id FROM core_usuario WHERE nombre_acceso = 'cajeropos')";
        var total = await e.ContarAsync("syn_bandeja_salida", deLaVenta);
        Assert.True(total >= 2, "La venta cobrada publica eventos de varios módulos: " + total);
        Assert.Equal(total, await e.ContarAsync("syn_bandeja_salida", deLaVenta
            + $" AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND dispositivo_id = UUID_TO_BIN('{EscenarioDeSesion.DispositivoId}') AND creado_por = {cajero}"
            + $" AND ocurrio_en = '{momento}' AND version_tipo >= 1 AND id <> operacion_id"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(DISTINCT operacion_id) FROM syn_bandeja_salida WHERE {deLaVenta}"));

        // La segunda sucursal: su sucursal, su terminal y su usuario, no los de la primera.
        var alta = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/ter/terceros", norte, new { tipoPersona = "moral", nombre = "Alta del norte", roles = new[] { "cliente" }, confirmaDistinto = true });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        const string DelNorte = "tipo LIKE 'ter.%' AND cuerpo IS NOT NULL AND creado_por = (SELECT id FROM core_usuario WHERE nombre_acceso = 'norte')";
        var altas = await e.ContarAsync("syn_bandeja_salida", DelNorte);
        Assert.True(altas >= 1);
        Assert.Equal(altas, await e.ContarAsync("syn_bandeja_salida", DelNorte
            + $" AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"
            + $" AND dispositivo_id = UUID_TO_BIN('{SegundaSucursal.DispositivoId}') AND ocurrio_en = '{momento}' AND version_tipo >= 1"));

        // Identificador global único por evento.
        var filas = await e.ContarAsync("syn_bandeja_salida");
        Assert.Equal(filas, await e.ConsultarEscalarAsync<long>("SELECT COUNT(DISTINCT id) FROM syn_bandeja_salida"));
    }
}

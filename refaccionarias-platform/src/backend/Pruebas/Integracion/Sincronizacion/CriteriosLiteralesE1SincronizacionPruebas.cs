using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>Criterios de aceptación de E1 con su escenario literal (IT-327). Datos ficticios.</summary>
public sealed class CriteriosLiteralesE1SincronizacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_01_BR_SYN_001_un_usuario_valido_en_un_equipo_sin_enrolar_no_puede_iniciar_una_venta()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "LIT-SYN01", 10m, existencia: 5m);
        var registra = await e.AdministradorAsync();
        using var enrolada = await e.NuevaPcActivaAsync(registra, "Mostrador enrolado", "mostrador");
        _ = await e.UsuarioConLimitesAsync("vendedor-valido", EscenarioVentas.PermisosDeVender);
        var (acceso, _) = await e.SesionConPcAsync("vendedor-valido", enrolada);
        LineaDePrueba[] lineas = [new(producto, 1m)];
        var calculo = new { clienteId = (string?)null, lineas = lineas.Select(l => l.Cuerpo).ToList() };
        var venta = EscenarioVentas.CuerpoDeVenta(EscenarioVentas.NuevoId(), lineas, 10m);

        // El equipo sin enrolar: no manda identificación, o manda una que el servidor no conoce. El usuario es válido en los dos.
        foreach (var equipo in new[] { null, Guid.NewGuid().ToString() })
        {
            var entrada = await e.IniciarConPcAsync("vendedor-valido", prueba: null, dispositivo: equipo);
            var calcular = await e.EnviarAsync(HttpMethod.Post, "/api/v1/ven/precios/calcular", acceso, calculo, equipo);
            var vender = await e.EnviarAsync(HttpMethod.Post, "/api/v1/ven/documentos", acceso, venta, equipo);

            foreach (var rechazo in new[] { entrada, calcular, vender })
            {
                Assert.True(rechazo.Estado == HttpStatusCode.Forbidden, rechazo.Texto);
                Assert.Equal("core.sesion.dispositivo_no_autorizado", rechazo.Codigo);
            }
        }

        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(1L, await e.FolioSiguienteAsync());
        Assert.Equal(5m, await e.ExistenciaAsync(producto, t.Almacen));

        // La misma venta desde el equipo enrolado sí pasa: lo que se rechazaba era la terminal.
        var desdeEnrolada = await e.ConPcAsync(HttpMethod.Post, "/api/v1/ven/documentos", acceso, enrolada, venta);
        Assert.True(desdeEnrolada.Estado == HttpStatusCode.Created, desdeEnrolada.Texto);
    }
}

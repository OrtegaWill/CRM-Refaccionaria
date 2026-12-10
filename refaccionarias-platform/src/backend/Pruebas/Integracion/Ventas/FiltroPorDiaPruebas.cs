using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-505 (SPEC-VEN-001): una fecha sin hora en <c>desde</c> o <c>hasta</c> es el día completo en la zona de la sucursal, como en las devoluciones (IT-501). Datos ficticios.
/// </summary>
public sealed class FiltroPorDiaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string ElDia = "desde=2026-03-10&hasta=2026-03-10";

    // La zona va 6 horas detrás de UTC: el 10 de marzo local va de las 06:00 UTC del 10 a las 06:00 UTC del 11.
    private static readonly (string InstanteUtc, string Filtro, int Total)[] Casos =
    [
        ("2026-03-10 05:59:59.999", ElDia, 0),
        ("2026-03-10 06:00:00.000", ElDia, 1),
        ("2026-03-11 05:59:59.999", ElDia, 1),
        ("2026-03-11 06:00:00.000", ElDia, 0),
        ("2026-03-11 05:59:59.999", "hasta=2026-03-10", 1),
        ("2026-03-10 05:59:59.999", "desde=2026-03-10", 0),

        // Con hora, el instante se toma tal cual, como antes.
        ("2026-03-10 12:00:00.000", "hasta=2026-03-10T12:00:00Z", 1),
        ("2026-03-10 12:00:00.001", "hasta=2026-03-10T12:00:00Z", 0),

        // Los extremos del calendario no rompen la consulta.
        ("2026-03-10 12:00:00.000", "desde=0001-01-01&hasta=9999-12-31", 1),
    ];

    private static Task ZonaAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'America/Mexico_City' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");

    private static async Task ComprobarRutaAsync(EscenarioDeSesion e, string token, string ruta, string tabla, string id)
    {
        await ZonaAsync(e);
        foreach (var (instante, filtro, total) in Casos)
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET creado_en = '{instante}' WHERE id = UUID_TO_BIN('{id}')");
            var lista = await e.ObtenerAsync($"{ruta}?{filtro}", token);
            Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
            Assert.Equal((instante, filtro, total), (instante, filtro, lista.Cuerpo.GetProperty("total").GetInt32()));
        }
    }

    private static async Task<string> VenderUnaAsync(EscenarioDeSesion e, Tienda t)
    {
        var producto = await e.ProductoAsync(t, "DIA-1", 100m, existencia: 10m, costo: 47.31m);
        var id = EscenarioVentas.NuevoId();
        var r = await e.CalcularYVenderAsync(t.Admin, id, [new(producto, 1m)]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    [Fact(Timeout = 240_000)]
    public async Task IT_505_en_documentos_el_filtro_por_dia_incluye_el_dia_completo_en_la_zona_de_la_sucursal()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var id = await VenderUnaAsync(e, t);

        await ComprobarRutaAsync(e, t.Admin, "/api/v1/ven/documentos", "ven_documento", id);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT_505_en_cotizaciones_el_filtro_por_dia_incluye_el_dia_completo_en_la_zona_de_la_sucursal()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cliente = await e.ClienteAsync(t, "Cliente de cotizaciones");
        var producto = await e.ProductoAsync(t, "DIA-1", 100m, existencia: 10m, costo: 47.31m);
        var id = EscenarioVentas.NuevoId();
        var r = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", vendedor,
            new { cotizacionId = id, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 1m } }, totalEsperado = 100m },
            null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);

        await ComprobarRutaAsync(e, vendedor, "/api/v1/ven/cotizaciones", "ven_cotizacion", id);
    }

    /// <summary>Por el contrato de VEN: la ruta <c>/pos/pendientes-cobro</c> es de POS.</summary>
    [Fact(Timeout = 240_000)]
    public async Task IT_505_en_pendientes_de_cobro_el_contrato_incluye_el_dia_completo_en_la_zona_de_la_sucursal()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var id = await VenderUnaAsync(e, t);
        await ZonaAsync(e);

        async Task<int> TotalAsync(string instanteUtc, DateOnly? desde, DateOnly? hasta)
        {
            await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '{instanteUtc}' WHERE id = UUID_TO_BIN('{id}')");
            var r = await e.EnProcesoAsync(t.Admin, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IConsultaDeDocumentos>()
                .PendientesDeCobroAsync(new FiltroDePendientes(null, null, null, null, null, desde, hasta), 1, 50, CancellationToken.None)));
            return r.Valor.Total;
        }

        var dia = new DateOnly(2026, 3, 10);
        Assert.Equal(0, await TotalAsync("2026-03-10 05:59:59.999", dia, dia));
        Assert.Equal(1, await TotalAsync("2026-03-10 06:00:00.000", dia, dia));
        Assert.Equal(1, await TotalAsync("2026-03-11 05:59:59.999", dia, dia));
        Assert.Equal(0, await TotalAsync("2026-03-11 06:00:00.000", dia, dia));
        Assert.Equal(1, await TotalAsync("2026-03-11 05:59:59.999", null, dia));
        Assert.Equal(0, await TotalAsync("2026-03-10 05:59:59.999", dia, null));
    }
}

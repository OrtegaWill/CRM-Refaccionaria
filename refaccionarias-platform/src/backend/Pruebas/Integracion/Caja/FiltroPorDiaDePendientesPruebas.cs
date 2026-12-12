using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-510 (SPEC-POS-001): en <c>GET /pos/pendientes-cobro</c> una fecha sin hora en <c>desde</c> o <c>hasta</c> es el día completo en la zona de la sucursal. Datos ficticios.
/// </summary>
public sealed class FiltroPorDiaDePendientesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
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
        ("2026-03-10 11:59:59.999", "desde=2026-03-10T12:00:00Z", 0),
    ];

    [Fact(Timeout = 240_000)]
    public async Task IT_510_en_pendientes_de_cobro_la_ruta_incluye_el_dia_completo_en_la_zona_de_la_sucursal()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, null, false);
        var e = m.E;
        var id = await m.PendienteAsync(m.Supervisor);
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'America/Mexico_City' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");

        foreach (var (instante, filtro, total) in Casos)
        {
            await e.EjecutarAsync($"UPDATE ven_documento SET creado_en = '{instante}' WHERE id = UUID_TO_BIN('{id}')");
            var lista = await e.ObtenerAsync($"/api/v1/pos/pendientes-cobro?{filtro}", m.Cajero);
            Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
            Assert.Equal((instante, filtro, total), (instante, filtro, lista.Cuerpo.GetProperty("total").GetInt32()));
        }
    }
}

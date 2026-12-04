using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>BR-FIN-001 / AC-FIN-02: el límite de crédito de un cliente es uno solo para las dos sucursales de la empresa.</summary>
public sealed class CreditoEntreSucursalesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task CP_FIN_02_AC_FIN_02_BR_FIN_001_el_saldo_generado_en_una_sucursal_reduce_el_disponible_en_la_otra()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var centro = await e.UsuarioFinAsync("centro");
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("norte", EscenarioFinanzas.Todos);
        var cliente = await e.LineaOkAsync(centro, await e.ClienteAsync(centro, "Cliente de dos sucursales"), 10_000m, 30);
        _ = await e.VentaConFolioAsync(centro, cliente, 6_000m, 1);

        var vista = await e.DesdeLaSegundaAsync(HttpMethod.Get, $"/api/v1/fin/creditos/{cliente}", norte);
        Assert.True(vista.Estado == HttpStatusCode.OK, vista.Texto);
        Assert.Equal(10_000m, vista.Cuerpo.GetProperty("limite").GetDecimal());
        Assert.Equal(6_000m, vista.Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(4_000m, vista.Cuerpo.GetProperty("disponible").GetDecimal());

        // Un centavo más que el disponible común: no cabe en la segunda sucursal.
        var excedida = await e.ConAutorizacionAsync(norte, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(
            Guid.Parse(cliente), Guid.CreateVersion7(), 4_000.01m, DateTimeOffset.UtcNow, null, CancellationToken.None));
        Assert.NotNull(excedida.Solicitud);
        Assert.Equal(4_000m, excedida.Solicitud!.LimiteUsuario);

        var enNorte = Guid.CreateVersion7();
        var cabe = await e.VenderACreditoAsync(norte, cliente, 4_000m, enNorte);
        Assert.True(cabe.EsCorrecto, cabe.Error?.Mensaje);

        // Y lo vendido en la segunda agota el crédito en la primera.
        var agotado = await e.ConAutorizacionAsync(centro, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(
            Guid.Parse(cliente), Guid.CreateVersion7(), 0.01m, DateTimeOffset.UtcNow, null, CancellationToken.None));
        Assert.NotNull(agotado.Solicitud);
        Assert.Equal(0m, agotado.Solicitud!.LimiteUsuario);

        Assert.Equal(1, await e.ContarAsync("fin_linea_credito"));
        Assert.Equal(2, await e.ContarAsync("fin_documento_cobrar"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND saldo = 6000"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') AND saldo = 4000"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_001_ventas_simultaneas_desde_dos_sucursales_no_rebasan_el_limite_comun()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var centro = await e.UsuarioFinAsync("centro");
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("norte", EscenarioFinanzas.Todos);
        var cliente = await e.LineaOkAsync(centro, await e.ClienteAsync(centro, "Cliente en carrera"), 1_000m, 30);

        // Seis ventas de 400.00, tres por sucursal: solo caben dos en el límite de 1,000.00.
        var tareas = Enumerable.Range(0, 6).Select(i => e.ConAutorizacionAsync(i % 2 == 0 ? centro : norte, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(
            Guid.Parse(cliente), Guid.CreateVersion7(), 400m, DateTimeOffset.UtcNow, null, CancellationToken.None))).ToList();
        var resultados = await Task.WhenAll(tareas);

        Assert.Equal(2, resultados.Count(r => r.Resultado is { EsCorrecto: true }));
        Assert.Equal(4, resultados.Count(r => r.Solicitud is not null));
        Assert.Equal(800m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar"));
    }
}

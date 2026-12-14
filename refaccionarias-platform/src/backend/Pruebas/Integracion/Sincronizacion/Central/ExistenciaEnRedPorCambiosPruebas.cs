using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion.Sincronizacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-617 (SPEC-SYN-002 §8.8; SPEC-INV-003 §5.3): la existencia en red por el flujo de cambios. A (S2) publica, el central aplica y registra un cambio por destino, B (S1, la
/// sucursal enlazada del arnés) baja y lo muestra en <c>GET /inv/existencia-red</c> con su fecha. Literales propios (L4): el tipo y los campos se escriben a mano. Datos ficticios.
/// </summary>
public sealed class ExistenciaEnRedPorCambiosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Tipo = "inv.existencia.publicada";
    private static readonly Guid A = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid B = EscenarioDeSesion.SucursalId;
    private static readonly Guid Tercera = Guid.Parse("00000000-0000-7000-8000-0000006170c3");
    private static readonly Guid Revocada = Guid.Parse("00000000-0000-7000-8000-0000006170c4");
    private static readonly Guid DeOtraEmpresa = Guid.Parse("00000000-0000-7000-8000-0000006170c5");
    private static readonly DateTimeOffset Corte = new(2026, 11, 30, 11, 50, 0, TimeSpan.Zero);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Fecha(DateTimeOffset f) => f.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>El cuerpo de A, escrito a mano; cada concepto lleva un costo que no debe viajar.</summary>
    private static string Cuerpo(Guid sucursal, DateTimeOffset corte, params (string Concepto, string Disponible)[] conceptos) =>
        "{\"sucursalId\":\"" + sucursal + "\",\"fechaCorte\":\"" + Fecha(corte) + "\",\"costoTotal\":2417.63,\"conceptos\":["
        + string.Join(",", conceptos.Select(c => "{\"conceptoId\":\"" + c.Concepto + "\",\"disponible\":" + c.Disponible + ",\"costo\":2417.63}")) + "]}";

    private static async Task<long> CambiosDeAsync(EscenarioCentral c, Guid sucursal) =>
        Convert.ToInt64(await c.EscalarAsync($"SELECT COUNT(*) FROM syn_cambio WHERE sucursal_id = {Bin(sucursal)}"), CultureInfo.InvariantCulture);

    /// <summary>Destinos que no deben recibir nada: una tercera sucursal activa sí, una revocada y una de otra empresa no.</summary>
    private static async Task<List<IDisposable>> OtrasSucursalesAsync(EscenarioCentral c)
    {
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(Tercera)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'S3', 'Sucursal Tres', UTC_TIMESTAMP(3)), "
            + $"({Bin(Revocada)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'S4', 'Sucursal Cuatro', UTC_TIMESTAMP(3)), "
            + $"({Bin(DeOtraEmpresa)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, 'X1', 'Sucursal Ajena', UTC_TIMESTAMP(3))");
        var (_, _, tercera) = await c.EnlaceConTokenAsync(Tercera);
        var (enlaceRevocado, _, revocada) = await c.EnlaceConTokenAsync(Revocada);
        Assert.True((await c.CambiarAsync("revocar", enlaceRevocado)).EsCorrecto);
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, creado_en, actualizado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, {Bin(DeOtraEmpresa)}, 'porEnlazar', 'adoptar', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        return [tercera, revocada];
    }

    [Fact(Timeout = 300_000)]
    public async Task IT617_1_SPEC_SYN_002_8_8_A_publica_el_central_registra_un_cambio_por_destino_y_B_lo_muestra_con_su_fecha()
    {
        await using var p = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (admin, _, producto) = await p.Sucursal.SembrarAsync("RED-617");
        var otras = await OtrasSucursalesAsync(p.Central);
        var (_, tokenA, servidorA) = await p.Central.EnlaceConTokenAsync(A);
        using var _a = servidorA;
        var desconocido = Guid.NewGuid().ToString();

        // Evento 1: el corte nuevo, con un concepto que B no conoce. Evento 2: un corte atrasado que no debe pisarlo.
        await ArnesDeAplicacion.EnviarAsync(p.Central, tokenA, A, 1,
        [
            new(Tipo, Cuerpo(A, Corte, (producto, "4.0000"), (desconocido, "9")), ArnesDeAplicacion.G(1, 0xa17)),
            new(Tipo, Cuerpo(A, Corte.AddMinutes(-10), (producto, "8")), ArnesDeAplicacion.G(2, 0xa17)),
        ]);
        Assert.Equal(2, (await p.Central.AplicarAsync(A)).Aplicadas);

        // Mutaciones 1 y 2: un cambio por evento para B y la tercera; nada para A, la revocada ni la de otra empresa.
        Assert.Equal(2, await CambiosDeAsync(p.Central, B));
        Assert.Equal(2, await CambiosDeAsync(p.Central, Tercera));
        Assert.Equal(0, await CambiosDeAsync(p.Central, A));
        Assert.Equal(0, await CambiosDeAsync(p.Central, Revocada));
        Assert.Equal(0, await CambiosDeAsync(p.Central, DeOtraEmpresa));
        var cuerpo = (await p.Central.EscalarAsync($"SELECT CAST(cuerpo AS CHAR) FROM syn_cambio WHERE sucursal_id = {Bin(B)} AND cursor_cambio = 1"))!.ToString()!;
        Assert.DoesNotContain("costo", cuerpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("2417.63", cuerpo, StringComparison.Ordinal);
        Assert.Equal(Tipo, await p.Central.EscalarAsync($"SELECT tipo FROM syn_cambio WHERE sucursal_id = {Bin(B)} AND cursor_cambio = 2"));

        Assert.Equal(VueltaDelEnlace.Enviada, await p.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Aplicados, await p.EnAlcanceAsync(s => s.GetRequiredService<BajarCambios>().EjecutarAsync(CancellationToken.None)));

        // Mutaciones 4, 5 y 6: origen A (no B), el corte atrasado no pisa y el concepto desconocido no detiene ni impide guardar el otro.
        Assert.Equal(2, await p.EnSucursalAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(0, await p.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND cambios_detenidos IS NOT NULL"));
        Assert.Equal(1, await p.EnSucursalAsync("SELECT COUNT(*) FROM inv_existencia_red"));
        Assert.Equal(1, await p.EnSucursalAsync(
            $"SELECT COUNT(*) FROM inv_existencia_red WHERE sucursal_id = {Bin(B)} AND sucursal_origen_id = {Bin(A)} AND concepto_id = {Bin(Guid.Parse(producto))} AND disponible = 4"));

        var r = await p.Sucursal.ObtenerAsync($"/api/v1/inv/existencia-red?conceptoId={producto}", admin);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var sucursal = Assert.Single(r.Cuerpo.GetProperty("sucursales").EnumerateArray());
        Assert.Equal(A.ToString(), sucursal.GetProperty("sucursalId").GetString());
        Assert.Equal(Corte, sucursal.GetProperty("fechaCorte").GetDateTimeOffset());
        Assert.Equal(4m, sucursal.GetProperty("disponible").GetDecimal());
        foreach (var o in otras)
        {
            o.Dispose();
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task IT617_2_un_cuerpo_cuya_sucursal_no_es_la_del_sobre_se_rechaza_sin_registrar_cambios()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, servidorB) = await c.EnlaceConTokenAsync(B);
        using var _b = servidorB;
        var (_, tokenA, servidorA) = await c.EnlaceConTokenAsync(A);
        using var _a = servidorA;

        await ArnesDeAplicacion.EnviarAsync(c, tokenA, A, 1, [new(Tipo, Cuerpo(B, Corte, (Guid.NewGuid().ToString(), "3")), ArnesDeAplicacion.G(1, 0xa17))]);

        Assert.Equal(1, (await c.AplicarAsync(A)).Detenidas);
        Assert.Equal(0, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM syn_cambio"), CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT617_3_si_la_aplicacion_del_evento_se_revierte_no_queda_ningun_cambio()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, servidorB) = await c.EnlaceConTokenAsync(B);
        using var _b = servidorB;
        var sobre = new SobreDeEvento(
            Guid.NewGuid(), Tipo, 1, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, A, null, null, Guid.NewGuid(), 1, 1, Corte, Cuerpo(A, Corte, (Guid.NewGuid().ToString(), "3")));

        async Task<ResultadoDeAplicacion?> AplicarAsync(bool confirmar)
        {
            await using var alcance = c.Servicios.CreateAsyncScope();
            var aplicador = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().OfType<AplicadorDeEventosDeInventarios>().Single();
            ResultadoDeAplicacion? aplicado = null;
            _ = await alcance.ServiceProvider.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    aplicado = await aplicador.AplicarAsync(sobre, ct);
                    return confirmar ? Resultado.Correcto() : Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                },
                CancellationToken.None);
            return aplicado;
        }

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(false))!.Tipo);
        Assert.Equal(0, await CambiosDeAsync(c, B));

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(true))!.Tipo);
        Assert.Equal(1, await CambiosDeAsync(c, B));
    }
}

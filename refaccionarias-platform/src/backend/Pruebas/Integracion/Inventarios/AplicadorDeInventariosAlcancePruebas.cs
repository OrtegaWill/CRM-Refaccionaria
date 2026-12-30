using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion.Sincronizacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-961 (seguimiento de IT-955; SPEC-SYN-002 §13.3; BR-CORE-001/002; BR-INV-001 y BR-INV-009): el aplicador del central lee el movimiento ya escrito con empresa y sucursal en el SQL.
/// Un id que existe en otra sucursal sigue respondiendo <c>OtraEmpresa</c> (no «no existe, se inserta»); el propio repetido no se vuelve a sumar ni se edita. Literales propios (L4):
/// el cuerpo del evento y las cifras están escritos a mano. Datos ficticios.
/// </summary>
public sealed class AplicadorDeInventariosAlcancePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid MovimientoNuevo = Guid.Parse("00000000-0000-7000-8000-000000961001");
    private static readonly Guid Documento = Guid.Parse("00000000-0000-7000-8000-000000961002");
    private static readonly Guid Linea = Guid.Parse("00000000-0000-7000-8000-000000961003");
    private static readonly Guid AlmacenDeS2 = Guid.Parse("00000000-0000-7000-8000-000000961004");

    private sealed record Marco(EscenarioDeSesion E, string Concepto, string AlmacenS1);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ProductoAsync(admin, unidad, "ALC-A");
        // Un almacén de la otra sucursal, para que el evento de S2 llegue hasta la lectura del movimiento (si no, ya fallaría por el almacén ajeno).
        await e.EjecutarAsync(
            "INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en, version) VALUES "
            + $"(UUID_TO_BIN('{AlmacenDeS2}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{S2}'), 'PRINCIPAL', 'Almacen S2', 'vendible', 1, UTC_TIMESTAMP(3), 1)");
        return new Marco(e, concepto, almacen);
    }

    /// <summary>El evento «movimiento registrado» de una entrada, escrito a mano.</summary>
    private static SobreDeEvento Evento(Guid sucursal, Guid movimiento, string concepto, Guid almacen, decimal cantidad) => new(
        Guid.NewGuid(), EventosDeInventarios.MovimientoRegistrado, 1, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, sucursal, null, null, Guid.NewGuid(), 1, 1,
        new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero),
        "{\"movimientoId\":\"" + movimiento + "\",\"conceptoId\":\"" + concepto + "\",\"almacenId\":\"" + almacen + "\",\"sentido\":1,\"cantidad\":" + cantidad.ToString(CultureInfo.InvariantCulture)
        + ",\"tipo\":\"entradaCompra\",\"costoUnitario\":10.0,\"costoPromedioResultante\":10.0,\"existenciaResultante\":" + cantidad.ToString(CultureInfo.InvariantCulture)
        + ",\"origen\":{\"tipo\":\"com.recepcion_linea\",\"documentoId\":\"" + Documento + "\",\"lineaId\":\"" + Linea + "\"},\"creadoEn\":\"2026-12-26T10:00:00.000+00:00\"}");

    /// <summary>Como SYN en el central: el aplicador en una transacción que se confirma, para ver todo lo que dejaría escrito.</summary>
    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                resultado = await s.GetServices<IAplicadorDeEvento>().OfType<AplicadorDeEventosDeInventarios>().Single().AplicarAsync(sobre, ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        return resultado!;
    }

    private static Task<decimal> ExistenciaTotalAsync(EscenarioDeSesion e) => e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo");

    private static Task<decimal> ExistenciaDeS1Async(EscenarioDeSesion e, string concepto) => e.ConsultarEscalarAsync<decimal>(
        $"SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo WHERE sucursal_id = UUID_TO_BIN('{S1}') AND concepto_id = UUID_TO_BIN('{concepto}')");

    [Fact]
    public async Task El_id_de_un_movimiento_de_otra_sucursal_es_ajeno_y_no_inserta_ni_suma()
    {
        var m = await PrepararAsync();
        using var _ = m.E;
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(m.E, Evento(S1, MovimientoNuevo, m.Concepto, Guid.Parse(m.AlmacenS1), 5m))).Tipo);
        var movimientos = await m.E.ContarAsync("inv_movimiento");
        var total = await ExistenciaTotalAsync(m.E);
        Assert.Equal(5m, await ExistenciaDeS1Async(m.E, m.Concepto));

        // S2 manda el mismo id, con su propio almacén: es de otra sucursal.
        var ajeno = await AplicarAsync(m.E, Evento(S2, MovimientoNuevo, m.Concepto, AlmacenDeS2, 9m));

        Assert.Equal(TipoDeAplicacion.OtraEmpresa, ajeno.Tipo);
        Assert.Equal("inv.movimiento", ajeno.Referencia?.Tipo);
        Assert.Equal(MovimientoNuevo, ajeno.Referencia?.Id);
        Assert.Equal(movimientos, await m.E.ContarAsync("inv_movimiento"));
        Assert.Equal(total, await ExistenciaTotalAsync(m.E));
        Assert.Equal(5m, await ExistenciaDeS1Async(m.E, m.Concepto));
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", $"id = UUID_TO_BIN('{MovimientoNuevo}') AND sucursal_id = UUID_TO_BIN('{S1}') AND cantidad = 5"));
    }

    [Fact]
    public async Task El_mismo_evento_propio_repetido_no_se_vuelve_a_sumar()
    {
        var m = await PrepararAsync();
        using var _ = m.E;
        var evento = Evento(S1, MovimientoNuevo, m.Concepto, Guid.Parse(m.AlmacenS1), 5m);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(m.E, evento)).Tipo);
        var movimientos = await m.E.ContarAsync("inv_movimiento");

        var repetido = await AplicarAsync(m.E, evento);

        Assert.Equal(TipoDeAplicacion.Aplicado, repetido.Tipo);
        Assert.Equal(movimientos, await m.E.ContarAsync("inv_movimiento"));
        Assert.Equal(5m, await ExistenciaDeS1Async(m.E, m.Concepto));
    }

    [Fact]
    public async Task El_propio_con_otra_cantidad_es_error_y_no_edita_el_libro()
    {
        var m = await PrepararAsync();
        using var _ = m.E;
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(m.E, Evento(S1, MovimientoNuevo, m.Concepto, Guid.Parse(m.AlmacenS1), 5m))).Tipo);

        var distinto = await AplicarAsync(m.E, Evento(S1, MovimientoNuevo, m.Concepto, Guid.Parse(m.AlmacenS1), 7m));

        Assert.Equal(TipoDeAplicacion.Error, distinto.Tipo);
        Assert.Equal(5m, await ExistenciaDeS1Async(m.E, m.Concepto));
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", $"id = UUID_TO_BIN('{MovimientoNuevo}') AND cantidad = 5"));
    }
}

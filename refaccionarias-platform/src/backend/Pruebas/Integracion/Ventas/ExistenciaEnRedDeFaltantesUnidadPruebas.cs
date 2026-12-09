using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Ventas.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-457 (FR-VEN-006): la degradación y la defensa de la sucursal propia con un INV de mentira, sin base de datos. Un fallo de la consulta no rompe el faltante; la sucursal de la sesión nunca es «red».
/// </summary>
public sealed class ExistenciaEnRedDeFaltantesUnidadPruebas
{
    private static readonly Guid Propia = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Otra = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid Concepto = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset Corte = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class Contexto(bool conSesion = true) : IContextoOperacion
    {
        public SesionActual? Sesion { get; } = conSesion ? new SesionActual(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Propia, Guid.NewGuid(), false) : null;
    }

    private sealed class Opcional(IExistenciaEnRed? contrato) : IIntegracionOpcional<IExistenciaEnRed>
    {
        public Task<IExistenciaEnRed?> ObtenerAsync(CancellationToken cancelacion) => Task.FromResult(contrato);
    }

    private sealed class Falso(Func<ExistenciaEnRedDeConcepto[]> respuesta) : IExistenciaEnRed
    {
        public Task<IReadOnlyList<ExistenciaEnRedDeConcepto>> ConsultarAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion) =>
            Task.FromResult<IReadOnlyList<ExistenciaEnRedDeConcepto>>(respuesta());
    }

    private static SucursalConExistencia Fila(Guid id, bool hay, decimal? disponible = null) => new(id, "Sucursal " + id.ToString()[^1], hay, disponible, Corte, 3, "vigente");

    private sealed class Permisos(bool tiene) : IPermisos
    {
        public Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion) => throw new NotSupportedException();

        public Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) => Task.FromResult(tiene && permiso == "inv.existencia.consultar");
    }

    private static ExistenciaEnRedDeFaltantes Servicio(IExistenciaEnRed? contrato, bool conSesion = true, bool conPermiso = true) =>
        new(new Opcional(contrato), new Contexto(conSesion), new Permisos(conPermiso));

    [Fact(Timeout = 30_000)]
    public async Task FR_VEN_006_si_la_consulta_falla_el_faltante_sigue_sin_dato_de_red()
    {
        var r = await Servicio(new Falso(() => throw new InvalidOperationException("INV caído"))).ConsultarAsync([Concepto], CancellationToken.None);

        Assert.False(r.Consultada);
        Assert.Empty(r.Conceptos);
    }

    [Fact(Timeout = 30_000)]
    public async Task FR_VEN_006_sin_inv_existencia_consultar_no_se_llama_a_INV_y_el_faltante_sigue_sin_dato_de_red()
    {
        var llamadas = 0;
        var contrato = new Falso(() =>
        {
            llamadas++;
            return [new ExistenciaEnRedDeConcepto(Concepto, "X-1", "Pieza ficticia", true, [Fila(Otra, true)])];
        });

        var sin = await Servicio(contrato, conPermiso: false).ConsultarAsync([Concepto], CancellationToken.None);
        Assert.False(sin.Consultada);
        Assert.Empty(sin.Conceptos);
        Assert.Equal(0, llamadas);

        Assert.True((await Servicio(contrato).ConsultarAsync([Concepto], CancellationToken.None)).Consultada);
        Assert.Equal(1, llamadas);
    }

    [Fact(Timeout = 30_000)]
    public async Task FR_VEN_006_sin_modulo_de_inventarios_o_sin_sesion_el_faltante_sigue_sin_dato_de_red()
    {
        Assert.False((await Servicio(null).ConsultarAsync([Concepto], CancellationToken.None)).Consultada);
        Assert.True((await Servicio(new Falso(() => [])).ConsultarAsync([Concepto], CancellationToken.None)).Consultada);
        Assert.False((await Servicio(new Falso(() => []), conSesion: false).ConsultarAsync([Concepto], CancellationToken.None)).Consultada);
    }

    [Fact(Timeout = 30_000)]
    public async Task FR_VEN_006_la_sucursal_de_la_sesion_nunca_cuenta_como_red_aunque_INV_la_enviara_y_sin_existencia_no_cuenta()
    {
        var contrato = new Falso(() => [new ExistenciaEnRedDeConcepto(Concepto, "X-1", "Pieza ficticia", true, [Fila(Propia, true, 4m), Fila(Otra, false)])]);

        var r = await Servicio(contrato).ConsultarAsync([Concepto], CancellationToken.None);

        var concepto = Assert.Single(r.Conceptos);
        Assert.False(concepto.HayEnOtraSucursal);
        Assert.Empty(concepto.Sucursales);
    }

    [Fact(Timeout = 30_000)]
    public async Task FR_VEN_006_la_cantidad_se_pasa_tal_como_INV_la_entrega_y_sin_ella_queda_nula()
    {
        var conCantidad = new Falso(() => [new ExistenciaEnRedDeConcepto(Concepto, "X-1", "Pieza ficticia", true, [Fila(Otra, true, 9m)])]);
        var sinCantidad = new Falso(() => [new ExistenciaEnRedDeConcepto(Concepto, "X-1", "Pieza ficticia", true, [Fila(Otra, true)])]);

        Assert.Equal(9m, Assert.Single((await Servicio(conCantidad).ConsultarAsync([Concepto], CancellationToken.None)).Conceptos[0].Sucursales).Cantidad);
        var s = Assert.Single((await Servicio(sinCantidad).ConsultarAsync([Concepto], CancellationToken.None)).Conceptos[0].Sucursales);
        Assert.Null(s.Cantidad);
        Assert.Equal(Corte, s.FechaCorte);
    }

    [Fact(Timeout = 30_000)]
    public async Task FR_VEN_006_una_cancelacion_no_se_traga_como_falta_de_dato()
    {
        var contrato = new Falso(() => throw new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => Servicio(contrato).ConsultarAsync([Concepto], CancellationToken.None));
    }
}

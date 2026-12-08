using Plataforma.Herramientas.GeneradorDemo.Validacion;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>CP-DEMO-205: el validador detecta cada violación sembrada en filas de prueba (sin base y sin tocar la demo). Literales propios (L4).</summary>
public sealed class ReglasDeConsistenciaPruebas
{
    private static readonly Guid Empresa = Guid.Parse("0193a000-0000-7000-8000-000000000001");
    private static readonly Guid Sucursal = Guid.Parse("0193a000-0000-7000-8000-000000000002");
    private static readonly Guid Turno = Guid.Parse("0193a000-0000-7000-8000-000000000003");
    private static readonly Guid Venta = Guid.Parse("0193a000-0000-7000-8000-000000000004");
    private static readonly Guid Producto = Guid.Parse("0193a000-0000-7000-8000-000000000005");
    private static readonly Guid Piso = Guid.Parse("0193a000-0000-7000-8000-000000000006");
    private static readonly DateOnly Desde = new(2026, 9, 1);
    private static readonly DateOnly Hasta = new(2026, 9, 7);

    // 2026-09-03 10:15 en la Ciudad de México (UTC−6) = 16:15 UTC.
    private static readonly DateTime Cobro = new(2026, 9, 3, 16, 15, 0, DateTimeKind.Utc);

    private static DatosDeValidacion Consistentes() => new(
        [new DocumentoV(Venta, "V-000417", "confirmado", 2417.63m, 333.47m, 2417.63m, false, new DateOnly(2026, 9, 3), Cobro, Empresa, Sucursal)],
        [new LineaV(Guid.NewGuid(), Venta, 1500.10m, 206.91m), new LineaV(Guid.NewGuid(), Venta, 584.06m, 126.56m)],
        [
            new PagoV(Guid.NewGuid(), Turno, 1500m, 0m, "ven.documento", Venta, null, Cobro, Empresa, Sucursal),
            new PagoV(Guid.NewGuid(), Turno, 1000m, 82.37m, "ven.documento", Venta, null, Cobro, Empresa, Sucursal),
        ],
        [new TurnoV(Turno, "cerrado", Cobro.AddHours(-2), Cobro.AddHours(8), Empresa, Sucursal)],
        [
            new MovimientoV(Guid.NewGuid(), 10, Producto, Piso, 1, 12m, 12m, new DateTime(2026, 8, 31, 14, 0, 0, DateTimeKind.Utc), Empresa, Sucursal),
            new MovimientoV(Guid.NewGuid(), 11, Producto, Piso, -1, 3m, 9m, Cobro, Empresa, Sucursal),
        ],
        [new SaldoV(Producto, Piso, 9m)],
        Empresa, Sucursal, Desde, Hasta);

    private static ResultadoDeRegla De(DatosDeValidacion d, string codigo) => ReglasDeConsistencia.Evaluar(d).Single(r => r.Codigo == codigo);

    [Fact]
    public void CP_DEMO_205_Datos_consistentes_no_tienen_violaciones()
    {
        var reglas = ReglasDeConsistencia.Evaluar(Consistentes());
        Assert.Equal(11, reglas.Count);
        Assert.All(reglas, r => Assert.True(r.Violaciones == 0, $"{r.Codigo}: {string.Join(", ", r.Muestras)}"));
    }

    [Fact]
    public void CP_DEMO_205_M4_Saldo_distinto_de_la_suma_de_movimientos()
    {
        var d = Consistentes() with { Saldos = [new SaldoV(Producto, Piso, 10m)] };
        Assert.Equal(1, De(d, "RC-05").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Kardex_con_existencia_resultante_rota()
    {
        var d = Consistentes();
        d = d with { Movimientos = [d.Movimientos[0], d.Movimientos[1] with { ExistenciaResultante = 8m }] };
        Assert.Equal(1, De(d, "RC-06").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_M5_Pagos_distintos_del_total()
    {
        var d = Consistentes();
        d = d with { Pagos = [d.Pagos[0], d.Pagos[1] with { Cambio = 82.36m }] };
        Assert.Equal(1, De(d, "RC-04").Violaciones);
        var sinPagar = Consistentes() with { Documentos = [Consistentes().Documentos[0] with { ImportePagado = 2417.62m }] };
        Assert.Equal(1, De(sinPagar, "RC-04").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Venta_sin_detalle_y_detalle_huerfano()
    {
        var d = Consistentes();
        var huerfana = d with { Lineas = [.. d.Lineas.Select(l => l with { DocumentoId = Guid.NewGuid() })] };
        Assert.Equal(1, De(huerfana, "RC-01").Violaciones);
        Assert.Equal(2, De(huerfana, "RC-02").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Total_distinto_de_las_partidas()
    {
        var d = Consistentes();
        d = d with { Documentos = [d.Documentos[0] with { Impuestos = 333.48m }] };
        Assert.Equal(1, De(d, "RC-03").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Pago_fuera_de_turno_y_turno_abierto_o_de_dos_dias()
    {
        var d = Consistentes();
        var fuera = d with { Pagos = [d.Pagos[0] with { CreadoEnUtc = Cobro.AddHours(9) }, d.Pagos[1]] };
        Assert.Equal(1, De(fuera, "RC-07").Violaciones);
        var abierto = d with { Turnos = [d.Turnos[0] with { Estado = "abierto", CerradoEnUtc = null }] };
        Assert.Equal(1, De(abierto, "RC-08").Violaciones);
        var dosDias = d with { Turnos = [d.Turnos[0] with { CerradoEnUtc = Cobro.AddHours(20) }] };
        Assert.Equal(1, De(dosDias, "RC-08").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Estado_invalido_y_otra_sucursal()
    {
        var d = Consistentes();
        Assert.Equal(1, De(d with { Documentos = [d.Documentos[0] with { Estado = "borrador" }] }, "RC-09").Violaciones);
        Assert.Equal(1, De(d with { Turnos = [d.Turnos[0] with { SucursalId = Guid.NewGuid() }] }, "RC-10").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_M6_Fechas_con_el_reloj_real_o_fuera_del_historial()
    {
        var d = Consistentes();
        var real = new DateTime(2026, 12, 8, 9, 30, 0, DateTimeKind.Utc);
        var conRelojReal = d with { Documentos = [d.Documentos[0] with { CreadoEnUtc = real, FechaLocal = new DateOnly(2026, 12, 8) }] };
        Assert.Equal(1, De(conRelojReal, "RC-11").Violaciones);
        var fechaLocalDistinta = d with { Documentos = [d.Documentos[0] with { FechaLocal = new DateOnly(2026, 9, 4) }] };
        Assert.Equal(1, De(fechaLocalDistinta, "RC-11").Violaciones);
        var movimientoReal = d with { Movimientos = [d.Movimientos[0], d.Movimientos[1] with { CreadoEnUtc = real }] };
        Assert.Equal(1, De(movimientoReal, "RC-11").Violaciones);
    }
}

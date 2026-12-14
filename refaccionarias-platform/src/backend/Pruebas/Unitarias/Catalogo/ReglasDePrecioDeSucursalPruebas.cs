using Plataforma.Catalogo.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Catalogo;

/// <summary>SPEC-CAT-002 §7 y §10 (IT-596): política aplicable y rango del precio de sucursal (BR-CAT-003). Los porcentajes son de ejemplo, no datos del negocio (DP-26).</summary>
public sealed class ReglasDePrecioDeSucursalPruebas
{
    private static readonly DateTimeOffset Hoy = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Categoria = Guid.Parse("00000000-0000-7000-8000-0000000c0001");

    private static PoliticaDePrecioSucursal Politica(decimal min, decimal max, Guid? categoria = null, bool activa = true, DateTimeOffset? desde = null) =>
        new(Guid.NewGuid(), categoria, min, max, activa, desde ?? Hoy.AddDays(-1));

    [Fact]
    public void AC_V2_02_el_rango_de_menos_10_a_mas_5_sobre_100_va_de_90_a_105_con_los_limites_incluidos()
    {
        var rango = ReglasDePrecioDeSucursal.Rango(100m, Politica(-10m, 5m));

        Assert.Equal(new RangoDePrecio(90.00m, 105.00m), rango);
        Assert.True(ReglasDePrecioDeSucursal.Dentro(105.00m, rango));
        Assert.True(ReglasDePrecioDeSucursal.Dentro(90.00m, rango));
        Assert.False(ReglasDePrecioDeSucursal.Dentro(106.00m, rango));
        Assert.False(ReglasDePrecioDeSucursal.Dentro(105.01m, rango));
        Assert.False(ReglasDePrecioDeSucursal.Dentro(89.99m, rango));
    }

    [Fact]
    public void BR_CAT_003_el_minimo_se_redondea_hacia_arriba_y_el_maximo_hacia_abajo_al_centavo()
    {
        // 33.33 × 0.9 = 29.997 → 30.00; 33.33 × 1.05 = 34.9965 → 34.99.
        var rango = ReglasDePrecioDeSucursal.Rango(33.33m, Politica(-10m, 5m));

        Assert.Equal(new RangoDePrecio(30.00m, 34.99m), rango);
        Assert.False(ReglasDePrecioDeSucursal.Dentro(29.99m, rango));
        Assert.False(ReglasDePrecioDeSucursal.Dentro(35.00m, rango));
    }

    [Fact]
    public void BR_CAT_003_la_politica_de_la_categoria_gana_sobre_la_de_la_lista()
    {
        var deLista = Politica(-10m, 5m);
        var deCategoria = Politica(-3m, 2m, Categoria);

        Assert.Equal(deCategoria.Id, ReglasDePrecioDeSucursal.Aplicable([deLista, deCategoria], Categoria, Hoy)!.Id);
        Assert.Equal(deCategoria.Id, ReglasDePrecioDeSucursal.Aplicable([deCategoria, deLista], Categoria, Hoy)!.Id);
        Assert.Equal(deLista.Id, ReglasDePrecioDeSucursal.Aplicable([deLista, deCategoria], null, Hoy)!.Id);
        Assert.Equal(deLista.Id, ReglasDePrecioDeSucursal.Aplicable([deLista, deCategoria], Guid.NewGuid(), Hoy)!.Id);
    }

    [Fact]
    public void AC_V2_01_sin_politica_activa_y_vigente_no_hay_politica_aplicable()
    {
        Assert.Null(ReglasDePrecioDeSucursal.Aplicable([], Categoria, Hoy));
        Assert.Null(ReglasDePrecioDeSucursal.Aplicable([Politica(-10m, 5m, activa: false)], null, Hoy));
        Assert.Null(ReglasDePrecioDeSucursal.Aplicable([Politica(-10m, 5m, desde: Hoy.AddDays(1))], null, Hoy));

        // La de la categoría inactiva o aún no vigente no tapa a la de la lista.
        var deLista = Politica(-10m, 5m);
        Assert.Equal(deLista.Id, ReglasDePrecioDeSucursal.Aplicable([deLista, Politica(-3m, 2m, Categoria, activa: false)], Categoria, Hoy)!.Id);
        Assert.Equal(deLista.Id, ReglasDePrecioDeSucursal.Aplicable([deLista, Politica(-3m, 2m, Categoria, desde: Hoy.AddDays(1))], Categoria, Hoy)!.Id);
    }

    [Fact]
    public void BR_CAT_003_la_politica_vigente_desde_el_mismo_instante_ya_aplica()
    {
        Assert.NotNull(ReglasDePrecioDeSucursal.Aplicable([Politica(-10m, 5m, desde: Hoy)], null, Hoy));
    }

    [Fact]
    public void AC_V2_03_dentro_de_la_politica_se_usa_el_precio_de_sucursal_con_origen_sucursal()
    {
        Assert.Equal((95.00m, "sucursal"), ReglasDePrecioDeSucursal.Resolver(100m, 95.00m, [Politica(-10m, 5m)], null, Hoy));
        // Los límites exactos entran.
        Assert.Equal((90.00m, "sucursal"), ReglasDePrecioDeSucursal.Resolver(100m, 90.00m, [Politica(-10m, 5m)], null, Hoy));
        Assert.Equal((105.00m, "sucursal"), ReglasDePrecioDeSucursal.Resolver(100m, 105.00m, [Politica(-10m, 5m)], null, Hoy));
    }

    [Fact]
    public void AC_V2_06_fuera_de_la_politica_vigente_o_sin_ella_se_usa_el_precio_de_empresa()
    {
        // La política cambió a -3 % .. +5 %: 95.00 queda fuera y rige el de la empresa (mutación 1 de IT-603).
        Assert.Equal((100m, "empresa"), ReglasDePrecioDeSucursal.Resolver(100m, 95.00m, [Politica(-3m, 5m)], null, Hoy));
        Assert.Equal((100m, "empresa"), ReglasDePrecioDeSucursal.Resolver(100m, 89.99m, [Politica(-10m, 5m)], null, Hoy));
        Assert.Equal((100m, "empresa"), ReglasDePrecioDeSucursal.Resolver(100m, 105.01m, [Politica(-10m, 5m)], null, Hoy));
        Assert.Equal((100m, "empresa"), ReglasDePrecioDeSucursal.Resolver(100m, 95.00m, [], null, Hoy));
        Assert.Equal((100m, "empresa"), ReglasDePrecioDeSucursal.Resolver(100m, 95.00m, [Politica(-10m, 5m, activa: false)], null, Hoy));
        Assert.Equal((100m, "empresa"), ReglasDePrecioDeSucursal.Resolver(100m, 95.00m, [Politica(-10m, 5m, desde: Hoy.AddDays(1))], null, Hoy));
        Assert.Equal((100m, "empresa"), ReglasDePrecioDeSucursal.Resolver(100m, null, [Politica(-10m, 5m)], null, Hoy));
    }

    [Fact]
    public void BR_CAT_003_la_resolucion_juzga_con_la_politica_de_la_categoria_y_el_precio_de_empresa_de_la_fecha()
    {
        // La de la categoría (-3 % .. +2 %) gana: 95.00 queda fuera aunque la de la lista lo admita.
        var politicas = new[] { Politica(-10m, 5m), Politica(-3m, 2m, Categoria) };
        Assert.Equal((100m, "empresa"), ReglasDePrecioDeSucursal.Resolver(100m, 95.00m, politicas, Categoria, Hoy));
        Assert.Equal((95.00m, "sucursal"), ReglasDePrecioDeSucursal.Resolver(100m, 95.00m, politicas, null, Hoy));
        // El rango se recalcula con el precio de empresa (§8): con 110.00, 95.00 cae bajo el mínimo de 99.00.
        Assert.Equal((110m, "empresa"), ReglasDePrecioDeSucursal.Resolver(110m, 95.00m, [Politica(-10m, 5m)], null, Hoy));
    }
}

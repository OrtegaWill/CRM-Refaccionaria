using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Aplicacion;
using Xunit;
using static Plataforma.Pruebas.Integracion.Inventarios.EscenarioExistenciaRed;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-457 (FR-VEN-006, SPEC-INV-003 §5.3, DEC-243): el faltante de VEN pregunta a INV por <c>IExistenciaEnRed</c> y muestra «hay / no hay en otra sucursal» con la fecha del corte, sin precio, costo ni
/// fecha prometida y sin la cantidad si falta el permiso. S1 tiene la pieza; el vendedor del faltante está en S2. Literales propios. Datos ficticios.
/// </summary>
public sealed class ExistenciaEnRedDeFaltantesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] PalabrasProhibidas = ["costo", "precio", "prometid", "entrega", "tiempo"];

    private async Task<(EscenarioDeSesion E, string Concepto, string Mostrador, string Gerente)> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (_, _, p) = await e.SembrarAsync();
        Assert.Equal(1, await e.PublicarS1Async());
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(Sobre((await e.EventosPublicadosAsync())[0].Texto))).Tipo);
        var mostrador = await e.UsuarioDeS2Async("mostrador", true, PermisosDeInventarios.ExistenciaConsultar);
        var gerente = await e.UsuarioDeS2Async("gerente", false, PermisosDeInventarios.ExistenciaConsultar, PermisosDeInventarios.ExistenciaConsultarRedCantidad);
        return (e, p, mostrador, gerente);
    }

    private static async Task<(FaltanteEnRed Respuesta, string Texto)> ConsultarAsync(EscenarioDeSesion e, string token, params Guid[] conceptos)
    {
        var r = await e.ComoAsync(token, async s => Resultado.Correcto(await s.GetRequiredService<ExistenciaEnRedDeFaltantes>().ConsultarAsync(conceptos, CancellationToken.None)));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        return (r.Valor, JsonSerializer.Serialize(r.Valor, RespuestasApi.OpcionesJson));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN_07_FR_VEN_006_el_faltante_dice_hay_en_otra_sucursal_con_la_fecha_del_corte_sin_cantidad_sin_el_permiso_y_sin_precio_costo_ni_fecha_prometida()
    {
        var (e, p, mostrador, _) = await PrepararAsync();
        using var _e = e;
        e.Reloj.Avanzar(TimeSpan.FromMinutes(7));

        var (r, texto) = await ConsultarAsync(e, mostrador, Guid.Parse(p));

        Assert.True(r.Consultada);
        var concepto = Assert.Single(r.Conceptos);
        Assert.True(concepto.HayEnOtraSucursal);
        var sucursal = Assert.Single(concepto.Sucursales);
        Assert.Equal(S1, sucursal.SucursalId);
        Assert.Equal(e.Reloj.Ahora.AddMinutes(-7), sucursal.FechaCorte);
        Assert.Equal("vigente", sucursal.EstadoDato);
        Assert.Null(sucursal.Cantidad);
        Assert.DoesNotContain("cantidad", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(S2.ToString(), texto, StringComparison.Ordinal);
        foreach (var palabra in PalabrasProhibidas)
        {
            Assert.DoesNotContain(palabra, texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN_07_FR_VEN_006_la_cantidad_exacta_solo_va_a_quien_tiene_inv_existencia_consultar_red_cantidad()
    {
        var (e, p, _, gerente) = await PrepararAsync();
        using var _e = e;

        var (r, texto) = await ConsultarAsync(e, gerente, Guid.Parse(p));

        Assert.Equal(5m, Assert.Single(Assert.Single(r.Conceptos).Sucursales).Cantidad);
        Assert.DoesNotContain("costo", texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN_07_FR_VEN_006_sin_existencia_en_otra_sucursal_dice_no_hay_y_la_propia_sucursal_no_cuenta_como_red()
    {
        var (e, p, mostrador, _) = await PrepararAsync();
        using var _e = e;
        var sinPublicar = Guid.NewGuid();

        var (desdeS2, _) = await ConsultarAsync(e, mostrador, Guid.Parse(p), sinPublicar);
        Assert.True(desdeS2.Consultada);
        Assert.True(desdeS2.Conceptos.Single(c => c.ConceptoId == Guid.Parse(p)).HayEnOtraSucursal);
        Assert.DoesNotContain(desdeS2.Conceptos, c => c.ConceptoId == sinPublicar && c.HayEnOtraSucursal);

        // El vendedor de S1 tiene la pieza en su propia sucursal: para él la red no tiene nada (S2 no publicó) y S1 no aparece como «otra».
        var s1 = await e.AdminAsync("vendedor-s1");
        var (desdeS1, _) = await ConsultarAsync(e, s1, Guid.Parse(p));
        Assert.True(desdeS1.Consultada);
        Assert.All(desdeS1.Conceptos, c => Assert.False(c.HayEnOtraSucursal));
        Assert.All(desdeS1.Conceptos, c => Assert.DoesNotContain(c.Sucursales, x => x.SucursalId == S1));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN_07_FR_VEN_006_sin_permiso_de_consultar_existencia_el_faltante_sigue_sin_dato_de_red_y_no_falla()
    {
        var (e, p, _, _) = await PrepararAsync();
        using var _e = e;
        var sinPermiso = await e.UsuarioDeS2Async("sin-permiso", false);

        var (r, _) = await ConsultarAsync(e, sinPermiso, Guid.Parse(p));

        Assert.False(r.Consultada);
        Assert.Empty(r.Conceptos);
    }
}

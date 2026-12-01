using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>
/// Evaluación de permisos con varias asignaciones y límites (SPEC-CORE-001 §6, punto 3, y §10; criterio 4 de IT-011). Función pura:
/// ninguna toca la base. Cada prueba lleva su regla para que un fallo diga qué se rompió.
/// </summary>
public sealed class PermisosPruebas
{
    private static readonly Guid Organizacion = Guid.Parse("00000000-0000-7000-8000-00000000f001");
    private static readonly Guid Empresa = Guid.Parse("00000000-0000-7000-8000-00000000f002");
    private static readonly Guid Sucursal = Guid.Parse("00000000-0000-7000-8000-00000000f003");
    private static readonly Guid OtraSucursal = Guid.Parse("00000000-0000-7000-8000-00000000f004");
    private static readonly Guid OtraEmpresa = Guid.Parse("00000000-0000-7000-8000-00000000f005");
    private static readonly UbicacionEvaluable Aqui = new(Sucursal, Empresa, Organizacion);

    private static AsignacionEvaluable Asignacion(TipoDeAlcance tipo, Guid alcance, Guid? empresaDelRol, params ConcesionDeRol[] concesiones) =>
        new(tipo, alcance, empresaDelRol, concesiones);

    private static ConcesionDeRol C(string permiso, decimal? limite = null) => new(permiso, limite);

    [Fact]
    public void SPEC_CORE_001_6_sin_asignaciones_no_hay_permisos()
    {
        Assert.Empty(EvaluadorDePermisos.Evaluar(Aqui, []).Concedidos);
    }

    [Fact]
    public void SPEC_CORE_001_6_la_union_de_las_asignaciones_que_cubren_la_sucursal_da_todos_sus_permisos()
    {
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui,
        [
            Asignacion(TipoDeAlcance.Sucursal, Sucursal, Empresa, C("ven.venta.crear"), C("ven.cotizacion.crear")),
            Asignacion(TipoDeAlcance.Empresa, Empresa, Empresa, C("cat.producto.consultar")),
            Asignacion(TipoDeAlcance.Organizacion, Organizacion, Empresa, C("rep.ventas.consultar")),
        ]);

        Assert.Equal(
            ["cat.producto.consultar", "rep.ventas.consultar", "ven.cotizacion.crear", "ven.venta.crear"],
            conjunto.Concedidos.Select(c => c.Permiso));
    }

    [Fact]
    public void SPEC_CORE_001_6_una_asignacion_a_otra_sucursal_o_a_otra_empresa_no_aporta_nada()
    {
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui,
        [
            Asignacion(TipoDeAlcance.Sucursal, OtraSucursal, Empresa, C("a.b.c")),
            Asignacion(TipoDeAlcance.Empresa, OtraEmpresa, OtraEmpresa, C("d.e.f")),
            Asignacion(TipoDeAlcance.Organizacion, Guid.NewGuid(), Empresa, C("g.h.i")),
        ]);

        Assert.Empty(conjunto.Concedidos);
    }

    [Fact]
    public void SPEC_CORE_001_6_con_un_limite_en_dos_roles_rige_el_mayor_sin_importar_el_orden()
    {
        var chica = Asignacion(TipoDeAlcance.Sucursal, Sucursal, Empresa, C("ven.descuento.manual", 5m));
        var grande = Asignacion(TipoDeAlcance.Empresa, Empresa, Empresa, C("ven.descuento.manual", 12.5m));
        var intermedia = Asignacion(TipoDeAlcance.Organizacion, Organizacion, Empresa, C("ven.descuento.manual", 8m));

        foreach (var orden in new[] { new[] { chica, grande, intermedia }, new[] { grande, intermedia, chica }, new[] { intermedia, chica, grande } })
        {
            Assert.Equal(12.5m, EvaluadorDePermisos.Evaluar(Aqui, orden).De("ven.descuento.manual")!.Limite);
        }
    }

    [Fact]
    public void SPEC_CORE_001_6_un_permiso_concedido_sin_limite_por_algun_rol_no_tiene_tope_aunque_otro_lo_limite()
    {
        var limitado = Asignacion(TipoDeAlcance.Sucursal, Sucursal, Empresa, C("ven.descuento.manual", 5m));
        var libre = Asignacion(TipoDeAlcance.Empresa, Empresa, Empresa, C("ven.descuento.manual"));

        var conjunto = EvaluadorDePermisos.Evaluar(Aqui, [limitado, libre]);
        var alReves = EvaluadorDePermisos.Evaluar(Aqui, [libre, limitado]);

        Assert.Null(conjunto.De("ven.descuento.manual")!.Limite);
        Assert.Null(alReves.De("ven.descuento.manual")!.Limite);
        Assert.True(conjunto.Tiene("ven.descuento.manual"));
    }

    [Fact]
    public void SPEC_CORE_001_6_el_limite_de_una_asignacion_que_no_cubre_la_sucursal_no_cuenta()
    {
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui,
        [
            Asignacion(TipoDeAlcance.Sucursal, Sucursal, Empresa, C("ven.descuento.manual", 5m)),
            Asignacion(TipoDeAlcance.Sucursal, OtraSucursal, Empresa, C("ven.descuento.manual", 50m)),
        ]);

        Assert.Equal(5m, conjunto.De("ven.descuento.manual")!.Limite);
    }

    [Fact]
    public void DEC_080_un_rol_de_otra_empresa_no_aporta_permisos_aunque_su_alcance_parezca_cubrir_la_sucursal()
    {
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui,
        [
            Asignacion(TipoDeAlcance.Sucursal, Sucursal, OtraEmpresa, C("core.usuario.administrar")),
            Asignacion(TipoDeAlcance.Organizacion, Organizacion, OtraEmpresa, C("core.rol.administrar")),
        ]);

        Assert.Empty(conjunto.Concedidos);
    }

    [Fact]
    public void DEC_080_un_rol_semilla_sin_empresa_no_aporta_permisos()
    {
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui, [Asignacion(TipoDeAlcance.Empresa, Empresa, null, C("core.usuario.administrar"))]);

        Assert.Empty(conjunto.Concedidos);
    }

    [Fact]
    public void SPEC_CORE_001_6_un_permiso_repetido_en_varios_roles_aparece_una_sola_vez()
    {
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui,
        [
            Asignacion(TipoDeAlcance.Sucursal, Sucursal, Empresa, C("a.b.c"), C("d.e.f")),
            Asignacion(TipoDeAlcance.Empresa, Empresa, Empresa, C("a.b.c")),
        ]);

        Assert.Equal(["a.b.c", "d.e.f"], conjunto.Concedidos.Select(c => c.Permiso));
        Assert.False(conjunto.Tiene("a.b"));
        Assert.Null(conjunto.De("x.y.z"));
    }

    [Fact]
    public void SPEC_CORE_001_6_el_mismo_rol_con_dos_alcances_que_cubren_no_duplica_ni_cambia_el_limite()
    {
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui,
        [
            Asignacion(TipoDeAlcance.Sucursal, Sucursal, Empresa, C("a.b.c", 3m)),
            Asignacion(TipoDeAlcance.Empresa, Empresa, Empresa, C("a.b.c", 3m)),
        ]);

        var unico = Assert.Single(conjunto.Concedidos);
        Assert.Equal(3m, unico.Limite);
    }

    [Theory]
    [InlineData(TipoDeAlcance.Sucursal)]
    [InlineData(TipoDeAlcance.Empresa)]
    [InlineData(TipoDeAlcance.Organizacion)]
    public void SPEC_CORE_001_6_cada_nivel_de_alcance_cubre_la_sucursal_cuando_el_identificador_es_el_suyo(TipoDeAlcance tipo)
    {
        var alcance = tipo switch
        {
            TipoDeAlcance.Sucursal => Sucursal,
            TipoDeAlcance.Empresa => Empresa,
            _ => Organizacion,
        };

        Assert.True(EvaluadorDePermisos.Cubre(Asignacion(tipo, alcance, Empresa), Aqui));
        // El identificador de otro nivel nunca cubre: una sucursal no se confunde con su empresa.
        Assert.False(EvaluadorDePermisos.Cubre(Asignacion(tipo, Guid.NewGuid(), Empresa), Aqui));
    }
}

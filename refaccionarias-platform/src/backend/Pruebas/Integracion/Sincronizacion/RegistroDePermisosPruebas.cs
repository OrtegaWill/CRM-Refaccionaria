using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// Registro de permisos por módulo (hueco 5 de SC-010; criterio 8 de IT-018): CORE da de alta o actualiza en <c>core_permiso</c> lo que
/// cada módulo declara, al arrancar, sin duplicar ni borrar. El permiso de SYN llega al rol semilla «Administrador de empresa».
/// </summary>
public sealed class RegistroDePermisosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Codigo = "syn.dispositivo.administrar";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    /// <summary>Arranca otro anfitrión sobre la misma base: aplica migraciones (ya aplicadas) y registra los permisos de nuevo.</summary>
    private static FabricaAnfitrion Reiniciar(string cadena) => new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
    {
        ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
        ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
    });

    private static async Task ArrancarAsync(FabricaAnfitrion fabrica)
    {
        using (fabrica)
        {
            using var cliente = fabrica.CreateClient();
            _ = await cliente.GetAsync("/api/v1/core/salud");
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_8_al_arrancar_el_permiso_de_SYN_queda_en_core_permiso_y_en_el_rol_semilla_de_administrador()
    {
        using var e = await EscenarioAsync();

        Assert.Equal(1, await e.ContarAsync("core_permiso", $"codigo = '{Codigo}' AND modulo = 'syn' AND admite_limite = 0"));
        Assert.Equal(1, await e.ContarAsync(
            "core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id JOIN core_permiso p ON p.id = rp.permiso_id",
            $"r.es_semilla = 1 AND r.nombre = 'Administrador de empresa' AND p.codigo = '{Codigo}' AND rp.limite IS NULL"));
        Assert.Equal(Transversales.EscenarioTransversal.PermisosDeLaSemilla.Count, await e.ContarAsync("core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id", "r.es_semilla = 1 AND r.nombre = 'Administrador de empresa'")); // todos los de los módulos registrados que traen el rol semilla (DEC-091)
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_8_arrancar_dos_veces_no_duplica_permisos_ni_concesiones_ni_cambia_sus_identificadores()
    {
        using var e = await EscenarioAsync();
        var antes = await e.VolcarAsync("core_permiso") + await e.VolcarAsync("core_rol_permiso");

        await ArrancarAsync(Reiniciar(e.Cadena));
        await ArrancarAsync(Reiniciar(e.Cadena));

        Assert.Equal(antes, await e.VolcarAsync("core_permiso") + await e.VolcarAsync("core_rol_permiso"));
        Assert.Equal(1, await e.ContarAsync("core_permiso", $"codigo = '{Codigo}'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_8_arrancar_actualiza_la_descripcion_declarada_y_nunca_borra_un_permiso_que_ya_no_se_declara()
    {
        using var e = await EscenarioAsync();
        await e.EjecutarAsync($"UPDATE core_permiso SET descripcion = 'cambiada a mano' WHERE codigo = '{Codigo}'");
        await e.SembrarPermisoDePruebaAsync("viejo.cosa.leer");

        await ArrancarAsync(Reiniciar(e.Cadena));

        Assert.Equal("Administrar las PC autorizadas de la sucursal", await e.ConsultarEscalarAsync<string>($"SELECT descripcion FROM core_permiso WHERE codigo = '{Codigo}'"));
        Assert.Equal(1, await e.ContarAsync("core_permiso", "codigo = 'viejo.cosa.leer'"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>($"SELECT version FROM core_permiso WHERE codigo = '{Codigo}'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_8_el_identificador_del_permiso_nuevo_sale_de_su_codigo_y_es_el_mismo_en_toda_base()
    {
        using var uno = await EscenarioAsync();
        using var dos = await EscenarioAsync();

        var a = await uno.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM core_permiso WHERE codigo = '{Codigo}'");
        var b = await dos.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM core_permiso WHERE codigo = '{Codigo}'");

        Assert.Equal(a, b);
        Assert.Equal("8", a[14..15]);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_8_los_permisos_de_core_sembrados_por_migracion_conservan_su_identificador_y_su_descripcion()
    {
        using var e = await EscenarioAsync();

        Assert.Equal(1, await e.ContarAsync("core_permiso", "codigo = 'core.rol.administrar' AND id = UUID_TO_BIN('00000000-0000-7000-8000-000000030003') AND version = 1"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_099_8_un_rol_con_el_permiso_de_SYN_no_se_asigna_a_una_sucursal_se_rechaza_con_422_y_con_alcance_de_empresa_si()
    {
        using var e = await EscenarioAsync();
        var (usuario, rol) = await e.CrearUsuarioConRolAsync("de-empresa", [Codigo]);
        var otro = await e.CrearUsuarioAsync("de-sucursal", alcance: null);

        var asignacion = await e.EnOperacionAsync(s => s.GetRequiredService<Plataforma.Core.Aplicacion.AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, otro.Id, rol.Id, Plataforma.Core.Dominio.TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId,
            SolicitanteDePrueba.Con([Codigo]), Plataforma.Core.Dominio.OrigenDelCambio.Anonimo, CancellationToken.None));

        Assert.False(asignacion.EsCorrecto);
        Assert.Equal("core.asignacion.permiso_exige_alcance_de_empresa", asignacion.Error!.Codigo);
        Assert.Contains(Codigo, asignacion.Error.Detalle[0].Mensaje, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("core_asignacion_rol", $"usuario_id = UUID_TO_BIN('{otro.Id}')"));
        var empresa = await e.ObtenerAsync("/api/v1/core/sesiones/permisos", await e.TokenDeAsync("de-empresa"));
        Assert.Contains(Codigo, empresa.Texto, StringComparison.Ordinal);
        Assert.NotEqual(Guid.Empty, usuario.Id);
    }
}

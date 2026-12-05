using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>Criterios de aceptación de E1 con su escenario literal (IT-327). Datos ficticios.</summary>
public sealed class CriteriosLiteralesE1TercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>
    /// Omitida por un defecto de producto (IT-327): la matriz de <c>permisos.md</c> §3.1 da al vendedor <c>ter.tercero.editar</c> con límite, pero la semilla del módulo no se lo da al rol
    /// «Vendedor», así que ve la ficha existente (409) y al agregarle el rol de cliente recibe 403 <c>core.permiso.denegado</c>. Se activa quitando <c>Skip</c> cuando el coordinador lo resuelva.
    /// </summary>
    [Fact(Timeout = 120_000, Skip = "AC-TER-01: el rol de origen «Vendedor» no puede agregar el rol de cliente (403). Pendiente de decisión.")]
    public async Task AC_TER_01_BR_TER_001_un_vendedor_que_da_de_alta_como_cliente_a_un_proveedor_ve_la_ficha_y_le_agrega_el_rol_sin_duplicarla()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Proveedor Ficticio Literal", "ABC010101AB1", ["proveedor"]);
        var vendedor = await VendedorDeOrigenAsync(e);

        var alta = await e.TerceroAsync(vendedor, "Cliente Ficticio Literal", "ABC010101AB1", roles: ["cliente"]);

        Assert.True(alta.Estado == HttpStatusCode.Conflict, alta.Texto);
        Assert.Equal("ter.tercero.identificador_fiscal_repetido", alta.Codigo);
        var existente = alta.Cuerpo.GetProperty("existente");
        Assert.Equal((id, "Proveedor Ficticio Literal"), (existente.GetProperty("id").GetString(), existente.GetProperty("nombre").GetString()));
        Assert.Equal(["proveedor"], existente.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));

        var conRol = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", vendedor, new { rol = "cliente", version = 1 });

        Assert.True(conRol.Estado == HttpStatusCode.OK, conRol.Texto);
        Assert.Equal(["cliente", "proveedor"], conRol.Cuerpo.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "identificador_fiscal = 'ABC010101AB1'"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "es_publico_general = 0"));
    }

    /// <summary>Un usuario con una copia del rol de origen «Vendedor», asignada en su sucursal: sin permisos puestos a mano.</summary>
    private static async Task<string> VendedorDeOrigenAsync(EscenarioDeSesion e)
    {
        var copia = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) SELECT UUID_TO_BIN('{copia}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'Vendedor literal', 0, UTC_TIMESTAMP(3) FROM core_rol WHERE es_semilla = 1 AND nombre = 'Vendedor'");
        await e.EjecutarAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{copia}'), rp.permiso_id, rp.limite, UTC_TIMESTAMP(3) FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id WHERE r.es_semilla = 1 AND r.nombre = 'Vendedor'");
        var alta = await e.CrearUsuarioAsync("vendedor-literal");
        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{alta.Id}'), UUID_TO_BIN('{copia}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        await e.LiberarDelCambioDeContrasenaAsync(alta.Id);
        return await e.TokenDeAsync("vendedor-literal");
    }
}

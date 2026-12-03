using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>IT-058 (DEC-163 punto 2): el rol de origen «Gerente de sucursal» autoriza recibir de más, en su sucursal. Datos ficticios.</summary>
public sealed class GerenteAutorizaRecepcionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static async Task<string> ConCopiaDeOrigenAsync(EscenarioDeSesion e, string usuario, string rol, Guid sucursal)
    {
        var copia = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) SELECT UUID_TO_BIN('{copia}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{rol} de {usuario}', 0, UTC_TIMESTAMP(3) FROM core_rol WHERE es_semilla = 1 AND nombre = '{rol}'");
        await e.EjecutarAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{copia}'), rp.permiso_id, rp.limite, UTC_TIMESTAMP(3) FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id WHERE r.es_semilla = 1 AND r.nombre = '{rol}'");
        var alta = await e.CrearUsuarioAsync(usuario);
        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{alta.Id}'), UUID_TO_BIN('{copia}'), 'sucursal', UUID_TO_BIN('{sucursal}'), UTC_TIMESTAMP(3))");
        await e.LiberarDelCambioDeContrasenaAsync(alta.Id);
        return await e.TokenDeAsync(usuario);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT058_1_2_el_gerente_de_su_sucursal_autoriza_recibir_de_mas_y_el_almacenista_y_el_comprador_no()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var gerente = await ConCopiaDeOrigenAsync(e, "gerente-it058", "Gerente de sucursal", EscenarioDeSesion.SucursalId);
        var almacenista = await ConCopiaDeOrigenAsync(e, "almacen-it058", "Almacenista", EscenarioDeSesion.SucursalId);
        var comprador = await ConCopiaDeOrigenAsync(e, "compra-it058", "Comprador", EscenarioDeSesion.SucursalId);
        var gerenteAjeno = await ConCopiaDeOrigenAsync(e, "gerente-ajeno-it058", "Gerente de sucursal", EscenarioDeSesion.OtraSucursalId);

        var (compra, linea) = await m.CompraAsync(10m, 5m, "FAC-G1");
        var rechazada = await m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 12m), "k-g1");
        Assert.Equal(HttpStatusCode.PreconditionRequired, rechazada.Estado);
        var solicitud = rechazada.Propiedad("solicitudId")!;

        foreach (var token in new[] { almacenista, comprador, gerenteAjeno })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", token, new { motivo = "Una caja traía más" })).Estado);
        }

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", gerente, new { motivo = "Una caja traía más" })).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT058_3_el_rol_de_origen_recupera_el_permiso_al_arrancar_sin_duplicar_ni_tocar_las_copias()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var gerente = "(SELECT id FROM core_rol WHERE es_semilla = 1 AND nombre = 'Gerente de sucursal')";
        var permiso = "(SELECT id FROM core_permiso WHERE codigo = 'com.recepcion.autorizar')";
        Assert.Equal(1, await e.ContarAsync("core_rol_permiso", $"rol_id = {gerente} AND permiso_id = {permiso}"));

        // Instalación existente: el permiso no estaba en el rol de origen y una copia del administrador no lo traía.
        await e.EjecutarAsync($"DELETE FROM core_rol_permiso WHERE rol_id = {gerente} AND permiso_id = {permiso}");
        var copia = Guid.CreateVersion7();
        await e.EjecutarAsync($"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN('{copia}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'Gerente de sucursal', 0, UTC_TIMESTAMP(3))");
        var copias = await e.VolcarAsync("core_rol");

        for (var i = 0; i < 2; i++)
        {
            using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = e.Cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            });
            using var cliente = fabrica.CreateClient();
            _ = await cliente.GetAsync("/api/v1/core/salud");
        }

        Assert.Equal(1, await e.ContarAsync("core_rol_permiso", $"rol_id = {gerente} AND permiso_id = {permiso}"));
        Assert.Equal(0, await e.ContarAsync("core_rol_permiso", $"rol_id = UUID_TO_BIN('{copia}')"));
        Assert.Equal(copias, await e.VolcarAsync("core_rol"));
        Assert.Equal(2, await e.ContarAsync("core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id JOIN core_permiso p ON p.id = rp.permiso_id", "r.es_semilla = 1 AND p.codigo = 'com.recepcion.autorizar'"));
    }
}

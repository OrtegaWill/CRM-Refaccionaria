using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>DEC-219 H-28 A (IT-366): el rol «cliente» se agrega con <c>ter.tercero.crear</c>; los demás roles y quitar roles siguen con <c>ter.tercero.editar</c>. Datos ficticios.</summary>
public sealed class RolClienteDeTerceroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task DEC_219_H28_con_crear_sin_editar_solo_se_agrega_el_rol_cliente_y_no_se_quita_ninguno()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Proveedor Ficticio Uno", roles: ["proveedor"]);
        var alta = await e.UsuarioAsync("alta", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroCrear);
        var ruta = $"/api/v1/ter/terceros/{id}/roles";

        var prospecto = await e.PublicarAsync(ruta, alta, new { rol = "prospecto", version = 1 });
        var invalido = await e.PublicarAsync(ruta, alta, new { rol = "Cliente", version = 1 });
        var sinRol = await e.PublicarAsync(ruta, alta, new { version = 1 });
        var quitar = await e.EliminarAsync(ruta + "/proveedor?version=1", alta);

        Assert.All([prospecto, invalido, sinRol, quitar], r => Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, r.Codigo)));
        Assert.Equal(1, await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'ter_tercero' AND accion IN ('rol_alta', 'rol_baja')"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.actualizado'"));

        var vieja = await e.PublicarAsync(ruta, alta, new { rol = "cliente", version = 7 });
        var clave = ("Idempotency-Key", "it366-rol-cliente");
        var cliente = await e.EnviarAsync(HttpMethod.Post, ruta, alta, new { rol = "cliente", version = 1 }, cabeceras: clave);
        var repetida = await e.EnviarAsync(HttpMethod.Post, ruta, alta, new { rol = "cliente", version = 1 }, cabeceras: clave);

        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));
        Assert.True(cliente.Estado == HttpStatusCode.OK, cliente.Texto);
        Assert.Equal(["cliente", "proveedor"], cliente.Cuerpo.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal((HttpStatusCode.OK, cliente.Texto), (repetida.Estado, repetida.Texto));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ter_tercero' AND accion = 'rol_alta'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.actualizado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_219_H28_sin_crear_no_se_agrega_el_rol_cliente_y_editar_conserva_los_demas_roles()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Proveedor Ficticio Dos", roles: ["proveedor"]);
        var consulta = await e.UsuarioAsync("consulta", PermisosDeTerceros.TerceroConsultar);
        var editor = await e.UsuarioAsync("editor", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroEditar);
        var ruta = $"/api/v1/ter/terceros/{id}/roles";

        var sinNada = await e.PublicarAsync(ruta, consulta, new { rol = "cliente", version = 1 });
        var soloEditar = await e.PublicarAsync(ruta, editor, new { rol = "cliente", version = 1 });
        var prospecto = await e.PublicarAsync(ruta, editor, new { rol = "prospecto", version = 1 });
        var quitado = await e.EliminarAsync(ruta + "/prospecto?version=2", editor);

        Assert.All([sinNada, soloEditar], r => Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, r.Codigo)));
        Assert.True(prospecto.Estado == HttpStatusCode.OK, prospecto.Texto);
        Assert.True(quitado.Estado == HttpStatusCode.OK, quitado.Texto);
        Assert.Equal(["proveedor"], quitado.Cuerpo.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_con_crear_agregar_el_rol_cliente_a_un_tercero_de_otra_empresa_responde_404()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var alta = await e.UsuarioAsync("alta", PermisosDeTerceros.TerceroCrear);
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Ajeno', 'activo', 'ajeno', UTC_TIMESTAMP(3))");

        var respuesta = await e.PublicarAsync($"/api/v1/ter/terceros/{ajeno}/roles", alta, new { rol = "cliente", version = 1 });

        Assert.Equal(HttpStatusCode.NotFound, respuesta.Estado);
        Assert.Equal(0, await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{ajeno}')"));
    }
}

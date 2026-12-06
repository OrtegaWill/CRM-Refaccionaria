using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>DEC-219 H-29 A (IT-383, SPEC-TER-001 §5.2, provisional): el permiso limitado <c>ter.tercero.editar_contacto</c> escribe solo contactos y direcciones. Datos ficticios.</summary>
public sealed class PermisoLimitadoDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task H29_con_el_permiso_limitado_se_editan_contactos_y_direcciones_y_nada_mas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Cliente Ficticio Uno", roles: ["cliente"]);
        var limitado = await e.UsuarioAsync("limitado", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroEditarContacto);
        var ruta = $"/api/v1/ter/terceros/{id}";

        var contacto = await e.PublicarAsync($"{ruta}/contactos", limitado, new { nombre = "Ana", telefono = "5550001111" });
        var corregido = await e.ReemplazarAsync($"{ruta}/contactos/{contacto.Propiedad("id")}", limitado, new { telefono = "5550002222", version = 1 });
        var direccion = await e.PublicarAsync($"{ruta}/direcciones", limitado, new { tipo = "entrega", calle = "Calle Ficticia" });
        var dirCorregida = await e.ReemplazarAsync($"{ruta}/direcciones/{direccion.Propiedad("id")}", limitado, new { calle = "Otra Calle", version = 1 });
        var baja = await e.EliminarAsync($"{ruta}/contactos/{contacto.Propiedad("id")}?version=2", limitado);

        Assert.Equal(HttpStatusCode.Created, contacto.Estado);
        Assert.True(corregido.Estado == HttpStatusCode.OK, corregido.Texto);
        Assert.Equal(HttpStatusCode.Created, direccion.Estado);
        Assert.True(dirCorregida.Estado == HttpStatusCode.OK, dirCorregida.Texto);
        Assert.True((int)baja.Estado is 200 or 204, baja.Texto);

        // Lo demás sigue cerrado (BR-TER, H-29: sin condiciones, crédito, roles ni estado).
        var tercero = await e.ReemplazarAsync(ruta, limitado, new { nombre = "Cambiado", version = 1 });
        var roles = await e.PublicarAsync($"{ruta}/roles", limitado, new { rol = "proveedor", version = 1 });
        var quitarRol = await e.EliminarAsync($"{ruta}/roles/cliente?version=1", limitado);
        var condiciones = await e.ReemplazarAsync($"{ruta}/condiciones", limitado, new { cliente = new { }, motivo = "x" });
        var inactivar = await e.PublicarAsync($"{ruta}/inactivar", limitado, new { version = 1, motivo = "x" });
        var bloquear = await e.PublicarAsync($"{ruta}/bloquear", limitado, new { version = 1, motivo = "x" });
        Assert.All([tercero, roles, quitarRol, condiciones, inactivar, bloquear], r => Assert.Equal(HttpStatusCode.Forbidden, r.Estado));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{id}') AND nombre = 'Cliente Ficticio Uno' AND estado = 'activo'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task H29_quien_solo_tiene_editar_conserva_la_escritura_de_contactos_y_direcciones()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Cliente Ficticio Cuatro", roles: ["cliente"]);
        var editor = await e.UsuarioAsync("editor", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroEditar);
        var ruta = $"/api/v1/ter/terceros/{id}";

        var contacto = await e.PublicarAsync($"{ruta}/contactos", editor, new { nombre = "Ana", telefono = "5550004444" });
        var corregido = await e.ReemplazarAsync($"{ruta}/contactos/{contacto.Propiedad("id")}", editor, new { telefono = "5550005555", version = 1 });
        var direccion = await e.PublicarAsync($"{ruta}/direcciones", editor, new { tipo = "entrega", calle = "Calle Ficticia" });
        var dirCorregida = await e.ReemplazarAsync($"{ruta}/direcciones/{direccion.Propiedad("id")}", editor, new { calle = "Otra Calle", version = 1 });
        var bajaDireccion = await e.EliminarAsync($"{ruta}/direcciones/{direccion.Propiedad("id")}?version=2", editor);
        var bajaContacto = await e.EliminarAsync($"{ruta}/contactos/{contacto.Propiedad("id")}?version=2", editor);

        Assert.Equal(HttpStatusCode.Created, contacto.Estado);
        Assert.Equal(HttpStatusCode.Created, direccion.Estado);
        Assert.All([corregido, dirCorregida], r => Assert.True(r.Estado == HttpStatusCode.OK, r.Texto));
        Assert.All([bajaDireccion, bajaContacto], r => Assert.True((int)r.Estado is 200 or 204, r.Texto));
    }

    [Fact(Timeout = 120_000)]
    public async Task H29_sin_ninguno_de_los_dos_permisos_es_403_y_no_escribe_ni_deja_bitacora_ni_evento()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Cliente Ficticio Dos", roles: ["cliente"]);
        var consulta = await e.UsuarioAsync("consulta", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroCrear);
        var antesBitacora = await e.ContarAsync("core_bitacora", "1 = 1");
        var antesEventos = await e.ContarAsync("syn_bandeja_salida", "1 = 1");

        var contacto = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/contactos", consulta, new { nombre = "Ana" });
        var direccion = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/direcciones", consulta, new { tipo = "entrega", calle = "Calle" });

        Assert.All([contacto, direccion], r => Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, r.Codigo)));
        Assert.Equal(0, await e.ContarAsync("ter_contacto", "1 = 1"));
        Assert.Equal(0, await e.ContarAsync("ter_direccion", "1 = 1"));
        Assert.Equal(antesBitacora, await e.ContarAsync("core_bitacora", "1 = 1"));
        Assert.Equal(antesEventos, await e.ContarAsync("syn_bandeja_salida", "1 = 1"));
    }

    [Fact(Timeout = 120_000)]
    public async Task H29_el_permiso_limitado_deja_bitacora_y_evento_una_sola_vez_con_la_misma_clave_y_no_cruza_empresas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Cliente Ficticio Tres", roles: ["cliente"]);
        var limitado = await e.UsuarioAsync("limitado", PermisosDeTerceros.TerceroEditarContacto);
        var eventos = await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.actualizado'");
        var clave = ("Idempotency-Key", "it383-contacto");
        var ruta = $"/api/v1/ter/terceros/{id}/contactos";

        var primera = await e.EnviarAsync(HttpMethod.Post, ruta, limitado, new { nombre = "Beto", telefono = "5550003333" }, cabeceras: clave);
        var repetida = await e.EnviarAsync(HttpMethod.Post, ruta, limitado, new { nombre = "Beto", telefono = "5550003333" }, cabeceras: clave);

        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        Assert.Equal((primera.Estado, primera.Texto), (repetida.Estado, repetida.Texto));
        Assert.Equal(1, await e.ContarAsync("ter_contacto", "nombre = 'Beto'"));
        Assert.Equal(eventos + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.actualizado'"));

        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Ajeno', 'activo', 'ajeno', UTC_TIMESTAMP(3))");
        var otra = await e.PublicarAsync($"/api/v1/ter/terceros/{ajeno}/contactos", limitado, new { nombre = "Intruso" });
        Assert.Equal(HttpStatusCode.NotFound, otra.Estado);
    }
}

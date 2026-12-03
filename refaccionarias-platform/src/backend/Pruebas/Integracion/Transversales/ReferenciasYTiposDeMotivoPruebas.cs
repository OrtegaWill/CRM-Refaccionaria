using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-062 (SPEC-CORE-002 §5.1 y §7): los parámetros que apuntan a un registro se eligen por nombre y se validan en el módulo dueño; los tipos de
/// motivo salen de lo que declaran los módulos. Los nombres de campo y los códigos de error van escritos aquí (L4). Datos ficticios.
/// </summary>
public sealed class ReferenciasYTiposDeMotivoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Almacen = "ven.almacen_venta";
    private const string Lista = "ven.lista_precio_por_omision";
    private const string Devueltos = "ven.almacen_no_vendible";
    private const string Danados = "com.almacen_danados";
    private const string Invalida = "core.parametro.referencia_invalida";
    private const string TipoNoDeclarado = "core.catalogo.tipo_no_declarado";

    private async Task<(EscenarioDeSesion E, string Admin, string Almacen, string Lista)> TiendaAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await EscenarioCatalogo.UsuarioAsync(e, "admin", EscenarioVentas.Todos);
        var almacen = await e.AlmacenAsync(admin);
        var lista = await e.ListaAsync(admin);
        return (e, admin, almacen, lista);
    }

    private static Task<RespuestaHttp> Poner(EscenarioDeSesion e, string token, string codigo, string nivel, object? valor) =>
        e.ReemplazarAsync("/api/v1/core/parametros/" + codigo, token, new { nivel, valor });

    [Fact(Timeout = 180_000)]
    public async Task AC_IT062_3_un_almacen_o_una_lista_que_existe_se_guarda_y_la_definicion_declara_a_que_se_refiere()
    {
        var (e, admin, almacen, lista) = await TiendaAsync();
        using var _e = e;

        Assert.Equal(HttpStatusCode.OK, (await Poner(e, admin, Almacen, "sucursal", almacen)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await Poner(e, admin, Lista, "empresa", lista)).Estado);

        var todos = (await e.ObtenerAsync("/api/v1/core/parametros?modulo=ven", admin)).Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal("inv.almacen", todos.Single(p => p.GetProperty("codigo").GetString() == Almacen).GetProperty("referencia").GetString());
        Assert.Equal("cat.lista_precio", todos.Single(p => p.GetProperty("codigo").GetString() == Lista).GetProperty("referencia").GetString());
        Assert.Equal(JsonValueKind.Null, todos.First(p => p.GetProperty("codigo").GetString() == "ven.cotizacion_vigencia_dias").GetProperty("referencia").ValueKind);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT062_3_un_registro_que_no_existe_esta_inactivo_o_es_de_otra_empresa_se_rechaza_y_no_se_guarda()
    {
        var (e, admin, almacen, lista) = await TiendaAsync();
        using var _e = e;
        var ajeno = Guid.CreateVersion7();
        var listaAjena = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), 'AJENO', 'Almacén ajeno', 'vendible', 1, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, incluye_impuesto, activa, creado_en) VALUES "
            + $"(UUID_TO_BIN('{listaAjena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'AJENA', 'Lista ajena', (SELECT id FROM core_moneda LIMIT 1), 1, 1, UTC_TIMESTAMP(3))");

        foreach (var valor in new object[] { Guid.CreateVersion7().ToString(), ajeno.ToString(), "no-es-un-identificador", listaAjena.ToString(), lista })
        {
            var r = await Poner(e, admin, Almacen, "sucursal", valor);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal(Invalida, r.Codigo);
        }

        foreach (var valor in new[] { Guid.CreateVersion7().ToString(), listaAjena.ToString(), almacen })
        {
            var r = await Poner(e, admin, Lista, "empresa", valor);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal(Invalida, r.Codigo);
        }

        // Un almacén desactivado ya no es una opción válida.
        await e.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{almacen}')");
        Assert.Equal(Invalida, (await Poner(e, admin, Almacen, "sucursal", almacen)).Codigo);
        Assert.Equal(0, await e.ContarAsync("core_parametro_valor", "valor <> ''"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT062_3_el_almacen_de_venta_solo_admite_vendibles_y_los_de_devueltos_y_danados_solo_no_vendibles()
    {
        var (e, admin, vendible, _) = await TiendaAsync();
        using var _e = e;
        var noVendible = await e.AlmacenAsync(admin, "MERMA", "noVendible");
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), 'AJENO', 'Almacén ajeno', 'no_vendible', 1, UTC_TIMESTAMP(3))");

        var rechazado = await Poner(e, admin, Almacen, "sucursal", noVendible);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazado.Estado);
        Assert.Equal(Invalida, rechazado.Codigo);
        Assert.Equal(vendible, Assert.Single(await OpcionesAsync(e, admin, Almacen)));

        var todos = (await e.ObtenerAsync("/api/v1/core/parametros?modulo=com", admin)).Cuerpo.GetProperty("datos").EnumerateArray()
            .Concat((await e.ObtenerAsync("/api/v1/core/parametros?modulo=ven", admin)).Cuerpo.GetProperty("datos").EnumerateArray()).ToList();
        foreach (var codigo in new[] { Devueltos, Danados })
        {
            var definicion = todos.Single(p => p.GetProperty("codigo").GetString() == codigo);
            Assert.Equal("inv.almacen_no_vendible", definicion.GetProperty("referencia").GetString());
            Assert.DoesNotContain("Identificador", definicion.GetProperty("descripcion").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(noVendible, Assert.Single(await OpcionesAsync(e, admin, codigo)));

            foreach (var valor in new[] { vendible, ajeno.ToString(), Guid.CreateVersion7().ToString(), "no-es-un-identificador" })
            {
                var r = await Poner(e, admin, codigo, "sucursal", valor);
                Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
                Assert.Equal(Invalida, r.Codigo);
            }

            Assert.Equal(HttpStatusCode.OK, (await Poner(e, admin, codigo, "sucursal", noVendible)).Estado);
        }

        // Desactivado ya no se puede elegir.
        await e.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{noVendible}')");
        foreach (var codigo in new[] { Devueltos, Danados })
        {
            Assert.Empty(await OpcionesAsync(e, admin, codigo));
            Assert.Equal(Invalida, (await Poner(e, admin, codigo, "sucursal", noVendible)).Codigo);
        }
    }

    private static async Task<List<string?>> OpcionesAsync(EscenarioDeSesion e, string token, string codigo) =>
        [.. (await e.ObtenerAsync($"/api/v1/core/parametros/{codigo}/opciones?nivel=sucursal", token)).Cuerpo.GetProperty("datos").EnumerateArray()
            .Select(o => o.GetProperty("id").GetString())];

    [Fact(Timeout = 180_000)]
    public async Task AC_IT062_2_las_opciones_de_un_parametro_de_referencia_traen_nombres_y_un_parametro_comun_no_trae_ninguna()
    {
        var (e, admin, almacen, lista) = await TiendaAsync();
        using var _e = e;
        var a = (await e.ObtenerAsync($"/api/v1/core/parametros/{Almacen}/opciones?nivel=sucursal", admin)).Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(almacen, Assert.Single(a).GetProperty("id").GetString());
        Assert.Equal("Almacén PRINCIPAL (PRINCIPAL)", a[0].GetProperty("nombre").GetString());
        var l = (await e.ObtenerAsync($"/api/v1/core/parametros/{Lista}/opciones?nivel=empresa", admin)).Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(lista, Assert.Single(l).GetProperty("id").GetString());
        Assert.Empty((await e.ObtenerAsync("/api/v1/core/parametros/ven.cotizacion_vigencia_dias/opciones", admin)).Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync("/api/v1/core/parametros/no.existe/opciones", admin)).Estado);
        var sinPermiso = await EscenarioCatalogo.UsuarioAsync(e, "sin-permiso", "inv.existencia.consultar");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/core/parametros/{Almacen}/opciones", sinPermiso)).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT062_4_los_tipos_de_motivo_salen_de_lo_que_declaran_los_modulos_y_uno_que_nadie_declara_se_rechaza()
    {
        var (e, admin, _, _) = await TiendaAsync();
        using var _e = e;
        var tipos = (await e.ObtenerAsync("/api/v1/core/tipos-de-motivo", admin)).Cuerpo.GetProperty("datos").EnumerateArray()
            .ToDictionary(t => t.GetProperty("clave").GetString()!, t => t.GetProperty("nombre").GetString());
        Assert.Equal("Cancelación de venta", tipos["cancelacionVenta"]);
        Assert.Equal("Devolución de venta", tipos["devolucionVenta"]);
        Assert.Equal("Ajuste de inventario", tipos["inventario"]);
        Assert.Equal("Movimiento de caja", tipos["movimientoCaja"]);

        var malo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "RARO", descripcion = "Tipo inventado", tipo = "tipoQueNadieDeclara" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, malo.Estado);
        Assert.Equal(TipoNoDeclarado, malo.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_motivo", "clave = 'RARO'"));

        var bueno = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "CAN", descripcion = "Error de captura", tipo = "cancelacionVenta" });
        Assert.Equal(HttpStatusCode.Created, bueno.Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT062_4_un_motivo_que_ya_existe_con_un_tipo_que_hoy_nadie_declara_se_conserva_y_se_puede_editar_sin_cambiarle_el_tipo()
    {
        var (e, admin, _, _) = await TiendaAsync();
        using var _e = e;
        var id = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'VIEJO', 'Motivo anterior', 'tipoAnterior', 1, UTC_TIMESTAMP(3))");
        var ok = await e.ReemplazarAsync($"/api/v1/core/catalogos/motivos/{id}", admin, new { clave = "VIEJO", descripcion = "Motivo anterior, renombrado", tipo = "tipoAnterior", activo = true, version = 1 });
        Assert.Equal(HttpStatusCode.OK, ok.Estado);
        var cambia = await e.ReemplazarAsync($"/api/v1/core/catalogos/motivos/{id}", admin, new { clave = "VIEJO", descripcion = "Motivo anterior", tipo = "otroInventado", activo = true, version = 2 });
        Assert.Equal(TipoNoDeclarado, cambia.Codigo);
    }
}

/// <summary>Declara el tipo «cancelacion» que usan las pruebas de catálogos de CORE, donde ningún módulo real está presente.</summary>
internal sealed class TiposDeMotivoDePruebaDeCore : Plataforma.Core.Contratos.IDeclaraTiposDeMotivo
{
    public IReadOnlyList<Plataforma.Core.Contratos.TipoDeMotivoDeclarado> Tipos { get; } = [new("cancelacion", "Cancelación de prueba")];
}

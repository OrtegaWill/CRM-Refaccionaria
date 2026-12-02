using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// Direcciones de un tercero y el borrado de datos con <c>null</c> (SPEC-TER-001 §5.1; FR-TER-004): la interfaz manda <c>null</c> para vaciar un dato y
/// el servidor lo respeta, mientras un campo ausente no cambia.
/// </summary>
public sealed class DireccionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task FR_TER_004_las_direcciones_se_crean_editan_con_null_listan_paginadas_y_se_dan_de_baja_con_la_version()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Cliente con direcciones");
        var ruta = $"/api/v1/ter/terceros/{id}/direcciones";

        var fiscal = await e.PublicarAsync(ruta, admin, new { tipo = "fiscal", calle = "Calle 1", numeroExterior = "10", colonia = "Centro", municipio = "Oaxaca", estado = "Oaxaca", codigoPostal = "68000", pais = "México" });
        var entrega = await e.PublicarAsync(ruta, admin, new { tipo = "entrega", calle = "Calle 2" });
        var otraEntrega = await e.PublicarAsync(ruta, admin, new { tipo = "entrega", calle = "Calle 3" });
        var sinTipo = await e.PublicarAsync(ruta, admin, new { calle = "x" });
        var idFiscal = fiscal.Propiedad("id");

        Assert.Equal(HttpStatusCode.Created, fiscal.Estado);
        Assert.Equal("Centro", fiscal.Propiedad("colonia"));
        Assert.Equal(HttpStatusCode.Created, otraEntrega.Estado); // se admiten varias por tipo
        Assert.Equal("ter.direccion.tipo_no_valido", sinTipo.Codigo);

        var editada = await e.ReemplazarAsync($"{ruta}/{idFiscal}", admin, new { calle = (string?)null, numeroInterior = "B", version = 1 });
        Assert.Equal(HttpStatusCode.OK, editada.Estado);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, editada.Cuerpo.GetProperty("calle").ValueKind); // null explícito: se borra
        Assert.Equal("Centro", editada.Propiedad("colonia")); // ausente: no cambia
        Assert.Equal("B", editada.Propiedad("numeroInterior"));
        Assert.Equal(2, editada.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("ter.direccion.tipo_no_valido", (await e.ReemplazarAsync($"{ruta}/{idFiscal}", admin, new { tipo = "casa", version = 2 })).Codigo);
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync($"{ruta}/{idFiscal}", admin, new { calle = "Y", version = 1 })).Codigo);

        var pagina = await e.ObtenerAsync(ruta + "?pagina=1&tamano=2", admin);
        Assert.Equal(3, pagina.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, pagina.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(2, pagina.Cuerpo.GetProperty("tamano").GetInt32());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.EliminarAsync($"{ruta}/{idFiscal}", admin)).Estado); // sin ?version=
        Assert.Equal(HttpStatusCode.Conflict, (await e.EliminarAsync($"{ruta}/{idFiscal}?version=1", admin)).Estado);
        Assert.Equal(HttpStatusCode.NoContent, (await e.EliminarAsync($"{ruta}/{idFiscal}?version=2", admin)).Estado);
        Assert.Equal(2, (await e.ObtenerAsync(ruta + "?activo=true", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync(ruta + "?activo=false", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ter_direccion' AND accion = 'baja'"));
        Assert.NotNull(entrega.Propiedad("id"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_las_direcciones_de_un_tercero_de_otra_empresa_responden_404()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ajeno = Guid.NewGuid();
        var direccion = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Ajeno', 'activo', 'ajeno', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO ter_direccion (id, empresa_id, tercero_id, tipo, creado_en) "
            + $"VALUES (UUID_TO_BIN('{direccion}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{ajeno}'), 'fiscal', UTC_TIMESTAMP(3))");
        var ruta = $"/api/v1/ter/terceros/{ajeno}/direcciones";

        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(ruta, admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync(ruta, admin, new { tipo = "fiscal" })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"{ruta}/{direccion}", admin, new { calle = "x", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.EliminarAsync($"{ruta}/{direccion}?version=1", admin)).Estado);
        var propio = await e.TerceroOkAsync(admin, "Propio");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/ter/terceros/{propio}/direcciones/{direccion}", admin, new { calle = "x", version = 1 })).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_TER_el_null_explicito_borra_el_dato_del_tercero_del_contacto_y_del_concepto_y_el_campo_ausente_no_lo_toca()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var clasificacion = (await e.PublicarAsync("/api/v1/ter/clasificaciones", admin, new { clave = "C1", nombre = "Clase" })).Propiedad("id");
        var creado = await e.PublicarAsync("/api/v1/ter/terceros", admin, new { tipoPersona = "moral", nombre = "Con todo", nombreComercial = "Comercial", identificadorFiscal = "NUL010101AA1", clasificacionId = clasificacion, confirmaDistinto = true });
        var id = creado.Propiedad("id");

        var cambiado = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}", admin, new { nombreComercial = (string?)null, identificadorFiscal = (string?)null, clasificacionId = (string?)null, version = 1 });

        Assert.Equal(HttpStatusCode.OK, cambiado.Estado);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cambiado.Cuerpo.GetProperty("nombreComercial").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cambiado.Cuerpo.GetProperty("identificadorFiscal").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cambiado.Cuerpo.GetProperty("clasificacionId").ValueKind);
        Assert.Equal("Con todo", cambiado.Propiedad("nombre"));
        Assert.Equal(HttpStatusCode.Created, (await e.TerceroAsync(admin, "Otro con el identificador libre", "NUL010101AA1")).Estado);
        var intacto = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}", admin, new { nombre = "Con todo y renombrado", version = 2 });
        Assert.Equal("Con todo y renombrado", intacto.Propiedad("nombre"));

        var contacto = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/contactos", admin, new { nombre = "Ana", puesto = "Compras", telefono = "123", correo = "ana@ejemplo.invalid" });
        var sinPuesto = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}/contactos/{contacto.Propiedad("id")}", admin, new { puesto = (string?)null, version = 1 });
        Assert.Equal(System.Text.Json.JsonValueKind.Null, sinPuesto.Cuerpo.GetProperty("puesto").ValueKind);
        Assert.Equal("123", sinPuesto.Propiedad("telefono"));
        var sinMedios = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}/contactos/{contacto.Propiedad("id")}", admin, new { telefono = (string?)null, correo = (string?)null, version = 2 });
        Assert.Equal("ter.contacto.sin_medio", sinMedios.Codigo);

        var cat = await EscenarioCatalogo.UsuarioAsync(e, "cat");
        var unidad = await e.UnidadAsync(cat);
        var categoria = (await e.PublicarAsync("/api/v1/cat/categorias", cat, new { clave = "CAT", nombre = "Categoría" })).Propiedad("id");
        var concepto = await e.ConceptoAsync(cat, unidad, "NUL-1", costo: 10m, extra: new { descripcion = "Texto", categoriaId = categoria });
        var limpio = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{concepto.Propiedad("id")}", cat, new { descripcion = (string?)null, categoriaId = (string?)null, version = 1 });
        Assert.Equal(System.Text.Json.JsonValueKind.Null, limpio.Cuerpo.GetProperty("descripcion").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, limpio.Cuerpo.GetProperty("categoriaId").ValueKind);
        Assert.Equal(10m, limpio.Cuerpo.GetProperty("costoReferencia").GetDecimal());
    }
}

using System.Net;
using System.Net.Http.Headers;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// SPEC-CORE-002 §5.1, DEC-125 puntos 4 y 3 (IT-028): imágenes del concepto (<c>cat_concepto</c>) y documentos del tercero (<c>ter_tercero</c>) con el permiso
/// de su módulo, y el 404 de una entidad que no existe o es de otra empresa al subir, listar y descargar (BR-CORE-001).
/// </summary>
public sealed class ArchivosDeCatalogoYTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private readonly string _carpeta = Directory.CreateTempSubdirectory("plataforma-archivos-it028-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private Task<EscenarioDeSesion> EscenarioAsync() =>
        EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600", ["Plataforma:Archivos:Ruta"] = _carpeta });

    private static async Task<string> UsuarioAsync(EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos);
        return await e.TokenDeAsync(nombre);
    }

    private static HttpRequestMessage Peticion(HttpMethod metodo, string ruta, string token, HttpContent? contenido = null)
    {
        var p = new HttpRequestMessage(metodo, ruta) { Content = contenido };
        p.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        p.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return p;
    }

    private static async Task<RespuestaHttp> Subir(EscenarioDeSesion e, string token, string entidad, string entidadId)
    {
        using var formulario = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(Png);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        formulario.Add(archivo, "archivo", "foto.png");
        formulario.Add(new StringContent(entidad), "entidad");
        formulario.Add(new StringContent(entidadId), "entidadId");
        using var peticion = Peticion(HttpMethod.Post, "/api/v1/core/archivos", token, formulario);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, respuesta.Content.Headers.ContentType?.MediaType == "application/json" ? System.Text.Json.JsonElement.Parse(texto) : null, respuesta);
    }

    private static async Task<HttpStatusCode> Descargar(EscenarioDeSesion e, string token, string id)
    {
        using var peticion = Peticion(HttpMethod.Get, $"/api/v1/core/archivos/{id}", token);
        return (await e.Cliente.SendAsync(peticion)).StatusCode;
    }

    private static Task<RespuestaHttp> Listar(EscenarioDeSesion e, string token, string entidad, string entidadId) =>
        e.ObtenerAsync($"/api/v1/core/archivos?entidad={entidad}&entidadId={entidadId}", token);

    [Fact(Timeout = 180_000)]
    public async Task AC_IT028_4_la_imagen_de_un_concepto_se_sube_con_administrar_se_ve_con_consultar_y_el_ajeno_responde_404()
    {
        using var e = await EscenarioAsync();
        var admin = await UsuarioAsync(e, "admin", [.. EscenarioCatalogo.TodosLosPermisos]);
        var lector = await UsuarioAsync(e, "lector", PermisosDeCatalogo.ProductoConsultar);
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "IMG-1");
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('" + ajeno + "'), UUID_TO_BIN('" + EscenarioDeSesion.OtraEmpresaId + "'), 'X', 'Otra', UTC_TIMESTAMP(3))");
        var conceptoAjeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{conceptoAjeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'producto', 'AJENO', 'Ajeno', UUID_TO_BIN('{ajeno}'), 1, 'activo', UTC_TIMESTAMP(3))");

        var subida = await Subir(e, admin, "cat_concepto", concepto);
        Assert.Equal(HttpStatusCode.Created, subida.Estado);
        var id = subida.Propiedad("id")!;

        // Quien solo consulta ve la imagen pero no la sube.
        Assert.Equal(HttpStatusCode.OK, await Descargar(e, lector, id));
        Assert.Single((await Listar(e, lector, "cat_concepto", concepto)).Cuerpo.EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await Subir(e, lector, "cat_concepto", concepto)).Estado);

        // Un concepto de otra empresa, o que no existe: 404 al subir, listar y descargar.
        foreach (var inexistente in new[] { conceptoAjeno.ToString(), Guid.NewGuid().ToString() })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await Subir(e, admin, "cat_concepto", inexistente)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await Listar(e, admin, "cat_concepto", inexistente)).Estado);
        }

        // Un archivo que quedó vinculado a una entidad que ya no es de la empresa de la sesión tampoco se descarga.
        await e.EjecutarAsync($"UPDATE core_archivo_vinculo SET entidad_id = UUID_TO_BIN('{conceptoAjeno}') WHERE archivo_id = UUID_TO_BIN('{id}')");
        Assert.Equal(HttpStatusCode.NotFound, await Descargar(e, admin, id));
        Assert.Equal(1, await e.ContarAsync("core_archivo"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT028_4_el_documento_de_un_tercero_exige_ter_tercero_editar_para_subir_y_para_ver_y_el_ajeno_responde_404()
    {
        using var e = await EscenarioAsync();
        var admin = await UsuarioAsync(e, "admin", [.. EscenarioTerceros.Todos]);
        var editor = await UsuarioAsync(e, "editor", PermisosDeTerceros.TerceroEditar);
        var consulta = await UsuarioAsync(e, "consulta", PermisosDeTerceros.TerceroConsultar);
        var tercero = await e.TerceroOkAsync(admin, "Cliente Ficticio");
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Ajeno', 'activo', 'ajeno', UTC_TIMESTAMP(3))");

        var subida = await Subir(e, editor, "ter_tercero", tercero);
        Assert.Equal(HttpStatusCode.Created, subida.Estado);
        var id = subida.Propiedad("id")!;

        // Llevan datos personales: consultar al tercero no basta para ver ni para subir sus documentos.
        Assert.Equal(HttpStatusCode.Forbidden, (await Subir(e, consulta, "ter_tercero", tercero)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await Listar(e, consulta, "ter_tercero", tercero)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, await Descargar(e, consulta, id));
        Assert.Equal(HttpStatusCode.OK, await Descargar(e, editor, id));
        Assert.Single((await Listar(e, editor, "ter_tercero", tercero)).Cuerpo.EnumerateArray());

        foreach (var inexistente in new[] { ajeno.ToString(), Guid.NewGuid().ToString() })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await Subir(e, admin, "ter_tercero", inexistente)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await Listar(e, admin, "ter_tercero", inexistente)).Estado);
        }

        await e.EjecutarAsync($"UPDATE core_archivo_vinculo SET entidad_id = UUID_TO_BIN('{ajeno}') WHERE archivo_id = UUID_TO_BIN('{id}')");
        Assert.Equal(HttpStatusCode.NotFound, await Descargar(e, admin, id));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT028_la_descarga_lleva_nosniff_y_un_nombre_con_comillas_rutas_y_salto_de_linea_no_inyecta_encabezados()
    {
        using var e = await EscenarioAsync();
        var admin = await UsuarioAsync(e, "admin", [.. EscenarioCatalogo.TodosLosPermisos]);
        var concepto = await e.ConceptoOkAsync(admin, await e.UnidadAsync(admin), "NOM-1");
        const string Nombre = "a\"b/..\\c\r\nX-Evil: 1.png";
        using var formulario = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(Png);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        archivo.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"archivo\"", FileNameStar = Nombre };
        formulario.Add(archivo);
        formulario.Add(new StringContent("cat_concepto"), "entidad");
        formulario.Add(new StringContent(concepto), "entidadId");
        using var subida = Peticion(HttpMethod.Post, "/api/v1/core/archivos", admin, formulario);
        var subido = await e.Cliente.SendAsync(subida);
        Assert.True(subido.StatusCode is HttpStatusCode.Created or HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest, "Estado: " + subido.StatusCode);
        if (subido.StatusCode != HttpStatusCode.Created)
        {
            return;
        }

        var id = System.Text.Json.JsonElement.Parse(await subido.Content.ReadAsStringAsync()).GetProperty("id").GetString()!;
        using var peticion = Peticion(HttpMethod.Get, $"/api/v1/core/archivos/{id}", admin);
        var descarga = await e.Cliente.SendAsync(peticion);

        Assert.Equal(HttpStatusCode.OK, descarga.StatusCode);
        Assert.Equal("nosniff", descarga.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.False(descarga.Headers.Contains("X-Evil"));
        Assert.DoesNotContain('\n', descarga.Content.Headers.ContentDisposition?.ToString() ?? string.Empty);
        Assert.DoesNotContain('\r', descarga.Content.Headers.ContentDisposition?.ToString() ?? string.Empty);
        Assert.Equal("attachment", descarga.Content.Headers.ContentDisposition?.DispositionType);
        Assert.DoesNotContain('/', descarga.Content.Headers.ContentDisposition?.FileName ?? string.Empty);
    }
}

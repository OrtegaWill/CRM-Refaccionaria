using System.Net;
using System.Text;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-034 (DEC-137, H1 y H7): una solicitud de autorización dice en palabras qué se autoriza y con qué datos, sin costo ni margen y sin cambiar
/// después; el motivo obligatorio se exige también al resolver; la importación inmediata muestra su avance. Por HTTP, contra el anfitrión real.
/// Los textos esperados son literales de la especificación, no las constantes del código.
/// </summary>
public sealed class AutorizacionesConNombrePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static string Texto(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetString()!;

    private static async Task<(string Solicitud, string Concepto, string Lista)> PideAsync(EscenarioDeSesion e, string admin, string ana)
    {
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "A-1", costo: 83.17m);
        var lista = await e.ListaAsync(admin, "L1");
        var pide = await e.PrecioAsync(ana, concepto, lista, 70m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        return (pide.Propiedad("solicitudId")!, concepto, lista);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_1_el_428_trae_descripcion_y_detalles_con_los_mismos_nombres_que_la_lista_y_nunca_el_costo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.UsuarioAsync("ana", PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.ProductoConsultar);
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "A-1", costo: 83.17m);
        var lista = await e.ListaAsync(admin, "L1");

        var primera = await e.PrecioAsync(ana, concepto, lista, 70m);
        var repetida = await e.PrecioAsync(ana, concepto, lista, 70m);

        // La segunda vez la solicitud es la misma, y su cuerpo dice lo mismo que la primera.
        Assert.Equal(primera.Propiedad("solicitudId"), repetida.Propiedad("solicitudId"));
        foreach (var r in new[] { primera, repetida })
        {
            Assert.Equal(HttpStatusCode.PreconditionRequired, r.Estado);
            Assert.Equal("Precio bajo el costo", Texto(r.Cuerpo, "descripcion"));
            var pares = r.Cuerpo.GetProperty("detalles").EnumerateArray().ToDictionary(d => Texto(d, "etiqueta"), d => Texto(d, "valor"));
            Assert.Equal("A-1 · Concepto de prueba", pares["Producto"]);
            Assert.Equal("$70.00", pares["Precio pedido"]);
            Assert.Equal(3, pares.Count);
            Assert.DoesNotContain("83.17", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("margen", r.Texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_1_la_bandeja_dice_que_se_autoriza_y_quien_no_ve_costos_no_los_ve_aqui()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.UsuarioAsync("ana", PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.ProductoConsultar);
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var (solicitud, _, _) = await PideAsync(e, admin, ana);

        var bandeja = await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", sup);
        var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", sup);

        Assert.Equal(HttpStatusCode.OK, bandeja.Estado);
        var elemento = Assert.Single(bandeja.Cuerpo.GetProperty("datos").EnumerateArray());
        foreach (var a in new[] { elemento, detalle.Cuerpo })
        {
            Assert.Equal("Precio bajo el costo", Texto(a, "descripcion"));
            Assert.True(a.GetProperty("motivoRequerido").GetBoolean());
            var pares = a.GetProperty("detalles").EnumerateArray().ToDictionary(d => Texto(d, "etiqueta"), d => Texto(d, "valor"));
            Assert.Equal("A-1 · Concepto de prueba", pares["Producto"]);
            Assert.Equal("L1", pares["Lista de precios"].Replace("Lista ", string.Empty, StringComparison.Ordinal));
            Assert.Equal("$70.00", pares["Precio pedido"]);
            Assert.Equal(3, pares.Count);
        }

        // El costo y el margen no salen, ni en los detalles ni en ningún otro campo, aunque el autorizador tampoco pueda verlos.
        Assert.DoesNotContain("83.17", bandeja.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("83.17", detalle.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("costoReferencia", detalle.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("margen", detalle.Texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_2_la_descripcion_se_fija_al_pedir_y_no_cambia_si_despues_cambia_el_producto()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.UsuarioAsync("ana", PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.ProductoConsultar);
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var (solicitud, concepto, _) = await PideAsync(e, admin, ana);
        var antes = (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", sup)).Texto;

        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/cat/conceptos/{concepto}", admin, new { nombre = "Producto con otro nombre", version = 1 })).Estado);

        var despues = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", sup);
        Assert.Equal(JsonSerializer.Deserialize<JsonElement>(antes).GetProperty("detalles").ToString(), despues.Cuerpo.GetProperty("detalles").ToString());
        Assert.DoesNotContain("otro nombre", despues.Texto, StringComparison.Ordinal);
        Assert.Equal("Precio bajo el costo", Texto(despues.Cuerpo, "descripcion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_1_aprobar_o_rechazar_sin_motivo_cuando_es_obligatorio_responde_422_y_no_resuelve()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.UsuarioAsync("ana", PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.ProductoConsultar);
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var (solicitud, _, _) = await PideAsync(e, admin, ana);

        var sinCuerpo = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", sup, new { });
        var enBlanco = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", sup, new { motivo = "   " });
        var rechazo = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/rechazar", sup, new { });

        Assert.All(new[] { sinCuerpo, enBlanco, rechazo }, r =>
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.autorizacion.motivo_requerido", r.Codigo);
        });
        Assert.Equal("pendiente", Texto((await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", sup)).Cuerpo, "estado"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'autorizacion' AND accion IN ('aprobar', 'rechazar')"));

        var conMotivo = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", sup, new { motivo = "Liquidación" });
        Assert.Equal(HttpStatusCode.OK, conMotivo.Estado);
        Assert.Equal("aprobada", conMotivo.Propiedad("estado"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_1_aprobar_o_rechazar_con_credenciales_de_otra_persona_tampoco_pasa_sin_motivo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.UsuarioAsync("ana", PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.ProductoConsultar);
        _ = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var (solicitud, _, _) = await PideAsync(e, admin, ana);
        var credenciales = new { nombreAcceso = "sup", contrasena = EscenarioDeSesion.Contrasena };

        var aprobar = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", ana, new { credenciales });
        var rechazar = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/rechazar", ana, new { motivo = "  ", credenciales });

        Assert.All(new[] { aprobar, rechazar }, r =>
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.autorizacion.motivo_requerido", r.Codigo);
        });
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'autorizacion' AND accion IN ('aprobar', 'rechazar')"));
        var conMotivo = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", ana, new { motivo = "Liquidación", credenciales });
        Assert.Equal(HttpStatusCode.OK, conMotivo.Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT034_1_el_cambio_masivo_bajo_el_costo_tambien_se_describe_sin_costo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin, "L1");
        var concepto = await e.ConceptoOkAsync(admin, unidad, "M-1", costo: 91.43m);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 100m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        object Cuerpo(bool simular, string? huella) => new
        {
            listaPrecioId = lista,
            alcance = new { conceptoIds = new[] { concepto } },
            ajuste = new { tipo = "porcentaje", valor = -20m },
            motivo = "Aumento",
            simular,
            huella,
        };
        var simulada = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(true, null));
        var pide = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(false, simulada.Propiedad("huella")));
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);

        var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}", sup);

        Assert.Equal("Cambio masivo de precios con artículos bajo el costo", Texto(detalle.Cuerpo, "descripcion"));
        var pares = detalle.Cuerpo.GetProperty("detalles").EnumerateArray().ToDictionary(d => Texto(d, "etiqueta"), d => Texto(d, "valor"));
        Assert.Equal("1", pares["Artículos que quedan bajo el costo"]);
        Assert.Equal("1", pares["Artículos que cambian de precio"]);
        Assert.DoesNotContain("91.43", detalle.Texto, StringComparison.Ordinal);
    }

    private static async Task<RespuestaHttp> ImportarAsync(EscenarioDeSesion e, string token, string csv, string id, bool simular = false, string? huella = null)
    {
        using var contenido = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "archivo", "plantilla.csv" },
            { new StringContent(simular ? "true" : "false"), "simular" },
            { new StringContent(id), "id" },
        };
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cat/importaciones") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT034_3_una_importacion_de_5000_filas_o_menos_muestra_su_avance_mientras_se_aplica()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        var csv = "codigo,nombre,tipo,unidad\n" + string.Concat(Enumerable.Range(1, 800).Select(i => $"AV-{i},Concepto {i},producto,PZA\n"));
        var id = Guid.NewGuid().ToString();

        var envio = ImportarAsync(e, admin, csv, id);
        var avances = new List<int>();
        var estados = new HashSet<string>();
        while (!envio.IsCompleted)
        {
            var r = await e.ObtenerAsync($"/api/v1/cat/importaciones/{id}", admin);
            if (r.Estado == HttpStatusCode.OK)
            {
                estados.Add(Texto(r.Cuerpo, "estado"));
                avances.Add(r.Cuerpo.GetProperty("avance").GetInt32());
            }

            await Task.Delay(25);
        }

        var final = await envio;
        Assert.Equal(HttpStatusCode.Created, final.Estado);
        Assert.Equal(id, final.Propiedad("id"));
        Assert.Contains("procesando", estados);
        Assert.Contains(avances, a => a is > 0 and < 100);
        Assert.Equal(avances.Order(), avances);
        var guardada = await e.ObtenerAsync($"/api/v1/cat/importaciones/{id}", admin);
        Assert.Equal("aplicada", Texto(guardada.Cuerpo, "estado"));
        Assert.Equal(100, guardada.Cuerpo.GetProperty("avance").GetInt32());
        Assert.Equal(800, await e.ContarAsync("cat_concepto"));
        Assert.Equal(1, await e.ContarAsync("cat_importacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_un_identificador_repetido_no_pisa_la_importacion_anterior_ni_deja_registros_procesando()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        var id = Guid.NewGuid().ToString();
        var primera = await ImportarAsync(e, admin, "codigo,nombre,tipo,unidad\nAV-1,Uno,producto,PZA\n", id);
        Assert.Equal(HttpStatusCode.Created, primera.Estado);

        // Reusar el identificador no pisa la importación anterior.
        var repetida = await ImportarAsync(e, admin, "codigo,nombre,tipo,unidad\nAV-2,Dos,producto,PZA\n", id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal(1, await e.ContarAsync("cat_concepto"));
        Assert.Equal(0, await e.ContarAsync("cat_importacion", "estado = 'procesando'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_un_identificador_repetido_con_un_archivo_con_errores_responde_422_y_no_pisa_la_anterior()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        var id = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.Created, (await ImportarAsync(e, admin, "codigo,nombre,tipo,unidad\nAV-1,Uno,producto,PZA\n", id)).Estado);

        var conErrores = await ImportarAsync(e, admin, "codigo,nombre,tipo,unidad\nAV-2,Dos,producto,NOEXISTE\n", id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, conErrores.Estado);
        Assert.Equal("core.datos_invalidos", conErrores.Codigo);
        Assert.Equal(1, await e.ContarAsync("cat_importacion"));
        Assert.Equal("aplicada", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM cat_importacion WHERE id = UUID_TO_BIN('{id}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_un_identificador_repetido_en_una_importacion_en_cola_responde_422_y_no_500()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600", ["Plataforma:Catalogo:FilasInmediatas"] = "2" });
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        var id = Guid.NewGuid().ToString();
        var csv = "codigo,nombre,tipo,unidad\nQ-1,Uno,producto,PZA\nQ-2,Dos,producto,PZA\nQ-3,Tres,producto,PZA\n";
        var huella = (await ImportarAsync(e, admin, csv, Guid.NewGuid().ToString(), simular: true)).Propiedad("huella");
        var primera = await ImportarAsync(e, admin, csv, id, huella: huella);
        Assert.True(primera.Estado is HttpStatusCode.Accepted or HttpStatusCode.Created, primera.Texto);

        var repetida = await ImportarAsync(e, admin, csv, id, huella: huella);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal("core.datos_invalidos", repetida.Codigo);
    }
}

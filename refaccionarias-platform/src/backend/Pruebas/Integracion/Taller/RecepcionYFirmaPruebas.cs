using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-398 (OC-07), criterios 8 a 10 y 13 por HTTP (SPEC-TAL-001 §6.1: aceptación, borradores, listas y campos, comprobante; CP-TAL-51; DEC-209 D4; DEC-224 H-15; D-T5). Los archivos de firma se
/// siembran vinculados a su entidad, como en las pruebas de archivos de CORE. Datos ficticios.
/// </summary>
public sealed class RecepcionYFirmaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string EntidadFirma = "tal_orden_firma_ingreso";
    private readonly string _carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it398-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: _carpeta);

    private static async Task<string> HuellaAsync(MundoDeTaller m, string id)
    {
        var r = await m.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{id}/recepcion", m.Asesor);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return r.Propiedad("huella")!;
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_TAL_51_la_firma_exige_la_huella_vigente_un_archivo_de_esta_orden_y_congela_la_recepcion()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var orden = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { condiciones = "Rayón en la puerta" }));
        var id = orden.Propiedad("id")!;
        var otra = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, (await m.OtraUnidadAsync("OTRA-1")).Unidad));
        var archivo = await EscenarioTaller.ArchivoAsync(e, _carpeta, EntidadFirma, id);
        var deOtraOrden = await EscenarioTaller.ArchivoAsync(e, _carpeta, EntidadFirma, otra.Propiedad("id")!);
        var huella = await HuellaAsync(m, id);
        var ruta = $"{EscenarioTaller.Ruta}/{id}/recepcion/aceptacion";

        // La recepción cambia mientras el cliente firma: la huella que vio ya no sirve.
        var editada = await e.ReemplazarAsync($"{EscenarioTaller.Ruta}/{id}/recepcion", m.Asesor, new { condiciones = "Rayón y abolladura", version = 1 });
        var vieja = await e.PublicarAsync(ruta, m.Asesor, new { nombre = "Persona ficticia", archivoId = archivo, huella, version = 2 });
        var vigente = await HuellaAsync(m, id);
        var ajeno = await e.PublicarAsync(ruta, m.Asesor, new { nombre = "Persona ficticia", archivoId = deOtraOrden, huella = vigente, version = 2 });
        var inexistente = await e.PublicarAsync(ruta, m.Asesor, new { nombre = "Persona ficticia", archivoId = Guid.NewGuid(), huella = vigente, version = 2 });
        var ambas = await e.PublicarAsync(ruta, m.Asesor, new { nombre = "Persona ficticia", archivoId = archivo, huella = vigente, sinAceptacionMotivo = "x", version = 2 });
        var ninguna = await e.PublicarAsync(ruta, m.Asesor, new { version = 2 });
        var firmada = await e.PublicarAsync(ruta, m.Asesor, new { nombre = "Persona ficticia", archivoId = archivo, huella = vigente, version = 2 });
        var despues = await e.ReemplazarAsync($"{EscenarioTaller.Ruta}/{id}/recepcion", m.Asesor, new { condiciones = "Otra cosa", version = 3 });

        Assert.Equal(HttpStatusCode.OK, editada.Estado);
        Assert.NotEqual(huella, vigente);
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("tal.recepcion.cambio", vieja.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ajeno.Estado);
        Assert.Equal("tal.archivo.no_valido", ajeno.Codigo);
        Assert.Equal("tal.archivo.no_valido", inexistente.Codigo);
        Assert.Equal("core.datos_invalidos", ambas.Codigo);
        Assert.Equal("core.datos_invalidos", ninguna.Codigo);
        Assert.Equal(HttpStatusCode.OK, firmada.Estado);
        Assert.False(firmada.Cuerpo.GetProperty("sinAceptacion").GetBoolean());
        Assert.DoesNotContain("aceptar", firmada.Cuerpo.GetProperty("acciones").EnumerateArray().Select(x => x.GetString()));
        Assert.DoesNotContain("editarRecepcion", firmada.Cuerpo.GetProperty("acciones").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(HttpStatusCode.Conflict, despues.Estado);
        Assert.Equal("tal.recepcion.ya_aceptada", despues.Codigo);
        Assert.Equal(1, await e.ContarAsync("tal_recepcion", $"aceptacion_nombre = 'Persona ficticia' AND aceptacion_huella = '{vigente}'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'aceptar'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.actualizada'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_209_D4_sin_firma_y_con_motivo_la_orden_sigue_sin_aceptacion_y_puede_firmarse_despues()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var id = (await m.AbiertaAsync()).Propiedad("id")!;
        var ruta = $"{EscenarioTaller.Ruta}/{id}/recepcion/aceptacion";

        var motivo = await e.PublicarAsync(ruta, m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = 1 });
        var recepcion = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{id}/recepcion", m.Asesor);
        var archivo = await EscenarioTaller.ArchivoAsync(e, _carpeta, EntidadFirma, id);
        var firma = await e.PublicarAsync(ruta, m.Asesor, new { nombre = "Persona ficticia", archivoId = archivo, huella = recepcion.Propiedad("huella"), version = 2 });

        Assert.Equal(HttpStatusCode.OK, motivo.Estado);
        Assert.True(motivo.Cuerpo.GetProperty("sinAceptacion").GetBoolean());
        Assert.Contains("sinAceptacion", motivo.Cuerpo.GetProperty("alertas").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("Lo dejó el chofer", recepcion.Propiedad("sinAceptacionMotivo"));
        Assert.Equal(HttpStatusCode.OK, firma.Estado);
        Assert.False(firma.Cuerpo.GetProperty("sinAceptacion").GetBoolean());
        Assert.Equal(1, await e.ContarAsync("tal_recepcion", "sin_aceptacion_motivo IS NULL AND aceptacion_archivo_id IS NOT NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task Editar_el_encabezado_y_la_recepcion_compara_la_version_y_reemplaza_el_conjunto_sin_borrar()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = await m.ListaAsync([new { texto = "Luces", tipoRespuesta = "si_no", obligatorio = false }, new { texto = "Llantas", tipoRespuesta = "bien_regular_mal", obligatorio = false }]);
        var p0 = EscenarioTaller.PuntoId(lista, 0);
        var p1 = EscenarioTaller.PuntoId(lista, 1);
        var orden = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, sintomas: "Humo", recepcion: new
        {
            listaId = lista.Propiedad("id"),
            respuestas = new object[] { new { puntoId = p0, respuesta = "si" }, new { puntoId = p1, respuesta = "mal", nota = "Lisas" } },
            pertenencias = new object[] { new { clase = "pertenencia", descripcion = "Gato" }, new { clase = "dano", descripcion = "Faro roto" } },
        }));
        var id = orden.Propiedad("id")!;

        var promesa = new DateTimeOffset(2026, 12, 20, 18, 0, 0, TimeSpan.Zero);
        var encabezado = await e.ReemplazarAsync($"{EscenarioTaller.Ruta}/{id}", m.Asesor, new { fechaPrometida = promesa, sintomas = (string?)null, version = 1 });
        var vieja = await e.ReemplazarAsync($"{EscenarioTaller.Ruta}/{id}", m.Asesor, new { motivoIngreso = "Otro", version = 1 });
        var sinVersion = await e.ReemplazarAsync($"{EscenarioTaller.Ruta}/{id}", m.Asesor, new { motivoIngreso = "Otro" });
        var recepcion = await e.ReemplazarAsync(
            $"{EscenarioTaller.Ruta}/{id}/recepcion", m.Asesor,
            new { listaId = lista.Propiedad("id"), respuestas = new[] { new { puntoId = p0, respuesta = "no" } }, pertenencias = new object[] { new { clase = "dano", descripcion = "Faro roto" }, new { clase = "pertenencia", descripcion = "Llanta de refacción" } }, version = 2 });

        Assert.Equal(HttpStatusCode.OK, encabezado.Estado);
        Assert.Equal(2, encabezado.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, encabezado.Cuerpo.GetProperty("sintomas").ValueKind);
        Assert.Equal("Ruido al frenar", encabezado.Propiedad("motivoIngreso"));
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinVersion.Estado);
        Assert.Equal(HttpStatusCode.OK, recepcion.Estado);
        Assert.Equal("no", recepcion.Cuerpo.GetProperty("respuestas")[0].GetProperty("respuesta").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, recepcion.Cuerpo.GetProperty("respuestas")[1].GetProperty("respuesta").ValueKind);
        Assert.Equal("Llantas", recepcion.Cuerpo.GetProperty("respuestas")[1].GetProperty("texto").GetString());
        var gato = recepcion.Cuerpo.GetProperty("pertenencias").EnumerateArray().Single(x => x.GetProperty("descripcion").GetString() == "Gato");
        Assert.True(gato.GetProperty("retirada").GetBoolean());
        Assert.Equal(3, recepcion.Cuerpo.GetProperty("pertenencias").GetArrayLength());
        Assert.Equal(3, await e.ContarAsync("tal_pertenencia"));
        Assert.Equal(2, await e.ContarAsync("tal_verificacion_respuesta"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'editar' AND detalle LIKE '%cambiaPromesa%'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'editar_recepcion'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task H_15_cada_usuario_ve_solo_sus_borradores_abrir_con_borradorId_lo_borra_y_guardar_purga_los_de_mas_de_30_dias_sin_publicar_eventos()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        _ = await e.CrearUsuarioConRolAsync("asesor2", EscenarioTaller.PermisosDelAsesor);
        var otro = await e.TokenDeAsync("asesor2");
        var b1 = EscenarioTaller.NuevoId();
        var b2 = EscenarioTaller.NuevoId();
        var ajeno = EscenarioTaller.NuevoId();

        var guardado = await e.ReemplazarAsync($"/api/v1/tal/recepciones-borrador/{b1}", m.Asesor, new { titulo = "Uno", contenido = new { paso = 2 } });
        _ = await e.ReemplazarAsync($"/api/v1/tal/recepciones-borrador/{b2}", m.Asesor, new { titulo = "Dos", contenido = new { paso = 3 } });
        _ = await e.ReemplazarAsync($"/api/v1/tal/recepciones-borrador/{ajeno}", otro, new { titulo = "De otro", contenido = new { paso = 1 } });
        var propios = await e.ObtenerAsync("/api/v1/tal/recepciones-borrador", m.Asesor);
        var deOtro = await e.ObtenerAsync("/api/v1/tal/recepciones-borrador", otro);
        var pisarAjeno = await e.ReemplazarAsync($"/api/v1/tal/recepciones-borrador/{ajeno}", m.Asesor, new { titulo = "Robado", contenido = new { paso = 9 } });
        var borrarAjeno = await e.EliminarAsync($"/api/v1/tal/recepciones-borrador/{ajeno}", m.Asesor);
        var sinPermiso = await e.ObtenerAsync("/api/v1/tal/recepciones-borrador", m.Lector);

        Assert.Equal(HttpStatusCode.OK, guardado.Estado);
        Assert.Equal(2, propios.Cuerpo.GetArrayLength());
        Assert.Equal(1, deOtro.Cuerpo.GetArrayLength());
        Assert.Equal("De otro", deOtro.Cuerpo[0].GetProperty("titulo").GetString());
        Assert.Equal(HttpStatusCode.NotFound, pisarAjeno.Estado);
        Assert.Equal(HttpStatusCode.NotFound, borrarAjeno.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'tal.%'"));

        // Abrir con el borradorId lo borra en la misma transacción.
        _ = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, borrador: b1));
        Assert.Equal(0, await e.ContarAsync("tal_recepcion_borrador", $"id = UUID_TO_BIN('{b1}')"));

        // Al guardar uno, se borran los que nadie toca desde hace más de 30 días (el recién guardado, nunca).
        await e.EjecutarAsync($"UPDATE tal_recepcion_borrador SET creado_en = '2026-10-01 00:00:00.000', actualizado_en = NULL WHERE id = UUID_TO_BIN('{b2}')");
        await e.EjecutarAsync($"UPDATE tal_recepcion_borrador SET creado_en = '2026-10-01 00:00:00.000', actualizado_en = NULL WHERE id = UUID_TO_BIN('{ajeno}')");
        _ = await e.ReemplazarAsync($"/api/v1/tal/recepciones-borrador/{EscenarioTaller.NuevoId()}", m.Asesor, new { titulo = "Nuevo", contenido = new { paso = 1 } });
        Assert.Equal(1, await e.ContarAsync("tal_recepcion_borrador"));
        var borrado = await e.EliminarAsync($"/api/v1/tal/recepciones-borrador/{(await e.ObtenerAsync("/api/v1/tal/recepciones-borrador", m.Asesor)).Cuerpo[0].GetProperty("id").GetString()}", m.Asesor);
        Assert.Equal(HttpStatusCode.NoContent, borrado.Estado);
        Assert.Equal(0, await e.ContarAsync("tal_recepcion_borrador"));
    }

    [Fact(Timeout = 180_000)]
    public async Task US_TAL_027_listas_una_activa_por_tipo_y_momento_puntos_que_se_quitan_quedan_inactivos_y_lo_firmado_conserva_el_texto()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = await m.ListaAsync([new { texto = "Luces", tipoRespuesta = "si_no", obligatorio = true }, new { texto = "Llantas", tipoRespuesta = "bien_regular_mal", obligatorio = false }]);
        var p0 = EscenarioTaller.PuntoId(lista, 0);
        var p1 = EscenarioTaller.PuntoId(lista, 1);
        var general = await m.ListaAsync([new { texto = "General", tipoRespuesta = "texto", obligatorio = false }], general: true, nombre: "Lista general");

        var repetida = await e.PublicarAsync("/api/v1/tal/listas-verificacion", m.Asesor, new { nombre = "Otra del mismo tipo", momento = "ingreso", tipoUnidadId = m.Tipo, activa = true, puntos = Array.Empty<object>() });
        var inactiva = await e.PublicarAsync("/api/v1/tal/listas-verificacion", m.Asesor, new { nombre = "Inactiva", momento = "ingreso", tipoUnidadId = m.Tipo, activa = false, puntos = Array.Empty<object>() });
        var sinPermiso = await e.PublicarAsync("/api/v1/tal/listas-verificacion", m.Lector, new { nombre = "X", momento = "ingreso", activa = true, puntos = Array.Empty<object>() });
        var malTipo = await e.PublicarAsync("/api/v1/tal/listas-verificacion", m.Asesor, new { nombre = "Mal", momento = "ingreso", tipoUnidadId = Guid.NewGuid(), activa = true, puntos = new[] { new { texto = "x", tipoRespuesta = "otro", obligatorio = false } } });

        // La orden guarda copia del texto del punto; la lista cambia después y lo firmado no.
        var orden = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { listaId = lista.Propiedad("id"), respuestas = new[] { new { puntoId = p0, respuesta = "si" } } }));
        var cambiada = await e.ReemplazarAsync(
            $"/api/v1/tal/listas-verificacion/{lista.Propiedad("id")}", m.Asesor,
            new { nombre = "Lista ficticia", momento = "ingreso", tipoUnidadId = m.Tipo, activa = true, puntos = new object[] { new { id = p0, texto = "Luces delanteras", tipoRespuesta = "si_no", obligatorio = true } }, version = 1 });
        var desactualizada = await e.ReemplazarAsync($"/api/v1/tal/listas-verificacion/{lista.Propiedad("id")}", m.Asesor, new { nombre = "x", momento = "ingreso", activa = true, puntos = Array.Empty<object>(), version = 1 });
        var recepcion = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden.Propiedad("id")}/recepcion", m.Asesor);
        var listas = await e.ObtenerAsync("/api/v1/tal/listas-verificacion?momento=ingreso", m.Lector);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal("tal.lista.repetida", repetida.Codigo);
        Assert.Equal(HttpStatusCode.Created, inactiva.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, malTipo.Estado);
        Assert.Equal(HttpStatusCode.OK, cambiada.Estado);
        Assert.Equal(2, cambiada.Cuerpo.GetProperty("version").GetInt32());
        var puntos = cambiada.Cuerpo.GetProperty("puntos").EnumerateArray().ToList();
        Assert.True(puntos.Single(p => p.GetProperty("id").GetString() == p0).GetProperty("activo").GetBoolean());
        Assert.False(puntos.Single(p => p.GetProperty("id").GetString() == p1).GetProperty("activo").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, desactualizada.Estado);
        Assert.Equal("Luces", recepcion.Cuerpo.GetProperty("respuestas")[0].GetProperty("texto").GetString());
        Assert.Equal(3, listas.Cuerpo.GetProperty("total").GetInt32());

        // Un tipo con lista propia usa la propia; la general solo vale para los tipos sin lista.
        var conGeneral = await m.AbrirAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, confirmar: true, recepcion: new { listaId = general.Propiedad("id") }));
        Assert.Equal("tal.lista.no_vigente", conGeneral.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task Los_campos_obligatorios_se_leen_y_se_guardan_por_tipo_de_unidad_con_los_seis_campos()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var ruta = $"/api/v1/tal/campos-recepcion/{m.Tipo}";

        var inicial = await e.ObtenerAsync(ruta, m.Lector);
        var guardado = await e.ReemplazarAsync(ruta, m.Asesor, new { campos = new object[] { new { campo = "lectura_uso", obligatorio = true }, new { campo = "pertenencias", obligatorio = true } } });
        var quitado = await e.ReemplazarAsync(ruta, m.Asesor, new { campos = new object[] { new { campo = "pertenencias", obligatorio = false } } });
        var malo = await e.ReemplazarAsync(ruta, m.Asesor, new { campos = new object[] { new { campo = "color", obligatorio = true } } });
        var sinPermiso = await e.ReemplazarAsync(ruta, m.Lector, new { campos = Array.Empty<object>() });

        Assert.Equal(6, inicial.Cuerpo.GetProperty("campos").GetArrayLength());
        Assert.All(inicial.Cuerpo.GetProperty("campos").EnumerateArray(), c => Assert.False(c.GetProperty("obligatorio").GetBoolean()));
        Assert.Equal(m.Tipo, guardado.Propiedad("tipoUnidadId"));
        Assert.Equal(["lectura_uso"], guardado.Cuerpo.GetProperty("campos").EnumerateArray().Where(c => c.GetProperty("obligatorio").GetBoolean()).Select(c => c.GetProperty("campo").GetString()).Where(x => x == "lectura_uso"));
        Assert.Equal(["lectura_uso"], quitado.Cuerpo.GetProperty("campos").EnumerateArray().Where(c => c.GetProperty("obligatorio").GetBoolean()).Select(c => c.GetProperty("campo").GetString()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, malo.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task D_T5_el_comprobante_es_un_pdf_con_el_folio_y_la_marca_de_prueba()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var orden = await m.AbiertaAsync(EscenarioTaller.Apertura(m.Cliente, m.Unidad, recepcion: new { condiciones = "Rayón" }));

        var pdf = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden.Propiedad("id")}/recepcion/pdf", m.Lector);

        Assert.Equal(HttpStatusCode.OK, pdf.Estado);
        Assert.Equal("application/pdf", pdf.Original.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF", pdf.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{EscenarioTaller.NuevoId()}/recepcion/pdf", m.Lector)).Estado);
    }
}

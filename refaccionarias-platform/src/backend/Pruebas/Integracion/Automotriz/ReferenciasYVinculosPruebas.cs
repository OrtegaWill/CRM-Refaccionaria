using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>SPEC-AUT-001 §5.1 «Referencias cruzadas», «Vínculos» y «Números alternos» (IT-048, parte 1): BR-AUT-003, BR-AUT-004, AC-AUT-02, aislamiento y concurrencia.</summary>
public sealed class ReferenciasYVinculosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static object Cruce(string origen, string destino, string tipo) => new { numeroOrigen = origen, numeroDestino = destino, tipo, fuente = "Fuente de prueba" };

    [Fact(Timeout = 120_000)]
    public async Task BR_AUT_003_los_dos_extremos_se_guardan_normalizados_y_se_buscan_escritos_de_cualquier_forma_en_los_dos_sentidos()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();

        var r = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("prb 0001", "PRB-0002-x", "equivalente"));
        var porOrigen = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=PRB0001", admin);
        var porDestino = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=prb%200002%20X", admin);
        var otro = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=PRB-9999", admin);

        r.Es(HttpStatusCode.Created);
        Assert.Equal(
            ["direccion", "estado", "fuente", "id", "nota", "numeroDestino", "numeroDestinoNormalizado", "numeroOrigen", "numeroOrigenNormalizado", "origen", "tipo", "version", "versionCatalogoId"], r.Cuerpo.Claves());
        Assert.Equal("PRB0001", r.Propiedad("numeroOrigenNormalizado"));
        Assert.Equal("PRB0002X", r.Propiedad("numeroDestinoNormalizado"));
        Assert.Equal("prb 0001", r.Propiedad("numeroOrigen"));
        Assert.Equal("bidireccional", r.Propiedad("direccion"));
        Assert.Equal(1, porOrigen.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, porDestino.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, otro.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.referencia_cruzada.registrada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'aut_referencia_cruzada' AND accion = 'alta'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_AUT_004_una_equivalencia_es_bidireccional_y_una_sustitucion_va_en_un_solo_sentido_sin_ciclos()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();

        var equivalente = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0001", "PRB-0002", "equivalente"));
        var equivalenteAlReves = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("prb0002", "PRB 0001", "equivalente"));
        var sustitucion = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0010", "PRB-0011", "sustitucion"));
        var sustitucionAlReves = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0011", "PRB-0010", "sustitucion"));
        var cadena1 = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0011", "PRB-0012", "sustitucion"));
        var cierraLaCadena = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0012", "PRB-0010", "sustitucion"));
        var repetidaSustitucion = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("prb 0010", "prb 0011", "sustitucion"));
        var consigo = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0001", "prb 0001", "equivalente"));
        var vacio = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("---", "PRB-0001", "equivalente"));

        equivalente.Es(HttpStatusCode.Created);
        equivalenteAlReves.Es(HttpStatusCode.UnprocessableEntity, "aut.referencia.repetida");
        Assert.Equal(equivalente.Propiedad("id"), equivalenteAlReves.Cuerpo.GetProperty("existente").GetProperty("id").GetString());
        sustitucion.Es(HttpStatusCode.Created);
        Assert.Equal("origenADestino", sustitucion.Propiedad("direccion"));
        sustitucionAlReves.Es(HttpStatusCode.UnprocessableEntity, "aut.referencia.ciclo_de_sustitucion");
        cadena1.Es(HttpStatusCode.Created);
        cierraLaCadena.Es(HttpStatusCode.UnprocessableEntity, "aut.referencia.ciclo_de_sustitucion");
        repetidaSustitucion.Es(HttpStatusCode.UnprocessableEntity, "aut.referencia.repetida");
        consigo.Es(HttpStatusCode.UnprocessableEntity, "aut.referencia.consigo_misma");
        vacio.Es(HttpStatusCode.UnprocessableEntity, "aut.numero.vacio");
        Assert.Equal(3, await e.ContarAsync("aut_referencia_cruzada"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_AUT_004_dos_sustituciones_opuestas_a_la_vez_dejan_una_sola()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();

        var r = await Task.WhenAll(
            e.ConClaveAsync(HttpMethod.Post, "/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0020", "PRB-0021", "sustitucion"), "ida"),
            e.ConClaveAsync(HttpMethod.Post, "/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0021", "PRB-0020", "sustitucion"), "vuelta"));

        Assert.Equal(1, r.Count(x => x.Estado == HttpStatusCode.Created));
        Assert.Equal("aut.referencia.ciclo_de_sustitucion", r.Single(x => x.Estado != HttpStatusCode.Created).Codigo);
        Assert.Equal(1, await e.ContarAsync("aut_referencia_cruzada"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_las_referencias_manuales_de_otra_empresa_no_se_ven_ni_se_editan_y_las_de_plataforma_no_se_editan()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var propia = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0030", "PRB-0031", "equivalente"));
        var ajena = Guid.NewGuid();
        var plataforma = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO aut_referencia_cruzada (id, empresa_id, numero_origen, numero_origen_normalizado, numero_destino, numero_destino_normalizado, tipo, direccion, fuente, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'AJN-1', 'AJN1', 'AJN-2', 'AJN2', 'equivalente', 'bidireccional', 'Fuente de prueba', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO aut_referencia_cruzada (id, empresa_id, numero_origen, numero_origen_normalizado, numero_destino, numero_destino_normalizado, tipo, direccion, fuente, creado_en) "
            + $"VALUES (UUID_TO_BIN('{plataforma}'), NULL, 'PLT-1', 'PLT1', 'PLT-2', 'PLT2', 'equivalente', 'bidireccional', 'Fuente de prueba', UTC_TIMESTAMP(3))");

        var buscaAjena = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=AJN1", admin);
        var buscaPlataforma = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=plt-1", admin);

        Assert.Equal(0, buscaAjena.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, buscaPlataforma.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("plataforma", buscaPlataforma.Cuerpo.GetProperty("datos")[0].GetProperty("origen").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/aut/referencias-cruzadas/{ajena}", admin, new { nota = "x", version = 1 })).Estado);
        (await e.ReemplazarAsync($"/api/v1/aut/referencias-cruzadas/{plataforma}", admin, new { nota = "x", version = 1 })).Es(HttpStatusCode.UnprocessableEntity, "aut.catalogo.de_plataforma");
        var retiro = await e.ReemplazarAsync($"/api/v1/aut/referencias-cruzadas/{propia.Propiedad("id")}", admin, new { estado = "retirada", version = 1 });
        var vieja = await e.ReemplazarAsync($"/api/v1/aut/referencias-cruzadas/{propia.Propiedad("id")}", admin, new { nota = "y", version = 1 });
        var despues = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=PRB0030", admin);
        retiro.Es(HttpStatusCode.OK);
        vieja.Es(HttpStatusCode.Conflict, "core.version_obsoleta");
        Assert.Equal(0, despues.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(HttpMethod.Delete, $"/api/v1/aut/referencias-cruzadas/{propia.Propiedad("id")}", admin)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_AUT_002_referencias_cruzadas_con_estado_todos_trae_las_vigentes_y_las_retiradas_y_el_estado_se_valida()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var vigente = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0040", "PRB-0041", "equivalente"));
        var retirada = await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0042", "PRB-0043", "equivalente"));
        (await e.ReemplazarAsync($"/api/v1/aut/referencias-cruzadas/{retirada.Propiedad("id")}", admin, new { estado = "retirada", version = 1 })).Es(HttpStatusCode.OK);

        var porOmision = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=PRB0042", admin);
        var soloRetiradas = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=PRB0042&estado=retirada", admin);
        var todosLaRetirada = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=PRB0042&estado=todos", admin);
        var todosLaVigente = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?numero=PRB0040&estado=todos", admin);
        var invalido = await e.ObtenerAsync("/api/v1/aut/referencias-cruzadas?estado=cualquiera", admin);

        Assert.Equal(0, porOmision.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, soloRetiradas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal([retirada.Propiedad("id")], todosLaRetirada.Cuerpo.GetProperty("datos").EnumerateArray().Select(a => a.GetProperty("id").GetString()));
        Assert.Equal([vigente.Propiedad("id")], todosLaVigente.Cuerpo.GetProperty("datos").EnumerateArray().Select(a => a.GetProperty("id").GetString()));
        invalido.Es(HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_AUT_004_vinculos_y_numeros_alternos_validan_el_concepto_la_parte_y_el_normalizado_lo_calcula_el_servidor()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        var producto = await e.ConceptoOkAsync(admin, unidad, "CON-1");
        var servicio = await e.ConceptoOkAsync(admin, unidad, "SRV-1", tipo: "servicio");
        var tipo = await e.TipoParteAsync("TIPO-PRUEBA", "tipo", true, empresa: EscenarioDeSesion.EmpresaId);
        var parte = await e.ParteAsync("PRB-0001", "PRB0001", tipo, EscenarioDeSesion.EmpresaId);
        var parteAjena = await e.ParteAsync("AJN-1", "AJN1", tipo, EscenarioDeSesion.OtraEmpresaId);

        var vinculo = await e.PublicarAsync("/api/v1/aut/vinculos", admin, new { conceptoId = producto, parteReferenciaId = parte, tipoOpcion = "original" });
        var repetido = await e.PublicarAsync("/api/v1/aut/vinculos", admin, new { conceptoId = producto, parteReferenciaId = parte, tipoOpcion = "generica" });
        var deServicio = await e.PublicarAsync("/api/v1/aut/vinculos", admin, new { conceptoId = servicio, parteReferenciaId = parte, tipoOpcion = "original" });
        var conceptoAjeno = await e.PublicarAsync("/api/v1/aut/vinculos", admin, new { conceptoId = Guid.NewGuid(), parteReferenciaId = parte, tipoOpcion = "original" });
        var parteMala = await e.PublicarAsync("/api/v1/aut/vinculos", admin, new { conceptoId = producto, parteReferenciaId = parteAjena, tipoOpcion = "original" });
        var lista = await e.ObtenerAsync($"/api/v1/aut/vinculos?conceptoId={producto}", admin);
        var desactivado = await e.ReemplazarAsync($"/api/v1/aut/vinculos/{vinculo.Propiedad("id")}", admin, new { activo = false, tipoOpcion = "equivalente", version = 1 });

        vinculo.Es(HttpStatusCode.Created);
        Assert.Equal(["activo", "concepto", "conceptoId", "id", "parte", "parteReferenciaId", "tipoOpcion", "version"], vinculo.Cuerpo.Claves());
        Assert.Equal("CON-1", vinculo.Cuerpo.GetProperty("concepto").GetProperty("codigo").GetString());
        Assert.Equal("PRB-0001", vinculo.Cuerpo.GetProperty("parte").GetProperty("numero").GetString());
        repetido.Es(HttpStatusCode.UnprocessableEntity, "aut.vinculo.repetido");
        deServicio.Es(HttpStatusCode.UnprocessableEntity, "aut.vinculo.concepto_no_valido");
        conceptoAjeno.Es(HttpStatusCode.UnprocessableEntity, "aut.vinculo.concepto_no_valido");
        parteMala.Es(HttpStatusCode.UnprocessableEntity, "aut.vinculo.parte_no_valida");
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.False(desactivado.Cuerpo.GetProperty("activo").GetBoolean());
        Assert.Equal("equivalente", desactivado.Propiedad("tipoOpcion"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.vinculo.registrado'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.vinculo.actualizado'"));

        var alterno = await e.PublicarAsync("/api/v1/aut/numeros-alternos", admin, new { conceptoId = producto, numero = "alt 7-1", numeroNormalizado = "MANIPULADO" });
        var alternoRepetido = await e.PublicarAsync("/api/v1/aut/numeros-alternos", admin, new { conceptoId = producto, numero = "ALT-71" });
        var alternoVacio = await e.PublicarAsync("/api/v1/aut/numeros-alternos", admin, new { conceptoId = producto, numero = "--" });
        var buscado = await e.ObtenerAsync("/api/v1/aut/numeros-alternos?numero=alt71", admin);
        var editado = await e.ReemplazarAsync($"/api/v1/aut/numeros-alternos/{alterno.Propiedad("id")}", admin, new { numero = "alt 8-2", version = 1 });

        alterno.Es(HttpStatusCode.Created);
        Assert.Equal(["activo", "conceptoId", "id", "numero", "numeroNormalizado", "version"], alterno.Cuerpo.Claves());
        Assert.Equal("ALT71", alterno.Propiedad("numeroNormalizado"));
        alternoRepetido.Es(HttpStatusCode.UnprocessableEntity, "aut.numero.repetido");
        alternoVacio.Es(HttpStatusCode.UnprocessableEntity, "aut.numero.vacio");
        Assert.Equal(1, buscado.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("ALT82", editado.Propiedad("numeroNormalizado"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.numero_alterno.registrado'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.numero_alterno.actualizado'"));
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/aut/numeros-alternos?numero=alt71", admin)).Cuerpo.GetProperty("total").GetInt32());
    }
}

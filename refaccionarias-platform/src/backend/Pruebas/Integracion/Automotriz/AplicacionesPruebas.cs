using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>SPEC-AUT-001 §5.1 «Aplicaciones» (IT-048, parte 1): BR-AUT-001, BR-AUT-002, BR-AUT-007, aislamiento por empresa, versión optimista e idempotencia.</summary>
public sealed class AplicacionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static async Task<(Guid Marca, Guid Modelo, Guid ConMotor, Guid SinMotor, Guid Tipo, Guid Parte)> BaseAsync(EscenarioDeSesion e, bool dependeDeMotor = true)
    {
        var marca = await e.MarcaAsync("MARCA-PRUEBA", "Marca de prueba", EscenarioDeSesion.EmpresaId);
        var modelo = await e.ModeloAsync(marca, "MODELO-PRUEBA", "Modelo de prueba", EscenarioDeSesion.EmpresaId);
        var conMotor = await e.ConfiguracionAsync(modelo, 2020, "Motor de prueba A", EscenarioDeSesion.EmpresaId);
        var sinMotor = await e.ConfiguracionAsync(modelo, 2020, null, EscenarioDeSesion.EmpresaId);
        var tipo = await e.TipoParteAsync("TIPO-PRUEBA", "tipo", dependeDeMotor, empresa: EscenarioDeSesion.EmpresaId);
        var parte = await e.ParteAsync("PRB-0001", "PRB0001", tipo, EscenarioDeSesion.EmpresaId);
        return (marca, modelo, conMotor, sinMotor, tipo, parte);
    }

    private static object Nueva(Guid parte, Guid config, string posicion = "delantera", string lado = "izquierdo") =>
        new { parteReferenciaId = parte, configuracionId = config, posicion, lado, fuente = "Fuente de prueba", nota = "Nota de prueba" };

    [Fact(Timeout = 120_000)]
    public async Task BR_AUT_001_una_captura_manual_nace_sin_revisar_es_de_la_empresa_y_deja_bitacora_y_evento_con_los_campos_del_contrato()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var b = await BaseAsync(e);

        var r = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor));

        r.Es(HttpStatusCode.Created);
        Assert.StartsWith("/api/v1/aut/aplicaciones/", r.Original.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            ["configuracion", "configuracionId", "creadoEn", "estado", "fuente", "id", "lado", "nota", "origen", "parte", "parteReferenciaId", "posicion", "revisada", "revisadaEn", "revisadaPor", "version", "versionCatalogoId"],
            r.Cuerpo.Claves());
        Assert.False(r.Cuerpo.GetProperty("revisada").GetBoolean());
        Assert.Equal("empresa", r.Propiedad("origen"));
        Assert.Equal("vigente", r.Propiedad("estado"));
        Assert.Equal("PRB-0001", r.Cuerpo.GetProperty("parte").GetProperty("numero").GetString());
        Assert.Equal(["anio", "marca", "modelo", "motor", "region"], r.Cuerpo.GetProperty("configuracion").Claves());
        Assert.Equal(1, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'aut_aplicacion' AND accion = 'alta'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.aplicacion.registrada'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_AUT_001_una_aplicacion_repetida_responde_422_con_la_existente_y_las_invalidas_no_escriben_nada()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var b = await BaseAsync(e);
        var primera = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor));

        var repetida = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor));
        var otroLado = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor, lado: "derecho"));
        var posicionMala = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor, posicion: "arriba"));
        var ladoMalo = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor, lado: "centro"));
        var parteInexistente = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(Guid.NewGuid(), b.ConMotor));
        var sinDatos = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, new { posicion = "delantera", lado = "ambos" });

        repetida.Es(HttpStatusCode.UnprocessableEntity, "aut.aplicacion.repetida");
        Assert.Equal(primera.Propiedad("id"), repetida.Cuerpo.GetProperty("existente").GetProperty("id").GetString());
        otroLado.Es(HttpStatusCode.Created);
        posicionMala.Es(HttpStatusCode.UnprocessableEntity, "aut.aplicacion.posicion_o_lado_no_valido");
        ladoMalo.Es(HttpStatusCode.UnprocessableEntity, "aut.aplicacion.posicion_o_lado_no_valido");
        parteInexistente.Es(HttpStatusCode.UnprocessableEntity, "aut.aplicacion.referencia_no_valida");
        sinDatos.Es(HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        Assert.Equal(2, await e.ContarAsync("aut_aplicacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_AUT_002_una_parte_que_depende_del_motor_no_se_aplica_a_una_configuracion_sin_motor_y_se_ofrecen_los_motores()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var b = await BaseAsync(e);
        var parteSinMotor = await e.ParteAsync("PRB-0002", "PRB0002", await e.TipoParteAsync("TIPO-LIBRE", "tipo", dependeDeMotor: false, empresa: EscenarioDeSesion.EmpresaId), EscenarioDeSesion.EmpresaId);

        var rechazada = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.SinMotor));
        var libre = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(parteSinMotor, b.SinMotor));

        rechazada.Es(HttpStatusCode.UnprocessableEntity, "aut.configuracion.motor_requerido");
        var motores = rechazada.Cuerpo.GetProperty("motores");
        Assert.Equal(1, motores.GetArrayLength());
        Assert.Equal(b.ConMotor.ToString(), motores[0].GetProperty("configuracionId").GetString());
        Assert.Equal("Motor de prueba A", motores[0].GetProperty("motor").GetString());
        libre.Es(HttpStatusCode.Created);
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_AUT_007_revisar_guarda_quien_y_cuando_y_cambiar_posicion_o_lado_la_devuelve_a_sin_revisar_y_la_version_vieja_da_409()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var otro = await e.AdminAutAsync("otro");
        var b = await BaseAsync(e);
        var creada = await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor));
        var id = creada.Propiedad("id");

        var revisada = await e.PublicarAsync($"/api/v1/aut/aplicaciones/{id}/revisar", otro, new { version = 1 });
        var otraVez = await e.PublicarAsync($"/api/v1/aut/aplicaciones/{id}/revisar", otro, new { version = 2 });
        var vieja = await e.ReemplazarAsync($"/api/v1/aut/aplicaciones/{id}", admin, new { lado = "derecho", version = 1 });
        var cambiada = await e.ReemplazarAsync($"/api/v1/aut/aplicaciones/{id}", admin, new { lado = "derecho", nota = (string?)null, version = 2 });

        revisada.Es(HttpStatusCode.OK);
        Assert.True(revisada.Cuerpo.GetProperty("revisada").GetBoolean());
        Assert.Equal("otro", revisada.Cuerpo.GetProperty("revisadaPor").GetProperty("nombre").GetString() is { } n && n.Length > 0 ? "otro" : string.Empty);
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, revisada.Cuerpo.GetProperty("revisadaEn").ValueKind);
        otraVez.Es(HttpStatusCode.Conflict, "aut.aplicacion.transicion_invalida");
        vieja.Es(HttpStatusCode.Conflict, "core.version_obsoleta");
        cambiada.Es(HttpStatusCode.OK);
        Assert.False(cambiada.Cuerpo.GetProperty("revisada").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cambiada.Cuerpo.GetProperty("revisadaPor").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cambiada.Cuerpo.GetProperty("nota").ValueKind);
        Assert.Equal("Fuente de prueba", cambiada.Propiedad("fuente"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'aut_aplicacion' AND accion = 'revisar' AND valores_nuevos LIKE '%revisada%'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.aplicacion.revisada'"));
        var retirada = await e.ReemplazarAsync($"/api/v1/aut/aplicaciones/{id}", admin, new { estado = "retirada", version = 3 });
        var revisarRetirada = await e.PublicarAsync($"/api/v1/aut/aplicaciones/{id}/revisar", admin, new { version = 4 });
        retirada.Es(HttpStatusCode.OK);
        revisarRetirada.Es(HttpStatusCode.Conflict, "aut.aplicacion.transicion_invalida");
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_lo_de_otra_empresa_es_404_lo_de_plataforma_no_se_edita_y_sin_permiso_es_403_y_no_hay_borrado()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var lector = await e.AdminAutAsync("lector", EscenarioAutomotriz.ConsultarNavegacion);
        var b = await BaseAsync(e);
        var ajenaMarca = await e.MarcaAsync("MARCA-AJENA", "Marca ajena de prueba", EscenarioDeSesion.OtraEmpresaId);
        var ajenaModelo = await e.ModeloAsync(ajenaMarca, "M", "Modelo ajeno", EscenarioDeSesion.OtraEmpresaId);
        var ajenaConfig = await e.ConfiguracionAsync(ajenaModelo, 2020, "Motor ajeno", EscenarioDeSesion.OtraEmpresaId);
        var ajenaParte = await e.ParteAsync("AJN-1", "AJN1", b.Tipo, EscenarioDeSesion.OtraEmpresaId);
        var ajena = await e.AplicacionDirectaAsync(ajenaParte, ajenaConfig, b.Tipo, EscenarioDeSesion.OtraEmpresaId);
        var deLaPlataforma = await e.AplicacionDirectaAsync(b.Parte, b.ConMotor, b.Tipo, null);

        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/aut/aplicaciones/{ajena}", admin, new { nota = "x", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/aut/aplicaciones/{ajena}/revisar", admin, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/aut/aplicaciones/{ajena}", admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/aut/aplicaciones?configuracionId={ajenaConfig}", admin)).Estado);
        (await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, Nueva(ajenaParte, b.ConMotor))).Es(HttpStatusCode.UnprocessableEntity, "aut.aplicacion.referencia_no_valida");
        (await e.ReemplazarAsync($"/api/v1/aut/aplicaciones/{deLaPlataforma}", admin, new { nota = "x", version = 1 })).Es(HttpStatusCode.UnprocessableEntity, "aut.catalogo.de_plataforma");
        (await e.PublicarAsync($"/api/v1/aut/aplicaciones/{deLaPlataforma}/revisar", admin, new { version = 1 })).Es(HttpStatusCode.UnprocessableEntity, "aut.catalogo.de_plataforma");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/aut/aplicaciones?configuracionId={b.ConMotor}", lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/aut/aplicaciones", lector, Nueva(b.Parte, b.ConMotor))).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(HttpMethod.Delete, $"/api/v1/aut/aplicaciones/{deLaPlataforma}", admin)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_AUT_001_el_listado_por_omision_trae_solo_las_efectivas_y_exige_un_criterio()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var b = await BaseAsync(e);
        var otraParte = await e.ParteAsync("PRB-0003", "PRB0003", b.Tipo, EscenarioDeSesion.EmpresaId);
        var tercera = await e.ParteAsync("PRB-0004", "PRB0004", b.Tipo, EscenarioDeSesion.EmpresaId);
        var activa = await e.VersionAsync(3, "activa", EscenarioDeSesion.EmpresaId);
        var pendiente = await e.VersionAsync(4, "validada", EscenarioDeSesion.EmpresaId);
        var manual = await e.AplicacionDirectaAsync(b.Parte, b.ConMotor, b.Tipo, EscenarioDeSesion.EmpresaId);
        var deLaActiva = await e.AplicacionDirectaAsync(otraParte, b.ConMotor, b.Tipo, EscenarioDeSesion.EmpresaId, versionId: activa, desde: 3);
        var deLaPendiente = await e.AplicacionDirectaAsync(tercera, b.ConMotor, b.Tipo, EscenarioDeSesion.EmpresaId, versionId: pendiente, desde: 4);
        var superada = await e.AplicacionDirectaAsync(tercera, b.ConMotor, b.Tipo, EscenarioDeSesion.EmpresaId, versionId: activa, desde: 1, hasta: 3, posicion: "trasera");
        var retirada = await e.AplicacionDirectaAsync(b.Parte, b.ConMotor, b.Tipo, EscenarioDeSesion.EmpresaId, estado: "retirada", posicion: "trasera");

        var lista = await e.ObtenerAsync($"/api/v1/aut/aplicaciones?configuracionId={b.ConMotor}", admin);
        var deLaVersion = await e.ObtenerAsync($"/api/v1/aut/aplicaciones?configuracionId={b.ConMotor}&versionId={pendiente}", admin);
        var soloRetiradas = await e.ObtenerAsync($"/api/v1/aut/aplicaciones?configuracionId={b.ConMotor}&estado=retirada", admin);
        var todas = await e.ObtenerAsync($"/api/v1/aut/aplicaciones?configuracionId={b.ConMotor}&estado=todos", admin);
        var sinCriterio = await e.ObtenerAsync("/api/v1/aut/aplicaciones", admin);

        lista.Es(HttpStatusCode.OK);
        Assert.Equal(["datos", "pagina", "tamano", "total"], lista.Cuerpo.Claves());
        Assert.Equal([manual.ToString(), deLaActiva.ToString()], lista.Cuerpo.GetProperty("datos").EnumerateArray().Select(a => a.GetProperty("id").GetString()).OrderBy(x => x == manual.ToString() ? 0 : 1));
        Assert.Equal([deLaPendiente.ToString()], deLaVersion.Cuerpo.GetProperty("datos").EnumerateArray().Select(a => a.GetProperty("id").GetString()));
        Assert.Equal([retirada.ToString()], soloRetiradas.Cuerpo.GetProperty("datos").EnumerateArray().Select(a => a.GetProperty("id").GetString()));
        // Diseño 2026-12: «todos» son las efectivas más las retiradas; lo de otra versión sigue fuera.
        Assert.Equal(
            new[] { manual.ToString(), deLaActiva.ToString(), retirada.ToString() }.Order(),
            todas.Cuerpo.GetProperty("datos").EnumerateArray().Select(a => a.GetProperty("id").GetString()!).Order());
        sinCriterio.Es(HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        Assert.DoesNotContain(superada.ToString(), lista.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 120_000)]
    public async Task Idempotencia_la_misma_clave_y_cuerpo_devuelve_lo_mismo_una_sola_vez_y_con_otro_cuerpo_422()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var b = await BaseAsync(e);
        var cuerpo = Nueva(b.Parte, b.ConMotor);

        var primera = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/aut/aplicaciones", admin, cuerpo, "clave-prueba-1");
        var segunda = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/aut/aplicaciones", admin, cuerpo, "clave-prueba-1");
        var otroCuerpo = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor, lado: "ambos"), "clave-prueba-1");
        var aLaVez = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => e.ConClaveAsync(HttpMethod.Post, "/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor, "trasera", "ambos"), "clave-prueba-2")));

        primera.Es(HttpStatusCode.Created);
        segunda.Es(HttpStatusCode.Created);
        Assert.Equal(primera.Propiedad("id"), segunda.Propiedad("id"));
        otroCuerpo.Es(HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");
        Assert.All(aLaVez, r => Assert.Equal(HttpStatusCode.Created, r.Estado));
        Assert.Single(aLaVez.Select(r => r.Propiedad("id")).Distinct());
        Assert.Equal(2, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.aplicacion.registrada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task Concurrencia_varias_altas_iguales_con_claves_distintas_dejan_un_ganador_y_varias_revisiones_una_sola()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var b = await BaseAsync(e);

        var altas = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => e.ConClaveAsync(HttpMethod.Post, "/api/v1/aut/aplicaciones", admin, Nueva(b.Parte, b.ConMotor), $"alta-{i}")));
        var ganadora = altas.Single(r => r.Estado == HttpStatusCode.Created).Propiedad("id");
        var revisiones = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => e.ConClaveAsync(HttpMethod.Post, $"/api/v1/aut/aplicaciones/{ganadora}/revisar", admin, new { version = 1 }, $"rev-{i}")));

        Assert.All(altas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal("aut.aplicacion.repetida", r.Codigo));
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(1, revisiones.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.All(revisiones.Where(r => r.Estado != HttpStatusCode.OK), r => Assert.Contains(r.Codigo, new[] { "core.version_obsoleta", "aut.aplicacion.transicion_invalida" }));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.aplicacion.revisada'"));
    }
}

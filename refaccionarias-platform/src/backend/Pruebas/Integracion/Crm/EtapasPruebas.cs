using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>SPEC-CRM-002 §4, §7 y §9 (IT-417): etapas del embudo. Solo las configura quien tiene <c>crm.etapa.administrar</c>; los datos son de la empresa de la sesión.</summary>
public sealed class EtapasPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_T07_crear_etapa_exige_el_permiso_de_etapas_rechaza_empresa_y_sucursal_del_cuerpo_y_deja_bitacora()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        var vendedor = await e.VendedorOpAsync("vendedor");

        var sinPermiso = await e.PublicarAsync("/api/v1/crm/etapas", vendedor.Token, new { nombre = "Contacto", orden = 1, probabilidadBase = 10, tipo = "abierta" });
        var conEmpresa = await e.PublicarAsync(
            "/api/v1/crm/etapas", config.Token, new { nombre = "Contacto", orden = 1, probabilidadBase = 10, tipo = "abierta", empresaId = EscenarioDeSesion.OtraEmpresaId });
        var conSucursal = await e.PublicarAsync(
            "/api/v1/crm/etapas", config.Token, new { nombre = "Contacto", orden = 1, probabilidadBase = 10, tipo = "abierta", sucursalId = EscenarioDeSesion.OtraSucursalId });

        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, conEmpresa.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, conSucursal.Estado);
        Assert.Equal(0, await e.ContarAsync("crm_etapa"));

        var bien = await e.PublicarAsync("/api/v1/crm/etapas", config.Token, new { nombre = "  Contacto  ", orden = 1, probabilidadBase = 10, tipo = "abierta" });
        Assert.Equal(HttpStatusCode.Created, bien.Estado);
        Assert.Equal("Contacto", bien.Cuerpo.GetProperty("nombre").GetString());
        Assert.True(bien.Cuerpo.GetProperty("activa").GetBoolean());
        Assert.Equal(1, bien.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(1, await e.ContarAsync("crm_etapa", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND nombre = 'Contacto'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_etapa' AND accion = 'alta'"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("", 1, 10, "abierta")]
    [InlineData("Etapa", -1, 10, "abierta")]
    [InlineData("Etapa", 1, 101, "abierta")]
    [InlineData("Etapa", 1, -1, "abierta")]
    [InlineData("Etapa", 1, 10, "cerrada")]
    public async Task AC_CRM_05_una_etapa_con_datos_invalidos_es_422_sin_fila_ni_bitacora(string nombre, int orden, int probabilidad, string tipo)
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");

        var r = await e.PublicarAsync("/api/v1/crm/etapas", config.Token, new { nombre, orden, probabilidadBase = probabilidad, tipo });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("core.datos_invalidos", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("crm_etapa"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'crm_etapa'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_el_nombre_de_la_etapa_no_se_repite_en_la_empresa_aunque_cambie_la_mayuscula()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        _ = await e.EtapaAsync(config, "Contacto", 1, 10, "abierta");

        var repetida = await e.PublicarAsync("/api/v1/crm/etapas", config.Token, new { nombre = "CONTACTO", orden = 2, probabilidadBase = 20, tipo = "abierta" });

        Assert.Equal("core.datos_invalidos", repetida.Codigo);
        Assert.Equal(1, await e.ContarAsync("crm_etapa"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_cambiar_una_etapa_compara_version_no_sube_si_no_cambia_nada_y_un_null_explicito_no_vacia_un_obligatorio()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        var vendedor = await e.VendedorOpAsync("vendedor");
        var id = await e.EtapaAsync(config, "Contacto", 1, 10, "abierta");
        var ruta = $"/api/v1/crm/etapas/{id}";

        var sinPermiso = await e.ReemplazarAsync(ruta, vendedor.Token, new { nombre = "Otro", version = 1 });
        var sinVersion = await e.ReemplazarAsync(ruta, config.Token, new { nombre = "Otro" });
        var nulo = await e.ReemplazarAsync(ruta, config.Token, new { nombre = (string?)null, version = 1 });
        var igual = await e.ReemplazarAsync(ruta, config.Token, new { nombre = "Contacto", version = 1 });
        var cambia = await e.ReemplazarAsync(ruta, config.Token, new { nombre = "Primer contacto", probabilidadBase = 15, version = 1 });
        var vieja = await e.ReemplazarAsync(ruta, config.Token, new { nombre = "Tarde", version = 1 });
        var ajena = await e.ReemplazarAsync($"/api/v1/crm/etapas/{Guid.NewGuid()}", config.Token, new { nombre = "Nada", version = 1 });

        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal("core.datos_invalidos", sinVersion.Codigo);
        Assert.Equal("core.datos_invalidos", nulo.Codigo);
        Assert.Equal(1, igual.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(2, cambia.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(15, cambia.Cuerpo.GetProperty("probabilidadBase").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, ajena.Estado);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_etapa' AND accion = 'cambio'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_una_etapa_de_otra_empresa_no_existe_para_quien_pregunta()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        var id = await e.EtapaAsync(config, "Contacto", 1, 10, "abierta");
        await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE crm_etapa SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{id}'); SET foreign_key_checks = 1");

        var cambio = await e.ReemplazarAsync($"/api/v1/crm/etapas/{id}", config.Token, new { nombre = "Robada", version = 1 });
        var lista = await e.ObtenerAsync("/api/v1/crm/etapas", config.Token);

        Assert.Equal(HttpStatusCode.NotFound, cambio.Estado);
        Assert.Equal(0, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, await e.ContarAsync("crm_etapa", "nombre = 'Contacto'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_leer_etapas_pide_uno_de_tres_permisos_y_se_ordena_por_orden()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        var vendedor = await e.VendedorOpAsync("vendedor");
        var solo = await e.UsuarioAsync("solo", EscenarioCrm.Registrar);
        _ = await e.EtapaAsync(config, "Segunda", 2, 50, "abierta");
        _ = await e.EtapaAsync(config, "Primera", 1, 10, "abierta");

        var delVendedor = await e.ObtenerAsync("/api/v1/crm/etapas", vendedor.Token);
        var sinPermiso = await e.ObtenerAsync("/api/v1/crm/etapas", solo.Token);
        var filtrada = await e.ObtenerAsync("/api/v1/crm/etapas?tipo=ganada", vendedor.Token);
        var malTipo = await e.ObtenerAsync("/api/v1/crm/etapas?tipo=otra", vendedor.Token);

        Assert.Equal(["Primera", "Segunda"], delVendedor.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("nombre").GetString()!));
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(0, filtrada.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("core.datos_invalidos", malTipo.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_desactivar_una_etapa_con_oportunidades_abiertas_es_422_en_uso_y_sin_abiertas_funciona_y_la_cerrada_sigue_legible()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        var ana = await e.VendedorOpAsync("ana");
        var et = await e.EtapasAsync(config);
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");
        var op = await e.OportunidadOkAsync(ana, cliente);
        _ = await e.PublicarAsync(EscenarioOportunidades.Ruta(op, "avanzar"), ana.Token, new { etapaId = et.Propuesta, version = 1 });

        var enUso = await e.ReemplazarAsync($"/api/v1/crm/etapas/{et.Propuesta}", config.Token, new { activa = false, version = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, enUso.Estado);
        Assert.Equal("crm.etapa.en_uso", enUso.Codigo);
        Assert.Equal(0, await e.ContarAsync("crm_etapa", $"id = UUID_TO_BIN('{et.Propuesta}') AND activa = 0"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'crm_etapa' AND accion = 'cambio'"));

        var ganada = await e.PublicarAsync(EscenarioOportunidades.Ruta(op, "ganar"), ana.Token, new { version = 2 });
        Assert.Equal(HttpStatusCode.OK, ganada.Estado);
        var sinAbiertas = await e.ReemplazarAsync($"/api/v1/crm/etapas/{et.Propuesta}", config.Token, new { activa = false, version = 1 });
        var ganadaDesactivada = await e.ReemplazarAsync($"/api/v1/crm/etapas/{et.Ganada}", config.Token, new { activa = false, version = 1 });
        var leida = await e.ObtenerAsync(EscenarioOportunidades.Ruta(op), ana.Token);

        Assert.Equal(HttpStatusCode.OK, sinAbiertas.Estado);
        Assert.False(sinAbiertas.Cuerpo.GetProperty("activa").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, ganadaDesactivada.Estado);
        Assert.Equal(HttpStatusCode.OK, leida.Estado);
        Assert.Equal("ganada", leida.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("Ganada", leida.Cuerpo.GetProperty("etapa").GetProperty("nombre").GetString());
        Assert.Equal(2, leida.Cuerpo.GetProperty("historial").GetArrayLength());
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_una_oportunidad_nueva_nace_en_la_primera_etapa_abierta_activa_y_sin_ninguna_es_422()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        var ana = await e.VendedorOpAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");

        var sinEtapas = await e.OportunidadAsync(ana, cliente);
        var et = await e.EtapasAsync(config);
        _ = await e.ReemplazarAsync($"/api/v1/crm/etapas/{et.Contacto}", config.Token, new { activa = false, version = 1 });
        var enSegunda = await e.OportunidadAsync(ana, cliente);

        Assert.Equal("core.datos_invalidos", sinEtapas.Codigo);
        Assert.Contains(sinEtapas.Cuerpo.GetProperty("detalle").EnumerateArray(), d => d.GetProperty("campo").GetString() == "etapa");
        Assert.Equal(0, await e.ContarAsync("crm_oportunidad", "titulo = 'Flotilla norte' AND estado = 'abierta' AND probabilidad = 10"));
        Assert.Equal("Propuesta", enSegunda.Cuerpo.GetProperty("etapa").GetProperty("nombre").GetString());
        Assert.Equal(50, enSegunda.Cuerpo.GetProperty("probabilidad").GetInt32());
    }
}

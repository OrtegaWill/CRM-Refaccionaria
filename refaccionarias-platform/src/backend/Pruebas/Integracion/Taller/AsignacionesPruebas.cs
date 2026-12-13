using System.Net;
using System.Text.Json;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-399 (OC-08), criterios 1 a 8, 10 a 12 por HTTP (SPEC-TAL-003 §6.1: técnicos, bahías y asignaciones; CP-TAL-53; BR-TAL-016 solo advertencias; DEC-209 D4). Los literales del contrato van escritos aquí
/// (L4) y los datos son ficticios. El criterio 7 (asignar en entregada o cancelada) queda para T2: en T1 ninguna ruta lleva una orden a esos estados y no se simula escribiendo en la base.
/// </summary>
public sealed class AsignacionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Tecnicos = "/api/v1/tal/tecnicos";
    private const string Bahias = "/api/v1/tal/bahias";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static string Asignaciones(string orden) => $"{EscenarioTaller.Ruta}/{orden}/asignaciones";

    /// <summary>Un usuario con lo mínimo de un mecánico, dado de alta como técnico por el jefe. Devuelve su usuario, su token y el identificador del técnico.</summary>
    private static async Task<(Guid UsuarioId, string Token, string TecnicoId)> TecnicoAsync(MundoDeTaller m, string nombre, params string[] permisos)
    {
        var (usuario, _) = await m.E.CrearUsuarioConRolAsync(nombre, permisos.Length == 0 ? ["tal.orden.consultar", "tal.actividad.registrar"] : permisos);
        var alta = await m.E.PublicarAsync(Tecnicos, m.Asesor, new { usuarioId = usuario.Id, especialidades = "Frenos" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        return (usuario.Id, await m.E.TokenDeAsync(nombre), alta.Propiedad("id")!);
    }

    private static async Task<string> BahiaAsync(MundoDeTaller m, string codigo, object? tipos = null)
    {
        var r = await m.E.PublicarAsync(Bahias, m.Asesor, new { codigo, nombre = "Bahía " + codigo, tiposUnidad = tipos });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static async Task<int> VersionAsync(MundoDeTaller m, string orden, string? token = null)
    {
        var r = await m.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden}", token ?? m.Asesor);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    /// <summary>Una orden abierta y con el motivo de la falta de firma (DEC-209, D4): lista para asignar el diagnóstico.</summary>
    private static async Task<string> ConMotivoAsync(MundoDeTaller m, string? unidad = null)
    {
        var abierta = await m.AbiertaAsync(unidad is null ? null : EscenarioTaller.Apertura(m.Cliente, unidad));
        var id = abierta.Propiedad("id")!;
        var r = await m.E.PublicarAsync($"{EscenarioTaller.Ruta}/{id}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = 1 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return id;
    }

    private static async Task<RespuestaHttp> AsignarAsync(
        MundoDeTaller m, string orden, string papel, string tecnico, string? bahia = null, string? motivo = null, string? asignacionId = null, string? token = null, string? clave = null, int? version = null)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["asignacionId"] = asignacionId ?? EscenarioTaller.NuevoId(),
            ["papel"] = papel,
            ["tecnicoId"] = tecnico,
            ["bahiaId"] = bahia,
            ["motivoCambio"] = motivo,
            ["version"] = version ?? await VersionAsync(m, orden),
        };
        return await m.E.ConClaveAsync(HttpMethod.Post, Asignaciones(orden), token ?? m.Asesor, cuerpo, clave ?? EscenarioTaller.NuevoId());
    }

    [Fact(Timeout = 180_000)]
    public async Task AC1_tecnicos_usuario_valido_unico_con_alta_baja_y_filtro_de_activos_CP_TAL_53()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("tecnico-a", ["tal.orden.consultar"]);
        var (inactivo, _) = await e.CrearUsuarioConRolAsync("tecnico-b", ["tal.orden.consultar"]);
        await e.EjecutarAsync($"UPDATE core_usuario SET estado = 'desactivado' WHERE id = UUID_TO_BIN('{inactivo.Id}')");

        var inexistente = await e.PublicarAsync(Tecnicos, m.Asesor, new { usuarioId = Guid.NewGuid() });
        var deBaja = await e.PublicarAsync(Tecnicos, m.Asesor, new { usuarioId = inactivo.Id });
        var alta = await e.PublicarAsync(Tecnicos, m.Asesor, new { usuarioId = usuario.Id, especialidades = "Frenos" });
        var repetido = await e.PublicarAsync(Tecnicos, m.Asesor, new { usuarioId = usuario.Id });
        var sinPermiso = await e.PublicarAsync(Tecnicos, m.Lector, new { usuarioId = usuario.Id });
        var id = alta.Propiedad("id")!;
        var editado = await e.ReemplazarAsync($"{Tecnicos}/{id}", m.Asesor, new { especialidades = "Frenos y suspensión", version = 1 });
        var vieja = await e.ReemplazarAsync($"{Tecnicos}/{id}", m.Asesor, new { especialidades = "x", version = 1 });
        var apagado = await e.ReemplazarAsync($"{Tecnicos}/{id}", m.Asesor, new { activo = false, version = 2 });
        var activos = await e.ObtenerAsync(Tecnicos + "?activo=true", m.Asesor);
        var todos = await e.ObtenerAsync(Tecnicos, m.Asesor);
        var malFormada = await e.ObtenerAsync(Tecnicos + "?activo=quiza", m.Asesor);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, inexistente.Estado);
        Assert.Equal("tal.tecnico.usuario_no_valido", inexistente.Codigo);
        Assert.Equal("tal.tecnico.usuario_no_valido", deBaja.Codigo);
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.Equal(HttpStatusCode.Conflict, repetido.Estado);
        Assert.Equal("tal.tecnico.ya_registrado", repetido.Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal("Persona tecnico-a", alta.Cuerpo.GetProperty("usuario").GetProperty("nombre").GetString());
        Assert.Equal("Frenos y suspensión", editado.Cuerpo.GetProperty("especialidades").GetString());
        Assert.Equal(2, editado.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.False(apagado.Cuerpo.GetProperty("activo").GetBoolean());
        Assert.Equal(0, activos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, todos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, malFormada.Estado);
        Assert.Equal(1, await e.ContarAsync("tal_tecnico"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.tecnico.registrado'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.tecnico.actualizado'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC1_y_AC2_no_se_desactiva_lo_que_tiene_asignacion_vigente_y_un_inactivo_no_se_asigna()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var (_, _, tecnico) = await TecnicoAsync(m, "tecnico-a");
        var bahia = await BahiaAsync(m, "B1");
        var orden = await ConMotivoAsync(m);
        var folio = (await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden}", m.Asesor)).Propiedad("folio");
        Assert.Equal(HttpStatusCode.Created, (await AsignarAsync(m, orden, "diagnostico", tecnico, bahia)).Estado);

        var conTrabajo = await e.ReemplazarAsync($"{Tecnicos}/{tecnico}", m.Asesor, new { activo = false, version = 1 });
        var bahiaOcupada = await e.ReemplazarAsync($"{Bahias}/{bahia}", m.Asesor, new { activa = false, version = 1 });
        var lista = await e.ObtenerAsync(Bahias, m.Asesor);
        var otroTecnico = await TecnicoAsync(m, "tecnico-b");
        var otraBahia = await BahiaAsync(m, "B2");
        _ = await e.ReemplazarAsync($"{Tecnicos}/{otroTecnico.TecnicoId}", m.Asesor, new { activo = false, version = 1 });
        _ = await e.ReemplazarAsync($"{Bahias}/{otraBahia}", m.Asesor, new { activa = false, version = 1 });
        var tecnicoInactivo = await AsignarAsync(m, orden, "apoyo", otroTecnico.TecnicoId);
        var bahiaInactiva = await AsignarAsync(m, orden, "apoyo", tecnico, otraBahia);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, conTrabajo.Estado);
        Assert.Equal("tal.tecnico.con_trabajo_abierto", conTrabajo.Codigo);
        Assert.Equal(folio, conTrabajo.Cuerpo.GetProperty("folios")[0].GetString());
        Assert.Equal("tal.bahia.ocupada", bahiaOcupada.Codigo);
        Assert.Equal(orden, lista.Cuerpo.GetProperty("datos")[0].GetProperty("ocupadaPor")[0].GetProperty("ordenId").GetString());
        Assert.Equal(folio, lista.Cuerpo.GetProperty("datos")[0].GetProperty("ocupadaPor")[0].GetProperty("folio").GetString());
        Assert.Equal("tal.tecnico.inactivo", tecnicoInactivo.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tecnicoInactivo.Estado);
        Assert.Equal("tal.bahia.inactiva", bahiaInactiva.Codigo);
        Assert.Equal(1, await e.ContarAsync("tal_asignacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC2_bahias_con_codigo_unico_por_sucursal_y_tipos_de_unidad()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var ajeno = await e.UsuarioEnLaSegundaSucursalAsync("jefe-norte", EscenarioTaller.PermisosDelAsesor);

        var primera = await e.PublicarAsync(Bahias, m.Asesor, new { codigo = "B1", nombre = "Bahía uno", tiposUnidad = new[] { m.Tipo } });
        var repetida = await e.PublicarAsync(Bahias, m.Asesor, new { codigo = "B1", nombre = "Otra" });
        var enOtraSucursal = await e.DesdeLaSegundaAsync(HttpMethod.Post, Bahias, ajeno, new { codigo = "B1", nombre = "Bahía norte" });
        var sinCodigo = await e.PublicarAsync(Bahias, m.Asesor, new { nombre = "Sin código" });
        var vistaNorte = await e.DesdeLaSegundaAsync(HttpMethod.Get, Bahias, ajeno);
        var ajenaDesdeAqui = await e.ReemplazarAsync($"{Bahias}/{enOtraSucursal.Propiedad("id")}", m.Asesor, new { nombre = "x", version = 1 });
        var cambio = await e.ReemplazarAsync($"{Bahias}/{primera.Propiedad("id")}", m.Asesor, new { nombre = "Bahía uno bis", tiposUnidad = (object?)null, version = 1 });

        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        Assert.Equal(m.Tipo, primera.Cuerpo.GetProperty("tiposUnidad")[0].GetString());
        Assert.Equal(HttpStatusCode.Conflict, repetida.Estado);
        Assert.Equal("tal.bahia.codigo_repetido", repetida.Codigo);
        Assert.Equal(HttpStatusCode.Created, enOtraSucursal.Estado);
        Assert.Equal("core.datos_invalidos", sinCodigo.Codigo);
        Assert.Equal(1, vistaNorte.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, ajenaDesdeAqui.Estado);
        Assert.Equal("core.no_existe", ajenaDesdeAqui.Codigo);
        Assert.Equal(JsonValueKind.Null, cambio.Cuerpo.GetProperty("tiposUnidad").ValueKind);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.bahia.actualizada'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.bahia.registrada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC3_fila_2_el_diagnostico_pasa_a_en_diagnostico_solo_con_firma_o_motivo_DEC_209_D4()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var (_, _, tecnico) = await TecnicoAsync(m, "tecnico-a");
        var sinFirma = (await m.AbiertaAsync()).Propiedad("id")!;

        var rechazada = await AsignarAsync(m, sinFirma, "diagnostico", tecnico);
        var igual = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{sinFirma}", m.Asesor);
        var apoyoSinAceptar = await AsignarAsync(m, sinFirma, "apoyo", tecnico);
        var conMotivo = await ConMotivoAsync(m, (await m.OtraUnidadAsync("OTRA-1")).Unidad);
        var versionAntes = await VersionAsync(m, conMotivo);
        var asignada = await AsignarAsync(m, conMotivo, "diagnostico", tecnico);
        var bitacora = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{conMotivo}/bitacora", m.Asesor);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazada.Estado);
        Assert.Equal("tal.recepcion.sin_aceptacion", rechazada.Codigo);
        Assert.Equal("recibida", igual.Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{sinFirma}') AND papel = 'diagnostico'"));
        Assert.Equal(HttpStatusCode.Created, apoyoSinAceptar.Estado);
        Assert.Equal("recibida", (await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{sinFirma}", m.Asesor)).Propiedad("estado"));
        Assert.Equal(HttpStatusCode.Created, asignada.Estado);
        Assert.Equal("enDiagnostico", asignada.Propiedad("estadoOrden"));
        Assert.Equal(versionAntes + 1, asignada.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("diagnostico", asignada.Cuerpo.GetProperty("asignacion").GetProperty("papel").GetString());
        Assert.Equal("Persona tecnico-a", asignada.Cuerpo.GetProperty("asignacion").GetProperty("tecnico").GetProperty("nombre").GetString());
        Assert.Contains("asignar", (await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{conMotivo}", m.Asesor)).Cuerpo.GetProperty("acciones").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(2, await e.ContarAsync("tal_orden_evento", $"orden_id = UUID_TO_BIN('{conMotivo}') AND numero >= 3"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", $"orden_id = UUID_TO_BIN('{conMotivo}') AND accion = 'asignada' AND estado_nuevo IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", $"orden_id = UUID_TO_BIN('{conMotivo}') AND estado_anterior = 'recibida' AND estado_nuevo = 'en_diagnostico'"));
        Assert.Contains("asignada", bitacora.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("accion").GetString()));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC4_reasignar_el_mismo_papel_pide_motivo_cierra_la_anterior_y_no_cambia_el_estado()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var b = await TecnicoAsync(m, "tecnico-b");
        var orden = await ConMotivoAsync(m);
        var primera = await AsignarAsync(m, orden, "diagnostico", a.TecnicoId);
        var primeraId = primera.Cuerpo.GetProperty("asignacion").GetProperty("id").GetString()!;

        var sinMotivo = await AsignarAsync(m, orden, "diagnostico", b.TecnicoId);
        var conMotivo = await AsignarAsync(m, orden, "diagnostico", b.TecnicoId, motivo: "Salió de vacaciones");
        var lista = await e.ObtenerAsync(Asignaciones(orden), m.Asesor);
        var responsable = await AsignarAsync(m, orden, "responsable", a.TecnicoId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinMotivo.Estado);
        Assert.Equal("tal.asignacion.motivo_requerido", sinMotivo.Codigo);
        Assert.Equal(HttpStatusCode.Created, conMotivo.Estado);
        Assert.Equal("enDiagnostico", conMotivo.Propiedad("estadoOrden"));
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"id = UUID_TO_BIN('{primeraId}') AND hasta IS NOT NULL AND motivo_cambio = 'Salió de vacaciones'"));
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{orden}') AND papel = 'diagnostico' AND hasta IS NULL"));
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Created, responsable.Estado);
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", $"orden_id = UUID_TO_BIN('{orden}') AND estado_nuevo = 'en_diagnostico'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.asignacion.cerrada'"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.asignacion.registrada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC5_dos_asignaciones_simultaneas_del_responsable_con_barrera_dejan_una_vigente_y_la_segunda_ve_la_version_nueva()
    {
        var falla = new FallaDeTaller();
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, falla);
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var b = await TecnicoAsync(m, "tecnico-b");
        var orden = await ConMotivoAsync(m);
        var version = await VersionAsync(m, orden);

        // Con la barrera, las dos peticiones leen la orden al mismo tiempo; solo el bloqueo de la orden (FOR UPDATE) las serializa.
        falla.BarreraDeAsignacion = new Barrier(2);
        var respuestas = await Task.WhenAll(
            AsignarAsync(m, orden, "responsable", a.TecnicoId, version: version), AsignarAsync(m, orden, "responsable", b.TecnicoId, version: version));
        falla.BarreraDeAsignacion = null;

        // El bloqueo de la orden impide que las dos lean a la vez: la segunda espera y la barrera vence. Sin FOR UPDATE llegan juntas y solo la llave única (con un reintento) evita el daño.
        Assert.False(falla.LlegaronJuntas, "Las dos peticiones leyeron la orden a la vez: falta el bloqueo FOR UPDATE.");

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        var perdedora = respuestas.Single(r => r.Estado != HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Conflict, perdedora.Estado);
        Assert.Equal("core.version_obsoleta", perdedora.Codigo);
        Assert.Equal(version + 1, await VersionAsync(m, orden));
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{orden}') AND papel = 'responsable' AND hasta IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{orden}')"));

        // Sin motivo y con la versión vigente, el segundo responsable pide el motivo del cambio.
        var sinMotivo = await AsignarAsync(m, orden, "responsable", b.TecnicoId);
        Assert.Equal("tal.asignacion.motivo_requerido", sinMotivo.Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC6_bahia_ocupada_o_de_otro_tipo_advierte_y_no_detiene_BR_TAL_016_es_de_V1()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var b = await TecnicoAsync(m, "tecnico-b");
        var ajeno = await BahiaAsync(m, "B1", new[] { Guid.NewGuid() });
        var libre = await BahiaAsync(m, "B2");
        var uno = await ConMotivoAsync(m);
        var dos = await ConMotivoAsync(m, (await m.OtraUnidadAsync("OTRA-1")).Unidad);

        var primera = await AsignarAsync(m, uno, "responsable", a.TecnicoId, libre);
        var ocupada = await AsignarAsync(m, dos, "responsable", b.TecnicoId, libre);
        var deOtroTipo = await AsignarAsync(m, dos, "apoyo", b.TecnicoId, ajeno);

        Assert.Empty(primera.Cuerpo.GetProperty("advertencias").EnumerateArray());
        Assert.Equal(HttpStatusCode.Created, ocupada.Estado);
        Assert.Equal("tal.bahia.ocupada", ocupada.Cuerpo.GetProperty("advertencias")[0].GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.Created, deOtroTipo.Estado);
        Assert.Equal("tal.bahia.tipo_unidad", deOtroTipo.Cuerpo.GetProperty("advertencias")[0].GetProperty("codigo").GetString());
        Assert.Equal(3, await e.ContarAsync("tal_asignacion"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC8_retirar_cierra_el_apoyo_y_rechaza_responsable_y_diagnostico_sin_cambiar_nada()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var orden = await ConMotivoAsync(m);
        var diagnostico = (await AsignarAsync(m, orden, "diagnostico", a.TecnicoId)).Cuerpo.GetProperty("asignacion").GetProperty("id").GetString()!;
        var apoyo = (await AsignarAsync(m, orden, "apoyo", a.TecnicoId)).Cuerpo.GetProperty("asignacion").GetProperty("id").GetString()!;

        var rechazada = await e.PublicarAsync($"{Asignaciones(orden)}/{diagnostico}/retirar", m.Asesor, new { motivo = "Ya no" });
        var sinMotivo = await e.PublicarAsync($"{Asignaciones(orden)}/{apoyo}/retirar", m.Asesor, new { motivo = " " });
        var retirada = await e.PublicarAsync($"{Asignaciones(orden)}/{apoyo}/retirar", m.Asesor, new { motivo = "Terminó su parte" });
        var otraVez = await e.PublicarAsync($"{Asignaciones(orden)}/{apoyo}/retirar", m.Asesor, new { motivo = "Otra vez" });
        var inexistente = await e.PublicarAsync($"{Asignaciones(orden)}/{Guid.NewGuid()}/retirar", m.Asesor, new { motivo = "x" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazada.Estado);
        Assert.Equal("tal.asignacion.no_retirable", rechazada.Codigo);
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"id = UUID_TO_BIN('{diagnostico}') AND hasta IS NULL"));
        Assert.Equal("core.datos_invalidos", sinMotivo.Codigo);
        Assert.Equal(HttpStatusCode.OK, retirada.Estado);
        Assert.NotNull(retirada.Propiedad("hasta"));
        Assert.Equal("tal.asignacion.no_retirable", otraVez.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"id = UUID_TO_BIN('{apoyo}') AND hasta IS NOT NULL AND motivo_cambio = 'Terminó su parte'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.asignacion.cerrada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", $"orden_id = UUID_TO_BIN('{orden}') AND accion = 'asignacion_retirada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC9_el_mecanico_solo_ve_las_ordenes_donde_tiene_asignacion_vigente_SPEC_TAL_001_prueba_8()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var mecanico = await TecnicoAsync(m, "mecanico-a");
        var otro = await TecnicoAsync(m, "mecanico-b");
        var suya = await ConMotivoAsync(m);
        var ajena = await ConMotivoAsync(m, (await m.OtraUnidadAsync("OTRA-1")).Unidad);
        var asignacion = (await AsignarAsync(m, suya, "diagnostico", mecanico.TecnicoId)).Cuerpo.GetProperty("asignacion").GetProperty("id").GetString()!;
        _ = await AsignarAsync(m, ajena, "diagnostico", otro.TecnicoId);
        var rutas = new[] { "", "/bitacora", "/recepcion", "/recepcion/pdf", "/asignaciones" };

        async Task<HttpStatusCode> EstadoAsync(string orden, string ruta) => (await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden}{ruta}", mecanico.Token)).Estado;

        var ve = new List<HttpStatusCode>();
        foreach (var ruta in rutas)
        {
            ve.Add(await EstadoAsync(suya, ruta));
        }

        var ajenas = new List<HttpStatusCode>();
        foreach (var ruta in rutas)
        {
            ajenas.Add(await EstadoAsync(ajena, ruta));
        }

        var listada = await e.ObtenerAsync(EscenarioTaller.Ruta, mecanico.Token);
        var porTecnico = await e.ObtenerAsync($"{EscenarioTaller.Ruta}?tecnicoId={otro.TecnicoId}", m.Asesor);
        var detalle = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{suya}", mecanico.Token);
        var edicion = await e.ReemplazarAsync($"{EscenarioTaller.Ruta}/{suya}", mecanico.Token, new { motivoIngreso = "x", version = 3 });
        var yaNoEsSuya = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{ajena}", mecanico.Token);

        // Al cerrar su asignación (un apoyo se retira; aquí se cierra la del diagnóstico reasignándola) vuelve el 404.
        var reasignada = await AsignarAsync(m, suya, "diagnostico", otro.TecnicoId, motivo: "Cambio de turno");
        var despues = new List<HttpStatusCode>();
        foreach (var ruta in rutas)
        {
            despues.Add(await EstadoAsync(suya, ruta));
        }

        Assert.All(ve, s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.All(ajenas, s => Assert.Equal(HttpStatusCode.NotFound, s));
        Assert.Equal(1, listada.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(suya, listada.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());
        Assert.Equal(1, porTecnico.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(ajena, porTecnico.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());
        Assert.DoesNotContain("total", detalle.Cuerpo.EnumerateObject().Select(x => x.Name));
        Assert.DoesNotContain("precio", detalle.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.True(edicion.Estado is HttpStatusCode.Forbidden, edicion.Texto);
        Assert.Equal("core.no_existe", yaNoEsSuya.Codigo);
        Assert.Equal(HttpStatusCode.Created, reasignada.Estado);
        Assert.All(despues, s => Assert.Equal(HttpStatusCode.NotFound, s));
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"id = UUID_TO_BIN('{asignacion}') AND hasta IS NOT NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC9_la_fotografia_de_ingreso_sigue_el_mismo_alcance_del_mecanico()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it399-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var mecanico = await TecnicoAsync(m, "mecanico-a", "tal.orden.consultar");
            var suya = await ConMotivoAsync(m);
            var ajena = await ConMotivoAsync(m, (await m.OtraUnidadAsync("OTRA-1")).Unidad);
            var fotoSuya = await EscenarioTaller.ArchivoAsync(e, carpeta, "tal_orden_ingreso", suya);
            var fotoAjena = await EscenarioTaller.ArchivoAsync(e, carpeta, "tal_orden_ingreso", ajena);
            _ = await AsignarAsync(m, suya, "responsable", mecanico.TecnicoId);

            var antes = await e.ObtenerAsync($"/api/v1/core/archivos/{fotoSuya}", mecanico.Token);
            var otra = await e.ObtenerAsync($"/api/v1/core/archivos/{fotoAjena}", mecanico.Token);
            var delJefe = await e.ObtenerAsync($"/api/v1/core/archivos/{fotoAjena}", m.Asesor);

            Assert.Equal(HttpStatusCode.OK, antes.Estado);
            Assert.Equal(HttpStatusCode.NotFound, otra.Estado);
            Assert.Equal(HttpStatusCode.OK, delJefe.Estado);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC10_tecnico_bahia_y_orden_de_otra_sucursal_responden_404()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("jefe-norte", EscenarioTaller.PermisosDelAsesor);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("tecnico-norte", ["tal.orden.consultar"]);
        var tecnicoNorte = await e.DesdeLaSegundaAsync(HttpMethod.Post, Tecnicos, norte, new { usuarioId = usuario.Id });
        var bahiaNorte = await e.DesdeLaSegundaAsync(HttpMethod.Post, Bahias, norte, new { codigo = "N1", nombre = "Norte" });
        var propia = await TecnicoAsync(m, "tecnico-a");
        var orden = await ConMotivoAsync(m);

        var tecnicoAjeno = await AsignarAsync(m, orden, "apoyo", tecnicoNorte.Propiedad("id")!);
        var bahiaAjena = await AsignarAsync(m, orden, "apoyo", propia.TecnicoId, bahiaNorte.Propiedad("id"));
        var ordenAjena = await e.DesdeLaSegundaAsync(HttpMethod.Post, Asignaciones(orden), norte, new { asignacionId = EscenarioTaller.NuevoId(), papel = "apoyo", tecnicoId = tecnicoNorte.Propiedad("id"), version = 1 });
        var listaAjena = await e.DesdeLaSegundaAsync(HttpMethod.Get, Asignaciones(orden), norte);
        var tecnicoAjenoPut = await e.ReemplazarAsync($"{Tecnicos}/{tecnicoNorte.Propiedad("id")}", m.Asesor, new { activo = false, version = 1 });

        Assert.Equal(HttpStatusCode.NotFound, tecnicoAjeno.Estado);
        Assert.Equal("core.no_existe", tecnicoAjeno.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, bahiaAjena.Estado);
        Assert.Equal("core.no_existe", bahiaAjena.Codigo);
        Assert.Equal("core.no_existe", ordenAjena.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, listaAjena.Estado);
        Assert.Equal("core.no_existe", tecnicoAjenoPut.Codigo);
        Assert.Equal(0, await e.ContarAsync("tal_asignacion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC10_ocupadaPor_no_lista_ordenes_de_otra_sucursal()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var bahia = await BahiaAsync(m, "B1");
        var orden = await ConMotivoAsync(m);

        // Una asignación sembrada a mano en la otra sucursal que apunta a esta bahía no debe aparecer en «ocupadaPor» (la consulta filtra por empresa y sucursal).
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, motivo_ingreso, asesor_id, creado_en) "
            + $"SELECT UNHEX('{Guid.NewGuid():N}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), 'S', 1, 'S-NORTE-1', 'recibida', UTC_TIMESTAMP(3), "
            + "UNHEX(REPLACE(UUID(), '-', '')), 'Cliente norte', UNHEX(REPLACE(UUID(), '-', '')), UNHEX(REPLACE(UUID(), '-', '')), 'N-1', 'Unidad norte', 'Motivo', (SELECT id FROM core_usuario LIMIT 1), UTC_TIMESTAMP(3)");
        await e.EjecutarAsync(
            "INSERT INTO tal_asignacion (id, empresa_id, sucursal_id, orden_id, papel, tecnico_id, bahia_id, desde, creado_en) "
            + $"SELECT UNHEX('{Guid.NewGuid():N}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), o.id, 'apoyo', UUID_TO_BIN('{a.TecnicoId}'), UUID_TO_BIN('{bahia}'), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) "
            + "FROM tal_orden o WHERE o.folio = 'S-NORTE-1'");
        _ = await AsignarAsync(m, orden, "apoyo", a.TecnicoId, bahia);

        var lista = await e.ObtenerAsync(Bahias, m.Asesor);

        var ocupantes = lista.Cuerpo.GetProperty("datos")[0].GetProperty("ocupadaPor");
        Assert.Equal(1, ocupantes.GetArrayLength());
        Assert.Equal(orden, ocupantes[0].GetProperty("ordenId").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task AC5_la_base_rechaza_un_segundo_responsable_o_diagnostico_vigente_pero_admite_varios_apoyos()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var orden = await ConMotivoAsync(m);
        _ = await AsignarAsync(m, orden, "responsable", a.TecnicoId);
        _ = await AsignarAsync(m, orden, "apoyo", a.TecnicoId);
        string Sembrar(string papel) =>
            "INSERT INTO tal_asignacion (id, empresa_id, sucursal_id, orden_id, papel, tecnico_id, desde, creado_en) "
            + $"SELECT UNHEX('{Guid.NewGuid():N}'), empresa_id, sucursal_id, orden_id, '{papel}', tecnico_id, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM tal_asignacion WHERE papel = 'responsable' AND hasta IS NULL";

        var segundo = await Assert.ThrowsAnyAsync<Exception>(() => e.EjecutarAsync(Sembrar("responsable")));
        await e.EjecutarAsync(Sembrar("apoyo"));
        await e.EjecutarAsync(Sembrar("diagnostico"));
        var segundoDiagnostico = await Assert.ThrowsAnyAsync<Exception>(() => e.EjecutarAsync(Sembrar("diagnostico")));

        Assert.Contains("uq_tal_asignacion_vigente_clave_papel", segundo.ToString(), StringComparison.Ordinal);
        Assert.Contains("uq_tal_asignacion_vigente_clave_papel", segundoDiagnostico.ToString(), StringComparison.Ordinal);
        Assert.Equal(4, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{orden}')"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC11_el_mismo_asignacionId_con_otra_clave_no_repite_el_efecto_y_devuelve_lo_guardado()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var orden = await ConMotivoAsync(m);
        var id = EscenarioTaller.NuevoId();

        var primera = await AsignarAsync(m, orden, "apoyo", a.TecnicoId, asignacionId: id);
        var otraClave = await AsignarAsync(m, orden, "apoyo", a.TecnicoId, asignacionId: id);

        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        Assert.Equal(HttpStatusCode.Conflict, otraClave.Estado);
        Assert.Equal("tal.asignacion.ya_registrada", otraClave.Codigo);
        Assert.Equal(id, otraClave.Cuerpo.GetProperty("asignacion").GetProperty("id").GetString());
        Assert.Equal(1, await e.ContarAsync("tal_asignacion"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.asignacion.registrada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC12_una_repeticion_con_la_misma_clave_no_deja_otra_fila_ni_otro_evento()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var orden = await ConMotivoAsync(m);
        var id = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var version = await VersionAsync(m, orden);

        var primera = await AsignarAsync(m, orden, "diagnostico", a.TecnicoId, asignacionId: id, clave: clave, version: version);
        var eventos = await e.ContarAsync("tal_orden_evento");
        var bandeja = await e.ContarAsync("syn_bandeja_salida");
        var repetida = await AsignarAsync(m, orden, "diagnostico", a.TecnicoId, asignacionId: id, clave: clave, version: version);

        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        Assert.Equal(HttpStatusCode.Created, repetida.Estado);
        Assert.Equal(primera.Propiedad("estadoOrden"), repetida.Propiedad("estadoOrden"));
        Assert.Equal(1, await e.ContarAsync("tal_asignacion"));
        Assert.Equal(eventos, await e.ContarAsync("tal_orden_evento"));
        Assert.Equal(bandeja, await e.ContarAsync("syn_bandeja_salida"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.actualizada' AND cuerpo LIKE '%enDiagnostico%'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task Forma_actividad_papel_version_y_permiso_se_rechazan_sin_escribir()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var a = await TecnicoAsync(m, "tecnico-a");
        var orden = await ConMotivoAsync(m);

        var sinPapel = await e.PublicarAsync(Asignaciones(orden), m.Asesor, new { asignacionId = EscenarioTaller.NuevoId(), papel = "jefe", tecnicoId = a.TecnicoId, version = 2 });
        var conActividad = await e.PublicarAsync(Asignaciones(orden), m.Asesor, new { asignacionId = EscenarioTaller.NuevoId(), papel = "apoyo", tecnicoId = a.TecnicoId, actividadId = Guid.NewGuid(), version = 2 });
        var versionVieja = await AsignarAsync(m, orden, "apoyo", a.TecnicoId, version: 1);
        var sinPermiso = await AsignarAsync(m, orden, "apoyo", a.TecnicoId, token: m.Lector);
        var ordenInexistente = await e.PublicarAsync(Asignaciones(Guid.NewGuid().ToString()), m.Asesor, new { asignacionId = EscenarioTaller.NuevoId(), papel = "apoyo", tecnicoId = a.TecnicoId, version = 1 });

        Assert.Equal("core.datos_invalidos", sinPapel.Codigo);
        Assert.Equal("core.datos_invalidos", conActividad.Codigo);
        Assert.Equal("core.version_obsoleta", versionVieja.Codigo);
        Assert.Equal(HttpStatusCode.Conflict, versionVieja.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(HttpStatusCode.NotFound, ordenInexistente.Estado);
        Assert.Equal(0, await e.ContarAsync("tal_asignacion"));
    }

    private const string Asignables = "/api/v1/tal/tecnicos/usuarios-asignables";

    private static string[] Nombres(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(u => u.GetProperty("nombre").GetString()!)];

    [Fact(Timeout = 180_000)]
    public async Task IT567_el_jefe_sin_permisos_de_core_ve_solo_los_usuarios_activos_de_la_sucursal_que_registran_actividades()
    {
        using var e = await EscenarioAsync();
        _ = await e.CrearUsuarioConRolAsync("jefe", ["tal.asignacion.administrar"]);
        var jefe = await e.TokenDeAsync("jefe");
        var (ana, _) = await e.CrearUsuarioConRolAsync("ana", ["tal.actividad.registrar"]);
        var (beto, _) = await e.CrearUsuarioConRolAsync("beto", ["tal.actividad.registrar"], TipoDeAlcance.Sucursal);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.actividad.registrar", "tal.orden.consultar"]);
        _ = await e.CrearUsuarioConRolAsync("sin-permiso", ["tal.orden.consultar"]);
        _ = await e.CrearUsuarioConRolAsync("del-norte", ["tal.actividad.registrar"], TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId);
        var (baja, _) = await e.CrearUsuarioConRolAsync("baja", ["tal.actividad.registrar"]);
        await e.EjecutarAsync($"UPDATE core_usuario SET estado = 'desactivado' WHERE id = UUID_TO_BIN('{baja.Id}')");

        var todos = await e.ObtenerAsync(Asignables, jefe);
        var segunda = await e.ObtenerAsync(Asignables + "?pagina=2&tamano=2", jefe);
        var buscado = await e.ObtenerAsync(Asignables + "?q=bet", jefe);
        var mal = await e.ObtenerAsync(Asignables + "?pagina=0", jefe);
        var delMecanico = await e.ObtenerAsync(Asignables, await e.TokenDeAsync("mecanico"));

        Assert.True(todos.Estado == HttpStatusCode.OK, todos.Texto);
        Assert.Equal(["Persona ana", "Persona beto", "Persona mecanico"], Nombres(todos));
        Assert.Equal(3, todos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(
            [ana.Id.ToString(), beto.Id.ToString(), mecanico.Id.ToString()],
            todos.Cuerpo.GetProperty("datos").EnumerateArray().Select(u => u.GetProperty("id").GetString()));
        Assert.All(todos.Cuerpo.GetProperty("datos").EnumerateArray(), u => Assert.Equal(["id", "nombre"], u.EnumerateObject().Select(p => p.Name).Order()));
        Assert.Equal(["Persona mecanico"], Nombres(segunda));
        Assert.Equal(3, segunda.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, segunda.Cuerpo.GetProperty("pagina").GetInt32());
        Assert.Equal(["Persona beto"], Nombres(buscado));
        Assert.Equal(HttpStatusCode.BadRequest, mal.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, delMecanico.Estado);
        Assert.Equal("core.permiso.denegado", delMecanico.Codigo);
    }
}

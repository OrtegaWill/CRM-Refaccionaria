using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Taller.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-528 (OC-14; SPEC-TAL-003 §6.1 puntos 4, 6, 7 y 12 caso 8; SPEC-TAL-002 §6.1 «Efecto» paso 3 y punto 8 caso 9): sustitución que hereda o queda propuesta, su aplicación al autorizar,
/// el ajuste con sustituta viva, completar reservas y la tarea con el turno de N7, por HTTP y con reservas comprobadas en INV. Literales del contrato escritos aquí (L4); datos ficticios e
/// importes con decimales distintivos (L42); el reloj es el del escenario (L25).
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class SustitucionYReservasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string SinImportes, string Almacenista, string Orden, string TecnicoId);

    private sealed record Enviado(int Version, string Huella, string[] Lineas);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar",
    ];

    private static string Ruta(string orden) => $"{EscenarioTaller.Ruta}/{orden}";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var sinImportes = await e.UsuarioConLimitesAsync("elaborador", [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar"]);
        var almacenista = await e.UsuarioConLimitesAsync("almacenista", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar", "tal.refaccion.devolver"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var x = new Marco(e, t, m, jefe, sinImportes, almacenista, string.Empty, tecnico.Propiedad("id")!);
        return x with { Orden = await AbrirAsync(x, m.Unidad) };
    }

    private static async Task<string> AbrirAsync(Marco x, string unidad)
    {
        var orden = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad))).Propiedad("id")!;
        var motivo = await x.E.PublicarAsync($"{Ruta(orden)}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x, orden) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        return orden;
    }

    private static async Task<int> VersionAsync(Marco x, string? orden = null)
    {
        var r = await x.E.ObtenerAsync(Ruta(orden ?? x.Orden), x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static async Task<string> EstadoAsync(Marco x, string? orden = null) => (await x.E.ObtenerAsync(Ruta(orden ?? x.Orden), x.M.Asesor)).Propiedad("estado")!;

    private static async Task<Enviado> EnviarAsync(Marco x, string orden, bool complementario, params (string Concepto, decimal Cantidad)[] lineas)
    {
        var crear = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden)}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = complementario, version = await VersionAsync(x, orden) },
            EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        return await LlenarYEnviarAsync(x, orden, crear.Cuerpo.GetProperty("version").GetInt32(), lineas);
    }

    private static async Task<Enviado> LlenarYEnviarAsync(Marco x, string orden, int version, params (string Concepto, decimal Cantidad)[] lineas)
    {
        foreach (var (concepto, cantidad) in lineas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{Ruta(orden)}/lineas", x.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo = "refaccion", conceptoId = concepto, cantidad, version = await VersionAsync(x, orden) },
                EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await x.E.ObtenerAsync($"{Ruta(orden)}/presupuestos/{version}", x.Jefe);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden)}/presupuestos/{version}/enviar", x.Jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x, orden) },
            EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        return new Enviado(version, enviado.Propiedad("huella")!, [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)]);
    }

    private static async Task<RespuestaHttp> DecidirAsync(Marco x, string orden, Enviado v, string resultado, string[] autorizadas, string[] rechazadas) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden)}/autorizaciones", x.Jefe,
            new
            {
                autorizacionId = EscenarioTaller.NuevoId(),
                presupuestoVersion = v.Version,
                presupuestoHuella = v.Huella,
                resultado,
                lineasAutorizadas = autorizadas,
                lineasRechazadas = rechazadas,
                autorizo = "Chofer Ficticio",
                medio = "telefono",
                observaciones = "Por llamada",
                version = await VersionAsync(x, orden),
            },
            EscenarioTaller.NuevoId());

    /// <summary>Presupuesta, envía y autoriza todo en la orden dada. Devuelve los identificadores de las líneas.</summary>
    private static async Task<string[]> AutorizadaAsync(Marco x, string orden, params (string Concepto, decimal Cantidad)[] lineas)
    {
        var v = await EnviarAsync(x, orden, complementario: false, lineas);
        var r = await DecidirAsync(x, orden, v, "total", v.Lineas, []);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return v.Lineas;
    }

    private static async Task AsignarAsync(Marco x)
    {
        var asignada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(x.Orden)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = x.TecnicoId, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
    }

    private static Task<RespuestaHttp> EntregarAsync(Marco x, string linea, decimal cantidad) =>
        x.E.ConClaveAsync(HttpMethod.Post, $"{Ruta(x.Orden)}/lineas/{linea}/entregas", x.Almacenista, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = x.TecnicoId }, EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> SustituirAsync(
        Marco x, string linea, string concepto, decimal cantidad, string? token = null, string? sustitucionId = null, string? clave = null, string? orden = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden ?? x.Orden)}/lineas/{linea}/sustituir", token ?? x.Jefe,
            new { sustitucionId = sustitucionId ?? EscenarioTaller.NuevoId(), lineaNuevaId = EscenarioTaller.NuevoId(), conceptoId = concepto, cantidad, motivo = "Llegó otra marca", version = await VersionAsync(x, orden) },
            clave ?? EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> AjustarAsync(Marco x, string linea, decimal noRequerida) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(x.Orden)}/lineas/{linea}/ajustar-requerido", x.Jefe, new { cantidadNoRequerida = noRequerida, motivo = "Ya no hace falta", version = await VersionAsync(x) },
            EscenarioTaller.NuevoId());

    private static async Task EquivalentesAsync(Marco x, string a, string b)
    {
        var r = await x.E.PublicarAsync($"/api/v1/cat/conceptos/{a}/equivalencias", x.T.Admin, new { equivalenteId = b, direccion = "bidireccional" });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    private static Task<long> ReservaActivaAsync(Marco x, string linea) =>
        x.E.ConsultarEscalarAsync<long>($"SELECT COALESCE(SUM(cantidad - cantidad_consumida), 0) FROM inv_reserva WHERE origen_linea_id = UUID_TO_BIN('{linea}') AND estado = 'activa'");

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_caso_8_equivalente_y_mas_barata_hereda_libera_la_original_reserva_la_nueva_y_saca_de_la_espera()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUS-ORI", 812.37m, existencia: 0m, costo: 400m);
        var equivalente = await e.ProductoAsync(x.T, "TAL-SUS-EQV", 799.41m, existencia: 5m, costo: 390m);
        await EquivalentesAsync(x, pieza, equivalente);
        var original = (await AutorizadaAsync(x, x.Orden, (pieza, 2m)))[0];
        Assert.Equal("enEsperaRefaccion", await EstadoAsync(x)); // sin existencia: faltante 2

        var sustitucionId = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var r = await SustituirAsync(x, original, equivalente, 2m, sustitucionId: sustitucionId, clave: clave);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.True(r.Cuerpo.GetProperty("heredaAutorizacion").GetBoolean());
        var nueva = r.Cuerpo.GetProperty("lineaNueva");
        Assert.Equal("autorizada", nueva.GetProperty("estado").GetString());
        Assert.Equal(2m, nueva.GetProperty("autorizada").GetDecimal());
        Assert.Equal(original, nueva.GetProperty("sustituyeAId").GetString());
        Assert.Equal(2m, r.Cuerpo.GetProperty("reservada").GetDecimal());
        Assert.Equal(0m, r.Cuerpo.GetProperty("porSurtir").GetDecimal());
        var o = r.Cuerpo.GetProperty("lineaOriginal");
        Assert.Equal(("cancelada", 2m, 0m), (o.GetProperty("estado").GetString(), o.GetProperty("noRequerida").GetDecimal(), o.GetProperty("pendiente").GetDecimal()));
        Assert.Equal("enProceso", r.Propiedad("estadoOrden")); // fila 11: ya no hay faltante
        Assert.Equal("enProceso", await EstadoAsync(x));
        Assert.Equal(2, await ReservaActivaAsync(x, nueva.GetProperty("id").GetString()!));
        Assert.Equal(0, await ReservaActivaAsync(x, original));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'")); // sustituir no saca
        Assert.True(await e.ContarAsync("tal_sustitucion_impuesto", "1 = 1") >= 1);
        Assert.Equal(1, await e.ContarAsync("tal_sustitucion", "hereda = 1"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.linea.sustituida'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'linea_sustituida'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'tal_sustitucion' AND accion = 'linea_sustituida'"));

        // Mismo sustitucionId con otra clave: 409 con lo guardado, sin otra línea; con la misma clave, la misma respuesta.
        var otraClave = await SustituirAsync(x, original, equivalente, 2m, sustitucionId: sustitucionId);
        Assert.Equal((HttpStatusCode.Conflict, "tal.sustitucion.ya_registrada"), (otraClave.Estado, otraClave.Codigo));
        Assert.Equal(1, await e.ContarAsync("tal_sustitucion", "1 = 1"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_dos_sustituciones_simultaneas_de_la_misma_linea_solo_una_gana()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-CON-ORI", 812.37m, existencia: 0m, costo: 400m);
        var eqv1 = await e.ProductoAsync(x.T, "TAL-CON-EQ1", 799.41m, existencia: 5m, costo: 390m);
        var eqv2 = await e.ProductoAsync(x.T, "TAL-CON-EQ2", 788.19m, existencia: 5m, costo: 380m);
        await EquivalentesAsync(x, pieza, eqv1);
        await EquivalentesAsync(x, pieza, eqv2);
        var original = (await AutorizadaAsync(x, x.Orden, (pieza, 2m)))[0];

        var respuestas = await Task.WhenAll(SustituirAsync(x, original, eqv1, 2m), SustituirAsync(x, original, eqv2, 2m));
        Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Created);
        var perdedora = Assert.Single(respuestas, r => r.Estado != HttpStatusCode.Created);
        Assert.True(perdedora.Estado is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity, perdedora.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_sustitucion", "1 = 1"));
        Assert.Equal(2m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad_no_requerida FROM tal_orden_linea WHERE id = UUID_TO_BIN('{original}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.linea.sustituida'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.linea.sustituida' AND (JSON_CONTAINS_PATH(JSON_REMOVE(cuerpo, '$.filas'), 'one', '$**.precioAplicado') OR JSON_CONTAINS_PATH(JSON_REMOVE(cuerpo, '$.filas'), 'one', '$**.importe'))"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_caso_8_mas_cara_o_no_equivalente_queda_propuesta_sin_reservar_y_al_autorizarla_la_original_conserva_su_consumo()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUS-P", 812.37m, existencia: 3m, costo: 400m);
        var cara = await e.ProductoAsync(x.T, "TAL-SUS-CARA", 905.13m, existencia: 5m, costo: 450m);
        var otra = await e.ProductoAsync(x.T, "TAL-SUS-OTRA", 101.37m, existencia: 5m, costo: 50m);
        await EquivalentesAsync(x, pieza, cara);
        var original = (await AutorizadaAsync(x, x.Orden, (pieza, 3m)))[0];
        await AsignarAsync(x);
        Assert.Equal(HttpStatusCode.Created, (await EntregarAsync(x, original, 1m)).Estado); // una pieza ya usada

        // Equivalente pero más cara: propuesta en un complementario nuevo, sin reservar; quien no ve importes no los recibe (L42).
        var r = await SustituirAsync(x, original, cara, 2m, token: x.SinImportes);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.False(r.Cuerpo.GetProperty("heredaAutorizacion").GetBoolean());
        var nuevaCara = r.Cuerpo.GetProperty("lineaNueva").GetProperty("id").GetString()!;
        Assert.Equal("propuesta", r.Cuerpo.GetProperty("lineaNueva").GetProperty("estado").GetString());
        Assert.DoesNotContain("905.13", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("1810.26", r.Texto, StringComparison.Ordinal);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.Cuerpo.GetProperty("lineaNueva").GetProperty("precioAplicado").ValueKind);
        Assert.Equal(0, await ReservaActivaAsync(x, nuevaCara));
        var o = r.Cuerpo.GetProperty("lineaOriginal");
        Assert.Equal(("autorizada", 0m, 2m), (o.GetProperty("estado").GetString(), o.GetProperty("noRequerida").GetDecimal(), o.GetProperty("pendiente").GetDecimal()));
        Assert.True((await x.E.ObtenerAsync(Ruta(x.Orden), x.M.Asesor)).Cuerpo.GetProperty("complementarioPendiente").GetBoolean());

        // No equivalente (aunque más barata): también propuesta, en el mismo borrador.
        var r2 = await SustituirAsync(x, original, otra, 2m);
        Assert.True(r2.Estado == HttpStatusCode.Created, r2.Texto);
        Assert.False(r2.Cuerpo.GetProperty("heredaAutorizacion").GetBoolean());
        var nuevaOtra = r2.Cuerpo.GetProperty("lineaNueva").GetProperty("id").GetString()!;
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", "es_complementario = 1"));
        Assert.Equal(2, await e.ContarAsync("tal_sustitucion", "hereda = 0"));

        // El cliente autoriza la cara y rechaza la otra: la original suma 2 a lo no requerido, conserva su consumo (no se cancela) y libera su reserva; la cara se reserva.
        // Rechazar una sustituta no deja recomendación.
        var v = await LlenarYEnviarAsync(x, x.Orden, 2);
        var d = await DecidirAsync(x, x.Orden, v, "parcial", [nuevaCara], [nuevaOtra]);
        Assert.True(d.Estado == HttpStatusCode.Created, d.Texto);
        var original2 = d.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("lineaId").GetString() == original);
        Assert.Equal(("autorizada", 2m, 0m), (original2.GetProperty("estado").GetString(), original2.GetProperty("noRequerida").GetDecimal(), original2.GetProperty("reservada").GetDecimal()));
        Assert.Equal(0, await ReservaActivaAsync(x, original));
        Assert.Equal(2, await ReservaActivaAsync(x, nuevaCara));
        Assert.Equal(0, await e.ContarAsync("tal_hallazgo", "origen = 'rechazo'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.autorizada' AND JSON_LENGTH(JSON_EXTRACT(cuerpo, '$.lineasSustituidas')) = 1"));
        Assert.Equal(1m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad_consumida FROM tal_orden_linea WHERE id = UUID_TO_BIN('{original}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_caso_9_validaciones_y_autorizar_una_sustituta_con_la_original_ya_entregada_responde_422_sin_guardar_nada()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-C9-P", 812.37m, existencia: 2m, costo: 400m);
        var cara = await e.ProductoAsync(x.T, "TAL-C9-CARA", 905.13m, existencia: 5m, costo: 450m);
        var otra = await e.ProductoAsync(x.T, "TAL-C9-OTRA", 101.37m, existencia: 5m, costo: 50m);
        var servicio = await e.ProductoAsync(x.T, "TAL-C9-MO", 318.47m, tipo: "servicio");
        var original = (await AutorizadaAsync(x, x.Orden, (pieza, 2m)))[0];
        await AsignarAsync(x);

        var mismo = await SustituirAsync(x, original, pieza, 1m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.sustitucion.mismo_concepto"), (mismo.Estado, mismo.Codigo));
        var noProducto = await SustituirAsync(x, original, servicio, 1m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-CAT-005"), (noProducto.Estado, noProducto.Codigo));
        var excede = await SustituirAsync(x, original, cara, 2.0001m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.sustitucion.excede_pendiente"), (excede.Estado, excede.Codigo));

        var propuesta = await SustituirAsync(x, original, cara, 2m);
        Assert.True(propuesta.Estado == HttpStatusCode.Created, propuesta.Texto);
        var nueva = propuesta.Cuerpo.GetProperty("lineaNueva").GetProperty("id").GetString()!;
        var deLaPropuesta = await SustituirAsync(x, nueva, otra, 1m); // una línea propuesta no se sustituye
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-003"), (deLaPropuesta.Estado, deLaPropuesta.Codigo));

        var v = await LlenarYEnviarAsync(x, x.Orden, 2);
        var abierta = await SustituirAsync(x, original, otra, 1m); // complementario enviado sin respuesta
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.version_abierta"), (abierta.Estado, abierta.Codigo));

        // Mientras el cliente decidía se entregó una original: autorizar la sustituta por 2 ya no cabe.
        Assert.Equal(HttpStatusCode.Created, (await EntregarAsync(x, original, 1m)).Estado);
        var version = await VersionAsync(x);
        var d = await DecidirAsync(x, x.Orden, v, "total", [nueva], []);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.sustitucion.excede_pendiente"), (d.Estado, d.Codigo));
        Assert.Equal(version, await VersionAsync(x));
        Assert.Equal(0, await e.ContarAsync("tal_autorizacion", "presupuesto_id = (SELECT id FROM tal_presupuesto WHERE es_complementario = 1)"));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad_no_requerida FROM tal_orden_linea WHERE id = UUID_TO_BIN('{original}')"));
        Assert.Equal(1, await ReservaActivaAsync(x, original));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_ajustar_lo_requerido_no_baja_de_lo_que_reemplaza_la_sustituta_viva()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-P", 812.37m, existencia: 3m, costo: 400m);
        var equivalente = await e.ProductoAsync(x.T, "TAL-AJS-EQV", 799.41m, existencia: 3m, costo: 390m);
        await EquivalentesAsync(x, pieza, equivalente);
        var original = (await AutorizadaAsync(x, x.Orden, (pieza, 3m)))[0];
        var r = await SustituirAsync(x, original, equivalente, 1m);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var nueva = r.Cuerpo.GetProperty("lineaNueva").GetProperty("id").GetString()!;
        Assert.Equal(2, await ReservaActivaAsync(x, original)); // la original baja su reserva a lo pendiente

        var bajo = await AjustarAsync(x, original, 0m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (bajo.Estado, bajo.Codigo));
        Assert.Equal(1m, bajo.Cuerpo.GetProperty("minimo").GetDecimal());
        Assert.Equal(HttpStatusCode.OK, (await AjustarAsync(x, original, 2m)).Estado);

        // Ya sin la sustituta (cancelada al dejarla sin requerir), la original sí baja.
        Assert.Equal(HttpStatusCode.OK, (await AjustarAsync(x, nueva, 1m)).Estado);
        var revive = await AjustarAsync(x, original, 0m);
        Assert.True(revive.Estado == HttpStatusCode.OK, revive.Texto);
        Assert.Equal(3, await ReservaActivaAsync(x, original));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_N7_la_tarea_reserva_primero_la_autorizada_antes_salta_la_orden_ocupada_y_completar_reservas_saca_de_la_espera()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-N7-P", 812.37m, existencia: 0m, costo: 400m);
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var (_, unidad3) = await x.M.OtraUnidadAsync("ECO-3");
        var a = x.Orden;
        var b = await AbrirAsync(x, unidad2);
        var c = await AbrirAsync(x, unidad3);

        // Se autoriza primero la B, luego la A y al final la C (el reloj del escenario avanza): con el mismo identificador de orden en desorden, gana la fecha (N7).
        var lb = (await AutorizadaAsync(x, b, (pieza, 1m)))[0];
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var la = (await AutorizadaAsync(x, a, (pieza, 1m)))[0];
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var lc = (await AutorizadaAsync(x, c, (pieza, 1m)))[0];
        Assert.Equal(new[] { "enEsperaRefaccion", "enEsperaRefaccion", "enEsperaRefaccion" }, new[] { await EstadoAsync(x, a), await EstadoAsync(x, b), await EstadoAsync(x, c) });

        // Llegan 2: la tarea, sin sesión, reserva la B y, como la B está ocupada por otra transacción en la segunda vuelta, no se detiene.
        Assert.True((await e.EntradaAsync(x.T.Admin, pieza, x.T.Almacen, 1m, 400m)).EsCorrecto);
        Assert.Equal(1, await VueltaAsync(e));
        Assert.Equal(new[] { "enEsperaRefaccion", "enProceso", "enEsperaRefaccion" }, new[] { await EstadoAsync(x, a), await EstadoAsync(x, b), await EstadoAsync(x, c) });
        Assert.Equal(1, await ReservaActivaAsync(x, lb));
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'tal.completar_reservas'"));

        Assert.True((await e.EntradaAsync(x.T.Admin, pieza, x.T.Almacen, 1m, 400m)).EsCorrecto);
        await using (var ocupada = new MySqlConnection(e.Cadena))
        {
            await ocupada.OpenAsync();
            await using var tx = await ocupada.BeginTransactionAsync();
            await using (var bloqueo = new MySqlCommand($"SELECT id FROM tal_orden WHERE id = UUID_TO_BIN('{a}') FOR UPDATE", ocupada, tx))
            {
                _ = await bloqueo.ExecuteScalarAsync();
            }

            var reloj = Stopwatch.StartNew();
            Assert.Equal(1, await VueltaAsync(e)); // la A está ocupada: se salta y la pieza va a la C
            Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(20), $"La tarea esperó el bloqueo {reloj.Elapsed}.");
            await tx.RollbackAsync();
        }

        Assert.Equal(new[] { "enEsperaRefaccion", "enProceso" }, new[] { await EstadoAsync(x, a), await EstadoAsync(x, c) });
        Assert.Equal(1, await ReservaActivaAsync(x, lc));

        // Llega una más: completar-reservas (sin esperar a la tarea) reserva la A y la saca de la espera.
        Assert.True((await e.EntradaAsync(x.T.Admin, pieza, x.T.Almacen, 1m, 400m)).EsCorrecto);
        var completar = await e.ConClaveAsync(HttpMethod.Post, $"{Ruta(a)}/completar-reservas", x.Jefe, new { }, EscenarioTaller.NuevoId());
        Assert.True(completar.Estado == HttpStatusCode.OK, completar.Texto);
        Assert.Equal("enProceso", completar.Propiedad("estadoOrden"));
        var linea = completar.Cuerpo.GetProperty("lineas").EnumerateArray().Single();
        Assert.Equal((la, 1m, 0m), (linea.GetProperty("lineaId").GetString(), linea.GetProperty("reservada").GetDecimal(), linea.GetProperty("porSurtir").GetDecimal()));
        Assert.Equal(0, await VueltaAsync(e)); // ya no hay faltantes
    }

    /// <summary>Una vuelta de la tarea, sin sesión y registrada en <c>core_tarea_ejecucion</c>, como la corre el servidor.</summary>
    private static async Task<int> VueltaAsync(EscenarioDeSesion e)
    {
        await using var alcance = e.Servicios.CreateAsyncScope();
        var cambiadas = 0;
        var bien = await alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>().EjecutarAsync(
            CompletarReservas.Tarea, async ct =>
            {
                cambiadas = await alcance.ServiceProvider.GetRequiredService<CompletarReservas>().EjecutarAsync(ct);
                return $"{cambiadas}";
            }, CancellationToken.None);
        Assert.True(bien);
        return cambiadas;
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_lineas_sin_importes_trae_las_surtidas_completas_con_devuelta_y_sustituta()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var surtida = await e.ProductoAsync(x.T, "TAL-LIN-SUR", 812.37m, existencia: 5m, costo: 400.19m);
        var faltante = await e.ProductoAsync(x.T, "TAL-LIN-ORI", 644.53m, existencia: 0m, costo: 311.07m);
        var equivalente = await e.ProductoAsync(x.T, "TAL-LIN-EQV", 633.29m, existencia: 1m, costo: 305.13m);
        await EquivalentesAsync(x, faltante, equivalente);
        var lineas = await AutorizadaAsync(x, x.Orden, (surtida, 3m), (faltante, 2m));
        await AsignarAsync(x);
        var entrega = await EntregarAsync(x, lineas[0], 3m);
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        var devolucion = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(x.Orden)}/lineas/{lineas[0]}/devoluciones", x.Almacenista,
            new { devolucionId = EscenarioTaller.NuevoId(), entregaOriginalId = entrega.Propiedad("entregaId"), cantidad = 1m, motivo = "sobrante", condicion = "vendible", reponer = false, tecnicoId = x.TecnicoId },
            EscenarioTaller.NuevoId());
        Assert.True(devolucion.Estado == HttpStatusCode.Created, devolucion.Texto);
        var sustitucion = await SustituirAsync(x, lineas[1], equivalente, 2m);
        Assert.True(sustitucion.Estado == HttpStatusCode.Created, sustitucion.Texto);
        var nueva = sustitucion.Cuerpo.GetProperty("lineaNueva").GetProperty("id").GetString()!;

        await e.EjecutarAsync($"UPDATE tal_orden_linea SET cantidad_cobrada = 2 WHERE id = UUID_TO_BIN('{lineas[0]}')"); // lo escribe el cierre (SPEC-TAL-004)

        // El mecánico asignado, solo con tal.orden.consultar.
        var r = await x.E.ObtenerAsync($"{Ruta(x.Orden)}/lineas", await x.E.TokenDeAsync("mecanico"));
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var elementos = r.Cuerpo.GetProperty("elementos").EnumerateArray().ToList();
        Assert.Equal([lineas[0], lineas[1], nueva], elementos.Select(l => l.GetProperty("lineaId").GetString()));

        // Ningún precio, importe ni costo: solo estas propiedades.
        string[] permitidas =
        [
            "almacenId", "autorizada", "cobrada", "codigo", "consumida", "descripcion", "devuelta", "entregada", "estado", "lineaId", "noRequerida", "numero", "porSurtir", "presupuestada", "reservada", "sustituyeAId",
            "sustitutas", "tipo", "unidadMedida",
        ];
        Assert.All(elementos, l => Assert.Empty(l.EnumerateObject().Select(p => p.Name).Except(permitidas)));

        static (string?, decimal, decimal, decimal, decimal, decimal, decimal, decimal) Cantidades(System.Text.Json.JsonElement l) => (
            l.GetProperty("estado").GetString(), l.GetProperty("autorizada").GetDecimal(), l.GetProperty("reservada").GetDecimal(), l.GetProperty("porSurtir").GetDecimal(),
            l.GetProperty("entregada").GetDecimal(), l.GetProperty("consumida").GetDecimal(), l.GetProperty("devuelta").GetDecimal(), l.GetProperty("noRequerida").GetDecimal());

        Assert.Equal(("autorizada", 3m, 0m, 0m, 3m, 2m, 1m, 1m), Cantidades(elementos[0]));
        Assert.Equal(("cancelada", 2m, 0m, 0m, 0m, 0m, 0m, 2m), Cantidades(elementos[1]));
        Assert.Equal(("autorizada", 2m, 1m, 1m, 0m, 0m, 0m, 0m), Cantidades(elementos[2]));
        Assert.Equal([(3m, 2m), (2m, 0m), (2m, 0m)], elementos.Select(l => (l.GetProperty("presupuestada").GetDecimal(), l.GetProperty("cobrada").GetDecimal())));
        Assert.Equal([nueva], elementos[1].GetProperty("sustitutas").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(lineas[1], elementos[2].GetProperty("sustituyeAId").GetString());
        Assert.Empty(elementos[0].GetProperty("sustitutas").EnumerateArray());
        Assert.Equal("refaccion", elementos[0].GetProperty("tipo").GetString());
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_lineas_sin_importes_exige_permiso_alcance_y_sucursal()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var ruta = $"{Ruta(x.Orden)}/lineas";
        var sinPermiso = await e.UsuarioConLimitesAsync("sin-consulta", ["tal.refaccion.solicitar"]);
        var negado = await e.ObtenerAsync(ruta, sinPermiso);
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (negado.Estado, negado.Codigo));

        // El mecánico sin asignación en la orden no la ve.
        var mecanico = await e.TokenDeAsync("mecanico");
        var ajeno = await e.ObtenerAsync(ruta, mecanico);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (ajeno.Estado, ajeno.Codigo));
        await AsignarAsync(x);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, mecanico)).Estado);

        // Otra sucursal de la misma empresa: la orden no existe.
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("almacen-norte", ["tal.orden.consultar", "tal.orden.consultar_todas"]);
        var otra = await e.DesdeLaSegundaAsync(HttpMethod.Get, ruta, norte);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (otra.Estado, otra.Codigo));
    }
}

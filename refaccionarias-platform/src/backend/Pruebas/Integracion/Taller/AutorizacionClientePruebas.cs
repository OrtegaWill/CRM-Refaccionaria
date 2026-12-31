using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-519 (OC-11; SPEC-TAL-002 §6.1 puntos 4, 6 y 8, §6.2 y §6.5): autorización total, parcial y rechazo, reserva sin salida, espera, recomendaciones, cargo por diagnóstico y el total de lo
/// elegido, por HTTP. Literales del contrato escritos aquí (L4); datos ficticios e importes con decimales distintivos (L42).
/// </summary>
public sealed class AutorizacionClientePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string SinImportes, string Orden);

    private sealed record Enviado(int Version, string Huella, string[] Lineas, decimal Total);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.diagnostico.registrar",
    ];

    private static string Presupuestos(string orden) => $"{EscenarioTaller.Ruta}/{orden}/presupuestos";

    private static string Autorizaciones(string orden) => $"{EscenarioTaller.Ruta}/{orden}/autorizaciones";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var sinImportes = await e.UsuarioConLimitesAsync("registrador", [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.registrar_autorizacion"]);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, sinImportes, orden);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var motivo = await e.PublicarAsync($"{EscenarioTaller.Ruta}/{orden}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        return x;
    }

    private static async Task<int> VersionAsync(Marco x)
    {
        var r = await x.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{x.Orden}", x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static async Task<string> EstadoAsync(Marco x) => (await x.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{x.Orden}", x.M.Asesor)).Propiedad("estado")!;

    /// <summary>Crea una versión con las líneas dadas (tipo, concepto, cantidad) y la envía con su total.</summary>
    private static async Task<Enviado> EnviarAsync(Marco x, params (string Tipo, string Concepto, decimal Cantidad)[] lineas)
    {
        var crear = await x.E.ConClaveAsync(HttpMethod.Post, Presupuestos(x.Orden), x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var (tipo, concepto, cantidad) in lineas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{EscenarioTaller.Ruta}/{x.Orden}/lineas", x.Jefe,
                new { lineaId = EscenarioTaller.NuevoId(), tipo, conceptoId = concepto, cantidad, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await x.E.ObtenerAsync($"{Presupuestos(x.Orden)}/{version}", x.Jefe);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Presupuestos(x.Orden)}/{version}/enviar", x.Jefe,
            new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        return new Enviado(
            version, enviado.Propiedad("huella")!, [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)],
            enviado.Cuerpo.GetProperty("total").GetDecimal());
    }

    private static async Task<RespuestaHttp> AutorizarAsync(
        Marco x, Enviado v, string resultado, string[] autorizadas, string[] rechazadas, string medio = "telefono", string? observaciones = "Autoriza por llamada", Guid? evidencia = null,
        string? token = null, string? id = null, string? clave = null, string? huella = null, int? ordenVersion = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, Autorizaciones(x.Orden), token ?? x.Jefe,
            new
            {
                autorizacionId = id ?? EscenarioTaller.NuevoId(),
                presupuestoVersion = v.Version,
                presupuestoHuella = huella ?? v.Huella,
                resultado,
                lineasAutorizadas = autorizadas,
                lineasRechazadas = rechazadas,
                autorizo = "Chofer Ficticio",
                medio,
                evidenciaArchivoId = evidencia,
                observaciones,
                version = ordenVersion ?? await VersionAsync(x),
            },
            clave ?? EscenarioTaller.NuevoId());

    private static Task<Guid> EvidenciaAsync(Marco x, string entidad = "tal_orden_autorizacion", string? entidadId = null) =>
        EscenarioTaller.ArchivoAsync(x.E, Path.Combine(Path.GetTempPath(), "it519-" + Guid.NewGuid().ToString("N")), entidad, entidadId ?? x.Orden);

    private static System.Text.Json.JsonElement Linea(RespuestaHttp r, string lineaId) =>
        r.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("lineaId").GetString() == lineaId);

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_04_AC_TAL_05_parcial_por_telefono_reserva_sin_salida_deja_la_recomendacion_y_conserva_el_precio_de_la_version()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var refaccion = await e.ProductoAsync(x.T, "TAL-AUT-REF", 1234.57m, existencia: 5m);
        var servicio = await e.ProductoAsync(x.T, "TAL-AUT-MO", 251.37m, tipo: "servicio");
        var otra = await e.ProductoAsync(x.T, "TAL-AUT-OTRA", 87.43m, existencia: 3m);
        var v = await EnviarAsync(x, ("refaccion", refaccion, 2m), ("manoObra", servicio, 1m), ("refaccion", otra, 1m));
        var (lRef, lMo, lOtra) = (v.Lineas[0], v.Lineas[1], v.Lineas[2]);

        // El total de lo elegido sale de VEN con la copia firme; una línea ajena es 422 y un borrador no se calcula.
        var calculo = await e.PublicarAsync($"{Presupuestos(x.Orden)}/{v.Version}/calcular", x.Jefe, new { lineas = new[] { lRef, lMo } });
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        var parcial = calculo.Cuerpo.GetProperty("total").GetDecimal();
        Assert.True(parcial < v.Total && parcial > 0m);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.PublicarAsync($"{Presupuestos(x.Orden)}/{v.Version}/calcular", x.Jefe, new { lineas = new[] { EscenarioTaller.NuevoId() } })).Estado);

        // Cambia el precio en CAT después de enviar: la autorización usa la copia (BR-CAT-002).
        e.Reloj.Avanzar(TimeSpan.FromSeconds(5));
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(x.T.Admin, refaccion, x.T.Lista, 2999.91m)).Estado);

        // Validaciones: teléfono sin nota, huella distinta, una línea en las dos listas, el resultado que no corresponde.
        var sinNota = await AutorizarAsync(x, v, "parcial", [lRef, lMo], [lOtra], observaciones: null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-004"), (sinNota.Estado, sinNota.Codigo));
        var otraHuella = await AutorizarAsync(x, v, "parcial", [lRef, lMo], [lOtra], huella: new string('a', 64));
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.version_no_vigente"), (otraHuella.Estado, otraHuella.Codigo));
        Assert.Equal(v.Version, otraHuella.Cuerpo.GetProperty("versionVigente").GetInt32());
        var dosListas = await AutorizarAsync(x, v, "parcial", [lRef, lMo], [lMo, lOtra]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-004"), (dosListas.Estado, dosListas.Codigo));
        var ninguna = await AutorizarAsync(x, v, "parcial", [lRef], [lOtra]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-004"), (ninguna.Estado, ninguna.Codigo));
        var incoherente = await AutorizarAsync(x, v, "total", [lRef, lMo], [lOtra]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-004"), (incoherente.Estado, incoherente.Codigo));
        Assert.Equal(0, await e.ContarAsync("tal_autorizacion"));

        // Dos autorizadas y una rechazada, por teléfono (AC-TAL-04).
        var movimientos = await e.ContarAsync("inv_movimiento");
        var id = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var ordenVersion = await VersionAsync(x);
        var r = await AutorizarAsync(x, v, "parcial", [lRef, lMo], [lOtra], id: id, clave: clave, ordenVersion: ordenVersion);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("autorizada", r.Propiedad("ordenEstado"));
        Assert.Equal(parcial, r.Cuerpo.GetProperty("totalAutorizado").GetDecimal());
        Assert.Equal(ordenVersion + 1, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal((2m, 2m, 0m), (Linea(r, lRef).GetProperty("autorizada").GetDecimal(), Linea(r, lRef).GetProperty("reservada").GetDecimal(), Linea(r, lRef).GetProperty("porSurtir").GetDecimal()));
        Assert.Equal("rechazada", Linea(r, lOtra).GetProperty("estado").GetString());
        Assert.Equal("parcial", r.Cuerpo.GetProperty("autorizacion").GetProperty("resultado").GetString());

        // AC-TAL-05: una reserva activa de 2 sobre la línea, ninguna de la rechazada y ningún movimiento: la reserva no es salida.
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "origen_tipo = 'tal.orden_linea' AND estado = 'activa' AND cantidad = 2"));
        Assert.Equal(1, await e.ContarAsync("inv_reserva"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", "estado = 'autorizado'"));
        Assert.Equal(2, await e.ContarAsync("tal_orden_linea", "estado = 'autorizada' AND presupuesto_linea_id IS NOT NULL"));
        Assert.Equal(3, await e.ContarAsync("tal_autorizacion_linea"));

        // La rechazada queda como recomendación del expediente, con origen «rechazo»; eventos y renglón.
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo", "origen = 'rechazo' AND clase = 'recomendacion' AND estado = 'abierto' AND gravedad IS NULL"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.autorizada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.recomendacion.registrada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'autorizacion_registrada' AND estado_anterior = 'presupuestada' AND estado_nuevo = 'autorizada'"));

        // La misma clave repite la respuesta; otra clave con el mismo identificador, 409 con la existente.
        var repetida = await AutorizarAsync(x, v, "parcial", [lRef, lMo], [lOtra], id: id, clave: clave, ordenVersion: ordenVersion);
        Assert.Equal(HttpStatusCode.Created, repetida.Estado);
        var otraClave = await AutorizarAsync(x, v, "parcial", [lRef, lMo], [lOtra], id: id);
        Assert.Equal((HttpStatusCode.Conflict, "tal.autorizacion.ya_registrada"), (otraClave.Estado, otraClave.Codigo));
        Assert.Equal(1, await e.ContarAsync("tal_autorizacion"));

        // Consulta: el presupuesto trae lo reservado de INV; sin tal.importe.consultar la autorización no lleva total (L42).
        var consulta = await e.ObtenerAsync($"{Presupuestos(x.Orden)}/{v.Version}", x.Jefe);
        var cantidades = consulta.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("id").GetString() == lRef).GetProperty("cantidades");
        Assert.Equal((2m, 0m), (cantidades.GetProperty("reservada").GetDecimal(), cantidades.GetProperty("porSurtir").GetDecimal()));
        var lista = await e.ObtenerAsync(Autorizaciones(x.Orden), x.Jefe);
        Assert.Equal(parcial, lista.Cuerpo.GetProperty("elementos")[0].GetProperty("totalAutorizado").GetDecimal());
        var oculta = await e.ObtenerAsync(Autorizaciones(x.Orden), x.SinImportes);
        Assert.True(oculta.Estado == HttpStatusCode.OK, oculta.Texto);
        Assert.False(oculta.Cuerpo.GetProperty("elementos")[0].TryGetProperty("totalAutorizado", out _));
        Assert.DoesNotContain(parcial.ToString(System.Globalization.CultureInfo.InvariantCulture), oculta.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"{Presupuestos(x.Orden)}/{v.Version}/calcular", x.SinImportes, new { lineas = new[] { lRef } })).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_04_la_autorizacion_parcial_guarda_quien_autorizo_el_medio_la_hora_quien_registro_y_la_version_vista()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var primera = await e.ProductoAsync(x.T, "TAL-EVI-REF", 1234.57m, existencia: 5m);
        var segunda = await e.ProductoAsync(x.T, "TAL-EVI-MO", 251.37m, tipo: "servicio");
        var tercera = await e.ProductoAsync(x.T, "TAL-EVI-OTRA", 87.43m, existencia: 5m);
        var v1 = await EnviarAsync(x, ("refaccion", primera, 2m), ("manoObra", segunda, 1m), ("refaccion", tercera, 3m));
        var v2 = await EnviarAsync(x); // la versión 2 copia las tres líneas
        Assert.Equal((2, 3), (v2.Version, v2.Lineas.Length));
        Assert.NotEqual(v1.Huella, v2.Huella);

        // El envío fue a las 12:00 UTC del reloj de la prueba; la respuesta del cliente llega 17 minutos después.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(17));
        var r = await AutorizarAsync(x, v2, "parcial", [v2.Lineas[0], v2.Lineas[1]], [v2.Lineas[2]]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);

        Assert.Equal(1, await e.ContarAsync("tal_autorizacion"));
        Assert.Equal("Chofer Ficticio", await e.ConsultarEscalarAsync<string>("SELECT autorizo_nombre FROM tal_autorizacion"));
        Assert.Equal("telefono", await e.ConsultarEscalarAsync<string>("SELECT medio FROM tal_autorizacion"));
        Assert.Equal(new DateTime(2026, 11, 30, 12, 17, 0), await e.ConsultarEscalarAsync<DateTime>("SELECT autorizada_en FROM tal_autorizacion"));
        Assert.Equal(1, await e.ContarAsync("tal_autorizacion", "registro_id = (SELECT id FROM core_usuario WHERE nombre_acceso = 'jefe')"));
        Assert.Equal(1, await e.ContarAsync("tal_autorizacion", $"presupuesto_id = (SELECT id FROM tal_presupuesto WHERE version_numero = 2) AND presupuesto_huella = '{v2.Huella}'"));

        Assert.Equal(3, await e.ContarAsync("tal_autorizacion_linea"));
        foreach (var (linea, decision, cantidad) in new[] { (v2.Lineas[0], "autorizada", 2), (v2.Lineas[1], "autorizada", 1), (v2.Lineas[2], "rechazada", 0) })
        {
            Assert.Equal(1, await e.ContarAsync("tal_autorizacion_linea", $"orden_linea_id = UUID_TO_BIN('{linea}') AND decision = '{decision}' AND cantidad_autorizada = {cantidad}"));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_05_existencia_insuficiente_reserva_parcial_y_deja_la_orden_en_espera_con_evidencia_valida_y_sin_vencer()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var refaccion = await e.ProductoAsync(x.T, "TAL-ESP-REF", 432.19m, existencia: 1m);

        // La sucursal en UTC+14: el reloj (2026-11-30 12:00 UTC) es 2026-12-01 en la fecha local. Vencido = el último día vigente ya pasó en la fecha local, no en la UTC.
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'Pacific/Kiritimati' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        await e.EjecutarAsync($"UPDATE core_sucursal SET zona_horaria = 'Pacific/Kiritimati' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");
        var v1 = await EnviarAsync(x, ("refaccion", refaccion, 2m));
        await e.EjecutarAsync("UPDATE tal_presupuesto SET vigente_hasta = '2026-11-30' WHERE version_numero = 1"); // hoy en UTC, ayer en la sucursal
        var vencido = await AutorizarAsync(x, v1, "total", v1.Lineas, [], medio: "mensaje", evidencia: await EvidenciaAsync(x));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.presupuesto.vencido"), (vencido.Estado, vencido.Codigo));

        var crear = await e.ConClaveAsync(HttpMethod.Post, Presupuestos(x.Orden), x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var borrador = await e.ObtenerAsync($"{Presupuestos(x.Orden)}/2", x.Jefe);
        var enviar = await e.ConClaveAsync(
            HttpMethod.Post, $"{Presupuestos(x.Orden)}/2/enviar", x.Jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(enviar.Estado == HttpStatusCode.OK, enviar.Texto);
        var v2 = new Enviado(2, enviar.Propiedad("huella")!, v1.Lineas, 0m);
        await e.EjecutarAsync("UPDATE tal_presupuesto SET vigente_hasta = '2026-12-01' WHERE version_numero = 2"); // el último día local todavía vale
        var calculo = await e.PublicarAsync($"{Presupuestos(x.Orden)}/2/calcular", x.Jefe, new { lineas = v2.Lineas });
        var total = calculo.Cuerpo.GetProperty("total").GetDecimal();

        // La versión reemplazada ya no se autoriza.
        var reemplazada = await AutorizarAsync(x, v1, "total", v1.Lineas, [], medio: "mensaje", evidencia: await EvidenciaAsync(x));
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.version_no_vigente"), (reemplazada.Estado, reemplazada.Codigo));

        // Presencial exige la firma; una evidencia de otra entidad no sirve.
        var sinFirma = await AutorizarAsync(x, v2, "total", v2.Lineas, [], medio: "presencial");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-004"), (sinFirma.Estado, sinFirma.Codigo));
        var ajena = await AutorizarAsync(x, v2, "total", v2.Lineas, [], medio: "presencial", evidencia: await EvidenciaAsync(x, "tal_orden_ingreso"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.archivo.no_valido"), (ajena.Estado, ajena.Codigo));

        // Existencia 1 y 2 autorizadas: reserva 1, falta 1 y la orden pasa a espera en la misma transacción (filas 5 y 8). Lo registra quien no ve importes: ni el 201 ni el 409
        // de la misma autorización con otra clave llevan el total (L42).
        var id = EscenarioTaller.NuevoId();
        var r = await AutorizarAsync(x, v2, "total", v2.Lineas, [], medio: "presencial", evidencia: await EvidenciaAsync(x), token: x.SinImportes, id: id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.False(r.Cuerpo.TryGetProperty("totalAutorizado", out _));
        Assert.False(r.Cuerpo.GetProperty("autorizacion").TryGetProperty("totalAutorizado", out _));
        Assert.DoesNotContain(total.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Texto, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("tal_autorizacion", $"total_autorizado = {total.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        var repetida = await AutorizarAsync(x, v2, "total", v2.Lineas, [], medio: "presencial", evidencia: await EvidenciaAsync(x), token: x.SinImportes, id: id);
        Assert.Equal((HttpStatusCode.Conflict, "tal.autorizacion.ya_registrada"), (repetida.Estado, repetida.Codigo));
        Assert.False(repetida.Cuerpo.GetProperty("autorizacion").TryGetProperty("totalAutorizado", out _));
        Assert.DoesNotContain(total.ToString(System.Globalization.CultureInfo.InvariantCulture), repetida.Texto, StringComparison.Ordinal);
        Assert.Equal("enEsperaRefaccion", r.Propiedad("ordenEstado"));
        Assert.Equal((1m, 1m), (Linea(r, v2.Lineas[0]).GetProperty("reservada").GetDecimal(), Linea(r, v2.Lineas[0]).GetProperty("porSurtir").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "estado = 'activa' AND cantidad = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'revisar_espera' AND estado_anterior = 'autorizada' AND estado_nuevo = 'en_espera_refaccion' AND usuario_id IS NULL"));
        Assert.Equal("enEsperaRefaccion", await EstadoAsync(x));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_TAL_58_rechazo_total_sin_reservas_con_el_cargo_apagado_encendido_y_mal_configurado()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var refaccion = await e.ProductoAsync(x.T, "TAL-REC-REF", 643.21m, existencia: 4m);
        var diagnostico = await e.ProductoAsync(x.T, "TAL-DIAG", 350.37m, tipo: "concepto");

        // Apagado (por omisión): rechazada, sin reservas, sin cargo.
        var v1 = await EnviarAsync(x, ("refaccion", refaccion, 1m));
        var evidencia1 = await EvidenciaAsync(x);
        var r1 = await AutorizarAsync(x, v1, "rechazo", [], v1.Lineas, medio: "mensaje", evidencia: evidencia1);
        Assert.True(r1.Estado == HttpStatusCode.Created, r1.Texto);
        Assert.Equal("rechazada", r1.Propiedad("ordenEstado"));
        Assert.Equal("0.00", r1.Cuerpo.GetProperty("totalAutorizado").GetRawText());
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));
        Assert.Equal(0, await e.ContarAsync("tal_orden_linea", "tipo = 'concepto'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.rechazada'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.autorizada'"));

        // Encendido y con concepto: la línea del cargo nace autorizada, con su renglón «Cargo por política» (C2 lleva a una versión nueva).
        await e.ParametroAsync(x.T.Admin, "tal.diagnostico_cobrar_al_rechazar", "empresa", true);
        await e.ParametroAsync(x.T.Admin, "tal.concepto_diagnostico", "empresa", diagnostico);
        var v2 = await EnviarAsync(x);

        // La evidencia ya usada por otra autorización y la de otra orden no sirven (SPEC-TAL-002 §6.1 punto 8, prueba 12).
        var usada = await AutorizarAsync(x, v2, "rechazo", [], v2.Lineas, medio: "mensaje", evidencia: evidencia1);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.archivo.no_valido"), (usada.Estado, usada.Codigo));
        var (_, otraUnidad) = await x.M.OtraUnidadAsync("ECO-OTRA");
        var otraOrden = await x.M.AbrirAsync(EscenarioTaller.Apertura(x.M.Cliente, otraUnidad));
        Assert.True(otraOrden.Estado == HttpStatusCode.Created, otraOrden.Texto);
        var deOtra = await AutorizarAsync(x, v2, "rechazo", [], v2.Lineas, medio: "mensaje", evidencia: await EvidenciaAsync(x, entidadId: otraOrden.Propiedad("id")));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.archivo.no_valido"), (deOtra.Estado, deOtra.Codigo));

        var r2 = await AutorizarAsync(x, v2, "rechazo", [], v2.Lineas, medio: "mensaje", evidencia: await EvidenciaAsync(x));
        Assert.True(r2.Estado == HttpStatusCode.Created, r2.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "tipo = 'concepto' AND estado = 'autorizada' AND cantidad_autorizada = 1 AND precio_lista = 350.37"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cargo_diagnostico' AND nota = 'Cargo por política'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.rechazada' AND JSON_TYPE(JSON_EXTRACT(cuerpo, '$.cargoDiagnosticoLineaId')) = 'STRING'"));
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));

        // Si la orden se presupuesta de nuevo (C2), el cargo se cancela. Mal configurado: el rechazo se registra igual, con advertencia y sin cargo.
        await e.ParametroAsync(x.T.Admin, "tal.concepto_diagnostico", "sucursal", EscenarioTaller.NuevoId());
        var v3 = await EnviarAsync(x);
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "tipo = 'concepto' AND estado = 'cancelada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "accion = 'cancelar_cargo_diagnostico'"));
        var r3 = await AutorizarAsync(x, v3, "rechazo", [], v3.Lineas, medio: "mensaje", evidencia: await EvidenciaAsync(x));
        Assert.True(r3.Estado == HttpStatusCode.Created, r3.Texto);
        Assert.Equal("tal.diagnostico.cargo_no_configurado", r3.Cuerpo.GetProperty("advertencias")[0].GetProperty("codigo").GetString());
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "tipo = 'concepto'"));
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo", "origen = 'rechazo'")); // una sola recomendación por la misma línea rechazada tres veces
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_diez_registros_a_la_vez_sobre_la_misma_version_dejan_una_autorizacion_y_una_reserva_por_linea()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var refaccion = await e.ProductoAsync(x.T, "TAL-CON-REF", 98.76m, existencia: 10m);
        var v = await EnviarAsync(x, ("refaccion", refaccion, 3m));
        var ordenVersion = await VersionAsync(x);
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => AutorizarAsync(x, v, "total", v.Lineas, [], ordenVersion: ordenVersion)));
        Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Created);
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.True(r.Estado == HttpStatusCode.Conflict, r.Texto));
        Assert.Equal(1, await e.ContarAsync("tal_autorizacion"));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "cantidad = 3"));
    }
}

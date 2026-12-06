using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// IT-395 (C1), SPEC-COM-002 §5.1, FR-COM-006, AC-V1B-01. Los literales de permisos, rutas, errores, eventos y folio son los del contrato escritos a mano (L4). El criterio AC-V1B-02 (órdenes que
/// atienden la requisición) depende de la tabla de órdenes de C3: aquí se comprueba que sin órdenes nada está atendido. Datos ficticios; sin ningún motivo ni monto del negocio.
/// </summary>
public sealed class RequisicionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(MarcoDeCompras C, string Solicita, string Comprador, string Almacenista, string MotivoCancela, string MotivoRechazo, string MotivoDeOtroTipo)
    {
        public EscenarioDeSesion E => C.E;
    }

    private async Task<Marco> MarcoAsync()
    {
        var c = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        // El ayudante común deriva el prefijo del nombre y «re» ya es el de la recepción: la serie de requisiciones lleva el suyo (literal propio).
        var serie = await e.PublicarAsync("/api/v1/core/series", c.Admin, new { tipoDocumento = "com.requisicion", prefijo = "RQ-", siguiente = 1, longitud = 5 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        _ = await e.CrearUsuarioConRolAsync("solicita", ["com.requisicion.registrar"]);
        _ = await e.CrearUsuarioConRolAsync("comprador", ["com.compra.registrar"]);
        return new Marco(
            c, await e.TokenDeAsync("solicita"), await e.TokenDeAsync("comprador"), c.Almacenista,
            await MotivoAsync(e, c.Admin, "CRQ", "cancelacionRequisicion"), await MotivoAsync(e, c.Admin, "RRQ", "rechazoRequisicion"), c.Motivo);
    }

    private static async Task<string> MotivoAsync(EscenarioDeSesion e, string token, string clave, string tipo)
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave, descripcion = "Motivo " + clave, tipo });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static object Cuerpo(Guid id, string concepto, decimal cantidad, string? area = "Mostrador", Guid? linea = null) =>
        new { requisicionId = id, area, observaciones = "Prueba", lineas = new[] { new { lineaId = linea ?? Guid.CreateVersion7(), conceptoId = concepto, cantidad, fechaRequerida = "2030-01-15", nota = "Urgente" } } };

    private static async Task<string> CrearAsync(Marco m, decimal cantidad = 10m)
    {
        var id = Guid.CreateVersion7();
        var r = await m.E.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, Cuerpo(id, m.C.Producto, cantidad), Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id.ToString();
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_01_el_almacenista_registra_con_folio_estado_registrada_pendiente_completo_y_sin_costos_con_bitacora_y_evento()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var id = Guid.CreateVersion7();
        var cuerpo = Cuerpo(id, m.C.Producto, 10m);

        var r = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, cuerpo, "k-rq-1");
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal($"/api/v1/com/requisiciones/{id}", r.Original.Headers.Location!.ToString());
        Assert.Equal("RQ-00001", r.Propiedad("folio"));
        Assert.Equal("registrada", r.Propiedad("estado"));
        var linea = r.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(10m, linea.GetProperty("cantidad").GetDecimal());
        Assert.Equal(0m, linea.GetProperty("atendida").GetDecimal());
        Assert.Equal(10m, linea.GetProperty("pendiente").GetDecimal());
        Assert.Equal("2030-01-15", linea.GetProperty("fechaRequerida").GetString());
        Assert.Equal(m.C.Producto, linea.GetProperty("conceptoId").GetString());
        Assert.DoesNotContain("costo", r.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("importe", r.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_requisicion' AND accion = 'registrar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.requisicion.registrada'"));

        // Misma clave, otra clave con el mismo contenido y cinco a la vez: una sola requisición y un solo folio.
        Assert.Equal(r.Texto, (await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, cuerpo, "k-rq-1")).Texto);
        Assert.Equal("RQ-00001", (await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, cuerpo, "k-rq-2")).Propiedad("folio"));
        var cinco = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, cuerpo, "k-rq-1")));
        Assert.All(cinco, x => Assert.Equal(id.ToString(), x.Propiedad("id")));
        Assert.Equal(1, await e.ContarAsync("com_requisicion"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.requisicion.registrada'"));

        // El mismo identificador con otro contenido: 409 con el id al nivel del error.
        var distinto = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, Cuerpo(id, m.C.Producto, 9m), "k-rq-3");
        Assert.Equal(HttpStatusCode.Conflict, distinto.Estado);
        Assert.Equal("com.requisicion.ya_registrada", distinto.Codigo);
        Assert.Equal(id.ToString(), distinto.Propiedad("id"));

        // La siguiente toma el folio que sigue.
        var segunda = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, Cuerpo(Guid.CreateVersion7(), m.C.Producto, 1m), "k-rq-4");
        Assert.Equal("RQ-00002", segunda.Propiedad("folio"));

        // Consulta por id y lista: sin costos, con el solicitante.
        var detalle = await e.ObtenerAsync($"/api/v1/com/requisiciones/{id}", m.Solicita);
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        Assert.False(string.IsNullOrEmpty(detalle.Cuerpo.GetProperty("solicitante").GetProperty("nombre").GetString()));
        var lista = await e.ObtenerAsync($"/api/v1/com/requisiciones?pendientes=true&conceptoId={m.C.Producto}", m.Comprador);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=atendida", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=enAtencion", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=registrada", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=otro", m.Comprador)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_006_validaciones_y_permisos_de_alta_y_lectura()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var alta = (object cuerpo, string token) => e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", token, cuerpo, Guid.NewGuid().ToString());

        var sinLineas = await alta(new { requisicionId = Guid.CreateVersion7(), lineas = Array.Empty<object>() }, m.Solicita);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinLineas.Estado);
        Assert.Equal("com.requisicion.sin_lineas", sinLineas.Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Producto, 0m), m.Solicita)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Producto, 1.00001m), m.Solicita)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), Guid.NewGuid().ToString(), 1m), m.Solicita)).Codigo);
        var repetida = Guid.CreateVersion7();
        Assert.Equal("core.datos_invalidos", (await alta(new { requisicionId = Guid.CreateVersion7(), lineas = new[] { new { lineaId = repetida, conceptoId = m.C.Producto, cantidad = 1m }, new { lineaId = repetida, conceptoId = m.C.Producto, cantidad = 2m } } }, m.Solicita)).Codigo);
        var servicio = await e.ConceptoOkAsync(m.C.Admin, await e.UnidadAsync(m.C.Admin, "SRV"), "SERV-RQ", tipo: "servicio");
        Assert.Equal("BR-CAT-005", (await alta(Cuerpo(Guid.CreateVersion7(), servicio, 1m), m.Solicita)).Codigo);
        Assert.Equal(0, await e.ContarAsync("com_requisicion"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'com_requisicion'"));

        // Permisos: el almacenista (solo recibe) no registra ni lee; el comprador lee pero no registra.
        Assert.Equal(HttpStatusCode.Forbidden, (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Producto, 1m), m.Almacenista)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Producto, 1m), m.Comprador)).Estado);
        var id = await CrearAsync(m);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/com/requisiciones/{id}", m.Almacenista)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/com/requisiciones", m.Almacenista)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/com/requisiciones/{id}", m.Comprador)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/requisiciones/{Guid.NewGuid()}", m.Solicita)).Estado);

        // Otra sucursal: no existe para esta (404 en detalle, fuera de la lista, y no se cambia ni se cancela).
        await e.EjecutarAsync($"UPDATE com_requisicion_linea SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE requisicion_id = UUID_TO_BIN('{id}')");
        await e.EjecutarAsync($"UPDATE com_requisicion SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/requisiciones/{id}", m.Solicita)).Estado);
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/requisiciones", m.Solicita)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/requisiciones/{id}", m.Solicita, new { area = "X", version = 1 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/requisiciones/{id}/cancelar", m.Solicita, new { motivoId = m.MotivoCancela, version = 1 }, Guid.NewGuid().ToString())).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_006_cambio_reemplaza_lineas_con_version_bitacora_y_evento_y_conserva_lo_que_no_se_envia()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var id = await CrearAsync(m);
        var ruta = $"/api/v1/com/requisiciones/{id}";

        Assert.Equal("core.datos_invalidos", (await e.ConClaveAsync(HttpMethod.Put, ruta, m.Solicita, new { area = "Taller" }, Guid.NewGuid().ToString())).Codigo);
        var nueva = Guid.CreateVersion7();
        var cambio = await e.ConClaveAsync(HttpMethod.Put, ruta, m.Solicita, new { area = "Taller", lineas = new[] { new { lineaId = nueva, conceptoId = m.C.Producto, cantidad = 4m } }, version = 1 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        Assert.Equal("Taller", cambio.Propiedad("area"));
        Assert.Equal(2, cambio.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(4m, cambio.Cuerpo.GetProperty("lineas")[0].GetProperty("pendiente").GetDecimal());
        Assert.Equal(1, cambio.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal(1, await e.ContarAsync("com_requisicion_linea", $"requisicion_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_requisicion' AND accion = 'actualizar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.requisicion.actualizada'"));

        // Solo el área: las líneas se conservan. Una versión vieja: 409. Sin líneas: 422 y no cambia nada.
        var soloArea = await e.ConClaveAsync(HttpMethod.Put, ruta, m.Solicita, new { area = (string?)null, version = 2 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, soloArea.Estado);
        Assert.Equal(1, soloArea.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal(HttpStatusCode.Conflict, (await e.ConClaveAsync(HttpMethod.Put, ruta, m.Solicita, new { area = "Otra", version = 2 }, Guid.NewGuid().ToString())).Estado);
        var vacio = await e.ConClaveAsync(HttpMethod.Put, ruta, m.Solicita, new { lineas = Array.Empty<object>(), version = 3 }, Guid.NewGuid().ToString());
        Assert.Equal("com.requisicion.sin_lineas", vacio.Codigo);
        Assert.Equal(1, await e.ContarAsync("com_requisicion_linea", $"requisicion_id = UUID_TO_BIN('{id}')"));

        // El comprador no cambia; una requisición terminada no se cambia (estado_no_valido con el estado).
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ConClaveAsync(HttpMethod.Put, ruta, m.Comprador, new { area = "X", version = 3 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ConClaveAsync(HttpMethod.Post, ruta + "/cancelar", m.Solicita, new { motivoId = m.MotivoCancela, version = 3 }, Guid.NewGuid().ToString())).Estado);
        var tarde = await e.ConClaveAsync(HttpMethod.Put, ruta, m.Solicita, new { area = "X", version = 4 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tarde.Estado);
        Assert.Equal("com.requisicion.estado_no_valido", tarde.Codigo);
        Assert.Equal("cancelada", tarde.Propiedad("estado"));
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_006_cancelar_la_pide_quien_solicita_y_rechazar_el_comprador_con_motivo_del_tipo_bitacora_y_evento()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var a = await CrearAsync(m);
        var b = await CrearAsync(m);
        var post = (string id, string accion, string token, object cuerpo) => e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/requisiciones/{id}/{accion}", token, cuerpo, Guid.NewGuid().ToString());

        // Cada acción es de su permiso.
        Assert.Equal(HttpStatusCode.Forbidden, (await post(a, "cancelar", m.Comprador, new { motivoId = m.MotivoCancela, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await post(a, "rechazar", m.Solicita, new { motivoId = m.MotivoRechazo, version = 1 })).Estado);
        // Motivo de otro tipo, el del par contrario, sin motivo o sin versión: 422 y no cambia nada.
        Assert.Equal("core.datos_invalidos", (await post(a, "cancelar", m.Solicita, new { motivoId = m.MotivoRechazo, version = 1 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await post(a, "cancelar", m.Solicita, new { motivoId = m.MotivoDeOtroTipo, version = 1 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await post(a, "rechazar", m.Comprador, new { motivoId = m.MotivoCancela, version = 1 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await post(a, "cancelar", m.Solicita, new { version = 1 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await post(a, "cancelar", m.Solicita, new { motivoId = m.MotivoCancela })).Codigo);
        Assert.Equal(HttpStatusCode.Conflict, (await post(a, "cancelar", m.Solicita, new { motivoId = m.MotivoCancela, version = 7 })).Estado);
        Assert.Equal("registrada", (await e.ObtenerAsync($"/api/v1/com/requisiciones/{a}", m.Solicita)).Propiedad("estado"));

        var cancelada = await post(a, "cancelar", m.Solicita, new { motivoId = m.MotivoCancela, version = 1 });
        Assert.Equal(HttpStatusCode.OK, cancelada.Estado);
        Assert.Equal("cancelada", cancelada.Propiedad("estado"));
        Assert.Equal("Motivo CRQ", cancelada.Propiedad("motivo"));
        var rechazada = await post(b, "rechazar", m.Comprador, new { motivoId = m.MotivoRechazo, version = 1 });
        Assert.Equal(HttpStatusCode.OK, rechazada.Estado);
        Assert.Equal("rechazada", rechazada.Propiedad("estado"));

        // Una terminada no se cancela ni se rechaza otra vez.
        var otra = await post(a, "rechazar", m.Comprador, new { motivoId = m.MotivoRechazo, version = 2 });
        Assert.Equal("com.requisicion.estado_no_valido", otra.Codigo);
        Assert.Equal("cancelada", otra.Propiedad("estado"));
        Assert.Equal("com.requisicion.estado_no_valido", (await post(b, "cancelar", m.Solicita, new { motivoId = m.MotivoCancela, version = 2 })).Codigo);

        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_requisicion' AND accion = 'cancelar'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_requisicion' AND accion = 'rechazar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.requisicion.cancelada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.requisicion.rechazada'"));
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=cancelada", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=rechazada", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/requisiciones?pendientes=true", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
    }
}

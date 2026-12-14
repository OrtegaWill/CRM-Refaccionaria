using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// IT-404 (C3), SPEC-COM-002 §5.3, FR-COM-008, BR-COM-004, US-COM-012 y 016, AC-V1B-02 y 04. Los literales de permisos, rutas, errores, eventos y estados son los del contrato escritos a mano (L4). Los importes y límites
/// son de ejemplo de la prueba (el límite de 1000 no es un dato del negocio: DN-02 sigue pendiente). Datos ficticios.
/// </summary>
public sealed class OrdenesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Limite = "1000";

    private sealed record Marco(MarcoDeCompras C, string Comprador, string Jefe, string SinAutorizar, string SinCosto, string Solicita, string MotivoCancelar, string MotivoCerrar)
    {
        public EscenarioDeSesion E => C.E;
    }

    /// <summary>Un usuario con los permisos dados; <c>com.compra.autorizar</c> con el límite dado (nulo: sin tope).</summary>
    private static async Task<string> UsuarioAsync(EscenarioDeSesion e, string nombre, IEnumerable<string> permisos, decimal? limiteDeAutorizar)
    {
        var lista = permisos.ToList();
        var creado = await e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, nombre, "Persona " + nombre, EscenarioDeSesion.Contrasena, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(creado.EsCorrecto, creado.Error?.Mensaje);
        var concesiones = lista.Select(p => new ConcesionSolicitada(p, p == "com.compra.autorizar" ? limiteDeAutorizar : null)).ToList();
        var rol = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol("rol-" + nombre, concesiones), SolicitanteDePrueba.Con(lista), OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, creado.Valor.Id, rol.Id, TipoDeAlcance.Empresa, EscenarioDeSesion.EmpresaId, SolicitanteDePrueba.Con(lista), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        await e.LiberarDelCambioDeContrasenaAsync(creado.Valor.Id);
        return await e.TokenDeAsync(nombre);
    }

    private async Task<Marco> MarcoAsync()
    {
        var c = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        await e.SerieAsync(c.Admin, "com.orden");
        var serie = await e.PublicarAsync("/api/v1/core/series", c.Admin, new { tipoDocumento = "com.requisicion", prefijo = "RQ-", siguiente = 1, longitud = 5 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var comprador = await UsuarioAsync(e, "comprador", [PermisosDeCompras.CompraRegistrar, PermisosDeCatalogo.CostoConsultar, PermisosDeCompras.CompraAutorizar, PermisosDeCompras.RecepcionRegistrar], decimal.Parse(Limite, System.Globalization.CultureInfo.InvariantCulture));
        var jefe = await UsuarioAsync(e, "jefe", [PermisosDeCompras.CompraAutorizar, PermisosDeCatalogo.CostoConsultar], null);
        var sinAutorizar = await UsuarioAsync(e, "sinautorizar", [PermisosDeCompras.CompraRegistrar, PermisosDeCatalogo.CostoConsultar], null);
        var sinCosto = await UsuarioAsync(e, "sincosto", [PermisosDeCompras.CompraRegistrar], null);
        var solicita = await UsuarioAsync(e, "solicita", [PermisosDeCompras.RequisicionRegistrar], null);
        var cancelar = await e.PublicarAsync("/api/v1/core/catalogos/motivos", c.Admin, new { clave = "CAN", descripcion = "Motivo de cancelación", tipo = "cancelacionOrden" });
        Assert.True(cancelar.Estado == HttpStatusCode.Created, cancelar.Texto);
        var cerrar = await e.PublicarAsync("/api/v1/core/catalogos/motivos", c.Admin, new { clave = "CIE", descripcion = "Motivo de cierre", tipo = "cierreOrden" });
        Assert.True(cerrar.Estado == HttpStatusCode.Created, cerrar.Texto);
        return new Marco(c, comprador, jefe, sinAutorizar, sinCosto, solicita, cancelar.Propiedad("id")!, cerrar.Propiedad("id")!);
    }

    private static object Cuerpo(Guid id, string proveedor, string concepto, decimal cantidad, decimal costo, Guid? lineaId = null, Guid? requisicionLinea = null, string? almacen = null) =>
        new
        {
            ordenId = id,
            proveedorId = proveedor,
            almacenId = almacen,
            fechaEntregaEsperada = "2099-01-15",
            lineas = new[] { new { lineaId = lineaId ?? Guid.CreateVersion7(), conceptoId = concepto, cantidad, costoUnitario = costo, requisicionLineaId = requisicionLinea } },
        };

    private static async Task<(string Id, string Linea, int Version)> OrdenAsync(Marco m, decimal cantidad, decimal costo, string? token = null, Guid? requisicionLinea = null, string? almacen = null)
    {
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var r = await m.E.ConClaveAsync(HttpMethod.Post, "/api/v1/com/ordenes", token ?? m.Comprador, Cuerpo(id, m.C.Proveedor, m.C.Producto, cantidad, costo, linea, requisicionLinea, almacen), Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id.ToString(), linea.ToString(), r.Cuerpo.GetProperty("version").GetInt32());
    }

    private static Task<RespuestaHttp> AccionAsync(Marco m, string id, string accion, object cuerpo, string? token = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/ordenes/{id}/{accion}", token ?? m.Comprador, cuerpo, Guid.NewGuid().ToString());

    private static async Task<int> VersionAsync(Marco m, string id) => (await m.E.ObtenerAsync($"/api/v1/com/ordenes/{id}", m.Comprador)).Cuerpo.GetProperty("version").GetInt32();

    /// <summary>Una orden confirmada por quien la confirma (su importe cabe en su límite) y enviada: su identificador y el de su compra.</summary>
    private static async Task<(string Orden, string Linea, string Compra)> EnviadaAsync(Marco m, decimal cantidad, decimal costo, string? almacen = null)
    {
        var (id, linea, _) = await OrdenAsync(m, cantidad, costo, almacen: almacen);
        var confirmada = await AccionAsync(m, id, "confirmar", new { version = await VersionAsync(m, id) });
        Assert.True(confirmada.Estado == HttpStatusCode.OK, confirmada.Texto);
        var enviada = await AccionAsync(m, id, "enviar", new { version = await VersionAsync(m, id) });
        Assert.True(enviada.Estado == HttpStatusCode.OK, enviada.Texto);
        return (id, linea, enviada.Propiedad("compraId")!);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_02_una_requisicion_atendida_por_dos_ordenes_pasa_a_en_atencion_y_a_atendida_y_una_orden_cancelada_no_atiende()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var requisicion = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var alta = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, new { requisicionId = requisicion, lineas = new[] { new { lineaId = linea, conceptoId = m.C.Producto, cantidad = 10m } } }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.Equal("registrada", alta.Propiedad("estado"));
        async Task<(string Estado, decimal Atendida, decimal Pendiente)> LeerAsync()
        {
            var r = await e.ObtenerAsync($"/api/v1/com/requisiciones/{requisicion}", m.Comprador);
            var l = r.Cuerpo.GetProperty("lineas")[0];
            return (r.Propiedad("estado")!, l.GetProperty("atendida").GetDecimal(), l.GetProperty("pendiente").GetDecimal());
        }

        // Una orden por 4 de las 10: en atención. Aunque la orden sea un borrador, la requisición ya está pedida.
        var (primera, _, _) = await OrdenAsync(m, 4m, 100m, requisicionLinea: linea);
        Assert.Equal(("enAtencion", 4m, 6m), await LeerAsync());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=enAtencion", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=registrada", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=atendida", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());

        // No se cambia ni se cancela una requisición ya atendida en parte (422 con el estado).
        var cambio = await e.ReemplazarAsync($"/api/v1/com/requisiciones/{requisicion}", m.Solicita, new { area = "Otra", version = 1 });
        Assert.Equal("com.requisicion.estado_no_valido", cambio.Codigo);
        Assert.Equal("enAtencion", cambio.Propiedad("estado"));

        // La segunda orden por los 6 restantes: atendida, pendiente cero.
        var (segunda, _, _) = await OrdenAsync(m, 6m, 100m, requisicionLinea: linea);
        Assert.Equal(("atendida", 10m, 0m), await LeerAsync());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/requisiciones?estado=atendida", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/requisiciones?pendientes=true", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());

        // Cancelar la segunda orden devuelve esos 6 a pendientes; la requisición vuelve a estar en atención.
        var cancela = await AccionAsync(m, segunda, "cancelar", new { motivoId = m.MotivoCancelar, version = 1 });
        Assert.Equal(HttpStatusCode.OK, cancela.Estado);
        Assert.Equal(("enAtencion", 4m, 6m), await LeerAsync());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/requisiciones?pendientes=true", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());

        // Atender de más no se impide: el pendiente no baja de cero.
        _ = await OrdenAsync(m, 20m, 1m, requisicionLinea: linea);
        Assert.Equal(("atendida", 24m, 0m), await LeerAsync());

        // Filtra la orden por requisición.
        Assert.Equal(3, (await e.ObtenerAsync($"/api/v1/com/ordenes?requisicionId={requisicion}", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync($"/api/v1/com/ordenes?requisicionId={Guid.NewGuid()}", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(primera, (await e.ObtenerAsync($"/api/v1/com/ordenes/{primera}", m.Comprador)).Propiedad("id"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_04_confirmar_hasta_el_limite_pasa_y_arriba_pide_428_con_la_huella_y_la_autoriza_otra_persona_una_sola_vez()
    {
        var m = await MarcoAsync();
        using var e = m.E;

        // Bajo el límite del comprador (500 de 1000): queda autorizada por el propio usuario, sin solicitud.
        var (bajo, _, _) = await OrdenAsync(m, 5m, 100m);
        var ok = await AccionAsync(m, bajo, "confirmar", new { version = 1 });
        Assert.Equal(HttpStatusCode.OK, ok.Estado);
        Assert.Equal("autorizada", ok.Propiedad("estado"));
        Assert.Equal("Persona comprador", ok.Cuerpo.GetProperty("autorizacion").GetProperty("autorizadoPor").GetProperty("nombre").GetString());
        Assert.Equal(JsonValueKindNulo, ok.Cuerpo.GetProperty("autorizacion").GetProperty("id").ValueKind);
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));

        // Justo en el límite (10 × 100 = 1000): el límite es inclusivo.
        var (igual, _, _) = await OrdenAsync(m, 10m, 100m);
        Assert.Equal("autorizada", (await AccionAsync(m, igual, "confirmar", new { version = 1 })).Propiedad("estado"));

        // Un centavo arriba (1000.10): 428 con los datos de la autorización y nada se guarda.
        var (alto, _, _) = await OrdenAsync(m, 10m, 100.01m);
        var pide = await AccionAsync(m, alto, "confirmar", new { version = 1 });
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("com.compra.autorizar", pide.Propiedad("accion"));
        Assert.Equal(1000.10m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(1000m, pide.Cuerpo.GetProperty("limiteUsuario").GetDecimal());
        Assert.Equal("importe", pide.Propiedad("unidad"));
        Assert.False(pide.Cuerpo.GetProperty("motivoRequerido").GetBoolean());
        Assert.Equal("borrador", (await e.ObtenerAsync($"/api/v1/com/ordenes/{alto}", m.Comprador)).Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", $"entidad = 'com_orden' AND accion = 'autorizar' AND entidad_id = UUID_TO_BIN('{alto}')"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.autorizada' AND CAST(cuerpo AS CHAR) LIKE '%" + alto + "%'"));
        var solicitud = pide.Propiedad("solicitudId")!;

        // Quien solicita no se autoriza; sin com.compra.autorizar tampoco; sí otra persona con permiso.
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.SinAutorizar, new { motivo = "x" })).Estado);
        Assert.NotEqual(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Comprador, new { motivo = "yo mismo" })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Jefe, new { motivo = "Autorizado en la prueba" })).Estado);

        // Es de esa orden: en otra con el mismo importe (otra huella) no sirve.
        var (gemela, _, _) = await OrdenAsync(m, 10m, 100.01m);
        Assert.Equal("core.autorizacion.no_valida", (await AccionAsync(m, gemela, "confirmar", new { version = 1, autorizacionId = solicitud })).Codigo);

        // Con la suya queda autorizada, con quién la autorizó, y vale una sola vez.
        var buena = await AccionAsync(m, alto, "confirmar", new { version = 1, autorizacionId = solicitud });
        Assert.Equal(HttpStatusCode.OK, buena.Estado);
        Assert.Equal("autorizada", buena.Propiedad("estado"));
        Assert.Equal("Persona jefe", buena.Cuerpo.GetProperty("autorizacion").GetProperty("autorizadoPor").GetProperty("nombre").GetString());
        Assert.Equal(solicitud, buena.Cuerpo.GetProperty("autorizacion").GetProperty("id").GetString());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'com_orden' AND accion = 'autorizar' AND entidad_id = UUID_TO_BIN('{alto}')"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.autorizada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'com.orden.autorizada' AND CAST(cuerpo AS CHAR) LIKE '%{alto}%'"));

        // Otra orden por el mismo importe y con la autorización ya usada: no sirve (un solo uso).
        Assert.Equal("core.autorizacion.no_valida", (await AccionAsync(m, gemela, "confirmar", new { version = 1, autorizacionId = solicitud })).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_04_la_autorizacion_no_sirve_si_la_orden_cambio_aunque_el_importe_sea_el_mismo()
    {
        var m = await MarcoAsync();
        using var e = m.E;

        var (id, _, _) = await OrdenAsync(m, 10m, 100.01m);
        var pide = await AccionAsync(m, id, "confirmar", new { version = 1 });
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Jefe, new { motivo = "Autorizado en la prueba" })).Estado);

        // Se cambia la orden sin tocar el importe (solo las observaciones): la huella es otra.
        var cambio = await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{id}", m.Comprador, new { observaciones = "Cambió tras autorizar", version = 1 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        var version = await VersionAsync(m, id);

        var vieja = await AccionAsync(m, id, "confirmar", new { version, autorizacionId = solicitud });
        Assert.Equal("core.autorizacion.no_valida", vieja.Codigo);
        Assert.Equal("borrador", (await e.ObtenerAsync($"/api/v1/com/ordenes/{id}", m.Comprador)).Propiedad("estado"));
    }

    private const System.Text.Json.JsonValueKind JsonValueKindNulo = System.Text.Json.JsonValueKind.Null;

    [Fact(Timeout = 240_000)]
    public async Task BR_COM_004_sin_el_permiso_o_sin_limite_toda_orden_pide_autorizacion_y_con_permiso_sin_tope_no()
    {
        var m = await MarcoAsync();
        using var e = m.E;

        // Sin com.compra.autorizar el límite es 0: hasta una orden de un peso pide autorización (DN-02: no se inventa un monto).
        var (pequena, _, _) = await OrdenAsync(m, 1m, 1m, m.SinAutorizar);
        var pide = await AccionAsync(m, pequena, "confirmar", new { version = 1 }, m.SinAutorizar);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal(0m, pide.Cuerpo.GetProperty("limiteUsuario").GetDecimal());
        Assert.Equal(1m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());

        // Con el permiso y sin tope (límite nulo) no pide, sea cual sea el importe.
        var sinTope = await UsuarioAsync(e, "sintope", [PermisosDeCompras.CompraRegistrar, PermisosDeCatalogo.CostoConsultar, PermisosDeCompras.CompraAutorizar], null);
        var (enorme, _, _) = await OrdenAsync(m, 100000m, 1000m, sinTope);
        var libre = await AccionAsync(m, enorme, "confirmar", new { version = 1 }, sinTope);
        Assert.Equal(HttpStatusCode.OK, libre.Estado);
        Assert.Equal("autorizada", libre.Propiedad("estado"));
    }

    [Fact(Timeout = 240_000)]
    public async Task RP_COM_02_una_orden_autorizada_que_cambia_vuelve_a_borrador_y_pierde_la_autorizacion_y_enviar_exige_autorizada()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (id, linea, _) = await OrdenAsync(m, 5m, 100m);
        Assert.Equal("com.orden.estado_no_valido", (await AccionAsync(m, id, "enviar", new { version = 1 })).Codigo);
        Assert.Equal("autorizada", (await AccionAsync(m, id, "confirmar", new { version = 1 })).Propiedad("estado"));
        Assert.Equal("com.orden.estado_no_valido", (await AccionAsync(m, id, "confirmar", new { version = 2 })).Codigo);

        // Cambiar una autorizada la regresa a borrador sin autorización; hay que confirmarla de nuevo.
        var cambio = await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{id}", m.Comprador, new { observaciones = "Cambió", version = 2 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        Assert.Equal("borrador", cambio.Propiedad("estado"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cambio.Cuerpo.GetProperty("autorizacion").ValueKind);
        Assert.Equal("Cambió", cambio.Propiedad("observaciones"));
        Assert.Equal("com.orden.estado_no_valido", (await AccionAsync(m, id, "enviar", new { version = 3 })).Codigo);

        // Cambiar las líneas recalcula el importe y, sobre el límite, la nueva confirmación pide autorización otra vez.
        var nuevas = await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{id}", m.Comprador, new { lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = m.C.Producto, cantidad = 20m, costoUnitario = 100m } }, version = 3 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, nuevas.Estado);
        Assert.Equal(2000m, nuevas.Cuerpo.GetProperty("importeTotal").GetDecimal());
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await AccionAsync(m, id, "confirmar", new { version = 4 })).Estado);
        _ = linea;

        // Versión vieja: 409; sin versión: 422; una vez enviada no se cambia (RP-COM-03).
        Assert.Equal("core.version_obsoleta", (await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{id}", m.Comprador, new { observaciones = "x", version = 1 }, Guid.NewGuid().ToString())).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{id}", m.Comprador, new { observaciones = "x" }, Guid.NewGuid().ToString())).Codigo);
        var enviada = await EnviadaAsync(m, 2m, 10m);
        var tras = await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{enviada.Orden}", m.Comprador, new { observaciones = "x", version = await VersionAsync(m, enviada.Orden) }, Guid.NewGuid().ToString());
        Assert.Equal("com.orden.estado_no_valido", tras.Codigo);
        Assert.Equal("enviada", tras.Propiedad("estado"));
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_008_enviar_crea_la_compra_en_la_misma_transaccion_sin_mover_inventario_y_la_recepcion_es_la_de_e1()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (id, _, _) = await OrdenAsync(m, 10m, 50m, almacen: m.C.Almacen);
        Assert.Equal("autorizada", (await AccionAsync(m, id, "confirmar", new { version = 1 })).Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("com_compra"));

        var enviada = await AccionAsync(m, id, "enviar", new { version = 2 });
        Assert.Equal(HttpStatusCode.OK, enviada.Estado);
        Assert.Equal("enviada", enviada.Propiedad("estado"));
        Assert.Equal("sinRecibir", enviada.Propiedad("estadoRecepcion"));
        var compra = enviada.Propiedad("compraId")!;
        Assert.False(string.IsNullOrEmpty(enviada.Propiedad("compraFolio")));
        Assert.Equal(1, await e.ContarAsync("com_compra", $"id = UUID_TO_BIN('{compra}') AND orden_id = UUID_TO_BIN('{id}') AND estado = 'registrada' AND documento_proveedor IS NULL AND importe_total = 500.00"));
        Assert.Equal(1, await e.ContarAsync("com_compra_linea", $"compra_id = UUID_TO_BIN('{compra}') AND cantidad = 10 AND costo_unitario = 50 AND importe = 500.00"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.enviada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.compra.registrada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'com_orden' AND accion = 'enviar' AND entidad_id = UUID_TO_BIN('{id}')"));

        // La orden no mueve inventario.
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));

        // Enviar otra vez: 422 con el estado y la compra que ya nació, sin una segunda compra.
        var repetido = await AccionAsync(m, id, "enviar", new { version = 3 });
        Assert.Equal("com.orden.estado_no_valido", repetido.Codigo);
        Assert.Equal(compra, repetido.Propiedad("compraId"));
        Assert.Equal(1, await e.ContarAsync("com_compra"));

        // La compra de una orden no se cambia, cancela ni cierra por la ruta de compras (RP-COM-03).
        var detalle = await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Comprador);
        Assert.Equal(id, detalle.Propiedad("ordenId"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, detalle.Cuerpo.GetProperty("documentoProveedor").ValueKind);
        var version = detalle.Cuerpo.GetProperty("version").GetInt32();
        Assert.Equal("com.compra.de_orden", (await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/compras/{compra}", m.Comprador, new { observaciones = "x", version }, Guid.NewGuid().ToString())).Codigo);
        Assert.Equal("com.compra.de_orden", (await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/compras/{compra}/cancelar", m.Comprador, new { motivo = "x", version }, Guid.NewGuid().ToString())).Codigo);
        Assert.Equal("com.compra.de_orden", (await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/compras/{compra}/cerrar", m.Comprador, new { motivo = "x", version }, Guid.NewGuid().ToString())).Codigo);

        // Recepción parcial con la ruta de E1: la orden muestra lo recibido y lo pendiente; la entrada la hace la recepción.
        var lineaDeCompra = detalle.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var recibe = await m.C.RecibirAsync(m.Comprador, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), lineaDeCompra, 4m));
        Assert.Equal(HttpStatusCode.Created, recibe.Estado);
        var parcial = await e.ObtenerAsync($"/api/v1/com/ordenes/{id}", m.Comprador);
        Assert.Equal("enviada", parcial.Propiedad("estado"));
        Assert.Equal("parcial", parcial.Propiedad("estadoRecepcion"));
        Assert.Equal(4m, parcial.Cuerpo.GetProperty("lineas")[0].GetProperty("recibida").GetDecimal());
        Assert.Equal(6m, parcial.Cuerpo.GetProperty("lineas")[0].GetProperty("pendiente").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));

        // Cerrar con motivo cierra también la compra (con su pendiente) y no se vuelve a recibir.
        Assert.Equal("core.datos_invalidos", (await AccionAsync(m, id, "cerrar", new { motivoId = m.MotivoCancelar, version = parcial.Cuerpo.GetProperty("version").GetInt32() })).Codigo);
        var cierra = await AccionAsync(m, id, "cerrar", new { motivoId = m.MotivoCerrar, version = parcial.Cuerpo.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, cierra.Estado);
        Assert.Equal("cerrada", cierra.Propiedad("estado"));
        Assert.Equal("Motivo de cierre", cierra.Propiedad("motivo"));
        Assert.Equal("cerrada", (await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Comprador)).Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.cerrada'"));
        Assert.Equal("com.compra.cerrada", (await m.C.RecibirAsync(m.Comprador, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), lineaDeCompra, 1m))).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_008_cerrar_solo_con_recepcion_parcial_y_una_recibida_completa_queda_enviada_con_estado_de_recepcion_recibida()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (orden, _, compra) = await EnviadaAsync(m, 4m, 10m, m.C.Almacen);
        var cierraSinRecibir = await AccionAsync(m, orden, "cerrar", new { motivoId = m.MotivoCerrar, version = await VersionAsync(m, orden) });
        Assert.Equal("com.orden.estado_no_valido", cierraSinRecibir.Codigo);
        var lineaDeCompra = (await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Comprador)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await m.C.RecibirAsync(m.Comprador, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), lineaDeCompra, 4m))).Estado);
        var completa = await e.ObtenerAsync($"/api/v1/com/ordenes/{orden}", m.Comprador);
        Assert.Equal("enviada", completa.Propiedad("estado"));
        Assert.Equal("recibida", completa.Propiedad("estadoRecepcion"));
        Assert.Equal("com.orden.estado_no_valido", (await AccionAsync(m, orden, "cerrar", new { motivoId = m.MotivoCerrar, version = completa.Cuerpo.GetProperty("version").GetInt32() })).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_008_cancelar_borrador_autorizada_y_enviada_sin_recepciones_cancela_tambien_la_compra_y_con_recepciones_no()
    {
        var m = await MarcoAsync();
        using var e = m.E;

        var (borrador, _, _) = await OrdenAsync(m, 1m, 10m);
        Assert.Equal("core.datos_invalidos", (await AccionAsync(m, borrador, "cancelar", new { version = 1 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await AccionAsync(m, borrador, "cancelar", new { motivoId = m.MotivoCerrar, version = 1 })).Codigo);
        Assert.Equal("core.version_obsoleta", (await AccionAsync(m, borrador, "cancelar", new { motivoId = m.MotivoCancelar, version = 9 })).Codigo);
        var c1 = await AccionAsync(m, borrador, "cancelar", new { motivoId = m.MotivoCancelar, version = 1 });
        Assert.Equal(HttpStatusCode.OK, c1.Estado);
        Assert.Equal("cancelada", c1.Propiedad("estado"));
        Assert.Equal("Motivo de cancelación", c1.Propiedad("motivo"));
        Assert.Equal("com.orden.estado_no_valido", (await AccionAsync(m, borrador, "cancelar", new { motivoId = m.MotivoCancelar, version = 2 })).Codigo);
        Assert.Equal("com.orden.estado_no_valido", (await AccionAsync(m, borrador, "confirmar", new { version = 2 })).Codigo);

        var (autorizada, _, _) = await OrdenAsync(m, 1m, 10m);
        _ = await AccionAsync(m, autorizada, "confirmar", new { version = 1 });
        Assert.Equal("cancelada", (await AccionAsync(m, autorizada, "cancelar", new { motivoId = m.MotivoCancelar, version = 2 })).Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("com_compra"));

        // Enviada sin recepciones: se cancela también la compra, sin dejar pendiente en la sugerencia.
        var (enviada, _, compra) = await EnviadaAsync(m, 3m, 10m);
        var c3 = await AccionAsync(m, enviada, "cancelar", new { motivoId = m.MotivoCancelar, version = await VersionAsync(m, enviada) });
        Assert.Equal(HttpStatusCode.OK, c3.Estado);
        Assert.Equal("cancelada", c3.Propiedad("estado"));
        Assert.Equal("cancelada", (await e.ObtenerAsync($"/api/v1/com/compras/{compra}", m.Comprador)).Propiedad("estado"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.cancelada'"));

        // Enviada con recepciones: no se cancela, ni la orden ni la compra.
        var (conRecepcion, _, compra2) = await EnviadaAsync(m, 3m, 10m, m.C.Almacen);
        var lineaDeCompra = (await e.ObtenerAsync($"/api/v1/com/compras/{compra2}", m.Comprador)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await m.C.RecibirAsync(m.Comprador, compra2, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), lineaDeCompra, 1m))).Estado);
        var no = await AccionAsync(m, conRecepcion, "cancelar", new { motivoId = m.MotivoCancelar, version = await VersionAsync(m, conRecepcion) });
        Assert.Equal("com.orden.con_recepciones", no.Codigo);
        Assert.Equal("enviada", (await e.ObtenerAsync($"/api/v1/com/ordenes/{conRecepcion}", m.Comprador)).Propiedad("estado"));
        Assert.Equal("parcial", (await e.ObtenerAsync($"/api/v1/com/compras/{compra2}", m.Comprador)).Propiedad("estado"));
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_008_validaciones_permisos_costos_y_aislamiento_por_sucursal()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var alta = (object cuerpo, string token) => e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/ordenes", token, cuerpo, Guid.NewGuid().ToString());

        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, m.C.Producto, 0m, 1m), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, m.C.Producto, 1m, -1m), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, m.C.Producto, 1m, 1.00001m), m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, Guid.NewGuid().ToString(), 1m, 1m), m.Comprador)).Codigo);
        Assert.Equal("com.orden.sin_lineas", (await alta(new { ordenId = Guid.CreateVersion7(), proveedorId = m.C.Proveedor, lineas = Array.Empty<object>() }, m.Comprador)).Codigo);
        Assert.Equal("core.datos_invalidos", (await alta(new { proveedorId = m.C.Proveedor, lineas = Array.Empty<object>() }, m.Comprador)).Codigo);
        Assert.Equal("com.almacen.no_valido", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, m.C.Producto, 1m, 1m, almacen: Guid.NewGuid().ToString()), m.Comprador)).Codigo);
        Assert.Equal(0, await e.ContarAsync("com_orden"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'com_orden'"));

        var cliente = await e.TerceroOkAsync(m.C.Admin, "Cliente Ficticio", "ABC010101XX4", ["cliente"]);
        Assert.Equal("com.proveedor.no_valido", (await alta(Cuerpo(Guid.CreateVersion7(), cliente, m.C.Producto, 1m, 1m), m.Comprador)).Codigo);

        // Las líneas citadas deben existir en la sucursal y ser del mismo concepto.
        Assert.Equal("com.orden.linea_no_valida", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, m.C.Producto, 1m, 1m, requisicionLinea: Guid.NewGuid()), m.Comprador)).Codigo);
        var linea = Guid.CreateVersion7();
        var requisicion = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/requisiciones", m.Solicita, new { requisicionId = Guid.CreateVersion7(), lineas = new[] { new { lineaId = linea, conceptoId = m.C.Producto, cantidad = 1m } } }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Created, requisicion.Estado);
        var otroConcepto = await e.ProductoAsync(m.C.Admin, await e.UnidadAsync(m.C.Admin, "OTR"), "COM-2");
        Assert.Equal("com.orden.linea_no_valida", (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, otroConcepto, 1m, 1m, requisicionLinea: linea), m.Comprador)).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, m.C.Producto, 1m, 1m, requisicionLinea: linea), m.Comprador)).Estado);

        // Permisos: sin com.compra.registrar 403; sin cat.costo.consultar no escribe ni confirma, y lee sin costos.
        var (id, _, _) = await OrdenAsync(m, 2m, 10.5m);
        Assert.Equal(HttpStatusCode.Forbidden, (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, m.C.Producto, 1m, 1m), m.Solicita)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await alta(Cuerpo(Guid.CreateVersion7(), m.C.Proveedor, m.C.Producto, 1m, 1m), m.SinCosto)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{id}", m.SinCosto, new { observaciones = "x", version = 1 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await AccionAsync(m, id, "confirmar", new { version = 1 }, m.SinCosto)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/com/ordenes", m.Solicita)).Estado);
        var sinCosto = await e.ObtenerAsync($"/api/v1/com/ordenes/{id}", m.SinCosto);
        Assert.Equal(HttpStatusCode.OK, sinCosto.Estado);
        foreach (var campo in new[] { "costoUnitario", "importe", "importeTotal" })
        {
            Assert.DoesNotContain($"\"{campo}\"", sinCosto.Texto, StringComparison.Ordinal);
        }

        Assert.Contains("\"importeTotal\":21", (await e.ObtenerAsync($"/api/v1/com/ordenes/{id}", m.Comprador)).Texto, StringComparison.Ordinal);

        // Otra sucursal: no existe para esta (404 y fuera de la lista); no se confirma, envía ni cancela.
        await e.EjecutarAsync($"UPDATE com_orden_linea SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE orden_id = UUID_TO_BIN('{id}')");
        await e.EjecutarAsync($"UPDATE com_orden SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/ordenes/{id}", m.Comprador)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await AccionAsync(m, id, "confirmar", new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await AccionAsync(m, id, "enviar", new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await AccionAsync(m, id, "cancelar", new { motivoId = m.MotivoCancelar, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{id}", m.Comprador, new { observaciones = "x", version = 1 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/ordenes?estado=borrador", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_008_alta_idempotente_con_bitacora_y_evento_y_409_con_otro_contenido()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var cuerpo = Cuerpo(id, m.C.Proveedor, m.C.Producto, 3m, 12.25m, linea);

        var r = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/ordenes", m.Comprador, cuerpo, "k-or-1");
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal($"/api/v1/com/ordenes/{id}", r.Original.Headers.Location!.ToString());
        Assert.Equal("borrador", r.Propiedad("estado"));
        Assert.Equal("MXN", r.Propiedad("moneda"));
        Assert.Equal("OR-00001", r.Propiedad("folio"));
        Assert.Equal(36.75m, r.Cuerpo.GetProperty("importeTotal").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_orden' AND accion = 'registrar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.registrada'"));

        Assert.Equal(r.Texto, (await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/ordenes", m.Comprador, cuerpo, "k-or-1")).Texto);
        Assert.Equal(id.ToString(), (await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/ordenes", m.Comprador, cuerpo, "k-or-2")).Propiedad("id"));
        var cinco = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/ordenes", m.Comprador, cuerpo, "k-or-3-" + i)));
        Assert.All(cinco, x => Assert.Equal(id.ToString(), x.Propiedad("id")));
        Assert.Equal(1, await e.ContarAsync("com_orden"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.registrada'"));

        var distinto = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/com/ordenes", m.Comprador, Cuerpo(id, m.C.Proveedor, m.C.Producto, 3m, 13m, linea), "k-or-4");
        Assert.Equal(HttpStatusCode.Conflict, distinto.Estado);
        Assert.Equal("com.orden.ya_registrada", distinto.Codigo);
        Assert.Equal(id.ToString(), distinto.Propiedad("id"));

        // Cambiar: bitácora con anterior y nuevo, versión y evento.
        var cambio = await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/com/ordenes/{id}", m.Comprador, new { observaciones = "Entregar por la tarde", fechaEntregaEsperada = (string?)null, version = 1 }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        Assert.Equal(2, cambio.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cambio.Cuerpo.GetProperty("fechaEntregaEsperada").ValueKind);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'com_orden' AND accion = 'actualizar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.actualizada'"));
        Assert.Equal(36.75m, cambio.Cuerpo.GetProperty("importeTotal").GetDecimal());

        // Lista con filtros.
        Assert.Equal(1, (await e.ObtenerAsync($"/api/v1/com/ordenes?proveedorId={m.C.Proveedor}&estado=borrador&folio=OR-00001", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/ordenes?estado=enviada", m.Comprador)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync("/api/v1/com/ordenes?estado=otro", m.Comprador)).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_009_enviar_la_orden_hace_que_la_sugerencia_de_compra_cuente_lo_pendiente_y_antes_de_enviar_no()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        Assert.True((await e.EntradaAsync(m.C.Admin, m.C.Producto, m.C.Almacen, 3m, 10m)).EsCorrecto);
        var umbrales = await e.ReemplazarAsync("/api/v1/inv/productos-almacen", m.C.Admin, new { conceptoId = m.C.Producto, almacenId = m.C.Almacen, maximo = 20m, puntoReorden = 15m });
        Assert.True(umbrales.Estado == HttpStatusCode.OK, umbrales.Texto);

        var (id, _, _) = await OrdenAsync(m, 10m, 50m, almacen: m.C.Almacen);
        Assert.Equal("autorizada", (await AccionAsync(m, id, "confirmar", new { version = 1 })).Propiedad("estado"));
        var antes = (await e.ObtenerAsync("/api/v1/com/sugerencia-compra", m.C.Admin)).Cuerpo.GetProperty("datos")[0];
        Assert.Equal(0m, antes.GetProperty("pendienteDeRecibir").GetDecimal());
        Assert.Equal(17m, antes.GetProperty("cantidadAComprar").GetDecimal());

        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(m, id, "enviar", new { version = 2 })).Estado);
        var despues = (await e.ObtenerAsync("/api/v1/com/sugerencia-compra", m.C.Admin)).Cuerpo.GetProperty("datos")[0];
        Assert.Equal(10m, despues.GetProperty("pendienteDeRecibir").GetDecimal());
        Assert.Equal(7m, despues.GetProperty("cantidadAComprar").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_008_dos_envios_y_dos_confirmaciones_a_la_vez_se_serializan_en_la_fila_de_la_orden_y_solo_uno_gana()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var (id, _, _) = await OrdenAsync(m, 2m, 10m);

        // Dos confirmaciones con la fila retenida: las dos esperan; al soltarla gana una y la otra ve la orden ya autorizada.
        var confirmaciones = await RetenerLaOrdenAsync(e, id, () => Task.WhenAll(AccionAsync(m, id, "confirmar", new { version = 1 }), AccionAsync(m, id, "confirmar", new { version = 1 })));
        Assert.Single(confirmaciones, r => r.Estado == HttpStatusCode.OK);
        Assert.Single(confirmaciones, r => r.Estado != HttpStatusCode.OK);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.autorizada'"));

        // Dos envíos con la misma versión: una compra y un solo evento; el segundo recibe la versión obsoleta o el estado ya enviado con la compra.
        var envios = await RetenerLaOrdenAsync(e, id, () => Task.WhenAll(AccionAsync(m, id, "enviar", new { version = 2 }), AccionAsync(m, id, "enviar", new { version = 2 })));
        Assert.Single(envios, r => r.Estado == HttpStatusCode.OK);
        Assert.Single(envios, r => r.Estado != HttpStatusCode.OK);
        Assert.Equal(1, await e.ContarAsync("com_compra"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.orden.enviada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.compra.registrada'"));
    }

    /// <summary>Retiene el bloqueo de la fila de la orden con otra conexión mientras corre <paramref name="durante"/>: las peticiones que lance se traslapan de verdad (barrera, sin esperas por tiempo).</summary>
    private static async Task<T> RetenerLaOrdenAsync<T>(EscenarioDeSesion e, string orden, Func<Task<T>> durante)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var tx = await conexion.BeginTransactionAsync();
        await using (var cmd = new MySqlCommand($"SELECT id FROM com_orden WHERE id = UUID_TO_BIN('{orden}') FOR UPDATE", conexion, tx))
        {
            _ = await cmd.ExecuteScalarAsync();
        }

        var tarea = durante();
        // Las dos peticiones quedan esperando el bloqueo: se confirma en la base antes de soltarlo.
        var espera = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < espera && await EsperandoAsync(e) < 2)
        {
            await Task.Delay(50);
        }

        await tx.CommitAsync();
        return await tarea;
    }

    private static async Task<long> EsperandoAsync(EscenarioDeSesion e) =>
        await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM information_schema.processlist WHERE db = DATABASE() AND id <> CONNECTION_ID() AND command = 'Query' AND info LIKE '%FROM com_orden o%FOR UPDATE%'");
}

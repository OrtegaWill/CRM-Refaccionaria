using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-498 (OC-09; SPEC-TAL-002 §6.1 puntos 3, 4 y 8): borrador del presupuesto, líneas recalculadas con VEN y hallazgos, por HTTP. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed class PresupuestoBorradorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Orden);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.importe.consultar", "tal.diagnostico.registrar", "ven.descuento.manual",
    ];

    private static string Presupuestos(string orden) => $"{EscenarioTaller.Ruta}/{orden}/presupuestos";

    private static string Lineas(string orden) => $"{EscenarioTaller.Ruta}/{orden}/lineas";

    private static string Hallazgos(string orden) => $"{EscenarioTaller.Ruta}/{orden}/hallazgos";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe, new Dictionary<string, decimal> { ["ven.descuento.manual"] = 0m });
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        return new Marco(e, t, m, jefe, orden);
    }

    private static async Task<int> VersionAsync(Marco x, string? orden = null)
    {
        var r = await x.E.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden ?? x.Orden}", x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static async Task<RespuestaHttp> CrearAsync(Marco x, bool complementario = false, string? id = null, int? version = null, string? clave = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, Presupuestos(x.Orden), x.Jefe, new { presupuestoId = id ?? EscenarioTaller.NuevoId(), esComplementario = complementario, version = version ?? await VersionAsync(x) },
            clave ?? EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> LineaAsync(Marco x, Dictionary<string, object?> cuerpo, string? token = null, string? lineaId = null)
    {
        cuerpo["version"] ??= await VersionAsync(x);
        return lineaId is null
            ? await x.E.ConClaveAsync(HttpMethod.Post, Lineas(x.Orden), token ?? x.Jefe, cuerpo, EscenarioTaller.NuevoId())
            : await x.E.ConClaveAsync(HttpMethod.Put, $"{Lineas(x.Orden)}/{lineaId}", token ?? x.Jefe, cuerpo, EscenarioTaller.NuevoId());
    }

    private static Dictionary<string, object?> Linea(string tipo, string? concepto, decimal cantidad, decimal? convenido = null, decimal? descuento = null, string? descripcion = null) => new()
    {
        ["lineaId"] = EscenarioTaller.NuevoId(),
        ["tipo"] = tipo,
        ["conceptoId"] = concepto,
        ["cantidad"] = cantidad,
        ["precioConvenido"] = convenido,
        ["descuentoManual"] = descuento,
        ["descripcion"] = descripcion,
        ["version"] = null,
    };

    private static decimal Dec(RespuestaHttp r, string campo) => r.Cuerpo.GetProperty(campo).GetDecimal();

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_004_AC_TAL_16_el_borrador_se_recalcula_con_VEN_y_sus_totales_son_los_de_una_venta()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var producto = await e.ProductoAsync(x.T, "TAL-REF", 116m, existencia: 5m);
        var servicio = await e.ProductoAsync(x.T, "TAL-MO", 500m, tipo: "servicio");
        var condiciones = await e.ReemplazarAsync($"/api/v1/ter/terceros/{x.M.Cliente}/condiciones", x.T.Admin, new { cliente = new { descuentoPorcentaje = 5m, version = 0 }, motivo = "Acuerdo de prueba" });
        Assert.True(condiciones.Estado == HttpStatusCode.OK, condiciones.Texto);

        var creado = await CrearAsync(x);
        Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
        Assert.Equal("borrador", creado.Propiedad("estado"));
        Assert.Equal(1, creado.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(0, creado.Cuerpo.GetProperty("lineas").GetArrayLength());

        var refaccion = Linea("refaccion", producto, 2m, descuento: 10m);
        var r1 = await LineaAsync(x, refaccion);
        Assert.True(r1.Estado == HttpStatusCode.Created, r1.Texto);
        var l1 = r1.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal("manual", l1.GetProperty("descuento").GetProperty("tipo").GetString()); // un descuento, el mayor (10 > 5), nunca la suma
        Assert.Equal(5m, l1.GetProperty("existencia").GetProperty("disponible").GetDecimal());
        Assert.Equal("propuesta", l1.GetProperty("estado").GetString());

        var mo1 = await LineaAsync(x, Linea("manoObra", servicio, 1m));
        var mo2 = await LineaAsync(x, Linea("manoObra", servicio, 1m));
        var convenida = await LineaAsync(x, Linea("manoObra", servicio, 1m, convenido: 450m, descripcion: "Ajuste de frenos con pieza del cliente"));
        Assert.True(convenida.Estado == HttpStatusCode.Created, convenida.Texto);
        Assert.Equal(4, convenida.Cuerpo.GetProperty("lineas").GetArrayLength()); // el mismo servicio dos veces son dos líneas (AC-TAL-16)
        Assert.Equal(450m, convenida.Cuerpo.GetProperty("lineas")[3].GetProperty("precioAplicado").GetDecimal());
        Assert.Equal("ninguno", convenida.Cuerpo.GetProperty("lineas")[3].GetProperty("descuento").GetProperty("tipo").GetString());

        // Los totales son los de una venta de las mismas líneas y el mismo cliente, al centavo.
        var venta = await e.EnProcesoAsync(x.T.Admin, s => s.GetRequiredService<ICalculoPrecios>().CalcularAsync(
            new CalcularPreciosPeticion(Guid.Parse(x.M.Cliente), null,
            [
                new LineaACalcular(null, Guid.Parse(producto), 2m, null, null, 10m, null), new LineaACalcular(null, Guid.Parse(servicio), 1m, null, null, null, null),
                new LineaACalcular(null, Guid.Parse(servicio), 1m, null, null, null, null), new LineaACalcular(null, Guid.Parse(servicio), 1m, null, 450m, null, null),
            ], false), CancellationToken.None));
        Assert.True(venta.EsCorrecto, venta.Error?.Mensaje);
        Assert.Equal(venta.Valor.Totales.Total, Dec(convenida, "total"));
        Assert.Equal(venta.Valor.Totales.Subtotal, Dec(convenida, "subtotal"));
        Assert.Equal(venta.Valor.Totales.Impuestos, Dec(convenida, "impuestos"));
        Assert.Equal(venta.Valor.Totales.DescuentoTotal, Dec(convenida, "descuentoTotal"));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", $"total = {venta.Valor.Totales.Total.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));

        // La existencia informa y no reserva (BR-INV-010); el borrador no publica evento (T5).
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'tal.%' AND tipo <> 'tal.orden.abierta'"));

        // Cambiar la cantidad recalcula; con la versión vieja, 409.
        var lineaRefaccion = (string)refaccion["lineaId"]!;
        var vieja = await e.ConClaveAsync(HttpMethod.Put, $"{Lineas(x.Orden)}/{lineaRefaccion}", x.Jefe, new Dictionary<string, object?>(refaccion) { ["version"] = 2 }, EscenarioTaller.NuevoId());
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        var tres = await LineaAsync(x, new Dictionary<string, object?>(refaccion) { ["cantidad"] = 3m, ["version"] = null }, lineaId: lineaRefaccion);
        Assert.True(tres.Estado == HttpStatusCode.OK, tres.Texto);
        Assert.True(Dec(tres, "total") > Dec(convenida, "total"));

        // Retirar una línea duplicada: queda cancelada con su motivo, sale del total y la misma clave repite la misma respuesta.
        var retirar = $"{Lineas(x.Orden)}/{mo2.Cuerpo.GetProperty("lineas")[2].GetProperty("id").GetString()}?version={await VersionAsync(x)}";
        var clave = EscenarioTaller.NuevoId();
        var retirada = await e.ConClaveAsync(HttpMethod.Delete, retirar, x.Jefe, null, clave);
        Assert.True(retirada.Estado == HttpStatusCode.OK, retirada.Texto);
        Assert.Equal(3, retirada.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.True(Dec(retirada, "total") < Dec(tres, "total"));
        var repetida = await e.ConClaveAsync(HttpMethod.Delete, retirar, x.Jefe, null, clave);
        Assert.Equal(retirada.Texto, repetida.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "estado = 'cancelada' AND motivo_cancelacion = 'Retirada del presupuesto'"));
        Assert.Equal(4, await e.ContarAsync("tal_orden_evento", "accion = 'linea_agregada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'linea_retirada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "precio_convenido = 450 AND precio_aplicado = 450"));
        Assert.Equal(HttpStatusCode.Created, mo1.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_borrador_y_lineas_rechazan_lo_que_no_corresponde_y_los_errores_de_VEN_no_guardan_nada()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var producto = await e.ProductoAsync(x.T, "TAL-REF2", 87.43m, existencia: 1m);
        var servicio = await e.ProductoAsync(x.T, "TAL-MO2", 300m, tipo: "servicio");
        var alta = await e.PublicarAsync("/api/v1/cat/conceptos", x.T.Admin, new { tipo = "servicio", codigo = "TAL-LIBRE", nombre = "Mano de obra libre ficticia", unidadMedidaId = x.T.Unidad, impuestoIds = new[] { x.T.Iva } });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var sinPrecio = alta.Propiedad("id")!;

        var sinBorrador = await LineaAsync(x, Linea("refaccion", producto, 1m));
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.sin_borrador"), (sinBorrador.Estado, sinBorrador.Codigo));
        var complementario = await CrearAsync(x, complementario: true);
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.estado_no_valido"), (complementario.Estado, complementario.Codigo));

        // Dos creaciones a la vez con la misma versión de la orden: una gana; la otra, 409.
        var version = await VersionAsync(x);
        var id = EscenarioTaller.NuevoId();
        var dos = await Task.WhenAll(CrearAsync(x, id: id, version: version), CrearAsync(x, version: version));
        Assert.Single(dos, r => r.Estado == HttpStatusCode.Created);
        Assert.Single(dos, r => r.Estado == HttpStatusCode.Conflict);
        var otra = await CrearAsync(x);
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.borrador_abierto"), (otra.Estado, otra.Codigo));
        Assert.Equal(1, otra.Cuerpo.GetProperty("version").GetInt32());
        var mismoId = await CrearAsync(x, id: dos.Single(r => r.Estado == HttpStatusCode.Created).Propiedad("id"));
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.ya_registrado"), (mismoId.Estado, mismoId.Codigo));

        var convenidoEnRefaccion = await LineaAsync(x, Linea("refaccion", producto, 1m, convenido: 70m));
        Assert.Equal(("tal.linea.precio_no_admitido", (HttpStatusCode)422), (convenidoEnRefaccion.Codigo, convenidoEnRefaccion.Estado));
        var tipoEquivocado = await LineaAsync(x, Linea("refaccion", servicio, 1m));
        Assert.Equal("core.datos_invalidos", tipoEquivocado.Codigo);
        var libreSinParametro = await LineaAsync(x, Linea("manoObra", null, 1m, convenido: 357.89m, descripcion: "Soldar soporte"));
        Assert.Equal("tal.linea.mano_obra_libre_no_configurada", libreSinParametro.Codigo);
        var tecnicoAjeno = await LineaAsync(x, new Dictionary<string, object?>(Linea("manoObra", servicio, 1m)) { ["tecnicoId"] = EscenarioTaller.NuevoId() });
        Assert.Equal("core.datos_invalidos", tecnicoAjeno.Codigo);

        // El error de VEN sube tal cual y no deja la línea.
        var deVen = await LineaAsync(x, Linea("manoObra", sinPrecio, 1m));
        Assert.Equal("ven.precio.sin_precio", deVen.Codigo);
        Assert.Equal(0, await e.ContarAsync("tal_orden_linea"));

        await e.ParametroAsync(x.T.Admin, "tal.concepto_mano_obra_libre", "empresa", sinPrecio);
        var libre = await LineaAsync(x, Linea("manoObra", null, 1m, convenido: 357.89m, descripcion: "Soldar soporte"));
        Assert.True(libre.Estado == HttpStatusCode.Created, libre.Texto);
        var l = libre.Cuerpo.GetProperty("lineas")[0];
        Assert.True(l.GetProperty("libre").GetBoolean());
        Assert.Equal("manoObra", l.GetProperty("tipo").GetString());
        Assert.Equal("Soldar soporte", l.GetProperty("descripcion").GetString());

        // Sin permiso, 403; orden de nadie, 404; sin tal.importe.consultar, ningún importe viaja.
        var lector = await LineaAsync(x, Linea("refaccion", producto, 1m), token: x.M.Lector);
        Assert.Equal(HttpStatusCode.Forbidden, lector.Estado);
        var nadie = await e.ConClaveAsync(HttpMethod.Post, Lineas(EscenarioTaller.NuevoId()), x.Jefe, new Dictionary<string, object?>(Linea("refaccion", producto, 1m)) { ["version"] = 1 }, EscenarioTaller.NuevoId());
        Assert.Equal(HttpStatusCode.NotFound, nadie.Estado);
        var sinImportes = await e.UsuarioConLimitesAsync("asesor-sin-importes", [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar"]);
        var oculto = await LineaAsync(x, Linea("refaccion", producto, 1m), token: sinImportes);
        Assert.True(oculto.Estado == HttpStatusCode.Created, oculto.Texto);
        foreach (var campo in new[] { "precioLista", "precioConvenido", "precioAplicado", "descuento", "descuentoTotal", "impuestos", "importe", "subtotal", "total" })
        {
            Assert.DoesNotContain($"\"{campo}\"", oculto.Texto, StringComparison.Ordinal);
        }

        // Ni el valor bajo otro nombre: el precio de lista y el convenido de las líneas del borrador (L42).
        Assert.DoesNotContain("87.43", oculto.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("357.89", oculto.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_editar_sin_ver_importes_conserva_descuento_y_convenido_y_con_permiso_omitir_borra()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var producto = await e.ProductoAsync(x.T, "TAL-CONS-R", 812.37m, existencia: 9m);
        var servicio = await e.ProductoAsync(x.T, "TAL-CONS-A", 500m, tipo: "servicio");
        var otroServicio = await e.ProductoAsync(x.T, "TAL-CONS-B", 318.47m, tipo: "servicio");
        var libreGenerico = await e.PublicarAsync("/api/v1/cat/conceptos", x.T.Admin, new { tipo = "servicio", codigo = "TAL-CONS-L", nombre = "Mano de obra libre ficticia", unidadMedidaId = x.T.Unidad, impuestoIds = new[] { x.T.Iva } });
        Assert.True(libreGenerico.Estado == HttpStatusCode.Created, libreGenerico.Texto);
        await e.ParametroAsync(x.T.Admin, "tal.concepto_mano_obra_libre", "empresa", libreGenerico.Propiedad("id")!);
        var sinImportes = await e.UsuarioConLimitesAsync(
            "asesor-sin-importes", [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "ven.descuento.manual"], new Dictionary<string, decimal> { ["ven.descuento.manual"] = 0m });
        Assert.True((await CrearAsync(x)).Estado == HttpStatusCode.Created);

        var refaccion = Linea("refaccion", producto, 1m, descuento: 7.25m);
        var conConvenido = Linea("manoObra", servicio, 1m, convenido: 2417.63m);
        var libre = Linea("manoObra", null, 1m, convenido: 357.89m, descripcion: "Soldar soporte");
        foreach (var l in new[] { refaccion, conConvenido, libre })
        {
            var alta = await LineaAsync(x, new Dictionary<string, object?>(l));
            Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        }

        // Quien no ve importes cambia la cantidad sin reenviarlos: se conservan (literales), también en la mano de obra libre.
        async Task EditarSinImportesAsync(Dictionary<string, object?> original, string? concepto, string token)
        {
            var cuerpo = Linea((string)original["tipo"]!, concepto, 3m, descripcion: (string?)original["descripcion"]);
            cuerpo.Remove("precioConvenido");
            cuerpo.Remove("descuentoManual");
            var r = await LineaAsync(x, cuerpo, token, (string)original["lineaId"]!);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        }

        await EditarSinImportesAsync(refaccion, producto, sinImportes);
        await EditarSinImportesAsync(conConvenido, servicio, sinImportes);
        await EditarSinImportesAsync(libre, null, sinImportes);
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "cantidad_presupuestada = 3 AND descuento_manual = 7.25"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "cantidad_presupuestada = 3 AND precio_convenido = 2417.63 AND precio_aplicado = 2417.63"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "cantidad_presupuestada = 3 AND precio_convenido = 357.89 AND libre = 1"));

        // Si cambia el concepto, el convenido del anterior no pasa al nuevo.
        await EditarSinImportesAsync(conConvenido, otroServicio, sinImportes);
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"concepto_id = UUID_TO_BIN('{otroServicio}') AND precio_convenido IS NULL AND precio_aplicado = 318.47"));

        // Con el permiso, omitir borra.
        await EditarSinImportesAsync(refaccion, producto, x.Jefe);
        await EditarSinImportesAsync(conConvenido, otroServicio, x.Jefe);
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"concepto_id = UUID_TO_BIN('{producto}') AND descuento_manual IS NULL"));
        var convenida = Linea("manoObra", servicio, 1m, convenido: 450.75m);
        Assert.True((await LineaAsync(x, new Dictionary<string, object?>(convenida))).Estado == HttpStatusCode.Created);
        await EditarSinImportesAsync(convenida, servicio, x.Jefe);
        Assert.Equal(0, await e.ContarAsync("tal_orden_linea", "precio_convenido = 450.75"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_hallazgos_del_mecanico_asignado_sin_importes_descartar_y_atender_desde_otra_orden()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (mecanicoUsuario, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar", "tal.diagnostico.registrar"]);
        var mecanico = await e.TokenDeAsync("mecanico");
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", x.M.Asesor, new { usuarioId = mecanicoUsuario.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);

        object Hallazgo(string? id = null, string clase = "necesario", int? version = null) =>
            new { hallazgoId = id ?? EscenarioTaller.NuevoId(), descripcion = "Balata delantera al 10 %", gravedad = "alta", clase, version };

        var enRecibida = await e.ConClaveAsync(HttpMethod.Post, Hallazgos(x.Orden), x.Jefe, Hallazgo(), EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "tal.orden.estado_no_admitido"), (enRecibida.Estado, enRecibida.Codigo));

        var motivo = await e.PublicarAsync($"{EscenarioTaller.Ruta}/{x.Orden}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        var asignada = await e.PublicarAsync(
            $"{EscenarioTaller.Ruta}/{x.Orden}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "diagnostico", tecnicoId = tecnico.Propiedad("id"), version = await VersionAsync(x) });
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);

        // El mecánico asignado registra; la misma clave repite la respuesta; el mismo identificador con otra clave, 409.
        var id = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var creado = await e.ConClaveAsync(HttpMethod.Post, Hallazgos(x.Orden), mecanico, Hallazgo(id), clave);
        Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
        Assert.Equal(1, creado.Cuerpo.GetProperty("hallazgo").GetProperty("numero").GetInt32());
        Assert.DoesNotContain("importe", creado.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(creado.Texto, (await e.ConClaveAsync(HttpMethod.Post, Hallazgos(x.Orden), mecanico, Hallazgo(id), clave)).Texto);
        var repetido = await e.ConClaveAsync(HttpMethod.Post, Hallazgos(x.Orden), mecanico, Hallazgo(id), EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "tal.hallazgo.ya_registrado"), (repetido.Estado, repetido.Codigo));

        // Otra orden, sin asignación del mecánico: no existe para él.
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var otra = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        var ajena = await e.ConClaveAsync(HttpMethod.Post, Hallazgos(otra), mecanico, Hallazgo(), EscenarioTaller.NuevoId());
        Assert.Equal(HttpStatusCode.NotFound, ajena.Estado);

        // Editar exige la versión vigente; descartar pide motivo; uno descartado ya no se edita.
        var ruta = $"{Hallazgos(x.Orden)}/{id}";
        var vieja = await e.ConClaveAsync(HttpMethod.Put, ruta, mecanico, Hallazgo(id, "recomendacion", 1), EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));
        var editado = await e.ConClaveAsync(HttpMethod.Put, ruta, mecanico, Hallazgo(id, "recomendacion", await VersionAsync(x)), EscenarioTaller.NuevoId());
        Assert.True(editado.Estado == HttpStatusCode.OK, editado.Texto);
        Assert.Equal("recomendacion", editado.Cuerpo.GetProperty("hallazgo").GetProperty("clase").GetString());
        var sinMotivo = await e.ConClaveAsync(HttpMethod.Post, $"{ruta}/descartar", mecanico, new { motivo = " " }, EscenarioTaller.NuevoId());
        Assert.Equal("core.datos_invalidos", sinMotivo.Codigo);

        // Una línea cita el hallazgo de su orden; el de otra orden no vale.
        Assert.True((await CrearAsync(x)).Estado == HttpStatusCode.Created);
        var servicio = await e.ProductoAsync(x.T, "TAL-MO3", 200m, tipo: "servicio");
        var citada = await LineaAsync(x, new Dictionary<string, object?>(Linea("manoObra", servicio, 1m)) { ["hallazgoId"] = id });
        Assert.True(citada.Estado == HttpStatusCode.Created, citada.Texto);
        Assert.Equal(id, citada.Cuerpo.GetProperty("lineas")[0].GetProperty("hallazgoId").GetString());

        var descartado = await e.ConClaveAsync(HttpMethod.Post, $"{ruta}/descartar", mecanico, new { motivo = "Era ruido de la llanta" }, EscenarioTaller.NuevoId());
        Assert.True(descartado.Estado == HttpStatusCode.OK, descartado.Texto);
        Assert.Equal("descartado", descartado.Cuerpo.GetProperty("hallazgo").GetProperty("estado").GetString());
        var cerrado = await e.ConClaveAsync(HttpMethod.Put, ruta, mecanico, Hallazgo(id, version: await VersionAsync(x)), EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "tal.hallazgo.no_abierto"), (cerrado.Estado, cerrado.Codigo));

        // Una recomendación de esta orden se atiende desde otra orden abierta de la misma unidad, una sola vez.
        var recomendacion = EscenarioTaller.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await e.ConClaveAsync(HttpMethod.Post, Hallazgos(x.Orden), mecanico, Hallazgo(recomendacion, "recomendacion"), EscenarioTaller.NuevoId())).Estado);
        var segunda = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, x.M.Unidad, confirmar: true))).Propiedad("id")!;
        var atender = $"/api/v1/tal/hallazgos/{recomendacion}/atender";
        var mismaOrden = await e.ConClaveAsync(HttpMethod.Post, atender, x.Jefe, new { ordenId = x.Orden }, EscenarioTaller.NuevoId());
        Assert.Equal("core.datos_invalidos", mismaOrden.Codigo);
        var otraUnidad = await e.ConClaveAsync(HttpMethod.Post, atender, x.Jefe, new { ordenId = otra }, EscenarioTaller.NuevoId());
        Assert.Equal("core.datos_invalidos", otraUnidad.Codigo);
        var atendida = await e.ConClaveAsync(HttpMethod.Post, atender, x.Jefe, new { ordenId = segunda }, EscenarioTaller.NuevoId());
        Assert.True(atendida.Estado == HttpStatusCode.OK, atendida.Texto);
        Assert.Equal("atendido", atendida.Cuerpo.GetProperty("hallazgo").GetProperty("estado").GetString());
        Assert.Equal(segunda, atendida.Cuerpo.GetProperty("hallazgo").GetProperty("atendidoOrdenId").GetString());
        var otraVez = await e.ConClaveAsync(HttpMethod.Post, atender, x.Jefe, new { ordenId = segunda }, EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "tal.hallazgo.no_abierto"), (otraVez.Estado, otraVez.Codigo));

        var lista = await e.ObtenerAsync(Hallazgos(x.Orden), mecanico);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        Assert.Equal(2, lista.Cuerpo.GetProperty("elementos").GetArrayLength());
        Assert.Equal(5, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.hallazgo.guardado'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", $"orden_id = UUID_TO_BIN('{segunda}') AND accion = 'recomendacion_atendida'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_TAL_55_una_recomendacion_abierta_no_entra_al_presupuesto_obligatorio_ni_suma_su_importe_y_queda_en_el_expediente()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var (mecanicoUsuario, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar", "tal.diagnostico.registrar"]);
        var mecanico = await e.TokenDeAsync("mecanico");
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", x.M.Asesor, new { usuarioId = mecanicoUsuario.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        var motivo = await e.PublicarAsync($"{EscenarioTaller.Ruta}/{x.Orden}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        var asignada = await e.PublicarAsync(
            $"{EscenarioTaller.Ruta}/{x.Orden}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "diagnostico", tecnicoId = tecnico.Propiedad("id"), version = await VersionAsync(x) });
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);

        // Un hallazgo necesario, una recomendación abierta y otra ya descartada, todos de la misma orden.
        async Task<string> HallazgoAsync(string clase, string descripcion)
        {
            var id = EscenarioTaller.NuevoId();
            var r = await e.ConClaveAsync(
                HttpMethod.Post, Hallazgos(x.Orden), mecanico, new { hallazgoId = id, descripcion, gravedad = "media", clase, version = (int?)null }, EscenarioTaller.NuevoId());
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            return id;
        }

        var necesario = await HallazgoAsync("necesario", "Balata delantera al 10 %");
        var recomendacion = await HallazgoAsync("recomendacion", "Cambiar líquido de frenos en el próximo servicio");
        var descartada = await HallazgoAsync("recomendacion", "Ruido leve de suspensión");
        var descarte = await e.ConClaveAsync(HttpMethod.Post, $"{Hallazgos(x.Orden)}/{descartada}/descartar", mecanico, new { motivo = "Era ruido de la llanta" }, EscenarioTaller.NuevoId());
        Assert.True(descarte.Estado == HttpStatusCode.OK, descarte.Texto);

        // El borrador nace sin líneas y sin importe: las recomendaciones no se vuelven líneas.
        var servicio = await e.ProductoAsync(x.T, "TAL-REC-MO", 500m, tipo: "servicio");
        var creado = await CrearAsync(x);
        Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
        Assert.Equal(0, creado.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal(0m, Dec(creado, "total"));
        Assert.Equal(0, await e.ContarAsync("tal_orden_linea"));

        // Solo lo que el asesor agrega citando lo necesario cuenta: una línea, su importe y nada más (IVA ficticio incluido).
        var cita = new Dictionary<string, object?>(Linea("manoObra", servicio, 1m)) { ["hallazgoId"] = necesario };
        var agregada = await LineaAsync(x, cita);
        Assert.True(agregada.Estado == HttpStatusCode.Created, agregada.Texto);
        Assert.Equal(1, agregada.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal(necesario, agregada.Cuerpo.GetProperty("lineas")[0].GetProperty("hallazgoId").GetString());
        var venta = await e.EnProcesoAsync(x.T.Admin, s => s.GetRequiredService<ICalculoPrecios>().CalcularAsync(
            new CalcularPreciosPeticion(Guid.Parse(x.M.Cliente), null, [new LineaACalcular(null, Guid.Parse(servicio), 1m, null, null, null, null)], false), CancellationToken.None));
        Assert.True(venta.EsCorrecto, venta.Error?.Mensaje);
        Assert.Equal(venta.Valor.Totales.Total, Dec(agregada, "total"));
        Assert.Equal(venta.Valor.Totales.Subtotal, Dec(agregada, "subtotal"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea"));
        Assert.Equal(0, await e.ContarAsync("tal_orden_linea", $"hallazgo_id IN (UUID_TO_BIN('{recomendacion}'), UUID_TO_BIN('{descartada}'))"));

        // La recomendación sigue abierta y viva en el expediente de la unidad; la descartada no aparece.
        var lista = await e.ObtenerAsync(Hallazgos(x.Orden), mecanico);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo", $"id = UUID_TO_BIN('{recomendacion}') AND clase = 'recomendacion' AND estado = 'abierto'"));
        var expediente = await e.ObtenerAsync($"/api/v1/tal/unidades/{x.M.Unidad}/expediente", x.M.Lector);
        Assert.True(expediente.Estado == HttpStatusCode.OK, expediente.Texto);
        var pendientes = expediente.Cuerpo.GetProperty("recomendaciones").EnumerateArray().Select(r => r.GetProperty("hallazgoId").GetString()).ToList();
        Assert.Equal([recomendacion], pendientes);
    }
}

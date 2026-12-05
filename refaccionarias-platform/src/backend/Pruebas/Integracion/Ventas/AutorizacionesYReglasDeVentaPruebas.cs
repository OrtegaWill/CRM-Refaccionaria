using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-040 criterios 2 y 3 por HTTP: un solo descuento, el mayor; una autorización por tipo de excepción ligada a la huella de sus líneas (DEC-137 punto 1); faltantes (BR-VEN-003,
/// BR-INV-006); validaciones previas (los 422 van antes que los 428) y reglas de descuento (SPEC-VEN-001 §6.1). Datos ficticios.
/// </summary>
public sealed class AutorizacionesYReglasDeVentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 240_000)]
    public async Task DEC_137_una_autorizacion_por_tipo_de_excepcion_para_todas_sus_lineas_y_las_ya_aprobadas_se_usan_solas()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var a = await e.ProductoAsync(t, "AUT-A", 100m, existencia: 50m);
        var b = await e.ProductoAsync(t, "AUT-B", 200m, existencia: 50m);
        var c = await e.ProductoAsync(t, "AUT-C", 100m, existencia: 50m);

        // Quien vende puede dar hasta 5 % a mano; su límite para cambiar precios no está definido (vale 0, DEC-131 punto 2).
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", EscenarioVentas.PermisosDeVender, new Dictionary<string, decimal> { ["ven.descuento.manual"] = 5m });
        LineaDePrueba[] lineas = [new(a, 1m, DescuentoManual: 10m), new(b, 1m, DescuentoManual: 15m), new(c, 2m, PrecioManual: 90m), new(a, 1m, DescuentoManual: 5m)];
        var documentoId = EscenarioVentas.NuevoId();
        const decimal Total = 90m + 170m + 180m + 95m;

        var calculo = await e.CalcularAsync(vendedor, lineas);
        Assert.Equal(Total, calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal());
        Assert.Equal([1, 1, 1, 0], calculo.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("requiereAutorizacion").GetArrayLength()));
        Assert.Equal(0, await e.ContarAsync("core_autorizacion")); // calcular nunca crea solicitudes

        // Primero el descuento: una sola solicitud para las dos líneas que pasan del límite, con el mayor valor.
        var porDescuento = await e.VenderAsync(vendedor, documentoId, lineas, Total);
        Assert.True(porDescuento.Estado == HttpStatusCode.PreconditionRequired, porDescuento.Texto);
        Assert.Equal(("ven.descuento.autorizar", 15m, 5m, "porcentaje", true), (
            porDescuento.Propiedad("accion"), porDescuento.Cuerpo.GetProperty("valorSolicitado").GetDecimal(), porDescuento.Cuerpo.GetProperty("limiteUsuario").GetDecimal(), porDescuento.Propiedad("unidad"),
            porDescuento.Cuerpo.GetProperty("motivoRequerido").GetBoolean()));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion"));
        var solicitud = await e.VolcarAsync("core_autorizacion");
        Assert.Contains("AUT-A", solicitud, StringComparison.Ordinal);
        Assert.Contains("AUT-B", solicitud, StringComparison.Ordinal);
        Assert.Contains("descuento pedido 15 %", solicitud, StringComparison.Ordinal);
        Assert.DoesNotContain("AUT-C", solicitud, StringComparison.Ordinal);

        // Repetir sin aprobar devuelve la misma solicitud, no otra.
        Assert.Equal(porDescuento.Propiedad("solicitudId"), (await e.VenderAsync(vendedor, documentoId, lineas, Total)).Propiedad("solicitudId"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion"));
        var descuento = porDescuento.Propiedad("solicitudId")!;
        await e.AprobarAsync(t, descuento);

        // Después el precio a mano: otra solicitud, de otro tipo.
        var porPrecio = await e.VenderAsync(vendedor, documentoId, lineas, Total, autorizacionId: descuento);
        Assert.True(porPrecio.Estado == HttpStatusCode.PreconditionRequired, porPrecio.Texto);
        Assert.Equal(("ven.precio.autorizar", 10m, 0m, "porcentaje"), (
            porPrecio.Propiedad("accion"), porPrecio.Cuerpo.GetProperty("valorSolicitado").GetDecimal(), porPrecio.Cuerpo.GetProperty("limiteUsuario").GetDecimal(), porPrecio.Propiedad("unidad")));
        var precio = porPrecio.Propiedad("solicitudId")!;
        Assert.NotEqual(descuento, precio);
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{descuento}') AND estado = 'aprobada'")); // el 428 revirtió todo: sigue sin usarse
        await e.AprobarAsync(t, precio);

        // La raíz trae la última; la del descuento, ya aprobada para este mismo documento, se usa sola (DEC-125).
        var confirmada = await e.VenderAsync(vendedor, documentoId, lineas, Total, autorizacionId: precio);
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);
        Assert.Equal(2, await e.ContarAsync("core_autorizacion", "estado = 'usada'"));
        Assert.Equal(2, await e.ContarAsync("core_autorizacion"));

        // Cada línea guarda qué autorización la amparó y quién la resolvió; la línea dentro del límite, ninguna.
        var detalle = (await e.ObtenerAsync($"/api/v1/ven/documentos/{documentoId}", vendedor)).Cuerpo.GetProperty("lineas").EnumerateArray().ToList();
        Assert.Equal([descuento, descuento, precio], detalle.Take(3).Select(l => l.GetProperty("autorizaciones")[0].GetProperty("autorizacionId").GetString()!));
        Assert.Equal(["ven.descuento.autorizar", "ven.descuento.autorizar", "ven.precio.autorizar"], detalle.Take(3).Select(l => l.GetProperty("autorizaciones")[0].GetProperty("accion").GetString()!));
        Assert.All(detalle.Take(3), l => Assert.Equal("Persona supervisor", l.GetProperty("autorizaciones")[0].GetProperty("autorizador").GetProperty("nombre").GetString()));
        Assert.Equal(0, detalle[3].GetProperty("autorizaciones").GetArrayLength());
        Assert.Equal(3, await e.ContarAsync("ven_documento_linea_autorizacion", "autorizador_id = (SELECT id FROM core_usuario WHERE nombre_acceso = 'supervisor')"));
        Assert.Equal(("manual", 15m, "ninguno", 90m), (
            detalle[1].GetProperty("descuento").GetProperty("tipo").GetString(), detalle[1].GetProperty("descuento").GetProperty("porcentaje").GetDecimal(),
            detalle[2].GetProperty("descuento").GetProperty("tipo").GetString(), detalle[2].GetProperty("precioAplicado").GetDecimal()));
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_3_la_autorizacion_va_ligada_a_la_huella_de_sus_lineas_y_cambiar_cualquiera_la_invalida()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var a = await e.ProductoAsync(t, "HUE-A", 100m, existencia: 50m);
        var b = await e.ProductoAsync(t, "HUE-B", 200m, existencia: 50m);
        var documentoId = EscenarioVentas.NuevoId();
        var (idA, idB) = (EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId());
        LineaDePrueba[] Lineas(decimal cantidadA = 1m, decimal descuentoA = 10m, decimal cantidadB = 1m, decimal descuentoB = 20m, string? productoB = null) =>
            [new(a, cantidadA, DescuentoManual: descuentoA, LineaId: idA), new(productoB ?? b, cantidadB, DescuentoManual: descuentoB, LineaId: idB)];

        var requiere = await e.VenderAsync(t.Admin, documentoId, Lineas(), 250m);
        Assert.Equal((HttpStatusCode.PreconditionRequired, 20m), (requiere.Estado, requiere.Cuerpo.GetProperty("valorSolicitado").GetDecimal()));
        var autorizacion = requiere.Propiedad("solicitudId")!;
        await e.AprobarAsync(t, autorizacion);

        // Con la autorización aprobada, cambiar cualquier línea amparada (la del valor mayor o la otra; cantidad, descuento o producto) la deja sin efecto: 422 y nada guardado.
        var cambios = new (string Caso, LineaDePrueba[] Lineas, decimal Total)[]
        {
            ("otra cantidad en la primera línea", Lineas(cantidadA: 2m), 340m),
            ("otro descuento en la primera línea, que no es el mayor", Lineas(descuentoA: 12m), 248m),
            ("otra cantidad en la segunda línea", Lineas(cantidadB: 2m), 410m),
            ("otro producto en la segunda línea", Lineas(productoB: a), 170m),
            ("una línea menos", [Lineas()[1]], 160m),
        };
        foreach (var (caso, lineas, total) in cambios)
        {
            var cambiada = await e.VenderAsync(t.Admin, documentoId, lineas, total, autorizacionId: autorizacion);
            Assert.True(cambiada.Estado == HttpStatusCode.UnprocessableEntity && cambiada.Codigo == "core.autorizacion.no_valida", caso + ": " + cambiada.Texto);
        }

        // Tampoco sirve para otro documento con las mismas líneas, ni para otra persona.
        var otroDocumento = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(a, 1m, DescuentoManual: 10m), new(b, 1m, DescuentoManual: 20m)], 250m, autorizacionId: autorizacion);
        Assert.Equal("core.autorizacion.no_valida", otroDocumento.Codigo);
        var otraPersona = await e.UsuarioConLimitesAsync("otro-vendedor", EscenarioVentas.PermisosDeVender);
        Assert.Equal("core.autorizacion.no_valida", (await e.VenderAsync(otraPersona, documentoId, Lineas(), 250m, autorizacionId: autorizacion)).Codigo);

        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'aprobada'"));
        Assert.Equal(1L, await e.FolioSiguienteAsync());

        // Sin el identificador, la venta cambiada pide una autorización nueva (otra huella); la original sigue sirviendo para lo que autorizó, una sola vez.
        var nueva = await e.VenderAsync(t.Admin, documentoId, Lineas(cantidadA: 2m), 340m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, nueva.Estado);
        Assert.NotEqual(autorizacion, nueva.Propiedad("solicitudId"));
        var confirmada = await e.VenderAsync(t.Admin, documentoId, Lineas(), 250m, autorizacionId: autorizacion);
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);
        var usada = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), Lineas(), 250m, autorizacionId: autorizacion);
        Assert.NotEqual(HttpStatusCode.Created, usada.Estado);
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_01_CP_VEN_02_BR_VEN_004_y_005_por_HTTP_gana_el_mayor_descuento_el_precio_a_mano_no_recibe_el_del_cliente_y_los_permisos_se_exigen()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var categoria = (await e.PublicarAsync("/api/v1/cat/categorias", t.Admin, new { clave = "FRE", nombre = "Frenos ficticios" })).Propiedad("id")!;
        var marca = (await e.PublicarAsync("/api/v1/cat/marcas", t.Admin, new { clave = "MAR", nombre = "Marca Ficticia" })).Propiedad("id")!;
        var producto = await e.ProductoAsync(t, "DES-1", 200m, existencia: 50m, categoriaId: categoria, marcaId: marca);
        var otro = await e.ProductoAsync(t, "DES-2", 100m, existencia: 50m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio con Descuento", new { descuentoPorcentaje = 8m, version = 0 });
        var vencido = await e.ClienteAsync(t, "Cliente Ficticio Vencido", new { descuentoPorcentaje = 30m, descuentoDesde = "2026-01-01T00:00:00Z", descuentoHasta = "2026-06-30T00:00:00Z", version = 0 });
        async Task<string> ReglaAsync(object cuerpo)
        {
            var r = await e.PublicarAsync("/api/v1/ven/reglas-descuento", t.Admin, cuerpo);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            return r.Propiedad("id")!;
        }

        var promocion = await ReglaAsync(new { tipo = "promocion", nombre = "Promoción ficticia", conceptoId = producto, porcentaje = 12m, vigenteDesde = "2026-11-01T00:00:00Z" });
        _ = await ReglaAsync(new { tipo = "categoria", nombre = "Frenos", categoriaId = categoria, porcentaje = 12m, vigenteDesde = "2026-11-01T00:00:00Z" });
        _ = await ReglaAsync(new { tipo = "volumen", nombre = "Por caja", cantidadMinima = 10m, porcentaje = 25m, vigenteDesde = "2026-11-01T00:00:00Z" });
        _ = await ReglaAsync(new { tipo = "producto", nombre = "Ya vencida", conceptoId = producto, porcentaje = 90m, vigenteDesde = "2026-01-01T00:00:00Z", vigenteHasta = "2026-02-01T00:00:00Z" });
        _ = await ReglaAsync(new { tipo = "producto", nombre = "Inactiva", conceptoId = producto, porcentaje = 80m, vigenteDesde = "2026-01-01T00:00:00Z", activa = false });

        // Cliente 8 %, promoción 12 % y categoría 12 %: gana la promoción (empate: primero la promoción) y no se suman. La vencida y la inactiva no cuentan.
        var calculo = await e.CalcularAsync(t.Admin, [new(producto, 1m), new(producto, 10m), new(otro, 1m)], cliente);
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        var lineas = calculo.Cuerpo.GetProperty("lineas").EnumerateArray().ToList();
        Assert.Equal(("promocion", 12m, 24m, 176m), (
            lineas[0].GetProperty("descuento").GetProperty("tipo").GetString(), lineas[0].GetProperty("descuento").GetProperty("porcentaje").GetDecimal(),
            lineas[0].GetProperty("descuento").GetProperty("monto").GetDecimal(), lineas[0].GetProperty("importe").GetDecimal()));
        Assert.Equal(["promocion|12|True|", "categoria|12|False|noEsElMayor", "cliente|8|False|noEsElMayor"], lineas[0].GetProperty("descuentos").EnumerateArray().Select(d =>
            $"{d.GetProperty("tipo").GetString()}|{d.GetProperty("porcentaje").GetDecimal():0.##}|{d.GetProperty("aplicado").GetBoolean()}|{(d.TryGetProperty("motivoNoAplicado", out var m) ? m.GetString() : null)}"));
        Assert.Equal(("volumen", 25m, 1500m), (lineas[1].GetProperty("descuento").GetProperty("tipo").GetString(), lineas[1].GetProperty("descuento").GetProperty("porcentaje").GetDecimal(), lineas[1].GetProperty("importe").GetDecimal()));
        Assert.Equal(("cliente", 8m, 92m), (lineas[2].GetProperty("descuento").GetProperty("tipo").GetString(), lineas[2].GetProperty("descuento").GetProperty("porcentaje").GetDecimal(), lineas[2].GetProperty("importe").GetDecimal()));
        Assert.Equal(1768m, calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal());

        // El descuento del cliente fuera de su vigencia no se aplica (BR-VEN-005).
        var fuera = (await e.CalcularAsync(t.Admin, [new(otro, 1m)], vencido)).Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(("ninguno", 100m, "fueraDeVigencia"), (
            fuera.GetProperty("descuento").GetProperty("tipo").GetString(), fuera.GetProperty("importe").GetDecimal(), fuera.GetProperty("descuentos")[0].GetProperty("motivoNoAplicado").GetString()));

        // Un precio a mano no recibe además el descuento del cliente ni la promoción (duda N6); el manual solo gana si es estrictamente mayor.
        var aMano = (await e.CalcularAsync(t.Admin, [new(producto, 1m, PrecioManual: 190m), new(producto, 1m, DescuentoManual: 12m), new(producto, 1m, DescuentoManual: 12.5m)], cliente)).Cuerpo.GetProperty("lineas");
        Assert.Equal(("ninguno", 190m, 0), (aMano[0].GetProperty("descuento").GetProperty("tipo").GetString(), aMano[0].GetProperty("importe").GetDecimal(), aMano[0].GetProperty("descuentos").GetArrayLength()));
        Assert.Equal(("promocion", 0), (aMano[1].GetProperty("descuento").GetProperty("tipo").GetString(), aMano[1].GetProperty("requiereAutorizacion").GetArrayLength()));
        Assert.Equal(("manual", 175m, 1), (aMano[2].GetProperty("descuento").GetProperty("tipo").GetString(), aMano[2].GetProperty("importe").GetDecimal(), aMano[2].GetProperty("requiereAutorizacion").GetArrayLength()));

        var juntos = await e.CalcularAsync(t.Admin, [new(producto, 1m, PrecioManual: 190m, DescuentoManual: 5m)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-004"), (juntos.Estado, juntos.Codigo));
        Assert.Equal("BR-VEN-004", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m, PrecioManual: 190m, DescuentoManual: 5m)], 190m)).Codigo);

        // Sin el permiso de dar descuento o de cambiar precio a mano: 403, al calcular y al confirmar.
        var soloVende = await e.UsuarioAsync("solo-vende", "ven.venta.crear");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.CalcularAsync(soloVende, [new(producto, 1m, DescuentoManual: 1m)])).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.CalcularAsync(soloVende, [new(producto, 1m, PrecioManual: 199m)])).Estado);
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), ((await e.VenderAsync(soloVende, EscenarioVentas.NuevoId(), [new(producto, 1m, PrecioManual: 199m)], 199m)) is var r ? (r.Estado, r.Codigo) : default));

        // La venta guarda la copia de la categoría, la marca y la regla que ganó (DEC-143 punto 2).
        var venta = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)], 176m, cliente);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"categoria_nombre = 'Frenos ficticios' AND marca_nombre = 'Marca Ficticia' AND descuento_tipo = 'promocion' AND descuento_regla_id = UUID_TO_BIN('{promocion}')"));

        // Una regla ya usada no mueve su vigencia hacia atrás de lo vendido; lo demás sí se cambia, con versión.
        var ruta = $"/api/v1/ven/reglas-descuento/{promocion}";
        var enUso = await e.ReemplazarAsync(ruta, t.Admin, new { vigenteDesde = "2026-12-15T00:00:00Z", version = 1 });
        var cierreAntes = await e.ReemplazarAsync(ruta, t.Admin, new { vigenteHasta = "2026-11-15T00:00:00Z", version = 1 });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.regla.vigencia_en_uso"), (enUso.Estado, enUso.Codigo));
        Assert.Equal("ven.regla.vigencia_en_uso", cierreAntes.Codigo);
        var cambio = await e.ReemplazarAsync(ruta, t.Admin, new { porcentaje = 15m, activa = false, vigenteHasta = "2027-01-31T00:00:00Z", version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        Assert.Equal((15m, false, 2, "Promoción ficticia"), (cambio.Cuerpo.GetProperty("porcentaje").GetDecimal(), cambio.Cuerpo.GetProperty("activa").GetBoolean(), cambio.Cuerpo.GetProperty("version").GetInt32(), cambio.Propiedad("nombre")));
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), ((await e.ReemplazarAsync(ruta, t.Admin, new { porcentaje = 16m, version = 1 })) is var v ? (v.Estado, v.Codigo) : default));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'ven_regla_descuento' AND entidad_id = UUID_TO_BIN('{promocion}') AND accion = 'cambio'"));

        // Desactivada la promoción, la venta ya hecha no cambia y la siguiente toma la categoría.
        Assert.Equal(176m, (await e.ObtenerAsync($"/api/v1/ven/documentos/{venta.Propiedad("id")}", t.Admin)).Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal("categoria", (await e.CalcularAsync(t.Admin, [new(producto, 1m)], cliente)).Cuerpo.GetProperty("lineas")[0].GetProperty("descuento").GetProperty("tipo").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_VEN_001_reglas_de_descuento_altas_consulta_validaciones_y_permiso()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "REG-1", 100m);
        const string Ruta = "/api/v1/ven/reglas-descuento";
        Task<RespuestaHttp> Crear(object cuerpo) => e.PublicarAsync(Ruta, t.Admin, cuerpo);

        var correcta = await e.ConClaveAsync(HttpMethod.Post, Ruta, t.Admin, new { tipo = "producto", nombre = "Regla ficticia", conceptoId = producto, porcentaje = 7.5m, vigenteDesde = "2026-11-01T00:00:00Z" }, "regla-1");
        var repetida = await e.ConClaveAsync(HttpMethod.Post, Ruta, t.Admin, new { tipo = "producto", nombre = "Regla ficticia", conceptoId = producto, porcentaje = 7.5m, vigenteDesde = "2026-11-01T00:00:00Z" }, "regla-1");
        Assert.True(correcta.Estado == HttpStatusCode.Created, correcta.Texto);
        Assert.Equal(correcta.Texto, repetida.Texto);
        Assert.Equal(("producto", "Regla ficticia", producto, 7.5m, true, 1), (
            correcta.Propiedad("tipo"), correcta.Propiedad("nombre"), correcta.Propiedad("conceptoId"), correcta.Cuerpo.GetProperty("porcentaje").GetDecimal(), correcta.Cuerpo.GetProperty("activa").GetBoolean(),
            correcta.Cuerpo.GetProperty("version").GetInt32()));
        Assert.Equal($"/api/v1/ven/reglas-descuento/{correcta.Propiedad("id")}", correcta.Original.Headers.Location?.ToString());
        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ven_regla_descuento' AND accion = 'alta'"));

        var invalidas = new object[]
        {
            new { tipo = "otro", nombre = "x", porcentaje = 5m, vigenteDesde = "2026-11-01T00:00:00Z" },
            new { tipo = "promocion", nombre = "x", porcentaje = 0m, vigenteDesde = "2026-11-01T00:00:00Z" },
            new { tipo = "promocion", nombre = "x", porcentaje = 100.01m, vigenteDesde = "2026-11-01T00:00:00Z" },
            new { tipo = "promocion", nombre = "x", porcentaje = 5m, vigenteDesde = "2026-11-10T00:00:00Z", vigenteHasta = "2026-11-01T00:00:00Z" },
            new { tipo = "promocion", nombre = "x", porcentaje = 5m, vigenteDesde = "2026-11-01T00:00:00Z", cantidadMinima = 3m },
            new { tipo = "volumen", nombre = "x", porcentaje = 5m, vigenteDesde = "2026-11-01T00:00:00Z" },
            new { tipo = "producto", nombre = "x", porcentaje = 5m, vigenteDesde = "2026-11-01T00:00:00Z" },
            new { tipo = "categoria", nombre = "x", porcentaje = 5m, vigenteDesde = "2026-11-01T00:00:00Z" },
            new { tipo = "promocion", nombre = "", porcentaje = 5m, vigenteDesde = "2026-11-01T00:00:00Z" },
            new { tipo = "promocion", nombre = "x", porcentaje = 5m },
        };
        foreach (var cuerpo in invalidas)
        {
            var r = await Crear(cuerpo);
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Codigo == "core.datos_invalidos", System.Text.Json.JsonSerializer.Serialize(cuerpo) + " → " + r.Texto);
        }

        Assert.Equal("ven.regla.referencia_no_valida", (await Crear(new { tipo = "producto", nombre = "x", conceptoId = Guid.NewGuid(), porcentaje = 5m, vigenteDesde = "2026-11-01T00:00:00Z" })).Codigo);
        Assert.Equal("ven.regla.referencia_no_valida", (await Crear(new { tipo = "categoria", nombre = "x", categoriaId = Guid.NewGuid(), porcentaje = 5m, vigenteDesde = "2026-11-01T00:00:00Z" })).Codigo);
        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento"));

        var lista = await e.ObtenerAsync(Ruta + $"?tipo=producto&activa=true&conceptoId={producto}&vigenteEn=2026-11-30T00:00:00Z", t.Admin);
        Assert.Equal((1, correcta.Propiedad("id")), (lista.Cuerpo.GetProperty("total").GetInt32(), lista.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString()));
        Assert.Equal(0, (await e.ObtenerAsync(Ruta + "?vigenteEn=2026-10-01T00:00:00Z", t.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync(Ruta + "?tipo=cliente", t.Admin)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{correcta.Propiedad("id")}", t.Admin)).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EliminarAsync($"{Ruta}/{correcta.Propiedad("id")}", t.Admin)).Estado);

        // Solo con cat.precio.administrar: quien solo vende no ve ni cambia las reglas.
        var vendedor = await e.UsuarioAsync("vendedor", "ven.venta.crear");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta, vendedor)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Ruta}/{correcta.Propiedad("id")}", vendedor)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync(Ruta, vendedor, new { tipo = "promocion", nombre = "x", porcentaje = 50m, vigenteDesde = "2026-11-01T00:00:00Z" })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync($"{Ruta}/{correcta.Propiedad("id")}", vendedor, new { porcentaje = 50m, version = 1 })).Estado);
        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento", "porcentaje = 7.5 AND version = 1"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_07_BR_VEN_003_y_BR_INV_006_faltantes_sin_decidir_negativo_con_parametro_y_validaciones_antes_que_las_autorizaciones()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "FAL-1", 100m, existencia: 2m);
        var sinPrecio = (await e.PublicarAsync("/api/v1/cat/conceptos", t.Admin, new { tipo = "producto", codigo = "FAL-SP", nombre = "Sin precio", unidadMedidaId = t.Unidad })).Propiedad("id")!;
        var bloqueado = await e.ClienteAsync(t, "Cliente Ficticio Bloqueado");
        var bloqueo = await e.PublicarAsync($"/api/v1/ter/terceros/{bloqueado}/bloquear", t.Admin, new { bloqueadoVentas = true, bloqueadoCompras = false, motivo = "Prueba", version = 1 });
        Assert.True(bloqueo.Estado == HttpStatusCode.OK, bloqueo.Texto);

        // Dos líneas del mismo producto: el disponible no se cuenta dos veces. Solo la que no alcanza aparece como faltante.
        LineaDePrueba[] dobles = [new(producto, 2m), new(producto, 1m)];
        var calculo = (await e.CalcularAsync(t.Admin, dobles)).Cuerpo.GetProperty("lineas");
        Assert.False(calculo[0].TryGetProperty("faltante", out var sinFaltante) && sinFaltante.ValueKind != System.Text.Json.JsonValueKind.Null);
        Assert.Equal((1m, 2m), (calculo[1].GetProperty("faltante").GetProperty("cantidad").GetDecimal(), calculo[1].GetProperty("existencia").GetProperty("disponible").GetDecimal()));
        var sinDecidir = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), dobles, 300m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-003"), (sinDecidir.Estado, sinDecidir.Codigo));
        Assert.Equal([dobles[1].Id], sinDecidir.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("lineaId").GetString()!));

        // «Vender lo disponible» y «quitar» no viajan (DEC-137 punto 2): son 422. «Autorizar negativo» con el parámetro apagado es BR-INV-006, sin ofrecer autorización.
        LineaDePrueba[] ConDecision(string decision) => [new(producto, 5m, Faltante: decision)];
        Assert.Equal("core.datos_invalidos", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), ConDecision("venderDisponible"), 500m)).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), ConDecision("quitar"), 500m)).Codigo);
        var apagado = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), ConDecision("autorizarNegativo"), 500m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-INV-006"), (apagado.Estado, apagado.Codigo));
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));

        // Con el parámetro encendido, INV pide su autorización; aprobada, la venta deja la existencia en negativo.
        await e.NegativoPermitidoAsync(t.Admin, true);
        var negativa = ConDecision("autorizarNegativo");
        var documentoId = EscenarioVentas.NuevoId();
        var requiere = await e.VenderAsync(t.Admin, documentoId, negativa, 500m);
        Assert.True(requiere.Estado == HttpStatusCode.PreconditionRequired, requiere.Texto);
        Assert.Equal(("inv.negativo.autorizar", 3m, "cantidad"), (requiere.Propiedad("accion"), requiere.Cuerpo.GetProperty("valorSolicitado").GetDecimal(), requiere.Propiedad("unidad")));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        await e.AprobarAsync(t, requiere.Propiedad("solicitudId")!);
        var confirmada = await e.VenderAsync(t.Admin, documentoId, negativa, 500m, autorizacionId: requiere.Propiedad("solicitudId"));
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);
        Assert.Equal(-3m, await e.ExistenciaAsync(producto, t.Almacen));

        // Con el parámetro encendido, una línea sin decisión sigue siendo BR-VEN-003: nadie pidió vender en negativo.
        Assert.Equal("BR-VEN-003", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)], 100m)).Codigo);

        // Los 422 van antes que los 428: con un descuento que pediría autorización, el cliente bloqueado, el concepto sin precio o el total viejo responden primero.
        LineaDePrueba[] conExcepcion = [new(producto, 1m, DescuentoManual: 50m, Faltante: "autorizarNegativo")];
        var antes = await e.ContarAsync("core_autorizacion");
        Assert.Equal("ven.cliente.bloqueado", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), conExcepcion, 50m, bloqueado)).Codigo);
        Assert.Equal("ven.cliente.no_valido", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), conExcepcion, 50m, Guid.NewGuid().ToString())).Codigo);
        Assert.Equal("ven.concepto.no_valido", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(Guid.NewGuid().ToString(), 1m, DescuentoManual: 50m)], 50m)).Codigo);
        var sin = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(sinPrecio, 1m, DescuentoManual: 50m)], 50m);
        Assert.Equal(("ven.precio.sin_precio", "lineas[0].conceptoId"), (sin.Codigo, sin.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString()));
        Assert.Equal("ven.calculo.desactualizado", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), conExcepcion, 100m)).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 0m)], 0m)).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1.00001m)], 100m)).Codigo);
        Assert.Equal(antes, await e.ContarAsync("core_autorizacion"));
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), ((await e.CalcularAsync(t.Admin, [new(producto, 1m)], Guid.NewGuid().ToString())) is var c ? (c.Estado, c.Codigo) : default));

        // Concepto inactivo.
        var concepto = await e.ObtenerAsync($"/api/v1/cat/conceptos/{sinPrecio}", t.Admin);
        var inactivar = await e.PublicarAsync($"/api/v1/cat/conceptos/{sinPrecio}/desactivar", t.Admin, new { motivo = "Prueba", version = concepto.Cuerpo.GetProperty("version").GetInt32() });
        Assert.True(inactivar.Estado == HttpStatusCode.OK, inactivar.Texto);
        Assert.Equal("ven.concepto.inactivo", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(sinPrecio, 1m)], 0m)).Codigo);
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Datos_del_negocio_sin_definir_sin_lista_sin_almacen_o_sin_serie_la_venta_responde_un_422_claro_y_no_deja_nada()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync(conSerie: false, conAlmacenDeVenta: false, conListaPorOmision: false);
        var producto = await e.ProductoAsync(t, "SIN-1", 100m, existencia: 5m);
        var conLista = await e.ClienteAsync(t, "Cliente Ficticio con Lista", new { listaPrecioId = t.Lista, version = 0 });
        LineaDePrueba[] lineas = [new(producto, 1m)];

        // Sin lista propia y sin la lista por omisión de la empresa: 422 claro; nunca se elige una lista al azar.
        var sinLista = await e.CalcularAsync(t.Admin, lineas);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.precio.sin_precio"), (sinLista.Estado, sinLista.Codigo));
        Assert.Contains("ven.lista_precio_por_omision", sinLista.Texto, StringComparison.Ordinal);
        Assert.Equal("ven.precio.sin_precio", (await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), lineas, 100m)).Codigo);

        // Con la lista del cliente se calcula, pero sin almacén de venta definido no se confirma (duda N5); con el almacén en la línea, sí llega al folio.
        Assert.Equal(100m, (await e.CalcularAsync(t.Admin, lineas, conLista)).Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal());
        var sinAlmacen = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), lineas, 100m, conLista);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.almacen.no_definido"), (sinAlmacen.Estado, sinAlmacen.Codigo));
        var almacenAjeno = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m, AlmacenId: Guid.NewGuid().ToString())], 100m, conLista);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (almacenAjeno.Estado, almacenAjeno.Codigo));

        // Sin serie de folios de venta: la venta no se confirma y la salida de inventario se revierte con ella.
        LineaDePrueba[] conAlmacen = [new(producto, 1m, AlmacenId: t.Almacen)];
        var sinSerie = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), conAlmacen, 100m, conLista);
        Assert.True(sinSerie.Estado is HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound, sinSerie.Texto);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(5m, await e.ExistenciaAsync(producto, t.Almacen));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.%'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_147_la_autorizacion_de_un_descuento_no_sirve_si_se_cambia_el_cliente()
    {
        using var e = await EscenarioAsync();
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "CLI-1", 100m, existencia: 20m);
        var uno = await e.ClienteAsync(t, "Cliente Ficticio Uno");
        var otro = await e.ClienteAsync(t, "Cliente Ficticio Otro");
        var documentoId = EscenarioVentas.NuevoId();
        LineaDePrueba[] lineas = [new(producto, 1m, DescuentoManual: 50m)];

        var requiere = await e.VenderAsync(t.Admin, documentoId, lineas, 50m, uno);
        Assert.Equal(HttpStatusCode.PreconditionRequired, requiere.Estado);
        var autorizacion = requiere.Propiedad("solicitudId")!;
        await e.AprobarAsync(t, autorizacion);

        var cambiado = await e.VenderAsync(t.Admin, documentoId, lineas, 50m, otro, autorizacionId: autorizacion);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.autorizacion.no_valida"), (cambiado.Estado, cambiado.Codigo));
        var publico = await e.VenderAsync(t.Admin, documentoId, lineas, 50m, autorizacionId: autorizacion);
        Assert.Equal("core.autorizacion.no_valida", publico.Codigo);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'aprobada'"));

        var confirmada = await e.VenderAsync(t.Admin, documentoId, lineas, 50m, uno, autorizacionId: autorizacion);
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_VEN_003_el_428_de_existencia_negativa_cubre_solo_lineas_con_autorizarNegativo_y_una_sin_decision_es_BR_VEN_003()
    {
        var fallas = new Fallas();
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var t = await e.TiendaAsync();
        await e.NegativoPermitidoAsync(t.Admin, true);
        var decidida = await e.ProductoAsync(t, "NEG-A", 100m, existencia: 1m);
        var sinDecidir = await e.ProductoAsync(t, "NEG-B", 10m, existencia: 5m);
        LineaDePrueba[] lineas = [new(decidida, 3m, Faltante: "autorizarNegativo"), new(sinDecidir, 2m)];

        // Otra terminal toma las piezas de la segunda línea entre el cálculo y la salida: la primera sigue pidiendo negativo (INV lanza su 428), la segunda nadie decidió.
        fallas.AntesDeLasSalidas = () => e.EjecutarAsync($"UPDATE inv_saldo SET existencia = 0 WHERE concepto_id = UUID_TO_BIN('{sinDecidir}')");
        var respuesta = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), lineas, 320m);
        fallas.AntesDeLasSalidas = null;

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-003"), (respuesta.Estado, respuesta.Codigo));
        Assert.Equal([lineas[1].Id], respuesta.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("lineaId").GetString()!));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
    }
}

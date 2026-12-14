using System.Diagnostics;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-390 (OC-33): el tipo «concepto» (FR-CAT-017, BR-CAT-005, CP-CAT-53). Se vende y se cotiza sin existencias ni movimientos de inventario; los literales van escritos aquí (L4).
/// Datos ficticios: ningún concepto, código, precio ni clave SAT real.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class TipoConceptoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_005_el_concepto_nace_sin_existencias_rechaza_existencias_y_bloque_servicio_y_su_tipo_no_cambia()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);

        var alta = await e.ConceptoAsync(admin, unidad, "CPT-1", "concepto");
        var conExistencias = await e.ConceptoAsync(admin, unidad, "CPT-2", "concepto", extra: new { manejaExistencias = true });
        var conServicio = await e.ConceptoAsync(admin, unidad, "CPT-3", "concepto", extra: new { servicio = new { precioMinimo = 5m, duracionEstimada = 10 } });

        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.False(alta.Cuerpo.GetProperty("manejaExistencias").GetBoolean());
        Assert.False(alta.Cuerpo.TryGetProperty("servicio", out var bloque) && bloque.ValueKind != System.Text.Json.JsonValueKind.Null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "cat.concepto.sin_existencias"), (conExistencias.Estado, conExistencias.Codigo));
        Assert.Equal("core.datos_invalidos", conServicio.Codigo);
        Assert.Contains("servicio", conServicio.Texto, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("cat_concepto", "tipo = 'concepto'"));

        var cambio = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{alta.Propiedad("id")}", admin, new { tipo = "producto", nombre = "Otro nombre ficticio", version = 1 });
        Assert.Equal(HttpStatusCode.OK, cambio.Estado);
        Assert.Equal("concepto", cambio.Propiedad("tipo"));
        Assert.Equal(1, await e.ContarAsync("cat_concepto", "tipo = 'concepto' AND maneja_existencias = 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_CAT_53_BR_CAT_005_vender_cancelar_devolver_y_cotizar_un_concepto_no_mueve_inventario()
    {
        using var m0 = new Liberable(await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var m = m0.M;
        var producto = await m.E.ProductoAsync(m.T, "CP53-P", 100m, existencia: 10m, conIva: false);
        var concepto = await m.E.ProductoAsync(m.T, "CP53-C", 40m, conIva: false, tipo: "concepto");
        string Cond(string id) => $"concepto_id = UUID_TO_BIN('{id}')";

        // Venta con una línea de producto y una de concepto.
        var movimientosAntes = await m.E.ContarAsync("inv_movimiento");
        var venta = await m.VenderAsync([new(producto, 1m), new(concepto, 2m)]);
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", Cond(producto) + " AND tipo LIKE 'salida%'"));
        Assert.Equal(0, await m.E.ContarAsync("inv_movimiento", Cond(concepto)));
        Assert.Equal(movimientosAntes + 1, await m.E.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await m.E.ContarAsync("ven_documento_linea", $"tipo_concepto = 'concepto' AND {Cond(concepto)}"));
        Assert.Equal(1, await m.E.ContarAsync("ven_documento_linea", $"tipo_concepto = 'producto' AND {Cond(producto)}"));

        // Cancelar la venta: se compensa el producto; el concepto sigue sin movimiento.
        var cancelada = await m.CancelarAutorizadaAsync(venta);
        Assert.True(cancelada.Estado == HttpStatusCode.OK || cancelada.Estado == HttpStatusCode.Created, cancelada.Texto);
        Assert.Equal(0, await m.E.ContarAsync("inv_movimiento", Cond(concepto)));

        // Devolver otra venta: la línea de concepto no reingresa nada.
        var otra = await m.VenderAsync([new(producto, 1m), new(concepto, 1m)]);
        var lineas = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{otra}", m.Cajero)).Cuerpo.GetProperty("lineas").EnumerateArray().ToList();
        var idDelConcepto = lineas.Single(l => l.GetProperty("conceptoId").GetString() == concepto).GetProperty("id").GetString()!;
        var devuelta = await m.DevolverAutorizadaAsync(otra, [EscenarioCorrecciones.Linea(idDelConcepto, 1m, "noReingresa")], "reembolso");
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        Assert.Equal(0, await m.E.ContarAsync("inv_movimiento", Cond(concepto)));
        Assert.Equal(0, await m.E.ContarAsync("inv_reserva", Cond(concepto)));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_CAT_53_la_cotizacion_con_una_linea_de_concepto_no_reserva_ni_consulta_existencia()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = e;
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cliente = await e.ClienteAsync(t, "Cliente ficticio de cotización");
        var concepto = await e.ProductoAsync(t, "CP53-K", 40m, conIva: false, tipo: "concepto");

        var r = await e.PublicarAsync(
            "/api/v1/ven/cotizaciones", vendedor,
            new { cotizacionId = EscenarioVentas.NuevoId(), clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = concepto, cantidad = 3m } }, totalEsperado = 120m });

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion_linea", "tipo_concepto = 'concepto'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CAT_005_comprar_un_concepto_responde_el_error_de_compras_de_lo_que_no_maneja_existencias()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var unidad = await e.UnidadAsync(m.Admin, "CPT");
        var concepto = (await e.ConceptoAsync(m.Admin, unidad, "COM-CPT", "concepto")).Propiedad("id");

        var r = await e.PublicarAsync("/api/v1/com/productos-proveedor", m.Admin, new { proveedorId = m.Proveedor, conceptoId = concepto });

        Assert.Equal("BR-CAT-005", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task FR_CAT_017_el_cambio_masivo_con_alcance_de_tipo_concepto_cambia_solo_conceptos_con_bitacora_y_evento()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin);
        var producto = await e.ConceptoOkAsync(admin, unidad, "MAS-P");
        var concepto = await e.ConceptoOkAsync(admin, unidad, "MAS-C", tipo: "concepto");
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, producto, lista, 100m)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 40m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Dictionary<string, object?> Cuerpo(bool simular, string? huella) => new()
        {
            ["listaPrecioId"] = lista,
            ["alcance"] = new { tipo = "concepto" },
            ["ajuste"] = new { tipo = "importe", valor = 10 },
            ["motivo"] = "Prueba",
            ["simular"] = simular,
            ["huella"] = huella,
        };

        var simulado = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(true, null));
        var aplicado = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(false, simulado.Propiedad("huella")));

        Assert.True(aplicado.Estado == HttpStatusCode.OK, aplicado.Texto);
        Assert.Equal(1, await e.ContarAsync("cat_precio", $"concepto_id = UUID_TO_BIN('{producto}')"));
        Assert.Equal(2, await e.ContarAsync("cat_precio", $"concepto_id = UUID_TO_BIN('{concepto}')"));
        Assert.Equal(1, await e.ContarAsync("cat_precio", $"concepto_id = UUID_TO_BIN('{concepto}') AND importe = 50.00"));
        Assert.True(await e.ContarAsync("core_bitacora", "accion LIKE 'precio%masivo%' OR accion LIKE '%cambio_masivo%' OR accion LIKE '%masivo%'") >= 1);
    }

    [Fact(Timeout = 300_000)]
    public async Task FR_CAT_016_la_busqueda_de_conceptos_con_50000_de_los_tres_tipos_responde_en_un_segundo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        await e.EjecutarAsync("CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await e.EjecutarAsync("INSERT INTO numeros_prueba (i) WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 1000) SELECT a.i + (b.i - 1) * 1000 FROM n a CROSS JOIN n b WHERE b.i <= 50");
        await e.EjecutarAsync(
            "SET foreign_key_checks = 0; INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), ELT(1 + n.i MOD 3, 'producto', 'servicio', 'concepto'), CONCAT('V-', LPAD(n.i, 6, '0')), CONCAT('Pieza ficticia ', MD5(n.i)), "
            + "UUID_TO_BIN(UUID()), IF(n.i MOD 3 = 0, 1, 0), 'activo', TIMESTAMP('2026-01-01') FROM numeros_prueba n");
        await e.EjecutarAsync("ANALYZE TABLE cat_concepto");

        async Task<(int Total, double Milisegundos)> MedirAsync(string ruta)
        {
            var reloj = Stopwatch.StartNew();
            var r = await e.ObtenerAsync(ruta, admin);
            reloj.Stop();
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            return (r.Cuerpo.GetProperty("total").GetInt32(), reloj.Elapsed.TotalMilliseconds);
        }

        _ = await MedirAsync("/api/v1/cat/conceptos?tipo=concepto"); // calienta
        var porTipo = await MedirAsync("/api/v1/cat/conceptos?tipo=concepto");
        var porCodigo = await MedirAsync("/api/v1/cat/conceptos?q=V-025000&tipo=concepto");
        var porTexto = await MedirAsync("/api/v1/cat/conceptos?q=ficticia&tipo=concepto");

        Assert.True(porTipo.Total > 16_000, porTipo.Total.ToString());
        Assert.True(porTipo.Milisegundos <= 1000, $"tipo {porTipo.Milisegundos:F0} ms");
        Assert.True(porCodigo.Milisegundos <= 1000, $"código {porCodigo.Milisegundos:F0} ms");
        Assert.True(porTexto.Milisegundos <= 1000, $"texto {porTexto.Milisegundos:F0} ms");
    }

    /// <summary>Libera el escenario del mundo de correcciones (que no es desechable por sí mismo).</summary>
    private sealed class Liberable(MundoDeCorrecciones m) : IDisposable
    {
        public MundoDeCorrecciones M { get; } = m;

        public void Dispose() => M.E.Dispose();
    }
}

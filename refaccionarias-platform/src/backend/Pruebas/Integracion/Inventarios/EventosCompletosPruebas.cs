using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-036, criterio 5 (SPEC-SYN-002 §13.3; catalogo-api §7; DEC-139): los eventos de INV llevan el registro completo, con costo y líneas, y con ellos solos se
/// reconstruyen las existencias y el costo promedio de la sucursal. Los nombres de los eventos y de sus campos son literales propios de la prueba.
/// </summary>
public sealed class EventosCompletosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Evento(long Secuencia, string Tipo, JsonElement Cuerpo, string Texto);

    private static async Task<List<Evento>> EventosAsync(EscenarioDeSesion e, string tipo)
    {
        var eventos = new List<Evento>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("SELECT secuencia, tipo, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE @t ORDER BY secuencia", conexion);
        _ = comando.Parameters.AddWithValue("@t", tipo);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            using var json = JsonDocument.Parse(lector.GetString(2));
            eventos.Add(new Evento(lector.GetInt64(0), lector.GetString(1), json.RootElement.Clone(), lector.GetString(2)));
        }

        return eventos;
    }

    private static async Task<List<string>> LeerAsync(EscenarioDeSesion e, string sql)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i) ? "NULL" : Norm(Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!))));
        }

        return filas;
    }

    /// <summary>
    /// La columna JSON de MySQL guarda los números sin ceros finales: se compara el valor, no los ceros. Los cuatro decimales de catalogo-api §7 se garantizan al
    /// armar el evento (<c>Utiles.Cuatro</c>) y los comprueba una prueba unitaria aparte.
    /// </summary>
    private static string Norm(string valor) =>
        decimal.TryParse(valor, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d)
            ? d.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)
            : valor;

    private static string Texto(JsonElement cuerpo, string propiedad) =>
        cuerpo.GetProperty(propiedad).ValueKind == JsonValueKind.Null ? "NULL" : Norm(cuerpo.GetProperty(propiedad).ToString());

    /// <summary>Una sucursal con dos almacenes y movimientos de todo tipo: entradas a distinto costo, ventas, movimiento manual, ajuste, traspaso con daño y conteo.</summary>
    private async Task<(EscenarioDeSesion E, string Admin, string Bodega, string Mostrador, string[] Productos, string Traspaso, string Ajuste, string Conteo)> OperarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.AjusteAutorizar], null);
        var recibe = await e.UsuarioConLimiteAsync("recibe", [PermisosDeInventarios.TraspasoRecibir, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCatalogo.CostoConsultar], null);
        var bodega = await e.AlmacenAsync(admin, "BODEGA");
        var mostrador = await e.AlmacenAsync(admin, "MOSTRADOR");
        var unidad = await e.UnidadAsync(admin);
        var motivo = await e.MotivoAsync(admin);
        var productos = new[] { await e.ProductoAsync(admin, unidad, "EVC-A"), await e.ProductoAsync(admin, unidad, "EVC-B"), await e.ProductoAsync(admin, unidad, "EVC-C") };

        // Entradas a costos distintos en los dos almacenes (el promedio es de la sucursal) y ventas intercaladas.
        Assert.True((await e.EntradaAsync(admin, productos[0], bodega, 10m, 8m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, productos[0], mostrador, 7m, 14.3333m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, productos[0], mostrador, 3m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, productos[0], bodega, 5m, 9.99m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, productos[1], bodega, 6m, 3m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, productos[1], bodega, 3m, 4.1m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, productos[1], bodega, 2.5m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, productos[2], mostrador, 12m, 1.2345m)).EsCorrecto);

        // Movimiento manual con motivo y observaciones.
        var manual = await e.PublicarAsync("/api/v1/inv/movimientos", admin, new { tipo = "salida_merma", conceptoId = productos[2], almacenId = mostrador, cantidad = 1, motivoId = motivo, observaciones = "Se rompió al acomodar" });
        Assert.True(manual.Estado == HttpStatusCode.Created, manual.Texto);

        // Ajuste con dos líneas, autorizado por otra persona.
        var ajuste = await e.PublicarAsync("/api/v1/inv/ajustes", admin, new
        {
            clase = "ajuste",
            almacenId = bodega,
            motivoId = motivo,
            lineas = new object[] { new { conceptoId = productos[1], sentido = 1, cantidad = 2, costoUnitario = 5.5 }, new { conceptoId = productos[0], sentido = -1, cantidad = 1 } },
        });
        Assert.True(ajuste.Estado == HttpStatusCode.Created, ajuste.Texto);
        var ajusteId = ajuste.Propiedad("id")!;
        if (ajuste.Propiedad("estado") == "solicitado")
        {
            var autorizado = await e.PublicarAsync($"/api/v1/inv/ajustes/{ajusteId}/autorizar", autoriza, new { version = 1 });
            Assert.True(autorizado.Estado == HttpStatusCode.OK, autorizado.Texto);
        }

        // Traspaso de bodega a mostrador: se envía, se recibe una parte dañada y se cierra.
        var traspaso = await e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = bodega, almacenDestinoId = mostrador, lineas = new[] { new { conceptoId = productos[0], cantidad = 4 }, new { conceptoId = productos[1], cantidad = 2 } } });
        Assert.True(traspaso.Estado == HttpStatusCode.Created, traspaso.Texto);
        var traspasoId = traspaso.Propiedad("id")!;
        var autorizadoT = await e.PublicarAsync($"/api/v1/inv/traspasos/{traspasoId}/autorizar", autoriza, new { version = 1 });
        Assert.True(autorizadoT.Estado == HttpStatusCode.OK, autorizadoT.Texto);
        var enviado = await e.PublicarAsync($"/api/v1/inv/traspasos/{traspasoId}/enviar", admin, new { version = 2 });
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        var lineas = enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!).ToArray();
        var recibido = await e.PublicarAsync($"/api/v1/inv/traspasos/{traspasoId}/recibir", recibe, new
        {
            lineas = new object[] { new { lineaId = lineas[0], cantidadRecibida = 3, cantidadDanada = 1 }, new { lineaId = lineas[1], cantidadRecibida = 2, cantidadDanada = 0 } },
            version = 3,
        });
        Assert.True(recibido.Estado == HttpStatusCode.OK, recibido.Texto);

        // Conteo del mostrador con una diferencia, cerrado y autorizado por otra persona.
        var conteo = await e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = mostrador, tipo = "completo" });
        Assert.True(conteo.Estado == HttpStatusCode.Created, conteo.Texto);
        var conteoId = conteo.Propiedad("id")!;
        var capturado = await e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/capturar", admin, new { lineas = new[] { new { conceptoId = productos[2], cantidad = 9 } }, version = 1 });
        Assert.True(capturado.Estado == HttpStatusCode.OK, capturado.Texto);
        var cerrado = await e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/cerrar", admin, new { version = capturado.Cuerpo.GetProperty("version").GetInt32() });
        Assert.True(cerrado.Estado == HttpStatusCode.OK, cerrado.Texto);
        var autorizadoC = await e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/autorizar", autoriza, new { version = cerrado.Cuerpo.GetProperty("version").GetInt32() });
        Assert.True(autorizadoC.Estado == HttpStatusCode.OK, autorizadoC.Texto);
        return (e, admin, bodega, mostrador, productos, traspasoId, ajusteId, conteoId);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_5_con_los_eventos_de_movimiento_se_reconstruyen_las_existencias_y_el_costo_promedio_iguales_a_los_de_la_sucursal()
    {
        var m = await OperarAsync();
        using var e = m.E;
        var eventos = await EventosAsync(e, "inv.movimiento.registrado");

        // Un evento por movimiento del libro, y cada uno es la foto de su fila: nada se consulta aparte.
        Assert.Equal(await e.ContarAsync("inv_movimiento"), eventos.Count);
        Assert.True(eventos.Count >= 15, "El escenario debe mover lo suficiente: " + eventos.Count);
        var filas = (await LeerAsync(
            e,
            "SELECT BIN_TO_UUID(id), BIN_TO_UUID(concepto_id), BIN_TO_UUID(almacen_id), tipo, sentido, cantidad, costo_unitario, existencia_resultante, costo_promedio_resultante, origen_tipo, BIN_TO_UUID(origen_id), "
            + "BIN_TO_UUID(origen_linea_id), BIN_TO_UUID(compensa_a_id), BIN_TO_UUID(autorizacion_id), BIN_TO_UUID(motivo_id), observaciones, DATE_FORMAT(creado_en, '%Y-%m-%dT%H:%i:%s.%f') FROM inv_movimiento ORDER BY secuencia")).ToList();
        static string Camel(string serpiente) => string.Concat(serpiente.Split('_').Select((p, i) => i == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..]));
        var fotos = eventos.Select(ev =>
        {
            var c = ev.Cuerpo;
            var origen = c.GetProperty("origen");
            return string.Join("|",
                Texto(c, "movimientoId"), Texto(c, "conceptoId"), Texto(c, "almacenId"), Texto(c, "tipo"), Texto(c, "sentido"), Texto(c, "cantidad"), Texto(c, "costoUnitario"),
                Texto(c, "existenciaResultante"), Texto(c, "costoPromedioResultante"), Texto(origen, "tipo"), Texto(origen, "documentoId"), Texto(origen, "lineaId"), Texto(c, "compensaAId"),
                Texto(c, "autorizacionId"), Texto(c, "motivoId"), Texto(c, "observaciones"), c.GetProperty("creadoEn").GetDateTimeOffset().UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffff", System.Globalization.CultureInfo.InvariantCulture));
        }).ToList();
        Assert.Equal(filas.Select(f => { var p = f.Split('|'); p[3] = Camel(p[3]); return string.Join("|", p); }), fotos);

        // El motivo y las observaciones del movimiento manual viajan.
        Assert.Contains(eventos, ev => ev.Cuerpo.GetProperty("tipo").GetString() == "salidaMerma" && ev.Cuerpo.GetProperty("observaciones").GetString() == "Se rompió al acomodar" && ev.Cuerpo.GetProperty("motivoId").ValueKind == JsonValueKind.String);

        await ReconstruirAsync(e, eventos, 3);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_5_los_eventos_de_traspaso_ajuste_y_conteo_llevan_el_documento_completo_con_sus_lineas()
    {
        var m = await OperarAsync();
        using var e = m.E;

        // Traspaso: enviado y recibido, cada uno con la foto del documento y de sus líneas en ese momento.
        var enviado = Assert.Single(await EventosAsync(e, "inv.traspaso.enviado")).Cuerpo;
        Assert.Equal(m.Traspaso, enviado.GetProperty("traspasoId").GetString());
        Assert.Equal("enviado", enviado.GetProperty("estado").GetString());
        Assert.Equal(m.Bodega, enviado.GetProperty("almacenOrigenId").GetString());
        Assert.Equal(m.Mostrador, enviado.GetProperty("almacenDestinoId").GetString());
        Assert.Equal(3, enviado.GetProperty("version").GetInt32());
        Assert.EndsWith("T-000001", enviado.GetProperty("folio").GetString(), StringComparison.Ordinal);
        var lineasEnviadas = enviado.GetProperty("lineas").EnumerateArray().OrderBy(l => l.GetProperty("cantidadEnviada").GetDecimal()).ToList();
        Assert.Equal([2m, 4m], lineasEnviadas.Select(l => l.GetProperty("cantidadEnviada").GetDecimal()));
        Assert.Equal([m.Productos[1], m.Productos[0]], lineasEnviadas.Select(l => l.GetProperty("conceptoId").GetString()));
        Assert.All(lineasEnviadas, l => Assert.True(l.GetProperty("costoEnvio").GetDecimal() > 0));
        Assert.All(lineasEnviadas, l => Assert.Equal(0m, l.GetProperty("cantidadRecibida").GetDecimal()));
        var recibido = Assert.Single(await EventosAsync(e, "inv.traspaso.recibido")).Cuerpo;
        Assert.Equal("recibido", recibido.GetProperty("estado").GetString());
        var lineaDanada = Assert.Single(recibido.GetProperty("lineas").EnumerateArray(), l => l.GetProperty("cantidadDanada").GetDecimal() == 1m);
        Assert.Equal(3m, lineaDanada.GetProperty("cantidadRecibida").GetDecimal());

        // La foto coincide con las filas guardadas: mismas líneas, mismas cantidades y el costo con que salieron.
        Assert.Equal(
            await LeerAsync(e, $"SELECT BIN_TO_UUID(id), BIN_TO_UUID(concepto_id), cantidad_solicitada, cantidad_enviada, cantidad_recibida, cantidad_danada, cantidad_liberada, costo_envio FROM inv_traspaso_linea WHERE traspaso_id = UUID_TO_BIN('{m.Traspaso}') ORDER BY id"),
            recibido.GetProperty("lineas").EnumerateArray().Select(l => string.Join("|", Texto(l, "lineaId"), Texto(l, "conceptoId"), Texto(l, "cantidadSolicitada"), Texto(l, "cantidadEnviada"), Texto(l, "cantidadRecibida"), Texto(l, "cantidadDanada"), Texto(l, "cantidadLiberada"), Texto(l, "costoEnvio"))));

        // Ajuste: clase, almacén, motivo, quién lo autorizó y cada línea con su costo y el movimiento que produjo.
        var ajuste = (await EventosAsync(e, "inv.ajuste.autorizado")).Select(a => a.Cuerpo).Single(a => a.GetProperty("ajusteId").GetString() == m.Ajuste);
        Assert.Equal("autorizado", ajuste.GetProperty("estado").GetString());
        Assert.Equal("ajuste", ajuste.GetProperty("clase").GetString());
        Assert.Equal(m.Bodega, ajuste.GetProperty("almacenId").GetString());
        Assert.Equal(JsonValueKind.String, ajuste.GetProperty("motivoId").ValueKind);
        Assert.Equal(JsonValueKind.String, ajuste.GetProperty("autorizadoPor").ValueKind);
        Assert.Equal(
            await LeerAsync(e, $"SELECT BIN_TO_UUID(id), BIN_TO_UUID(concepto_id), sentido, cantidad, costo_unitario, BIN_TO_UUID(movimiento_id) FROM inv_ajuste_linea WHERE ajuste_id = UUID_TO_BIN('{m.Ajuste}') ORDER BY id"),
            ajuste.GetProperty("lineas").EnumerateArray().Select(l => string.Join("|", Texto(l, "lineaId"), Texto(l, "conceptoId"), Texto(l, "sentido"), Texto(l, "cantidad"), Texto(l, "costoUnitario"), Texto(l, "movimientoId"))));
        Assert.Equal(2, ajuste.GetProperty("lineas").GetArrayLength());
        Assert.All(ajuste.GetProperty("lineas").EnumerateArray(), l => Assert.Equal(JsonValueKind.String, l.GetProperty("movimientoId").ValueKind));

        // Conteo: cerrado con lo contado y la diferencia; autorizado con la resolución de cada línea y el ajuste que generó, que también viaja completo.
        var cerrado = Assert.Single(await EventosAsync(e, "inv.conteo.cerrado")).Cuerpo;
        Assert.Equal(m.Conteo, cerrado.GetProperty("conteoId").GetString());
        Assert.Equal("cerrado", cerrado.GetProperty("estado").GetString());
        Assert.Equal("completo", cerrado.GetProperty("tipo").GetString());
        var contada = Assert.Single(cerrado.GetProperty("lineas").EnumerateArray(), l => l.GetProperty("conceptoId").GetString() == m.Productos[2]);
        Assert.Equal(9m, contada.GetProperty("cantidadContada").GetDecimal());
        Assert.Equal(-2m, contada.GetProperty("diferencia").GetDecimal());
        Assert.Equal(JsonValueKind.Null, contada.GetProperty("resolucion").ValueKind);
        var autorizado = Assert.Single(await EventosAsync(e, "inv.conteo.autorizado")).Cuerpo;
        Assert.Equal("autorizado", autorizado.GetProperty("estado").GetString());
        Assert.Equal("autorizada", Assert.Single(autorizado.GetProperty("lineas").EnumerateArray(), l => l.GetProperty("conceptoId").GetString() == m.Productos[2]).GetProperty("resolucion").GetString());
        var ajusteDelConteo = (await EventosAsync(e, "inv.ajuste.autorizado")).Select(a => a.Cuerpo).Single(a => a.GetProperty("ajusteId").GetString() == autorizado.GetProperty("ajusteId").GetString());
        Assert.Equal(m.Conteo, ajusteDelConteo.GetProperty("conteoId").GetString());
        Assert.Equal(2m, Assert.Single(ajusteDelConteo.GetProperty("lineas").EnumerateArray()).GetProperty("cantidad").GetDecimal());

        // Ningún evento de INV lleva secretos.
        Assert.All(await EventosAsync(e, "inv.%"), ev => Assert.DoesNotMatch("(?i)contrasena|password|token|secreto|resumen_", ev.Texto));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_IT036_5_almacenes_ubicaciones_y_minimos_publican_el_registro_completo_con_su_version_en_cada_alta_y_cada_cambio()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin, "ALM-EV");
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", admin, new { nombre = "Almacén renombrado", version = 1 })).Estado);
        var zona = await e.PublicarAsync("/api/v1/inv/ubicaciones", admin, new { almacenId = almacen, nivel = "zona", clave = "Z1", nombre = "Zona uno" });
        Assert.True(zona.Estado == HttpStatusCode.Created, zona.Texto);
        var zonaId = zona.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/inv/ubicaciones/{zonaId}", admin, new { nombre = "Zona principal", version = 1 })).Estado);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "EVC-M");
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = producto, almacenId = almacen, minimo = 2, maximo = 20, puntoReorden = 5, ubicacionId = zonaId })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/inv/productos-almacen", admin, new { conceptoId = producto, almacenId = almacen, minimo = 3, version = 1 })).Estado);

        // Un rechazo (versión vieja) no publica nada.
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync($"/api/v1/inv/almacenes/{almacen}", admin, new { nombre = "Otra", version = 1 })).Codigo);

        var registrado = Assert.Single(await EventosAsync(e, "inv.almacen.registrado")).Cuerpo;
        Assert.Equal($"{almacen}|ALM-EV|Almacén ALM-EV|vendible|True|1", string.Join("|", Texto(registrado, "almacenId"), Texto(registrado, "clave"), Texto(registrado, "nombre"), Texto(registrado, "tipo"), Texto(registrado, "activo"), Texto(registrado, "version")));
        Assert.Equal(JsonValueKind.String, registrado.GetProperty("creadoEn").ValueKind);
        Assert.Equal(JsonValueKind.Null, registrado.GetProperty("actualizadoEn").ValueKind);
        var actualizado = Assert.Single(await EventosAsync(e, "inv.almacen.actualizado")).Cuerpo;
        Assert.Equal($"{almacen}|ALM-EV|Almacén renombrado|vendible|True|2", string.Join("|", Texto(actualizado, "almacenId"), Texto(actualizado, "clave"), Texto(actualizado, "nombre"), Texto(actualizado, "tipo"), Texto(actualizado, "activo"), Texto(actualizado, "version")));

        // El evento es la foto de la fila, también en la hora guardada.
        Assert.Equal(
            await LeerAsync(e, "SELECT nombre, version, DATE_FORMAT(actualizado_en, '%Y-%m-%dT%H:%i:%s.%f') FROM inv_almacen"),
            [$"{Texto(actualizado, "nombre")}|{Texto(actualizado, "version")}|{actualizado.GetProperty("actualizadoEn").GetDateTimeOffset().UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffff", System.Globalization.CultureInfo.InvariantCulture)}"]);

        var ubicada = Assert.Single(await EventosAsync(e, "inv.ubicacion.registrada")).Cuerpo;
        Assert.Equal($"{zonaId}|{almacen}|NULL|zona|Z1|Zona uno|True|1", string.Join("|", Texto(ubicada, "ubicacionId"), Texto(ubicada, "almacenId"), Texto(ubicada, "padreId"), Texto(ubicada, "nivel"), Texto(ubicada, "clave"), Texto(ubicada, "nombre"), Texto(ubicada, "activo"), Texto(ubicada, "version")));
        var reubicada = Assert.Single(await EventosAsync(e, "inv.ubicacion.actualizada")).Cuerpo;
        Assert.Equal("Zona principal|2", $"{Texto(reubicada, "nombre")}|{Texto(reubicada, "version")}");

        // Mínimos: el mismo evento en el alta y en el cambio, con el registro completo.
        var minimos = (await EventosAsync(e, "inv.producto_almacen.actualizado")).ToList();
        Assert.Equal(2, minimos.Count);
        Assert.Equal($"{producto}|{almacen}|2|20|5|{zonaId}|1", string.Join("|", Texto(minimos[0].Cuerpo, "conceptoId"), Texto(minimos[0].Cuerpo, "almacenId"), Texto(minimos[0].Cuerpo, "minimo"), Texto(minimos[0].Cuerpo, "maximo"), Texto(minimos[0].Cuerpo, "puntoReorden"), Texto(minimos[0].Cuerpo, "ubicacionId"), Texto(minimos[0].Cuerpo, "version")));
        Assert.Equal($"3|20|5|{zonaId}|2", string.Join("|", Texto(minimos[1].Cuerpo, "minimo"), Texto(minimos[1].Cuerpo, "maximo"), Texto(minimos[1].Cuerpo, "puntoReorden"), Texto(minimos[1].Cuerpo, "ubicacionId"), Texto(minimos[1].Cuerpo, "version")));
        Assert.Equal(minimos[0].Cuerpo.GetProperty("productoAlmacenId").GetString(), minimos[1].Cuerpo.GetProperty("productoAlmacenId").GetString());
        Assert.Equal(1, await e.ContarAsync("inv_producto_almacen", $"id = UUID_TO_BIN('{minimos[0].Cuerpo.GetProperty("productoAlmacenId").GetString()}') AND version = 2 AND minimo = 3"));

        // El almacén viaja antes que cualquier movimiento que lo cite.
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 5m, 2m)).EsCorrecto);
        var movimiento = Assert.Single(await EventosAsync(e, "inv.movimiento.registrado"));
        Assert.True(Assert.Single(await EventosAsync(e, "inv.almacen.registrado")).Secuencia < movimiento.Secuencia);
    }

    /// <summary>Conteo completo de un almacén: captura las cantidades dadas, lo cierra y otra persona autoriza las líneas de esos productos.</summary>
    private static async Task ContarYAjustarAsync(EscenarioDeSesion e, string contador, string autoriza, string almacen, IReadOnlyDictionary<string, (string Codigo, decimal Cantidad)> conteo)
    {
        var id = (await e.PublicarAsync("/api/v1/inv/conteos", contador, new { almacenId = almacen, tipo = "completo" })).Propiedad("id")!;
        var capturado = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", contador, new { lineas = conteo.Select(c => new { conceptoId = c.Key, cantidad = c.Value.Cantidad }).ToArray(), version = 1 });
        Assert.True(capturado.Estado == HttpStatusCode.OK, capturado.Texto);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", contador, new { version = 2 })).Estado);
        var cerrado = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", autoriza);
        var codigos = conteo.Values.Select(v => v.Codigo).ToHashSet(StringComparer.Ordinal);
        var lineas = cerrado.Cuerpo.GetProperty("lineas").EnumerateArray().Where(l => codigos.Contains(l.GetProperty("codigo").GetString()!)).Select(l => l.GetProperty("id").GetString()).ToArray();
        var aplicado = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", autoriza, new { lineaIds = lineas, motivo = "Diferencia de conteo", version = 3 });
        Assert.True(aplicado.Estado == HttpStatusCode.OK, aplicado.Texto);
    }

    /// <summary>
    /// IT-036, criterio 5, caso dirigido (SPEC-INV-001, BR-INV-008): salida autorizada que deja la existencia en negativo, regularización con una entrada a otro costo y ajustes por conteo.
    /// Existencia y promedio esperados paso a paso, calculados a mano en la prueba; los eventos dicen lo mismo y la reconstrucción con solo eventos coincide con la sucursal.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task CP_IT036_5_los_eventos_reconstruyen_negativo_regularizacion_a_otro_costo_y_ajustes_por_conteo_con_numeros_a_mano()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.NegativoAutorizar, PermisosDeInventarios.AjusteAutorizar], null);
        await e.NegativoPermitidoAsync(admin, true);
        var almacen = await e.AlmacenAsync(admin, "NEG1");
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "NEG-P");

        // Entrada 4 a 10 → existencia 4, promedio 10.
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 4m, 10m)).EsCorrecto);
        // Salida autorizada de 6 con solo 4 → existencia -2; la salida no cambia el promedio: 10.
        Assert.True((await LibroDeMovimientosPruebas.SalidaAutorizadaAsync(e, admin, autoriza, producto, almacen, 6m)).EsCorrecto);
        // Entrada 5 a 16 con existencia -2 (<= 0): el promedio vuelve a ser el costo de la entrada, 16, y no una mezcla con el 10 anterior. Existencia 3.
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 5m, 16m)).EsCorrecto);
        // Conteo: se cuenta 1 con 3 en el sistema → ajuste de -2. Existencia 1, promedio 16.
        await ContarYAjustarAsync(e, admin, autoriza, almacen, new Dictionary<string, (string, decimal)> { [producto] = ("NEG-P", 1m) });
        // Entrada 3 a 20 con existencia 1 a 16: (1 * 16 + 3 * 20) / 4 = 19. Existencia 4.
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 3m, 20m)).EsCorrecto);
        // Conteo: se cuentan 6 con 4 en el sistema → ajuste de +2 al promedio vigente: (4 * 19 + 2 * 19) / 6 = 19. Existencia 6.
        await ContarYAjustarAsync(e, admin, autoriza, almacen, new Dictionary<string, (string, decimal)> { [producto] = ("NEG-P", 6m) });

        var esperado = new (decimal Existencia, decimal Promedio)[]
        {
            (4m, 10m),
            (4m - 6m, 10m),
            (-2m + 5m, 16m),
            (3m - 2m, 16m),
            (1m + 3m, (1m * 16m + 3m * 20m) / 4m),
            (4m + 2m, (4m * 19m + 2m * 19m) / 6m),
        };
        var eventos = (await EventosAsync(e, "inv.movimiento.registrado")).ToList();
        Assert.Equal(esperado.Select(x => (x.Existencia, x.Promedio)), eventos.Select(ev => (ev.Cuerpo.GetProperty("existenciaResultante").GetDecimal(), ev.Cuerpo.GetProperty("costoPromedioResultante").GetDecimal())));
        Assert.Contains(eventos, ev => ev.Cuerpo.GetProperty("tipo").GetString() == "ajusteConteo");
        await ReconstruirAsync(e, eventos, 1);
    }

    /// <summary>Reconstruye existencias y costo promedio solo con los eventos de movimiento y los compara con los saldos y costos de la sucursal.</summary>
    private static async Task ReconstruirAsync(EscenarioDeSesion e, List<Evento> eventos, int productosEsperados)
    {
        // Reconstrucción solo con los eventos, en el orden de su secuencia.
        var existencias = new Dictionary<(string Concepto, string Almacen), decimal>();
        var pasos = new Dictionary<string, List<CalculoIndependiente.Paso>>();
        foreach (var ev in eventos)
        {
            var c = ev.Cuerpo;
            var llave = (c.GetProperty("conceptoId").GetString()!, c.GetProperty("almacenId").GetString()!);
            existencias[llave] = existencias.GetValueOrDefault(llave) + (c.GetProperty("sentido").GetInt32() * c.GetProperty("cantidad").GetDecimal());

            // La existencia que el evento dice que quedó es la que se acumula con los eventos anteriores.
            Assert.Equal(existencias[llave], c.GetProperty("existenciaResultante").GetDecimal());
            if (!pasos.TryGetValue(llave.Item1, out var lista))
            {
                pasos[llave.Item1] = lista = [];
            }

            lista.Add(new CalculoIndependiente.Paso(llave.Item2, c.GetProperty("sentido").GetInt32(), c.GetProperty("cantidad").GetDecimal(), c.GetProperty("costoUnitario").GetDecimal(), c.GetProperty("costoPromedioResultante").GetDecimal()));
        }

        // Existencias: iguales a los saldos de la sucursal, almacén por almacén, sin que sobre ni falte ninguno.
        var saldos = (await LeerAsync(e, "SELECT BIN_TO_UUID(concepto_id), BIN_TO_UUID(almacen_id), existencia FROM inv_saldo ORDER BY 1, 2")).ToList();
        Assert.Equal(saldos, existencias.OrderBy(x => x.Key.Concepto, StringComparer.Ordinal).ThenBy(x => x.Key.Almacen, StringComparer.Ordinal)
            .Select(x => $"{x.Key.Concepto}|{x.Key.Almacen}|{x.Value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}"));

        // Costo promedio: recalculado aparte (enteros, sin el código del servidor) con el costo y la cantidad de cada evento; coincide paso a paso y al final con la sucursal.
        var costos = (await LeerAsync(e, "SELECT BIN_TO_UUID(concepto_id), costo_promedio FROM inv_costo ORDER BY 1")).ToList();
        var reconstruidos = new List<string>();
        foreach (var (concepto, lista) in pasos.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var promedios = CalculoIndependiente.Reproducir(lista);
            // En todos los pasos: entradas, salidas, existencia negativa y su regularización, y ajustes por conteo.
            Assert.Equal(lista.Select(p => p.PromedioGuardado), promedios);
            reconstruidos.Add($"{concepto}|{promedios[^1].ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}");
        }

        Assert.Equal(costos, reconstruidos);
        Assert.Equal(productosEsperados, costos.Count);
    }

    /// <summary>
    /// IT-036, criterio 5, sobre una secuencia al azar con semilla fija: recepciones a costos distintos, ventas, devoluciones de cliente y a proveedor, correcciones a otro almacén
    /// y traspasos. Con solo los eventos, las existencias y el costo promedio son iguales a los de la sucursal.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_5_la_reconstruccion_con_solo_los_eventos_coincide_tras_una_secuencia_al_azar_con_semilla_fija()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.NegativoAutorizar], null);
        var unidad = await e.UnidadAsync(admin);
        var almacenes = new[] { await e.AlmacenAsync(admin, "AZ1"), await e.AlmacenAsync(admin, "AZ2") };
        var danados = await e.AlmacenAsync(admin, "AZD", "noVendible");
        await e.NegativoPermitidoAsync(admin, true);
        var productos = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            productos.Add(await e.ProductoAsync(admin, unidad, "AZE-" + i));
        }

        foreach (var p in productos)
        {
            foreach (var a in almacenes)
            {
                Assert.True((await e.EntradaAsync(admin, p, a, 30m, 5m + productos.IndexOf(p))).EsCorrecto);
            }
        }

        var azar = new Random(36_005);
        var vivos = new List<(Guid Id, int Sentido, string Producto)>();
        var traspasos = 0;
        for (var i = 0; i < 120; i++)
        {
            var producto = productos[azar.Next(productos.Count)];
            var almacen = almacenes[azar.Next(2)];
            var cantidad = azar.Next(1, 6);
            switch (azar.Next(8))
            {
                case 0:
                case 1:
                case 2:
                    var costo = azar.Next(1, 40) + (azar.Next(0, 10000) / 10000m);
                    var entrada = await e.EntradaAsync(admin, producto, almacen, cantidad, costo);
                    Assert.True(entrada.EsCorrecto);
                    vivos.Add((entrada.Valor[0].MovimientoId, 1, producto));
                    break;
                case 3:
                case 4:
                    // Una de cada tres sale por encima de lo que hay, con autorización: existencia negativa que luego cubren las entradas.
                    var excede = azar.Next(3) == 0 || await e.ExistenciaAsync(producto, almacen) < cantidad;
                    var salida = excede
                        ? await LibroDeMovimientosPruebas.SalidaAutorizadaAsync(e, admin, autoriza, producto, almacen, Math.Max(0m, await e.ExistenciaAsync(producto, almacen)) + cantidad)
                        : await e.SalidaAsync(admin, producto, almacen, cantidad);
                    if (salida.EsCorrecto)
                    {
                        vivos.Add((salida.Valor[0].MovimientoId, -1, producto));
                    }

                    break;
                case 5:
                case 6:
                    if (vivos.Count > 0)
                    {
                        var original = vivos[azar.Next(vivos.Count)];
                        var tipo = original.Sentido > 0 ? "salida_devolucion_proveedor" : "entrada_devolucion_cliente";
                        var otro = original.Sentido < 0 && azar.Next(2) == 0 ? Guid.Parse(danados) : (Guid?)null;
                        try
                        {
                            _ = await e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(original.Id, EscenarioInventarios.Linea("ven.devolucion_linea"), tipo, null, CancellationToken.None, otro));
                        }
                        catch (Plataforma.Core.Contratos.RequiereAutorizacionException)
                        {
                            // La devolución a proveedor que dejaría la existencia en negativo pide autorización: no entra a la secuencia.
                        }
                    }

                    break;
                default:
                    var origenT = almacenes[azar.Next(2)];
                    var destinoT = origenT == almacenes[0] ? almacenes[1] : almacenes[0];
                    var traspaso = await e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = origenT, almacenDestinoId = destinoT, lineas = new[] { new { conceptoId = producto, cantidad = 2 } } });
                    Assert.True(traspaso.Estado == HttpStatusCode.Created, traspaso.Texto);
                    var id = traspaso.Propiedad("id")!;
                    Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", autoriza, new { version = 1 })).Estado);
                    var enviado = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", admin, new { version = 2 });
                    if (enviado.Estado != HttpStatusCode.OK)
                    {
                        break;
                    }

                    var linea = enviado.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
                    var recibido = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", admin, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = 1, cantidadDanada = 1 } }, version = 3 });
                    Assert.True(recibido.Estado == HttpStatusCode.OK, recibido.Texto);
                    traspasos++;
                    break;
            }
        }

        // Ajustes por conteo con la existencia negativa o positiva que haya quedado.
        var codigos = productos.Select((p, i) => (Id: p, Codigo: "AZE-" + i)).ToList();
        var conteo = new Dictionary<string, (string, decimal)>();
        foreach (var (id, codigo) in codigos)
        {
            conteo[id] = (codigo, Math.Max(0m, await e.ExistenciaAsync(id, almacenes[0])) + 2m);
        }

        await ContarYAjustarAsync(e, admin, autoriza, almacenes[0], conteo);
        Assert.True(await e.ContarAsync("inv_movimiento", "tipo = 'ajuste_conteo'") >= 2, "La secuencia debe incluir ajustes por conteo.");
        Assert.True(await e.ContarAsync("inv_movimiento", "existencia_resultante < 0") >= 1, "La secuencia debe incluir existencia negativa.");
        Assert.True(traspasos >= 2, "La secuencia debe incluir traspasos: " + traspasos);
        var eventos = await EventosAsync(e, "inv.movimiento.registrado");
        Assert.Equal(await e.ContarAsync("inv_movimiento"), eventos.Count);
        Assert.True(await e.ContarAsync("inv_movimiento", "compensa_a_id IS NOT NULL") >= 5, "La secuencia debe incluir devoluciones y correcciones.");
        await ReconstruirAsync(e, eventos, 4);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_IT036_5_solicitar_autorizar_rechazar_y_cancelar_publican_su_evento_con_el_documento_completo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.AjusteAutorizar], null);
        var a1 = await e.AlmacenAsync(admin, "SOL1");
        var a2 = await e.AlmacenAsync(admin, "SOL2");
        var motivo = await e.MotivoAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "SOL-P");
        Assert.True((await e.EntradaAsync(admin, producto, a1, 10m, 3m)).EsCorrecto);

        var t1 = (await e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = a1, almacenDestinoId = a2, lineas = new[] { new { conceptoId = producto, cantidad = 1 } } })).Propiedad("id")!;
        var t2 = (await e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = a1, almacenDestinoId = a2, lineas = new[] { new { conceptoId = producto, cantidad = 1 } } })).Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/traspasos/{t1}/autorizar", autoriza, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/traspasos/{t2}/rechazar", autoriza, new { version = 1, motivo = "No procede" })).Estado);
        Assert.Equal(2, (await EventosAsync(e, "inv.traspaso.solicitado")).Count);
        var autorizado = Assert.Single(await EventosAsync(e, "inv.traspaso.autorizado")).Cuerpo;
        Assert.Equal($"{t1}|autorizado|2", $"{Texto(autorizado, "traspasoId")}|{Texto(autorizado, "estado")}|{Texto(autorizado, "version")}");
        Assert.Single(autorizado.GetProperty("lineas").EnumerateArray());
        var rechazado = Assert.Single(await EventosAsync(e, "inv.traspaso.rechazado")).Cuerpo;
        Assert.Equal($"{t2}|rechazado|No procede", $"{Texto(rechazado, "traspasoId")}|{Texto(rechazado, "estado")}|{Texto(rechazado, "rechazoMotivo")}");

        var aj = await e.PublicarAsync("/api/v1/inv/ajustes", admin, new { clase = "ajuste", almacenId = a1, motivoId = motivo, lineas = new object[] { new { conceptoId = producto, sentido = -1, cantidad = 1 } } });
        Assert.True(aj.Estado == HttpStatusCode.Created, aj.Texto);
        if (aj.Propiedad("estado") == "solicitado")
        {
            var rech = await e.PublicarAsync($"/api/v1/inv/ajustes/{aj.Propiedad("id")}/rechazar", autoriza, new { version = 1, motivo = "No procede" });
            Assert.True(rech.Estado == HttpStatusCode.OK, rech.Texto);
            var rechazadoA = Assert.Single(await EventosAsync(e, "inv.ajuste.rechazado")).Cuerpo;
            Assert.Equal("rechazado", rechazadoA.GetProperty("estado").GetString());
            Assert.Single(rechazadoA.GetProperty("lineas").EnumerateArray());
        }

        Assert.Single(await EventosAsync(e, "inv.ajuste.solicitado"));

        var conteo = await e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = a1, tipo = "completo" });
        Assert.True(conteo.Estado == HttpStatusCode.Created, conteo.Texto);
        var cancelado = await e.PublicarAsync($"/api/v1/inv/conteos/{conteo.Propiedad("id")}/cancelar", admin, new { version = 1, motivo = "Se cuenta otro día" });
        Assert.True(cancelado.Estado == HttpStatusCode.OK, cancelado.Texto);
        var evento = Assert.Single(await EventosAsync(e, "inv.conteo.cancelado")).Cuerpo;
        Assert.Equal($"{conteo.Propiedad("id")}|cancelado|Se cuenta otro día", $"{Texto(evento, "conteoId")}|{Texto(evento, "estado")}|{Texto(evento, "cancelacionMotivo")}");
    }
}

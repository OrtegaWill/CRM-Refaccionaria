using System.Net;
using System.Text;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-343 (hallazgos H2 y H3 del 2026-12-05). H2: el costo de referencia es sin impuesto, así que en una lista con impuesto incluido se compara el
/// precio sin impuesto, <c>importe × 100 ÷ (100 + Σ tasas activas del concepto)</c> (DEC-116 punto 3, BR-CORE-004, DEC-204). H3: la forma de una lista
/// con precios no cambia, porque reinterpretaría también los precios pasados (SPEC-CAT-001 §6.1, BR-CAT-007). Cifras ficticias.
/// </summary>
public sealed class CostoSinImpuestoYFormaDeListaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Margen = "cat.precio.bajo_el_margen_minimo";
    private const string FormaFija = "cat.lista.impuesto_no_modificable";

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static async Task<string> ImpuestoAsync(EscenarioDeSesion e, string token, string clave, decimal tasa)
    {
        var r = await e.PublicarAsync("/api/v1/cat/impuestos", token, new { clave, nombre = "Impuesto " + clave, tasa });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    /// <summary>Concepto con costo 90, un impuesto activo del 16 % y otro del 8 % ya desactivado, que no cuenta.</summary>
    private static async Task<string> ConceptoConImpuestoAsync(EscenarioDeSesion e, string token, string unidad, string codigo)
    {
        var activo = await ImpuestoAsync(e, token, "A-" + codigo, 16m);
        var apagado = await ImpuestoAsync(e, token, "B-" + codigo, 8m);
        var r = await e.ConceptoAsync(token, unidad, codigo, costo: 90m, extra: new { impuestoIds = new[] { activo, apagado } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var baja = await e.ReemplazarAsync($"/api/v1/cat/impuestos/{apagado}", token, new { activo = false, version = 1 });
        Assert.True(baja.Estado == HttpStatusCode.OK, baja.Texto);
        return r.Propiedad("id")!;
    }

    private static async Task<string> ListaDesglosadaAsync(EscenarioDeSesion e, string token, string clave)
    {
        var r = await e.PublicarAsync("/api/v1/cat/listas-precio", token, new { clave, nombre = "Lista " + clave, impuestoIncluido = false });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static async Task MargenMinimoAsync(EscenarioDeSesion e, string token, string concepto)
    {
        var r = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", token, new { conceptoId = concepto, porcentaje = 20 });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    private static List<string?> Advertencias(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("advertencias").EnumerateArray().Select(a => a.GetProperty("codigo").GetString())];

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_un_precio_con_impuesto_incluido_se_compara_sin_impuesto_contra_el_costo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await ConceptoConImpuestoAsync(e, admin, unidad, "NETO-1");
        var incluida = await e.ListaAsync(admin);
        var desglosada = await ListaDesglosadaAsync(e, admin, "DESG");
        var igualAlCosto = await e.ListaAsync(admin, "IGUAL");

        var bajo = await e.PrecioAsync(admin, concepto, incluida, 100m); // 86.21 sin impuesto
        var exacto = await e.PrecioAsync(admin, concepto, igualAlCosto, 104.40m); // 90.00: igual al costo, no está por debajo
        var sinImpuesto = await e.PrecioAsync(admin, concepto, desglosada, 100m); // en la desglosada el importe ya es la base

        Assert.True(bajo.Estado == HttpStatusCode.PreconditionRequired, bajo.Texto);
        Assert.True(exacto.Estado == HttpStatusCode.Created, exacto.Texto);
        Assert.True(sinImpuesto.Estado == HttpStatusCode.Created, sinImpuesto.Texto);
        Assert.DoesNotContain("cat.precio.bajo_el_costo", Advertencias(exacto));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_con_varias_tasas_activas_el_precio_se_compara_sin_la_suma()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var impuestos = new[] { await ImpuestoAsync(e, admin, "SUMA-16", 16m), await ImpuestoAsync(e, admin, "SUMA-8", 8m) };
        var concepto = await e.ConceptoAsync(admin, unidad, "SUMA-1", costo: 90m, extra: new { impuestoIds = impuestos });
        Assert.True(concepto.Estado == HttpStatusCode.Created, concepto.Texto);
        var lista = await e.ListaAsync(admin);

        // 90 × 1.24 = 111.60. Con una sola de las dos tasas, 111.59 todavía parecería estar sobre el costo.
        var bajo = await e.PrecioAsync(admin, concepto.Propiedad("id")!, lista, 111.59m);
        var exacto = await e.PrecioAsync(admin, concepto.Propiedad("id")!, lista, 111.60m);

        Assert.True(bajo.Estado == HttpStatusCode.PreconditionRequired, bajo.Texto);
        Assert.True(exacto.Estado == HttpStatusCode.Created, exacto.Texto);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_3_el_margen_minimo_se_advierte_sobre_el_precio_sin_impuesto()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await ConceptoConImpuestoAsync(e, admin, unidad, "NETO-2");
        await MargenMinimoAsync(e, admin, concepto);
        var incluida = await e.ListaAsync(admin);
        var holgada = await e.ListaAsync(admin, "HOLGADA");

        var corto = await e.PrecioAsync(admin, concepto, incluida, 116m); // neto 100: margen 10 %, no 22.4 %
        var suficiente = await e.PrecioAsync(admin, concepto, holgada, 145m); // neto 125: margen 28 %

        Assert.True(corto.Estado == HttpStatusCode.Created, corto.Texto);
        Assert.Contains(Margen, Advertencias(corto));
        Assert.True(suficiente.Estado == HttpStatusCode.Created, suficiente.Texto);
        Assert.DoesNotContain(Margen, Advertencias(suficiente));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(-30, "por debajo del costo")] // 130 → 100: neto 86.21
    [InlineData(-14, "margen mínimo")] // 130 → 116: neto 100, margen 10 %
    public async Task BR_CORE_004_el_cambio_masivo_compara_sin_impuesto(int ajuste, string esperado)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await ConceptoConImpuestoAsync(e, admin, unidad, "NETO-3");
        await MargenMinimoAsync(e, admin, concepto);
        var lista = await e.ListaAsync(admin);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 130m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Dictionary<string, object?> Cuerpo(bool simular, string? huella) => new()
        {
            ["listaPrecioId"] = lista,
            ["alcance"] = new { conceptoIds = new[] { concepto } },
            ["ajuste"] = new { tipo = "importe", valor = ajuste },
            ["motivo"] = "Prueba",
            ["simular"] = simular,
            ["huella"] = huella,
        };

        var simulado = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(true, null));

        Assert.True(simulado.Estado == HttpStatusCode.OK, simulado.Texto);
        var advertencia = Assert.Single(simulado.Cuerpo.GetProperty("advertencias").EnumerateArray().ToList());
        Assert.Contains(esperado, advertencia.GetProperty("mensaje").GetString(), StringComparison.Ordinal);
        var aplicado = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(false, simulado.Propiedad("huella")));
        Assert.True(aplicado.Estado == (ajuste == -30 ? HttpStatusCode.PreconditionRequired : HttpStatusCode.OK), aplicado.Texto);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_004_la_importacion_compara_sin_impuesto()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        _ = await ConceptoConImpuestoAsync(e, admin, unidad, "NETO-4");
        _ = await e.ListaAsync(admin);
        _ = await ListaDesglosadaAsync(e, admin, "DESG");

        var bajo = await SimularAsync(e, admin, "codigo,lista,precio\nNETO-4,MOSTRADOR,100\n");
        var exacto = await SimularAsync(e, admin, "codigo,lista,precio\nNETO-4,MOSTRADOR,104.40\n");
        var desglosada = await SimularAsync(e, admin, "codigo,lista,precio\nNETO-4,DESG,100\n");

        Assert.Contains("cat.precio.requiere_autorizacion", bajo.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("cat.precio.requiere_autorizacion", exacto.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("cat.precio.requiere_autorizacion", desglosada.Texto, StringComparison.Ordinal);
    }

    private static async Task<RespuestaHttp> SimularAsync(EscenarioDeSesion e, string token, string csv)
    {
        var r = await ImportarAsync(e, token, csv, null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r;
    }

    /// <summary>Sin huella simula; con la huella de la simulación, aplica.</summary>
    private static async Task<RespuestaHttp> ImportarAsync(EscenarioDeSesion e, string token, string csv, string? huella)
    {
        using var contenido = new MultipartFormDataContent();
        contenido.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "archivo", "precios.csv");
        contenido.Add(new StringContent(huella is null ? "true" : "false"), "simular");
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cat/importaciones") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, System.Text.Json.JsonElement.Parse(texto), respuesta);
    }

    [Theory(Timeout = 120_000)]
    [InlineData(false)] // precio vigente
    [InlineData(true)] // solo un precio programado y cancelado: la fila sigue en la historia
    public async Task BR_CAT_007_la_forma_de_una_lista_con_precios_no_cambia(bool cancelado)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "FORMA-1");
        var lista = await ListaDesglosadaAsync(e, admin, "DESG");
        var precio = await e.PrecioAsync(admin, concepto, lista, 100m, cancelado ? e.Reloj.Ahora.AddDays(1) : null);
        Assert.True(precio.Estado == HttpStatusCode.Created, precio.Texto);
        if (cancelado)
        {
            var id = precio.Cuerpo.GetProperty("precio").GetProperty("id").GetString();
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/cat/precios/{id}/cancelar", admin, new { motivo = "Prueba" })).Estado);
        }

        var cambio = await e.ReemplazarAsync($"/api/v1/cat/listas-precio/{lista}", admin, new { impuestoIncluido = true, nombre = "Otro nombre", version = 1 });

        Assert.True(cambio.Estado == HttpStatusCode.UnprocessableEntity, cambio.Texto);
        Assert.Equal(FormaFija, cambio.Codigo);
        var leida = await e.ObtenerAsync($"/api/v1/cat/listas-precio/{lista}", admin);
        Assert.False(leida.Cuerpo.GetProperty("impuestoIncluido").GetBoolean());
        Assert.Equal(("Lista DESG", 1), (leida.Cuerpo.GetProperty("nombre").GetString(), leida.Cuerpo.GetProperty("version").GetInt32()));
        var precios = await e.ObtenerAsync($"/api/v1/cat/precios?listaPrecioId={lista}", admin);
        Assert.False(precios.Cuerpo.GetProperty("datos")[0].GetProperty("impuestoIncluido").GetBoolean());

        // Repetir la forma que ya tiene no es un cambio: lo demás se sigue editando.
        var mismaForma = await e.ReemplazarAsync($"/api/v1/cat/listas-precio/{lista}", admin, new { impuestoIncluido = false, nombre = "Otro nombre", version = 1 });
        Assert.True(mismaForma.Estado == HttpStatusCode.OK, mismaForma.Texto);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_007_una_lista_sin_precios_si_cambia_de_forma()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var lista = await ListaDesglosadaAsync(e, admin, "VACIA");

        var cambio = await e.ReemplazarAsync($"/api/v1/cat/listas-precio/{lista}", admin, new { impuestoIncluido = true, version = 1 });

        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        Assert.True(cambio.Cuerpo.GetProperty("impuestoIncluido").GetBoolean());
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_007_un_precio_que_coincide_con_el_cambio_de_forma_espera_y_se_juzga_con_la_forma_nueva()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await ConceptoConImpuestoAsync(e, admin, unidad, "NETO-5");
        var lista = await ListaDesglosadaAsync(e, admin, "CARRERA");
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        await using (var comando = conexion.CreateCommand())
        {
            comando.Transaction = transaccion;
            comando.CommandText = "UPDATE cat_lista_precio SET incluye_impuesto = 1 WHERE id = UUID_TO_BIN(@id)";
            _ = comando.Parameters.AddWithValue("@id", lista);
            Assert.Equal(1, await comando.ExecuteNonQueryAsync());
        }

        // Como desglosada, 100 estaría sobre el costo; como incluida (lo que se está confirmando) queda debajo.
        var peticion = e.PrecioAsync(admin, concepto, lista, 100m);
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(peticion.IsCompleted);
        await transaccion.CommitAsync();
        var r = await peticion;

        Assert.True(r.Estado == HttpStatusCode.PreconditionRequired, r.Texto);
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_007_una_importacion_que_coincide_con_el_cambio_de_forma_espera_y_valida_con_la_forma_nueva()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        _ = await ConceptoConImpuestoAsync(e, admin, unidad, "NETO-6");
        var lista = await ListaDesglosadaAsync(e, admin, "CARRERA");
        const string Csv = "codigo,lista,precio\nNETO-6,CARRERA,100\n";
        var huella = (await SimularAsync(e, admin, Csv)).Propiedad("huella");
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        Assert.Equal(1, await EjecutarAsync(conexion, transaccion, "UPDATE cat_lista_precio SET incluye_impuesto = 1 WHERE id = UUID_TO_BIN(@id)", lista));

        var peticion = ImportarAsync(e, admin, Csv, huella);
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(peticion.IsCompleted);
        await transaccion.CommitAsync();
        var r = await peticion;

        // La validación juzga con la forma que quedó: la fila se rechaza como tal, no a medio aplicar.
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("cat.importacion.con_errores", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_343_el_cambio_masivo_toma_la_lista_antes_que_los_precios()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "ORDEN-1");
        var lista = await e.ListaAsync(admin);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 100m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Dictionary<string, object?> Cuerpo(bool simular, string? huella) => new()
        {
            ["listaPrecioId"] = lista,
            ["alcance"] = new { conceptoIds = new[] { concepto } },
            ["ajuste"] = new { tipo = "importe", valor = 10 },
            ["motivo"] = "Prueba",
            ["simular"] = simular,
            ["huella"] = huella,
        };
        var simulado = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(true, null));
        Assert.True(simulado.Estado == HttpStatusCode.OK, simulado.Texto);
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        _ = await EjecutarAsync(conexion, transaccion, "SELECT id FROM cat_lista_precio WHERE id = UUID_TO_BIN(@id) FOR UPDATE", lista);

        var peticion = e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(false, simulado.Propiedad("huella")));
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(peticion.IsCompleted);
        // Mientras espera la lista no retiene ningún precio: con NOWAIT, un precio retenido fallaría de inmediato.
        _ = await EjecutarAsync(conexion, transaccion, "SELECT id FROM cat_precio WHERE lista_precio_id = UUID_TO_BIN(@id) FOR UPDATE NOWAIT", lista);
        await transaccion.CommitAsync();
        var r = await peticion;

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_343_cancelar_un_precio_no_bloquea_la_lista()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "ORDEN-2");
        var lista = await e.ListaAsync(admin);
        var precio = await e.PrecioAsync(admin, concepto, lista, 100m, e.Reloj.Ahora.AddDays(1));
        Assert.True(precio.Estado == HttpStatusCode.Created, precio.Texto);
        var id = precio.Cuerpo.GetProperty("precio").GetProperty("id").GetString();
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        // Así tiene la lista quien está definiendo un precio; si cancelar la pidiera exclusiva, los dos se esperarían entre sí.
        _ = await EjecutarAsync(conexion, transaccion, "SELECT id FROM cat_lista_precio WHERE id = UUID_TO_BIN(@id) FOR SHARE", lista);

        var peticion = e.PublicarAsync($"/api/v1/cat/precios/{id}/cancelar", admin, new { motivo = "Prueba" });
        var terminada = await Task.WhenAny(peticion, Task.Delay(TimeSpan.FromSeconds(15))) == peticion;
        await transaccion.CommitAsync();
        var r = await peticion;

        Assert.True(terminada, "Cancelar esperó la fila de la lista.");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    private static async Task<int> EjecutarAsync(MySqlConnector.MySqlConnection conexion, MySqlConnector.MySqlTransaction transaccion, string texto, string id)
    {
        await using var comando = conexion.CreateCommand();
        comando.Transaction = transaccion;
#pragma warning disable CA2100 // Sentencias literales de esta clase.
        comando.CommandText = texto;
#pragma warning restore CA2100
        _ = comando.Parameters.AddWithValue("@id", id);
        return await comando.ExecuteNonQueryAsync();
    }
}

using System.Net;
using System.Text;
using MySqlConnector;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Existencias de apertura (SPEC-INV-001 §5.1, DEC-122 punto 2, DEC-129 punto 5): simulación obligatoria con huella, todo o nada, solo a productos sin movimientos, costo solo con su permiso.</summary>
public sealed class AperturaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    private static async Task<RespuestaHttp> CargarAsync(EscenarioDeSesion e, string token, byte[] bytes, string almacen, bool simular, string? huella = null)
    {
        using var contenido = new MultipartFormDataContent
        {
            { new ByteArrayContent(bytes), "archivo", "inicial.csv" },
            { new StringContent(almacen), "almacenId" },
            { new StringContent(simular ? "true" : "false"), "simular" },
        };
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inv/aperturas") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? System.Text.Json.JsonElement.Parse(texto) : null, respuesta);
    }

    private static byte[] Csv(params string[] filas) => Encoding.UTF8.GetBytes("codigo,cantidad,costo_unitario\r\n" + string.Join("\r\n", filas) + "\r\n");

    private static async Task<(string Admin, string Almacen, string Unidad)> BaseAsync(EscenarioDeSesion e)
    {
        var admin = await e.AdminAsync();
        return (admin, await e.AlmacenAsync(admin), await e.UnidadAsync(admin));
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_INV_007_la_plantilla_es_un_CSV_con_BOM_solo_con_los_encabezados()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/v1/inv/aperturas/plantilla");
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + admin);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var bytes = await respuesta.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("text/csv", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("codigo,cantidad,costo_unitario\r\n", Encoding.UTF8.GetString(bytes[3..]));
        var lector = await e.UsuarioAsync("lector", PermisosDeInventarios.ExistenciaConsultar);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/inv/aperturas/plantilla", lector)).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task FR_INV_007_aplicar_exige_la_huella_de_la_simulacion_y_aplica_todo_en_una_transaccion()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        _ = await e.ProductoAsync(admin, unidad, "INI-1");
        _ = await e.ProductoAsync(admin, unidad, "INI-2");
        var archivo = Csv("INI-1,10,12.5", "INI-2,4,3");

        var simulada = await CargarAsync(e, admin, archivo, almacen, true);
        Assert.Equal(HttpStatusCode.Created, simulada.Estado);
        Assert.Equal("simulada", simulada.Propiedad("estado"));
        Assert.Equal(2, simulada.Cuerpo.GetProperty("filasCorrectas").GetInt32());
        Assert.Equal(0, simulada.Cuerpo.GetProperty("movimientosCreados").GetInt32());
        var huella = simulada.Propiedad("huella")!;
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));

        Assert.Equal("inv.apertura.simulacion_requerida", (await CargarAsync(e, admin, archivo, almacen, false)).Codigo);
        Assert.Equal("inv.apertura.simulacion_obsoleta", (await CargarAsync(e, admin, archivo, almacen, false, "huella-que-no-es")).Codigo);
        Assert.Equal("inv.apertura.simulacion_obsoleta", (await CargarAsync(e, admin, Csv("INI-1,11,12.5", "INI-2,4,3"), almacen, false, huella)).Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));

        var aplicada = await CargarAsync(e, admin, archivo, almacen, false, huella);
        Assert.Equal(HttpStatusCode.Created, aplicada.Estado);
        Assert.Equal("aplicada", aplicada.Propiedad("estado"));
        Assert.Equal(2, aplicada.Cuerpo.GetProperty("movimientosCreados").GetInt32());
        Assert.Equal(2, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_apertura' AND origen_tipo = 'inv.apertura'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_apertura' AND accion = 'aplicar'"));
        Assert.Equal(12.5m, await e.CostoAsync((await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM cat_concepto WHERE codigo = 'INI-1'"))));
        Assert.Equal(10m, await e.ExistenciaAsync(await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM cat_concepto WHERE codigo = 'INI-1'"), almacen));

        // Después de aplicar, esos productos ya tienen movimientos: simular de nuevo marca el error.
        var otra = await CargarAsync(e, admin, archivo, almacen, true);
        Assert.Equal(2, otra.Cuerpo.GetProperty("filasConError").GetInt32());
        Assert.Equal("inv.apertura.concepto_con_movimientos", otra.Cuerpo.GetProperty("errores")[0].GetProperty("codigo").GetString());
        Assert.Equal("inv.apertura.simulacion_obsoleta", (await CargarAsync(e, admin, archivo, almacen, false, huella)).Codigo);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task FR_INV_007_con_errores_no_aplica_nada_y_cada_fila_dice_su_columna_y_su_codigo()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        _ = await e.ProductoAsync(admin, unidad, "OK-1");
        _ = await e.ConceptoOkAsync(admin, await e.UnidadAsync(admin, "SRV"), "SERV-1", tipo: "servicio");
        var archivo = Csv("OK-1,5,9", "NO-EXISTE,1,1", "SERV-1,1,1", "OK-1,2,2", "OK-1,0,1");

        var simulada = await CargarAsync(e, admin, archivo, almacen, true);

        Assert.Equal(1, simulada.Cuerpo.GetProperty("filasCorrectas").GetInt32());
        Assert.Equal(4, simulada.Cuerpo.GetProperty("filasConError").GetInt32());
        var errores = simulada.Cuerpo.GetProperty("errores").EnumerateArray().Select(x => (x.GetProperty("fila").GetInt32(), x.GetProperty("codigo").GetString())).ToList();
        Assert.Contains((3, "core.no_existe"), errores);
        Assert.Contains((4, "BR-CAT-005"), errores);
        Assert.Contains((5, "core.datos_invalidos"), errores);
        Assert.Contains((6, "core.datos_invalidos"), errores);

        var aplicar = await CargarAsync(e, admin, archivo, almacen, false, simulada.Propiedad("huella"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, aplicar.Estado);
        Assert.Equal("inv.apertura.con_errores", aplicar.Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));

        var sinCosto = await CargarAsync(e, admin, Csv("OK-1,5,"), almacen, true);
        Assert.Equal("inv.movimiento.costo_requerido", sinCosto.Cuerpo.GetProperty("errores")[0].GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_006_el_archivo_acepta_windows_1252_el_limite_de_filas_y_el_costo_exige_su_permiso()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        _ = await e.ProductoAsync(admin, unidad, "AÑO-1");
        var ansi = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("codigo;cantidad;costo_unitario\r\nAÑO-1;3;7,5\r\n");
        var simulada = await CargarAsync(e, admin, ansi, almacen, true);
        Assert.Equal(HttpStatusCode.Created, simulada.Estado);
        Assert.Equal(1, simulada.Cuerpo.GetProperty("filasConError").GetInt32());

        var punto = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("codigo;cantidad;costo_unitario\r\nAÑO-1;3;7.5\r\n");
        Assert.Equal(0, (await CargarAsync(e, admin, punto, almacen, true)).Cuerpo.GetProperty("filasConError").GetInt32());

        var grande = Csv([.. Enumerable.Range(0, 5001).Select(i => $"X-{i},1,1")]);
        var exceso = await CargarAsync(e, admin, grande, almacen, true);
        Assert.Equal("inv.apertura.archivo_no_valido", exceso.Codigo);
        Assert.Equal("inv.apertura.archivo_no_valido", (await CargarAsync(e, admin, Encoding.UTF8.GetBytes("a,b\r\n1,2\r\n"), almacen, true)).Codigo);

        var sinCosto = await e.UsuarioConLimiteAsync("bodega", [PermisosDeInventarios.MovimientoRegistrar, PermisosDeInventarios.ExistenciaConsultar], null);
        Assert.Equal(HttpStatusCode.Forbidden, (await CargarAsync(e, sinCosto, punto, almacen, true)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await CargarAsync(e, admin, punto, Guid.NewGuid().ToString(), true)).Estado);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_INV_007_la_apertura_tambien_entra_por_lineas_en_json()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var p = await e.ProductoAsync(admin, unidad, "JSON-1");
        var cuerpo = new { almacenId = almacen, simular = true, lineas = new[] { new { conceptoId = p, cantidad = 6, costoUnitario = 2.5 } } };

        var simulada = await e.PublicarAsync("/api/v1/inv/aperturas", admin, cuerpo);
        Assert.Equal(HttpStatusCode.Created, simulada.Estado);
        var aplicada = await e.PublicarAsync("/api/v1/inv/aperturas", admin, new { almacenId = almacen, simular = false, huella = simulada.Propiedad("huella"), lineas = cuerpo.lineas });
        Assert.Equal("aplicada", aplicada.Propiedad("estado"));
        Assert.Equal(6m, await e.ExistenciaAsync(p, almacen));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.PublicarAsync("/api/v1/inv/aperturas", admin, new { almacenId = almacen, lineas = cuerpo.lineas })).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AP_1_dos_aperturas_simultaneas_del_mismo_producto_y_almacen_no_duplican_la_existencia()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var p = await e.ProductoAsync(admin, unidad, "DOS-1");
        var lineas = new[] { new { conceptoId = p, cantidad = 6, costoUnitario = 2.5 } };
        var huella = (await e.PublicarAsync("/api/v1/inv/aperturas", admin, new { almacenId = almacen, simular = true, lineas })).Propiedad("huella");
        var aplicar = new { almacenId = almacen, simular = false, huella, lineas };
        Task<RespuestaHttp[]> ambas;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();
            await using (var cmd = new MySqlCommand($"SELECT id FROM inv_almacen WHERE id = UUID_TO_BIN('{almacen}') FOR UPDATE", conexion, tx))
            {
                _ = await cmd.ExecuteScalarAsync();
            }

            // Las dos validan sin movimientos y quedan esperando el almacén.
            ambas = Task.WhenAll(e.PublicarAsync("/api/v1/inv/aperturas", admin, aplicar), e.PublicarAsync("/api/v1/inv/aperturas", admin, aplicar));
            await Task.Delay(2000);
            Assert.False(ambas.IsCompleted, "Las dos cargas deben esperar el bloqueo del almacén.");
            await tx.CommitAsync();
        }

        var respuestas = await ambas.WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Created);
        Assert.Equal("inv.apertura.concepto_con_movimientos", respuestas.Single(r => r.Estado != HttpStatusCode.Created).Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(6m, await e.ExistenciaAsync(p, almacen));
    }

    [Fact(Timeout = 120_000)]
    public async Task AP_2_una_fila_con_celdas_de_mas_es_un_error_y_las_celdas_vacias_no()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        _ = await e.ProductoAsync(admin, unidad, "SOB-1");
        _ = await e.ProductoAsync(admin, unidad, "SOB-2");
        var archivo = Csv("SOB-1,3,1,250", "SOB-2,2,5,,");

        var simulada = await CargarAsync(e, admin, archivo, almacen, true);

        Assert.Equal(1, simulada.Cuerpo.GetProperty("filasConError").GetInt32());
        var error = Assert.Single(simulada.Cuerpo.GetProperty("errores").EnumerateArray());
        Assert.Equal(2, error.GetProperty("fila").GetInt32());
        Assert.Equal("inv.apertura.con_errores", (await CargarAsync(e, admin, archivo, almacen, false, simulada.Propiedad("huella"))).Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
    }
}

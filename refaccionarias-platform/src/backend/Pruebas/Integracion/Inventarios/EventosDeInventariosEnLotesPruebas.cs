using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Errores;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion.Sincronizacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-876 (DEC-318, Q-006 y Q-011; SPEC-SYN-002 §7.3 y §8.1; BR-INV-001; regla dura 11): un conteo o un ajuste cuyo evento pasa del tope sale en lotes: el evento principal con las primeras
/// líneas y complementarios «…lote» con el resto, con <c>lote</c>, <c>lotes</c> y <c>lineasTotales</c>. Lo de esta clase no necesita base: parte cuerpos y filas con literales propios (L4),
/// con el tamaño real de una línea de conteo (unos 450 bytes la fila) y con 2,300 y 6,000 líneas. Datos ficticios.
/// </summary>
public sealed class PartirEventosDeInventariosEnLotesPruebas
{
    private const string Conteo = "11111111-1111-4111-8111-111111111111";
    private const string Ajuste = "22222222-2222-4222-8222-222222222222";

    private static string Id(int n) => new Guid(n, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]).ToString();

    /// <summary>Un conteo con n líneas: cuerpo (foto del documento) y filas completas, como los publica la sucursal.</summary>
    private static (JsonObject Cuerpo, JsonObject Filas) ConteoDe(int n)
    {
        var lineas = new JsonArray();
        var filas = new JsonArray();
        for (var i = 1; i <= n; i++)
        {
            lineas.Add(new JsonObject
            {
                ["lineaId"] = Id(i),
                ["conceptoId"] = Id(100_000 + i),
                ["ubicacionId"] = null,
                ["cantidadContada"] = 5.0000m,
                ["noContado"] = false,
                ["existenciaFoto"] = 4.0000m,
                ["movimientosDurante"] = 0.0000m,
                ["diferencia"] = 1.0000m,
                ["contadoPor"] = new JsonObject { ["usuarioId"] = Id(7), ["terminal"] = "caja-1" },
                ["resolucion"] = null,
                ["creadoEn"] = "2026-12-24T10:00:00.000+00:00",
                ["actualizadoEn"] = "2026-12-24T10:05:00.000+00:00",
            });
            filas.Add(new JsonObject
            {
                ["id"] = Id(i),
                ["conteo_id"] = Conteo,
                ["concepto_id"] = Id(100_000 + i),
                ["ubicacion_id"] = null,
                ["cantidad_contada"] = 5.0000m,
                ["no_contado"] = 0,
                ["existencia_foto"] = 4.0000m,
                ["movimientos_durante"] = 0.0000m,
                ["diferencia"] = 1.0000m,
                ["contado_por"] = "{\"usuarioId\":\"" + Id(7) + "\",\"terminal\":\"caja-1\"}",
                ["resolucion"] = null,
                ["creado_en"] = "2026-12-24T10:00:00.000+00:00",
                ["actualizado_en"] = "2026-12-24T10:05:00.000+00:00",
            });
        }

        var cuerpo = new JsonObject { ["conteoId"] = Conteo, ["folio"] = "CNT-1", ["estado"] = "cerrado", ["version"] = 3, ["lineas"] = lineas };
        var cabecera = new JsonObject { ["id"] = Conteo, ["folio"] = "CNT-1", ["estado"] = "cerrado", ["version"] = 3 };
        return (cuerpo, new JsonObject { ["inv_conteo"] = new JsonArray(cabecera), ["inv_conteo_linea"] = filas });
    }

    private static (JsonObject Cuerpo, JsonObject Filas) AjusteDe(int n)
    {
        var lineas = new JsonArray();
        var filas = new JsonArray();
        for (var i = 1; i <= n; i++)
        {
            lineas.Add(new JsonObject { ["lineaId"] = Id(i), ["conceptoId"] = Id(100_000 + i), ["sentido"] = 1, ["cantidad"] = 2.0000m, ["costoUnitario"] = 5.5000m, ["movimientoId"] = null, ["creadoEn"] = "2026-12-24T10:00:00.000+00:00" });
            filas.Add(new JsonObject { ["id"] = Id(i), ["ajuste_id"] = Ajuste, ["concepto_id"] = Id(100_000 + i), ["sentido"] = 1, ["cantidad"] = 2.0000m, ["costo_unitario"] = 5.5000m, ["movimiento_id"] = null, ["creado_en"] = "2026-12-24T10:00:00.000+00:00" });
        }

        var cuerpo = new JsonObject { ["ajusteId"] = Ajuste, ["folio"] = "AJU-1", ["estado"] = "autorizado", ["version"] = 2, ["lineas"] = lineas };
        return (cuerpo, new JsonObject { ["inv_ajuste"] = new JsonArray(new JsonObject { ["id"] = Ajuste, ["folio"] = "AJU-1", ["estado"] = "autorizado", ["version"] = 2 }), ["inv_ajuste_linea"] = filas });
    }

    private static int Filas(string evento) => JsonNode.Parse(evento)!["filas"]!.AsObject().Sum(p => p.Value!.AsArray().Count);

    [Fact(Timeout = 60_000)]
    public async Task IT_876_SYN_002_7_3_un_conteo_de_2300_lineas_sale_en_lotes_que_caben_y_no_pierde_ni_repite_ninguna_linea()
    {
        await Task.CompletedTask;
        var (cuerpo, filas) = ConteoDe(2_300);
        var partes = LotesDeInventarios.Partir(EventosDeInventarios.ConteoCerrado, cuerpo, filas, 1_500, 700 * 1024, 1024 * 1024, 5_000);

        Assert.True(partes.Count >= 2);
        Assert.Equal(EventosDeInventarios.ConteoCerrado, partes[0].Tipo);
        Assert.All(partes.Skip(1), p => Assert.Equal(EventosDeInventarios.ConteoCerradoLote, p.Tipo));
        var ids = new List<string>();
        foreach (var (i, (_, texto)) in partes.Index())
        {
            var e = JsonNode.Parse(texto)!;
            Assert.True(Encoding.UTF8.GetByteCount(texto) <= 1024 * 1024, $"el lote {i + 1} pesa {Encoding.UTF8.GetByteCount(texto)}");
            Assert.True(Filas(texto) <= 5_000);
            Assert.True(e["lineas"]!.AsArray().Count <= 1_500);
            Assert.Equal(Conteo, (string)e["conteoId"]!);
            Assert.Equal(3, (int)e["version"]!);
            Assert.Equal(i + 1, (int)e["lote"]!);
            Assert.Equal(partes.Count, (int)e["lotes"]!);
            Assert.Equal(2_300, (int)e["lineasTotales"]!);
            ids.AddRange(e["filas"]!["inv_conteo_linea"]!.AsArray().Select(f => (string)f!["id"]!));
            Assert.Equal(e["lineas"]!.AsArray().Select(l => (string)l!["lineaId"]!), e["filas"]!["inv_conteo_linea"]!.AsArray().Select(f => (string)f!["id"]!));
        }

        Assert.Equal(Enumerable.Range(1, 2_300).Select(Id), ids);
        Assert.NotNull(JsonNode.Parse(partes[0].Cuerpo)!["filas"]!["inv_conteo"]);
        Assert.All(partes.Skip(1), p => Assert.Null(JsonNode.Parse(p.Cuerpo)!["filas"]!["inv_conteo"]));
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_876_SYN_002_7_3_un_ajuste_de_6000_lineas_sale_en_lotes_de_a_lo_mas_1500_lineas_cada_uno_dentro_del_tope()
    {
        await Task.CompletedTask;
        var (cuerpo, filas) = AjusteDe(6_000);
        var partes = LotesDeInventarios.Partir(EventosDeInventarios.AjusteAutorizado, cuerpo, filas, 1_500, 700 * 1024, 1024 * 1024, 5_000);

        Assert.True(partes.Count >= 4);
        Assert.Equal(EventosDeInventarios.AjusteAutorizadoLote, partes[1].Tipo);
        Assert.All(partes, p =>
        {
            Assert.True(Encoding.UTF8.GetByteCount(p.Cuerpo) <= 1024 * 1024);
            Assert.True(JsonNode.Parse(p.Cuerpo)!["lineas"]!.AsArray().Count <= 1_500);
        });
        var ids = partes.SelectMany(p => JsonNode.Parse(p.Cuerpo)!["filas"]!["inv_ajuste_linea"]!.AsArray().Select(f => (string)f!["id"]!)).ToList();
        Assert.Equal(Enumerable.Range(1, 6_000).Select(Id), ids);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_876_SYN_002_7_3_el_tope_por_lote_se_respeta_aunque_pese_mas_que_el_aspirado()
    {
        await Task.CompletedTask;
        // Con un tope de bytes por lote muy chico cada línea va en su lote; con 1 línea por lote y 3 líneas hay 3 lotes.
        var (cuerpo, filas) = AjusteDe(3);
        var partes = LotesDeInventarios.Partir(EventosDeInventarios.AjusteSolicitado, cuerpo, filas, 1, 700 * 1024, 1024 * 1024, 5_000);
        Assert.Equal(3, partes.Count);
        Assert.Equal([EventosDeInventarios.AjusteSolicitado, EventosDeInventarios.AjusteSolicitadoLote, EventosDeInventarios.AjusteSolicitadoLote], partes.Select(p => p.Tipo));
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_876_BR_INV_001_una_linea_que_no_cabe_sola_en_el_tope_es_un_error_claro_y_no_se_trunca()
    {
        await Task.CompletedTask;
        var (cuerpo, filas) = AjusteDe(3);
        var error = Assert.Throws<EventoExcedeElTopeException>(() => LotesDeInventarios.Partir(EventosDeInventarios.AjusteAutorizado, cuerpo, filas, 1, 700 * 1024, 300, 5_000));
        Assert.Equal("inv.evento.filas_excede_el_tope", error.Codigo);
        Assert.StartsWith("inv.evento.filas_excede_el_tope", error.Message, StringComparison.Ordinal);

        // El tope de filas es por lote: dos filas por lote no caben si el tope es una.
        _ = Assert.Throws<EventoExcedeElTopeException>(() => LotesDeInventarios.Partir(EventosDeInventarios.AjusteAutorizado, cuerpo, filas, 2, 700 * 1024, 1024 * 1024, 2));
    }

    private static async Task<(int Estado, JsonNode Cuerpo)> ResponderAsync(Exception excepcion)
    {
        var contexto = new DefaultHttpContext();
        contexto.Response.Body = new MemoryStream();
        await new ManejoErroresMiddleware(_ => throw excepcion, NullLogger<ManejoErroresMiddleware>.Instance).InvokeAsync(contexto);
        contexto.Response.Body.Position = 0;
        return (contexto.Response.StatusCode, JsonNode.Parse(await new StreamReader(contexto.Response.Body).ReadToEndAsync())!);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_876_BR_INV_001_el_evento_que_no_cabe_responde_422_de_regla_con_su_codigo_y_no_500()
    {
        var (estado, cuerpo) = await ResponderAsync(new EventoExcedeElTopeException("inv.evento.filas_excede_el_tope: el lote 2 no cabe."));
        Assert.Equal(422, estado);
        Assert.Equal("regla-negocio", (string)cuerpo["tipo"]!);
        Assert.Equal("inv.evento.filas_excede_el_tope", (string)cuerpo["codigo"]!);
        Assert.Contains("no cabe", (string)cuerpo["mensaje"]!, StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_876_BR_INV_001_cualquier_excepcion_de_dominio_responde_su_error_de_regla_y_una_comun_sigue_siendo_500()
    {
        var (estado, cuerpo) = await ResponderAsync(new ReglaDeDominioException(new ErrorRegla("prueba.regla_rota", "Regla rota de prueba.")));
        Assert.Equal(422, estado);
        Assert.Equal("prueba.regla_rota", (string)cuerpo["codigo"]!);
        Assert.Equal(500, (await ResponderAsync(new InvalidOperationException("falla"))).Estado);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_876_SYN_002_7_3_solo_los_conteos_y_los_ajustes_se_dividen_en_lotes()
    {
        await Task.CompletedTask;
        Assert.True(LotesDeInventarios.EsLotificable(EventosDeInventarios.ConteoAutorizado));
        Assert.True(LotesDeInventarios.EsLotificable(EventosDeInventarios.AjusteRechazado));
        Assert.False(LotesDeInventarios.EsLotificable(EventosDeInventarios.TraspasoSolicitado));
        Assert.False(LotesDeInventarios.EsLotificable(EventosDeInventarios.MovimientoRegistrado));
        Assert.True(LotesDeInventarios.EsLote("inv.conteo.cancelado.lote"));
        Assert.Equal(6, LotesDeInventarios.TiposDeLote.Count);
    }
}

/// <summary>
/// IT-876 contra la base: el decorador publica los lotes en la misma transacción del hecho, el aplicador del central aplica cada lote por identificador de fila (repetido o fuera de orden no
/// duplica ni pierde) y el estado derivado dice si faltan líneas. Hace de central la misma base, vaciadas sus tablas <c>inv_</c> (como IT-840). Literales propios (L4). Datos ficticios.
/// </summary>
public sealed class EventosDeInventariosEnLotesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] TablasDeInv =
    [
        "inv_almacen", "inv_ubicacion", "inv_producto_almacen", "inv_costo", "inv_saldo", "inv_movimiento", "inv_reserva", "inv_negativo_pendiente", "inv_conteo", "inv_conteo_linea",
        "inv_ajuste", "inv_ajuste_linea", "inv_traspaso", "inv_traspaso_linea", "inv_solicitud_red", "inv_solicitud_red_linea", "inv_solicitud_red_recibida", "inv_solicitud_red_recibida_linea",
        "inv_traspaso_entrante", "inv_traspaso_entrante_linea", "inv_recepcion_red", "inv_recepcion_red_linea", "inv_existencia_red", "inv_existencia_publicada",
    ];

    private static async Task<List<string>> LeerAsync(EscenarioDeSesion e, string consulta)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i) ? "NULL" : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture)!)));
        }

        return filas;
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(TablasDeInv.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    /// <summary>Los eventos de INV de la bandeja. Ordena filas angostas y lee cada cuerpo aparte: ordenar cuerpos de cientos de KiB agota la memoria de ordenación de MySQL.</summary>
    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e, string filtro = "tipo LIKE 'inv.%'")
    {
        var cabeceras = new List<(Guid Id, string Tipo, int Version, Guid Empresa, Guid Sucursal, Guid? Usuario, long Secuencia, DateTimeOffset Ocurrio)>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, creado_por, secuencia, ocurrio_en FROM syn_bandeja_salida WHERE " + filtro + " ORDER BY sucursal_id, secuencia",
            conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                cabeceras.Add((
                    lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), lector.GetGuid(3), lector.GetGuid(4), await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), lector.GetInt64(6),
                    new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(7), DateTimeKind.Utc))));
            }
        }

        var sobres = new List<SobreDeEvento>(cabeceras.Count);
        foreach (var c in cabeceras)
        {
            var comando = new MySqlCommand("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE id = @id", conexion);
            _ = comando.Parameters.AddWithValue("@id", c.Id);
            var cuerpo = (string)(await comando.ExecuteScalarAsync())!;
            sobres.Add(new SobreDeEvento(c.Id, c.Tipo, c.Version, Guid.Empty, c.Empresa, c.Sucursal, null, c.Usuario, Guid.NewGuid(), 1, c.Secuencia, c.Ocurrio, cuerpo));
        }

        return sobres;
    }

    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private static async Task AplicarTodoAsync(EscenarioDeSesion e, IEnumerable<SobreDeEvento> sobres)
    {
        foreach (var sobre in sobres.OrderBy(s => s.SucursalId).ThenBy(s => s.Secuencia))
        {
            var r = await AplicarAsync(e, sobre);
            Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
        }
    }

    private static async Task<RespuestaHttp> OkAsync(Task<RespuestaHttp> peticion)
    {
        var r = await peticion;
        Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Texto);
        return r;
    }

    /// <summary>Una sucursal con entradas, un ajuste autorizado de dos líneas y un conteo autorizado: lo mínimo para tener los eventos que se parten.</summary>
    private async Task<EscenarioDeSesion> OperarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.AjusteAutorizar], null);
        var bodega = await e.AlmacenAsync(admin, "BODEGA");
        var mostrador = await e.AlmacenAsync(admin, "MOSTRADOR");
        var unidad = await e.UnidadAsync(admin);
        var motivo = await e.MotivoAsync(admin);
        var a = await e.ProductoAsync(admin, unidad, "LOT-A");
        var b = await e.ProductoAsync(admin, unidad, "LOT-B");
        Assert.True((await e.EntradaAsync(admin, a, bodega, 10m, 8m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, a, mostrador, 7m, 14.3333m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, b, bodega, 9m, 4.1m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, b, mostrador, 3m, 4.1m)).EsCorrecto);

        var ajuste = await OkAsync(e.PublicarAsync("/api/v1/inv/ajustes", admin, new
        {
            clase = "ajuste",
            almacenId = bodega,
            motivoId = motivo,
            observaciones = "Ajuste ficticio por lotes",
            lineas = new object[] { new { conceptoId = b, sentido = 1, cantidad = 2, costoUnitario = 5.5 }, new { conceptoId = a, sentido = -1, cantidad = 1 } },
        }));
        if (ajuste.Propiedad("estado") == "solicitado")
        {
            _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/ajustes/{ajuste.Propiedad("id")}/autorizar", autoriza, new { version = 1 }));
        }

        var conteo = await OkAsync(e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = mostrador, tipo = "completo" }));
        var conteoId = conteo.Propiedad("id")!;
        var capturado = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/capturar", admin, new { lineas = new[] { new { conceptoId = a, cantidad = 5 } }, version = 1 }));
        var cerrado = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/cerrar", admin, new { version = capturado.Cuerpo.GetProperty("version").GetInt32() }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/autorizar", autoriza, new { version = cerrado.Cuerpo.GetProperty("version").GetInt32() }));
        return e;
    }

    private sealed class Captura(List<EventoNuevo> publicados) : IEventos
    {
        public Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
        {
            publicados.Add(evento);
            return Task.FromResult((long)publicados.Count);
        }
    }

    /// <summary>Publica el evento por el decorador dentro de la transacción de una operación (se revierte al terminar) y devuelve lo que salió.</summary>
    private static async Task<List<EventoNuevo>> PublicarAsync(EscenarioDeSesion e, SobreDeEvento sobre, JsonNode cuerpo, int lineasPorLote, int maximoDeFilas = TablasDeInventariosConFilas.MaximoDeFilas)
    {
        var publicados = new List<EventoNuevo>();
        _ = cuerpo.AsObject().Remove("filas");
        _ = await e.EnOperacionAsync(servicios => servicios.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                await new EventosConFilasDeInventarios(new Captura(publicados), servicios.GetRequiredService<ComandosSql>(), maximoDeFilas: maximoDeFilas, bitacora: servicios.GetRequiredService<IBitacora>(), lineasPorLote: lineasPorLote)
                    .PublicarAsync(new EventoNuevo(sobre.EmpresaId, sobre.SucursalId, sobre.Tipo, 1, cuerpo.ToJsonString(), DateTimeOffset.UtcNow), ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        return publicados;
    }

    private static SobreDeEvento Lote(SobreDeEvento original, EventoNuevo parte, int orden) =>
        original with { Id = orden == 0 ? original.Id : Guid.NewGuid(), Tipo = parte.Tipo, Datos = parte.Cuerpo };

    private static async Task<(int Recibidas, EstadoDeLotes Estado)> EstadoAsync(EscenarioDeSesion e, SobreDeEvento duena, Guid id, int totales)
    {
        (int, EstadoDeLotes) estado = default;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                estado = await LotesDeInventarios.EstadoAsync(s.GetRequiredService<ComandosSql>(), duena.EmpresaId, duena.SucursalId, duena.Tipo, id, totales, ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        return estado;
    }

    private static string Hex(Guid g) => g.ToString("N");

    /// <summary>Agrega a la sucursal (y al cuerpo) <paramref name="extra"/> líneas más al ajuste, copias de su primera línea con otro identificador y sin movimiento.</summary>
    private static async Task<JsonNode> ConLineasDeMasAsync(EscenarioDeSesion e, JsonNode cuerpo, int extra)
    {
        var lineas = cuerpo["lineas"]!.AsArray();
        var modelo = lineas[0]!.AsObject();
        var ajuste = (string)cuerpo["ajusteId"]!;
        var nuevos = Enumerable.Range(0, extra).Select(_ => Guid.NewGuid()).ToList();
        foreach (var bloque in nuevos.Chunk(500))
        {
            await e.EjecutarAsync(
                "INSERT INTO inv_ajuste_linea (id, empresa_id, sucursal_id, ajuste_id, concepto_id, sentido, cantidad, costo_unitario, movimiento_id, creado_en) "
                + "SELECT x.id, t.empresa_id, t.sucursal_id, t.ajuste_id, t.concepto_id, t.sentido, t.cantidad, t.costo_unitario, NULL, t.creado_en FROM inv_ajuste_linea t JOIN ("
                + string.Join(" UNION ALL ", bloque.Select(g => $"SELECT UNHEX('{Hex(g)}') AS id")) + $") x WHERE t.id = UNHEX('{Hex(Guid.Parse((string)modelo["lineaId"]!))}');");
        }

        foreach (var g in nuevos)
        {
            var copia = modelo.DeepClone().AsObject();
            copia["lineaId"] = g.ToString();
            copia["movimientoId"] = null;
            lineas.Add(copia);
        }

        Assert.Equal(extra + 2, await e.ContarAsync("inv_ajuste_linea", $"ajuste_id = UNHEX('{ajuste.Replace("-", "", StringComparison.Ordinal)}')"));
        return cuerpo;
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_876_SYN_002_7_3_un_ajuste_de_6000_lineas_se_autoriza_llega_completo_al_central_aunque_los_lotes_lleguen_repetidos_y_desordenados()
    {
        using var e = await OperarAsync();
        var bandeja = await BandejaAsync(e);
        var original = bandeja.First(x => x.Tipo == EventosDeInventarios.AjusteAutorizado);
        var cuerpo = await ConLineasDeMasAsync(e, JsonNode.Parse(original.Datos)!, 5_998);
        var ajusteId = Guid.Parse((string)cuerpo["ajusteId"]!);
        var idsDeLaSucursal = await LeerAsync(e, $"SELECT HEX(id) FROM inv_ajuste_linea WHERE ajuste_id = UNHEX('{Hex(ajusteId)}') ORDER BY id");
        Assert.Equal(6_000, idsDeLaSucursal.Count);

        var partes = await PublicarAsync(e, original, cuerpo, LotesDeInventarios.LineasPorLote);
        Assert.True(partes.Count >= 4);
        Assert.Equal(EventosDeInventarios.AjusteAutorizado, partes[0].Tipo);
        Assert.All(partes.Skip(1), p => Assert.Equal(EventosDeInventarios.AjusteAutorizadoLote, p.Tipo));
        Assert.All(partes, p => Assert.True(Encoding.UTF8.GetByteCount(p.Cuerpo) <= TablasDeInventariosConFilas.MaximoDeBytes));
        Assert.Equal(6_000, partes.Sum(p => JsonNode.Parse(p.Cuerpo)!["filas"]!["inv_ajuste_linea"]!.AsArray().Count));

        // El central: lo anterior, y luego primero el último lote (espera), el principal, los lotes al revés y uno repetido.
        var sobres = partes.Select((p, i) => Lote(original, p, i)).ToList();
        await VaciarAsync(e);
        await AplicarTodoAsync(e, bandeja.Where(x => x.Secuencia < original.Secuencia));
        Assert.Equal(TipoDeAplicacion.Falta, (await AplicarAsync(e, sobres[^1])).Tipo);
        var deLaSolicitud = await e.ContarAsync("inv_ajuste_linea");
        Assert.Equal(2, deLaSolicitud);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobres[0])).Tipo);
        var (alPrincipio, estadoInicial) = await EstadoAsync(e, original, ajusteId, 6_000);
        var delPrincipal = JsonNode.Parse(partes[0].Cuerpo)!["lineas"]!.AsArray().Count;
        Assert.InRange(alPrincipio, delPrincipal, delPrincipal + 2);
        Assert.Equal(EstadoDeLotes.Pendiente, estadoInicial);

        foreach (var lote in sobres.Skip(1).Reverse().Skip(1))
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, lote)).Tipo);
        }

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobres[1])).Tipo);
        var (casi, estadoCasi) = await EstadoAsync(e, original, ajusteId, 6_000);
        Assert.True(casi < 6_000);
        Assert.Equal(EstadoDeLotes.Pendiente, estadoCasi);

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobres[^1])).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobres[^1])).Tipo);
        var (todas, completo) = await EstadoAsync(e, original, ajusteId, 6_000);
        Assert.Equal(6_000, todas);
        Assert.Equal(EstadoDeLotes.Completo, completo);
        Assert.Equal(idsDeLaSucursal, await LeerAsync(e, $"SELECT HEX(id) FROM inv_ajuste_linea WHERE ajuste_id = UNHEX('{Hex(ajusteId)}') ORDER BY id"));
        Assert.Equal(1, await e.ContarAsync("inv_ajuste", $"id = UNHEX('{Hex(ajusteId)}')"));
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_876_SYN_002_7_3_un_conteo_en_lotes_deja_todas_sus_lineas_en_el_central_y_un_lote_viejo_no_pisa_una_version_nueva()
    {
        using var e = await OperarAsync();
        var bandeja = await BandejaAsync(e);
        var cerrado = bandeja.First(x => x.Tipo == EventosDeInventarios.ConteoCerrado);
        var cuerpo = JsonNode.Parse(cerrado.Datos)!;
        var conteoId = Guid.Parse((string)cuerpo["conteoId"]!);
        var lineasDeLaSucursal = cuerpo["lineas"]!.AsArray().Count;
        Assert.True(lineasDeLaSucursal >= 2);

        // Una línea por lote: tantos lotes como líneas.
        var partes = await PublicarAsync(e, cerrado, cuerpo, 1, 2);
        Assert.Equal(lineasDeLaSucursal, partes.Count);
        Assert.Equal(EventosDeInventarios.ConteoCerradoLote, partes[1].Tipo);
        var sobres = partes.Select((p, i) => Lote(cerrado, p, i)).ToList();
        var esperado = await LeerAsync(e, $"SELECT HEX(id) FROM inv_conteo_linea WHERE conteo_id = UNHEX('{Hex(conteoId)}') ORDER BY id");
        await VaciarAsync(e);
        await AplicarTodoAsync(e, bandeja.Where(x => x.Secuencia < cerrado.Secuencia));
        foreach (var s in sobres)
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, s)).Tipo);
        }

        Assert.Equal(esperado, await LeerAsync(e, $"SELECT HEX(id) FROM inv_conteo_linea WHERE conteo_id = UNHEX('{Hex(conteoId)}') ORDER BY id"));

        // Un lote de una versión anterior al documento del central no cambia nada: el central sube a una versión posterior y el lote viejo se ignora.
        await e.EjecutarAsync($"UPDATE inv_conteo SET version = version + 1 WHERE id = UNHEX('{Hex(conteoId)}');");
        await e.EjecutarAsync($"UPDATE inv_conteo_linea SET diferencia = 99 WHERE conteo_id = UNHEX('{Hex(conteoId)}');");
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobres[1])).Tipo);
        Assert.Equal(lineasDeLaSucursal, await e.ContarAsync("inv_conteo_linea", $"conteo_id = UNHEX('{Hex(conteoId)}') AND diferencia = 99"));
    }

    [Fact(Timeout = 900_000)]
    public async Task IT_876_SYN_002_7_3_el_cierre_y_la_autorizacion_de_un_conteo_de_2400_lineas_por_la_API_terminan_en_lotes_y_llegan_completos_al_central()
    {
        const int Lineas = 2_400;
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.AjusteAutorizar], null);
        var almacen = await e.AlmacenAsync(admin, "GRANDE");
        var unidad = await e.UnidadAsync(admin);
        var conceptos = new List<string>(Lineas);
        for (var i = 1; i <= Lineas; i++)
        {
            conceptos.Add(await e.ProductoAsync(admin, unidad, $"CNT-{i:D5}"));
        }

        var entradas = conceptos.Select(c => new EntradaDeInventario(EscenarioInventarios.Linea(), "entrada_compra", Guid.Parse(c), Guid.Parse(almacen), 1m, 10m)).ToList();
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().RegistrarEntradasAsync(entradas, CancellationToken.None))).EsCorrecto);

        // Todo por la API: se abre, se captura lo mismo que dice el sistema (sin diferencias), se cierra y se autoriza con quien tiene el permiso.
        var conteo = await OkAsync(e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = almacen, tipo = "completo" }));
        var conteoId = conteo.Propiedad("id")!;
        var capturado = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/capturar", admin, new { lineas = conceptos.Select(c => new { conceptoId = c, cantidad = 1 }).ToArray(), version = 1 }));
        var cerrado = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/cerrar", admin, new { version = capturado.Cuerpo.GetProperty("version").GetInt32() }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/conteos/{conteoId}/autorizar", autoriza, new { version = cerrado.Cuerpo.GetProperty("version").GetInt32() }));

        // Solo los eventos de almacenes y conteos: ordenar miles de cuerpos de movimientos agota la memoria de ordenación de MySQL.
        var bandeja = await BandejaAsync(e, "(tipo LIKE 'inv.almacen.%' OR tipo LIKE 'inv.conteo.%')");
        foreach (var (principal, lote) in new[] { (EventosDeInventarios.ConteoCerrado, EventosDeInventarios.ConteoCerradoLote), (EventosDeInventarios.ConteoAutorizado, EventosDeInventarios.ConteoAutorizadoLote) })
        {
            var partes = bandeja.Where(x => x.Tipo == principal || x.Tipo == lote).ToList();
            Assert.Equal(principal, partes[0].Tipo);
            Assert.True(partes.Count >= 2, $"{principal} salió en un solo evento");
            Assert.All(partes, p => Assert.True(Encoding.UTF8.GetByteCount(p.Datos) <= TablasDeInventariosConFilas.MaximoDeBytes));
            Assert.Equal(Lineas, partes.Sum(p => JsonNode.Parse(p.Datos)!["filas"]!["inv_conteo_linea"]!.AsArray().Count));
            Assert.All(partes, p => Assert.Equal(Lineas, (int)JsonNode.Parse(p.Datos)!["lineasTotales"]!));
        }

        // El central recibe todos los eventos del conteo y de sus almacenes: las 2,400 líneas llegan y el estado derivado dice completo.
        var delConteo = bandeja.Where(x => x.Tipo.StartsWith("inv.almacen.", StringComparison.Ordinal) || x.Tipo.StartsWith("inv.conteo.", StringComparison.Ordinal)).ToList();
        await VaciarAsync(e);
        await AplicarTodoAsync(e, delConteo);
        var id = Guid.Parse(conteoId);
        Assert.Equal(Lineas, await e.ContarAsync("inv_conteo_linea", $"conteo_id = UNHEX('{Hex(id)}')"));
        var (recibidas, estado) = await EstadoAsync(e, delConteo.First(x => x.Tipo == EventosDeInventarios.ConteoCerrado), id, Lineas);
        Assert.Equal(Lineas, recibidas);
        Assert.Equal(EstadoDeLotes.Completo, estado);
    }

    private static async Task<long> ContarBandejaAsync(EscenarioDeSesion e, string tipo) => await e.ContarAsync("syn_bandeja_salida", $"tipo = '{tipo}'");

    [Fact(Timeout = 270_000)]
    public async Task IT_876_CORE_regla_11_los_lotes_de_un_hecho_se_confirman_todos_o_ninguno_en_la_misma_transaccion()
    {
        using var e = await OperarAsync();
        var original = (await BandejaAsync(e)).First(x => x.Tipo == EventosDeInventarios.AjusteAutorizado);
        var antes = await ContarBandejaAsync(e, EventosDeInventarios.AjusteAutorizadoLote);
        var principalesAntes = await ContarBandejaAsync(e, EventosDeInventarios.AjusteAutorizado);

        async Task<Resultado> OperarConAsync(bool confirmar)
        {
            var cuerpo = JsonNode.Parse(original.Datos)!;
            _ = cuerpo.AsObject().Remove("filas");
            return await e.EnOperacionAsync(servicios => servicios.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    await new EventosConFilasDeInventarios(servicios.GetRequiredService<IEventos>(), servicios.GetRequiredService<ComandosSql>(), maximoDeFilas: 2, bitacora: servicios.GetRequiredService<IBitacora>(), lineasPorLote: 1)
                        .PublicarAsync(new EventoNuevo(original.EmpresaId, original.SucursalId, original.Tipo, 1, cuerpo.ToJsonString(), DateTimeOffset.UtcNow), ct);
                    return confirmar ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.revertir", "Revertir"));
                },
                CancellationToken.None));
        }

        // El hecho se revierte: ni el principal ni sus lotes llegan a la bandeja.
        _ = await OperarConAsync(false);
        Assert.Equal(antes, await ContarBandejaAsync(e, EventosDeInventarios.AjusteAutorizadoLote));
        Assert.Equal(principalesAntes, await ContarBandejaAsync(e, EventosDeInventarios.AjusteAutorizado));

        // El hecho se confirma: el principal y su lote, juntos.
        Assert.True((await OperarConAsync(true)).EsCorrecto);
        Assert.Equal(antes + 1, await ContarBandejaAsync(e, EventosDeInventarios.AjusteAutorizadoLote));
        Assert.Equal(principalesAntes + 1, await ContarBandejaAsync(e, EventosDeInventarios.AjusteAutorizado));
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_876_BR_INV_001_un_lote_con_una_linea_que_no_cabe_lanza_el_error_de_dominio_y_no_publica_nada()
    {
        using var e = await OperarAsync();
        var original = (await BandejaAsync(e)).First(x => x.Tipo == EventosDeInventarios.AjusteAutorizado);
        var publicados = new List<EventoNuevo>();
        var cuerpo = JsonNode.Parse(original.Datos)!;
        _ = cuerpo.AsObject().Remove("filas");

        var error = await Assert.ThrowsAsync<EventoExcedeElTopeException>(() => e.EnOperacionAsync(servicios => servicios.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                await new EventosConFilasDeInventarios(new Captura(publicados), servicios.GetRequiredService<ComandosSql>(), maximoDeBytes: 700, lineasPorLote: 1)
                    .PublicarAsync(new EventoNuevo(original.EmpresaId, original.SucursalId, original.Tipo, 1, cuerpo.ToJsonString(), DateTimeOffset.UtcNow), ct);
                return Resultado.Correcto();
            },
            CancellationToken.None)));
        Assert.Equal("inv.evento.filas_excede_el_tope", error.Codigo);
        Assert.Empty(publicados);
    }
}

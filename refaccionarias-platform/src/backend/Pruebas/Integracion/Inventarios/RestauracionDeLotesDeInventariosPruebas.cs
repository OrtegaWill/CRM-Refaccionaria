using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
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
/// IT-876b (SPEC-SYN-002 7.3, DEC-318; regla dura 11): el central guarda cuantas lineas espera el hecho de un conteo o de un ajuste que viajo en lotes (<c>lineas_esperadas</c>) y cuando se
/// completo; la lectura dice «completo» o «faltan N lineas»; y la restauracion no toma un documento incompleto (lo deja pendiente y lo reporta) y recupera completo el que si lo esta,
/// con 6,000 lineas. Hace de central la misma base, vaciadas sus tablas <c>inv_</c> (como IT-876). Literales propios (L4). Datos ficticios.
/// </summary>
public sealed class RestauracionDeLotesDeInventariosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Lineas = 6_000;

    private static readonly string[] TablasDeInv =
    [
        "inv_almacen", "inv_ubicacion", "inv_producto_almacen", "inv_costo", "inv_saldo", "inv_movimiento", "inv_reserva", "inv_negativo_pendiente", "inv_conteo", "inv_conteo_linea",
        "inv_ajuste", "inv_ajuste_linea", "inv_traspaso", "inv_traspaso_linea", "inv_solicitud_red", "inv_solicitud_red_linea", "inv_solicitud_red_recibida", "inv_solicitud_red_recibida_linea",
        "inv_traspaso_entrante", "inv_traspaso_entrante_linea", "inv_recepcion_red", "inv_recepcion_red_linea", "inv_existencia_red", "inv_existencia_publicada",
    ];

    private static string Hex(Guid g) => g.ToString("N");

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

    /// <summary>Los eventos de INV de la bandeja; ordena filas angostas y lee cada cuerpo aparte (ordenar cuerpos grandes agota la memoria de ordenacion de MySQL).</summary>
    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var cabeceras = new List<(Guid Id, string Tipo, Guid Empresa, Guid Sucursal, Guid? Usuario, long Secuencia, DateTimeOffset Ocurrio)>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT id, tipo, empresa_id, sucursal_id, creado_por, secuencia, ocurrio_en FROM syn_bandeja_salida WHERE tipo LIKE 'inv.%' ORDER BY sucursal_id, secuencia", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                cabeceras.Add((
                    lector.GetGuid(0), lector.GetString(1), lector.GetGuid(2), lector.GetGuid(3), await lector.IsDBNullAsync(4) ? null : lector.GetGuid(4), lector.GetInt64(5),
                    new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(6), DateTimeKind.Utc))));
            }
        }

        var sobres = new List<SobreDeEvento>(cabeceras.Count);
        foreach (var c in cabeceras)
        {
            var comando = new MySqlCommand("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE id = @id", conexion);
            _ = comando.Parameters.AddWithValue("@id", c.Id);
            var cuerpo = (string)(await comando.ExecuteScalarAsync())!;
            sobres.Add(new SobreDeEvento(c.Id, c.Tipo, 1, Guid.Empty, c.Empresa, c.Sucursal, null, c.Usuario, Guid.NewGuid(), 1, c.Secuencia, c.Ocurrio, cuerpo));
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

    /// <summary>Corre una lectura del central con la conexion de la operacion.</summary>
    private static async Task<T> LeerCentralAsync<T>(EscenarioDeSesion e, Func<ComandosSql, CancellationToken, Task<T>> lectura)
    {
        T valor = default!;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                valor = await lectura(s.GetRequiredService<ComandosSql>(), ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        return valor;
    }

    private static async Task<RespuestaHttp> OkAsync(Task<RespuestaHttp> peticion)
    {
        var r = await peticion;
        Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Texto);
        return r;
    }

    /// <summary>Una sucursal con entradas, un ajuste autorizado de dos lineas y un conteo autorizado: lo minimo para tener los eventos que se parten.</summary>
    private async Task<EscenarioDeSesion> OperarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var autoriza = await e.UsuarioConLimiteAsync("autoriza", [PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.AjusteAutorizar], null);
        var bodega = await e.AlmacenAsync(admin, "BODEGA");
        var mostrador = await e.AlmacenAsync(admin, "MOSTRADOR");
        var unidad = await e.UnidadAsync(admin);
        var motivo = await e.MotivoAsync(admin);
        var a = await e.ProductoAsync(admin, unidad, "RES-A");
        var b = await e.ProductoAsync(admin, unidad, "RES-B");
        Assert.True((await e.EntradaAsync(admin, a, bodega, 10m, 8m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, a, mostrador, 7m, 14.3333m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, b, bodega, 9m, 4.1m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, b, mostrador, 3m, 4.1m)).EsCorrecto);

        var ajuste = await OkAsync(e.PublicarAsync("/api/v1/inv/ajustes", admin, new
        {
            clase = "ajuste",
            almacenId = bodega,
            motivoId = motivo,
            observaciones = "Ajuste ficticio de restauracion",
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

    /// <summary>Publica el evento por el decorador dentro de la transaccion de una operacion (se revierte al terminar) y devuelve lo que salio.</summary>
    private static async Task<List<EventoNuevo>> PublicarPartesAsync(EscenarioDeSesion e, SobreDeEvento sobre, JsonNode cuerpo)
    {
        var publicados = new List<EventoNuevo>();
        _ = cuerpo.AsObject().Remove("filas");
        _ = await e.EnOperacionAsync(servicios => servicios.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                await new EventosConFilasDeInventarios(new Captura(publicados), servicios.GetRequiredService<ComandosSql>(), bitacora: servicios.GetRequiredService<IBitacora>(), lineasPorLote: LotesDeInventarios.LineasPorLote)
                    .PublicarAsync(new EventoNuevo(sobre.EmpresaId, sobre.SucursalId, sobre.Tipo, 1, cuerpo.ToJsonString(), DateTimeOffset.UtcNow), ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        return publicados;
    }

    private static SobreDeEvento Sobre(SobreDeEvento original, EventoNuevo parte, int orden) =>
        original with { Id = orden == 0 ? original.Id : Guid.NewGuid(), Tipo = parte.Tipo, Datos = parte.Cuerpo };

    /// <summary>Agrega al ajuste de la sucursal (y al cuerpo) lineas de mas: copias de su primera linea con otro identificador y sin movimiento.</summary>
    private static async Task AjusteAGrandeAsync(EscenarioDeSesion e, JsonNode cuerpo, int total)
    {
        var lineas = cuerpo["lineas"]!.AsArray();
        var modelo = lineas[0]!.AsObject();
        var ajuste = (string)cuerpo["ajusteId"]!;
        var nuevos = Enumerable.Range(0, total - lineas.Count).Select(_ => Guid.NewGuid()).ToList();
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

        Assert.Equal(total, await e.ContarAsync("inv_ajuste_linea", $"ajuste_id = UNHEX('{ajuste.Replace("-", "", StringComparison.Ordinal)}')"));
    }

    /// <summary>
    /// Lleva el conteo de la sucursal (y el cuerpo) a <paramref name="total"/> lineas. Cada linea necesita su propio concepto (unico por conteo): se clonan conceptos copiando todas las columnas
    /// del primero menos el identificador, el codigo y el nombre. FRAGIL: depende del esquema de cat_concepto (columnas leidas de information_schema, sin ayudante del escenario); si CAT agrega una restriccion unica nueva, hay que variarla aqui.
    /// </summary>
    private static async Task ConteoAGrandeAsync(EscenarioDeSesion e, JsonNode cuerpo, int total)
    {
        var lineas = cuerpo["lineas"]!.AsArray();
        var modelo = lineas[0]!.AsObject();
        var conteo = Guid.Parse((string)cuerpo["conteoId"]!);
        var concepto = Guid.Parse((string)modelo["conceptoId"]!);
        var linea = Guid.Parse((string)modelo["lineaId"]!);
        var pares = Enumerable.Range(0, total - lineas.Count).Select(_ => (Linea: Guid.NewGuid(), Concepto: Guid.NewGuid())).ToList();
        var columnas = await LeerAsync(e, "SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'cat_concepto' AND EXTRA NOT LIKE '%GENERATED%' ORDER BY ORDINAL_POSITION");
        var lista = string.Join(", ", columnas);
        var valores = string.Join(", ", columnas.Select(c => c switch
        {
            "id" => "x.cid",
            "codigo" => "CONCAT('RC-', HEX(x.cid))",
            "nombre" => "CONCAT('Restauracion ', HEX(x.cid))",
            _ => "t." + c,
        }));
        foreach (var bloque in pares.Chunk(500))
        {
            var origen = string.Join(" UNION ALL ", bloque.Select(g => $"SELECT UNHEX('{Hex(g.Linea)}') AS lid, UNHEX('{Hex(g.Concepto)}') AS cid"));
            await e.EjecutarAsync(
                $"INSERT INTO cat_concepto ({lista}) SELECT {valores} FROM cat_concepto t JOIN ({origen}) x WHERE t.id = UNHEX('{Hex(concepto)}'); "
                + "INSERT INTO inv_conteo_linea (id, empresa_id, sucursal_id, conteo_id, concepto_id, ubicacion_id, cantidad_contada, no_contado, existencia_foto, movimientos_durante, diferencia, contado_por, resolucion, creado_en, actualizado_en) "
                + "SELECT x.lid, l.empresa_id, l.sucursal_id, l.conteo_id, x.cid, NULL, l.cantidad_contada, l.no_contado, l.existencia_foto, l.movimientos_durante, l.diferencia, l.contado_por, l.resolucion, l.creado_en, l.actualizado_en "
                + $"FROM inv_conteo_linea l JOIN ({origen}) x WHERE l.id = UNHEX('{Hex(linea)}');");
        }

        foreach (var (nueva, propio) in pares)
        {
            var copia = modelo.DeepClone().AsObject();
            copia["lineaId"] = nueva.ToString();
            copia["conceptoId"] = propio.ToString();
            lineas.Add(copia);
        }

        Assert.Equal(total, await e.ContarAsync("inv_conteo_linea", $"conteo_id = UNHEX('{Hex(conteo)}')"));
    }

    private static int LineasDe(EventoNuevo parte, string tabla) => JsonNode.Parse(parte.Cuerpo)!["filas"]![tabla]!.AsArray().Count;

    [Fact(Timeout = 900_000)]
    public Task IT_876b_SYN_002_7_3_un_ajuste_de_6000_lineas_no_se_restaura_con_lotes_faltantes_y_se_recupera_completo_al_llegar_todos() =>
        ProbarAsync("ajuste", "inv_ajuste", "inv_ajuste_linea", EventosDeInventarios.AjusteAutorizado, "ajusteId");

    [Fact(Timeout = 900_000)]
    public Task IT_876b_SYN_002_7_3_un_conteo_de_6000_lineas_no_se_restaura_con_lotes_faltantes_y_se_recupera_completo_al_llegar_todos() =>
        ProbarAsync("conteo", "inv_conteo", "inv_conteo_linea", EventosDeInventarios.ConteoCerrado, "conteoId");

    private async Task ProbarAsync(string documento, string tabla, string tablaDeLineas, string tipoPrincipal, string propiedadId)
    {
        using var e = await OperarAsync();
        var bandeja = await BandejaAsync(e);
        var original = bandeja.First(x => x.Tipo == tipoPrincipal);
        var cuerpo = JsonNode.Parse(original.Datos)!;
        var id = Guid.Parse((string)cuerpo[propiedadId]!);
        if (documento == "ajuste")
        {
            await AjusteAGrandeAsync(e, cuerpo, Lineas);
        }
        else
        {
            await ConteoAGrandeAsync(e, cuerpo, Lineas);
        }

        var idsDeLaSucursal = await LeerAsync(e, $"SELECT HEX(id) FROM {tablaDeLineas} WHERE {propiedadId.Replace("Id", "_id", StringComparison.Ordinal)} = UNHEX('{Hex(id)}') ORDER BY id");
        Assert.Equal(Lineas, idsDeLaSucursal.Count);
        var partes = await PublicarPartesAsync(e, original, cuerpo);
        Assert.True(partes.Count >= 4);
        Assert.Equal(Lineas, partes.Sum(p => LineasDe(p, tablaDeLineas)));
        var sobres = partes.Select((p, i) => Sobre(original, p, i)).ToList();
        const int Faltante = 2;
        var delLoteFaltante = LineasDe(partes[Faltante], tablaDeLineas);

        // El central: lo anterior y todos los eventos del documento menos un lote del medio.
        await VaciarAsync(e);
        await AplicarTodoAsync(e, bandeja.Where(x => x.Secuencia < original.Secuencia));
        foreach (var (sobre, i) in sobres.Select((s, i) => (s, i)).Where(x => x.i != Faltante))
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobre)).Tipo);
        }

        // Guardado: lo que espera el hecho, sin marca de completado (BR-INV-001: el hecho no esta completo).
        Assert.Equal(Lineas.ToString(CultureInfo.InvariantCulture), (await LeerAsync(e, $"SELECT lineas_esperadas FROM {tabla} WHERE id = UNHEX('{Hex(id)}')"))[0]);
        Assert.Equal("NULL", (await LeerAsync(e, $"SELECT completado_en FROM {tabla} WHERE id = UNHEX('{Hex(id)}')"))[0]);

        // Estado visible: faltan N lineas, no «completo».
        var estado = (await LeerCentralAsync(e, (sql, ct) => LotesDeInventarios.EstadoVisibleAsync(sql, original.EmpresaId, original.SucursalId, documento, id, ct)))!;
        Assert.False(estado.Completo);
        Assert.Equal(Lineas - delLoteFaltante, estado.LineasRecibidas);
        Assert.Equal(delLoteFaltante, estado.Faltan);
        Assert.Equal($"faltan {delLoteFaltante} líneas", estado.Texto);

        // Restauracion: el documento incompleto se deja pendiente, se reporta y no se entrega.
        var plan = await LeerCentralAsync(e, (sql, ct) => RestauracionDeInventarios.PlanAsync(sql, original.EmpresaId, original.SucursalId, ct));
        Assert.Contains(plan.Pendientes, p => p.Id == id && p.Documento == documento && p.Faltan == delLoteFaltante);
        Assert.DoesNotContain(plan.Completos, p => p.Id == id);
        Assert.Null(await LeerCentralAsync(e, (sql, ct) => RestauracionDeInventarios.RestaurarAsync(sql, original.EmpresaId, original.SucursalId, documento, id, ct)));

        // El total del hecho lo fijo el principal: un lote que trae otro se rechaza y no lo sobrescribe.
        var torcido = JsonNode.Parse(sobres[Faltante].Datos)!;
        torcido["lineasTotales"] = Lineas - 1;
        var rechazo = await AplicarAsync(e, sobres[Faltante] with { Datos = torcido.ToJsonString() });
        Assert.Equal(TipoDeAplicacion.Error, rechazo.Tipo);
        Assert.Equal(Lineas.ToString(CultureInfo.InvariantCulture), (await LeerAsync(e, $"SELECT lineas_esperadas FROM {tabla} WHERE id = UNHEX('{Hex(id)}')"))[0]);

        // Llega el lote que faltaba (y se repite): el documento queda completo, con su marca, y se restaura con todas sus lineas.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobres[Faltante])).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobres[Faltante])).Tipo);
        Assert.NotEqual("NULL", (await LeerAsync(e, $"SELECT completado_en FROM {tabla} WHERE id = UNHEX('{Hex(id)}')"))[0]);
        Assert.Equal(Lineas.ToString(CultureInfo.InvariantCulture), (await LeerAsync(e, $"SELECT lineas_esperadas FROM {tabla} WHERE id = UNHEX('{Hex(id)}')"))[0]);
        var completo = (await LeerCentralAsync(e, (sql, ct) => LotesDeInventarios.EstadoVisibleAsync(sql, original.EmpresaId, original.SucursalId, documento, id, ct)))!;
        Assert.True(completo.Completo);
        Assert.Equal(0, completo.Faltan);
        Assert.Equal("completo", completo.Texto);
        // Aislamiento (BR-CORE-001 y 002): las esperadas solo se ven con la empresa y la sucursal del documento.
        Assert.Equal(Lineas, await LeerCentralAsync(e, (sql, ct) => LotesDeInventarios.EsperadasAsync(sql, original.EmpresaId, original.SucursalId, tipoPrincipal, id, ct)));
        Assert.Null(await LeerCentralAsync(e, (sql, ct) => LotesDeInventarios.EsperadasAsync(sql, original.EmpresaId, Guid.NewGuid(), tipoPrincipal, id, ct)));
        Assert.Null(await LeerCentralAsync(e, (sql, ct) => LotesDeInventarios.EsperadasAsync(sql, Guid.NewGuid(), original.SucursalId, tipoPrincipal, id, ct)));
        var despues = await LeerCentralAsync(e, (sql, ct) => RestauracionDeInventarios.PlanAsync(sql, original.EmpresaId, original.SucursalId, ct));
        Assert.Contains(despues.Completos, p => p.Id == id);
        Assert.DoesNotContain(despues.Pendientes, p => p.Id == id);
        var filas = await LeerCentralAsync(e, (sql, ct) => RestauracionDeInventarios.RestaurarAsync(sql, original.EmpresaId, original.SucursalId, documento, id, ct));
        Assert.NotNull(filas);
        Assert.Equal(Lineas, filas![tablaDeLineas]!.AsArray().Count);
        Assert.Single(filas[tabla]!.AsArray());
        Assert.Equal(idsDeLaSucursal.Order(), filas[tablaDeLineas]!.AsArray().Select(f => Guid.Parse((string)f!["id"]!).ToString("N").ToUpperInvariant()).Order());
    }

    [Fact(Timeout = 270_000)]
    public async Task IT_876b_SYN_002_7_3_un_documento_que_no_viajo_en_lotes_queda_sin_lineas_esperadas_y_se_restaura_completo()
    {
        using var e = await OperarAsync();
        var bandeja = await BandejaAsync(e);
        await VaciarAsync(e);
        await AplicarTodoAsync(e, bandeja);
        Assert.Equal(0, await e.ContarAsync("inv_conteo", "lineas_esperadas IS NOT NULL OR completado_en IS NOT NULL"));
        Assert.Equal(0, await e.ContarAsync("inv_ajuste", "lineas_esperadas IS NOT NULL OR completado_en IS NOT NULL"));
        var principal = bandeja.First(x => x.Tipo == EventosDeInventarios.ConteoAutorizado);
        var plan = await LeerCentralAsync(e, (sql, ct) => RestauracionDeInventarios.PlanAsync(sql, principal.EmpresaId, principal.SucursalId, ct));
        Assert.Empty(plan.Pendientes);
        Assert.Contains(plan.Completos, p => p.Documento == "conteo");
        Assert.Contains(plan.Completos, p => p.Documento == "ajuste");
        Assert.All(plan.Completos, p => Assert.Equal("completo", p.Texto));
        var conteo = plan.Completos.First(p => p.Documento == "conteo");
        var filas = await LeerCentralAsync(e, (sql, ct) => RestauracionDeInventarios.RestaurarAsync(sql, principal.EmpresaId, principal.SucursalId, "conteo", conteo.Id, ct));
        Assert.NotNull(filas);
        Assert.True(filas!["inv_conteo_linea"]!.AsArray().Count >= 1);
    }
}

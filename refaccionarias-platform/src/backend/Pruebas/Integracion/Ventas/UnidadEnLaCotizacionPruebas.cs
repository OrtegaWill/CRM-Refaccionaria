using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Ventas.Aplicacion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-608 (SPEC-VEN-004 §4, §5 y §7 filas 1 y 2; FR-VEN-017; BR-VEN-014; BR-VEN-007): la unidad del cliente en la cotización. Cliente con «exige unidad» sin unidad: 422
/// <c>ven.unidad.requerida</c> y nada creado (al crear y al editar); con unidad se guarda la copia, el detalle la devuelve de la copia (no de TER), la preparación de la conversión entrega
/// <c>unidadId</c> y el evento, el central y la línea base la llevan como campo opcional. Literales propios (L4), reloj del escenario (L25); datos ficticios.
/// </summary>
public sealed class UnidadEnLaCotizacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/cotizaciones";
    private static readonly string[] PermisosDeUnidades = ["ter.unidad.administrar", "ter.tercero.consultar"];

    private sealed record Mundo(EscenarioDeSesion E, Tienda T, string Vendedor, string Producto, string Exigente, string Libre, string UnidadPropia, string UnidadAjena, string Unidades);

    /// <summary>Tienda con un producto de 100, serie y vigencia de cotización; el cliente «exigente» con la marca y su unidad U1-608, y el «libre» sin marca con UD-608.</summary>
    private async Task<Mundo> PrepararAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("vendedor608", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear", "ter.tercero.consultar"]);
        var producto = await e.ProductoAsync(t, "UNI-608", 100m, existencia: 50m);
        var exigente = await e.ClienteAsync(t, "Flotilla Ficticia 608", new { exigeUnidad = true, version = 0 });
        var libre = await e.ClienteAsync(t, "Transportes Ficticios 608");
        var unidades = await e.UsuarioConLimitesAsync("unidades608", PermisosDeUnidades);
        var (_, propia) = await e.TipoYUnidadAsync(unidades, exigente, "U1-608");
        var (_, ajena) = await e.TipoYUnidadAsync(unidades, libre, "UD-608");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5)); // la propiedad de la unidad ya rige al cotizar
        return new Mundo(e, t, vendedor, producto, exigente, libre, propia, ajena, unidades);
    }

    private static Dictionary<string, object?> Alta(Mundo m, string id, string cliente, string? unidad)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["cotizacionId"] = id,
            ["clienteId"] = cliente,
            ["lineas"] = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m } },
            ["totalEsperado"] = 100m,
        };
        if (unidad is not null)
        {
            cuerpo["unidadId"] = unidad;
        }

        return cuerpo;
    }

    private static Task<RespuestaHttp> CotizarAsync(Mundo m, string id, string cliente, string? unidad) => m.E.ConClaveAsync(HttpMethod.Post, Ruta, m.Vendedor, Alta(m, id, cliente, unidad), null);

    private static async Task<JsonElement> EventoAsync(EscenarioDeSesion e, string tipo, string id) =>
        JsonElement.Parse(await e.ConsultarEscalarAsync<string>(
            $"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.cotizacionId')) = '{id}' ORDER BY secuencia DESC LIMIT 1"));

    private static string Copia(string id, string identificador) =>
        $"id = UUID_TO_BIN('{id}') AND unidad_identificador = '{identificador}' AND unidad_descripcion = 'Unidad de prueba'";

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_014_cliente_que_exige_unidad_cotiza_sin_unidad_y_responde_422_sin_crear_nada_y_sin_la_marca_cotiza_sin_unidad()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        var sin = await CotizarAsync(m, EscenarioVentas.NuevoId(), m.Exigente, null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.requerida"), (sin.Estado, sin.Codigo));
        var deOtro = await CotizarAsync(m, EscenarioVentas.NuevoId(), m.Exigente, m.UnidadAjena);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.cotizacion.unidad_no_valida"), (deOtro.Estado, deOtro.Codigo)); // D1: el código que ya usa la pantalla
        Assert.Equal(0, await e.ContarAsync("ven_cotizacion"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.cotizacion.%'"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'ven_cotizacion'"));
        Assert.Equal("1", await e.ConsultarEscalarAsync<string>("SELECT CAST(siguiente AS CHAR) FROM core_serie_folio WHERE tipo_documento = 'ven.cotizacion'"));

        var libre = EscenarioVentas.NuevoId();
        var bien = await CotizarAsync(m, libre, m.Libre, null);
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal(JsonValueKind.Null, bien.Cuerpo.GetProperty("unidad").ValueKind);
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", $"id = UUID_TO_BIN('{libre}') AND unidad_id IS NULL AND unidad_identificador IS NULL AND unidad_descripcion IS NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task FR_VEN_017_con_unidad_se_guarda_la_copia_el_detalle_la_lee_de_la_copia_el_evento_la_lleva_y_la_conversion_entrega_unidadId()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = EscenarioVentas.NuevoId();

        var r = await CotizarAsync(m, id, m.Exigente, m.UnidadPropia);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", Copia(id, "U1-608") + $" AND unidad_id = UUID_TO_BIN('{m.UnidadPropia}')"));
        var creada = await EventoAsync(e, "ven.cotizacion.creada", id);
        Assert.Equal((m.UnidadPropia, "U1-608", "Unidad de prueba"), (creada.GetProperty("unidadId").GetString(), creada.GetProperty("unidadIdentificador").GetString(), creada.GetProperty("unidadDescripcion").GetString()));

        // La unidad cambia de datos y de propietario en TER: el detalle sigue devolviendo la copia.
        await e.EjecutarAsync($"UPDATE ter_unidad SET identificador = 'OTRA-608', descripcion = 'Otra descripción' WHERE id = UUID_TO_BIN('{m.UnidadPropia}')");
        var cambio = await e.PublicarAsync($"/api/v1/ter/unidades/{m.UnidadPropia}/cambiar-propietario", m.Unidades, new { nuevoPropietarioId = m.Libre, motivo = "Venta de la unidad", version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        var detalle = await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor);
        Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
        var unidad = detalle.Cuerpo.GetProperty("unidad");
        Assert.Equal((m.UnidadPropia, "U1-608", "Unidad de prueba"), (unidad.GetProperty("id").GetString(), unidad.GetProperty("identificador").GetString(), unidad.GetProperty("descripcion").GetString()));
        Assert.Equal(m.UnidadPropia, detalle.Cuerpo.GetProperty("unidadId").GetString());

        // La preparación de la conversión entrega la unidad para que la pantalla la mande al confirmar (el servidor no la hereda, IT-598 D3).
        var conversion = await e.PublicarAsync($"{Ruta}/{id}/convertir", m.Vendedor, new { });
        Assert.True(conversion.Estado == HttpStatusCode.OK, conversion.Texto);
        Assert.Equal(m.UnidadPropia, conversion.Cuerpo.GetProperty("venta").GetProperty("unidadId").GetString());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_014_D5_la_cotizacion_abierta_sin_unidad_se_conserva_y_al_editarla_sin_unidad_responde_422_y_con_unidad_guarda_la_copia()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        // Cotizada al libre (sin marca) y después el cliente pasa a exigir la unidad.
        var id = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await CotizarAsync(m, id, m.Libre, null)).Estado);
        var marca = await e.ReemplazarAsync($"/api/v1/ter/terceros/{m.Libre}/condiciones", m.T.Admin, new { cliente = new { exigeUnidad = true, version = 0 }, motivo = "Ahora exige la unidad" });
        Assert.True(marca.Estado == HttpStatusCode.OK, marca.Texto);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor)).Estado);

        var lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m } };
        var sin = await e.ConClaveAsync(HttpMethod.Put, $"{Ruta}/{id}", m.Vendedor, new { lineas, totalEsperado = 100m, version = 1 }, null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.requerida"), (sin.Estado, sin.Codigo));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", $"id = UUID_TO_BIN('{id}') AND version = 1 AND unidad_id IS NULL"));

        var con = await e.ConClaveAsync(HttpMethod.Put, $"{Ruta}/{id}", m.Vendedor, new { unidadId = m.UnidadAjena, lineas, totalEsperado = 100m, version = 1 }, null);
        Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", Copia(id, "UD-608") + " AND version = 2"));
        var actualizada = await EventoAsync(e, "ven.cotizacion.actualizada", id);
        Assert.Equal("UD-608", actualizada.GetProperty("unidadIdentificador").GetString());

        // null explícito borra la unidad: el cliente la exige, así que no se permite.
        var borrar = await e.ConClaveAsync(HttpMethod.Put, $"{Ruta}/{id}", m.Vendedor, new Dictionary<string, object?> { ["unidadId"] = null, ["lineas"] = lineas, ["totalEsperado"] = 100m, ["version"] = 2 }, null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.requerida"), (borrar.Estado, borrar.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_608_el_central_y_la_linea_base_conservan_la_copia_y_un_evento_o_bloque_anterior_sin_los_campos_se_carga_con_nulo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await CotizarAsync(m, id, m.Exigente, m.UnidadPropia)).Estado);
        var creada = (await BandejaAsync(e, "ven.cotizacion.creada")).Single();
        string[] cotizaciones = ["ven_cotizacion_linea_autorizacion", "ven_cotizacion_linea_impuesto", "ven_cotizacion_linea", "ven_cotizacion"];
        var conCopia = Copia(id, "U1-608");
        var sinCopia = $"id = UUID_TO_BIN('{id}') AND unidad_id = UUID_TO_BIN('{m.UnidadPropia}') AND unidad_identificador IS NULL AND unidad_descripcion IS NULL";

        // Central: el evento con los campos escribe la copia; uno anterior a IT-608 se aplica y la deja nula.
        foreach (var (sobre, condicion) in new[] { (creada, conCopia), (SinCampos(creada), sinCopia) })
        {
            await VaciarAsync(e, cotizaciones);
            await AplicadoAsync(e, sobre);
            Assert.Equal(1, await e.ContarAsync("ven_cotizacion", condicion));
        }

        // Actualizada en el central: lleva la copia del evento.
        await VaciarAsync(e, cotizaciones);
        await AplicadoAsync(e, creada);
        var actualizada = Con(creada, c => c["unidadIdentificador"] = "U9-608") with { Tipo = "ven.cotizacion.actualizada" };
        actualizada = Con(actualizada, c => c["version"] = 2);
        await AplicadoAsync(e, actualizada);
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", $"id = UUID_TO_BIN('{id}') AND unidad_identificador = 'U9-608' AND version = 2"));

        // Línea base: el bloque de cotizaciones trae la copia y uno anterior sin las columnas se carga con nulo.
        await VaciarAsync(e, cotizaciones);
        await AplicadoAsync(e, creada);
        var bloques = await e.EnOperacionAsync(async s =>
        {
            var lista = new List<BloqueDeLineaBase>();
            await foreach (var b in s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeVentas>().Single().ExportarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None))
            {
                lista.Add(b);
            }

            return lista;
        });
        var deCotizaciones = bloques.Single(b => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString() == "ven_cotizacion");
        Assert.Equal("U1-608", JsonElement.Parse(deCotizaciones.Contenido).GetProperty("filas")[0].GetProperty("unidad_identificador").GetString());
        var sinColumnas = JsonNode.Parse(deCotizaciones.Contenido)!;
        Assert.True(sinColumnas["filas"]![0]!.AsObject().Remove("unidad_identificador"));
        Assert.True(sinColumnas["filas"]![0]!.AsObject().Remove("unidad_descripcion"));
        var contexto = new ContextoDeCarga(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        foreach (var (bloque, condicion) in new[] { (deCotizaciones, conCopia), (deCotizaciones with { Contenido = sinColumnas.ToJsonString() }, sinCopia) })
        {
            await VaciarAsync(e, cotizaciones);
            _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    await s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeVentas>().Single().CargarAsync(bloque, contexto, ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None));
            Assert.Equal(1, await e.ContarAsync("ven_cotizacion", condicion));
        }
    }

    private static SobreDeEvento SinCampos(SobreDeEvento sobre) => Con(sobre, c =>
    {
        _ = c.AsObject().Remove("unidadIdentificador");
        _ = c.AsObject().Remove("unidadDescripcion");
    });

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static Task VaciarAsync(EscenarioDeSesion e, params string[] tablas) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e, string tipo)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            $"SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}' ORDER BY secuencia",
            conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
                await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9)));
        }

        return sobres;
    }

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                resultado = await s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        Assert.True(resultado!.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {resultado.Tipo} {resultado.Detalle} {resultado.Referencia}");
    }
}

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Ventas.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-201, SPEC-VEN-002 §14 (CP-VEN-54, criterios 1 a 8): el contexto de la búsqueda guardado en la cotización. Los nombres del contrato van escritos aquí (L4); el tipo es de prueba y ajeno a
/// cualquier extensión. Datos ficticios.
/// </summary>
public sealed class CotizacionContextoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/cotizaciones";
    private const string Tipo = "prueba.contexto_1";
    private const string Id = "0193a111-2222-7333-8444-555566667777";
    private const string Texto = "Contexto ficticio ZQX 9000 de prueba";
    private const string OtroId = "0193b111-2222-7333-8444-555566668888";
    private const string OtroTexto = "Otro contexto ficticio WKY 7000";

    private sealed record Mundo(EscenarioDeSesion E, Tienda T, string Vendedor, string Cliente, string Producto);

    private async Task<Mundo> PrepararAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear", "ter.tercero.consultar"]);
        var cliente = await e.ClienteAsync(t, "Cliente de contexto");
        var producto = await e.ProductoAsync(t, "CTX-1", 100m, existencia: 100m, costo: 47.31m);
        return new Mundo(e, t, vendedor, cliente, producto);
    }

    private static object Contexto(string? tipo = Tipo, string? id = Id, string? texto = Texto) => new { tipo, id, texto };

    /// <summary>Un diccionario para distinguir el campo ausente del <c>null</c> explícito.</summary>
    private static Dictionary<string, object?> Alta(Mundo m, string id, string linea, string? unidad = null)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["cotizacionId"] = id,
            ["clienteId"] = m.Cliente,
            ["lineas"] = new[] { new { lineaId = linea, conceptoId = m.Producto, cantidad = 2m } },
            ["totalEsperado"] = 200m,
        };
        if (unidad is not null)
        {
            cuerpo["unidadId"] = unidad;
        }

        return cuerpo;
    }

    private static Task<RespuestaHttp> PublicarAsync(Mundo m, Dictionary<string, object?> cuerpo, string? clave = null) => m.E.ConClaveAsync(HttpMethod.Post, Ruta, m.Vendedor, cuerpo, clave);

    private static async Task<(string Id, string Linea, RespuestaHttp Respuesta)> CotizadaAsync(Mundo m, object? contexto, string? unidad = null)
    {
        var id = EscenarioVentas.NuevoId();
        var linea = EscenarioVentas.NuevoId();
        var cuerpo = Alta(m, id, linea, unidad);
        if (contexto is not null)
        {
            cuerpo["contextoDeBusqueda"] = contexto;
        }

        var r = await PublicarAsync(m, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id, linea, r);
    }

    private static Dictionary<string, object?> Correccion(Mundo m, int version) => new()
    {
        ["lineas"] = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 2m } },
        ["totalEsperado"] = 200m,
        ["version"] = version,
    };

    private static Task<RespuestaHttp> CorregirAsync(Mundo m, string id, Dictionary<string, object?> cuerpo) => m.E.ReemplazarAsync($"{Ruta}/{id}", m.Vendedor, cuerpo);

    private static (string?, string?, string?) Leido(JsonElement raiz)
    {
        var c = raiz.GetProperty("contextoDeBusqueda");
        if (c.ValueKind == JsonValueKind.Null)
        {
            return (null, null, null);
        }

        Assert.Equal(["id", "texto", "tipo"], c.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        return (c.GetProperty("tipo").GetString(), c.GetProperty("id").GetString(), c.GetProperty("texto").GetString());
    }

    private static async Task<IReadOnlyList<string>> TextosDelPdfAsync(Mundo m, string id, string? unidad = null)
    {
        var detalle = (await m.E.EnProcesoAsync(m.Vendedor, async s => Plataforma.Compartido.Resultado.Correcto((await s.GetRequiredService<ConsultarCotizaciones>().ObtenerAsync(Guid.Parse(id), CancellationToken.None))!))).Valor;
        return GeneradorDePdfDeCotizacion.Textos(new DatosDelPdf(detalle, new DateOnly(2026, 12, 2), null, unidad, null, new EncabezadoDelNegocio(null, null)));
    }

    private static async Task<JsonElement> EventoAsync(Mundo m, string tipo) =>
        JsonElement.Parse(await m.E.ConsultarEscalarAsync<string>($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}' ORDER BY secuencia DESC LIMIT 1"));

    private static async Task<JsonElement> BitacoraAsync(Mundo m, string accion, string columna) =>
        JsonElement.Parse(await m.E.ConsultarEscalarAsync<string>($"SELECT CAST({columna} AS CHAR) FROM core_bitacora WHERE entidad = 'ven_cotizacion' AND accion = '{accion}' ORDER BY creado_en DESC LIMIT 1"));

    private static Task<long> GuardadasAsync(Mundo m, string id, string tipo, string identificador, string texto) =>
        m.E.ContarAsync("ven_cotizacion", $"id = UUID_TO_BIN('{id}') AND contexto_tipo = '{tipo}' AND contexto_id = UUID_TO_BIN('{identificador}') AND contexto_texto = '{texto}'");

    private static Task<long> SinContextoAsync(Mundo m, string id) =>
        m.E.ContarAsync("ven_cotizacion", $"id = UUID_TO_BIN('{id}') AND contexto_tipo IS NULL AND contexto_id IS NULL AND contexto_texto IS NULL");

    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_54_el_alta_guarda_el_contexto_la_consulta_lo_devuelve_el_pdf_lo_imprime_y_van_en_evento_y_bitacora()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var unidades = await e.UsuarioConLimitesAsync("unidades", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, unidad) = await e.TipoYUnidadAsync(unidades, m.Cliente, "UNI-CTX");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));

        // El texto se guarda recortado.
        var (id, _, creada) = await CotizadaAsync(m, Contexto(texto: $"  {Texto}  "), unidad);
        Assert.Equal((Tipo, Id, Texto), Leido(creada.Cuerpo));
        var leida = await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor);
        Assert.Equal((Tipo, Id, Texto), Leido(leida.Cuerpo));
        Assert.Equal(unidad, leida.Propiedad("unidadId"));
        Assert.Equal(1, await GuardadasAsync(m, id, Tipo, Id, Texto));

        Assert.Equal((Tipo, Id, Texto), Leido(await EventoAsync(m, "ven.cotizacion.creada")));
        Assert.Equal((Tipo, Id, Texto), Leido(await BitacoraAsync(m, "crear", "valores_nuevos")));

        var pdf = await e.ObtenerAsync($"{Ruta}/{id}/pdf", m.Vendedor);
        Assert.Equal(HttpStatusCode.OK, pdf.Estado);
        var conUnidad = await TextosDelPdfAsync(m, id, "UNI-CTX");
        var posicion = conUnidad.ToList().IndexOf(Texto); // la línea es el texto tal cual, sin rótulo
        Assert.True(posicion > 0, string.Join('\n', conUnidad));
        Assert.StartsWith("Unidad: UNI-CTX", conUnidad[posicion - 1], StringComparison.Ordinal);
        var sinUnidad = await TextosDelPdfAsync(m, id);
        Assert.Equal("Cliente: Cliente de contexto", sinUnidad[sinUnidad.ToList().IndexOf(Texto) - 1]);
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_VEN_002_14_sin_contexto_todo_es_como_antes_y_la_huella_guardada_es_la_de_antes()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea, creada) = await CotizadaAsync(m, null);
        Assert.Equal(JsonValueKind.Null, creada.Cuerpo.GetProperty("contextoDeBusqueda").ValueKind);
        Assert.Equal(1, await SinContextoAsync(m, id));
        Assert.Equal(JsonValueKind.Null, (await EventoAsync(m, "ven.cotizacion.creada")).GetProperty("contextoDeBusqueda").ValueKind);

        // La huella de un alta sin contexto es la que se calculaba antes de existir el campo (literal propio, L4): las ya guardadas siguen valiendo.
        var antes = $"{id}|{m.Cliente}||200|\n{linea}|{m.Producto}|2|-|-";
        var esperada = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(antes)));
        Assert.Equal(esperada, await e.ConsultarEscalarAsync<string>($"SELECT huella FROM ven_cotizacion WHERE id = UUID_TO_BIN('{id}')"));

        var explicito = Alta(m, id, linea);
        explicito["contextoDeBusqueda"] = null;
        var repetida = await PublicarAsync(m, explicito);
        Assert.True(repetida.Estado == HttpStatusCode.Created, repetida.Texto);
        Assert.Equal(creada.Propiedad("folio"), repetida.Propiedad("folio"));

        var textos = await TextosDelPdfAsync(m, id);
        var cliente = textos.ToList().IndexOf("Cliente: Cliente de contexto");
        Assert.Equal("Código", textos[cliente + 1]); // sin contexto el documento no cambia: tras el cliente sigue la tabla

        var editada = await CorregirAsync(m, id, Correccion(m, 1));
        Assert.True(editada.Estado == HttpStatusCode.OK, editada.Texto);
        Assert.Equal(JsonValueKind.Null, editada.Cuerpo.GetProperty("contextoDeBusqueda").ValueKind);
        var preparada = await e.PublicarAsync($"{Ruta}/{id}/convertir", m.Vendedor, new { });
        Assert.True(preparada.Estado == HttpStatusCode.OK, preparada.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_VEN_002_14_corregir_sin_el_campo_conserva_con_null_borra_y_con_otro_objeto_reemplaza_con_evento_y_bitacora()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, _) = await CotizadaAsync(m, Contexto());

        var conserva = await CorregirAsync(m, id, Correccion(m, 1));
        Assert.True(conserva.Estado == HttpStatusCode.OK, conserva.Texto);
        Assert.Equal((Tipo, Id, Texto), Leido(conserva.Cuerpo));
        Assert.Equal(1, await GuardadasAsync(m, id, Tipo, Id, Texto));
        Assert.Equal((Tipo, Id, Texto), Leido(await EventoAsync(m, "ven.cotizacion.actualizada")));

        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var cambio = Correccion(m, 2);
        cambio["contextoDeBusqueda"] = Contexto("otro.tipo", OtroId, OtroTexto);
        var reemplaza = await CorregirAsync(m, id, cambio);
        Assert.True(reemplaza.Estado == HttpStatusCode.OK, reemplaza.Texto);
        Assert.Equal(("otro.tipo", OtroId, OtroTexto), Leido(reemplaza.Cuerpo));
        Assert.Equal(1, await GuardadasAsync(m, id, "otro.tipo", OtroId, OtroTexto));
        Assert.Equal(("otro.tipo", OtroId, OtroTexto), Leido(await EventoAsync(m, "ven.cotizacion.actualizada")));
        Assert.Equal((Tipo, Id, Texto), Leido(await BitacoraAsync(m, "editar", "valores_anteriores")));
        Assert.Equal(("otro.tipo", OtroId, OtroTexto), Leido(await BitacoraAsync(m, "editar", "valores_nuevos")));

        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var borrado = Correccion(m, 3);
        borrado["contextoDeBusqueda"] = null;
        var borra = await CorregirAsync(m, id, borrado);
        Assert.True(borra.Estado == HttpStatusCode.OK, borra.Texto);
        Assert.Equal((null, null, null), Leido(borra.Cuerpo));
        Assert.Equal(1, await SinContextoAsync(m, id));
        Assert.Equal((null, null, null), Leido(await EventoAsync(m, "ven.cotizacion.actualizada")));
        Assert.Equal(("otro.tipo", OtroId, OtroTexto), Leido(await BitacoraAsync(m, "editar", "valores_anteriores")));
        Assert.DoesNotContain(OtroTexto, await TextosDelPdfAsync(m, id));

        // Y se puede poner en una cotización que no lo tenía.
        var puesto = Correccion(m, 4);
        puesto["contextoDeBusqueda"] = Contexto();
        Assert.Equal((Tipo, Id, Texto), Leido((await CorregirAsync(m, id, puesto)).Cuerpo));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_VEN_002_14_cada_dato_no_valido_es_422_con_su_campo_sin_cotizacion_ni_folio_ni_evento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        (object Contexto, string Campo)[] casos =
        [
            (Contexto(tipo: null), "tipo"),
            (Contexto(tipo: ""), "tipo"),
            (Contexto(tipo: "a" + new string('b', 60)), "tipo"),
            (Contexto(tipo: "1prueba"), "tipo"),
            (Contexto(tipo: "_prueba"), "tipo"),
            (Contexto(tipo: "Prueba"), "tipo"),
            (Contexto(tipo: "prueba-guion"), "tipo"),
            (Contexto(tipo: "prueba dos"), "tipo"),
            (Contexto(tipo: "prueba\n"), "tipo"),
            (Contexto(id: null), "id"),
            (Contexto(id: "00000000-0000-0000-0000-000000000000"), "id"),
            (Contexto(id: "no-es-un-identificador"), "id"),
            (Contexto(texto: null), "texto"),
            (Contexto(texto: ""), "texto"),
            (Contexto(texto: "    "), "texto"),
            (Contexto(texto: new string('x', 201)), "texto"),
            (Contexto(texto: "dos\nrenglones"), "texto"),
            (Contexto(texto: "con\ttabulador"), "texto"),
            (Contexto(texto: "separador\u2028de renglón"), "texto"),
            (Contexto(texto: "nulo\u0000dentro"), "texto"),
        ];
        foreach (var (contexto, campo) in casos)
        {
            var cuerpo = Alta(m, EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId());
            cuerpo["contextoDeBusqueda"] = contexto;
            var r = await PublicarAsync(m, cuerpo);
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Codigo == "core.datos_invalidos", $"{JsonSerializer.Serialize(contexto)}: {r.Texto}");
            Assert.Contains($"\"contextoDeBusqueda.{campo}\"", r.Texto, StringComparison.Ordinal);
        }

        var vacio = Alta(m, EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId());
        vacio["contextoDeBusqueda"] = new { };
        var todos = await PublicarAsync(m, vacio);
        Assert.All(["tipo", "id", "texto"], campo => Assert.Contains($"\"contextoDeBusqueda.{campo}\"", todos.Texto, StringComparison.Ordinal));
        Assert.Equal(0, await e.ContarAsync("ven_cotizacion"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.cotizacion.%'"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'ven_cotizacion'"));

        // Los límites exactos valen, y el primer folio sigue sin consumirse.
        var tipoLargo = "a" + new string('9', 59);
        var textoLargo = new string('x', 200);
        var (id, _, creada) = await CotizadaAsync(m, Contexto(tipo: tipoLargo, texto: $" {textoLargo} "));
        Assert.Equal("S1C-000001", creada.Propiedad("folio"));
        Assert.Equal(1, await GuardadasAsync(m, id, tipoLargo, Id, textoLargo));

        // Corregir con un dato no válido no cambia nada.
        var cambio = Correccion(m, 1);
        cambio["contextoDeBusqueda"] = Contexto(texto: " ");
        var rechazada = await CorregirAsync(m, id, cambio);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (rechazada.Estado, rechazada.Codigo));
        Assert.Equal(1, await GuardadasAsync(m, id, tipoLargo, Id, textoLargo));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion", $"id = UUID_TO_BIN('{id}') AND version = 1"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.actualizada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_VEN_002_14_repetir_el_alta_con_el_mismo_contexto_responde_lo_mismo_y_con_otro_es_409()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea, creada) = await CotizadaAsync(m, Contexto());
        var (sin, lineaSin, _) = await CotizadaAsync(m, null);

        Dictionary<string, object?> Con(string cotizacion, string suLinea, object? contexto)
        {
            var cuerpo = Alta(m, cotizacion, suLinea);
            if (contexto is not null)
            {
                cuerpo["contextoDeBusqueda"] = contexto;
            }

            return cuerpo;
        }

        var igual = await PublicarAsync(m, Con(id, linea, Contexto(id: Id.ToUpperInvariant(), texto: $"{Texto} ")));
        Assert.True(igual.Estado == HttpStatusCode.Created, igual.Texto);
        Assert.Equal(creada.Propiedad("folio"), igual.Propiedad("folio"));
        foreach (var distinta in new[]
        {
            Con(id, linea, Contexto(tipo: "otro.tipo")), Con(id, linea, Contexto(id: OtroId)), Con(id, linea, Contexto(texto: OtroTexto)), Con(id, linea, null), Con(sin, lineaSin, Contexto()),
        })
        {
            var r = await PublicarAsync(m, distinta);
            Assert.Equal((HttpStatusCode.Conflict, "ven.cotizacion.ya_creada"), (r.Estado, r.Codigo));
        }

        Assert.Equal(2, await e.ContarAsync("ven_cotizacion"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.cotizacion.creada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_VEN_002_14_si_la_transaccion_falla_no_queda_contexto_ni_evento_ni_bitacora()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, _) = await CotizadaAsync(m, Contexto());
        await e.EjecutarAsync("CREATE TRIGGER falla_de_prueba BEFORE INSERT ON syn_bandeja_salida FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla de prueba'");

        var cambio = Correccion(m, 1);
        cambio["contextoDeBusqueda"] = Contexto("otro.tipo", OtroId, OtroTexto);
        Assert.Equal(HttpStatusCode.InternalServerError, (await CorregirAsync(m, id, cambio)).Estado);
        var alta = Alta(m, EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId());
        alta["contextoDeBusqueda"] = Contexto();
        Assert.Equal(HttpStatusCode.InternalServerError, (await PublicarAsync(m, alta)).Estado);

        Assert.Equal(1, await GuardadasAsync(m, id, Tipo, Id, Texto));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'ven_cotizacion' AND accion = 'editar'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ven_cotizacion' AND accion = 'crear'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_VEN_002_14_convertir_y_vender_no_cambia_el_contexto_ni_lo_lleva_al_documento_y_ya_no_se_corrige()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, creada) = await CotizadaAsync(m, Contexto());
        var lineaCotizada = creada.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var preparada = await e.PublicarAsync($"{Ruta}/{id}/convertir", m.Vendedor, new { });
        Assert.True(preparada.Estado == HttpStatusCode.OK, preparada.Texto);
        Assert.DoesNotContain(Texto, preparada.Texto, StringComparison.Ordinal);

        Task<RespuestaHttp> VenderAsync(string documento) => e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", m.Vendedor,
            new { documentoId = documento, cotizacionId = id, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m, cotizacionLineaId = lineaCotizada } }, totalEsperado = 100m, aCredito = false },
            null);

        var documento = EscenarioVentas.NuevoId();
        var parcial = await VenderAsync(documento);
        Assert.True(parcial.Estado == HttpStatusCode.Created, parcial.Texto);
        Assert.DoesNotContain(Texto, parcial.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("contextoDeBusqueda", (await e.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.Vendedor)).Texto, StringComparison.Ordinal);

        var cambio = Correccion(m, 2);
        cambio["contextoDeBusqueda"] = null;
        var conConversiones = await CorregirAsync(m, id, cambio);
        Assert.Equal((HttpStatusCode.Conflict, "ven.cotizacion.con_conversiones"), (conConversiones.Estado, conConversiones.Codigo));
        Assert.Equal(1, await GuardadasAsync(m, id, Tipo, Id, Texto));

        Assert.Equal(HttpStatusCode.Created, (await VenderAsync(EscenarioVentas.NuevoId())).Estado);
        var total = await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor);
        Assert.Equal("convertida", total.Propiedad("estado"));
        Assert.Equal((Tipo, Id, Texto), Leido(total.Cuerpo));
        var fuera = Correccion(m, 3);
        fuera["contextoDeBusqueda"] = Contexto("otro.tipo", OtroId, OtroTexto);
        var sinTransicion = await CorregirAsync(m, id, fuera);
        Assert.Equal((HttpStatusCode.Conflict, "ven.cotizacion.transicion_invalida"), (sinTransicion.Estado, sinTransicion.Codigo));
        Assert.Equal(1, await GuardadasAsync(m, id, Tipo, Id, Texto));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", $"tipo NOT IN ('ven.cotizacion.creada') AND CAST(cuerpo AS CHAR) LIKE '%{Texto}%'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_el_contexto_de_otra_sucursal_o_empresa_es_404_y_no_se_filtra()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var supervisor = await e.UsuarioConLimitesAsync("jefe", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear", "ven.cotizacion.consultar_todas"]);
        var otraSucursal = Guid.CreateVersion7();
        var otraEmpresa = Guid.CreateVersion7();
        string Fila(Guid cotizacion, Guid empresa, Guid sucursal) =>
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) VALUES (UUID_TO_BIN('{cotizacion}'), UUID_TO_BIN('{empresa}'), 'fisica', 'Cliente ajeno', 'activo', 'cliente ajeno', UTC_TIMESTAMP(3)); INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, huella, creado_en, version, contexto_tipo, contexto_id, contexto_texto) "
            + $"VALUES (UUID_TO_BIN('{cotizacion}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), 'X-', 1, 'X-1', UUID_TO_BIN('{cotizacion}'), 'Ajeno', 'abierta', '2099-01-01', 'MXN', 1, 1, 0, 0, 1, REPEAT('a', 64), UTC_TIMESTAMP(3), 1, '{Tipo}', UUID_TO_BIN('{Id}'), '{Texto}')";
        await e.EjecutarAsync(Fila(otraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId));
        await e.EjecutarAsync(Fila(otraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId));

        foreach (var ajena in new[] { otraSucursal.ToString(), otraEmpresa.ToString() })
        {
            var cambio = Correccion(m, 1);
            cambio["contextoDeBusqueda"] = null;
            foreach (var r in new[] { await e.ObtenerAsync($"{Ruta}/{ajena}", supervisor), await e.ObtenerAsync($"{Ruta}/{ajena}/pdf", supervisor), await e.ReemplazarAsync($"{Ruta}/{ajena}", supervisor, cambio) })
            {
                Assert.Equal(HttpStatusCode.NotFound, r.Estado);
                Assert.DoesNotContain(Texto, r.Texto, StringComparison.Ordinal);
            }

            Assert.Equal(1, await GuardadasAsync(m, ajena, Tipo, Id, Texto));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_VEN_002_14_una_cotizacion_anterior_a_la_migracion_se_lee_se_imprime_y_su_alta_se_puede_repetir()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea, creada) = await CotizadaAsync(m, null);

        // La base como estaba antes de ven/0013, con la cotización dentro, y la migración del producto aplicada sobre ella.
        await e.EjecutarAsync("ALTER TABLE ven_cotizacion DROP CHECK ck_ven_cotizacion_contexto_completo, DROP COLUMN contexto_tipo, DROP COLUMN contexto_id, DROP COLUMN contexto_texto");
        await e.EjecutarAsync(await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "ven", "0013_contexto_de_busqueda_en_cotizaciones.sql")));

        var leida = await e.ObtenerAsync($"{Ruta}/{id}", m.Vendedor);
        Assert.True(leida.Estado == HttpStatusCode.OK, leida.Texto);
        Assert.Equal((null, null, null), Leido(leida.Cuerpo));
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{id}/pdf", m.Vendedor)).Estado);
        var repetida = await PublicarAsync(m, Alta(m, id, linea));
        Assert.True(repetida.Estado == HttpStatusCode.Created, repetida.Texto);
        Assert.Equal(creada.Propiedad("folio"), repetida.Propiedad("folio"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion"));

        // Los tres datos van juntos también en la base.
        _ = await Assert.ThrowsAsync<MySqlConnector.MySqlException>(() => e.EjecutarAsync($"UPDATE ven_cotizacion SET contexto_texto = 'solo' WHERE id = UUID_TO_BIN('{id}')"));
    }
}

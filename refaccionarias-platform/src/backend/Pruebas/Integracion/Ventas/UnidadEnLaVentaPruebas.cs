using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-598 (SPEC-VEN-004 §5 y §7; US-VEN-030a; AC-V2-07 a 10): la unidad del cliente en el documento de venta. Cliente con «exige unidad» sin unidad, unidad de otro cliente o
/// inactiva: 422 y nada creado. La unidad válida se guarda con su copia (BR-VEN-007), viaja en <c>ven.documento.confirmado</c> y entra en la huella solo cuando viene. El crédito sigue
/// siendo del cliente. Literales propios (L4), reloj del escenario (L25); datos ficticios.
/// </summary>
public sealed class UnidadEnLaVentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/documentos";
    private static readonly string[] PermisosDeUnidades = ["ter.unidad.administrar", "ter.tercero.consultar"];

    private sealed record Mundo(EscenarioDeSesion E, Tienda T, string Producto, string Exigente, string Libre, string UnidadPropia, string UnidadAjena, string Unidades);

    /// <summary>Tienda con un producto de 100, el cliente «exigente» (con la marca) y su unidad U1-598, y el cliente «libre» (sin marca) con su unidad UD-598.</summary>
    private async Task<Mundo> PrepararAsync(bool conFinanzas = false)
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, conFinanzas: conFinanzas);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "UNI-598", 100m, existencia: 50m);
        var exigente = await e.ClienteAsync(t, "Flotilla Ficticia 598", new { exigeUnidad = true, version = 0 });
        var libre = await e.ClienteAsync(t, "Transportes Ficticios 598");
        var unidades = await e.UsuarioConLimitesAsync("unidades", PermisosDeUnidades);
        var (_, propia) = await e.TipoYUnidadAsync(unidades, exigente, "U1-598");
        var (_, ajena) = await e.TipoYUnidadAsync(unidades, libre, "UD-598");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5)); // el escenario fija la hora: la propiedad de la unidad ya rige al vender
        return new Mundo(e, t, producto, exigente, libre, propia, ajena, unidades);
    }

    private static object Cuerpo(Mundo m, string documentoId, string? cliente, string? unidad, decimal cantidad = 1m, bool aCredito = false) =>
        new
        {
            documentoId,
            clienteId = cliente,
            unidadId = unidad,
            lineas = new[] { new LineaDePrueba(m.Producto, cantidad, LineaId: documentoId).Cuerpo },
            totalEsperado = 100m * cantidad,
            aCredito,
        };

    private static Task<RespuestaHttp> VenderAsync(Mundo m, string documentoId, string? cliente, string? unidad, decimal cantidad = 1m, bool aCredito = false, string? clave = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, Ruta, m.T.Admin, Cuerpo(m, documentoId, cliente, unidad, cantidad, aCredito), clave);

    private static async Task<JsonElement> EventoAsync(EscenarioDeSesion e, string documentoId) =>
        JsonElement.Parse(await e.ConsultarEscalarAsync<string>(
            $"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'ven.documento.confirmado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.documentoId')) = '{documentoId}'"));

    private static async Task SinNadaCreadoAsync(EscenarioDeSesion e)
    {
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.documento.%'"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'ven_documento'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_07_BR_VEN_014_cliente_que_exige_unidad_sin_unidad_responde_422_y_no_se_crea_nada_y_sin_la_marca_se_vende_sin_unidad()
    {
        var m = await PrepararAsync(conFinanzas: true);
        using var e = m.E;
        await e.EjecutarAsync(CreditoDePrueba.Tablas);
        await e.EjecutarAsync($"INSERT INTO prueba_fin_linea (tercero_id, limite, saldo) VALUES (UUID_TO_BIN('{m.Exigente}'), 5000, 0)");

        // Con crédito disponible, de contado y a crédito: sin unidad no se confirma, y no se toca ni el folio, ni FIN, ni el inventario.
        foreach (var aCredito in new[] { false, true })
        {
            var r = await VenderAsync(m, EscenarioVentas.NuevoId(), m.Exigente, null, aCredito: aCredito);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.requerida"), (r.Estado, r.Codigo));
        }

        await SinNadaCreadoAsync(e);
        Assert.Equal(0, await e.ContarAsync("prueba_fin_documento"));
        Assert.Equal(1L, await e.FolioSiguienteAsync());

        // Sin la marca, la venta sin unidad sigue igual: el documento sin unidad y el evento con los campos nulos.
        var libre = EscenarioVentas.NuevoId();
        var bien = await VenderAsync(m, libre, m.Libre, null);
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{libre}') AND unidad_id IS NULL AND unidad_identificador IS NULL AND unidad_descripcion IS NULL"));
        Assert.Equal(JsonValueKind.Null, (await e.ObtenerAsync($"{Ruta}/{libre}", m.T.Admin)).Cuerpo.GetProperty("unidad").ValueKind);
        var ev = await EventoAsync(e, libre);
        Assert.Equal(JsonValueKind.Null, ev.GetProperty("unidadId").ValueKind);
        Assert.Equal(JsonValueKind.Null, ev.GetProperty("unidadIdentificador").ValueKind);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_08_BR_TER_004_unidad_de_otro_cliente_inexistente_inactiva_o_con_publico_en_general_responde_422_y_no_se_crea_nada()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (_, inactiva) = await e.TipoYUnidadAsync(m.Unidades, m.Exigente, "UI-598");
        await e.EjecutarAsync($"UPDATE ter_unidad SET estado = 'baja' WHERE id = UUID_TO_BIN('{inactiva}')");

        var deOtro = await VenderAsync(m, EscenarioVentas.NuevoId(), m.Exigente, m.UnidadAjena);
        var inexistente = await VenderAsync(m, EscenarioVentas.NuevoId(), m.Exigente, Guid.CreateVersion7().ToString());
        var publico = await VenderAsync(m, EscenarioVentas.NuevoId(), null, m.UnidadPropia);
        var apagada = await VenderAsync(m, EscenarioVentas.NuevoId(), m.Exigente, inactiva);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.no_es_del_cliente"), (deOtro.Estado, deOtro.Codigo));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.no_es_del_cliente"), (inexistente.Estado, inexistente.Codigo));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.no_es_del_cliente"), (publico.Estado, publico.Codigo));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.inactiva"), (apagada.Estado, apagada.Codigo));
        await SinNadaCreadoAsync(e);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TER_004_el_propietario_que_cuenta_es_el_de_la_fecha_de_la_venta_y_no_el_vigente_despues()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        // La unidad es del cliente exigente hoy y pasa al libre mañana (vigencia ya registrada): hoy solo el exigente puede venderle.
        var unidad = $"UUID_TO_BIN('{m.UnidadPropia}')";
        await e.EjecutarAsync($"UPDATE ter_unidad_propietario SET hasta = DATE_ADD(desde, INTERVAL 1 DAY) WHERE unidad_id = {unidad}");
        await e.EjecutarAsync(
            "INSERT INTO ter_unidad_propietario (id, empresa_id, unidad_id, tercero_id, desde, motivo, creado_en, version) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, unidad_id, UUID_TO_BIN('{m.Libre}'), hasta, 'Venta futura', creado_en, 1 FROM ter_unidad_propietario WHERE unidad_id = {unidad}");

        var delLibre = await VenderAsync(m, EscenarioVentas.NuevoId(), m.Libre, m.UnidadPropia);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.no_es_del_cliente"), (delLibre.Estado, delLibre.Codigo));
        var delExigente = await VenderAsync(m, EscenarioVentas.NuevoId(), m.Exigente, m.UnidadPropia);
        Assert.True(delExigente.Estado == HttpStatusCode.Created, delExigente.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_09_FR_VEN_017_el_documento_guarda_la_unidad_y_su_copia_el_evento_la_lleva_y_no_cambia_si_la_unidad_cambia_de_propietario()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = EscenarioVentas.NuevoId();

        var r = await VenderAsync(m, documento, m.Exigente, m.UnidadPropia, clave: "uni-598-a");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        const string Copia = "unidad_identificador = 'U1-598' AND unidad_descripcion = 'Unidad de prueba'";
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND unidad_id = UUID_TO_BIN('{m.UnidadPropia}') AND {Copia}"));
        var ev = await EventoAsync(e, documento);
        Assert.Equal((m.UnidadPropia, "U1-598", "Unidad de prueba"), (ev.GetProperty("unidadId").GetString(), ev.GetProperty("unidadIdentificador").GetString(), ev.GetProperty("unidadDescripcion").GetString()));

        // La unidad cambia de propietario y de datos en TER: el documento conserva su copia.
        var cambio = await e.PublicarAsync($"/api/v1/ter/unidades/{m.UnidadPropia}/cambiar-propietario", m.Unidades, new { nuevoPropietarioId = m.Libre, motivo = "Venta de la unidad", version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        await e.EjecutarAsync($"UPDATE ter_unidad SET identificador = 'OTRA-598', descripcion = 'Otra descripción' WHERE id = UUID_TO_BIN('{m.UnidadPropia}')");
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND unidad_id = UUID_TO_BIN('{m.UnidadPropia}') AND {Copia}"));
        await GetConLaCopiaAsync(m, documento);

        // Repetir la misma venta (otra clave, mismo contenido) responde la misma venta aunque la unidad ya sea de otro: la comprobación de repetición va antes.
        var repetida = await VenderAsync(m, documento, m.Exigente, m.UnidadPropia, clave: "uni-598-b");
        Assert.True(repetida.Estado == HttpStatusCode.Created, repetida.Texto);
        Assert.Equal(r.Propiedad("folio"), repetida.Propiedad("folio"));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
    }

    /// <summary>Punto 5: <c>GET /ven/documentos/{id}</c> devuelve la copia guardada, aunque la unidad ya haya cambiado en TER.</summary>
    private static async Task GetConLaCopiaAsync(Mundo m, string documento)
    {
        var detalle = await m.E.ObtenerAsync($"{Ruta}/{documento}", m.T.Admin);
        Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
        var unidad = detalle.Cuerpo.GetProperty("unidad");
        Assert.Equal((m.UnidadPropia, "U1-598", "Unidad de prueba"), (unidad.GetProperty("id").GetString(), unidad.GetProperty("identificador").GetString(), unidad.GetProperty("descripcion").GetString()));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_598_la_huella_cubre_la_unidad_repetir_el_documentoId_con_otra_unidad_o_sin_ella_es_409()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (_, otra) = await e.TipoYUnidadAsync(m.Unidades, m.Exigente, "U2-598");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var documento = EscenarioVentas.NuevoId();

        Assert.Equal(HttpStatusCode.Created, (await VenderAsync(m, documento, m.Exigente, m.UnidadPropia)).Estado);
        var conOtra = await VenderAsync(m, documento, m.Exigente, otra);
        Assert.Equal((HttpStatusCode.Conflict, "ven.documento.ya_confirmado"), (conOtra.Estado, conOtra.Codigo));

        // Sin unidad, en un cliente sin la marca: la venta anterior a la unidad conserva su huella (repetirla es la misma venta) y agregarle unidad es otra.
        var sinUnidad = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await VenderAsync(m, sinUnidad, m.Libre, null)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await VenderAsync(m, sinUnidad, m.Libre, null)).Estado);
        var agregada = await VenderAsync(m, sinUnidad, m.Libre, m.UnidadAjena);
        Assert.Equal((HttpStatusCode.Conflict, "ven.documento.ya_confirmado"), (agregada.Estado, agregada.Codigo));
        Assert.Equal(2, await e.ContarAsync("ven_documento"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND unidad_id = UUID_TO_BIN('{m.UnidadPropia}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V2_10_BR_FIN_002_con_unidad_el_credito_sigue_siendo_del_cliente_y_el_excedente_pide_autorizacion()
    {
        var m = await PrepararAsync(conFinanzas: true);
        using var e = m.E;
        await e.EjecutarAsync(CreditoDePrueba.Tablas);
        await e.EjecutarAsync($"INSERT INTO prueba_fin_linea (tercero_id, limite, saldo) VALUES (UUID_TO_BIN('{m.Exigente}'), 1000, 0)");

        var r = await VenderAsync(m, EscenarioVentas.NuevoId(), m.Exigente, m.UnidadPropia, cantidad: 15m, aCredito: true);
        Assert.Equal((HttpStatusCode.PreconditionRequired, "fin.credito.autorizar_excedente"), (r.Estado, r.Propiedad("accion")));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));

        // Dentro del disponible se confirma a crédito con la unidad.
        var dentro = EscenarioVentas.NuevoId();
        var bien = await VenderAsync(m, dentro, m.Exigente, m.UnidadPropia, cantidad: 5m, aCredito: true);
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{dentro}') AND a_credito = 1 AND unidad_id = UUID_TO_BIN('{m.UnidadPropia}')"));
        Assert.Equal(500m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM prueba_fin_linea"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_598_D4_en_caja_el_cliente_que_exige_unidad_la_manda_en_pos_ventas_y_sin_ella_responde_422()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var cliente = await e.ClienteAsync(m.T, "Flotilla Ficticia de Caja 598", new { exigeUnidad = true, version = 0 });
        var unidades = await e.UsuarioConLimitesAsync("unidades", PermisosDeUnidades);
        var (_, unidad) = await e.TipoYUnidadAsync(unidades, cliente, "UC-598");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        object Venta(string documento, string? unidadId) => new
        {
            documentoId = documento,
            clienteId = cliente,
            unidadId,
            lineas = new[] { new { lineaId = Guid.Parse(documento), conceptoId = m.Producto, cantidad = 1m } },
            totalEsperado = 100m,
            pagos = new[] { MarcoDeCobro.Pago("efectivo", 100m) },
        };

        var sin = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero, Venta(EscenarioVentas.NuevoId(), null), "caja-598-a");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.unidad.requerida"), (sin.Estado, sin.Codigo));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));

        var documento = EscenarioVentas.NuevoId();
        var con = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero, Venta(documento, unidad), "caja-598-b");
        Assert.True(con.Estado == HttpStatusCode.Created, con.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND unidad_id = UUID_TO_BIN('{unidad}') AND unidad_identificador = 'UC-598'"));
    }
}

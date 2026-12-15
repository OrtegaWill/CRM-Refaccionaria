using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Taller;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Ventas.Contratos;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-661 (SPEC-SYN-002 §7.3, §8.3 y §8.4; BR-CORE-001): el central aplica los eventos <c>tal.*</c>. Hace de central la misma base, vaciadas las tablas de TAL que viajan: terceros,
/// productos, usuarios y empresas ya están. La segunda sucursal repite la historia de la primera con otros identificadores (sus listas y campos chocan con las llaves de la empresa). La
/// última prueba usa el anfitrión central real con una sucursal enlazada. Nombres de eventos y de tablas, literales propios (L4). Datos ficticios.
/// </summary>
public sealed class AplicacionDeTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Tablas =
    [
        "tal_garantia", "tal_entrega", "tal_consumo_no_cobrado", "tal_cierre_linea", "tal_cierre", "tal_asignacion", "tal_actividad_tramo", "tal_actividad", "tal_control_calidad_prueba",
        "tal_control_calidad", "tal_sustitucion_impuesto", "tal_sustitucion", "tal_entrega_refaccion", "tal_linea_surtido", "tal_autorizacion_linea", "tal_autorizacion",
        "tal_presupuesto_linea_autorizacion", "tal_presupuesto_linea_impuesto", "tal_presupuesto_linea", "tal_orden_linea", "tal_presupuesto", "tal_hallazgo", "tal_pertenencia",
        "tal_verificacion_respuesta", "tal_recepcion", "tal_recepcion_campo", "tal_lista_verificacion_punto", "tal_lista_verificacion", "tal_orden_evento", "tal_orden", "tal_bahia",
        "tal_tecnico",
    ];

    private static readonly string[] TiposDeTaller =
    [
        "tal.orden.abierta", "tal.orden.presupuestada", "tal.orden.autorizada", "tal.orden.rechazada", "tal.orden.terminada", "tal.orden.entregada", "tal.orden.cancelada",
        "tal.recomendacion.registrada", "tal.orden.actualizada", "tal.hallazgo.guardado", "tal.presupuesto.descartado", "tal.tecnico.registrado", "tal.tecnico.actualizado",
        "tal.bahia.registrada", "tal.bahia.actualizada", "tal.asignacion.registrada", "tal.asignacion.cerrada", "tal.refaccion.entregada", "tal.refaccion.devuelta",
        "tal.surtido.actualizado", "tal.linea.sustituida", "tal.actividad.registrada", "tal.actividad.actualizada", "tal.calidad.registrada", "tal.cobro_complementario.generado",
        "tal.consumo.clasificado", "tal.garantia.otorgada",
    ];

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            var filas = new List<string>();
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }

            foto[tabla] = filas;
        }

        return foto;
    }

    private static void AssertIguales(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> real)
    {
        foreach (var (nombre, filas) in esperada)
        {
            Assert.True(filas.SequenceEqual(real[nombre]), $"{nombre}:\nesperado\n{string.Join('\n', filas)}\nreal\n{string.Join('\n', real[nombre])}");
        }
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'tal.%' "
            + "ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
                await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9)));
        }

        return sobres;
    }

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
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

    private static Task<IReadOnlyList<ReferenciaDeEvento>> ClavesAsync(EscenarioDeSesion e, SobreDeEvento sobre) =>
        e.EnOperacionAsync(s => Task.FromResult(s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).Claves(sobre)));

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    /// <summary>
    /// La misma historia hecha en la segunda sucursal: cada fila con otro identificador (y otro movimiento y otro documento, que son únicos globales), la sucursal cambiada. Usuarios,
    /// cliente, unidad y productos son los mismos (de la empresa).
    /// </summary>
    private static List<SobreDeEvento> EnLaOtraSucursal(IEnumerable<SobreDeEvento> sobres)
    {
        var mapa = new Dictionary<string, string>(StringComparer.Ordinal);
        var lista = sobres.ToList();
        foreach (var sobre in lista)
        {
            foreach (var (_, filas) in JsonNode.Parse(sobre.Datos)!["filas"]!.AsObject())
            {
                foreach (var fila in filas!.AsArray())
                {
                    foreach (var columna in new[] { "id", "movimiento_id", "documento_id", "documento_linea_id", "documento_venta_id" })
                    {
                        if (fila![columna]?.GetValue<string>() is { } valor && !mapa.ContainsKey(valor))
                        {
                            mapa[valor] = Guid.CreateVersion7().ToString();
                        }
                    }
                }
            }
        }

        return
        [
            .. lista.Select(s => s with
            {
                Id = Guid.NewGuid(),
                SucursalId = EscenarioDeSesion.OtraSucursalId,
                Datos = mapa.Aggregate(s.Datos, (texto, par) => texto.Replace(par.Key, par.Value, StringComparison.Ordinal))
                    .Replace(EscenarioDeSesion.SucursalId.ToString(), EscenarioDeSesion.OtraSucursalId.ToString(), StringComparison.Ordinal),
            }),
        ];
    }

    private sealed record Operado(Actividades.Marco A, string Lista, string Producto) : IDisposable
    {
        public EscenarioDeSesion E => A.E;

        public void Dispose() => A.E.Dispose();
    }

    /// <summary>
    /// Técnico, bahía, lista de ingreso con dos puntos y campos obligatorios; una orden recibida con su lista contestada, presupuestada (mano de obra y una refacción), autorizada y
    /// asignada; la refacción entregada en dos partes; la actividad hecha; el trabajo terminado, la calidad liberada, el cierre técnico, el cobro y la entrega de la unidad.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync(impuestoIncluido: false);
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe661", [.. Actividades.PermisosDelJefe, "tal.orden.cerrar", "tal.orden.entregar"]);
        var revisor = await e.UsuarioConLimitesAsync("revisor661", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.calidad.liberar"]);
        var caja = await e.UsuarioConLimitesAsync("caja661", [.. EscenarioVentas.Todos]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico661", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Ok(tecnico, HttpStatusCode.Created);
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B661", nombre = "Bahía ficticia" });
        Ok(bahia, HttpStatusCode.Created);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var servicio = await e.ProductoAsync(t, "TAL661-S", 812.37m, tipo: "servicio");
        var refaccion = await e.ProductoAsync(t, "TAL661-R", 233.41m, existencia: 5m, costo: 101.19m);

        var lista = await m.ListaAsync([new { texto = "Luces", tipoRespuesta = "si_no", obligatorio = true }, new { texto = "Llantas", tipoRespuesta = "bien_regular_mal", obligatorio = false }]);
        Ok(await e.ReemplazarAsync($"/api/v1/tal/campos-recepcion/{m.Tipo}", m.Asesor, new { campos = new object[] { new { campo = "condiciones", obligatorio = true } } }));
        var abierta = await m.AbiertaAsync(EscenarioTaller.Apertura(
            m.Cliente, m.Unidad,
            recepcion: new { listaId = lista.Propiedad("id"), condiciones = "Golpe en defensa", respuestas = new[] { new { puntoId = EscenarioTaller.PuntoId(lista, 0), respuesta = "si" } } }));
        var orden = abierta.Propiedad("id")!;
        var a = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico661"), string.Empty, string.Empty, bahia.Propiedad("id")!);
        await Actividades.AceptarAsync(a, orden);
        var autorizada = await Actividades.AutorizadaAsync(a, null, ("manoObra", servicio, 1m), ("refaccion", refaccion, 2m));
        var ruta = Actividades.Orden(a);
        foreach (var cantidad in new[] { 1m, 1m })
        {
            Ok(await e.ConClaveAsync(
                HttpMethod.Post, $"{ruta}/lineas/{autorizada.Lineas[1]}/entregas", jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = a.TecnicoId }, EscenarioTaller.NuevoId()),
                HttpStatusCode.Created);
        }

        var actividad = await Actividades.CrearActividadAsync(a, a.TecnicoId, autorizada.Lineas[0]);
        Ok(actividad, HttpStatusCode.Created);
        Ok(await Actividades.AccionAsync(a, Actividades.Id(actividad), "iniciar"));
        Ok(await Actividades.AccionAsync(a, Actividades.Id(actividad), "terminar", new { lineaRealizada = true }));
        Ok(await e.ConClaveAsync(HttpMethod.Post, $"{ruta}/terminar-trabajo", jefe, new { version = await Actividades.VersionAsync(a) }, EscenarioTaller.NuevoId()));
        Ok(await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/calidad", revisor, new { controlId = EscenarioTaller.NuevoId(), resultado = "pasa", observaciones = "Prueba de manejo", version = await Actividades.VersionAsync(a) },
            EscenarioTaller.NuevoId()), HttpStatusCode.Created);
        var total = await e.ConsultarEscalarAsync<decimal>($"SELECT MAX(total) FROM tal_presupuesto WHERE orden_id = {Gu(orden)}");
        var cerrada = await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/cerrar", jefe, new { cierreId = EscenarioTaller.NuevoId(), totalEsperado = total, version = await Actividades.VersionAsync(a) }, EscenarioTaller.NuevoId());
        Ok(cerrada);
        var documento = cerrada.Cuerpo.GetProperty("documento").GetProperty("id").GetString()!;
        var pago = await e.EnProcesoAsync(caja, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(documento), Guid.CreateVersion7(), total, CancellationToken.None));
        Assert.True(pago.EsCorrecto, pago.Error?.Mensaje);
        Ok(await e.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/entregar", jefe,
            new
            {
                entregaId = EscenarioTaller.NuevoId(),
                lecturaUsoSalida = 1500m,
                recibioNombre = "Persona Ficticia Recibe",
                sinAceptacionMotivo = "Firmó en papel",
                garantias = Array.Empty<object>(),
                version = await Actividades.VersionAsync(a),
            },
            EscenarioTaller.NuevoId()));
        return new Operado(a, lista.Propiedad("id")!, refaccion);
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_central_copia_taller_de_dos_sucursales_y_aplicar_dos_veces_o_al_reves_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e);
        Assert.Empty(new[] { "tal.tecnico.registrado", "tal.bahia.registrada", "tal.orden.abierta", "tal.refaccion.entregada", "tal.orden.terminada", "tal.orden.entregada" }
            .Except(sobres.Select(s => s.Tipo)));
        Assert.All(sobres, s => Assert.NotNull(JsonNode.Parse(s.Datos)!["filas"]));
        Assert.All(
            ["tal_orden", "tal_orden_evento", "tal_lista_verificacion", "tal_recepcion_campo", "tal_verificacion_respuesta", "tal_entrega_refaccion", "tal_cierre", "tal_entrega"],
            t => Assert.NotEmpty(foto[t]));

        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        // Mutación 1: todo aplicado, sin recalcular; las dos entregas de la refacción, la bitácora completa y la orden entregada.
        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(2, await e.ContarAsync("tal_entrega_refaccion", $"orden_id = {Gu(o.A.Orden)} AND movimiento_id IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = {Gu(o.A.Orden)} AND estado = 'entregada'"));

        // Mutación 2: todo otra vez, y en orden inverso (las fotos viejas llegan después): no duplica líneas, renglones ni entregas, ni regresa un estado.
        foreach (var sobre in sobres.Concat(Enumerable.Reverse(sobres)))
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));

        // La segunda sucursal, con el mismo folio, la misma bahía y el mismo usuario técnico: todo entra. Su lista vigente choca con la de la empresa y entra como no vigente (D2);
        // su campo obligatorio para el mismo tipo de unidad se omite.
        var campos = await e.ContarAsync("tal_recepcion_campo");
        foreach (var sobre in EnLaOtraSucursal(sobres))
        {
            await AplicadoAsync(e, sobre);
        }

        Assert.Equal(2, await e.ContarAsync("tal_orden"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"sucursal_id = {Gu(EscenarioDeSesion.OtraSucursalId)} AND estado = 'entregada'"));
        Assert.Equal(2 * foto["tal_orden_evento"].Count, await e.ContarAsync("tal_orden_evento"));
        Assert.Equal(4, await e.ContarAsync("tal_entrega_refaccion"));
        Assert.Equal((2L, 1L), (await e.ContarAsync("tal_lista_verificacion"), await e.ContarAsync("tal_lista_verificacion", "activa = 1")));
        Assert.Equal(1, await e.ContarAsync("tal_lista_verificacion", $"id = {Gu(o.Lista)} AND activa = 1"));
        Assert.Equal(campos, await e.ContarAsync("tal_recepcion_campo"));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_lo_que_no_ha_llegado_espera_otra_empresa_u_otra_sucursal_no_se_toca_y_sin_filas_solo_comprueba()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        var entregada = sobres.First(s => s.Tipo == "tal.refaccion.entregada");
        var abierta = sobres.First(s => s.Tipo == "tal.orden.abierta");
        await VaciarAsync(e);

        // El técnico no ha llegado: la entrega espera y no deja nada escrito (ni la orden, que sí viene en el evento).
        var r = await AplicarAsync(e, entregada);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("tal.tecnico", Guid.Parse(o.A.TecnicoId))), (r.Tipo, r.Referencia!));
        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        // Sin filas (publicado antes de IT-661): falta la orden hasta que llega, y entonces no escribe nada más.
        var sinFilas = Con(abierta, c => c.AsObject().Remove("filas"));
        r = await AplicarAsync(e, sinFilas);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("tal.orden", Guid.Parse(o.A.Orden))), (r.Tipo, r.Referencia!));
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        var foto = await FotoAsync(e);
        await AplicadoAsync(e, sinFilas);

        // Mutación 3: con otra empresa nada se toca ni se escribe; con el sobre de la otra sucursal, tampoco.
        foreach (var sobre in sobres)
        {
            var otra = await AplicarAsync(e, sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId });
            Assert.True(otra.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {otra.Tipo} {otra.Detalle}");
            var deOtra = await AplicarAsync(e, sobre with { SucursalId = EscenarioDeSesion.OtraSucursalId });
            Assert.True(deOtra.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {deOtra.Tipo} {deOtra.Detalle}");
        }

        // Una entrega nueva de la segunda sucursal sobre la orden y el técnico de la primera: son ajenos.
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarAsync(e, Con(entregada, c =>
        {
            var f = c["filas"]!.AsObject();
            foreach (var tabla in f.Select(p => p.Key).Where(k => k != "tal_entrega_refaccion").ToList())
            {
                f.Remove(tabla);
            }

            var fila = f["tal_entrega_refaccion"]![0]!;
            fila["id"] = Guid.CreateVersion7().ToString();
            fila["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString();
            fila["movimiento_id"] = Guid.CreateVersion7().ToString();
            f["tal_entrega_refaccion"] = new JsonArray(fila.DeepClone());
        }) with
        { SucursalId = EscenarioDeSesion.OtraSucursalId })).Tipo);
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_claves_orden_tecnico_bahia_y_tercero()
    {
        using var o = await OperarAsync();
        var sobres = await BandejaAsync(o.E);
        var orden = new ReferenciaDeEvento("tal.orden", Guid.Parse(o.A.Orden));
        var entregada = await ClavesAsync(o.E, sobres.First(s => s.Tipo == "tal.refaccion.entregada"));
        Assert.Equal(orden, entregada[0]);
        Assert.Contains(new ReferenciaDeEvento("tal.tecnico", Guid.Parse(o.A.TecnicoId)), entregada);
        Assert.Contains(new ReferenciaDeEvento("ter.tercero", Guid.Parse(o.A.M.Cliente)), entregada);
        var asignada = await ClavesAsync(o.E, sobres.First(s => s.Tipo == "tal.asignacion.registrada"));
        Assert.Contains(new ReferenciaDeEvento("tal.bahia", Guid.Parse(o.A.Bahia)), asignada);
        Assert.Contains(orden, asignada);
        Assert.Equal(new ReferenciaDeEvento("tal.bahia", Guid.Parse(o.A.Bahia)), (await ClavesAsync(o.E, sobres.First(s => s.Tipo == "tal.bahia.registrada")))[0]);
        Assert.Empty(await ClavesAsync(o.E, sobres[0] with { Datos = "no es json" }));
    }

    /// <summary>
    /// Mutaciones 1 y 4, con el anfitrión central real y una sucursal enlazada: la entrega de la refacción y su devolución (con su movimiento de inventario en la misma operación) se
    /// aplican completas y la venta posterior del mismo producto no queda detenida. Sin el aplicador de TAL, la entrega iría a revisión y la venta quedaría detrás.
    /// </summary>
    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_anfitrion_central_real_aplica_la_entrega_de_refaccion_y_la_venta_posterior_del_producto_no_queda_detenida()
    {
        var ajustes = new Dictionary<string, string?>(EscenarioInventarios.Ajustes) { ["Plataforma:Taller:TareasProgramadas"] = "false" };
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, sucursal: ajustes);
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();
            Assert.All(TiposDeTaller, t => Assert.Contains(aplicadores, a => a.Tipos.Contains(t, StringComparer.Ordinal)));
        }

        var s = e.Sucursal;

        // Antes del enlace: tienda, usuarios, cliente, unidad y productos (con el enlace vigente CAT y TER no dejan escribir; se aparta mientras tanto).
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var t = await s.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(s);
        var jefe = await s.UsuarioConLimitesAsync("jefe661", [.. Actividades.PermisosDelJefe, "tal.refaccion.devolver"]);
        var (mecanico, _) = await s.CrearUsuarioConRolAsync("mecanico661", Actividades.PermisosDelMecanico);
        await s.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var servicio = await s.ProductoAsync(t, "TAL661-S", 812.37m, tipo: "servicio");
        var refaccion = await s.ProductoAsync(t, "TAL661-R", 150m, existencia: 5m, costo: 101.19m);
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = UUID_TO_BIN('{e.EnlaceId}')");
        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);

        // Después del enlace: técnico, bahía, la orden autorizada, dos refacciones entregadas, una devuelta, y una venta del mismo producto.
        var tecnico = await s.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Ok(tecnico, HttpStatusCode.Created);
        var bahia = await s.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B661", nombre = "Bahía ficticia" });
        Ok(bahia, HttpStatusCode.Created);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var a = new Actividades.Marco(s, t, m, jefe, orden, tecnico.Propiedad("id")!, await s.TokenDeAsync("mecanico661"), string.Empty, string.Empty, bahia.Propiedad("id")!);
        await Actividades.AceptarAsync(a, orden);
        var autorizada = await Actividades.AutorizadaAsync(a, null, ("manoObra", servicio, 1m), ("refaccion", refaccion, 2m));
        var ruta = Actividades.Orden(a);
        var entrega = await s.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/lineas/{autorizada.Lineas[1]}/entregas", jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad = 2m, tecnicoId = a.TecnicoId }, EscenarioTaller.NuevoId());
        Ok(entrega, HttpStatusCode.Created);
        Ok(await s.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/lineas/{autorizada.Lineas[1]}/devoluciones", jefe,
            new
            {
                devolucionId = EscenarioTaller.NuevoId(),
                entregaOriginalId = entrega.Propiedad("entregaId"),
                cantidad = 1m,
                motivo = "sobrante",
                condicion = "vendible",
                reponer = false,
                tecnicoId = a.TecnicoId,
            },
            EscenarioTaller.NuevoId()), HttpStatusCode.Created);
        Ok(await s.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(refaccion, 1m)], 150m), HttpStatusCode.Created);

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado <> 'aplicado'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_revision WHERE estado <> 'cerrada'"));
        foreach (var consulta in new[]
        {
            "SELECT COUNT(*) FROM tal_orden", "SELECT COUNT(*) FROM tal_orden_evento", "SELECT COUNT(*) FROM tal_orden_linea", "SELECT COUNT(*) FROM tal_entrega_refaccion",
            "SELECT CAST(SUM(cantidad_consumida) * 100 AS SIGNED) FROM tal_orden_linea", "SELECT COUNT(*) FROM tal_asignacion",
            "SELECT CAST(SUM(sentido * cantidad) * 100 AS SIGNED) FROM inv_movimiento", "SELECT COUNT(*) FROM inv_movimiento",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }

        Assert.Equal(2, await e.EnCentralAsync("SELECT COUNT(*) FROM tal_entrega_refaccion"));
    }
}

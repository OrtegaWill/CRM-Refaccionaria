using System.Globalization;
using System.Net;
using System.Text.Json;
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
using Plataforma.Taller.Aplicacion.Sincronizacion;
using Plataforma.Ventas.Contratos;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-663 (SPEC-SYN-002 §7.2, §8.6 y §8.10; BR-CORE-001 y 002): línea base y totales de conciliación de TAL. Como en <c>LineaBaseDeFinanzasPruebas</c>, la misma base hace de
/// sucursal y de central: se exporta, se vacían las tablas de TAL que viajan (terceros, productos, usuarios y empresas ya están) y se carga. La segunda sucursal de la empresa carga la
/// misma historia con otros identificadores (como en <c>AplicacionDeTallerPruebas</c>). La última prueba usa el anfitrión central real. Tablas y nombres de totales, literales propios
/// (L4). Datos ficticios.
/// </summary>
public sealed class LineaBaseDeTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>En orden de carga.</summary>
    private static readonly string[] Tablas =
    [
        "tal_tecnico", "tal_bahia", "tal_orden", "tal_orden_evento", "tal_lista_verificacion", "tal_lista_verificacion_punto", "tal_recepcion_campo", "tal_recepcion",
        "tal_verificacion_respuesta", "tal_pertenencia", "tal_hallazgo", "tal_presupuesto", "tal_orden_linea", "tal_presupuesto_linea", "tal_presupuesto_linea_impuesto",
        "tal_presupuesto_linea_autorizacion", "tal_autorizacion", "tal_autorizacion_linea", "tal_linea_surtido", "tal_entrega_refaccion", "tal_sustitucion", "tal_sustitucion_impuesto",
        "tal_control_calidad", "tal_control_calidad_prueba", "tal_actividad", "tal_actividad_tramo", "tal_asignacion", "tal_cierre", "tal_cierre_linea", "tal_consumo_no_cobrado",
        "tal_entrega", "tal_garantia",
    ];

    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;

    private static ContextoDeCarga Contexto(Guid sucursal, Guid? empresa = null) => new(EscenarioDeSesion.OrganizacionId, empresa ?? EscenarioDeSesion.EmpresaId, sucursal);

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    private static string TablaDe(BloqueDeLineaBase b) => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString()!;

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
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Reverse().Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static ExportadorDeLineaBaseDeTaller Exportador(IServiceProvider s) => s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeTaller>().Single();

    /// <summary>La sucursal: exporta y, con el mismo exportador (como <c>TomarLineaBase</c>), da los totales del historial.</summary>
    private static Task<(List<BloqueDeLineaBase> Bloques, TotalesDeModulo Totales)> ExportarAsync(EscenarioDeSesion e, Guid sucursal) =>
        e.EnOperacionAsync(async s =>
        {
            var x = Exportador(s);
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(EscenarioDeSesion.EmpresaId, sucursal, CancellationToken.None))
            {
                bloques.Add(b);
            }

            return (bloques, await x.TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None));
        });

    /// <summary>El central: carga los bloques en UNA transacción (si uno lanza, no queda nada) y, con el mismo exportador, da los totales; o el rechazo.</summary>
    private static Task<(TotalesDeModulo? Totales, string? Rechazo)> IntentarAsync(EscenarioDeSesion e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var x = Exportador(s);
            TotalesDeModulo? totales = null;
            string? rechazo = null;
            _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    try
                    {
                        foreach (var b in bloques)
                        {
                            await x.CargarAsync(b, contexto, ct);
                        }
                    }
                    catch (InvalidOperationException ex)
                    {
                        rechazo = ex.Message;
                        return Resultado.Fallo(new ErrorRegla("prueba.rechazada", ex.Message));
                    }

                    totales = await x.TotalesAsync(contexto.SucursalId, DateOnly.MinValue, DateOnly.MaxValue, ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return (totales, rechazo);
        });

    private static async Task<TotalesDeModulo> CargarAsync(EscenarioDeSesion e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto)
    {
        var (totales, rechazo) = await IntentarAsync(e, bloques, contexto);
        Assert.True(rechazo is null, rechazo);
        return totales!;
    }

    private static async Task RechazadoAsync(EscenarioDeSesion e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto, string motivo)
    {
        var (_, rechazo) = await IntentarAsync(e, bloques, contexto);
        Assert.NotNull(rechazo);
        Assert.Contains(motivo, rechazo, StringComparison.Ordinal);
    }

    private static Task<TotalesDeModulo> TotalesAsync(EscenarioDeSesion e, Guid sucursal, DateOnly desde, DateOnly hasta) =>
        e.EnOperacionAsync(s => Exportador(s).TotalesAsync(sucursal, desde, hasta, CancellationToken.None));

    private static List<string> Diferencias(TotalesDeModulo sucursal, TotalesDeModulo central) =>
        [.. ComparadorDeTotales.Comparar("tal", sucursal.Totales, central.Totales).Select(d => d.Total)];

    /// <summary>Los bloques de la segunda sucursal: la misma historia con otros identificadores (y otro movimiento y otro documento, únicos globales) y la sucursal cambiada.</summary>
    private static List<BloqueDeLineaBase> EnLaOtraSucursal(IEnumerable<BloqueDeLineaBase> bloques)
    {
        var mapa = new Dictionary<string, string>(StringComparer.Ordinal);
        var lista = bloques.ToList();
        foreach (var bloque in lista)
        {
            foreach (var fila in JsonElement.Parse(bloque.Contenido).GetProperty("filas").EnumerateArray())
            {
                foreach (var columna in new[] { "id", "movimiento_id", "documento_id", "documento_linea_id", "documento_venta_id" })
                {
                    if (fila.TryGetProperty(columna, out var v) && v.ValueKind == JsonValueKind.String && !mapa.ContainsKey(v.GetString()!))
                    {
                        mapa[v.GetString()!] = Guid.CreateVersion7().ToString();
                    }
                }
            }
        }

        return
        [
            .. lista.Select(b => b with
            {
                Contenido = mapa.Aggregate(b.Contenido, (texto, par) => texto.Replace(par.Key, par.Value, StringComparison.Ordinal))
                    .Replace(S1.ToString(), S2.ToString(), StringComparison.Ordinal),
            }),
        ];
    }

    private sealed record Operado(Actividades.Marco A, string Lista) : IDisposable
    {
        public EscenarioDeSesion E => A.E;

        public void Dispose() => A.E.Dispose();
    }

    /// <summary>
    /// En S1: técnico, bahía, lista de ingreso y campo obligatorio; una orden recibida, presupuestada, autorizada y asignada; la refacción entregada (una parte devuelta y vuelta a
    /// entregar); la actividad, el trabajo terminado, la calidad, el cierre técnico, el cobro y la entrega de la unidad. Y una segunda orden, abierta.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync(impuestoIncluido: false);
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe663", [.. Actividades.PermisosDelJefe, "tal.orden.cerrar", "tal.orden.entregar", "tal.refaccion.devolver"]);
        var revisor = await e.UsuarioConLimitesAsync("revisor663", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.calidad.liberar"]);
        var caja = await e.UsuarioConLimitesAsync("caja663", [.. EscenarioVentas.Todos]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico663", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Ok(tecnico, HttpStatusCode.Created);
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B663", nombre = "Bahía ficticia" });
        Ok(bahia, HttpStatusCode.Created);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var servicio = await e.ProductoAsync(t, "TAL663-S", 812.37m, tipo: "servicio");
        var refaccion = await e.ProductoAsync(t, "TAL663-R", 233.41m, existencia: 5m, costo: 101.19m);

        var lista = await m.ListaAsync([new { texto = "Luces", tipoRespuesta = "si_no", obligatorio = true }, new { texto = "Llantas", tipoRespuesta = "bien_regular_mal", obligatorio = false }]);
        Ok(await e.ReemplazarAsync($"/api/v1/tal/campos-recepcion/{m.Tipo}", m.Asesor, new { campos = new object[] { new { campo = "condiciones", obligatorio = true } } }));
        var abierta = await m.AbiertaAsync(EscenarioTaller.Apertura(
            m.Cliente, m.Unidad,
            recepcion: new { listaId = lista.Propiedad("id"), condiciones = "Golpe en defensa", respuestas = new[] { new { puntoId = EscenarioTaller.PuntoId(lista, 0), respuesta = "si" } } }));
        var orden = abierta.Propiedad("id")!;
        var a = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico663"), string.Empty, string.Empty, bahia.Propiedad("id")!);
        await Actividades.AceptarAsync(a, orden);
        var autorizada = await Actividades.AutorizadaAsync(a, null, ("manoObra", servicio, 1m), ("refaccion", refaccion, 2m));
        var ruta = Actividades.Orden(a);
        var linea = autorizada.Lineas[1];
        await EntregarAsync(a, linea, 1m);
        var segunda = await EntregarAsync(a, linea, 1m);
        await DevolverAsync(a, linea, segunda, 1m);
        _ = await EntregarAsync(a, linea, 1m);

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
        _ = await m.AbiertaAsync(EscenarioTaller.Apertura(
            m.Cliente, m.Unidad,
            recepcion: new { listaId = lista.Propiedad("id"), condiciones = "Sin golpes", respuestas = new[] { new { puntoId = EscenarioTaller.PuntoId(lista, 0), respuesta = "si" } } }));
        return new Operado(a, lista.Propiedad("id")!);
    }

    private static async Task<string> EntregarAsync(Actividades.Marco a, string linea, decimal cantidad)
    {
        var r = await a.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(a)}/lineas/{linea}/entregas", a.Jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = a.TecnicoId }, EscenarioTaller.NuevoId());
        Ok(r, HttpStatusCode.Created);
        return r.Propiedad("entregaId")!;
    }

    private static async Task DevolverAsync(Actividades.Marco a, string linea, string entrega, decimal cantidad) =>
        Ok(await a.E.ConClaveAsync(
            HttpMethod.Post, $"{Actividades.Orden(a)}/lineas/{linea}/devoluciones", a.Jefe,
            new { devolucionId = EscenarioTaller.NuevoId(), entregaOriginalId = entrega, cantidad, motivo = "sobrante", condicion = "vendible", reponer = true, tecnicoId = a.TecnicoId },
            EscenarioTaller.NuevoId()), HttpStatusCode.Created);

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_TAL_01_dos_sucursales_de_la_empresa_cargan_en_orden_igual_y_repetir_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        Assert.All(
            ["tal_orden", "tal_orden_evento", "tal_lista_verificacion", "tal_recepcion_campo", "tal_entrega_refaccion", "tal_actividad", "tal_control_calidad", "tal_cierre", "tal_entrega"],
            t => Assert.NotEmpty(foto[t]));
        Assert.Equal(1, await e.ContarAsync("tal_entrega_refaccion", "entrega_original_id IS NOT NULL"));
        Assert.NotEqual(0, await e.ContarAsync("tal_orden_linea", "presupuesto_linea_id IS NOT NULL"));
        var (bloques, enLaSucursal) = await ExportarAsync(e, S1);

        // Orden de carga: listas y campos de la empresa, técnicos, bahías, órdenes y sus hijas; el enlace del ciclo después de las copias del presupuesto, y la devolución en un
        // bloque posterior al de la entrega que devuelve.
        string[] esperado = [.. Tablas.SelectMany(t => t == "tal_presupuesto_linea" ? [t, "tal_orden_linea#presupuesto_linea_id"] : new[] { t })];
        var posiciones = bloques.Select(b => Array.IndexOf(esperado, TablaDe(b))).ToList();
        Assert.DoesNotContain(-1, posiciones);
        Assert.Equal(posiciones.Order(), posiciones);
        Assert.Contains("tal_orden_linea#presupuesto_linea_id", bloques.Select(TablaDe));
        var entregas = bloques.Where(b => TablaDe(b) == "tal_entrega_refaccion").Select(b => b.Contenido).ToList();
        Assert.Equal(2, entregas.Count);
        Assert.DoesNotContain("\"devolucion\"", entregas[0], StringComparison.Ordinal);
        Assert.Contains("\"devolucion\"", entregas[1], StringComparison.Ordinal);
        Assert.Equal(Enumerable.Range(1, bloques.Count), bloques.Select(b => b.Numero));
        Assert.Equal(2m, enLaSucursal.Totales["ordenes"]);
        Assert.Equal(1m, enLaSucursal.Totales["ordenes.entregada"]);
        Assert.Equal((1m, 1m, 3m, 1m), (enLaSucursal.Totales["entregas"], enLaSucursal.Totales["cierres"], enLaSucursal.Totales["refacciones.entrega"],
            enLaSucursal.Totales["refacciones.devolucion"]));
        Assert.Equal(foto["tal_orden_evento"].Count, enLaSucursal.Totales["filas.tal_orden_evento"]);

        await VaciarAsync(e);
        var cargados = await CargarAsync(e, bloques, Contexto(S1));
        AssertIguales(foto, await FotoAsync(e));
        Assert.Empty(Diferencias(enLaSucursal, cargados));

        // Mutación 3: cargar otra vez no duplica ni cambia una fila.
        Assert.Empty(Diferencias(enLaSucursal, await CargarAsync(e, bloques, Contexto(S1))));
        AssertIguales(foto, await FotoAsync(e));

        // La segunda sucursal de la empresa, con el mismo folio, la misma bahía y el mismo usuario técnico: todo entra. Su lista vigente choca con la de la empresa y entra como no
        // vigente; su campo obligatorio para el mismo tipo de unidad no se inserta y cuenta el que ya está (D2). Cuadra con la historia de la primera.
        var otra = EnLaOtraSucursal(bloques);
        var campos = await e.ContarAsync("tal_recepcion_campo");
        Assert.Empty(Diferencias(enLaSucursal, await CargarAsync(e, otra, Contexto(S2))));
        Assert.Empty(Diferencias(enLaSucursal, await CargarAsync(e, otra, Contexto(S2))));
        Assert.Equal(4, await e.ContarAsync("tal_orden"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"sucursal_id = {Gu(S2)} AND estado = 'entregada'"));
        Assert.Equal(2 * foto["tal_entrega_refaccion"].Count, await e.ContarAsync("tal_entrega_refaccion"));
        Assert.Equal((2L, 1L), (await e.ContarAsync("tal_lista_verificacion"), await e.ContarAsync("tal_lista_verificacion", "activa = 1")));
        Assert.Equal(1, await e.ContarAsync("tal_lista_verificacion", $"id = {Gu(o.Lista)} AND activa = 1"));
        Assert.Equal(campos, await e.ContarAsync("tal_recepcion_campo"));
        Assert.Equal(
            2 * await e.ContarAsync("tal_orden_linea", $"sucursal_id = {Gu(S1)} AND presupuesto_linea_id IS NOT NULL"),
            await e.ContarAsync("tal_orden_linea", "presupuesto_linea_id IS NOT NULL"));
        var deS2 = Convert.ToHexString(S2.ToByteArray(bigEndian: true));
        AssertIguales(
            foto.Where(p => !p.Key.StartsWith("tal_lista", StringComparison.Ordinal) && p.Key != "tal_recepcion_campo").ToDictionary(),
            (await FotoAsync(e)).ToDictionary(p => p.Key, p => p.Value.Where(f => !f.Contains(deS2, StringComparison.Ordinal)).ToList()));
    }

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_TAL_02_un_bloque_de_otra_empresa_o_sucursal_o_sin_su_padre_se_rechaza_completo()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var (bloques, _) = await ExportarAsync(e, S1);
        await VaciarAsync(e);

        // Mutación 2: con la sucursal o la empresa de otra sesión, nada entra (ni las listas de los primeros bloques).
        await RechazadoAsync(e, bloques, Contexto(S2), "trae una fila de otra empresa o sucursal");
        await RechazadoAsync(e, bloques, Contexto(S1, EscenarioDeSesion.OtraEmpresaId), "trae una fila de otra empresa o sucursal");
        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        // Sin su padre: la bitácora antes que su orden.
        await RechazadoAsync(e, [bloques.First(b => TablaDe(b) == "tal_orden_evento")], Contexto(S1), "no se ha cargado");
        Assert.Equal(0, await e.ContarAsync("tal_orden_evento"));

        await CargarAsync(e, bloques, Contexto(S1));
        var foto = await FotoAsync(e);

        // La segunda sucursal con una entrega nueva sobre la orden de la primera, o con un identificador que ya es de la primera: se rechaza y no toca nada.
        var entrega = bloques.First(b => TablaDe(b) == "tal_entrega_refaccion");
        var fila = JsonElement.Parse(entrega.Contenido).GetProperty("filas")[0];
        var ajena = entrega.Contenido
            .Replace(fila.GetProperty("id").GetString()!, Guid.CreateVersion7().ToString(), StringComparison.Ordinal)
            .Replace(fila.GetProperty("movimiento_id").GetString()!, Guid.CreateVersion7().ToString(), StringComparison.Ordinal)
            .Replace(S1.ToString(), S2.ToString(), StringComparison.Ordinal);
        await RechazadoAsync(e, [entrega with { Contenido = ajena }], Contexto(S2), "apunta a una fila de otra empresa o sucursal");
        var tecnico = bloques.First(b => TablaDe(b) == "tal_tecnico");
        await RechazadoAsync(e, [tecnico with { Contenido = tecnico.Contenido.Replace(S1.ToString(), S2.ToString(), StringComparison.Ordinal) }], Contexto(S2), "ya es de otra empresa");
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_10_TAL_03_la_conciliacion_detecta_una_orden_o_una_entrega_que_falta()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var (bloques, enLaSucursal) = await ExportarAsync(e, S1);
        var dia = DateOnly.FromDateTime(await e.ConsultarEscalarAsync<DateTime>($"SELECT MIN(creado_en) FROM tal_orden WHERE sucursal_id = {Gu(S1)}"));
        var delDia = await TotalesAsync(e, S1, dia, dia);
        Assert.Equal(2m, delDia.Totales["ordenes"]);
        Assert.Equal(1m, delDia.Totales["entregas"]);
        Assert.DoesNotContain(delDia.Totales.Keys, k => k.StartsWith("filas.", StringComparison.Ordinal));
        await VaciarAsync(e);
        Assert.Empty(Diferencias(enLaSucursal, await CargarAsync(e, bloques, Contexto(S1))));

        // Mutación 4: falta la entrega de la unidad, y después una orden.
        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; DELETE FROM tal_entrega; SET FOREIGN_KEY_CHECKS = 1;");
        // Con otro exportador, las filas de la empresa no son «de esta línea base» (se cuentan al cargar): se comparan las de la sucursal.
        Assert.Equal(
            ["entregas", "filas.tal_entrega"],
            Diferencias(enLaSucursal, await TotalesAsync(e, S1, DateOnly.MinValue, DateOnly.MaxValue))
                .Where(d => !d.StartsWith("filas.tal_lista", StringComparison.Ordinal) && d != "filas.tal_recepcion_campo").Order(StringComparer.Ordinal));
        Assert.Equal(["entregas"], Diferencias(delDia, await TotalesAsync(e, S1, dia, dia)));
        await e.EjecutarAsync($"SET FOREIGN_KEY_CHECKS = 0; DELETE FROM tal_orden WHERE sucursal_id = {Gu(S1)} AND estado <> 'entregada'; SET FOREIGN_KEY_CHECKS = 1;");
        var sinOrden = Diferencias(delDia, await TotalesAsync(e, S1, dia, dia));
        Assert.Contains("ordenes", sinOrden);
        Assert.Contains(sinOrden, d => d.StartsWith("ordenes.", StringComparison.Ordinal));
    }

    /// <summary>
    /// Mutación 1, con el anfitrión central real: técnico, bahía y una orden autorizada con una refacción entregada ANTES del enlace viajan en la línea base; después, la devolución,
    /// otra entrega, la actividad, el trabajo terminado, la calidad y el cierre técnico se aplican en el central sin quedar en <c>Falta</c> ni en revisión.
    /// </summary>
    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_TAL_04_la_orden_anterior_al_enlace_viaja_en_la_linea_base_y_sus_eventos_posteriores_se_aplican()
    {
        var ajustes = new Dictionary<string, string?>(EscenarioInventarios.Ajustes) { ["Plataforma:Taller:TareasProgramadas"] = "false" };
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, sucursal: ajustes);
        var s = e.Sucursal;

        // Antes del enlace (con el enlace vigente CAT y TER no dejan escribir; se aparta mientras tanto).
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var t = await s.TiendaAsync(impuestoIncluido: false);
        var m = await EscenarioTaller.MundoAsync(s);
        var jefe = await s.UsuarioConLimitesAsync("jefe663", [.. Actividades.PermisosDelJefe, "tal.orden.cerrar", "tal.refaccion.devolver"]);
        var revisor = await s.UsuarioConLimitesAsync("revisor663", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.calidad.liberar"]);
        var (mecanico, _) = await s.CrearUsuarioConRolAsync("mecanico663", Actividades.PermisosDelMecanico);
        await s.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var servicio = await s.ProductoAsync(t, "TAL663-S", 812.37m, tipo: "servicio");
        var refaccion = await s.ProductoAsync(t, "TAL663-R", 150m, existencia: 5m, costo: 101.19m);
        var tecnico = await s.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Ok(tecnico, HttpStatusCode.Created);
        var bahia = await s.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B663", nombre = "Bahía ficticia" });
        Ok(bahia, HttpStatusCode.Created);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var a = new Actividades.Marco(s, t, m, jefe, orden, tecnico.Propiedad("id")!, await s.TokenDeAsync("mecanico663"), string.Empty, string.Empty, bahia.Propiedad("id")!);
        await Actividades.AceptarAsync(a, orden);
        var autorizada = await Actividades.AutorizadaAsync(a, null, ("manoObra", servicio, 1m), ("refaccion", refaccion, 2m));
        var linea = autorizada.Lineas[1];
        var antes = await EntregarAsync(a, linea, 1m);
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = UUID_TO_BIN('{e.EnlaceId}')");
        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);

        // Después del enlace: devolución de lo entregado antes, la entrega completa, la actividad, el trabajo terminado, la calidad y el cierre técnico.
        await DevolverAsync(a, linea, antes, 1m);
        _ = await EntregarAsync(a, linea, 2m);
        var ruta = Actividades.Orden(a);
        var actividad = await Actividades.CrearActividadAsync(a, a.TecnicoId, autorizada.Lineas[0]);
        Ok(actividad, HttpStatusCode.Created);
        Ok(await Actividades.AccionAsync(a, Actividades.Id(actividad), "iniciar"));
        Ok(await Actividades.AccionAsync(a, Actividades.Id(actividad), "terminar", new { lineaRealizada = true }));
        Ok(await s.ConClaveAsync(HttpMethod.Post, $"{ruta}/terminar-trabajo", jefe, new { version = await Actividades.VersionAsync(a) }, EscenarioTaller.NuevoId()));
        Ok(await s.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/calidad", revisor, new { controlId = EscenarioTaller.NuevoId(), resultado = "pasa", observaciones = "Prueba de manejo", version = await Actividades.VersionAsync(a) },
            EscenarioTaller.NuevoId()), HttpStatusCode.Created);
        var total = await s.ConsultarEscalarAsync<decimal>($"SELECT MAX(total) FROM tal_presupuesto WHERE orden_id = {Gu(orden)}");
        Ok(await s.ConClaveAsync(
            HttpMethod.Post, $"{ruta}/cerrar", jefe, new { cierreId = EscenarioTaller.NuevoId(), totalEsperado = total, version = await Actividades.VersionAsync(a) }, EscenarioTaller.NuevoId()));

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado <> 'aplicado'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_revision WHERE estado <> 'cerrada'"));
        foreach (var consulta in new[]
        {
            "SELECT COUNT(*) FROM tal_orden", "SELECT COUNT(*) FROM tal_orden_evento", "SELECT COUNT(*) FROM tal_orden_linea", "SELECT COUNT(*) FROM tal_entrega_refaccion",
            "SELECT CAST(SUM(cantidad_consumida) * 100 AS SIGNED) FROM tal_orden_linea", "SELECT COUNT(*) FROM tal_cierre", "SELECT COUNT(*) FROM tal_tecnico",
            "SELECT COUNT(*) FROM tal_orden WHERE estado = 'terminada'", "SELECT COUNT(*) FROM tal_orden_linea WHERE presupuesto_linea_id IS NOT NULL",
            "SELECT CAST(SUM(sentido * cantidad) * 100 AS SIGNED) FROM inv_movimiento", "SELECT COUNT(*) FROM inv_movimiento",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }

        Assert.Equal(3, await e.EnCentralAsync("SELECT COUNT(*) FROM tal_entrega_refaccion"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM tal_cierre"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM tal_orden WHERE id = {Gu(orden)}"));
    }
}

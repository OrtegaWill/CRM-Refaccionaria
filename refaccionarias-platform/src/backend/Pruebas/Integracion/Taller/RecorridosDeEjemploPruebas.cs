using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Taller.Aplicacion;
using Plataforma.Ventas.Contratos;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-582 parte A (OC-28; SPEC-TAL-001 §H; SPEC-TAL-004 §14): los tres recorridos de ejemplo por HTTP, paso a paso, con la tabla de cada uno comprobada en cada paso: estado de la orden,
/// existencia y reservado en INV, consumida · no requerida · pendiente · faltante de la línea, movimientos que hizo la orden, documento de VEN y dinero recibido. La compra que llega pasa por
/// COM (D2) y la tarea de completar reservas corre como la corre el servidor. Precios sin impuesto con 16 %, como en §14. Literales del contrato escritos aquí (L4); datos inventados.
/// </summary>
public sealed class RecorridosDeEjemploPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Recorrido(Actividades.Marco A, string Revisor, string Gerente, string Caja, string Compras, string Proveedor, string NoVendible)
    {
        public EscenarioDeSesion E => A.E;

        public string Jefe => A.Jefe;

        public string Ruta => Actividades.Orden(A);
    }

    /// <summary>Consumida, no requerida, pendiente y faltante de una línea, con <c>pendiente = autorizada − consumida − no requerida</c> y <c>faltante = pendiente − reservada</c>.</summary>
    private sealed record Cantidades(decimal C, decimal NR, decimal P, decimal F);

    private async Task<Recorrido> RecorridoAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync(impuestoIncluido: false);
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", [.. Actividades.PermisosDelJefe, "tal.refaccion.devolver", "tal.orden.cerrar", "tal.orden.cancelar", "tal.orden.entregar", "tal.diagnostico.registrar"]);
        var revisor = await e.UsuarioConLimitesAsync("revisor", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.calidad.liberar"]);
        var gerente = await e.UsuarioConLimitesAsync("gerente", ["tal.consumo_no_cobrado.autorizar", "ven.anticipo.autorizar"]);
        var caja = await e.UsuarioConLimitesAsync("caja", [.. EscenarioVentas.Todos, "ven.anticipo.recibir"]);
        var compras = await e.UsuarioConLimitesAsync("compras", ["com.compra.registrar", "com.recepcion.registrar", "cat.costo.consultar"]);
        await e.SerieAsync(t.Admin, "ven.anticipo");
        await e.SerieAsync(t.Admin, "com.compra");
        await e.SerieAsync(t.Admin, "com.recepcion");
        var proveedor = await e.TerceroOkAsync(m.Asesor, "Proveedor Ficticio Taller", roles: ["proveedor"]);
        var noVendible = await e.PublicarAsync("/api/v1/inv/almacenes", t.Admin, new { clave = "DANADOS", nombre = "Piezas dañadas", tipo = "noVendible" });
        Assert.True(noVendible.Estado == HttpStatusCode.Created, noVendible.Texto);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", Actividades.PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B1", nombre = "Bahía B1" });
        Assert.True(bahia.Estado == HttpStatusCode.Created, bahia.Texto);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var a = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), string.Empty, string.Empty, bahia.Propiedad("id")!);
        await Actividades.AceptarAsync(a, orden);
        return new Recorrido(a, revisor, gerente, caja, compras, proveedor, noVendible.Propiedad("id")!);
    }

    // ---- Lecturas de la tabla ----

    private static Task<string> EstadoAsync(Recorrido r) => Actividades.EstadoAsync(r.A);

    private static async Task<(decimal Existencia, decimal Reservado)> PiezaAsync(Recorrido r, string concepto, string? almacen = null) =>
        (await r.E.ExistenciaAsync(concepto, almacen ?? r.A.T.Almacen), await r.E.ReservadoAsync(concepto, almacen ?? r.A.T.Almacen));

    private static async Task<Cantidades> LineaAsync(Recorrido r, string linea)
    {
        var lineas = await r.E.ObtenerAsync($"{r.Ruta}/lineas", r.Jefe);
        Assert.True(lineas.Estado == HttpStatusCode.OK, lineas.Texto);
        var l = lineas.Cuerpo.GetProperty("elementos").EnumerateArray().Single(x => x.GetProperty("lineaId").GetString() == linea);
        decimal Num(string campo) => l.GetProperty(campo).GetDecimal();
        var pendiente = Num("autorizada") - Num("consumida") - Num("noRequerida");
        Assert.Equal((linea, pendiente - Num("reservada")), (linea, Num("porSurtir")));
        return new Cantidades(Num("consumida"), Num("noRequerida"), pendiente, Num("porSurtir"));
    }

    /// <summary>Los movimientos de inventario que hizo la orden (la compra y las existencias iniciales no cuentan).</summary>
    private static Task<long> MovimientosAsync(Recorrido r) => r.E.ContarAsync("inv_movimiento", "origen_tipo LIKE 'tal%'");

    /// <summary>Comprueba el renglón <paramref name="paso"/>: estado, movimientos y, por pieza, existencia y reservado en el almacén vendible.</summary>
    private static async Task RenglonAsync(Recorrido r, int paso, string estado, int movimientos, params (string Concepto, decimal Existencia, decimal Reservado)[] piezas)
    {
        Assert.Equal((paso, estado), (paso, await EstadoAsync(r)));
        Assert.Equal((paso, (long)movimientos), (paso, await MovimientosAsync(r)));
        foreach (var (concepto, existencia, reservado) in piezas)
        {
            Assert.Equal((paso, concepto, existencia, reservado), (paso, concepto, (await PiezaAsync(r, concepto)).Existencia, (await PiezaAsync(r, concepto)).Reservado));
        }
    }

    private static async Task LineaEsAsync(Recorrido r, int paso, string linea, decimal c, decimal nr, decimal p, decimal f) =>
        Assert.Equal((paso, new Cantidades(c, nr, p, f)), (paso, await LineaAsync(r, linea)));

    // ---- Operaciones ----

    private static async Task<(int Version, string[] Lineas, string Huella, decimal Total)> PresupuestoAsync(
        Recorrido r, bool complementario, int? abierta, params (string Tipo, string Concepto, decimal Cantidad)[] lineas)
    {
        var numero = abierta ?? 0;
        if (abierta is null)
        {
            var crear = await r.E.ConClaveAsync(
                HttpMethod.Post, $"{r.Ruta}/presupuestos", r.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = complementario, version = await Actividades.VersionAsync(r.A) },
                EscenarioTaller.NuevoId());
            Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
            numero = crear.Cuerpo.GetProperty("version").GetInt32();
        }

        foreach (var (tipo, concepto, cantidad) in lineas)
        {
            var l = await r.E.ConClaveAsync(
                HttpMethod.Post, $"{r.Ruta}/lineas", r.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo, conceptoId = concepto, cantidad, version = await Actividades.VersionAsync(r.A) },
                EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var total = (await r.E.ObtenerAsync($"{r.Ruta}/presupuestos/{numero}", r.Jefe)).Cuerpo.GetProperty("total").GetDecimal();
        var enviado = await r.E.ConClaveAsync(
            HttpMethod.Post, $"{r.Ruta}/presupuestos/{numero}/enviar", r.Jefe, new { totalEsperado = total, version = await Actividades.VersionAsync(r.A) }, EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        return (numero, [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)], enviado.Propiedad("huella")!, total);
    }

    private static async Task AutorizarTodoAsync(Recorrido r, (int Version, string[] Lineas, string Huella, decimal Total) p)
    {
        var d = await Actividades.DecidirAsync(r.A, null, p.Version, p.Huella, "total", p.Lineas, []);
        Assert.True(d.Estado == HttpStatusCode.Created, d.Texto);
    }

    private static async Task<string> EntregarAsync(Recorrido r, string linea, decimal cantidad)
    {
        var x = await EntregaAsync(r, linea, cantidad);
        Assert.True(x.Estado == HttpStatusCode.Created, x.Texto);
        return x.Propiedad("entregaId")!;
    }

    private static Task<RespuestaHttp> EntregaAsync(Recorrido r, string linea, decimal cantidad) =>
        r.E.ConClaveAsync(HttpMethod.Post, $"{r.Ruta}/lineas/{linea}/entregas", r.Jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = r.A.TecnicoId }, EscenarioTaller.NuevoId());

    private static async Task DevolverAsync(Recorrido r, string linea, string entrega, decimal cantidad, bool danada, bool reponer)
    {
        var d = await r.E.ConClaveAsync(
            HttpMethod.Post, $"{r.Ruta}/lineas/{linea}/devoluciones", r.Jefe,
            new
            {
                devolucionId = EscenarioTaller.NuevoId(),
                entregaOriginalId = entrega,
                cantidad,
                motivo = danada ? "danada" : "sobrante",
                condicion = danada ? "noVendible" : "vendible",
                reponer,
                tecnicoId = r.A.TecnicoId,
                nota = danada ? "Venía defectuosa" : null,
            },
            EscenarioTaller.NuevoId());
        Assert.True(d.Estado == HttpStatusCode.Created, d.Texto);
    }

    /// <summary>Compras recibe <paramref name="cantidad"/> piezas en el almacén vendible: una compra y su recepción completa, por la API de COM.</summary>
    private static async Task CompraRecibidaAsync(Recorrido r, string concepto, decimal cantidad, decimal costo)
    {
        var compra = EscenarioTaller.NuevoId();
        var linea = EscenarioTaller.NuevoId();
        var c = await r.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/com/compras", r.Compras,
            new { compraId = compra, proveedorId = r.Proveedor, documentoProveedor = "FAC-" + compra[^6..], almacenId = r.A.T.Almacen, lineas = new[] { new { lineaId = linea, conceptoId = concepto, cantidad, costoUnitario = costo } } },
            EscenarioTaller.NuevoId());
        Assert.True(c.Estado == HttpStatusCode.Created, c.Texto);
        var recibida = await r.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/com/compras/{compra}/recepciones", r.Compras,
            new { recepcionId = EscenarioTaller.NuevoId(), lineas = new[] { new { recepcionLineaId = EscenarioTaller.NuevoId(), compraLineaId = linea, cantidadRecibida = cantidad, cantidadDanada = 0m } } },
            EscenarioTaller.NuevoId());
        Assert.True(recibida.Estado == HttpStatusCode.Created, recibida.Texto);
    }

    /// <summary>Una vuelta de la tarea de completar reservas, sin sesión y registrada, como la corre el servidor.</summary>
    private static async Task<int> VueltaAsync(Recorrido r)
    {
        await using var alcance = r.E.Servicios.CreateAsyncScope();
        var cambiadas = 0;
        var bien = await alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>().EjecutarAsync(
            CompletarReservas.Tarea, async ct =>
            {
                cambiadas = await alcance.ServiceProvider.GetRequiredService<CompletarReservas>().EjecutarAsync(ct);
                return $"{cambiadas}";
            }, CancellationToken.None);
        Assert.True(bien);
        return cambiadas;
    }

    private static async Task<string> ActividadAsync(Recorrido r, string linea)
    {
        var creada = await Actividades.CrearActividadAsync(r.A, r.A.TecnicoId, linea);
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        var id = Actividades.Id(creada);
        var iniciada = await Actividades.AccionAsync(r.A, id, "iniciar");
        Assert.True(iniciada.Estado == HttpStatusCode.OK, iniciada.Texto);
        return id;
    }

    private static async Task TerminarActividadAsync(Recorrido r, string actividad)
    {
        var terminada = await Actividades.AccionAsync(r.A, actividad, "terminar", new { lineaRealizada = true });
        Assert.True(terminada.Estado == HttpStatusCode.OK, terminada.Texto);
    }

    private static async Task TerminarTrabajoYCalidadAsync(Recorrido r)
    {
        var listo = await r.E.ConClaveAsync(HttpMethod.Post, $"{r.Ruta}/terminar-trabajo", r.Jefe, new { version = await Actividades.VersionAsync(r.A) }, EscenarioTaller.NuevoId());
        Assert.True(listo.Estado == HttpStatusCode.OK, listo.Texto);
        var pasa = await r.E.ConClaveAsync(
            HttpMethod.Post, $"{r.Ruta}/calidad", r.Revisor,
            new { controlId = EscenarioTaller.NuevoId(), resultado = "pasa", observaciones = "Prueba de manejo", version = await Actividades.VersionAsync(r.A) }, EscenarioTaller.NuevoId());
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
    }

    private static async Task<RespuestaHttp> CerrarAsync(Recorrido r, decimal total)
    {
        var cerrada = await r.E.ConClaveAsync(
            HttpMethod.Post, $"{r.Ruta}/cerrar", r.Jefe, new { cierreId = EscenarioTaller.NuevoId(), totalEsperado = total, version = await Actividades.VersionAsync(r.A) }, EscenarioTaller.NuevoId());
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        return cerrada;
    }

    private static async Task CobrarAsync(Recorrido r, string documento, decimal importe)
    {
        var pago = await r.E.EnProcesoAsync(r.Caja, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(documento), Guid.CreateVersion7(), importe, CancellationToken.None));
        Assert.True(pago.EsCorrecto, pago.Error?.Mensaje);
    }

    private static async Task EntregarUnidadAsync(Recorrido r)
    {
        var entregada = await r.E.ConClaveAsync(
            HttpMethod.Post, $"{r.Ruta}/entregar", r.Jefe,
            new
            {
                entregaId = EscenarioTaller.NuevoId(),
                lecturaUsoSalida = 1500m,
                recibioNombre = "Persona Ficticia Recibe",
                sinAceptacionMotivo = "Firmó en papel",
                garantias = Array.Empty<object>(),
                version = await Actividades.VersionAsync(r.A),
            },
            EscenarioTaller.NuevoId());
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        Assert.Equal("pagado", entregada.Propiedad("condicionPago"));
    }

    private static async Task<string> AnticipoAsync(Recorrido r, decimal importe)
    {
        var recibido = await r.E.EnProcesoAsync(
            r.Caja, s => s.GetRequiredService<IAnticipos>().RecibirAsync(
                new RecibirAnticipoComando(Guid.CreateVersion7(), Guid.Parse(r.A.M.Cliente), new OrigenDeDocumento("tal.orden", Guid.Parse(r.A.Orden)), null, "Anticipo ficticio", importe, null),
                CancellationToken.None));
        Assert.True(recibido.EsCorrecto, recibido.Error?.Mensaje);
        return recibido.Valor.Id.ToString();
    }

    private static async Task<decimal> SaldoDeAnticiposAsync(Recorrido r)
    {
        var leidos = await r.E.EnProcesoAsync(
            r.Caja, async s => Plataforma.Compartido.Resultado.Correcto(
                await s.GetRequiredService<IAnticipos>().ConsultarAsync(Guid.Parse(r.A.M.Cliente), new OrigenDeDocumento("tal.orden", Guid.Parse(r.A.Orden)), CancellationToken.None)));
        return leidos.Valor.Sum(a => a.Saldo);
    }

    /// <summary>Lo que falta por pagar del documento, según VEN.</summary>
    private static Task<decimal> DocumentoSaldoAsync(Recorrido r, string documento) =>
        r.E.ConsultarEscalarAsync<decimal>($"SELECT saldo_por_pagar FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");

    private static Task<long> DocumentosAsync(Recorrido r) => r.E.ContarAsync("ven_documento", $"origen_tipo = 'tal.orden' AND origen_id = UUID_TO_BIN('{r.A.Orden}')");

    private static Task<decimal> SumaAsync(Recorrido r, string concepto, string tipo) =>
        r.E.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(cantidad), 0) FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('{concepto}') AND origen_tipo LIKE 'tal%' AND tipo LIKE '{tipo}%'");

    // ---- §14.1 ----

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_14_1_orden_normal_con_surtido_parcial_y_una_pieza_que_se_repone()
    {
        var r = await RecorridoAsync();
        using var e = r.E;
        var t = r.A.T;
        var s = await e.ProductoAsync(t, "REC1-S", 800m, tipo: "servicio");
        var p = await e.ProductoAsync(t, "REC1-R", 250m, existencia: 3m, costo: 100m);

        // 1. Abrir y recibir.
        await RenglonAsync(r, 1, "recibida", 0, (p, 3m, 0m));

        // 2. Asignar el diagnóstico; hallazgo.
        var diagnostico = await Actividades.AsignarAsync(r.A, null, r.A.TecnicoId, "diagnostico");
        Assert.True(diagnostico.Estado == HttpStatusCode.Created, diagnostico.Texto);
        var hallazgo = await e.ConClaveAsync(
            HttpMethod.Post, $"{r.Ruta}/hallazgos", r.Jefe, new { hallazgoId = EscenarioTaller.NuevoId(), descripcion = "Balata trasera gastada", gravedad = "alta", clase = "necesario" },
            EscenarioTaller.NuevoId());
        Assert.True(hallazgo.Estado == HttpStatusCode.Created, hallazgo.Texto);
        await RenglonAsync(r, 2, "enDiagnostico", 0, (p, 3m, 0m));

        // 3. Enviar el presupuesto: 1 × S y 4 × R; 1,800.00 + 288.00 = 2,088.00.
        var presupuesto = await PresupuestoAsync(r, false, null, ("manoObra", s, 1m), ("refaccion", p, 4m));
        Assert.Equal(2088.00m, presupuesto.Total);
        var (ls, lr) = (presupuesto.Lineas[0], presupuesto.Lineas[1]);
        await RenglonAsync(r, 3, "presupuestada", 0, (p, 3m, 0m));

        // 4. El cliente autoriza todo: se reserva lo que hay y, en la misma operación, la orden queda en espera.
        await AutorizarTodoAsync(r, presupuesto);
        await RenglonAsync(r, 4, "enEsperaRefaccion", 0, (p, 3m, 3m));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "estado_anterior = 'autorizada' AND estado_nuevo = 'en_espera_refaccion'"));
        await LineaEsAsync(r, 4, lr, 0m, 0m, 4m, 1m);

        // 5. Asignar mecánico y bahía; comenzar S: la espera avisa, no detiene.
        var responsable = await Actividades.AsignarAsync(r.A, null, r.A.TecnicoId);
        Assert.True(responsable.Estado == HttpStatusCode.Created, responsable.Texto);
        var actividad = await ActividadAsync(r, ls);
        await RenglonAsync(r, 5, "enEsperaRefaccion", 0, (p, 3m, 3m));

        // 6. Entregar 2 al mecánico.
        _ = await EntregarAsync(r, lr, 2m);
        await RenglonAsync(r, 6, "enEsperaRefaccion", 1, (p, 1m, 1m));
        await LineaEsAsync(r, 6, lr, 2m, 0m, 2m, 1m);

        // 7. Entregar 1: la reserva queda consumida.
        var tercera = await EntregarAsync(r, lr, 1m);
        await RenglonAsync(r, 7, "enEsperaRefaccion", 2, (p, 0m, 0m));
        await LineaEsAsync(r, 7, lr, 3m, 0m, 1m, 1m);
        Assert.Equal(1, await e.ContarAsync("inv_reserva", $"origen_linea_id = UUID_TO_BIN('{lr}') AND estado = 'consumida'"));

        // 8. Intentar entregar la cuarta: 422 y nada cambia.
        var version = await Actividades.VersionAsync(r.A);
        var cuarta = await EntregaAsync(r, lr, 1m);
        Assert.True(cuarta.Estado == HttpStatusCode.UnprocessableEntity, cuarta.Texto);
        Assert.Equal(version, await Actividades.VersionAsync(r.A));
        await RenglonAsync(r, 8, "enEsperaRefaccion", 2, (p, 0m, 0m));
        await LineaEsAsync(r, 8, lr, 3m, 0m, 1m, 1m);

        // 9. Una venía defectuosa: se devuelve al no vendible, con reposición.
        await DevolverAsync(r, lr, tercera, 1m, danada: true, reponer: true);
        await RenglonAsync(r, 9, "enEsperaRefaccion", 3, (p, 0m, 0m));
        Assert.Equal(1m, (await PiezaAsync(r, p, r.NoVendible)).Existencia);
        await LineaEsAsync(r, 9, lr, 2m, 0m, 2m, 2m);

        // 10. Compras recibe 5.
        await CompraRecibidaAsync(r, p, 5m, 100m);
        await RenglonAsync(r, 10, "enEsperaRefaccion", 3, (p, 5m, 0m));
        await LineaEsAsync(r, 10, lr, 2m, 0m, 2m, 2m);

        // 11. La tarea completa la reserva: objetivo 3 entregadas + 2 pendientes = 5; toma 2 (K1) y la orden sale de la espera.
        Assert.Equal(1, await VueltaAsync(r));
        await RenglonAsync(r, 11, "enProceso", 3, (p, 5m, 2m));
        await LineaEsAsync(r, 11, lr, 2m, 0m, 2m, 0m);

        // 12. Entregar 2.
        _ = await EntregarAsync(r, lr, 2m);
        await RenglonAsync(r, 12, "enProceso", 4, (p, 3m, 0m));
        await LineaEsAsync(r, 12, lr, 4m, 0m, 0m, 0m);

        // 13 y 14. Terminar S y el trabajo; calidad pasa.
        await TerminarActividadAsync(r, actividad);
        await TerminarTrabajoYCalidadAsync(r);
        await RenglonAsync(r, 14, "enControlCalidad", 4, (p, 3m, 0m));

        // 15. Cierre técnico: un documento con 1 × S y 4 × R surtidas por la orden, por 2,088.00; ningún movimiento.
        var cerrada = await CerrarAsync(r, 2088.00m);
        var documento = cerrada.Cuerpo.GetProperty("documento").GetProperty("id").GetString()!;
        Assert.Equal((2088.00m, 2088.00m), (cerrada.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal(), cerrada.Cuerpo.GetProperty("documento").GetProperty("saldoPorPagar").GetDecimal()));
        await RenglonAsync(r, 15, "listaEntrega", 4, (p, 3m, 0m));
        Assert.Equal(1, await DocumentosAsync(r));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{documento}') AND origen_linea_id = UUID_TO_BIN('{lr}') AND cantidad = 4 AND surtida_por_origen = 1"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{documento}') AND origen_linea_id = UUID_TO_BIN('{ls}') AND cantidad = 1 AND surtida_por_origen = 0"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{lr}') AND cantidad_cobrada = 4 AND cantidad_consumida = 4"));

        // 16. Cobrar en caja: saldo 0 y ningún movimiento.
        await CobrarAsync(r, documento, 2088.00m);
        Assert.Equal(0m, await DocumentoSaldoAsync(r, documento));
        await RenglonAsync(r, 16, "listaEntrega", 4, (p, 3m, 0m));

        // 17. Entregar la unidad.
        await EntregarUnidadAsync(r);
        await RenglonAsync(r, 17, "entregada", 4, (p, 3m, 0m));

        // Cuadra: 3 + 5 de compra − 5 entregadas = 3 en el vendible y 1 en el no vendible; salieron 5, regresó 1; un solo documento.
        Assert.Equal((5m, 1m), (await SumaAsync(r, p, "salida"), await SumaAsync(r, p, "entrada")));
        Assert.Equal(1m, (await PiezaAsync(r, p, r.NoVendible)).Existencia);
        Assert.Equal(1, await DocumentosAsync(r));
    }

    // ---- §14.2 ----

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_14_2_orden_con_ampliacion_y_pieza_sustituida_con_anticipo()
    {
        var r = await RecorridoAsync();
        using var e = r.E;
        var t = r.A.T;
        var s = await e.ProductoAsync(t, "REC2-S", 600m, tipo: "servicio");
        var s2 = await e.ProductoAsync(t, "REC2-S2", 250m, tipo: "servicio");
        var f = await e.ProductoAsync(t, "REC2-F", 400m, existencia: 1m, costo: 200m);
        var h = await e.ProductoAsync(t, "REC2-H", 450m, existencia: 5m, costo: 220m);
        var pp = await e.ProductoAsync(t, "REC2-P", 50m, existencia: 10m, costo: 20m);
        var equivalencia = await e.PublicarAsync($"/api/v1/cat/conceptos/{f}/equivalencias", t.Admin, new { equivalenteId = h, direccion = "bidireccional" });
        Assert.True(equivalencia.Estado == HttpStatusCode.Created, equivalencia.Texto);

        // 1. Autoriza el presupuesto 1: 1,400.00 + 224.00 = 1,624.00.
        var p1 = await PresupuestoAsync(r, false, null, ("manoObra", s, 1m), ("refaccion", f, 2m));
        Assert.Equal(1624.00m, p1.Total);
        var (ls, lf) = (p1.Lineas[0], p1.Lineas[1]);
        await AutorizarTodoAsync(r, p1);
        var responsable = await Actividades.AsignarAsync(r.A, null, r.A.TecnicoId);
        Assert.True(responsable.Estado == HttpStatusCode.Created, responsable.Texto);
        await RenglonAsync(r, 1, "enEsperaRefaccion", 0, (f, 1m, 1m), (h, 5m, 0m), (pp, 10m, 0m));
        await LineaEsAsync(r, 1, lf, 0m, 0m, 2m, 1m);

        // 2. La caja recibe el anticipo a nombre de la orden.
        _ = await AnticipoAsync(r, 1000m);
        Assert.Equal(1000m, await SaldoDeAnticiposAsync(r));

        // 3. Entregar 1 × F; comenzar S.
        _ = await EntregarAsync(r, lf, 1m);
        var actividadS = await ActividadAsync(r, ls);
        await RenglonAsync(r, 3, "enEsperaRefaccion", 1, (f, 0m, 0m), (h, 5m, 0m), (pp, 10m, 0m));
        await LineaEsAsync(r, 3, lf, 1m, 0m, 1m, 1m);

        // 4. Sustituir la F que falta por H: cuesta más, no hereda; nace propuesta en un complementario.
        var sustituida = await e.ConClaveAsync(
            HttpMethod.Post, $"{r.Ruta}/lineas/{lf}/sustituir", r.Jefe,
            new { sustitucionId = EscenarioTaller.NuevoId(), lineaNuevaId = EscenarioTaller.NuevoId(), conceptoId = h, cantidad = 1m, motivo = "No llega la F", version = await Actividades.VersionAsync(r.A) },
            EscenarioTaller.NuevoId());
        Assert.True(sustituida.Estado == HttpStatusCode.Created, sustituida.Texto);
        Assert.False(sustituida.Cuerpo.GetProperty("heredaAutorizacion").GetBoolean());
        Assert.Equal("propuesta", sustituida.Cuerpo.GetProperty("lineaNueva").GetProperty("estado").GetString());
        Assert.True((await e.ObtenerAsync(r.Ruta, r.A.M.Asesor)).Cuerpo.GetProperty("complementarioPendiente").GetBoolean());
        await RenglonAsync(r, 4, "enEsperaRefaccion", 1, (f, 0m, 0m), (h, 5m, 0m), (pp, 10m, 0m));
        await LineaEsAsync(r, 4, lf, 1m, 0m, 1m, 1m);

        // 5. Ampliación en el mismo complementario: S2 y 2 × P. Se envía: 800.00 + 128.00 = 928.00; la orden no regresa a presupuestada.
        var p2 = await PresupuestoAsync(r, true, 2, ("manoObra", s2, 1m), ("refaccion", pp, 2m));
        Assert.Equal(928.00m, p2.Total);
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", "es_complementario = 1"));
        await RenglonAsync(r, 5, "enEsperaRefaccion", 1, (f, 0m, 0m), (h, 5m, 0m), (pp, 10m, 0m));

        // 6. El cliente lo autoriza: a F se le suma 1 no requerida; se reservan 1 × H y 2 × P; ya no falta nada.
        await AutorizarTodoAsync(r, p2);
        var lh = sustituida.Cuerpo.GetProperty("lineaNueva").GetProperty("id").GetString()!;
        var lp = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM tal_orden_linea WHERE orden_id = UUID_TO_BIN('{r.A.Orden}') AND concepto_id = UUID_TO_BIN('{pp}')");
        var ls2 = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM tal_orden_linea WHERE orden_id = UUID_TO_BIN('{r.A.Orden}') AND concepto_id = UUID_TO_BIN('{s2}')");
        await RenglonAsync(r, 6, "enProceso", 1, (f, 0m, 0m), (h, 5m, 1m), (pp, 10m, 2m));
        await LineaEsAsync(r, 6, lf, 1m, 1m, 0m, 0m);

        // 7. Entregar 1 × H y 2 × P.
        _ = await EntregarAsync(r, lh, 1m);
        var entregaP = await EntregarAsync(r, lp, 2m);
        await RenglonAsync(r, 7, "enProceso", 3, (f, 0m, 0m), (h, 4m, 0m), (pp, 8m, 0m));

        // 8. Sobró 1 × P: devolver sin reposición; no cae en espera.
        await DevolverAsync(r, lp, entregaP, 1m, danada: false, reponer: false);
        await RenglonAsync(r, 8, "enProceso", 4, (f, 0m, 0m), (h, 4m, 0m), (pp, 9m, 0m));
        await LineaEsAsync(r, 8, lp, 1m, 1m, 0m, 0m);

        // 9. Terminar S, S2 y el trabajo; calidad pasa.
        await TerminarActividadAsync(r, actividadS);
        await TerminarActividadAsync(r, await ActividadAsync(r, ls2));
        await TerminarTrabajoYCalidadAsync(r);
        await RenglonAsync(r, 9, "enControlCalidad", 4, (f, 0m, 0m), (h, 4m, 0m), (pp, 9m, 0m));

        // 10. Cierre: 1,750.00 + 280.00 = 2,030.00; se aplica el anticipo y quedan 1,030.00 por pagar.
        var cerrada = await CerrarAsync(r, 2030.00m);
        var documento = cerrada.Cuerpo.GetProperty("documento").GetProperty("id").GetString()!;
        Assert.Equal((2030.00m, 1030.00m), (cerrada.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal(), cerrada.Cuerpo.GetProperty("documento").GetProperty("saldoPorPagar").GetDecimal()));
        Assert.Equal(1000m, cerrada.Cuerpo.GetProperty("anticiposAplicados").EnumerateArray().Sum(a => a.GetProperty("importe").GetDecimal()));
        await RenglonAsync(r, 10, "listaEntrega", 4, (f, 0m, 0m), (h, 4m, 0m), (pp, 9m, 0m));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{lf}') AND cantidad_cobrada = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{lp}') AND cantidad_cobrada = 1"));
        Assert.Equal(5, await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{documento}')"));
        Assert.Equal(0m, await SaldoDeAnticiposAsync(r));

        // 11. Cobrar el resto.
        await CobrarAsync(r, documento, 1030.00m);
        Assert.Equal(0m, await DocumentoSaldoAsync(r, documento));
        await RenglonAsync(r, 11, "listaEntrega", 4, (f, 0m, 0m), (h, 4m, 0m), (pp, 9m, 0m));

        // 12. Entregar la unidad.
        await EntregarUnidadAsync(r);
        await RenglonAsync(r, 12, "entregada", 4, (f, 0m, 0m), (h, 4m, 0m), (pp, 9m, 0m));
        Assert.Equal(1, await DocumentosAsync(r));
    }

    // ---- §14.3 ----

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_14_3_orden_cancelada_con_piezas_ya_entregadas_y_anticipo_devuelto()
    {
        var r = await RecorridoAsync();
        using var e = r.E;
        var t = r.A.T;
        var s = await e.ProductoAsync(t, "REC3-S", 500m, tipo: "servicio");
        var pr = await e.ProductoAsync(t, "REC3-R", 250m, existencia: 2m, costo: 100m);
        var q = await e.ProductoAsync(t, "REC3-Q", 90m, existencia: 10m, costo: 40m);

        // 1. Autoriza todo: 1,610.00 + 257.60 = 1,867.60.
        var p1 = await PresupuestoAsync(r, false, null, ("manoObra", s, 1m), ("refaccion", pr, 3m), ("refaccion", q, 4m));
        Assert.Equal(1867.60m, p1.Total);
        var (lr, lq) = (p1.Lineas[1], p1.Lineas[2]);
        await AutorizarTodoAsync(r, p1);
        var responsable = await Actividades.AsignarAsync(r.A, null, r.A.TecnicoId);
        Assert.True(responsable.Estado == HttpStatusCode.Created, responsable.Texto);
        await RenglonAsync(r, 1, "enEsperaRefaccion", 0, (pr, 2m, 2m), (q, 10m, 4m));
        await LineaEsAsync(r, 1, lr, 0m, 0m, 3m, 1m);
        await LineaEsAsync(r, 1, lq, 0m, 0m, 4m, 0m);

        // 2. La caja recibe el anticipo.
        var anticipo = await AnticipoAsync(r, 500m);

        // 3. Entregar 2 × R y 1 × Q; nadie comienza el trabajo.
        var entregaR = await EntregarAsync(r, lr, 2m);
        _ = await EntregarAsync(r, lq, 1m);
        await RenglonAsync(r, 3, "enEsperaRefaccion", 2, (pr, 0m, 0m), (q, 9m, 3m));
        await LineaEsAsync(r, 3, lr, 2m, 0m, 1m, 1m);
        await LineaEsAsync(r, 3, lq, 1m, 0m, 3m, 0m);

        // 4. Llega 1 × R y la tarea la reserva: la orden pasa a en proceso sin actividad iniciada.
        await CompraRecibidaAsync(r, pr, 1m, 100m);
        Assert.Equal(1, await VueltaAsync(r));
        await RenglonAsync(r, 4, "enProceso", 2, (pr, 1m, 1m), (q, 9m, 3m));
        await LineaEsAsync(r, 4, lr, 2m, 0m, 1m, 0m);

        // 5. El cliente desiste. Cancelar: 422 BR-TAL-017 (2 × R y 1 × Q sin resolver).
        async Task<RespuestaHttp> CancelarAsync() => await e.ConClaveAsync(
            HttpMethod.Post, $"{r.Ruta}/cancelar", r.Jefe, new { motivo = "El cliente desiste", version = await Actividades.VersionAsync(r.A) }, EscenarioTaller.NuevoId());
        var sinResolver = await CancelarAsync();
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-017"), (sinResolver.Estado, sinResolver.Codigo));
        await RenglonAsync(r, 5, "enProceso", 2, (pr, 1m, 1m), (q, 9m, 3m));

        // 6. Devolver 2 × R, sin reposición.
        await DevolverAsync(r, lr, entregaR, 2m, danada: false, reponer: false);
        await RenglonAsync(r, 6, "enProceso", 3, (pr, 3m, 1m), (q, 9m, 3m));
        await LineaEsAsync(r, 6, lr, 0m, 2m, 1m, 0m);

        // 7. La Q ya se abrió: cargo interno, con autorización por 90.00.
        object Clasificar(string? autorizacion, int version) => new
        {
            consumos = new[] { new { lineaId = lq, cantidad = 1m, clasificacion = "cargoInterno", motivo = "Se abrió y no puede volver" } },
            autorizacionId = autorizacion,
            version,
        };
        var pide = await e.ConClaveAsync(HttpMethod.Post, $"{r.Ruta}/clasificar-consumo", r.Jefe, Clasificar(null, await Actividades.VersionAsync(r.A)), EscenarioTaller.NuevoId());
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal(90.00m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", r.Gerente, new { motivo = "Pieza abierta" })).Estado == HttpStatusCode.OK);
        var clasificada = await e.ConClaveAsync(HttpMethod.Post, $"{r.Ruta}/clasificar-consumo", r.Jefe, Clasificar(solicitud, await Actividades.VersionAsync(r.A)), EscenarioTaller.NuevoId());
        Assert.True(clasificada.Estado == HttpStatusCode.OK, clasificada.Texto);
        await RenglonAsync(r, 7, "enProceso", 3, (pr, 3m, 1m), (q, 9m, 3m));

        // 8. Cancelar: 422 por el anticipo pendiente.
        var conAnticipo = await CancelarAsync();
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.orden.anticipo_pendiente"), (conAnticipo.Estado, conAnticipo.Codigo));
        await RenglonAsync(r, 8, "enProceso", 3, (pr, 3m, 1m), (q, 9m, 3m));

        // 9. La caja devuelve el anticipo (con la autorización que pida VEN).
        var motivo = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DESISTE582', 'El cliente desiste', 'devolucionAnticipo', 1, UTC_TIMESTAMP(3))");
        var versionAnticipo = (await e.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", r.Caja)).Cuerpo.GetProperty("version").GetInt32();
        var devolucionId = EscenarioTaller.NuevoId();
        Task<RespuestaHttp> DevolverAnticipoAsync(string? autorizacion) => e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/ven/anticipos/{anticipo}/devolver", r.Caja,
            new { devolucionId, importe = 500m, motivoId = motivo, observaciones = "El cliente desiste", autorizacionId = autorizacion, version = versionAnticipo }, EscenarioTaller.NuevoId());
        var devuelto = await DevolverAnticipoAsync(null);
        if (devuelto.Estado == HttpStatusCode.PreconditionRequired)
        {
            var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{devuelto.Propiedad("solicitudId")}/aprobar", r.Gerente, new { motivo = "El cliente desiste" });
            Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
            devuelto = await DevolverAnticipoAsync(devuelto.Propiedad("solicitudId"));
        }

        Assert.True(devuelto.Estado == HttpStatusCode.OK, devuelto.Texto);
        Assert.Equal(0m, await SaldoDeAnticiposAsync(r));

        // 10. Cancelar (fila 21): se sueltan las reservas; R cancelada sin consumo; Q cancelada con su consumo de 1, sin cobrar; ningún documento.
        var cancelada = await CancelarAsync();
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        await RenglonAsync(r, 10, "cancelada", 3, (pr, 3m, 0m), (q, 9m, 0m));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{lr}') AND estado = 'cancelada' AND cantidad_consumida = 0"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{lq}') AND estado = 'cancelada' AND cantidad_consumida = 1 AND cantidad_cobrada = 0"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cancelar' AND estado_anterior = 'en_proceso' AND estado_nuevo = 'cancelada'"));
        Assert.Equal(0, await DocumentosAsync(r));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));

        // Cuadra: R 2 + 1 de compra, las 3 en el almacén; Q 10 − 1 = 9 y la que falta tiene autorización, motivo y responsable.
        Assert.Equal(1, await e.ContarAsync("tal_consumo_no_cobrado", $"clasificacion = 'cargo_interno' AND cantidad = 1 AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
    }
}

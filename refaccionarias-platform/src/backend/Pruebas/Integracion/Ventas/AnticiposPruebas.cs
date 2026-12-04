using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Verificacion;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// Anticipos en VEN (SPEC-VEN-003 §5.1, «Anticipos»; BR-VEN-012; IT-084, K9). Recibir lo hace POS dentro de su transacción: aquí se llama a <c>IAnticipos</c> en proceso como lo haría POS.
/// Datos ficticios; rutas y códigos con literales propios (L4). Importes con centavos distintivos.
/// </summary>
public sealed class AnticiposPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(MundoDeCorrecciones M, string Usuario, string Autorizador, string MotivoAnticipo);

    private static async Task<Mundo> CrearAsync(MySqlDesechable mysql, string migraciones)
    {
        var m = await EscenarioCorrecciones.CrearAsync(mysql, migraciones);
        var usuario = await EscenarioCatalogo.UsuarioAsync(m.E, "anticipos", [.. EscenarioVentas.Todos, "ven.anticipo.recibir", "ven.venta.cancelar", "ven.devolucion.registrar"]);
        var autorizador = await EscenarioCatalogo.UsuarioAsync(m.E, "autoriza", ["ven.anticipo.autorizar", "ven.cancelacion.autorizar", "ven.devolucion.autorizar"]);
        await m.E.SerieAsync(m.T.Admin, "ven.anticipo");
        var motivo = EscenarioVentas.NuevoId();
        await m.E.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DESISTE', 'Desiste', 'devolucionAnticipo', 1, UTC_TIMESTAMP(3))");
        return new Mundo(m, usuario, autorizador, motivo);
    }

    private static async Task<Resultado<AnticipoRecibido>> RecibirAsync(Mundo w, string anticipo, string cliente, decimal importe, OrigenDeDocumento? origen = null) =>
        await w.M.E.EnProcesoAsync(
            w.Usuario, s => s.GetRequiredService<IAnticipos>().RecibirAsync(new RecibirAnticipoComando(Guid.Parse(anticipo), Guid.Parse(cliente), origen, null, "Prueba", importe, null), CancellationToken.None));

    private static async Task<int> VersionAsync(Mundo w, string anticipo) =>
        (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", w.Usuario)).Cuerpo.GetProperty("version").GetInt32();

    private static Task<RespuestaHttp> AplicarAsync(Mundo w, string anticipo, string documento, decimal importe, int version, string? aplicacion = null) =>
        w.M.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/ven/anticipos/{anticipo}/aplicar", w.Usuario, new { aplicacionId = aplicacion ?? EscenarioVentas.NuevoId(), documentoId = documento, importe, version }, null);

    private static Task<RespuestaHttp> DevolverAsync(Mundo w, string anticipo, decimal importe, int version, string devolucion, string? autorizacion = null) =>
        w.M.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/ven/anticipos/{anticipo}/devolver", w.Usuario,
            new { devolucionId = devolucion, importe, motivoId = w.MotivoAnticipo, observaciones = "Desiste", autorizacionId = autorizacion, version }, null);

    private static async Task<string> AprobarAsync(Mundo w, RespuestaHttp pedida)
    {
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var r = await w.M.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", w.Autorizador, new { motivo = "Autorizado en la prueba" });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return solicitud;
    }

    private static async Task<decimal> SaldoAsync(Mundo w, string anticipo) =>
        (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", w.Usuario)).Cuerpo.GetProperty("saldo").GetDecimal();

    private static async Task<decimal> TotalAsync(Mundo w, string documento) =>
        (await w.M.E.ObtenerAsync($"/api/v1/ven/documentos/{documento}", w.Usuario)).Cuerpo.GetProperty("total").GetDecimal();

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_SPEC_VEN_003_T8_el_historial_del_cliente_trae_solo_los_anticipos_de_la_empresa_y_sucursal_y_pide_el_permiso()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var p = await w.M.E.ProductoAsync(w.M.T, "ANT-H", 100m, existencia: 30m);
        var cliente = await w.M.E.ClienteAsync(w.M.T, "Cliente con historial");
        var (reciente, antiguo, otraSucursal, otraEmpresa) = (EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId(), EscenarioVentas.NuevoId());
        foreach (var (id, importe) in new[] { (reciente, 417.63m), (antiguo, 52.19m), (otraSucursal, 61.07m), (otraEmpresa, 73.41m) })
        {
            var r = await RecibirAsync(w, id, cliente, importe);
            Assert.True(r.EsCorrecto, r.Error?.Codigo);
        }

        var doc = await w.M.VenderAsync([new(p, 2m)], cliente);
        var aplicada = await AplicarAsync(w, reciente, doc, 100.25m, await VersionAsync(w, reciente));
        Assert.True(aplicada.Estado == HttpStatusCode.OK, aplicada.Texto);
        await w.M.E.EjecutarAsync($"UPDATE ven_anticipo SET creado_en = '2025-01-01' WHERE id = UUID_TO_BIN('{antiguo}')");
        await w.M.E.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE ven_anticipo SET sucursal_id = UUID_TO_BIN('{EscenarioVentas.NuevoId()}') WHERE id = UUID_TO_BIN('{otraSucursal}'); SET foreign_key_checks = 1");
        await w.M.E.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE ven_anticipo SET empresa_id = UUID_TO_BIN('{EscenarioVentas.NuevoId()}') WHERE id = UUID_TO_BIN('{otraEmpresa}'); SET foreign_key_checks = 1");
        var sinPermiso = await EscenarioCatalogo.UsuarioAsync(w.M.E, "sin_anticipos", [.. EscenarioVentas.Todos]);

        var ruta = $"/api/v1/ter/terceros/{cliente}/historial?modulo=ven";
        var vista = await w.M.E.ObtenerAsync(ruta, w.Usuario);
        Assert.True(vista.Estado == HttpStatusCode.OK, vista.Texto);
        var seccion = vista.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("titulo").GetString() == "Anticipos");

        Assert.Equal(2, seccion.GetProperty("total").GetInt32());
        var elementos = seccion.GetProperty("elementos").EnumerateArray().ToList();
        Assert.Equal([reciente, antiguo], elementos.Select(x => x.GetProperty("id").GetString()));
        var folio = (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{reciente}", w.Usuario)).Propiedad("folio");
        Assert.Equal(
            ("anticipo", folio, 417.63m, "Saldo 317.38", "vigente"),
            (elementos[0].GetProperty("tipo").GetString(), elementos[0].GetProperty("folio").GetString(), elementos[0].GetProperty("importe").GetDecimal(),
                elementos[0].GetProperty("resumen").GetString(), elementos[0].GetProperty("estado").GetString()));

        var negada = await w.M.E.ObtenerAsync(ruta, sinPermiso);
        Assert.True(negada.Estado == HttpStatusCode.OK, negada.Texto);
        Assert.DoesNotContain(negada.Cuerpo.GetProperty("secciones").EnumerateArray(), s => s.GetProperty("titulo").GetString() == "Anticipos");
        Assert.DoesNotContain("417.63", negada.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_anticipo_se_aplica_en_parte_y_se_devuelve_a_saldo_a_favor_sin_pasar_de_su_saldo()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var p = await w.M.E.ProductoAsync(w.M.T, "ANT-1", 100m, existencia: 30m);
        var cliente = await w.M.E.ClienteAsync(w.M.T, "Cliente con anticipo");
        var anticipo = EscenarioVentas.NuevoId();

        var recibido = await RecibirAsync(w, anticipo, cliente, 417.63m);
        Assert.True(recibido.EsCorrecto, recibido.Error?.Codigo);
        Assert.Equal((417.63m, 417.63m), (recibido.Valor.Importe, recibido.Valor.Saldo));
        Assert.Equal((Guid.Parse(cliente), "Cliente con anticipo", "USD"), (recibido.Valor.Cliente.Id, recibido.Valor.Cliente.Nombre, recibido.Valor.Moneda));
        Assert.Equal(1, await w.M.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.anticipo.recibido'"));
        var repetido = await RecibirAsync(w, anticipo, cliente, 417.63m);
        Assert.Equal("ven.anticipo.ya_registrado", repetido.Error?.Codigo);

        // Público en general: no se recibe (BR-VEN-012).
        var publico = (await w.M.E.EnProcesoAsync(w.Usuario, async s => Resultado.Correcto((await s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None))!.Id))).Valor;
        Assert.Equal("ven.anticipo.cliente_no_identificado", (await RecibirAsync(w, EscenarioVentas.NuevoId(), publico.ToString(), 10m)).Error?.Codigo);

        // Aplicar en parte a un documento pendiente del mismo cliente: baja el saldo del documento y el del anticipo; no pasa por caja.
        var doc = await w.M.VenderAsync([new(p, 2m)], cliente);
        var total = await TotalAsync(w, doc);
        var aplicacion = EscenarioVentas.NuevoId();
        var aplicada = await AplicarAsync(w, anticipo, doc, 100.25m, await VersionAsync(w, anticipo), aplicacion);
        Assert.True(aplicada.Estado == HttpStatusCode.OK, aplicada.Texto);
        Assert.Equal((100.25m, 317.38m, total - 100.25m, false), (
            aplicada.Cuerpo.GetProperty("aplicado").GetDecimal(), aplicada.Cuerpo.GetProperty("saldoAnticipo").GetDecimal(), aplicada.Cuerpo.GetProperty("saldoPorPagar").GetDecimal(),
            aplicada.Cuerpo.GetProperty("pagado").GetBoolean()));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{doc}') AND importe_anticipos = 100.25 AND saldo_por_pagar = {total - 100.25m}"));
        Assert.Equal(0, await w.M.E.ContarAsync("pos_pago"));
        Assert.Equal(1, await w.M.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.anticipo.aplicado'"));
        Assert.Equal(1, await w.M.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.saldo_actualizado' AND cuerpo LIKE '%anticipo%'"));

        // El mismo aplicacionId con otra clave: 409 y no se aplica dos veces. Versión vieja: 409.
        var otraVez = await AplicarAsync(w, anticipo, doc, 100.25m, await VersionAsync(w, anticipo), aplicacion);
        Assert.Equal((HttpStatusCode.Conflict, "ven.aplicacion.ya_registrada"), (otraVez.Estado, otraVez.Codigo));
        Assert.Equal(317.38m, await SaldoAsync(w, anticipo));
        var vieja = await AplicarAsync(w, anticipo, doc, 1m, 1);
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));

        // Más que el saldo del documento: el error de VEN-001.
        var excede = await AplicarAsync(w, anticipo, doc, total, await VersionAsync(w, anticipo));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.pago_excede_saldo"), (excede.Estado, excede.Codigo));

        // Devolver a saldo a favor: pide la autorización de otra persona (límite cero) y no pasa del saldo.
        var devolucion = EscenarioVentas.NuevoId();
        var version = await VersionAsync(w, anticipo);
        var pedida = await DevolverAsync(w, anticipo, 300.38m, version, devolucion);
        var devuelta = await DevolverAsync(w, anticipo, 300.38m, version, devolucion, await AprobarAsync(w, pedida));
        Assert.True(devuelta.Estado == HttpStatusCode.OK, devuelta.Texto);
        Assert.Equal((17m, 300.38m, "vigente"), (devuelta.Cuerpo.GetProperty("saldo").GetDecimal(), devuelta.Cuerpo.GetProperty("saldoFavorGenerado").GetDecimal(), devuelta.Cuerpo.GetProperty("estado").GetString()));
        Assert.Equal(300.38m, await w.M.SaldoFavorAsync(cliente));
        Assert.Equal(1, await w.M.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.anticipo.devuelto'"));
        var demasiado = await DevolverAsync(w, anticipo, 17.01m, await VersionAsync(w, anticipo), EscenarioVentas.NuevoId());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.anticipo.saldo_insuficiente"), (demasiado.Estado, demasiado.Codigo));
        Assert.Equal(17m, demasiado.Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(17m, await SaldoAsync(w, anticipo));

        // Sin el permiso de anticipos: 403. La lista con saldo del cliente lo trae.
        Assert.Equal(HttpStatusCode.Forbidden, (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos?clienteId={cliente}", w.M.Cajero)).Estado);
        var lista = await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos?clienteId={cliente}&conSaldo=true", w.Usuario);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());

        await VerificarDatosPruebas.ExigirSanosAsync(w.M.E.Cadena, ["ven"], "pasa  ven.anticipos:", "pasa  ven.saldos:", "pasa  ven.folios.ven_anticipo:");
        await w.M.E.EjecutarAsync("UPDATE ven_anticipo SET importe = 0.01");
        await VerificarDatosPruebas.ExigirFallasAsync(w.M.E.Cadena, "ven.anticipos");
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_53_un_anticipo_de_500_sobre_un_documento_de_1200_deja_700_por_cobrar_y_saldo_cero_y_aplicar_mas_se_rechaza()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var p = await w.M.E.ProductoAsync(w.M.T, "CP-53", 1200m, existencia: 5m);
        var cliente = await w.M.E.ClienteAsync(w.M.T, "Cliente del caso 53");
        var anticipo = EscenarioVentas.NuevoId();
        var recibido = await RecibirAsync(w, anticipo, cliente, 500.00m);
        Assert.True(recibido.EsCorrecto, recibido.Error?.Codigo);
        var doc = await w.M.VenderAsync([new(p, 1m)], cliente);
        Assert.Equal(1200.00m, await TotalAsync(w, doc));

        // Más que el saldo del anticipo (y menos que el del documento): se rechaza y no cambia nada.
        var demasiado = await AplicarAsync(w, anticipo, doc, 500.01m, await VersionAsync(w, anticipo));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.anticipo.saldo_insuficiente"), (demasiado.Estado, demasiado.Codigo));
        Assert.Equal(500.00m, demasiado.Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(0, await w.M.E.ContarAsync("ven_anticipo_aplicacion"));

        var aplicada = await AplicarAsync(w, anticipo, doc, 500.00m, await VersionAsync(w, anticipo));
        Assert.True(aplicada.Estado == HttpStatusCode.OK, aplicada.Texto);
        Assert.Equal((500.00m, 0.00m, 700.00m, false), (
            aplicada.Cuerpo.GetProperty("aplicado").GetDecimal(), aplicada.Cuerpo.GetProperty("saldoAnticipo").GetDecimal(), aplicada.Cuerpo.GetProperty("saldoPorPagar").GetDecimal(),
            aplicada.Cuerpo.GetProperty("pagado").GetBoolean()));

        // Agotado el anticipo, ni un centavo más.
        var agotado = await AplicarAsync(w, anticipo, doc, 0.01m, await VersionAsync(w, anticipo));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.anticipo.saldo_insuficiente"), (agotado.Estado, agotado.Codigo));
        Assert.Equal(0.00m, await SaldoAsync(w, anticipo));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{doc}') AND importe_anticipos = 500.00 AND saldo_por_pagar = 700.00"));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_anticipo_aplicacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_anticipo_ligado_a_un_origen_solo_se_aplica_a_documentos_de_ese_origen_y_de_su_cliente()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var p = await w.M.E.ProductoAsync(w.M.T, "ANT-2", 100m, existencia: 30m);
        var cliente = await w.M.E.ClienteAsync(w.M.T, "Cliente de origen");
        var otro = await w.M.E.ClienteAsync(w.M.T, "Otro cliente");
        var anticipo = EscenarioVentas.NuevoId();
        Assert.True((await RecibirAsync(w, anticipo, cliente, 50m, new OrigenDeDocumento("otro.modulo", Guid.CreateVersion7()))).EsCorrecto);
        var libre = EscenarioVentas.NuevoId();
        Assert.True((await RecibirAsync(w, libre, cliente, 50m)).EsCorrecto);

        var doc = await w.M.VenderAsync([new(p, 1m)], cliente);
        var r = await AplicarAsync(w, anticipo, doc, 10m, await VersionAsync(w, anticipo));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.anticipo.origen_distinto"), (r.Estado, r.Codigo));
        var ajeno = await w.M.VenderAsync([new(p, 1m)], otro);
        var r2 = await AplicarAsync(w, libre, ajeno, 10m, await VersionAsync(w, libre));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (r2.Estado, r2.Codigo));
        Assert.Equal(0, await w.M.E.ContarAsync("ven_anticipo_aplicacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_08_cancelar_y_devolver_regresan_lo_aplicado_al_saldo_del_anticipo_sin_dinero_de_caja()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var p = await w.M.E.ProductoAsync(w.M.T, "ANT-3", 100m, existencia: 30m);
        var cliente = await w.M.E.ClienteAsync(w.M.T, "Cliente que cancela");
        var anticipo = EscenarioVentas.NuevoId();
        Assert.True((await RecibirAsync(w, anticipo, cliente, 2000m)).EsCorrecto);

        // Cancelar: todo lo aplicado vuelve al anticipo.
        var doc = await w.M.VenderAsync([new(p, 1m)], cliente);
        var total = await TotalAsync(w, doc);
        Assert.Equal(HttpStatusCode.OK, (await AplicarAsync(w, anticipo, doc, total, await VersionAsync(w, anticipo))).Estado);
        Assert.Equal(1, await w.M.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.pagado' AND cuerpo LIKE '%anticipo%'"));
        var cancelada = await w.M.CancelarAutorizadaAsync(doc);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal(total, cancelada.Cuerpo.GetProperty("anticiposRegresados").GetDecimal());
        Assert.Equal(2000m, await SaldoAsync(w, anticipo));
        Assert.Equal(1, await w.M.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.anticipo.regresado'"));

        // Devolver una de dos piezas con saldo a favor: la parte del anticipo vuelve a él y no hay dinero que resolver.
        var doc2 = await w.M.VenderAsync([new(p, 2m)], cliente);
        var total2 = await TotalAsync(w, doc2);
        Assert.Equal(HttpStatusCode.OK, (await AplicarAsync(w, anticipo, doc2, total2, await VersionAsync(w, anticipo))).Estado);
        var linea = (await w.M.E.ObtenerAsync($"/api/v1/ven/documentos/{doc2}", w.Usuario)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var devuelta = await w.M.DevolverAutorizadaAsync(doc2, [EscenarioCorrecciones.Linea(linea, 1m)], "saldoFavor");
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        var aAnticipos = devuelta.Cuerpo.GetProperty("desglose").GetProperty("aAnticipos").GetDecimal();
        Assert.Equal(devuelta.Cuerpo.GetProperty("importeDevolucion").GetDecimal(), aAnticipos);
        Assert.Equal(2000m - total2 + aAnticipos, await SaldoAsync(w, anticipo));
        Assert.Equal(0m, await w.M.SaldoFavorAsync(cliente));
        Assert.Equal(2, await w.M.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.anticipo.regresado'"));
        Assert.Equal(0, await w.M.E.ContarAsync("pos_pago"));

        await VerificarDatosPruebas.ExigirSanosAsync(w.M.E.Cadena, ["ven"], "pasa  ven.saldos:", "pasa  ven.cancelaciones:", "pasa  ven.devoluciones.cantidades:", "pasa  ven.anticipos:");
    }
}

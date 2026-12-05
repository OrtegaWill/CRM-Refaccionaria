using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Contratos K1, K2 y K3 de SPEC-TAL-001 §F (SPEC-TAL-003 T1, T2 y T5; SPEC-INV-001 §5.1): reactivar una reserva consumida con el total objetivo, consultar las
/// reservas de muchos documentos de una vez y reservar sin sesión. INV no sabe quién las usa: los orígenes son textos neutros. Datos ficticios.
/// </summary>
public sealed class ReservasDeContratosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string TipoLinea = "doc.linea";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    private static async Task<(string Admin, string Almacen, string Producto)> BaseAsync(EscenarioDeSesion e, decimal existencia)
    {
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "KRES-1");
        if (existencia > 0)
        {
            Assert.True((await e.EntradaAsync(admin, producto, almacen, existencia, 10m)).EsCorrecto);
        }

        return (admin, almacen, producto);
    }

    private static Task<Resultado<ResultadoReserva>> ReservarAsync(EscenarioDeSesion e, string token, OrigenDocumento origen, string producto, string almacen, decimal cantidad, bool parcial) =>
        e.ComoAsync(token, s => s.GetRequiredService<IReservas>().ReservarAsync(origen, Guid.Parse(producto), Guid.Parse(almacen), cantidad, null, parcial, CancellationToken.None));

    private static Task<Resultado<ResultadoMovimiento>> ConsumirAsync(EscenarioDeSesion e, string token, OrigenDocumento origen, decimal cantidad) =>
        e.ComoAsync(token, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(
            origen, new OrigenDocumento("doc.entrega", Guid.NewGuid(), Guid.NewGuid()), "salida_consumo_orden", cantidad, CancellationToken.None));

    /// <summary>Reserva sin sesión, dentro de una transacción, como la llamaría una tarea programada.</summary>
    private static Task<Resultado<ResultadoReserva>> DesatendidaAsync(EscenarioDeSesion e, Guid empresa, Guid sucursal, OrigenDocumento origen, string producto, string almacen, decimal cantidad) =>
        e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            ct => s.GetRequiredService<IReservasDesatendidas>().ReservarAsync(empresa, sucursal, origen, Guid.Parse(producto), Guid.Parse(almacen), cantidad, ct), CancellationToken.None));

    private static Task<IReadOnlyDictionary<Guid, ReservaConsultada>> DeDocumentosAsync(EscenarioDeSesion e, string token, string tipo, IReadOnlyCollection<Guid> documentos) =>
        e.EnOperacionAsync(async s =>
        {
            var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None);
            Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
            return await s.GetRequiredService<IReservas>().ConsultarDeDocumentosAsync(tipo, documentos, CancellationToken.None);
        });

    [Fact(Timeout = 120_000)]
    public async Task K1_una_reserva_consumida_se_reactiva_con_el_total_objetivo_y_sin_nada_que_tomar_sigue_consumida_sin_error()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 3m);
        var linea = new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid());

        // Parcial de 3 sobre un objetivo de 5, entregada completa: la reserva queda consumida.
        Assert.Equal(3m, (await ReservarAsync(e, admin, linea, producto, almacen, 5m, true)).Valor.CantidadReservada);
        Assert.True((await ConsumirAsync(e, admin, linea, 3m)).EsCorrecto);
        Assert.Equal("consumida", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_reserva"));

        // Sin disponible: sigue consumida, pendiente cero y sin error; no publica nada nuevo.
        var sinNada = await ReservarAsync(e, admin, linea, producto, almacen, 5m, true);
        Assert.True(sinNada.EsCorrecto, sinNada.Error?.Mensaje);
        Assert.Equal("consumida", sinNada.Valor.Estado);
        Assert.Equal(3m, sinNada.Valor.CantidadReservada);
        Assert.Equal(2m, sinNada.Valor.CantidadNoReservada);
        Assert.Equal(0m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal("consumida", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_reserva"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.creada'"));

        // Sin parcial y sin disponible: BR-INV-004, como cualquier reserva.
        Assert.Equal("BR-INV-004", (await ReservarAsync(e, admin, linea, producto, almacen, 5m, false)).Error!.Codigo);

        // Llega mercancía: la misma llamada la reactiva y toma solo la diferencia (5 - 3 consumidas).
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 4m, 10m)).EsCorrecto);
        var reactivada = await ReservarAsync(e, admin, linea, producto, almacen, 5m, true);
        Assert.True(reactivada.EsCorrecto, reactivada.Error?.Mensaje);
        Assert.Equal("activa", reactivada.Valor.Estado);
        Assert.Equal(5m, reactivada.Valor.CantidadReservada);
        Assert.Equal(0m, reactivada.Valor.CantidadNoReservada);
        Assert.Equal(2m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_reserva"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.creada'"));

        // Entregada otra vez completa, con el objetivo igual a lo consumido no cambia nada (ni la versión).
        Assert.True((await ConsumirAsync(e, admin, linea, 2m)).EsCorrecto);
        var version = await e.ConsultarEscalarAsync<int>("SELECT version FROM inv_reserva");
        var igual = await ReservarAsync(e, admin, linea, producto, almacen, 5m, false);
        Assert.True(igual.EsCorrecto, igual.Error?.Mensaje);
        Assert.Equal("consumida", igual.Valor.Estado);
        Assert.Equal(0m, igual.Valor.CantidadNoReservada);
        Assert.Equal(version, await e.ConsultarEscalarAsync<int>("SELECT version FROM inv_reserva"));

        // Menos que lo consumido no es válido.
        Assert.Equal("core.datos_invalidos", (await ReservarAsync(e, admin, linea, producto, almacen, 4m, true)).Error!.Codigo);
        Assert.Equal(2m, await e.ExistenciaAsync(producto, almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task K1_reactivar_una_consumida_compite_por_la_ultima_pieza_y_nunca_se_reserva_de_mas()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 2m);
        var linea = new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid());
        Assert.True((await ReservarAsync(e, admin, linea, producto, almacen, 1m, false)).EsCorrecto);
        Assert.True((await ConsumirAsync(e, admin, linea, 1m)).EsCorrecto);

        // Queda 1 disponible: cinco llamadas reactivan la misma línea (objetivo 2) y cinco líneas nuevas piden 1, todas sin parcial.
        var reactivaciones = Enumerable.Range(0, 5).Select(_ => ReservarAsync(e, admin, linea, producto, almacen, 2m, false)).ToList();
        var nuevas = Enumerable.Range(0, 5).Select(_ => ReservarAsync(e, admin, new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid()), producto, almacen, 1m, false)).ToList();
        await Task.WhenAll(reactivaciones.Concat(nuevas));

        var ganaLaLinea = reactivaciones.Count(t => t.Result.EsCorrecto);
        var ganaOtra = nuevas.Count(t => t.Result.EsCorrecto);
        Assert.True((ganaLaLinea == 5 && ganaOtra == 0) || (ganaLaLinea == 0 && ganaOtra == 1), $"reactivaciones {ganaLaLinea}, nuevas {ganaOtra}");
        Assert.All(reactivaciones.Concat(nuevas).Where(t => !t.Result.EsCorrecto), t => Assert.Equal("BR-INV-004", t.Result.Error!.Codigo));
        Assert.Equal(1m, await e.ReservadoAsync(producto, almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_009_Reducir_reserva_a_lo_consumido_publica_reserva_consumida()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 5m);
        var linea = new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid());
        Assert.True((await ReservarAsync(e, admin, linea, producto, almacen, 5m, false)).EsCorrecto);
        Assert.True((await ConsumirAsync(e, admin, linea, 3m)).EsCorrecto);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.consumida'"));

        var reducida = await ReservarAsync(e, admin, linea, producto, almacen, 3m, false);

        Assert.True(reducida.EsCorrecto, reducida.Error?.Mensaje);
        Assert.Equal("consumida", reducida.Valor.Estado);
        Assert.Equal(0m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.consumida'"));
        var cuerpo = await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'inv.reserva.consumida'");
        using var json = System.Text.Json.JsonDocument.Parse(cuerpo!);
        var datos = Buscar(json.RootElement, "pendiente");
        Assert.Equal(0m, datos.GetProperty("pendiente").GetDecimal());
        Assert.Equal(3m, datos.GetProperty("cantidad").GetDecimal());
        Assert.Equal(3m, datos.GetProperty("cantidadConsumida").GetDecimal());
        Assert.Equal("consumida", datos.GetProperty("estado").GetString());

        // Repetir la reducción no cambia nada ni vuelve a publicar.
        Assert.True((await ReservarAsync(e, admin, linea, producto, almacen, 3m, false)).EsCorrecto);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.consumida'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    /// <summary>El objeto del cuerpo del evento que tiene la propiedad pedida, esté o no dentro de un sobre.</summary>
    private static System.Text.Json.JsonElement Buscar(System.Text.Json.JsonElement raiz, string propiedad) =>
        raiz.TryGetProperty(propiedad, out _)
            ? raiz
            : raiz.EnumerateObject().Where(p => p.Value.ValueKind == System.Text.Json.JsonValueKind.Object).Select(p => Buscar(p.Value, propiedad)).First();

    [Fact(Timeout = 180_000)]
    public async Task K2_las_reservas_de_muchos_documentos_salen_por_linea_en_una_llamada_solo_de_la_sucursal_y_del_tipo_pedidos()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 10m);
        var docA = Guid.NewGuid();
        var docB = Guid.NewGuid();
        var a1 = new OrigenDocumento(TipoLinea, docA, Guid.NewGuid());
        var a2 = new OrigenDocumento(TipoLinea, docA, Guid.NewGuid());
        var b1 = new OrigenDocumento(TipoLinea, docB, Guid.NewGuid());
        var otroTipo = new OrigenDocumento("doc.otra_linea", docA, Guid.NewGuid());
        Assert.True((await ReservarAsync(e, admin, a1, producto, almacen, 3m, false)).EsCorrecto);
        Assert.True((await ReservarAsync(e, admin, a2, producto, almacen, 2m, false)).EsCorrecto);
        Assert.True((await ReservarAsync(e, admin, b1, producto, almacen, 1m, false)).EsCorrecto);
        Assert.True((await ReservarAsync(e, admin, otroTipo, producto, almacen, 1m, false)).EsCorrecto);
        Assert.True((await ConsumirAsync(e, admin, a1, 1m)).EsCorrecto);
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(TipoLinea, docB, null, "Ya no se necesita", CancellationToken.None))).EsCorrecto);

        // El mismo documento en otra sucursal y en otra empresa: no debe salir.
        var ajenaSucursal = Guid.NewGuid();
        var ajenaEmpresa = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO inv_reserva (id, empresa_id, sucursal_id, concepto_id, almacen_id, cantidad, cantidad_consumida, estado, origen_tipo, origen_id, origen_linea_id, creado_en) VALUES "
            + Fila(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, producto, almacen, docA, ajenaSucursal) + ", "
            + Fila(EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, producto, almacen, docA, ajenaEmpresa));

        var resultado = await DeDocumentosAsync(e, admin, TipoLinea, [docA, docB, docA, Guid.NewGuid()]);

        Assert.Equal(3, resultado.Count);
        Assert.Equal(new ReservaConsultada(resultado[a1.LineaId].ReservaId, 3m, 1m, 2m, "activa"), resultado[a1.LineaId]);
        Assert.Equal(2m, resultado[a2.LineaId].Pendiente);
        Assert.Equal("liberada", resultado[b1.LineaId].Estado);
        Assert.False(resultado.ContainsKey(otroTipo.LineaId));
        Assert.False(resultado.ContainsKey(ajenaSucursal));
        Assert.False(resultado.ContainsKey(ajenaEmpresa));
        Assert.Empty(await DeDocumentosAsync(e, admin, TipoLinea, []));
        Assert.Empty(await DeDocumentosAsync(e, admin, "doc.no_existe", [docA]));
    }

    [Fact(Timeout = 180_000)]
    public async Task K2_con_mas_documentos_que_un_lote_los_devuelve_todos()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 0m);
        var documentos = Enumerable.Range(0, 1203).Select(_ => Guid.NewGuid()).ToList();
        var lineas = documentos.Select(_ => Guid.NewGuid()).ToList();
        var sql = new StringBuilder(
            "INSERT INTO inv_reserva (id, empresa_id, sucursal_id, concepto_id, almacen_id, cantidad, cantidad_consumida, estado, origen_tipo, origen_id, origen_linea_id, creado_en) VALUES ");
        sql.AppendJoin(", ", documentos.Select((d, i) => Fila(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, producto, almacen, d, lineas[i])));
        await e.EjecutarAsync(sql.ToString());

        var resultado = await DeDocumentosAsync(e, admin, TipoLinea, documentos);

        Assert.Equal(1203, resultado.Count);
        Assert.All(lineas, l => Assert.Equal("consumida", resultado[l].Estado));
    }

    [Fact(Timeout = 120_000)]
    public async Task K3_reservar_sin_sesion_es_parcial_sin_usuario_publica_el_evento_y_respeta_empresa_y_sucursal()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 3m);
        var linea = new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid());

        var r = await DesatendidaAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, linea, producto, almacen, 5m);

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.Equal(3m, r.Valor.CantidadReservada);
        Assert.Equal(2m, r.Valor.CantidadNoReservada);
        Assert.Equal(3m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "creado_por IS NULL AND vigente_hasta IS NULL"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.creada'"));

        // Repetirla es idempotente; consumida y con mercancía nueva, la reactiva (K1).
        Assert.Equal(r.Valor.ReservaId, (await DesatendidaAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, linea, producto, almacen, 5m)).Valor.ReservaId);
        Assert.True((await ConsumirAsync(e, admin, linea, 3m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 1m, 10m)).EsCorrecto);
        var reactivada = await DesatendidaAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, linea, producto, almacen, 5m);
        Assert.Equal("activa", reactivada.Valor.Estado);
        Assert.Equal(4m, reactivada.Valor.CantidadReservada);
        Assert.Equal(1m, await e.ReservadoAsync(producto, almacen));

        // El almacén es de la sucursal uno: con otra sucursal o con otra empresa no existe y no se reserva nada.
        var otraSucursal = await DesatendidaAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid()), producto, almacen, 1m);
        var otraEmpresa = await DesatendidaAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid()), producto, almacen, 1m);
        Assert.False(otraSucursal.EsCorrecto);
        Assert.False(otraEmpresa.EsCorrecto);
        Assert.Equal("core.datos_invalidos", (await DesatendidaAsync(e, Guid.Empty, EscenarioDeSesion.SucursalId, linea, producto, almacen, 5m)).Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_reserva"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task K3_sin_sesion_y_con_sesion_a_la_vez_sobre_la_ultima_pieza_solo_una_la_toma()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 1m);

        var tareas = Enumerable.Range(0, 20).Select(i => i % 2 == 0
            ? DesatendidaAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid()), producto, almacen, 1m)
            : ReservarAsync(e, admin, new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid()), producto, almacen, 1m, false)).ToList();
        var resultados = await Task.WhenAll(tareas);

        Assert.Equal(1m, resultados.Where(r => r.EsCorrecto).Sum(r => r.Valor.ReservaId == Guid.Empty ? 0m : r.Valor.CantidadReservada));
        Assert.Equal(1m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_reserva"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_012_al_reactivar_una_consumida_sin_vigencia_no_hereda_la_anterior()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 2m);
        var linea = new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid());
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(
            linea, Guid.Parse(producto), Guid.Parse(almacen), 1m, DateTimeOffset.UtcNow.AddHours(1), false, CancellationToken.None))).EsCorrecto);
        Assert.True((await ConsumirAsync(e, admin, linea, 1m)).EsCorrecto);
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "vigente_hasta IS NOT NULL"));

        var r = await DesatendidaAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, linea, producto, almacen, 2m);

        Assert.Equal("activa", r.Valor.Estado);
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "vigente_hasta IS NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_K3_con_una_sesion_en_el_contexto_no_se_puede_llamar()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, producto) = await BaseAsync(e, 1m);

        await Assert.ThrowsAsync<InvalidOperationException>(() => e.ComoAsync(admin, s => s.GetRequiredService<IReservasDesatendidas>().ReservarAsync(
            EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, new OrigenDocumento(TipoLinea, Guid.NewGuid(), Guid.NewGuid()),
            Guid.Parse(producto), Guid.Parse(almacen), 1m, CancellationToken.None)));

        Assert.Equal(0, await e.ContarAsync("inv_reserva"));
    }

    /// <summary>Una reserva consumida de 1 escrita directo, para probar la lectura (no altera el reservado del saldo).</summary>
    private static string Fila(Guid empresa, Guid sucursal, string producto, string almacen, Guid documento, Guid linea) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{producto}'), UUID_TO_BIN('{almacen}'), 1, 1, 'consumida', '{TipoLinea}', UUID_TO_BIN('{documento}'), UUID_TO_BIN('{linea}'), NOW(3))");
}

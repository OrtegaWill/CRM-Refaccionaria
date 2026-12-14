using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-597 (SPEC-SYN-005 §5, §6 paso 1, §7 filas 1 y 2; ADR-015 puntos 1 a 3; AC-V2-34): abrir la emergencia en el central y la orden
/// <c>suspenderVenta</c> hasta la sucursal. Central y sucursal en dos bases. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EmergenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Motivo = "Servidor de la sucursal sin respuesta (prueba ficticia)";

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private Task<SucursalEnlazada> EnlazadaAsync() => SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    /// <summary>Captura <c>syn.emergencia.minutos_sin_latido</c> en el central para la sucursal (dato ficticio de prueba; el real está pendiente, DV2-04).</summary>
    private static Task<int> MinutosAsync(SucursalEnlazada e, Guid sucursalId, int minutos) => e.Central.EjecutarSqlAsync(
        "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
        + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(sucursalId)}, '{minutos}', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");

    private static async Task<Resultado<EmergenciaDto>> AbrirAsync(SucursalEnlazada e, Guid sucursalId, SesionDelPortal? sesion = null, string? motivo = Motivo)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>().EjecutarAsync(sesion ?? EscenarioCentral.Sesion, sucursalId, motivo, CancellationToken.None);
    }

    private static async Task<T> ConsultaAsync<T>(SucursalEnlazada e, Func<ConsultarEmergencias, Task<T>> trabajo)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        return await trabajo(alcance.ServiceProvider.GetRequiredService<ConsultarEmergencias>());
    }

    private static Task<VueltaDeCambios> OrdenesAsync(SucursalEnlazada e) =>
        e.EnAlcanceAsync(s => s.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));

    [Fact(Timeout = 180_000)]
    public async Task IT597_1_AC_V2_34_sin_parametro_no_se_abre_con_latido_reciente_tampoco_y_pasado_el_plazo_se_abre_con_orden_y_bitacora()
    {
        await using var e = await EnlazadaAsync();

        // Sin valor capturado (DV2-04) no se abre, ni con la sucursal callada.
        var sinValor = await AbrirAsync(e, EscenarioDeSesion.SucursalId);
        Assert.Equal("syn.emergencia.no_configurada", sinValor.Error?.Codigo);
        Assert.Equal("syn.datos_invalidos", (await AbrirAsync(e, EscenarioDeSesion.SucursalId, motivo: "  ")).Error?.Codigo);

        // AC-V2-34: la sucursal llamó hace menos de 30 minutos.
        _ = await MinutosAsync(e, EscenarioDeSesion.SucursalId, 30);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        e.Central.Reloj.Avanzar(TimeSpan.FromMinutes(29));
        var enLinea = await AbrirAsync(e, EscenarioDeSesion.SucursalId);
        Assert.Equal("syn.emergencia.sucursal_en_linea", enLinea.Error?.Codigo);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_emergencia"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_orden"));

        // Pasado el plazo: emergencia con época 1, orden suspenderVenta pendiente y bitácora del central con el usuario del portal, juntas.
        e.Central.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        var abierta = await AbrirAsync(e, EscenarioDeSesion.SucursalId);
        Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);
        Assert.Equal(("emergencia", 1), (abierta.Valor.Estado, abierta.Valor.Epoca));
        Assert.NotNull(abierta.Valor.UltimoLatidoVisto);
        var id = abierta.Valor.Id;
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(id)} AND estado = 'emergencia' AND epoca = 1 AND abierta_por = {Bin(EscenarioCentral.AdministradorId)} "
            + $"AND sucursal_id = {Bin(EscenarioDeSesion.SucursalId)} AND orden_id = {Bin(abierta.Valor.OrdenId)} AND ultimo_latido_visto IS NOT NULL"));
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(abierta.Valor.OrdenId)} AND tipo = 'suspenderVenta' AND estado = 'pendiente' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.emergenciaId')) = '{id}' AND JSON_EXTRACT(cuerpo, '$.epoca') = 1"));
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'abrir' AND entidad_id = {Bin(id)} AND usuario_id = {Bin(EscenarioCentral.AdministradorId)}"));

        // Otra apertura con la emergencia abierta: 409 activa.
        Assert.Equal("syn.emergencia.activa", (await AbrirAsync(e, EscenarioDeSesion.SucursalId)).Error?.Codigo);

        // Consultas: la sucursal en emergencia y la otra (enlazada en el central) en normal; la emergencia, solo para su empresa y organización.
        using var otra = (await e.Central.EnlaceConTokenAsync(EscenarioDeSesion.OtraSucursalId)).Servidor;
        var estados = await ConsultaAsync(e, c => c.PorSucursalAsync(EscenarioCentral.Sesion, CancellationToken.None));
        Assert.Equal("emergencia", Assert.Single(estados, s => s.SucursalId == EscenarioDeSesion.SucursalId).Estado);
        Assert.Equal("normal", Assert.Single(estados, s => s.SucursalId == EscenarioDeSesion.OtraSucursalId).Estado);
        var una = await ConsultaAsync(e, c => c.UnaAsync(EscenarioCentral.Sesion, id, CancellationToken.None));
        Assert.Equal((Motivo, 1), (una.Valor.Motivo, una.Valor.Epoca));
        var ajena = new SesionDelPortal(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, EscenarioCentral.AdministradorId);
        Assert.Equal("core.no_existe", (await ConsultaAsync(e, c => c.UnaAsync(ajena, id, CancellationToken.None))).Error?.Codigo);
        Assert.Empty(await ConsultaAsync(e, c => c.PorSucursalAsync(ajena, CancellationToken.None)));

        // Una sucursal que no es de la empresa de la sesión no existe.
        Assert.Equal("core.no_existe", (await AbrirAsync(e, EscenarioDeSesion.SucursalDeOtraEmpresaId)).Error?.Codigo);
        Assert.Equal("core.no_existe", (await AbrirAsync(e, EscenarioDeSesion.SucursalId, ajena)).Error?.Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT597_2_ADR_015_1_cuatro_aperturas_a_la_vez_gana_una_sola_con_una_sola_orden()
    {
        await using var e = await EnlazadaAsync();
        _ = await MinutosAsync(e, EscenarioDeSesion.SucursalId, 30);

        var resultados = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => AbrirAsync(e, EscenarioDeSesion.SucursalId))));

        Assert.Single(resultados, r => r.EsCorrecto);
        Assert.All(resultados.Where(r => !r.EsCorrecto), r => Assert.Equal("syn.emergencia.activa", r.Error?.Codigo));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_emergencia"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'suspenderVenta'"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT597_3_D1_con_la_sucursal_caida_mas_de_un_dia_la_orden_no_vence_y_al_volver_suspende_la_venta()
    {
        await using var e = await EnlazadaAsync();
        _ = await MinutosAsync(e, EscenarioDeSesion.SucursalId, 30);
        var abierta = await AbrirAsync(e, EscenarioDeSesion.SucursalId);
        Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);

        // Más que la vigencia de 24 h de las órdenes, en los dos relojes.
        e.Central.Reloj.Avanzar(TimeSpan.FromHours(30));
        e.Sucursal.Reloj.Avanzar(TimeSpan.FromHours(30));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(e));

        Assert.Equal(1, await e.EnSucursalAsync(
            $"SELECT COUNT(*) FROM syn_emergencia_local WHERE emergencia_id = {Bin(abierta.Valor.Id)} AND estado = 'ventaSuspendida' AND epoca = 1 "
            + $"AND sucursal_id = {Bin(EscenarioDeSesion.SucursalId)} AND solicitada_por = {Bin(EscenarioCentral.AdministradorId)}"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(abierta.Valor.OrdenId)} AND estado = 'ejecutada'"));
        Assert.Equal(1, await e.EnSucursalAsync(
            "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia_local' AND accion = 'suspender_venta' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.solicitadaPor')) = '{EscenarioCentral.AdministradorId}'"));

        // Repetir latido y vuelta no suspende otra vez.
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal(VueltaDeCambios.AlDia, await OrdenesAsync(e));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_emergencia_local"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT597_4_la_emergencia_de_una_sucursal_no_llega_a_otra()
    {
        await using var e = await EnlazadaAsync();
        var (_, tokenOtra, servidor) = await e.Central.EnlaceConTokenAsync(EscenarioDeSesion.OtraSucursalId);
        using var _servidor = servidor;
        _ = await MinutosAsync(e, EscenarioDeSesion.OtraSucursalId, 30);
        var deLaOtra = await AbrirAsync(e, EscenarioDeSesion.OtraSucursalId);
        Assert.True(deLaOtra.EsCorrecto, deLaOtra.Error?.Codigo);

        // Esta sucursal no recibe la orden de la otra ni suspende su venta.
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal(VueltaDeCambios.AlDia, await OrdenesAsync(e));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_orden_recibida"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_emergencia_local"));

        // La otra sí, con su token.
        var latido = await e.Central.ConTokenAsync(
            "latido", tokenOtra, "{\"epoca\":1,\"version\":\"1.0.0\",\"secuenciaActual\":0,\"pendientes\":0,\"versiones\":[],\"reloj\":\"2026-11-30T12:00:00Z\"}");
        Assert.Equal(HttpStatusCode.OK, latido.Estado);
        var orden = Assert.Single(latido.Cuerpo.GetProperty("ordenes").EnumerateArray());
        Assert.Equal(("suspenderVenta", deLaOtra.Valor.OrdenId), (orden.GetProperty("tipo").GetString(), orden.GetProperty("id").GetGuid()));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT597_7_latido_y_apertura_a_la_vez_se_ordenan_sin_bloqueo_mutuo_y_la_apertura_ve_el_latido_confirmado()
    {
        await using var e = await EnlazadaAsync();
        _ = await MinutosAsync(e, EscenarioDeSesion.SucursalId, 30);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        var primero = await e.EnCentralAsync($"SELECT UNIX_TIMESTAMP(ultimo_latido_en) * 1000 FROM syn_estado_sucursal WHERE sucursal_id = {Bin(EscenarioDeSesion.SucursalId)}");
        e.Central.Reloj.Avanzar(TimeSpan.FromMinutes(31));

        // La carrera: el latido que vuelve y la apertura, juntos. Lo que pase primero decide; ninguno falla por bloqueo mutuo.
        var latido = Task.Run(() => e.LatidoAsync());
        var apertura = Task.Run(() => AbrirAsync(e, EscenarioDeSesion.SucursalId));
        await Task.WhenAll(latido, apertura);
        Assert.Equal(VueltaDelEnlace.Enviada, await latido);
        var r = await apertura;
        if (r.EsCorrecto)
        {
            // La apertura fue antes: vio el latido anterior (el que se confirmó), no uno a medias.
            Assert.Equal(primero, (long)r.Valor.UltimoLatidoVisto!.Value.ToUnixTimeMilliseconds());
            Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'suspenderVenta' AND estado = 'pendiente'"));
        }
        else
        {
            // El latido fue antes: la sucursal está en línea y no queda nada abierto.
            Assert.Equal("syn.emergencia.sucursal_en_linea", r.Error?.Codigo);
            Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_emergencia"));
        }

        // Y después del latido ya confirmado, abrir siempre ve la sucursal en línea o la emergencia ya abierta.
        var otra = await AbrirAsync(e, EscenarioDeSesion.SucursalId);
        Assert.Contains(otra.Error?.Codigo, new[] { "syn.emergencia.activa", "syn.emergencia.sucursal_en_linea" });
    }
}

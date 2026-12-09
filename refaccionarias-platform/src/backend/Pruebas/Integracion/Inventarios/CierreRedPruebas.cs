using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;
using static Plataforma.Pruebas.Integracion.Inventarios.EscenarioExistenciaRed;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-461, AC-INV-12 (SPEC-INV-003 §5.1, §5.2, §6.6-6.7, §8; BR-INV-001, BR-CORE-004, DEC-122 punto 3): el origen cierra un traspaso a otra sucursal con la diferencia entre lo enviado y lo recibido.
/// Con diferencia, motivo obligatorio y un ajuste <c>solicitado</c> que no se aplica solo ni mueve inventario; el destino aplica <c>inv.traspaso.cerrado</c>. Los literales son propios. Datos ficticios.
/// </summary>
public sealed class CierreRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/inv/traspasos";
    private const string RutaEntrantes = "/api/v1/inv/traspasos-entrantes";

    private sealed record Marco(EscenarioDeSesion E, string Admin1, string Admin2, string Almacen1, string Almacen2, string Producto);

    private async Task<Marco> PrepararAsync(decimal existencia = 10m, decimal costo = 12.5m)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin1 = await e.AdminAsync();
        var admin2 = await e.UsuarioDeS2Async("admin2", true, [.. EscenarioInventarios.Todos, "inv.saldo.recalcular"]);
        await e.SerieAsync(admin1, "inv.traspaso");
        await e.SerieAsync(admin1, "inv.ajuste");
        var almacen1 = await e.AlmacenAsync(admin1, "BODEGA");
        var almacen2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", admin2, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.Created, almacen2.Estado);
        var producto = await e.ProductoAsync(admin1, await e.UnidadAsync(admin1), "CIE-1");
        Assert.True((await e.EntradaAsync(admin1, producto, almacen1, existencia, costo)).EsCorrecto);
        return new Marco(e, admin1, admin2, almacen1, almacen2.Propiedad("id")!, producto);
    }

    /// <summary>S1 crea, autoriza y envía; el arnés entrega el sobre a S2. Devuelve el id del traspaso y el de la línea del entrante.</summary>
    private static async Task<(string Id, string Linea)> EnviadoYEnS2Async(Marco m, decimal cantidad = 4m)
    {
        var alta = await m.E.PublicarAsync(Ruta, m.Admin1, new
        {
            almacenOrigenId = m.Almacen1,
            sucursalDestinoId = S2,
            motivo = "Reponer mostrador de la otra sucursal",
            lineas = new[] { new { conceptoId = m.Producto, cantidad } },
        });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        var id = alta.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{id}/enviar", m.Admin1, new { version = 2 })).Estado);
        var evento = (await EventosAsync(m.E, "inv.traspaso.enviado")).Last();
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync<AplicarTraspasoEntrante>(m.E, Sobre(evento, null, S1, EventosDeInventarios.TraspasoEnviado), S2)).Tipo);
        var entrante = await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2);
        Assert.Equal(HttpStatusCode.OK, entrante.Estado);
        return (id, entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!);
    }

    private static Task<RespuestaHttp> RecibirAsync(Marco m, string id, string linea, decimal recibida, decimal danada = 0m, int version = 1, bool conAlmacen = true) =>
        m.E.DesdeLaSegundaAsync(
            HttpMethod.Post, $"{RutaEntrantes}/{id}/recibir", m.Admin2,
            new { almacenId = conAlmacen ? m.Almacen2 : null, lineas = new[] { new { lineaId = linea, cantidadRecibida = recibida, cantidadDanada = danada } }, version });

    private static async Task<List<string>> EventosAsync(EscenarioDeSesion e, string tipo)
    {
        var textos = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}' ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            textos.Add(lector.GetString(0));
        }

        return textos;
    }

    private static async Task<ResultadoDeAplicacion> AplicarAsync<T>(EscenarioDeSesion e, SobreDeEvento sobre, Guid receptora)
        where T : notnull =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await Aplicar(s.GetRequiredService<T>(), receptora, sobre, ct)), CancellationToken.None))).Valor;

    private static Task<ResultadoDeAplicacion> Aplicar(object aplicador, Guid receptora, SobreDeEvento sobre, CancellationToken ct) => aplicador switch
    {
        AplicarTraspasoEntrante a => a.AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
        ReflejarRecepcion a => a.AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
        AplicarTraspasoCerrado a => a.AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct),
        _ => throw new InvalidOperationException("Aplicador desconocido."),
    };

    /// <summary>S1 refleja todos los eventos de recepción que S2 publicó hasta ahora.</summary>
    private static async Task ReflejarTodosAsync(Marco m)
    {
        foreach (var evento in await EventosAsync(m.E, "inv.traspaso.recibido"))
        {
            Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync<ReflejarRecepcion>(m.E, Sobre(evento, null, S2, EventosDeInventarios.TraspasoRecibido), S1)).Tipo);
        }
    }

    private static Task<ResultadoDeAplicacion> AplicarCierreAsync(Marco m, string cuerpo, Guid emisor, Guid receptora, Guid? empresa = null, int version = 1) =>
        AplicarAsync<AplicarTraspasoCerrado>(m.E, Sobre(cuerpo, empresa, emisor, EventosDeInventarios.TraspasoCerrado, version), receptora);

    private static Task<RespuestaHttp> CerrarAsync(Marco m, string id, int version, string? motivo = null, string? token = null) =>
        m.E.PublicarAsync($"{Ruta}/{id}/cerrar", token ?? m.Admin1, new { motivo, version });

    private static async Task<JsonElement> DeS1Async(Marco m, string id) => (await m.E.ObtenerAsync($"{Ruta}/{id}", m.Admin1)).Cuerpo.Clone();

    private static Task<string> HuellaDeMovimientosAsync(Marco m) =>
        m.E.ConsultarEscalarAsync<string>("SELECT COALESCE(MD5(GROUP_CONCAT(CONCAT(BIN_TO_UUID(id), '|', BIN_TO_UUID(sucursal_id), '|', tipo, '|', cantidad, '|', costo_unitario, '|', BIN_TO_UUID(almacen_id)) ORDER BY id SEPARATOR ';')), 'vacio') FROM inv_movimiento");

    private static Task<string> HuellaDeSaldosAsync(Marco m) =>
        m.E.ConsultarEscalarAsync<string>("SELECT COALESCE(MD5(GROUP_CONCAT(CONCAT(BIN_TO_UUID(id), '|', existencia, '|', reservado, '|', en_transito) ORDER BY id SEPARATOR ';')), 'vacio') FROM inv_saldo");

    private static Task<long> AjustesAsync(Marco m) => m.E.ContarAsync("inv_ajuste", "traspaso_id IS NOT NULL");

    /// <summary>Envía 4, S2 recibe lo indicado, S1 lo refleja. Devuelve el id, la línea del entrante y la versión del traspaso de S1.</summary>
    private static async Task<(string Id, string Linea, int Version)> ConRecepcionAsync(Marco m, decimal recibida, decimal danada = 0m)
    {
        var (id, linea) = await EnviadoYEnS2Async(m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, recibida, danada)).Estado);
        await ReflejarTodosAsync(m);
        return (id, linea, (await DeS1Async(m, id)).GetProperty("version").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_40_41_42_cerrar_con_diferencia_pide_motivo_deja_un_ajuste_solicitado_y_no_toca_movimientos_ni_saldos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, version) = await ConRecepcionAsync(m, 3m);
        var movimientos = await HuellaDeMovimientosAsync(m);
        var saldos = await HuellaDeSaldosAsync(m);

        // Sin motivo: 422, sin ajuste ni evento ni cambio de estado.
        var sinMotivo = await CerrarAsync(m, id, version);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinMotivo.Estado);
        Assert.Equal("inv.traspaso.motivo_requerido", sinMotivo.Codigo);
        Assert.Equal(0, await AjustesAsync(m));
        Assert.Empty(await EventosAsync(e, "inv.traspaso.cerrado"));
        Assert.Equal("recibidoParcial", (await DeS1Async(m, id)).GetProperty("estado").GetString());

        var cierre = await CerrarAsync(m, id, version, "Una pieza no llegó a la otra sucursal");
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal("cerrado", cierre.Propiedad("estado"));
        var ajusteId = cierre.Propiedad("ajusteId")!;

        // Un ajuste solicitado de una pieza (enviado 4, recibido 3), con folio, que no se aplicó.
        Assert.Equal(1, await AjustesAsync(m));
        Assert.Equal("solicitado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM inv_ajuste WHERE id = UUID_TO_BIN('{ajusteId}')"));
        Assert.Equal("merma", await e.ConsultarEscalarAsync<string>($"SELECT clase FROM inv_ajuste WHERE id = UUID_TO_BIN('{ajusteId}')"));
        Assert.Equal("AJ-00001", await e.ConsultarEscalarAsync<string>($"SELECT folio FROM inv_ajuste WHERE id = UUID_TO_BIN('{ajusteId}')"));
        Assert.Equal(1m, await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(cantidad) FROM inv_ajuste_linea WHERE ajuste_id = UUID_TO_BIN('{ajusteId}') AND sentido = -1"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_traspaso' AND accion = 'cerrar'"));
        Assert.Single(await EventosAsync(e, "inv.ajuste.solicitado"));

        // El evento literal: lo que S2 necesita para cerrar su copia.
        var evento = JsonDocument.Parse(Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado"))).RootElement;
        Assert.Equal(id, evento.GetProperty("traspasoId").GetString());
        Assert.Equal(S2.ToString(), evento.GetProperty("sucursalDestinoId").GetString());
        Assert.Equal("cerrado", evento.GetProperty("estado").GetString());
        Assert.Equal(ajusteId, evento.GetProperty("ajusteId").GetString());
        var linea = Assert.Single(evento.GetProperty("lineas").EnumerateArray());
        Assert.Equal(m.Producto, linea.GetProperty("conceptoId").GetString());
        Assert.Equal(4m, linea.GetProperty("cantidadEnviada").GetDecimal());
        Assert.Equal(3m, linea.GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(0m, linea.GetProperty("cantidadDanada").GetDecimal());
        Assert.Equal(1m, linea.GetProperty("diferencia").GetDecimal());

        // BR-INV-001 y BR-CORE-004: ningún movimiento ni saldo cambió, ni al cerrar ni al autorizar el ajuste después.
        Assert.Equal(movimientos, await HuellaDeMovimientosAsync(m));
        Assert.Equal(saldos, await HuellaDeSaldosAsync(m));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo IN ('compensacion_entrada', 'compensacion_salida', 'salida_merma', 'salida_ajuste', 'entrada_ajuste')"));
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/ajustes/{ajusteId}/autorizar", jefe, new { version = 1 })).Estado);
        Assert.Equal(movimientos, await HuellaDeMovimientosAsync(m));
        Assert.Equal(saldos, await HuellaDeSaldosAsync(m));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_43_la_diferencia_es_lo_enviado_menos_lo_recibido_con_el_dano_incluido()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, version) = await ConRecepcionAsync(m, 2m, 1m);
        var cierre = await CerrarAsync(m, id, version, "Una llegó golpeada y otra no llegó");
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        var linea = cierre.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(2m, linea.GetProperty("diferencia").GetDecimal());
        Assert.Equal(2m, await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(cantidad) FROM inv_ajuste_linea WHERE ajuste_id = UUID_TO_BIN('{cierre.Propiedad("ajusteId")}')"));
        var evento = JsonDocument.Parse(Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado"))).RootElement.GetProperty("lineas")[0];
        Assert.Equal(2m, evento.GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(1m, evento.GetProperty("cantidadDanada").GetDecimal());
        Assert.Equal(2m, evento.GetProperty("diferencia").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_44_cerrar_sin_diferencia_no_pide_motivo_ni_crea_ajuste()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, version) = await ConRecepcionAsync(m, 4m);
        var cierre = await CerrarAsync(m, id, version);
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal("cerrado", cierre.Propiedad("estado"));
        Assert.Equal(JsonValueKind.Null, cierre.Cuerpo.GetProperty("ajusteId").ValueKind);
        Assert.Equal(0, await AjustesAsync(m));
        Assert.Empty(await EventosAsync(e, "inv.ajuste.solicitado"));
        var evento = JsonDocument.Parse(Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado"))).RootElement;
        Assert.Equal(JsonValueKind.Null, evento.GetProperty("ajusteId").ValueKind);
        Assert.Equal(0m, evento.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_45_cerrar_dos_veces_es_409_y_no_duplica_el_ajuste_ni_el_evento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, version) = await ConRecepcionAsync(m, 3m);
        var clave = Guid.NewGuid().ToString();
        var cuerpo = new { motivo = "Una pieza no llegó", version };
        var primera = await e.EnviarAsync(HttpMethod.Post, $"{Ruta}/{id}/cerrar", m.Admin1, cuerpo, EscenarioDeSesion.LaDeDesarrollo, [("Idempotency-Key", clave)]);
        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        // La misma clave y cuerpo: la misma respuesta, sin otro ajuste.
        var repetida = await e.EnviarAsync(HttpMethod.Post, $"{Ruta}/{id}/cerrar", m.Admin1, cuerpo, EscenarioDeSesion.LaDeDesarrollo, [("Idempotency-Key", clave)]);
        Assert.Equal(HttpStatusCode.OK, repetida.Estado);
        Assert.Equal(primera.Propiedad("ajusteId"), repetida.Propiedad("ajusteId"));
        // Otra clave: el documento ya está cerrado (con la versión nueva y con la vieja).
        var nueva = primera.Cuerpo.GetProperty("version").GetInt32();
        Assert.Equal("inv.traspaso.transicion_invalida", (await CerrarAsync(m, id, nueva, "Otra vez")).Codigo);
        var vieja = await CerrarAsync(m, id, version, "Otra vez");
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal(HttpStatusCode.Conflict, (await CerrarAsync(m, id, nueva, "Otra vez")).Estado);
        Assert.Equal(1, await AjustesAsync(m));
        Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado"));
        Assert.Single(await EventosAsync(e, "inv.ajuste.solicitado"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_46_un_enviado_sin_recibir_se_cierra_como_diferencia_total_y_los_demas_estados_dan_409()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await EnviadoYEnS2Async(m);
        var version = (await DeS1Async(m, id)).GetProperty("version").GetInt32();
        Assert.Equal("inv.traspaso.motivo_requerido", (await CerrarAsync(m, id, version)).Codigo);
        var cierre = await CerrarAsync(m, id, version, "La mercancía no llegó");
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal(4m, cierre.Cuerpo.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());
        Assert.Equal(4m, await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(cantidad) FROM inv_ajuste_linea WHERE ajuste_id = UUID_TO_BIN('{cierre.Propiedad("ajusteId")}')"));
        // Lo enviado y recibido de S1 no cambió: 10 - 4.
        Assert.Equal(6m, await e.ExistenciaAsync(m.Producto, m.Almacen1));

        // Solicitado, autorizado y rechazado no se cierran.
        string Cuerpo() => m.Producto;
        var sol = (await m.E.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, sucursalDestinoId = S2, lineas = new[] { new { conceptoId = Cuerpo(), cantidad = 1m } } })).Propiedad("id")!;
        Assert.Equal("inv.traspaso.transicion_invalida", (await CerrarAsync(m, sol, 1, "x")).Codigo);
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{sol}/autorizar", m.Admin1, new { version = 1 })).Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", (await CerrarAsync(m, sol, 2, "x")).Codigo);
        var rech = (await m.E.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, sucursalDestinoId = S2, lineas = new[] { new { conceptoId = Cuerpo(), cantidad = 1m } } })).Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"{Ruta}/{rech}/rechazar", m.Admin1, new { motivo = "No hay quien lo lleve", version = 1 })).Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", (await CerrarAsync(m, rech, 2, "x")).Codigo);
        Assert.Equal(1, await AjustesAsync(m));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_47_permisos_aislamiento_y_cierre_entre_almacenes_con_recibir()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, version) = await ConRecepcionAsync(m, 3m);
        // Solo recibir (almacenista): no cierra un traspaso a otra sucursal. Sin ninguno de los dos: 403 siempre.
        var almacenista = await e.UsuarioAsync("almacenista", [PermisosDeInventarios.TraspasoRecibir, PermisosDeInventarios.ExistenciaConsultar]);
        Assert.Equal(HttpStatusCode.Forbidden, (await CerrarAsync(m, id, version, "Falta una", almacenista)).Estado);
        var nadie = await e.UsuarioAsync("nadie", [PermisosDeInventarios.ExistenciaConsultar]);
        Assert.Equal(HttpStatusCode.Forbidden, (await CerrarAsync(m, id, version, "Falta una", nadie)).Estado);
        // S2 no puede cerrar el traspaso de S1: para ella no existe.
        var deS2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, $"{Ruta}/{id}/cerrar", m.Admin2, new { motivo = "Falta una", version });
        Assert.Equal(HttpStatusCode.NotFound, deS2.Estado);
        Assert.Equal(0, await AjustesAsync(m));
        Assert.Empty(await EventosAsync(e, "inv.traspaso.cerrado"));
        // Un supervisor (solo autorizar) sí cierra.
        var supervisor = await e.UsuarioAsync("supervisor", [PermisosDeInventarios.TraspasoAutorizar, PermisosDeInventarios.ExistenciaConsultar]);
        Assert.Equal(HttpStatusCode.OK, (await CerrarAsync(m, id, version, "Falta una", supervisor)).Estado);

        // Entre almacenes el cierre sigue pidiendo recibir: un usuario que solo autoriza recibe 403.
        var almacen3 = await e.AlmacenAsync(m.Admin1, "SEGUNDO");
        var local = (await e.PublicarAsync(Ruta, m.Admin1, new { almacenOrigenId = m.Almacen1, almacenDestinoId = almacen3, lineas = new[] { new { conceptoId = m.Producto, cantidad = 1m } } })).Propiedad("id")!;
        Assert.Equal(HttpStatusCode.Forbidden, (await CerrarAsync(m, local, 1, "x", supervisor)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_48_el_destino_aplica_el_cierre_sin_tocar_saldos_ni_movimientos_y_valida_el_sobre()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea, version) = await ConRecepcionAsync(m, 3m);
        var cierre = await CerrarAsync(m, id, version, "Una pieza no llegó");
        var ajusteId = cierre.Propiedad("ajusteId")!;
        var evento = Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado"));
        var movimientos = await HuellaDeMovimientosAsync(m);
        var saldos = await HuellaDeSaldosAsync(m);

        var antes = (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo.Clone();
        Assert.Equal("recibidoParcial", antes.GetProperty("estado").GetString());
        Assert.Equal(1m, antes.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());

        // Sobres inválidos: no escriben nada.
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarCierreAsync(m, evento, S1, S2, EscenarioDeSesion.OtraEmpresaId)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarCierreAsync(m, evento, S1, S2, version: 2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarCierreAsync(m, "{ no es json", S1, S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarCierreAsync(m, evento, Guid.NewGuid(), S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarCierreAsync(m, evento, S1, Guid.NewGuid())).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarCierreAsync(m, evento.Replace("\"cerrado\"", "\"recibido\"", StringComparison.Ordinal), S1, S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarCierreAsync(m, System.Text.RegularExpressions.Regex.Replace(evento, "\"cantidadEnviada\": ?4(\\.0+)?", "\"cantidadEnviada\": 9"), S1, S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Falta, (await AplicarCierreAsync(m, evento.Replace(id, Guid.NewGuid().ToString(), StringComparison.Ordinal), S1, S2)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarCierreAsync(m, evento, S2, S2)).Tipo);
        var sin = (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo;
        Assert.Equal("recibidoParcial", sin.GetProperty("estado").GetString());
        Assert.Equal(antes.GetProperty("version").GetInt32(), sin.GetProperty("version").GetInt32());

        // El válido cierra la copia, guarda el ajuste del origen y deja el tránsito en cero; repetirlo no cambia nada.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarCierreAsync(m, evento, S1, S2)).Tipo);
        var cerrado = (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo.Clone();
        Assert.Equal("cerrado", cerrado.GetProperty("estado").GetString());
        Assert.Equal(0m, cerrado.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(3m, cerrado.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(ajusteId, await e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(ajuste_origen_id)) FROM inv_traspaso_entrante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("inv_traspaso_entrante", "estado = 'cerrado' AND cerrado_en IS NOT NULL"));
        var version2 = cerrado.GetProperty("version").GetInt32();
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarCierreAsync(m, evento, S1, S2)).Tipo);
        Assert.Equal(version2, (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(movimientos, await HuellaDeMovimientosAsync(m));
        Assert.Equal(saldos, await HuellaDeSaldosAsync(m));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(en_transito), 0) FROM inv_saldo"));

        // Tras el cierre S2 ya no recibe.
        var tarde = await RecibirAsync(m, id, linea, 1m, version: version2);
        Assert.Equal(HttpStatusCode.Conflict, tarde.Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", tarde.Codigo);
        Assert.Equal(3m, await e.ExistenciaAsync(m.Producto, m.Almacen2));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_48_cerrar_un_enviado_que_el_destino_no_recibio_deja_su_copia_cerrada_con_transito_cero()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await EnviadoYEnS2Async(m);
        var version = (await DeS1Async(m, id)).GetProperty("version").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await CerrarAsync(m, id, version, "No llegó")).Estado);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarCierreAsync(m, Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado")), S1, S2)).Tipo);
        var entrante = (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo;
        Assert.Equal("cerrado", entrante.GetProperty("estado").GetString());
        Assert.Equal(0m, entrante.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(0m, await e.ExistenciaAsync(m.Producto, m.Almacen2));
    }

    /// <summary>Envía 4; S2 recibe 1 (S1 lo refleja) y luego 2 más que S1 aún no sabe. S1 cierra con lo que tiene: ajuste de 3, aunque el destino ya tiene 3 y lo perdido real es 1.</summary>
    private static async Task<(string Id, string Cierre, string Tardio, string Ajuste)> CierreConRecepcionEnCaminoAsync(Marco m)
    {
        var (id, linea) = await EnviadoYEnS2Async(m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, 1m)).Estado);
        await ReflejarTodosAsync(m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, 2m, version: 2)).Estado);
        var tardio = (await EventosAsync(m.E, "inv.traspaso.recibido")).Last();
        var version = (await DeS1Async(m, id)).GetProperty("version").GetInt32();
        var cierre = await CerrarAsync(m, id, version, "Faltan tres");
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);
        Assert.Equal(3m, cierre.Cuerpo.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());
        return (id, Assert.Single(await EventosAsync(m.E, "inv.traspaso.cerrado")), tardio, cierre.Propiedad("ajusteId")!);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_49_si_el_destino_recibio_mas_de_lo_que_el_origen_cerro_el_destino_cierra_con_bitacora_y_el_ajuste_no_se_autoriza()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, cierre, tardio, ajuste) = await CierreConRecepcionEnCaminoAsync(m);

        // El destino ya tiene 3 y el cierre da por recibida 1: no es Error (atascaría la cola); su copia se cierra, conserva sus 3 y la discrepancia queda en bitácora.
        var movimientos = await HuellaDeMovimientosAsync(m);
        var saldos = await HuellaDeSaldosAsync(m);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarCierreAsync(m, cierre, S1, S2)).Tipo);
        var copia = (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo;
        Assert.Equal("cerrado", copia.GetProperty("estado").GetString());
        Assert.Equal(3m, copia.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(0m, copia.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_traspaso' AND accion = 'cierre_con_discrepancia_de_recepcion'"));
        Assert.Equal(movimientos, await HuellaDeMovimientosAsync(m));
        Assert.Equal(saldos, await HuellaDeSaldosAsync(m));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(en_transito), 0) FROM inv_saldo"));

        // La recepción llega tarde al origen: no reabre ni cambia el cierre, pero queda rastro y el ajuste no se autoriza.
        var cerrado = await DeS1Async(m, id);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync<ReflejarRecepcion>(m.E, Sobre(tardio, null, S2, EventosDeInventarios.TraspasoRecibido), S1)).Tipo);
        var despues = await DeS1Async(m, id);
        Assert.Equal("cerrado", despues.GetProperty("estado").GetString());
        Assert.Equal(ajuste, despues.GetProperty("ajusteId").GetString());
        Assert.Equal(3m, despues.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(cerrado.GetProperty("version").GetInt32() + 1, despues.GetProperty("version").GetInt32());
        Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_traspaso' AND accion = 'recepcion_posterior_al_cierre'"));
        // Repetido: sin cambios ni más rastro.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync<ReflejarRecepcion>(m.E, Sobre(tardio, null, S2, EventosDeInventarios.TraspasoRecibido), S1)).Tipo);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_traspaso' AND accion = 'recepcion_posterior_al_cierre'"));

        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        var autoriza = await e.PublicarAsync($"/api/v1/inv/ajustes/{ajuste}/autorizar", jefe, new { version = 1 });
        Assert.Equal("inv.ajuste.recepcion_posterior_sin_conciliar", autoriza.Codigo);
        Assert.Equal("solicitado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM inv_ajuste WHERE id = UUID_TO_BIN('{ajuste}')"));
        // Se puede rechazar para conciliarlo.
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/ajustes/{ajuste}/rechazar", jefe, new { motivo = "El destino sí recibió", version = 1 })).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_51_el_destino_recibio_todo_antes_del_cierre_lo_cierra_sin_Error_la_cola_sigue_y_el_ajuste_solo_se_rechaza()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await EnviadoYEnS2Async(m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, 4m)).Estado);
        var tardio = Assert.Single(await EventosAsync(e, "inv.traspaso.recibido"));
        // El origen no se ha enterado: cierra con diferencia 4.
        var version = (await DeS1Async(m, id)).GetProperty("version").GetInt32();
        var cierre = await CerrarAsync(m, id, version, "No sabemos si llegó");
        Assert.Equal(4m, cierre.Cuerpo.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarCierreAsync(m, Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado")), S1, S2)).Tipo);
        var copia = (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo;
        Assert.Equal("cerrado", copia.GetProperty("estado").GetString());
        Assert.Equal(4m, copia.GetProperty("lineas")[0].GetProperty("cantidadRecibida").GetDecimal());
        Assert.Equal(0m, copia.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(4m, await e.ExistenciaAsync(m.Producto, m.Almacen2));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_traspaso' AND accion = 'cierre_con_discrepancia_de_recepcion'"));

        // La cola no se atasca: el siguiente envío del origen se aplica.
        _ = await EnviadoYEnS2Async(m, 1m);

        // La recepción llega al origen: el ajuste de 4 ya no se puede autorizar, solo rechazar.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync<ReflejarRecepcion>(m.E, Sobre(tardio, null, S2, EventosDeInventarios.TraspasoRecibido), S1)).Tipo);
        var ajuste = cierre.Propiedad("ajusteId")!;
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        Assert.Equal("inv.ajuste.recepcion_posterior_sin_conciliar", (await e.PublicarAsync($"/api/v1/inv/ajustes/{ajuste}/autorizar", jefe, new { version = 1 })).Codigo);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/ajustes/{ajuste}/rechazar", jefe, new { motivo = "El destino sí recibió", version = 1 })).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_52_lo_danado_en_el_destino_no_bloquea_el_cierre_ni_el_ajuste_de_lo_que_el_origen_tenia_como_faltante()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, linea) = await EnviadoYEnS2Async(m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, 3m)).Estado);
        await ReflejarTodosAsync(m);
        // El destino marca como dañada la cuarta, pero el origen aún no lo sabe y cierra con diferencia 1.
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id, linea, 0m, 1m, version: 2)).Estado);
        var tardio = (await EventosAsync(e, "inv.traspaso.recibido")).Last();
        var version = (await DeS1Async(m, id)).GetProperty("version").GetInt32();
        var cierre = await CerrarAsync(m, id, version, "Falta una");
        Assert.Equal(1m, cierre.Cuerpo.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarCierreAsync(m, Assert.Single(await EventosAsync(e, "inv.traspaso.cerrado")), S1, S2)).Tipo);
        var copia = (await m.E.DesdeLaSegundaAsync(HttpMethod.Get, $"{RutaEntrantes}/{id}", m.Admin2)).Cuerpo;
        Assert.Equal("cerrado", copia.GetProperty("estado").GetString());
        Assert.Equal(1m, copia.GetProperty("lineas")[0].GetProperty("cantidadDanada").GetDecimal());

        // El reflejo tardío del daño no hace el ajuste de 1 mayor que lo perdido (4 - 3): se autoriza.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync<ReflejarRecepcion>(m.E, Sobre(tardio, null, S2, EventosDeInventarios.TraspasoRecibido), S1)).Tipo);
        var jefe = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/ajustes/{cierre.Propiedad("ajusteId")}/autorizar", jefe, new { version = 1 })).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_13_la_red_conserva_lo_enviado_con_dano_recibido_2_danado_1_perdido_1()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, version) = await ConRecepcionAsync(m, 2m, 1m);
        Assert.Equal(HttpStatusCode.OK, (await CerrarAsync(m, id, version, "Una dañada y una perdida")).Estado);
        var linea = (await DeS1Async(m, id)).GetProperty("lineas")[0];
        var (enviado, recibido, danado) = (linea.GetProperty("cantidadEnviada").GetDecimal(), linea.GetProperty("cantidadRecibida").GetDecimal(), linea.GetProperty("cantidadDanada").GetDecimal());
        var perdido = enviado - recibido - danado;
        Assert.Equal((4m, 2m, 1m, 1m), (enviado, recibido, danado, perdido));
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen1) + await e.ExistenciaAsync(m.Producto, m.Almacen2) + danado + perdido);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_13_la_red_conserva_lo_enviado_aunque_la_recepcion_llegue_despues_del_cierre()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _, tardio, _) = await CierreConRecepcionEnCaminoAsync(m);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync<ReflejarRecepcion>(m.E, Sobre(tardio, null, S2, EventosDeInventarios.TraspasoRecibido), S1)).Tipo);
        var linea = (await DeS1Async(m, id)).GetProperty("lineas")[0];
        var enviado = linea.GetProperty("cantidadEnviada").GetDecimal();
        var recibido = linea.GetProperty("cantidadRecibida").GetDecimal();
        var danado = linea.GetProperty("cantidadDanada").GetDecimal();
        var perdidoReal = enviado - recibido - danado;
        // Enviado 4 = recibido 3 + dañado 0 + perdido real 1; con eso las existencias suman lo que había (10 = 6 + 3 + 1).
        Assert.Equal((4m, 3m, 0m, 1m), (enviado, recibido, danado, perdidoReal));
        Assert.Equal(10m, await e.ExistenciaAsync(m.Producto, m.Almacen1) + await e.ExistenciaAsync(m.Producto, m.Almacen2) + danado + perdidoReal);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_50_dos_cierres_a_la_vez_y_un_cierre_contra_el_reflejo_dejan_un_solo_ajuste_y_un_solo_evento()
    {
        var m = await PrepararAsync(existencia: 50m);
        using var e = m.E;
        for (var ronda = 1; ronda <= 3; ronda++)
        {
            var (id, _, version) = await ConRecepcionAsync(m, 3m);
            using var barrera = new Barrier(2);
            Task<RespuestaHttp> Cerrar() => Task.Run(() =>
            {
                barrera.SignalAndWait();
                return CerrarAsync(m, id, version, "Una pieza no llegó");
            });
            var r = await Task.WhenAll(Cerrar(), Cerrar());
            Assert.Single(r, x => x.Estado == HttpStatusCode.OK);
            var perdedora = Assert.Single(r, x => x.Estado != HttpStatusCode.OK);
            Assert.Contains(perdedora.Codigo, new[] { "core.version_obsoleta", "inv.traspaso.transicion_invalida" });
            Assert.Equal(ronda, await AjustesAsync(m));
            Assert.Equal(ronda, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.traspaso.cerrado'"));
        }

        // Cierre contra el reflejo de una recepción más: ambos terminan, un solo ajuste, y el ajuste coincide con lo que dice el evento.
        var (id2, linea2, version2) = await ConRecepcionAsync(m, 1m);
        Assert.Equal(HttpStatusCode.OK, (await RecibirAsync(m, id2, linea2, 2m, version: 2)).Estado);
        var tardio = (await EventosAsync(e, "inv.traspaso.recibido")).Last();
        using var barrera2 = new Barrier(2);
        var cierre = Task.Run(() =>
        {
            barrera2.SignalAndWait();
            return CerrarAsync(m, id2, version2, "Falta lo que no llegó");
        });
        var reflejo = Task.Run(() =>
        {
            barrera2.SignalAndWait();
            return AplicarAsync<ReflejarRecepcion>(m.E, Sobre(tardio, null, S2, EventosDeInventarios.TraspasoRecibido), S1);
        });
        var resultado = await cierre;
        Assert.Equal(TipoDeAplicacion.Aplicado, (await reflejo).Tipo);
        if (resultado.Estado != HttpStatusCode.OK)
        {
            // El reflejo ganó y subió la versión: el cierre pierde sin escribir nada y se repite con la versión vigente.
            Assert.Equal("core.version_obsoleta", resultado.Codigo);
            Assert.Equal(3, await AjustesAsync(m));
            resultado = await CerrarAsync(m, id2, (await DeS1Async(m, id2)).GetProperty("version").GetInt32(), "Falta lo que no llegó");
        }

        Assert.Equal(HttpStatusCode.OK, resultado.Estado);
        var evento = JsonDocument.Parse((await EventosAsync(e, "inv.traspaso.cerrado")).Last()).RootElement.GetProperty("lineas")[0];
        Assert.Equal(evento.GetProperty("diferencia").GetDecimal(), await e.ConsultarEscalarAsync<decimal>($"SELECT SUM(cantidad) FROM inv_ajuste_linea WHERE ajuste_id = UUID_TO_BIN('{resultado.Propiedad("ajusteId")}')"));
        Assert.Equal(4, await AjustesAsync(m));
    }
}

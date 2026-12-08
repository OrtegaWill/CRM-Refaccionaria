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
/// IT-455, AC-INV-12 (SPEC-INV-003 §5.1, §5.2, §6.1-6.2, §7 RP-INV-02, §8, §9; BR-CORE-001 y 002, BR-INV-004): solicitudes entre sucursales. S2 (destino) pide a S1 (origen); S1 ve la copia
/// recibida y la rechaza; S2 la cancela; cada cambio viaja como evento y la otra sucursal lo aplica sobre su propio documento. Los literales (folios, códigos, cargas) son propios de la prueba. Datos ficticios.
/// </summary>
public sealed class SolicitudesRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/inv/solicitudes-red";

    private sealed record Marco(EscenarioDeSesion E, string Admin1, string Admin2, string Almacen2, string Producto);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin1 = await e.AdminAsync();
        var admin2 = await e.UsuarioDeS2Async("admin2", true, EscenarioInventarios.Todos);
        var almacen2 = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", admin2, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.Created, almacen2.Estado);
        var producto = await e.ProductoAsync(admin1, await e.UnidadAsync(admin1), "SOL-1");
        return new Marco(e, admin1, admin2, almacen2.Propiedad("id")!, producto);
    }

    private static object Cuerpo(Marco m, Guid? origen = null, Guid? id = null, decimal cantidad = 4m, string? motivo = "Cliente espera la pieza") => new
    {
        solicitudId = id,
        sucursalOrigenId = origen ?? S1,
        almacenDestinoId = m.Almacen2,
        motivo,
        lineas = new[] { new { conceptoId = m.Producto, cantidad } },
    };

    private static Task<RespuestaHttp> SolicitarAsync(Marco m, object cuerpo, string? clave = null, string? token = null) =>
        m.E.EnviarAsync(HttpMethod.Post, Ruta, token ?? m.Admin2, cuerpo, SegundaSucursal.Terminal, clave is null ? [] : [("Idempotency-Key", clave)]);

    private static Task<RespuestaHttp> ResolverAsync(Marco m, string id, string accion, string token, bool desdeS2, int version, string motivo = "Motivo de prueba", string? clave = null)
    {
        var cabeceras = clave is null ? Array.Empty<(string, string)>() : [("Idempotency-Key", clave)];
        return m.E.EnviarAsync(HttpMethod.Post, $"{Ruta}/{id}/{accion}", token, new { motivo, version }, desdeS2 ? SegundaSucursal.Terminal : EscenarioDeSesion.LaDeDesarrollo, cabeceras);
    }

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

    /// <summary>El sobre que el central entregaría a la otra sucursal.</summary>
    private static SobreDeEvento SobreDe(string cuerpo, string tipo, Guid emisor, Guid? empresa = null, int version = 1) => Sobre(cuerpo, empresa, emisor, tipo, version);

    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre, Guid receptora) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await s.GetRequiredService<AplicarSolicitudRed>().AplicarAsync(EscenarioDeSesion.EmpresaId, receptora, sobre, ct)), CancellationToken.None))).Valor;

    private static async Task<(string Id, string Evento)> CrearYEntregarAsync(Marco m, string? clave = null)
    {
        var r = await SolicitarAsync(m, Cuerpo(m), clave);
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var evento = (await EventosAsync(m.E, "inv.solicitud_red.registrada")).Last();
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(m.E, SobreDe(evento, EventosDeInventarios.SolicitudRedRegistrada, S2), S1)).Tipo);
        return (r.Propiedad("id")!, evento);
    }

    private static async Task<int> VersionDeRecibidaAsync(Marco m) =>
        (await m.E.ObtenerAsync(Ruta + "?direccion=recibidas", m.Admin1)).Cuerpo.GetProperty("datos")[0].GetProperty("version").GetInt32();

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_1_y_12_2_S2_solicita_con_folio_y_evento_literal_sin_mover_existencias_y_S1_la_recibe_una_sola_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        var r = await SolicitarAsync(m, Cuerpo(m));

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var id = r.Propiedad("id")!;
        Assert.Equal("S2M-000001", r.Propiedad("folio"));
        Assert.Equal("solicitada", r.Propiedad("estado"));
        Assert.Equal("enviadas", r.Propiedad("direccion"));
        Assert.Equal(S1.ToString(), r.Propiedad("sucursalOrigenId"));
        Assert.Equal(S2.ToString(), r.Propiedad("sucursalDestinoId"));
        var evento = Assert.Single(await EventosAsync(e, "inv.solicitud_red.registrada"));
        using var cuerpo = JsonDocument.Parse(evento);
        var c = cuerpo.RootElement;
        Assert.Equal(id, c.GetProperty("solicitudId").GetString());
        Assert.Equal("S2M-000001", c.GetProperty("folio").GetString());
        Assert.Equal(S1.ToString(), c.GetProperty("sucursalOrigenId").GetString());
        Assert.Equal(S2.ToString(), c.GetProperty("sucursalDestinoId").GetString());
        Assert.Equal(m.Almacen2, c.GetProperty("almacenDestinoId").GetString());
        Assert.Equal("solicitada", c.GetProperty("estado").GetString());
        Assert.Equal("Cliente espera la pieza", c.GetProperty("motivo").GetString());
        var linea = Assert.Single(c.GetProperty("lineas").EnumerateArray());
        Assert.Equal(m.Producto, linea.GetProperty("conceptoId").GetString());
        Assert.Equal(4m, linea.GetProperty("cantidad").GetDecimal());
        Assert.NotEqual(Guid.Empty, c.GetProperty("actorId").GetGuid());
        Assert.DoesNotContain("costo", evento, StringComparison.OrdinalIgnoreCase);
        // BR-INV-004: una solicitud no mueve existencias ni reserva.
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_solicitud_red' AND accion = 'solicitar'"));

        var enviadas = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta + "?direccion=enviadas", m.Admin2);
        Assert.Equal(id, Assert.Single(enviadas.Cuerpo.GetProperty("datos").EnumerateArray()).GetProperty("id").GetString());
        Assert.Empty((await e.ObtenerAsync(Ruta + "?direccion=enviadas", m.Admin1)).Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Empty((await e.ObtenerAsync(Ruta + "?direccion=recibidas", m.Admin1)).Cuerpo.GetProperty("datos").EnumerateArray());

        // El arnés entrega el sobre a S1, dos veces: una sola copia.
        var sobre = SobreDe(evento, EventosDeInventarios.SolicitudRedRegistrada, S2);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobre, S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, sobre, S1)).Tipo);
        Assert.Equal(1, await e.ContarAsync("inv_solicitud_red_recibida"));
        Assert.Equal(1, await e.ContarAsync("inv_solicitud_red_recibida_linea"));
        var recibidas = await e.ObtenerAsync(Ruta + "?direccion=recibidas", m.Admin1);
        var copia = Assert.Single(recibidas.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(id, copia.GetProperty("id").GetString());
        Assert.Equal("S2M-000001", copia.GetProperty("folio").GetString());
        Assert.Equal("recibidas", copia.GetProperty("direccion").GetString());
        Assert.Equal("solicitada", copia.GetProperty("estado").GetString());
        Assert.Equal(S2.ToString(), copia.GetProperty("sucursalDestinoId").GetString());
        Assert.Equal(4m, copia.GetProperty("lineas")[0].GetProperty("cantidad").GetDecimal());
        Assert.Equal("SOL-1", copia.GetProperty("lineas")[0].GetProperty("codigo").GetString());
        // La copia vive en S1 y el original en S2: ninguna sucursal escribió el documento de la otra.
        Assert.Equal(S1.ToString(), await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(sucursal_id)) FROM inv_solicitud_red_recibida"));
        Assert.Equal(S2.ToString(), await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(sucursal_id)) FROM inv_solicitud_red"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_3_una_sucursal_que_no_es_valida_como_origen_da_422_sin_fila_ni_evento_ni_folio()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var suspendida = Guid.Parse("00000000-0000-7000-8000-00000000f0a1");
        var deBaja = Guid.Parse("00000000-0000-7000-8000-00000000f0a2");
        await e.EjecutarAsync(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, estado, creado_en) VALUES (UUID_TO_BIN('{suspendida}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'S4', 'Suspendida', 'suspendida', UTC_TIMESTAMP(3)), "
            + $"(UUID_TO_BIN('{deBaja}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'S5', 'De baja', 'baja', UTC_TIMESTAMP(3))");

        foreach (var origen in new[] { S2, EscenarioDeSesion.SucursalDeOtraEmpresaId, suspendida, deBaja, Guid.NewGuid() })
        {
            var r = await SolicitarAsync(m, Cuerpo(m, origen));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("inv.traspaso.sucursal_no_valida", r.Codigo);
        }

        Assert.Equal(0, await e.ContarAsync("inv_solicitud_red"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.solicitud_red.registrada'"));
        Assert.Equal(0, await e.ContarAsync("core_serie_folio", "tipo_documento = 'inv.solicitud_red'"));
        // Sin origen, sin líneas, cantidad cero o un almacén que no es de la sucursal: datos inválidos o no existe, y tampoco dejan nada.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SolicitarAsync(m, new { almacenDestinoId = m.Almacen2, lineas = new[] { new { conceptoId = m.Producto, cantidad = 1m } } })).Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SolicitarAsync(m, Cuerpo(m, cantidad: 0m))).Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SolicitarAsync(m, new { sucursalOrigenId = S1, almacenDestinoId = m.Almacen2, lineas = Array.Empty<object>() })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await SolicitarAsync(m, new { sucursalOrigenId = S1, almacenDestinoId = Guid.NewGuid(), lineas = new[] { new { conceptoId = m.Producto, cantidad = 1m } } })).Estado);
        Assert.Equal(0, await e.ContarAsync("inv_solicitud_red"));
        Assert.Equal(0, await e.ContarAsync("core_serie_folio", "tipo_documento = 'inv.solicitud_red'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_4_la_empresa_y_la_sucursal_salen_de_la_sesion_aunque_el_cuerpo_traiga_otras()
    {
        var m = await PrepararAsync();
        using var e = m.E;

        var r = await SolicitarAsync(m, new
        {
            empresaId = EscenarioDeSesion.OtraEmpresaId,
            sucursalId = S1,
            sucursalDestinoId = S1,
            sucursalOrigenId = S1,
            almacenDestinoId = m.Almacen2,
            lineas = new[] { new { conceptoId = m.Producto, cantidad = 1m } },
        });

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(S2.ToString(), await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(sucursal_id)) FROM inv_solicitud_red"));
        Assert.Equal(EscenarioDeSesion.EmpresaId.ToString(), await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(empresa_id)) FROM inv_solicitud_red"));
        Assert.Equal(S1.ToString(), await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(sucursal_origen_id)) FROM inv_solicitud_red"));
        using var evento = JsonDocument.Parse(Assert.Single(await EventosAsync(e, "inv.solicitud_red.registrada")));
        Assert.Equal(S2.ToString(), evento.RootElement.GetProperty("sucursalDestinoId").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_5_y_12_6_S1_rechaza_S2_lo_ve_rechazado_y_ni_el_destino_rechaza_ni_el_origen_cancela_ni_se_cancela_lo_resuelto()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await CrearYEntregarAsync(m);
        var version = await VersionDeRecibidaAsync(m);

        // Cada extremo solo toca su propio documento: el origen no tiene original que cancelar, el destino no tiene copia que rechazar.
        Assert.Equal(HttpStatusCode.NotFound, (await ResolverAsync(m, id, "cancelar", m.Admin1, false, 1)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await ResolverAsync(m, id, "rechazar", m.Admin2, true, 1)).Estado);
        // El motivo es obligatorio.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await m.E.EnviarAsync(HttpMethod.Post, $"{Ruta}/{id}/rechazar", m.Admin1, new { version })).Estado);

        var r = await ResolverAsync(m, id, "rechazar", m.Admin1, false, version, "Sin existencia");

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal("rechazada", r.Propiedad("estado"));
        Assert.Equal("Sin existencia", r.Propiedad("rechazoMotivo"));
        var evento = Assert.Single(await EventosAsync(e, "inv.solicitud_red.rechazada"));
        using var cuerpo = JsonDocument.Parse(evento);
        Assert.Equal(id, cuerpo.RootElement.GetProperty("solicitudId").GetString());
        Assert.Equal("rechazada", cuerpo.RootElement.GetProperty("estado").GetString());
        Assert.Equal("Sin existencia", cuerpo.RootElement.GetProperty("motivo").GetString());
        Assert.Equal("S2M-000001", cuerpo.RootElement.GetProperty("folio").GetString());
        Assert.Equal(S1.ToString(), cuerpo.RootElement.GetProperty("sucursalOrigenId").GetString());
        Assert.Equal(4m, cuerpo.RootElement.GetProperty("lineas")[0].GetProperty("cantidad").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_solicitud_red_recibida' AND accion = 'rechazar'"));
        // Antes de que el evento llegue, el original de S2 sigue solicitado: el origen no lo escribe.
        Assert.Equal("solicitada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red"));

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDe(evento, EventosDeInventarios.SolicitudRedRechazada, S1), S2)).Tipo);
        Assert.Equal("rechazada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red"));
        Assert.Equal("Sin existencia", await e.ConsultarEscalarAsync<string>("SELECT rechazo_motivo FROM inv_solicitud_red"));
        var lista = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta + "?direccion=enviadas&estado=rechazada", m.Admin2);
        Assert.Equal("Sin existencia", Assert.Single(lista.Cuerpo.GetProperty("datos").EnumerateArray()).GetProperty("rechazoMotivo").GetString());

        // 12.6: lo resuelto no se vuelve a resolver, ni con la versión vieja ni con la nueva.
        var cancelar = await ResolverAsync(m, id, "cancelar", m.Admin2, true, 1);
        Assert.Equal(HttpStatusCode.Conflict, cancelar.Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", cancelar.Codigo);
        Assert.Equal("inv.traspaso.transicion_invalida", (await ResolverAsync(m, id, "rechazar", m.Admin1, false, version + 1)).Codigo);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.solicitud_red.cancelada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_6_cancelar_y_rechazar_cruzados_conservan_cada_uno_su_estado_y_el_evento_contrario_no_sobrescribe()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await CrearYEntregarAsync(m);
        var version = await VersionDeRecibidaAsync(m);

        var cancelada = await ResolverAsync(m, id, "cancelar", m.Admin2, true, 1, "Ya no lo necesita");
        Assert.Equal(HttpStatusCode.OK, cancelada.Estado);
        Assert.Equal("cancelada", cancelada.Propiedad("estado"));
        Assert.Equal("Ya no lo necesita", cancelada.Propiedad("cancelacionMotivo"));
        var rechazada = await ResolverAsync(m, id, "rechazar", m.Admin1, false, version);
        Assert.Equal(HttpStatusCode.OK, rechazada.Estado);

        var eventoCancelada = Assert.Single(await EventosAsync(e, "inv.solicitud_red.cancelada"));
        var eventoRechazada = Assert.Single(await EventosAsync(e, "inv.solicitud_red.rechazada"));
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDe(eventoCancelada, EventosDeInventarios.SolicitudRedCancelada, S2), S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDe(eventoRechazada, EventosDeInventarios.SolicitudRedRechazada, S1), S2)).Tipo);

        Assert.Equal("cancelada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red"));
        Assert.Equal("rechazada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red_recibida"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_6_la_cancelacion_que_llega_primero_se_aplica_en_el_origen_y_ya_no_se_puede_rechazar()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await CrearYEntregarAsync(m);
        var version = await VersionDeRecibidaAsync(m);
        Assert.Equal(HttpStatusCode.OK, (await ResolverAsync(m, id, "cancelar", m.Admin2, true, 1)).Estado);
        var evento = Assert.Single(await EventosAsync(e, "inv.solicitud_red.cancelada"));

        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDe(evento, EventosDeInventarios.SolicitudRedCancelada, S2), S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDe(evento, EventosDeInventarios.SolicitudRedCancelada, S2), S1)).Tipo);

        Assert.Equal("cancelada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red_recibida"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>("SELECT version FROM inv_solicitud_red_recibida"));
        var rechazo = await ResolverAsync(m, id, "rechazar", m.Admin1, false, version + 1);
        Assert.Equal(HttpStatusCode.Conflict, rechazo.Estado);
        Assert.Equal("inv.traspaso.transicion_invalida", rechazo.Codigo);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.solicitud_red.rechazada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_7_la_misma_clave_repite_la_respuesta_y_el_mismo_solicitudId_con_otra_clave_da_409_sin_folio_ni_evento_nuevos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = Guid.CreateVersion7();

        var primero = await SolicitarAsync(m, Cuerpo(m, id: id), "clave-1");
        var repetido = await SolicitarAsync(m, Cuerpo(m, id: id), "clave-1");

        Assert.Equal(HttpStatusCode.Created, primero.Estado);
        Assert.Equal(id.ToString(), primero.Propiedad("id"));
        Assert.Equal(HttpStatusCode.Created, repetido.Estado);
        Assert.Equal("S2M-000001", repetido.Propiedad("folio"));
        Assert.Equal(id.ToString(), repetido.Propiedad("id"));
        var otraClave = await SolicitarAsync(m, Cuerpo(m, id: id), "clave-2");
        Assert.Equal(HttpStatusCode.Conflict, otraClave.Estado);
        Assert.Equal("inv.traspaso.ya_registrado", otraClave.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_solicitud_red"));
        Assert.Equal(1, await e.ContarAsync("inv_solicitud_red_linea"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.solicitud_red.registrada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'inv_solicitud_red'"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'inv.solicitud_red'"));
        // Cancelar con la misma clave repite la respuesta y no publica otro evento.
        var cancelar = await ResolverAsync(m, id.ToString(), "cancelar", m.Admin2, true, 1, clave: "clave-3");
        var otra = await ResolverAsync(m, id.ToString(), "cancelar", m.Admin2, true, 1, clave: "clave-3");
        Assert.Equal(HttpStatusCode.OK, cancelar.Estado);
        Assert.Equal(HttpStatusCode.OK, otra.Estado);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.solicitud_red.cancelada'"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AC_INV_12_8_dos_peticiones_a_la_vez_sobre_la_misma_version_una_gana_y_la_otra_da_409(bool cancelar)
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await CrearYEntregarAsync(m);
        var version = cancelar ? 1 : await VersionDeRecibidaAsync(m);
        var tabla = cancelar ? "inv_solicitud_red" : "inv_solicitud_red_recibida";
        var token = cancelar ? m.Admin2 : m.Admin1;

        Task<RespuestaHttp>[] pendientes;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            // Con la fila retenida, las dos ya pasaron las validaciones y esperan su candado.
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();
            await using (var cmd = new MySqlCommand($"SELECT id FROM {tabla} WHERE id = UUID_TO_BIN('{id}') FOR UPDATE", conexion, tx))
            {
                _ = await cmd.ExecuteScalarAsync();
            }

            pendientes =
            [
                ResolverAsync(m, id, cancelar ? "cancelar" : "rechazar", token, cancelar, version, "A", "clave-a"),
                ResolverAsync(m, id, cancelar ? "cancelar" : "rechazar", token, cancelar, version, "B", "clave-b"),
            ];
            await Task.Delay(1500);
            Assert.All(pendientes, t => Assert.False(t.IsCompleted, "La petición debe esperar el candado del documento."));
            await tx.CommitAsync();
        }

        var respuestas = await Task.WhenAll(pendientes);
        _ = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.OK);
        var perdedora = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Conflict);
        Assert.Equal("inv.traspaso.transicion_invalida", perdedora.Codigo);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = '" + (cancelar ? "inv.solicitud_red.cancelada" : "inv.solicitud_red.rechazada") + "'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = '{tabla}' AND accion IN ('cancelar', 'rechazar')"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>($"SELECT version FROM {tabla}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_9_otra_sucursal_no_ve_ni_toca_la_solicitud_y_la_lista_solo_trae_lo_propio()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await CrearYEntregarAsync(m);
        var vendedor1 = await e.UsuarioAsync("vendedor1", PermisosDeInventarios.TraspasoSolicitar, PermisosDeInventarios.TraspasoAutorizar);

        // S1 no puede cancelar con el identificador del original, ni nadie con uno que no existe.
        Assert.Equal("core.no_existe", (await ResolverAsync(m, id, "cancelar", vendedor1, false, 1)).Codigo);
        Assert.Equal("core.no_existe", (await ResolverAsync(m, Guid.NewGuid().ToString(), "cancelar", m.Admin2, true, 1)).Codigo);
        Assert.Equal("core.no_existe", (await ResolverAsync(m, Guid.NewGuid().ToString(), "rechazar", m.Admin1, false, 1)).Codigo);
        // Una solicitud de otra empresa: se mueve la fila y la sucursal ya no la ve ni la toca.
        await e.EjecutarAsync($"UPDATE inv_solicitud_red SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal("core.no_existe", (await ResolverAsync(m, id, "cancelar", m.Admin2, true, 1)).Codigo);
        Assert.Empty((await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta + "?direccion=enviadas", m.Admin2)).Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync(Ruta + "?direccion=otra", m.Admin1)).Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync(Ruta + "?estado=raro", m.Admin1)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_10_sin_el_permiso_de_cada_accion_da_403()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (id, _) = await CrearYEntregarAsync(m);
        var soloRecibe2 = await e.UsuarioDeS2Async("recibe2", false, PermisosDeInventarios.TraspasoRecibir);
        var soloSolicita1 = await e.UsuarioAsync("solicita1", PermisosDeInventarios.TraspasoSolicitar);
        var sinPermiso = await e.UsuarioAsync("nada1", PermisosDeInventarios.ExistenciaConsultar);

        Assert.Equal(HttpStatusCode.Forbidden, (await SolicitarAsync(m, Cuerpo(m), token: soloRecibe2)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await ResolverAsync(m, id, "cancelar", soloRecibe2, true, 1)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await ResolverAsync(m, id, "rechazar", soloSolicita1, false, 1)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta + "?direccion=enviadas", soloRecibe2)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta + "?direccion=recibidas", sinPermiso)).Estado);
        Assert.Equal("solicitada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red"));
        Assert.Equal("solicitada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red_recibida"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_12_11_aplicar_rechaza_otra_empresa_y_direcciones_que_no_cuadran_y_no_escribe_documentos_ajenos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var r = await SolicitarAsync(m, Cuerpo(m));
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        var evento = Assert.Single(await EventosAsync(e, "inv.solicitud_red.registrada"));

        // Otra empresa: no se guarda. Emisor equivocado, receptor equivocado, tipo o versión que no aplica, cuerpo ilegible: error.
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarAsync(e, SobreDe(evento, EventosDeInventarios.SolicitudRedRegistrada, S2, EscenarioDeSesion.OtraEmpresaId), S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, SobreDe(evento, EventosDeInventarios.SolicitudRedRegistrada, S1), S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, SobreDe(evento, EventosDeInventarios.SolicitudRedRegistrada, S2), Guid.NewGuid())).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, SobreDe(evento, EventosDeInventarios.SolicitudRedRegistrada, S2, version: 2), S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, SobreDe(evento, "inv.traspaso.enviado", S2), S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, SobreDe("{no es json", EventosDeInventarios.SolicitudRedRegistrada, S2), S1)).Tipo);
        // Una rechazada debe venir del origen: la publica S2 en nombre de S1, no vale.
        Assert.Equal(TipoDeAplicacion.Error, (await AplicarAsync(e, SobreDe(evento.Replace("\"solicitada\"", "\"rechazada\"", StringComparison.Ordinal), EventosDeInventarios.SolicitudRedRechazada, S2), S1)).Tipo);
        // Una cancelación de lo que S1 aún no recibió espera (Falta); un concepto desconocido también.
        Assert.Equal(TipoDeAplicacion.Falta, (await AplicarAsync(e, SobreDe(evento.Replace("\"solicitada\"", "\"cancelada\"", StringComparison.Ordinal), EventosDeInventarios.SolicitudRedCancelada, S2), S1)).Tipo);
        Assert.Equal(TipoDeAplicacion.Falta, (await AplicarAsync(e, SobreDe(evento.Replace(m.Producto, Guid.NewGuid().ToString(), StringComparison.Ordinal), EventosDeInventarios.SolicitudRedRegistrada, S2), S1)).Tipo);
        Assert.Equal(0, await e.ContarAsync("inv_solicitud_red_recibida"));
        Assert.Equal(0, await e.ContarAsync("inv_solicitud_red_recibida_linea"));

        // Aplicar solo toca lo de la receptora: el original de S2 queda como estaba.
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDe(evento, EventosDeInventarios.SolicitudRedRegistrada, S2), S1)).Tipo);
        Assert.Equal("solicitada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<int>("SELECT version FROM inv_solicitud_red"));
        // Una rechazada aplicada en S2 cambia su original y no la copia de S1; repetida, no vuelve a cambiar nada.
        var rechazo = evento.Replace("\"solicitada\"", "\"rechazada\"", StringComparison.Ordinal);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDe(rechazo, EventosDeInventarios.SolicitudRedRechazada, S1), S2)).Tipo);
        Assert.Equal("rechazada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red"));
        Assert.Equal("solicitada", await e.ConsultarEscalarAsync<string>("SELECT estado FROM inv_solicitud_red_recibida"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>("SELECT version FROM inv_solicitud_red"));
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, SobreDe(rechazo, EventosDeInventarios.SolicitudRedRechazada, S1), S2)).Tipo);
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>("SELECT version FROM inv_solicitud_red"));
    }
}

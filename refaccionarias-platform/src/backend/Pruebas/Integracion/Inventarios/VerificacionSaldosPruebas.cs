using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Verificación y recálculo de saldos (enmienda H-40 de SPEC-INV-001, DEC-232; AC-INV-11, CP-INV-77 a 88). Los saldos se alteran escribiendo en la base de
/// pruebas: el producto no ofrece cómo hacerlo. Rutas, permiso, códigos y evento con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class VerificacionSaldosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ultima = "/api/v1/inv/verificaciones/ultima";
    private const string Verificar = "/api/v1/inv/verificaciones";
    private const string Recalcular = "/api/v1/inv/verificaciones/recalcular";
    private const string Permiso = "inv.saldo.recalcular";

    private sealed record Marco(EscenarioDeSesion E, string Admin, string Almacen, string Unidad, string P) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    private async Task<Marco> PrepararAsync(decimal existencia = 10m)
    {
        var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?>(EscenarioInventarios.Ajustes) { ["Plataforma:Inventarios:TareasProgramadas"] = "false" });
        var admin = await e.UsuarioAsync("verificador", [.. EscenarioInventarios.Todos, Permiso]);
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var p = await e.ProductoAsync(admin, unidad, "VS-P");
        if (existencia > 0)
        {
            Assert.True((await e.EntradaAsync(admin, p, almacen, existencia, 5m)).EsCorrecto);
        }

        return new Marco(e, admin, almacen, unidad, p);
    }

    private static string Par(string concepto, string almacen) => $"concepto_id = UUID_TO_BIN('{concepto}') AND almacen_id = UUID_TO_BIN('{almacen}')";

    private static Task AlterarAsync(Marco m, string asignaciones, string? concepto = null, string? almacen = null) =>
        m.E.EjecutarAsync($"UPDATE inv_saldo SET {asignaciones} WHERE {Par(concepto ?? m.P, almacen ?? m.Almacen)}");

    private static async Task<(decimal Existencia, decimal Reservado, decimal EnTransito)> SaldoAsync(Marco m, string? concepto = null, string? almacen = null)
    {
        var texto = await m.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(existencia, '|', reservado, '|', en_transito) FROM inv_saldo WHERE {Par(concepto ?? m.P, almacen ?? m.Almacen)}");
        var partes = texto.Split('|').Select(t => decimal.Parse(t, CultureInfo.InvariantCulture)).ToArray();
        return (partes[0], partes[1], partes[2]);
    }

    private static async Task<JsonElement> VerificarAsync(Marco m)
    {
        var r = await m.E.PublicarAsync(Verificar, m.Admin, new { });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        return r.Cuerpo;
    }

    private static object Cuerpo(string motivo, params (string Concepto, string Almacen)[] lineas) =>
        new { lineas = lineas.Select(l => new { conceptoId = l.Concepto, almacenId = l.Almacen }).ToArray(), motivo };

    private static Task<RespuestaHttp> RecalcularAsync(Marco m, params (string Concepto, string Almacen)[] lineas) =>
        m.E.PublicarAsync(Recalcular, m.Admin, Cuerpo("Revisión de saldos", lineas));

    private static async Task<List<JsonElement>> RecalcularBienAsync(Marco m, params (string Concepto, string Almacen)[] lineas)
    {
        var r = await RecalcularAsync(m, lineas);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("lineas").EnumerateArray()];
    }

    private static int Total(JsonElement verificacion) => verificacion.GetProperty("verificacion").GetProperty("diferencias").GetInt32();

    private static decimal Cifra(JsonElement objeto, string grupo, string nombre) => objeto.GetProperty(grupo).GetProperty(nombre).GetDecimal();

    private static async Task<(long Bitacora, long Eventos)> RastroAsync(Marco m) =>
        (await m.E.ContarAsync("core_bitacora", "entidad = 'inv_saldo' AND accion = 'recalcular'"), await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'inv.saldo.recalculado'"));

    private static async Task<string> LibroAsync(Marco m)
    {
        var partes = new List<string>();
        foreach (var tabla in new[] { "inv_movimiento", "inv_reserva", "inv_traspaso", "inv_traspaso_linea", "inv_costo", "inv_negativo_pendiente" })
        {
            partes.Add(await m.E.VolcarAsync(tabla));
        }

        return string.Join("\n", partes);
    }

    private static async Task ReservarAsync(Marco m, decimal cantidad, OrigenDocumento origen) =>
        Assert.True((await m.E.ComoAsync(m.Admin, s => s.GetRequiredService<IReservas>().ReservarAsync(origen, Guid.Parse(m.P), Guid.Parse(m.Almacen), cantidad, null, false, CancellationToken.None))).EsCorrecto);

    /// <summary>Envía <paramref name="enviada"/> del producto hacia el destino y devuelve el traspaso y su línea.</summary>
    private static async Task<(string Id, string Linea)> EnviarTraspasoAsync(Marco m, string destino, decimal enviada)
    {
        var alta = await m.E.PublicarAsync("/api/v1/inv/traspasos", m.Admin, new { almacenOrigenId = m.Almacen, almacenDestinoId = destino, motivo = "Reponer", lineas = new[] { new { conceptoId = m.P, cantidad = enviada } } });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var id = alta.Propiedad("id")!;
        var linea = alta.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var autoriza = await m.E.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", m.Admin, new { version = 1 });
        Assert.True(autoriza.Estado == HttpStatusCode.OK, autoriza.Texto);
        var envia = await m.E.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", m.Admin, new { version = 2 });
        Assert.True(envia.Estado == HttpStatusCode.OK, envia.Texto);
        return (id, linea);
    }

    private static async Task<RespuestaHttp> RecibirAsync(Marco m, string traspaso, string linea, int version, decimal buena, decimal danada) =>
        await m.E.PublicarAsync($"/api/v1/inv/traspasos/{traspaso}/recibir", m.Admin, new { version, lineas = new[] { new { lineaId = linea, cantidadRecibida = buena, cantidadDanada = danada } } });

    [Fact(Timeout = 180_000)]
    public async Task AC_INV_11_una_diferencia_de_saldo_se_ve_y_se_reconcilia_sin_tocar_movimientos()
    {
        using var m = await PrepararAsync();
        await AlterarAsync(m, "existencia = 12");
        var libro = await LibroAsync(m);

        // CP-INV-77: la verificación la registra y la consulta la muestra; verificar no cambia el saldo.
        var creada = await VerificarAsync(m);
        Assert.Equal(1, Total(creada));
        var consulta = await m.E.ObtenerAsync(Ultima, m.Admin);
        Assert.True(consulta.Estado == HttpStatusCode.OK, consulta.Texto);
        Assert.Equal(creada.GetProperty("verificacion").GetProperty("id").GetString(), consulta.Cuerpo.GetProperty("verificacion").GetProperty("id").GetString());
        Assert.Equal(1, consulta.Cuerpo.GetProperty("verificacion").GetProperty("saldosRevisados").GetInt32());
        var fila = Assert.Single(consulta.Cuerpo.GetProperty("datos").EnumerateArray().ToList());
        Assert.Equal(m.P, fila.GetProperty("conceptoId").GetString());
        Assert.Equal("VS-P", fila.GetProperty("codigo").GetString());
        Assert.Equal(m.Almacen, fila.GetProperty("almacenId").GetString());
        Assert.Equal("Almacén PRINCIPAL", fila.GetProperty("almacenNombre").GetString());
        Assert.Equal(12m, Cifra(fila, "detectado", "existencia"));
        Assert.Equal(10m, Cifra(fila, "detectado", "sumaDeMovimientos"));
        Assert.Equal(0m, Cifra(fila, "detectado", "sumaDeReservas"));
        Assert.Equal(0m, Cifra(fila, "detectado", "sumaDeTransito"));
        Assert.Equal(12m, Cifra(fila, "vigente", "existencia"));
        Assert.True(fila.GetProperty("persiste").GetBoolean());
        Assert.DoesNotContain("costo", consulta.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(12m, (await SaldoAsync(m)).Existencia);
        Assert.Equal((0L, 0L), await RastroAsync(m));
        Assert.Equal(0, await m.E.ContarAsync("core_bitacora", "entidad = 'inv_verificacion'"));

        var linea = Assert.Single(await RecalcularBienAsync(m, (m.P, m.Almacen)));
        Assert.True(linea.GetProperty("recalculado").GetBoolean());
        Assert.Equal("VS-P", linea.GetProperty("codigo").GetString());
        Assert.Equal(12m, Cifra(linea, "antes", "existencia"));
        Assert.Equal(10m, Cifra(linea, "despues", "existencia"));
        Assert.False(linea.GetProperty("disponibleNegativo").GetBoolean());
        Assert.Equal(10m, (await SaldoAsync(m)).Existencia);

        // CP-INV-80: ni movimientos, ni reservas, ni traspasos, ni costo, ni negativos.
        Assert.Equal(libro, await LibroAsync(m));
        Assert.Equal((1L, 1L), await RastroAsync(m));
        Assert.Equal(1, await m.E.ContarAsync(
            "core_bitacora",
            "entidad = 'inv_saldo' AND accion = 'recalcular' AND usuario_id IS NOT NULL AND CAST(valores_anteriores AS CHAR) LIKE '%12%' AND CAST(valores_nuevos AS CHAR) LIKE '%10%' AND CAST(valores_nuevos AS CHAR) LIKE '%Revisi%'"));
        var evento = JsonElement.Parse(await m.E.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'inv.saldo.recalculado'"));
        Assert.Equal(m.P, evento.GetProperty("conceptoId").GetString());
        Assert.Equal(m.Almacen, evento.GetProperty("almacenId").GetString());
        Assert.Equal(12m, Cifra(evento, "antes", "existencia"));
        Assert.Equal(10m, Cifra(evento, "despues", "existencia"));
        Assert.Equal("Revisión de saldos", evento.GetProperty("motivo").GetString());
        Assert.Equal(await m.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(ultimo_movimiento_id) FROM inv_saldo"), evento.GetProperty("ultimoMovimientoId").GetString());
        Assert.True(evento.TryGetProperty("saldoId", out _) && evento.TryGetProperty("recalculadoEn", out _));
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'inv.movimiento.registrado'"));

        // La consulta recalcula lo vigente: la diferencia detectada ya no persiste.
        var despues = (await m.E.ObtenerAsync(Ultima, m.Admin)).Cuerpo.GetProperty("datos")[0];
        Assert.Equal(12m, Cifra(despues, "detectado", "existencia"));
        Assert.Equal(10m, Cifra(despues, "vigente", "existencia"));
        Assert.False(despues.GetProperty("persiste").GetBoolean());
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_78_una_sucursal_sin_verificacion_responde_nula_y_sin_diferencias_responde_cero_y_lee_el_detalle_anterior()
    {
        using var m = await PrepararAsync();
        var nunca = await m.E.ObtenerAsync(Ultima, m.Admin);
        Assert.True(nunca.Estado == HttpStatusCode.OK, nunca.Texto);
        Assert.Equal(JsonValueKind.Null, nunca.Cuerpo.GetProperty("verificacion").ValueKind);
        Assert.Equal(0, nunca.Cuerpo.GetProperty("datos").GetArrayLength());

        var limpia = await VerificarAsync(m);
        Assert.Equal(0, Total(limpia));
        Assert.Equal(0, limpia.GetProperty("datos").GetArrayLength());
        Assert.Equal(0, Total((await m.E.ObtenerAsync(Ultima, m.Admin)).Cuerpo));

        // Una fila guardada antes de la enmienda, con los nombres del registro de la tarea.
        await m.E.EjecutarAsync(
            "UPDATE inv_verificacion SET diferencias = 1, detalle = JSON_ARRAY(JSON_OBJECT('ConceptoId', '" + m.P + "', 'AlmacenId', '" + m.Almacen
            + "', 'Existencia', 13, 'SumaDeMovimientos', 10, 'Reservado', 0, 'SumaDeReservas', 0, 'EnTransito', 0, 'SumaDeTransito', 0))");
        var vieja = (await m.E.ObtenerAsync(Ultima, m.Admin)).Cuerpo.GetProperty("datos")[0];
        Assert.Equal(13m, Cifra(vieja, "detectado", "existencia"));
        Assert.False(vieja.GetProperty("persiste").GetBoolean());
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_79_80_existencia_reservado_y_transito_quedan_iguales_a_su_origen_sin_tocar_documentos()
    {
        using var m = await PrepararAsync(40m);
        await m.E.SerieAsync(m.Admin, "inv.traspaso");
        await m.E.SerieAsync(m.Admin, "inv.ajuste");
        var destino = await m.E.AlmacenAsync(m.Admin, "DESTINO");
        Assert.True((await m.E.SalidaAsync(m.Admin, m.P, m.Almacen, 3m)).EsCorrecto);

        // Una reserva de 5 con 2 consumidas (pendiente 3) y otra liberada, que no cuenta.
        var viva = EscenarioInventarios.Linea("ven.pedido_linea");
        await ReservarAsync(m, 5m, viva);
        Assert.True((await m.E.ComoAsync(m.Admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(viva, EscenarioInventarios.Linea("ven.documento_linea"), "salida_venta", 2m, CancellationToken.None))).EsCorrecto);
        var suelta = EscenarioInventarios.Linea("ven.pedido_linea");
        await ReservarAsync(m, 4m, suelta);
        Assert.True((await m.E.ComoAsync(m.Admin, s => s.GetRequiredService<IReservas>().LiberarReservaAsync(suelta.Tipo, suelta.DocumentoId, null, "No se requiere", CancellationToken.None))).EsCorrecto);

        // Uno recibido en parte (enviado 7, bueno 2, dañado 1: quedan 4) y otro cerrado con faltante (enviado 6, bueno 1, liberado 5: quedan 0).
        var parcial = await EnviarTraspasoAsync(m, destino, 7m);
        var recibe = await RecibirAsync(m, parcial.Id, parcial.Linea, 3, 2m, 1m);
        Assert.True(recibe.Estado == HttpStatusCode.OK, recibe.Texto);
        var corto = await EnviarTraspasoAsync(m, destino, 6m);
        var recibeCorto = await RecibirAsync(m, corto.Id, corto.Linea, 3, 1m, 0m);
        Assert.True(recibeCorto.Estado == HttpStatusCode.OK, recibeCorto.Texto);
        var cierra = await m.E.PublicarAsync($"/api/v1/inv/traspasos/{corto.Id}/cerrar", m.Admin, new { version = 4, motivo = "No llegó" });
        Assert.True(cierra.Estado == HttpStatusCode.OK, cierra.Texto);

        var origen = await SaldoAsync(m);
        var enDestino = await SaldoAsync(m, almacen: destino);
        Assert.Equal((22m, 3m, 0m), origen);
        Assert.Equal((3m, 0m, 4m), enDestino);
        Assert.Equal(0, Total(await VerificarAsync(m)));

        await AlterarAsync(m, "existencia = 99, reservado = 50, en_transito = 8, ultimo_movimiento_id = NULL");
        await AlterarAsync(m, "existencia = 1, reservado = 6, en_transito = 77", almacen: destino);
        var libro = await LibroAsync(m);
        Assert.Equal(2, Total(await VerificarAsync(m)));

        var lineas = await RecalcularBienAsync(m, (m.P, m.Almacen), (m.P, destino));
        Assert.Equal(2, lineas.Count(l => l.GetProperty("recalculado").GetBoolean()));
        Assert.Equal(origen, await SaldoAsync(m));
        Assert.Equal(enDestino, await SaldoAsync(m, almacen: destino));
        Assert.Equal(libro, await LibroAsync(m));
        Assert.Equal(1, await m.E.ContarAsync(
            "inv_saldo", $"{Par(m.P, m.Almacen)} AND ultimo_movimiento_id = (SELECT m.id FROM inv_movimiento m WHERE m.almacen_id = UUID_TO_BIN('{m.Almacen}') ORDER BY m.secuencia DESC LIMIT 1)"));
        Assert.Equal((2L, 2L), await RastroAsync(m));
        Assert.Equal(0, Total(await VerificarAsync(m)));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_81_un_saldo_faltante_una_sucursal_sin_saldos_y_un_almacen_desactivado_salen_como_diferencia_y_se_recalculan()
    {
        using var m = await PrepararAsync();
        var apagado = await m.E.AlmacenAsync(m.Admin, "APAGADO");
        Assert.True((await m.E.EntradaAsync(m.Admin, m.P, apagado, 4m, 5m)).EsCorrecto);
        await m.E.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{apagado}')");
        await AlterarAsync(m, "existencia = 9", almacen: apagado);

        // La sucursal se queda sin ninguna fila de saldo del almacén principal y, después, sin ninguna.
        await m.E.EjecutarAsync($"DELETE FROM inv_saldo WHERE {Par(m.P, m.Almacen)}");
        var con = await VerificarAsync(m);
        Assert.Equal(2, Total(con));
        Assert.Equal(1, con.GetProperty("verificacion").GetProperty("saldosRevisados").GetInt32());

        var lineas = await RecalcularBienAsync(m, (m.P, m.Almacen), (m.P, apagado));
        Assert.All(lineas, l => Assert.True(l.GetProperty("recalculado").GetBoolean()));
        Assert.Equal(10m, (await SaldoAsync(m)).Existencia);
        Assert.Equal(4m, (await SaldoAsync(m, almacen: apagado)).Existencia);
        Assert.Equal(0, Total(await VerificarAsync(m)));

        await m.E.EjecutarAsync("DELETE FROM inv_saldo");
        var sin = await VerificarAsync(m);
        Assert.Equal(2, Total(sin));
        Assert.Equal(0, sin.GetProperty("verificacion").GetProperty("saldosRevisados").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_82_con_120_diferencias_el_total_es_120_el_detalle_100_y_al_recalcularlas_quedan_20()
    {
        using var m = await PrepararAsync(0m);
        await m.E.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 120) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'producto', CONCAT('VS-', LPAD(i, 3, '0')), 'Producto de prueba', UUID_TO_BIN('{m.Unidad}'), 1, 'activo', UTC_TIMESTAMP(3) FROM n");
        await m.E.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), id, UUID_TO_BIN('{m.Almacen}'), 2, 0, 0, UTC_TIMESTAMP(3) FROM cat_concepto WHERE codigo LIKE 'VS-___'");

        var primera = await VerificarAsync(m);
        Assert.Equal(120, Total(primera));
        Assert.Equal(100, primera.GetProperty("datos").GetArrayLength());
        Assert.Equal(100, await m.E.ConsultarEscalarAsync<long>("SELECT JSON_LENGTH(detalle) FROM inv_verificacion WHERE diferencias = 120"));

        var pares = primera.GetProperty("datos").EnumerateArray().Select(d => (d.GetProperty("conceptoId").GetString()!, m.Almacen)).ToArray();
        Assert.Equal(100, (await RecalcularBienAsync(m, pares)).Count(l => l.GetProperty("recalculado").GetBoolean()));
        Assert.Equal(20, Total(await VerificarAsync(m)));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_83_recalcular_lo_que_coincide_no_escribe_y_la_clave_de_idempotencia_no_repite()
    {
        using var m = await PrepararAsync();
        var version = await m.E.ConsultarEscalarAsync<long>("SELECT CAST(version AS SIGNED) FROM inv_saldo");
        var igual = Assert.Single(await RecalcularBienAsync(m, (m.P, m.Almacen)));
        Assert.False(igual.GetProperty("recalculado").GetBoolean());
        Assert.Equal((0L, 0L), await RastroAsync(m));
        Assert.Equal(version, await m.E.ConsultarEscalarAsync<long>("SELECT CAST(version AS SIGNED) FROM inv_saldo"));

        await AlterarAsync(m, "existencia = 12");
        var primera = await m.E.ConClaveAsync(HttpMethod.Post, Recalcular, m.Admin, Cuerpo("Uno", (m.P, m.Almacen)), "recalculo-1");
        Assert.True(primera.Estado == HttpStatusCode.OK, primera.Texto);
        var repetida = await m.E.ConClaveAsync(HttpMethod.Post, Recalcular, m.Admin, Cuerpo("Uno", (m.P, m.Almacen)), "recalculo-1");
        Assert.Equal(primera.Texto, repetida.Texto);
        Assert.Equal((1L, 1L), await RastroAsync(m));
        var otra = await m.E.ConClaveAsync(HttpMethod.Post, Recalcular, m.Admin, Cuerpo("Dos", (m.P, m.Almacen)), "recalculo-1");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto"), (otra.Estado, otra.Codigo));

        var verifica = await m.E.ConClaveAsync(HttpMethod.Post, Verificar, m.Admin, new { }, "verificacion-1");
        Assert.True(verifica.Estado == HttpStatusCode.Created, verifica.Texto);
        Assert.Equal(verifica.Texto, (await m.E.ConClaveAsync(HttpMethod.Post, Verificar, m.Admin, new { }, "verificacion-1")).Texto);
        Assert.Equal(1, await m.E.ContarAsync("inv_verificacion"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_84_permisos_sucursal_empresa_y_el_cuerpo_no_escribe_cantidades()
    {
        using var m = await PrepararAsync();
        await AlterarAsync(m, "existencia = 12");
        var lector = await m.E.UsuarioAsync("lector", PermisosDeInventarios.ExistenciaConsultar);
        var cuerpo = Cuerpo("Revisión", (m.P, m.Almacen));

        Assert.Equal(HttpStatusCode.Unauthorized, (await m.E.EnviarAsync(HttpMethod.Get, Ultima, null)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await m.E.EnviarAsync(HttpMethod.Post, Verificar, null, new { })).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await m.E.EnviarAsync(HttpMethod.Post, Recalcular, null, cuerpo)).Estado);

        Assert.Equal(HttpStatusCode.OK, (await m.E.ObtenerAsync(Ultima, lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.PublicarAsync(Verificar, lector, new { })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.PublicarAsync(Recalcular, lector, cuerpo)).Estado);

        // El permiso concedido solo en otra sucursal no sirve en la de la sesión.
        var (_, rol) = await m.E.CrearUsuarioConRolAsync("dueno-de-otro", [Permiso], TipoDeAlcance.Sucursal);
        var ajeno = await m.E.CrearUsuarioConRolAsync("de-otra", [PermisosDeInventarios.ExistenciaConsultar]);
        var asigna = await m.E.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, ajeno.Usuario.Id, rol.Id, TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId,
            SolicitanteDePrueba.Con([Permiso]), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asigna.EsCorrecto, asigna.Error?.Mensaje);
        var deOtra = await m.E.TokenDeAsync("de-otra");
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.PublicarAsync(Verificar, deOtra, new { })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.PublicarAsync(Recalcular, deOtra, cuerpo)).Estado);
        Assert.Equal(0, await m.E.ContarAsync("inv_verificacion"));
        Assert.Equal(12m, (await SaldoAsync(m)).Existencia);

        // Filas del mismo producto y almacén de otra sucursal y de otra empresa (imposibles por la aplicación) no suman ni se tocan.
        foreach (var (empresa, sucursal) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            await m.E.EjecutarAsync(
                "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en, creado_por) "
                + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), concepto_id, almacen_id, tipo, sentido, 500, costo_unitario, origen_tipo, UUID_TO_BIN(UUID()), origen_linea_id, 500, costo_promedio_resultante, creado_en, creado_por "
                + $"FROM inv_movimiento WHERE sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'); "
                + "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{m.P}'), UUID_TO_BIN('{m.Almacen}'), 321, 0, 0, UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1");
        }

        var conExtra = await m.E.PublicarAsync(Recalcular, m.Admin, new { lineas = new[] { new { conceptoId = m.P, almacenId = m.Almacen, existencia = 777 } }, existencia = 888, motivo = "Revisión" });
        Assert.True(conExtra.Estado == HttpStatusCode.OK, conExtra.Texto);
        Assert.Equal(1, await m.E.ContarAsync("inv_saldo", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND existencia = 10"));
        Assert.Equal(2, await m.E.ContarAsync("inv_saldo", "existencia = 321 AND version = 1"));
        var propia = await VerificarAsync(m);
        Assert.Equal(0, Total(propia));
        Assert.Equal(1, propia.GetProperty("verificacion").GetProperty("saldosRevisados").GetInt32());

        // Un par que es de otra empresa: 404 y no se escribe.
        var otro = await m.E.ProductoAsync(m.Admin, m.Unidad, "VS-AJENO");
        var suyo = await m.E.AlmacenAsync(m.Admin, "AJENO");
        Assert.True((await m.E.EntradaAsync(m.Admin, otro, suyo, 3m, 5m)).EsCorrecto);
        await AlterarAsync(m, "existencia = 44", otro, suyo);
        await m.E.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + string.Concat(new[] { ("inv_almacen", "id"), ("inv_saldo", "almacen_id"), ("inv_movimiento", "almacen_id") }.Select(t =>
                $"UPDATE {t.Item1} SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}') WHERE {t.Item2} = UUID_TO_BIN('{suyo}'); "))
            + "SET FOREIGN_KEY_CHECKS = 1");
        var rastro = await RastroAsync(m);
        var noEsSuyo = await RecalcularAsync(m, (otro, suyo));
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (noEsSuyo.Estado, noEsSuyo.Codigo));
        Assert.Equal(44m, (await SaldoAsync(m, otro, suyo)).Existencia);
        Assert.Equal(rastro, await RastroAsync(m));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_85_un_producto_en_conteo_abierto_o_cerrado_no_recalcula_su_existencia()
    {
        using var m = await PrepararAsync();
        await m.E.SerieAsync(m.Admin, "inv.conteo");
        var otro = await m.E.ProductoAsync(m.Admin, m.Unidad, "VS-Q");
        Assert.True((await m.E.EntradaAsync(m.Admin, otro, m.Almacen, 8m, 5m)).EsCorrecto);
        await AlterarAsync(m, "existencia = 12");
        var abre = await m.E.PublicarAsync("/api/v1/inv/conteos", m.Admin, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { m.P, otro } });
        Assert.True(abre.Estado == HttpStatusCode.Created, abre.Texto);
        var conteo = abre.Propiedad("id")!;
        await AlterarAsync(m, "reservado = 3", otro);

        async Task RechazaAsync(string estado)
        {
            var r = await RecalcularAsync(m, (otro, m.Almacen), (m.P, m.Almacen));
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "inv.verificacion.producto_en_conteo"), (r.Estado, r.Codigo));
            Assert.Equal(conteo, r.Propiedad("conteoId"));
            Assert.Equal(abre.Propiedad("folio"), r.Propiedad("folio"));
            Assert.Equal(estado, r.Propiedad("estado"));
            Assert.Equal(12m, (await SaldoAsync(m)).Existencia);
            Assert.Equal(3m, (await SaldoAsync(m, otro)).Reservado);
            Assert.Equal((0L, 0L), await RastroAsync(m));
        }

        await RechazaAsync("abierto");
        async Task<int> VersionAsync() => (await m.E.ObtenerAsync($"/api/v1/inv/conteos/{conteo}", m.Admin)).Cuerpo.GetProperty("version").GetInt32();
        var captura = await m.E.PublicarAsync($"/api/v1/inv/conteos/{conteo}/capturar", m.Admin, new { version = await VersionAsync(), lineas = new[] { new { conceptoId = m.P, cantidad = 10m } } });
        Assert.True(captura.Estado == HttpStatusCode.OK, captura.Texto);
        var cierra = await m.E.PublicarAsync($"/api/v1/inv/conteos/{conteo}/cerrar", m.Admin, new { version = await VersionAsync() });
        Assert.True(cierra.Estado == HttpStatusCode.OK, cierra.Texto);
        await RechazaAsync("cerrado");

        // El que solo tiene mal lo reservado recalcula con el conteo vivo.
        Assert.True(Assert.Single(await RecalcularBienAsync(m, (otro, m.Almacen))).GetProperty("recalculado").GetBoolean());
        Assert.Equal((8m, 0m, 0m), await SaldoAsync(m, otro));

        var cancela = await m.E.PublicarAsync($"/api/v1/inv/conteos/{conteo}/cancelar", m.Admin, new { version = await VersionAsync(), motivo = "Se vuelve a contar" });
        Assert.True(cancela.Estado == HttpStatusCode.OK, cancela.Texto);
        await RecalcularBienAsync(m, (m.P, m.Almacen));
        Assert.Equal(10m, (await SaldoAsync(m)).Existencia);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_86_una_linea_o_un_motivo_invalidos_no_aplican_ninguna()
    {
        using var m = await PrepararAsync();
        var otro = await m.E.ProductoAsync(m.Admin, m.Unidad, "VS-Q");
        await AlterarAsync(m, "existencia = 12");

        async Task NadaAsync(RespuestaHttp r, HttpStatusCode estado, string codigo)
        {
            Assert.True(r.Estado == estado, r.Texto);
            Assert.Equal(codigo, r.Codigo);
            Assert.Equal(12m, (await SaldoAsync(m)).Existencia);
            Assert.Equal((0L, 0L), await RastroAsync(m));
        }

        // La segunda no tiene saldo ni origen; la de un producto o almacén inexistentes, tampoco.
        await NadaAsync(await RecalcularAsync(m, (m.P, m.Almacen), (otro, m.Almacen)), HttpStatusCode.NotFound, "core.no_existe");
        await NadaAsync(await RecalcularAsync(m, (m.P, m.Almacen), (Guid.NewGuid().ToString(), m.Almacen)), HttpStatusCode.NotFound, "core.no_existe");
        await NadaAsync(await RecalcularAsync(m, (m.P, m.Almacen), (m.P, Guid.NewGuid().ToString())), HttpStatusCode.NotFound, "core.no_existe");
        await NadaAsync(await m.E.PublicarAsync(Recalcular, m.Admin, Cuerpo("   ", (m.P, m.Almacen))), HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        await NadaAsync(await m.E.PublicarAsync(Recalcular, m.Admin, Cuerpo(new string('x', 201), (m.P, m.Almacen))), HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        await NadaAsync(await RecalcularAsync(m), HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        await NadaAsync(await RecalcularAsync(m, [.. Enumerable.Range(0, 101).Select(_ => (Guid.NewGuid().ToString(), m.Almacen))]), HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        await NadaAsync(await RecalcularAsync(m, (m.P, m.Almacen), (m.P, m.Almacen)), HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");

        // Un tránsito calculado negativo (el origen está mal, escrito a mano): no se fuerza.
        Assert.True((await m.E.EntradaAsync(m.Admin, otro, m.Almacen, 2m, 5m)).EsCorrecto);
        var reservada = EscenarioInventarios.Linea("ven.pedido_linea");
        Assert.True((await m.E.ComoAsync(m.Admin, s => s.GetRequiredService<IReservas>().ReservarAsync(reservada, Guid.Parse(otro), Guid.Parse(m.Almacen), 1m, null, false, CancellationToken.None))).EsCorrecto);
        await m.E.EjecutarAsync("ALTER TABLE inv_reserva DROP CHECK ck_inv_reserva_cantidad_consumida");
        await m.E.EjecutarAsync("UPDATE inv_reserva SET cantidad_consumida = cantidad + 4");
        await NadaAsync(await RecalcularAsync(m, (m.P, m.Almacen), (otro, m.Almacen)), HttpStatusCode.UnprocessableEntity, "inv.verificacion.origen_inconsistente");
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_86_si_una_escritura_falla_no_quedan_saldos_bitacora_ni_eventos_de_las_demas()
    {
        using var m = await PrepararAsync();
        var otro = await m.E.ProductoAsync(m.Admin, m.Unidad, "VS-Q");
        Assert.True((await m.E.EntradaAsync(m.Admin, otro, m.Almacen, 10m, 5m)).EsCorrecto);

        // Las líneas se aplican por identificador de producto: se hace fallar en la base la escritura de la última.
        var orden = new[] { m.P, otro }.Order(StringComparer.Ordinal).ToArray();
        await AlterarAsync(m, "existencia = 12", orden[0]);
        await AlterarAsync(m, "existencia = 13", orden[1]);
        await m.E.EjecutarAsync($"ALTER TABLE inv_saldo ADD CONSTRAINT ck_prueba_falla CHECK (concepto_id <> UUID_TO_BIN('{orden[1]}') OR existencia <> 10)");

        var r = await RecalcularAsync(m, (orden[0], m.Almacen), (orden[1], m.Almacen));
        Assert.True((int)r.Estado >= 400, r.Texto);
        Assert.Equal(12m, (await SaldoAsync(m, orden[0])).Existencia);
        Assert.Equal(13m, (await SaldoAsync(m, orden[1])).Existencia);
        Assert.Equal((0L, 0L), await RastroAsync(m));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_INV_87_el_recalculo_espera_el_saldo_bloqueado_y_suma_despues_de_bloquearlo()
    {
        using var m = await PrepararAsync();
        await AlterarAsync(m, "existencia = 12");
        var aplicada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var soltar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Una salida de 3 sin confirmar retiene el saldo.
        var salida = m.E.ComoAsync(m.Admin, async s =>
        {
            var r = await s.GetRequiredService<IMovimientosPorDocumento>().RegistrarSalidasAsync(
                [new SalidaDeInventario(EscenarioInventarios.Linea("ven.documento_linea"), "salida_venta", Guid.Parse(m.P), Guid.Parse(m.Almacen), 3m, null)], CancellationToken.None);
            aplicada.SetResult();
            await soltar.Task.WaitAsync(TimeSpan.FromSeconds(30));
            return r;
        });
        await aplicada.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var recalculo = RecalcularAsync(m, (m.P, m.Almacen));
        await Task.WhenAny(recalculo, Task.Delay(TimeSpan.FromSeconds(3)));
        var espero = !recalculo.IsCompleted;
        soltar.SetResult();
        Assert.True((await salida).EsCorrecto);
        var respuesta = await recalculo.WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(espero, "El recálculo no esperó el bloqueo del saldo: " + respuesta.Texto);
        Assert.True(respuesta.Estado == HttpStatusCode.OK, respuesta.Texto);
        Assert.Equal(7m, (await SaldoAsync(m)).Existencia);
        await m.E.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_INV_87_a_la_vez_que_salidas_entradas_reservas_y_recepciones_el_saldo_termina_igual_a_su_origen()
    {
        using var m = await PrepararAsync(200m);
        await m.E.SerieAsync(m.Admin, "inv.traspaso");
        await m.E.SerieAsync(m.Admin, "inv.ajuste");
        var destino = await m.E.AlmacenAsync(m.Admin, "DESTINO");
        Assert.True((await m.E.EntradaAsync(m.Admin, m.P, destino, 50m, 5m)).EsCorrecto);
        var traspaso = await EnviarTraspasoAsync(m, destino, 20m);

        for (var vuelta = 0; vuelta < 8; vuelta++)
        {
            await AlterarAsync(m, "existencia = existencia + 7");
            await AlterarAsync(m, "existencia = existencia + 7", almacen: destino);
            var version = (await m.E.ObtenerAsync($"/api/v1/inv/traspasos/{traspaso.Id}", m.Admin)).Cuerpo.GetProperty("version").GetInt32();
            var recalculo = RecalcularAsync(m, (m.P, m.Almacen), (m.P, destino));
            var salida = m.E.SalidaAsync(m.Admin, m.P, m.Almacen, 1m);
            var entrada = m.E.EntradaAsync(m.Admin, m.P, destino, 1m, 5m);
            var reserva = ReservarAsync(m, 1m, EscenarioInventarios.Linea("ven.pedido_linea"));
            var recepcion = RecibirAsync(m, traspaso.Id, traspaso.Linea, version, 1m, 0m);
            await Task.WhenAll(recalculo, salida, entrada, reserva, recepcion);
            Assert.True((await recalculo).Estado == HttpStatusCode.OK, (await recalculo).Texto);
            Assert.True((await salida).EsCorrecto, (await salida).Error?.Mensaje);
            Assert.True((await entrada).EsCorrecto, (await entrada).Error?.Mensaje);
            Assert.True((await recepcion).Estado == HttpStatusCode.OK, (await recepcion).Texto);
        }

        // Si el recálculo pasó antes que la alteración de su vuelta no hay nada que corregir: ya corrió después de ella.
        await m.E.AssertSaldosIgualesALosMovimientosAsync();
        Assert.Equal(0, Total(await VerificarAsync(m)));
    }

    /// <summary>Retiene desde otra conexión las filas que lea <paramref name="consulta"/> (con <c>FOR UPDATE</c>) hasta que se descarte.</summary>
    private static async Task<IAsyncDisposable> RetenerAsync(Marco m, string consulta)
    {
        var conexion = new MySqlConnection(m.E.Cadena);
        await conexion.OpenAsync();
        var transaccion = await conexion.BeginTransactionAsync();
        await using (var comando = new MySqlCommand(consulta, conexion, transaccion))
        await using (var lector = await comando.ExecuteReaderAsync())
        {
            Assert.True(await lector.ReadAsync(), "No hay fila que retener: " + consulta);
        }

        // Cerrar la conexión revierte la transacción y suelta el bloqueo.
        return conexion;
    }

    private static async Task<bool> SigueEsperandoAsync(Task tarea)
    {
        await Task.WhenAny(tarea, Task.Delay(TimeSpan.FromSeconds(3)));
        return !tarea.IsCompleted;
    }

    private static Task<RespuestaHttp> AbrirConteoAsync(Marco m) =>
        m.E.PublicarAsync("/api/v1/inv/conteos", m.Admin, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { m.P } });

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_87_un_conteo_que_se_abre_durante_el_recalculo_espera_y_toma_la_foto_ya_corregida()
    {
        using var m = await PrepararAsync();
        await m.E.SerieAsync(m.Admin, "inv.conteo");
        await AlterarAsync(m, "existencia = 12");

        // El recálculo se detiene en el saldo, que retiene otra conexión, con el almacén ya tomado.
        var retenido = await RetenerAsync(m, $"SELECT id FROM inv_saldo WHERE {Par(m.P, m.Almacen)} FOR UPDATE");
        Task<RespuestaHttp> recalculo, apertura;
        bool esperoElRecalculo, esperoLaApertura;
        await using (retenido)
        {
            recalculo = RecalcularAsync(m, (m.P, m.Almacen));
            esperoElRecalculo = await SigueEsperandoAsync(recalculo);
            apertura = AbrirConteoAsync(m);
            esperoLaApertura = await SigueEsperandoAsync(apertura);
        }

        var recalculado = await recalculo.WaitAsync(TimeSpan.FromSeconds(60));
        var abierto = await apertura.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(esperoElRecalculo, recalculado.Texto);
        Assert.True(esperoLaApertura, "La apertura del conteo no esperó al recálculo: " + abierto.Texto);
        Assert.True(recalculado.Estado == HttpStatusCode.OK, recalculado.Texto);
        Assert.True(abierto.Estado == HttpStatusCode.Created, abierto.Texto);
        Assert.Equal(10m, await m.E.ConsultarEscalarAsync<decimal>("SELECT existencia_foto FROM inv_conteo_linea"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_87_85_el_recalculo_durante_la_apertura_de_un_conteo_la_espera_y_la_rechaza()
    {
        using var m = await PrepararAsync();
        await m.E.SerieAsync(m.Admin, "inv.conteo");
        await AlterarAsync(m, "existencia = 12");

        // La apertura se detiene en el folio, que retiene otra conexión, con el almacén tomado y la foto (errada) ya leída.
        var retenido = await RetenerAsync(m, "SELECT * FROM core_serie_folio WHERE tipo_documento = 'inv.conteo' FOR UPDATE");
        Task<RespuestaHttp> recalculo, apertura;
        bool esperoLaApertura, esperoElRecalculo;
        await using (retenido)
        {
            apertura = AbrirConteoAsync(m);
            esperoLaApertura = await SigueEsperandoAsync(apertura);
            recalculo = RecalcularAsync(m, (m.P, m.Almacen));
            esperoElRecalculo = await SigueEsperandoAsync(recalculo);
        }

        var abierto = await apertura.WaitAsync(TimeSpan.FromSeconds(60));
        var rechazado = await recalculo.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(esperoLaApertura, abierto.Texto);
        Assert.True(esperoElRecalculo, "El recálculo no esperó a la apertura del conteo: " + rechazado.Texto);
        Assert.True(abierto.Estado == HttpStatusCode.Created, abierto.Texto);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "inv.verificacion.producto_en_conteo"), (rechazado.Estado, rechazado.Codigo));
        Assert.Equal(12m, (await SaldoAsync(m)).Existencia);
        Assert.Equal((0L, 0L), await RastroAsync(m));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_88_el_recalculo_puede_dejar_disponible_negativo_y_no_crea_negativos_pendientes()
    {
        using var m = await PrepararAsync();
        await ReservarAsync(m, 6m, EscenarioInventarios.Linea("ven.pedido_linea"));

        // El libro suma menos que lo reservado (movimiento alterado a mano) y después menos que cero.
        foreach (var suma in new[] { 2m, -4m })
        {
            await m.E.EjecutarAsync(string.Create(CultureInfo.InvariantCulture, $"UPDATE inv_movimiento SET sentido = {Math.Sign(suma)}, cantidad = {Math.Abs(suma)}"));
            var linea = Assert.Single(await RecalcularBienAsync(m, (m.P, m.Almacen)));
            Assert.True(linea.GetProperty("recalculado").GetBoolean());
            Assert.True(linea.GetProperty("disponibleNegativo").GetBoolean());
            Assert.Equal((suma, 6m, 0m), await SaldoAsync(m));
        }

        Assert.Equal(0, await m.E.ContarAsync("inv_negativo_pendiente"));
        Assert.Equal(0, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'inv.saldo.bajo_minimo'"));
    }
}

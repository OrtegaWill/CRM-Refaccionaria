using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// SPEC-FIN-002 §5.2 y §12 T6 (IT-407, US-FIN-011c): aplicar el saldo a favor de un proveedor a un documento por pagar y revertir la aplicacion con autorizacion de otra persona, por HTTP y con literales
/// propios. Datos ficticios. Las carreras se prueban con el candado del proveedor retenido por otra conexion (sin suenos ni azar): quitar el candado hace fallar la espera.
/// </summary>
public sealed class SaldoFavorProveedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/fin/saldos-favor-proveedor";

    private sealed record Mundo(EscenarioDeSesion E, string Admin, string Supervisor, string Proveedor, string Motivo);

    private async Task<Mundo> PrepararAsync()
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin", PorPagarEscenario.Todos);
        var supervisor = await e.UsuarioCxpAsync("supervisor", PermisosDeFinanzas.CxpAutorizarReversa);
        var motivo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "ERR", descripcion = "Aplicacion capturada por error", tipo = "reversaPagoProveedor" });
        Assert.True(motivo.Estado == HttpStatusCode.Created, motivo.Texto);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio de Saldos");
        return new Mundo(e, admin, supervisor, proveedor, motivo.Propiedad("id")!);
    }

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static async Task<Guid> FavorAsync(Mundo m, decimal importe, string? proveedor = null)
    {
        var r = await m.E.ComoAsync(m.Admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor ?? m.Proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), importe, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor.SaldoFavorId;
    }

    private static Task<RespuestaHttp> AplicarAsync(Mundo m, Guid favor, Guid documento, decimal importe, Guid? operacion = null, string? clave = null, string? token = null)
    {
        var cuerpo = new { operacionId = operacion ?? Guid.CreateVersion7(), saldoFavorId = favor, documentoPorPagarId = documento, importe };
        return clave is null
            ? m.E.PublicarAsync($"{Ruta}/aplicar", token ?? m.Admin, cuerpo)
            : m.E.EnviarAsync(HttpMethod.Post, $"{Ruta}/aplicar", token ?? m.Admin, cuerpo, cabeceras: ("Idempotency-Key", clave));
    }

    private static Task<RespuestaHttp> RevertirAsync(Mundo m, string aplicacion, Guid? autorizacion, Guid? operacion = null, string? motivo = null, string? token = null) =>
        m.E.PublicarAsync($"{Ruta}/aplicaciones/{aplicacion}/revertir", token ?? m.Admin, new { operacionId = operacion ?? Guid.CreateVersion7(), motivoId = motivo ?? m.Motivo, autorizacionId = autorizacion });

    /// <summary>Pide la reversa (428), un supervisor aprueba y devuelve el identificador de la autorizacion aprobada.</summary>
    private static async Task<Guid> AutorizacionAsync(Mundo m, string aplicacion)
    {
        var pide = await RevertirAsync(m, aplicacion, null);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = Guid.Parse(pide.Propiedad("solicitudId")!);
        await m.E.AprobarAsync(m.Supervisor, solicitud);
        return solicitud;
    }

    private static Task<decimal> SaldoDocumentoAsync(Mundo m, Guid documento) => m.E.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_pagar WHERE id = {Gu(documento)}");

    private static Task<decimal> SaldoFavorAsync(Mundo m, Guid favor) => m.E.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_saldo_favor_proveedor WHERE id = {Gu(favor)}");

    /// <summary>BR-FIN-004: el saldo de cada saldo a favor es su importe menos su libro (la reversa resta).</summary>
    private static async Task AssertSaldosFavorIgualesAlLibroAsync(Mundo m) =>
        Assert.Equal(
            0L,
            await m.E.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM fin_saldo_favor_proveedor f WHERE f.estado = 'vigente' AND f.saldo <> f.importe - COALESCE((SELECT SUM(CASE WHEN a.compensa_a_id IS NOT NULL THEN -a.importe ELSE a.importe END) "
                + "FROM fin_saldo_favor_proveedor_aplicacion a WHERE a.saldo_favor_id = f.id), 0)"));

    [Fact(Timeout = 60_000)]
    public async Task CP_FIN_002_contrato_del_saldo_a_favor_codigos_origen_y_tipo_de_motivo()
    {
        await Task.CompletedTask;
        Assert.Equal("fin.saldo_favor_proveedor.movido", EventosDeFinanzas.SaldoFavorProveedorMovido);
        Assert.Equal(
            ["fin.por_pagar.excede_saldo", "fin.saldo_favor_proveedor.insuficiente", "fin.saldo_favor_proveedor.no_coincide", "fin.saldo_favor_proveedor.ya_registrado", "fin.saldo_favor_proveedor.ya_revertido"],
            new[]
            {
                Plataforma.Finanzas.Dominio.ErroresFinanzas.PorPagarExcedeSaldo, Plataforma.Finanzas.Dominio.ErroresFinanzas.SaldoFavorProveedorInsuficiente,
                Plataforma.Finanzas.Dominio.ErroresFinanzas.SaldoFavorProveedorNoCoincide, Plataforma.Finanzas.Dominio.ErroresFinanzas.SaldoFavorProveedorYaRegistrado,
                Plataforma.Finanzas.Dominio.ErroresFinanzas.SaldoFavorProveedorYaRevertido,
            }.Order(StringComparer.Ordinal));
        Assert.Equal("fin.saldo_favor_proveedor_aplicacion", Plataforma.Finanzas.Aplicacion.SaldosFavorProveedor.OrigenDeAplicacion);
        Assert.Equal("reversaPagoProveedor", Plataforma.Finanzas.Aplicacion.SaldosFavorProveedor.TipoDeMotivoDeReversa);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_16_aplicar_116_a_un_documento_de_1160_lo_deja_en_1044_y_el_saldo_a_favor_en_cero()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 1160m, "F-1160", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 116m);
        var operacion = Guid.CreateVersion7();

        var r = await AplicarAsync(m, favor, documento, 116m, operacion);
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(
            ["creadoEn", "documentoPorPagarId", "estado", "folioProveedor", "id", "importe", "operacionId", "proveedorId", "saldoDocumento", "saldoFavor", "saldoFavorId", "tipo"],
            r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("aplicacion", r.Propiedad("tipo"));
        Assert.Equal("vigente", r.Propiedad("estado"));
        Assert.Equal("F-1160", r.Propiedad("folioProveedor"));
        Assert.Equal(operacion.ToString(), r.Propiedad("operacionId"));
        Assert.Equal(116m, r.Cuerpo.GetProperty("importe").GetDecimal());
        Assert.Equal(1044m, r.Cuerpo.GetProperty("saldoDocumento").GetDecimal());
        Assert.Equal(0m, r.Cuerpo.GetProperty("saldoFavor").GetDecimal());
        Assert.Equal(1044m, await SaldoDocumentoAsync(m, documento));
        Assert.Equal(0m, await SaldoFavorAsync(m, favor));
        Assert.Equal("abierto", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = {Gu(documento)}"));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'saldoFavor' AND importe = 116.00"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion", "compensa_a_id IS NULL AND importe = 116.00"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_saldo_favor_proveedor' AND accion = 'aplicar'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_pagar' AND accion = 'aplicar_saldo_favor'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_favor_proveedor.movido'"));
        await e.AssertSaldosIgualesAlLibroAsync();
        await AssertSaldosFavorIgualesAlLibroAsync(m);

        var detalle = await e.ObtenerAsync($"{Ruta}/{favor}", m.Admin);
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        Assert.Equal(0m, detalle.Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(116m, detalle.Cuerpo.GetProperty("aplicado").GetDecimal());
        Assert.Equal("Proveedor Ficticio de Saldos", detalle.Cuerpo.GetProperty("proveedor").GetProperty("nombre").GetString());
        Assert.Equal(1, detalle.Cuerpo.GetProperty("aplicaciones").GetArrayLength());
        Assert.Equal(0, (await e.ObtenerAsync($"{Ruta}?conSaldo=true", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync($"{Ruta}?conSaldo=false&proveedorId={m.Proveedor}", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync($"{Ruta}?conSaldo=quiza", m.Admin)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_003_no_se_aplica_mas_que_el_saldo_a_favor_ni_que_el_saldo_del_documento_y_el_limite_exacto_si()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "A", PorPagarEscenario.Base.AddDays(5));
        var chico = await FavorAsync(m, 116m);
        var grande = await FavorAsync(m, 500m);

        var sinFavor = await AplicarAsync(m, chico, documento, 116.01m);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinFavor.Estado);
        Assert.Equal("fin.saldo_favor_proveedor.insuficiente", sinFavor.Codigo);
        Assert.Equal(116m, sinFavor.Cuerpo.GetProperty("saldo").GetDecimal());
        var sinDocumento = await AplicarAsync(m, grande, documento, 100.01m);
        Assert.Equal("fin.por_pagar.excede_saldo", sinDocumento.Codigo);
        Assert.Equal(100m, sinDocumento.Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion"));
        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor_aplicacion"));
        Assert.Equal(100m, await SaldoDocumentoAsync(m, documento));

        // Los limites exactos si se aceptan.
        Assert.Equal(HttpStatusCode.Created, (await AplicarAsync(m, grande, documento, 100m)).Estado);
        Assert.Equal(0m, await SaldoDocumentoAsync(m, documento));
        Assert.Equal("saldado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = {Gu(documento)}"));
        Assert.Equal(400m, await SaldoFavorAsync(m, grande));
        var saldado = await AplicarAsync(m, grande, documento, 1m);
        Assert.Equal("fin.por_pagar.excede_saldo", saldado.Codigo);
        Assert.Equal(0m, saldado.Cuerpo.GetProperty("saldo").GetDecimal());

        var otro = await e.DocumentoAsync(m.Admin, m.Proveedor, 116m, "B", PorPagarEscenario.Base.AddDays(6));
        Assert.Equal(HttpStatusCode.Created, (await AplicarAsync(m, chico, otro, 116m)).Estado);
        Assert.Equal(0m, await SaldoDocumentoAsync(m, otro));
        Assert.Equal(0m, await SaldoFavorAsync(m, chico));
        Assert.Equal("fin.saldo_favor_proveedor.insuficiente", (await AplicarAsync(m, chico, otro, 0.01m)).Codigo);
        await e.AssertSaldosIgualesAlLibroAsync();
        await AssertSaldosFavorIgualesAlLibroAsync(m);
    }

    [Fact(Timeout = 240_000)]
    public async Task RP_FIN_02_el_saldo_a_favor_y_el_documento_deben_ser_del_mismo_proveedor_y_de_la_sucursal_de_la_sesion()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var otroProveedor = await e.ProveedorAsync(m.Admin, "Otro Proveedor Ficticio");
        var propio = await e.DocumentoAsync(m.Admin, m.Proveedor, 500m, "P", PorPagarEscenario.Base.AddDays(5));
        var ajeno = await e.DocumentoAsync(m.Admin, otroProveedor, 500m, "X", PorPagarEscenario.Base.AddDays(5));
        var favorPropio = await FavorAsync(m, 50m);
        var favorAjeno = await FavorAsync(m, 50m, otroProveedor);

        foreach (var (favor, documento) in new[] { (favorPropio, ajeno), (favorAjeno, propio), (Guid.CreateVersion7(), propio), (favorPropio, Guid.CreateVersion7()) })
        {
            var r = await AplicarAsync(m, favor, documento, 10m);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("fin.saldo_favor_proveedor.no_coincide", r.Codigo);
        }

        // Otra sucursal: ni el documento ni el saldo a favor valen para esta sesion (DN-22).
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET sucursal_id = {Gu(EscenarioDeSesion.OtraSucursalId)} WHERE id = {Gu(propio)}");
        Assert.Equal("fin.saldo_favor_proveedor.no_coincide", (await AplicarAsync(m, favorPropio, propio, 10m)).Codigo);
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET sucursal_id = {Gu(EscenarioDeSesion.SucursalId)} WHERE id = {Gu(propio)}");
        await e.EjecutarAsync($"UPDATE fin_saldo_favor_proveedor SET sucursal_id = {Gu(EscenarioDeSesion.OtraSucursalId)} WHERE id = {Gu(favorPropio)}");
        Assert.Equal("fin.saldo_favor_proveedor.no_coincide", (await AplicarAsync(m, favorPropio, propio, 10m)).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{favorPropio}", m.Admin)).Estado);

        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion"));
        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor_aplicacion"));
        Assert.Equal(500m, await SaldoDocumentoAsync(m, propio));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_16_la_idempotencia_repite_la_respuesta_y_un_mismo_operacionId_no_aplica_dos_veces()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 1000m, "A", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 300m);
        var operacion = Guid.CreateVersion7();

        var primero = await AplicarAsync(m, favor, documento, 100m, operacion, "clave-sf-1");
        Assert.Equal(HttpStatusCode.Created, primero.Estado);
        var repetido = await AplicarAsync(m, favor, documento, 100m, operacion, "clave-sf-1");
        Assert.Equal(HttpStatusCode.Created, repetido.Estado);
        Assert.Equal(primero.Propiedad("id"), repetido.Propiedad("id"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion"));

        // Con otra clave la operacion es la misma: 409 con el registro y sin duplicar el efecto.
        var otraClave = await AplicarAsync(m, favor, documento, 100m, operacion, "clave-sf-2");
        Assert.Equal(HttpStatusCode.Conflict, otraClave.Estado);
        Assert.Equal("fin.saldo_favor_proveedor.ya_registrado", otraClave.Codigo);
        Assert.Equal(primero.Propiedad("id"), otraClave.Cuerpo.GetProperty("aplicacion").GetProperty("id").GetString());
        Assert.Equal(900m, await SaldoDocumentoAsync(m, documento));
        Assert.Equal(200m, await SaldoFavorAsync(m, favor));

        // Una operacion de otra sucursal no devuelve datos ajenos: la aplicacion deja de ser visible y la referencia ya no coincide.
        await e.EjecutarAsync($"UPDATE fin_saldo_favor_proveedor SET sucursal_id = {Gu(EscenarioDeSesion.OtraSucursalId)} WHERE id = {Gu(favor)}");
        var ajena = await AplicarAsync(m, favor, documento, 100m, operacion);
        Assert.Equal("fin.saldo_favor_proveedor.no_coincide", ajena.Codigo);
        Assert.False(ajena.Cuerpo.TryGetProperty("aplicacion", out _));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_004_permisos_aislamiento_verbos_y_ningun_campo_derivado_se_acepta()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var lector = await e.UsuarioCxpAsync("lector", PermisosDeFinanzas.CxpConsultar);
        var nadie = await e.UsuarioCxpAsync("nadie", PermisosDeFinanzas.AbonoRegistrar);
        var otra = await e.UsuarioEnLaSegundaSucursalAsync("otra", PorPagarEscenario.Todos);
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 500m, "A", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 100m);
        var aplicada = await AplicarAsync(m, favor, documento, 40m);
        var aplicacion = aplicada.Propiedad("id")!;

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Ruta, lector)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{favor}", lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await AplicarAsync(m, favor, documento, 10m, token: lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await RevertirAsync(m, aplicacion, null, token: lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta, nadie)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Ruta}/{favor}", nadie)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await AplicarAsync(m, favor, documento, 10m, token: nadie)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.EnviarAsync(HttpMethod.Get, Ruta, null)).Estado);

        foreach (var metodo in new[] { HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
        {
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(metodo, $"{Ruta}/{favor}", m.Admin, new { saldo = 0 })).Estado);
        }

        foreach (var (nombre, valor) in new (string, object)[] { ("saldo", 0), ("estado", "cancelado"), ("aplicado", 0), ("proveedorId", Guid.CreateVersion7()) })
        {
            var cuerpo = new Dictionary<string, object?> { ["operacionId"] = Guid.CreateVersion7(), ["saldoFavorId"] = favor, ["documentoPorPagarId"] = documento, ["importe"] = 10m, [nombre] = valor };
            var r = await e.PublicarAsync($"{Ruta}/aplicar", m.Admin, cuerpo);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.datos_invalidos", r.Codigo);
        }

        foreach (var importe in new[] { 0m, -1m, 10.001m })
        {
            Assert.Equal("core.datos_invalidos", (await AplicarAsync(m, favor, documento, importe)).Codigo);
        }

        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync($"{Ruta}/aplicar", m.Admin, new { importe = 10m })).Codigo);
        var ajenoEnReversa = await e.PublicarAsync($"{Ruta}/aplicaciones/{aplicacion}/revertir", m.Admin, new { operacionId = Guid.CreateVersion7(), motivoId = m.Motivo, importe = 10m });
        Assert.Equal("core.datos_invalidos", ajenoEnReversa.Codigo);
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion"));
        Assert.Equal(460m, await SaldoDocumentoAsync(m, documento));

        // Otra sucursal de la misma empresa: no ve nada y no puede operar.
        Assert.Equal(0, (await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta, otra)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{Ruta}/{favor}", otra)).Estado);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await e.DesdeLaSegundaAsync(HttpMethod.Post, $"{Ruta}/aplicaciones/{aplicacion}/revertir", otra, new { operacionId = Guid.CreateVersion7(), motivoId = m.Motivo })).Estado);
        Assert.Equal(
            "fin.saldo_favor_proveedor.no_coincide",
            (await e.DesdeLaSegundaAsync(HttpMethod.Post, $"{Ruta}/aplicar", otra, new { operacionId = Guid.CreateVersion7(), saldoFavorId = favor, documentoPorPagarId = documento, importe = 10m })).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await RevertirAsync(m, Guid.CreateVersion7().ToString(), null)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_los_saldos_a_favor_aplicaciones_y_estado_de_cuenta_de_otra_empresa_no_se_ven_ni_se_tocan()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 500m, "A", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 100m);
        var aplicacion = (await AplicarAsync(m, favor, documento, 40m)).Propiedad("id")!;

        var destino = $"SET empresa_id = {Gu(EscenarioDeSesion.OtraEmpresaId)}";
        await e.EjecutarAsync(
            "SET foreign_key_checks = 0; "
            + $"UPDATE fin_saldo_favor_proveedor_aplicacion {destino}; UPDATE fin_saldo_favor_proveedor {destino}; UPDATE fin_documento_pagar {destino}; UPDATE ter_tercero {destino} WHERE id = {Gu(m.Proveedor)}; "
            + "SET foreign_key_checks = 1");

        Assert.Equal(0, (await e.ObtenerAsync(Ruta, m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{favor}", m.Admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await RevertirAsync(m, aplicacion, null)).Estado);
        Assert.Equal("fin.saldo_favor_proveedor.no_coincide", (await AplicarAsync(m, favor, documento, 10m)).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/fin/por-pagar/estado-cuenta/{m.Proveedor}", m.Admin)).Estado);
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion"));
        Assert.Equal(460m, await SaldoDocumentoAsync(m, documento));
    }

    [Fact(Timeout = 300_000)]
    public async Task RP_FIN_04_la_reversa_exige_autorizacion_de_otra_persona_ligada_a_la_aplicacion_y_deja_todo_como_estaba()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 1160m, "F-1160", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 116m);
        var aplicada = await AplicarAsync(m, favor, documento, 116m);
        var id = aplicada.Propiedad("id")!;

        // Sin autorizacion: 428, nada cambia.
        var pide = await RevertirAsync(m, id, null);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("fin.cxp.autorizar_reversa", pide.Propiedad("accion"));
        Assert.Equal(116m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal(0m, pide.Cuerpo.GetProperty("limiteUsuario").GetDecimal());
        Assert.True(pide.Cuerpo.GetProperty("motivoRequerido").GetBoolean());
        var enLaSolicitud = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}", m.Supervisor);
        Assert.Equal("fin.saldo_favor_proveedor_aplicacion", enLaSolicitud.Propiedad("documentoTipo"));
        Assert.Equal(id, enLaSolicitud.Propiedad("documentoId"));
        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion", "compensa_a_id IS NOT NULL"));
        Assert.Equal(1044m, await SaldoDocumentoAsync(m, documento));
        var solicitud = Guid.Parse(pide.Propiedad("solicitudId")!);

        // Quien la pide no la aprueba (BR-CORE-011): sigue sin servir.
        var propia = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Admin, new { motivo = "propia" });
        Assert.NotEqual(HttpStatusCode.OK, propia.Estado);
        Assert.NotEqual(HttpStatusCode.OK, (await RevertirAsync(m, id, solicitud)).Estado);
        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion", "compensa_a_id IS NOT NULL"));

        // Un motivo de otro tipo se rechaza antes de pedir autorizacion.
        var otroMotivo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", m.Admin, new { clave = "TRF", descripcion = "Transferencia ficticia", tipo = "formaPagoProveedor" });
        Assert.Equal("core.datos_invalidos", (await RevertirAsync(m, id, null, motivo: otroMotivo.Propiedad("id"))).Codigo);

        await e.AprobarAsync(m.Supervisor, solicitud);
        var operacion = Guid.CreateVersion7();
        var ok = await RevertirAsync(m, id, solicitud, operacion);
        Assert.Equal(HttpStatusCode.OK, ok.Estado);
        Assert.Equal("revertida", ok.Propiedad("estado"));
        Assert.Equal(id, ok.Propiedad("id"));
        Assert.Equal(1160m, ok.Cuerpo.GetProperty("saldoDocumento").GetDecimal());
        Assert.Equal(116m, ok.Cuerpo.GetProperty("saldoFavor").GetDecimal());
        Assert.Equal(1160m, await SaldoDocumentoAsync(m, documento));
        Assert.Equal(116m, await SaldoFavorAsync(m, favor));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion", "compensa_a_id IS NOT NULL AND importe = 116.00"));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa' AND importe = 116.00 AND compensa_a_id IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion", $"compensa_a_id IS NOT NULL AND autorizacion_id = {Gu(solicitud)} AND motivo_id = {Gu(m.Motivo)} AND operacion_id = {Gu(operacion)}"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_saldo_favor_proveedor' AND accion = 'revertir_aplicacion'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_pagar' AND accion = 'revertir_saldo_favor'"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_favor_proveedor.movido'"));
        await e.AssertSaldosIgualesAlLibroAsync();
        await AssertSaldosFavorIgualesAlLibroAsync(m);

        // La segunda reversa (y la repetida con la misma operacion): 409 con el registro y sin nuevo efecto.
        var otra = await RevertirAsync(m, id, null);
        Assert.Equal(HttpStatusCode.Conflict, otra.Estado);
        Assert.Equal("fin.saldo_favor_proveedor.ya_revertido", otra.Codigo);
        Assert.Equal("revertida", otra.Cuerpo.GetProperty("aplicacion").GetProperty("estado").GetString());
        Assert.Equal("fin.saldo_favor_proveedor.ya_revertido", (await RevertirAsync(m, id, solicitud, operacion)).Codigo);
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion", "compensa_a_id IS NOT NULL"));

        // La fila de reversa no es una aplicacion: no se revierte.
        var reversaId = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fin_saldo_favor_proveedor_aplicacion WHERE compensa_a_id IS NOT NULL");
        Assert.Equal(HttpStatusCode.NotFound, (await RevertirAsync(m, reversaId, null)).Estado);

        // Ya revertida, el saldo vuelve a poder aplicarse y la aplicacion nueva sale en el detalle junto a la reversa.
        Assert.Equal(HttpStatusCode.Created, (await AplicarAsync(m, favor, documento, 116m)).Estado);
        var detalle = await e.ObtenerAsync($"{Ruta}/{favor}", m.Admin);
        Assert.Equal(["aplicacion", "aplicacion", "reversa"], detalle.Cuerpo.GetProperty("aplicaciones").EnumerateArray().Select(a => a.GetProperty("tipo").GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(116m, detalle.Cuerpo.GetProperty("aplicado").GetDecimal());
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_004_la_autorizacion_se_liga_a_la_aplicacion_y_a_su_importe_y_se_usa_una_sola_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 1000m, "A", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 500m);
        var a1 = (await AplicarAsync(m, favor, documento, 100m)).Propiedad("id")!;
        var a2 = (await AplicarAsync(m, favor, documento, 100m)).Propiedad("id")!;
        var a3 = (await AplicarAsync(m, favor, documento, 200m)).Propiedad("id")!;

        // Aprobada para otra aplicacion del mismo importe: solo el identificador la distingue.
        var deA2 = await AutorizacionAsync(m, a2);
        Assert.Equal("core.autorizacion.no_valida", (await RevertirAsync(m, a1, deA2)).Codigo);

        // Aprobada para esta aplicacion pero por otro importe.
        var (_, otroImporte) = await e.ConAutorizacionAsync(
            m.Admin, s => s.GetRequiredService<IAutorizaciones>().ExigirAsync(
                new PeticionDeAutorizacion(PermisosDeFinanzas.CxpAutorizarReversa, "fin.saldo_favor_proveedor_aplicacion", Guid.Parse(a1), 99.99m, UnidadDeValor.Importe, 0m, true), CancellationToken.None));
        await e.AprobarAsync(m.Supervisor, otroImporte!.SolicitudId);
        Assert.Equal("core.autorizacion.no_valida", (await RevertirAsync(m, a1, otroImporte.SolicitudId)).Codigo);
        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion", "compensa_a_id IS NOT NULL"));
        Assert.Equal(600m, await SaldoDocumentoAsync(m, documento));

        // Un solo uso: la de A2 sirve una vez para A2 y no vuelve a servir.
        Assert.Equal(HttpStatusCode.OK, (await RevertirAsync(m, a2, deA2)).Estado);
        Assert.Equal("core.autorizacion.no_valida", (await RevertirAsync(m, a3, deA2)).Codigo);

        // Un mismo operacionId no sirve para dos aplicaciones distintas.
        var operacion = Guid.CreateVersion7();
        var deA1 = await AutorizacionAsync(m, a1);
        Assert.Equal(HttpStatusCode.OK, (await RevertirAsync(m, a1, deA1, operacion)).Estado);
        var deA3 = await AutorizacionAsync(m, a3);
        Assert.Equal("core.datos_invalidos", (await RevertirAsync(m, a3, deA3, operacion)).Codigo);
        Assert.Equal("vigente", (await e.ObtenerAsync($"{Ruta}/{favor}", m.Admin)).Cuerpo.GetProperty("aplicaciones").EnumerateArray().Single(a => a.GetProperty("id").GetString() == a3).GetProperty("estado").GetString());
        await e.AssertSaldosIgualesAlLibroAsync();
        await AssertSaldosFavorIgualesAlLibroAsync(m);
    }

    [Fact(Timeout = 240_000)]
    public async Task RP_FIN_05_con_la_aplicacion_vigente_el_documento_no_se_cancela_y_tras_la_reversa_si()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var origen = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        var registrado = await e.RegistrarAsync(m.Admin, m.Proveedor, 300m, origen, "C", PorPagarEscenario.Base, PorPagarEscenario.Base.AddDays(5));
        var documento = registrado.Valor.DocumentoPorPagarId;
        var favor = await FavorAsync(m, 50m);
        var aplicacion = (await AplicarAsync(m, favor, documento, 50m)).Propiedad("id")!;

        Assert.Equal("fin.por_pagar.con_aplicaciones", (await e.CancelarAsync(m.Admin, origen)).Error!.Codigo);
        Assert.Equal(HttpStatusCode.OK, (await RevertirAsync(m, aplicacion, await AutorizacionAsync(m, aplicacion))).Estado);
        Assert.True((await e.CancelarAsync(m.Admin, origen)).EsCorrecto);
        Assert.Equal("cancelado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = {Gu(documento)}"));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    // ---- Concurrencia: el candado del proveedor, retenido por otra conexion ----

    private sealed class Retencion : IAsyncDisposable
    {
        private readonly MySqlConnection _conexion;
        private MySqlTransaction? _transaccion;

        private Retencion(MySqlConnection conexion, MySqlTransaction transaccion)
        {
            _conexion = conexion;
            _transaccion = transaccion;
        }

        public static async Task<Retencion> TomarAsync(EscenarioDeSesion e, string proveedor)
        {
            var conexion = new MySqlConnection(e.Cadena);
            await conexion.OpenAsync();
            var transaccion = await conexion.BeginTransactionAsync();
            await using var orden = new MySqlCommand(
                $"INSERT INTO fin_proveedor_candado (empresa_id, tercero_id, creado_en) SELECT id, {Gu(proveedor)}, UTC_TIMESTAMP(3) FROM core_empresa LIMIT 1 "
                + "ON DUPLICATE KEY UPDATE fin_proveedor_candado.creado_en = fin_proveedor_candado.creado_en", conexion, transaccion);
            _ = await orden.ExecuteNonQueryAsync();
            return new Retencion(conexion, transaccion);
        }

        public async Task SoltarAsync()
        {
            if (_transaccion is not null)
            {
                await _transaccion.CommitAsync();
                await _transaccion.DisposeAsync();
                _transaccion = null;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await SoltarAsync();
            await _conexion.DisposeAsync();
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIN_003_dos_aplicaciones_simultaneas_del_mismo_saldo_a_favor_se_serializan_y_una_sola_gana()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 1160m, "A", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 116m);
        Task<RespuestaHttp> a, c;
        await using (var retenido = await Retencion.TomarAsync(e, m.Proveedor))
        {
            a = Task.Run(() => AplicarAsync(m, favor, documento, 116m));
            c = Task.Run(() => AplicarAsync(m, favor, documento, 116m));
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
            Assert.False(a.IsCompleted || c.IsCompleted, "Una aplicacion termino sin esperar el candado del proveedor.");
            await retenido.SoltarAsync();
        }

        var respuestas = await Task.WhenAll(a, c).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], respuestas.Select(r => r.Estado).Order());
        Assert.Contains(respuestas, r => r.Codigo == "fin.saldo_favor_proveedor.insuficiente");
        Assert.Equal(1044m, await SaldoDocumentoAsync(m, documento));
        Assert.Equal(0m, await SaldoFavorAsync(m, favor));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion"));
        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor_proveedor", "saldo < 0"));
        await e.AssertSaldosIgualesAlLibroAsync();
        await AssertSaldosFavorIgualesAlLibroAsync(m);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIN_003_dos_saldos_a_favor_contra_el_mismo_documento_nunca_lo_dejan_negativo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "A", PorPagarEscenario.Base.AddDays(5));
        var uno = await FavorAsync(m, 60m);
        var dos = await FavorAsync(m, 60m);
        Task<RespuestaHttp> a, c;
        await using (var retenido = await Retencion.TomarAsync(e, m.Proveedor))
        {
            a = Task.Run(() => AplicarAsync(m, uno, documento, 60m));
            c = Task.Run(() => AplicarAsync(m, dos, documento, 60m));
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
            await retenido.SoltarAsync();
        }

        var respuestas = await Task.WhenAll(a, c).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], respuestas.Select(r => r.Estado).Order());
        Assert.Contains(respuestas, r => r.Codigo == "fin.por_pagar.excede_saldo");
        Assert.Equal(40m, await SaldoDocumentoAsync(m, documento));
        Assert.Equal(60m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor_proveedor"));
        await e.AssertSaldosIgualesAlLibroAsync();
        await AssertSaldosFavorIgualesAlLibroAsync(m);
    }

    [Fact(Timeout = 300_000)]
    public async Task RP_FIN_04_dos_reversas_simultaneas_de_la_misma_aplicacion_una_gana_y_la_otra_es_409()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "A", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 100m);
        var aplicacion = (await AplicarAsync(m, favor, documento, 100m)).Propiedad("id")!;
        var autorizacion = await AutorizacionAsync(m, aplicacion);
        Task<RespuestaHttp> a, c;
        await using (var retenido = await Retencion.TomarAsync(e, m.Proveedor))
        {
            a = Task.Run(() => RevertirAsync(m, aplicacion, autorizacion));
            c = Task.Run(() => RevertirAsync(m, aplicacion, autorizacion));
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
            await retenido.SoltarAsync();
        }

        var respuestas = await Task.WhenAll(a, c).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respuestas.Select(r => r.Estado).Order());
        Assert.Equal(100m, await SaldoDocumentoAsync(m, documento));
        Assert.Equal(100m, await SaldoFavorAsync(m, favor));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_proveedor_aplicacion", "compensa_a_id IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa'"));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIN_003_la_reversa_y_la_aplicacion_esperan_el_candado_del_proveedor()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var documento = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "A", PorPagarEscenario.Base.AddDays(5));
        var favor = await FavorAsync(m, 100m);
        var aplicacion = (await AplicarAsync(m, favor, documento, 50m)).Propiedad("id")!;
        var autorizacion = await AutorizacionAsync(m, aplicacion);
        Task<RespuestaHttp> reversa, otra;
        await using (var retenido = await Retencion.TomarAsync(e, m.Proveedor))
        {
            reversa = Task.Run(() => RevertirAsync(m, aplicacion, autorizacion));
            otra = Task.Run(() => AplicarAsync(m, favor, documento, 50m));
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
            Assert.False(reversa.IsCompleted || otra.IsCompleted, "Una operacion termino sin esperar el candado del proveedor.");
            await retenido.SoltarAsync();
        }

        var respuestas = await Task.WhenAll(reversa, otra).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.All(respuestas, r => Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Texto));
        await e.AssertSaldosIgualesAlLibroAsync();
        await AssertSaldosFavorIgualesAlLibroAsync(m);
    }
}

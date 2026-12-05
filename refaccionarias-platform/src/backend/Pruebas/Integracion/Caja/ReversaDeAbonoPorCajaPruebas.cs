using System.Net;
using Plataforma.Caja.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Transversales;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// Reversa de un abono por caja (IT-283; SPEC-FIN-001 §5.1 «Reversa de un abono», SPEC-VEN-003 §5.1, <c>tipo: "abono"</c>): la pantalla consulta
/// <c>GET /pos/reembolsos/pagos-reembolsables?documentoTipo=fin.abono</c> y revierte con <c>POST /pos/reembolsos</c>. FIN real, de punta a punta. Datos ficticios; literales propios (L4).
/// </summary>
public sealed class ReversaDeAbonoPorCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] PermisosDeAbonador = [.. EscenarioCaja.PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar, PermisosDeFinanzas.AbonoRegistrar];

    private sealed record Contexto(MarcoDeCobro M, string Fin, string Supervisor, string Abonador, string Cliente, string Motivo);

    /// <summary>Cliente con línea de 1,000 y una venta a crédito de 500; un abonador con turno (fondo 100) y un supervisor que autoriza la reversa.</summary>
    private static async Task<Contexto> PrepararAsync(MySqlDesechable mysql, string migraciones)
    {
        var m = await MarcoDeCobro.CrearAsync(mysql, migraciones);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        var supervisor = await e.UsuarioFinAsync("autoriza", PermisosDeFinanzas.AbonoAutorizarReversa);
        await e.SerieDeAbonosAsync(fin);
        var abonador = await e.ConPermisosAsync("abonador", PermisosDeAbonador);
        var cliente = await e.ClienteAsync(fin, "Transportes Ficticios del Valle");
        await e.LineaOkAsync(fin, cliente, 1000m, 30);
        _ = await m.TurnoAbiertoAsync(abonador, m.Caja1, 100m);
        var motivo = await e.MotivoDeReversaAsync(fin);
        var c = new Contexto(m, fin, supervisor, abonador, cliente, motivo);
        var venta = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/ventas", abonador,
            new { documentoId = EscenarioVentas.NuevoId(), clienteId = cliente, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = m.Producto, cantidad = 5m } }, totalEsperado = 500m, aCredito = true },
            "cred-" + Guid.NewGuid());
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        return c;
    }

    /// <summary>Abono de 210.37: 150 en efectivo y 60.37 con tarjeta.</summary>
    private static async Task<Guid> AbonarAsync(Contexto c)
    {
        var abonoId = Guid.CreateVersion7();
        var r = await c.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", c.Abonador,
            new { documentoTipo = "fin.abono", documentoId = abonoId, pagos = new[] { MarcoDeCobro.Pago("efectivo", 150m), MarcoDeCobro.Pago("tarjeta", 60.37m, "APR-283") }, abono = new { terceroId = c.Cliente } },
            "ab-" + Guid.NewGuid());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return abonoId;
    }

    private static Task<RespuestaHttp> PagosAsync(Contexto c, Guid abonoId, string? token = null) =>
        c.M.E.ObtenerAsync($"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=fin.abono&documentoId={abonoId}", token ?? c.Abonador);

    /// <summary>El cuerpo de la pantalla: con <c>version</c>, la del abono que se consultó (SPEC-FIN-001 §5.1; obligatoria desde IT-285).</summary>
    private static object Reversa(Contexto c, Guid abonoId, Guid operacion, IEnumerable<object> reembolsos, string? autorizacion = null, int? version = 1) =>
        new { tipo = "abono", abonoId, operacionId = operacion, motivoId = c.Motivo, observaciones = "Capturado por error", reembolsos = reembolsos.ToList(), autorizacionIds = autorizacion is null ? null : new[] { autorizacion }, version };

    private static async Task<int> VersionDelAbonoAsync(Contexto c, Guid abonoId) =>
        (await c.M.E.ObtenerAsync($"/api/v1/fin/abonos/{abonoId}", c.Abonador)).Cuerpo.GetProperty("version").GetInt32();

    private static Task<RespuestaHttp> RevertirAsync(Contexto c, object cuerpo, string? token = null) =>
        c.M.E.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", token ?? c.Abonador, cuerpo, "rev-" + Guid.NewGuid());

    private static object R(string pagoId, string forma, decimal importe, string? referencia = null) =>
        new { pagoId = Guid.CreateVersion7(), compensaAPagoId = pagoId, formaPagoId = forma, importe, referencia };

    private static async Task<decimal> SaldoDelClienteAsync(Contexto c) =>
        (await c.M.E.ObtenerAsync($"/api/v1/fin/creditos/{c.Cliente}", c.Fin)).Cuerpo.GetProperty("saldo").GetDecimal();

    [Fact(Timeout = 300_000)]
    public async Task BR_FIN_003_la_pantalla_consulta_los_pagos_del_abono_y_lo_revierte_con_autorizacion_y_el_revertido_ya_no_ofrece_dinero()
    {
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        var abonoId = await AbonarAsync(c);
        Assert.Equal(289.63m, await SaldoDelClienteAsync(c));
        var v = await VersionDelAbonoAsync(c, abonoId);

        // Contrato de la pantalla (credito/reversa-abono.ts), con literales propios.
        var pagos = await PagosAsync(c, abonoId);
        Assert.True(pagos.Estado == HttpStatusCode.OK, pagos.Texto);
        var lista = pagos.Cuerpo.GetProperty("pagos").EnumerateArray().ToList();
        Assert.Equal(2, lista.Count);
        var ef = lista.Single(p => p.GetProperty("formaPagoId").GetString() == "efectivo");
        var tar = lista.Single(p => p.GetProperty("formaPagoId").GetString() == "tarjeta");
        Assert.Equal((150m, 0m, 0m, 150m), (ef.GetProperty("importe").GetDecimal(), ef.GetProperty("cambio").GetDecimal(), ef.GetProperty("reembolsado").GetDecimal(), ef.GetProperty("reembolsable").GetDecimal()));
        Assert.Equal((60.37m, "APR-283"), (tar.GetProperty("reembolsable").GetDecimal(), tar.GetProperty("referencia").GetString()));
        Assert.True(pagos.Cuerpo.GetProperty("turnoActual").GetProperty("abierto").GetBoolean());
        Assert.DoesNotContain("esperado", pagos.Texto, StringComparison.OrdinalIgnoreCase);
        var pEf = ef.GetProperty("pagoId").GetString()!;
        var pTar = tar.GetProperty("pagoId").GetString()!;

        // Sin el permiso de abonar (aunque cobre), 403 y nada cambia.
        var soloCobra = await e.ConPermisosAsync("solocobra", [.. EscenarioCaja.PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar]);
        Assert.Equal(HttpStatusCode.Forbidden, (await RevertirAsync(c, Reversa(c, abonoId, Guid.CreateVersion7(), [R(pEf, "efectivo", 150m), R(pTar, "tarjeta", 60.37m, "D-1")], version: v), soloCobra)).Estado);

        // Sin autorización, 428 ligado a la acción, al abono y a su importe; nada se escribe.
        var operacion = Guid.CreateVersion7();
        var pide = await RevertirAsync(c, Reversa(c, abonoId, operacion, [R(pEf, "efectivo", 150m), R(pTar, "tarjeta", 60.37m, "D-1")], version: v));
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal("fin.abono.autorizar_reversa", pide.Propiedad("accion"));
        var autorizacion = pide.Propiedad("solicitudId")!;
        await e.AprobarAsync(c.Supervisor, Guid.Parse(autorizacion));
        Assert.Equal(0, await e.ContarAsync("pos_pago", "importe < 0"));

        // Es total: devolver solo una parte es 422 y no consume la autorización ni deja nada.
        var parcial = await RevertirAsync(c, Reversa(c, abonoId, operacion, [R(pEf, "efectivo", 150m)], autorizacion, v));
        Assert.True(parcial.Estado == HttpStatusCode.UnprocessableEntity, parcial.Texto);
        Assert.Equal(0, await e.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));

        var hecha = await RevertirAsync(c, Reversa(c, abonoId, operacion, [R(pEf, "efectivo", 150m), R(pTar, "tarjeta", 60.37m, "D-1")], autorizacion, v));
        Assert.True(hecha.Estado == HttpStatusCode.Created, hecha.Texto);
        Assert.Equal("abono", hecha.Propiedad("tipo"));
        Assert.Equal(abonoId.ToString(), hecha.Propiedad("documentoId"));
        Assert.Equal(210.37m, hecha.Cuerpo.GetProperty("importeAReembolsar").GetDecimal());
        var resultado = hecha.Cuerpo.GetProperty("resultado");
        Assert.Equal(("revertido", 210.37m), (resultado.GetProperty("estado").GetString(), resultado.GetProperty("importeRevertido").GetDecimal()));
        Assert.Equal(500m, resultado.GetProperty("documentosReabiertos")[0].GetProperty("saldo").GetDecimal());
        Assert.Equal(500m, await SaldoDelClienteAsync(c));
        Assert.Equal(2, await e.ContarAsync("pos_pago", "pagado_tipo = 'fin.abono' AND importe < 0 AND compensa_a_id IS NOT NULL"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'devolver'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.pago.devuelto'"));

        // Ya revertido: la pantalla no ofrece dinero y otra reversa es fin.abono.ya_revertido, sin devolver dos veces.
        var despues = await PagosAsync(c, abonoId);
        Assert.All(despues.Cuerpo.GetProperty("pagos").EnumerateArray(), p => Assert.Equal(0m, p.GetProperty("reembolsable").GetDecimal()));
        var otra = await RevertirAsync(c, Reversa(c, abonoId, Guid.CreateVersion7(), [R(pEf, "efectivo", 150m), R(pTar, "tarjeta", 60.37m, "D-2")], autorizacion, v));
        Assert.Equal("fin.abono.ya_revertido", otra.Codigo);
        var misma = await RevertirAsync(c, Reversa(c, abonoId, operacion, [R(pEf, "efectivo", 150m), R(pTar, "tarjeta", 60.37m, "D-1")], autorizacion, v));
        Assert.Equal("pos.pago.ya_registrado", misma.Codigo);
        Assert.Equal(2, await e.ContarAsync("pos_pago", "importe < 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_el_abono_de_otra_sucursal_no_se_consulta_ni_se_revierte_desde_esta()
    {
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        var abonoId = await AbonarAsync(c);
        var pagos = await PagosAsync(c, abonoId);
        var pEf = pagos.Cuerpo.GetProperty("pagos").EnumerateArray().Single(p => p.GetProperty("formaPagoId").GetString() == "efectivo").GetProperty("pagoId").GetString()!;

        // Un tipo que no es de la caja sigue siendo 422; un abono que no existe, 404.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync($"/api/v1/pos/reembolsos/pagos-reembolsables?documentoTipo=fin.otro&documentoId={abonoId}", c.Abonador)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await PagosAsync(c, Guid.CreateVersion7())).Estado);

        foreach (var tabla in new[] { "pos_abono_cobrado", "pos_pago" })
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");
        }

        Assert.Equal(HttpStatusCode.NotFound, (await PagosAsync(c, abonoId)).Estado);
        var ajena = await RevertirAsync(c, Reversa(c, abonoId, Guid.CreateVersion7(), [R(pEf, "efectivo", 150m)]));
        Assert.True(ajena.Estado == HttpStatusCode.NotFound, ajena.Texto);
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_285_la_reversa_de_abono_exige_la_version_del_abono_y_una_vieja_no_revierte()
    {
        var c = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var m = c.M;
        var e = m.E;
        var abonoId = await AbonarAsync(c);
        var lista = (await PagosAsync(c, abonoId)).Cuerpo.GetProperty("pagos").EnumerateArray().ToList();
        var pEf = lista.Single(p => p.GetProperty("formaPagoId").GetString() == "efectivo").GetProperty("pagoId").GetString()!;
        var pTar = lista.Single(p => p.GetProperty("formaPagoId").GetString() == "tarjeta").GetProperty("pagoId").GetString()!;
        object[] Todo() => [R(pEf, "efectivo", 150m), R(pTar, "tarjeta", 60.37m, "D-9")];

        // Sin versión: 422 en el campo version, antes de pedir autorización; nada se escribe.
        var sinVersion = await RevertirAsync(c, Reversa(c, abonoId, Guid.CreateVersion7(), Todo(), version: null));
        Assert.True(sinVersion.Estado == HttpStatusCode.UnprocessableEntity, sinVersion.Texto);
        Assert.Equal("core.datos_invalidos", sinVersion.Codigo);
        Assert.Contains(sinVersion.Cuerpo.GetProperty("detalle").EnumerateArray(), d => d.GetProperty("campo").GetString() == "version");
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));

        // Con una versión vieja (otra persona cambió el abono): 409 antes de pedir autorización; el abono sigue vigente, sin dinero devuelto.
        var version = await VersionDelAbonoAsync(c, abonoId);
        var operacion = Guid.CreateVersion7();
        var vieja = await RevertirAsync(c, Reversa(c, abonoId, operacion, Todo(), version: version + 7));
        Assert.True(vieja.Estado == HttpStatusCode.Conflict, vieja.Texto);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));
        Assert.Equal(0, await e.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));

        // Con la versión que dio la consulta, pide la autorización y revierte.
        var pide = await RevertirAsync(c, Reversa(c, abonoId, operacion, Todo(), version: version));
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var autorizacion = pide.Propiedad("solicitudId")!;
        await e.AprobarAsync(c.Supervisor, Guid.Parse(autorizacion));
        var hecha = await RevertirAsync(c, Reversa(c, abonoId, operacion, Todo(), autorizacion, version));
        Assert.True(hecha.Estado == HttpStatusCode.Created, hecha.Texto);
        Assert.Equal(2, await e.ContarAsync("pos_pago", "importe < 0"));
    }
}

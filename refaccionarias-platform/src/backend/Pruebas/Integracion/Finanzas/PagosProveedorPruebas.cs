using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Dominio;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// SPEC-FIN-002 §5.2 (IT-401, US-FIN-011b): pagos a proveedores, su aplicacion a documentos y la reversa autorizada, por HTTP y con literales propios. Datos ficticios.
/// Las carreras se prueban con el candado del proveedor retenido por otra conexion (sin suenos ni azar): quitar el candado hace fallar la espera.
/// </summary>
public sealed class PagosProveedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/fin/pagos-proveedor";

    private sealed record Mundo(EscenarioDeSesion E, string Admin, string Supervisor, string Proveedor, string Forma, string Motivo);

    private async Task<Mundo> PrepararAsync(string[]? permisosAdmin = null)
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin", permisosAdmin ?? PorPagarEscenario.Todos);
        var supervisor = await e.UsuarioCxpAsync("supervisor", PermisosDeFinanzas.CxpAutorizarReversa);
        await e.SerieAsync(admin, "fin.pago_proveedor");
        var forma = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "TRF", descripcion = "Transferencia ficticia", tipo = "formaPagoProveedor" });
        Assert.True(forma.Estado == HttpStatusCode.Created, forma.Texto);
        var motivo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "ERR", descripcion = "Pago capturado por error", tipo = "reversaPagoProveedor" });
        Assert.True(motivo.Estado == HttpStatusCode.Created, motivo.Texto);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio de Pagos");
        return new Mundo(e, admin, supervisor, proveedor, forma.Propiedad("id")!, motivo.Propiedad("id")!);
    }

    private static Task<RespuestaHttp> PagarAsync(Mundo m, decimal importe, object[]? aplicaciones = null, Guid? pagoId = null, string? proveedor = null, string? clave = null, string? token = null)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["pagoId"] = pagoId ?? Guid.CreateVersion7(),
            ["proveedorId"] = proveedor ?? m.Proveedor,
            ["formaPagoId"] = m.Forma,
            ["referencia"] = "REF-ficticia-1",
            ["importe"] = importe,
        };
        if (aplicaciones is not null)
        {
            cuerpo["aplicaciones"] = aplicaciones;
        }

        return clave is null ? m.E.PublicarAsync(Ruta, token ?? m.Admin, cuerpo) : m.E.EnviarAsync(HttpMethod.Post, Ruta, token ?? m.Admin, cuerpo, cabeceras: ("Idempotency-Key", clave));
    }

    private static string Gu(string id) => $"UUID_TO_BIN('{id}')";

    private static Task<decimal> SaldoAsync(Mundo m, Guid documento) => m.E.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_pagar WHERE id = {Gu(documento.ToString())}");

    private static Task<RespuestaHttp> RevertirAsync(Mundo m, string pago, int version, Guid? autorizacion, Guid? operacion = null, string? motivo = null, string? token = null) =>
        m.E.PublicarAsync($"{Ruta}/{pago}/revertir", token ?? m.Admin, new { operacionId = operacion ?? Guid.CreateVersion7(), motivoId = motivo ?? m.Motivo, version, autorizacionId = autorizacion });

    /// <summary>Pide la reversa (428), un supervisor aprueba y devuelve el identificador de la autorizacion aprobada.</summary>
    private static async Task<Guid> AutorizacionAsync(Mundo m, string pago, int version)
    {
        var pide = await RevertirAsync(m, pago, version, null);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = Guid.Parse(pide.Propiedad("solicitudId")!);
        await m.E.AprobarAsync(m.Supervisor, solicitud);
        return solicitud;
    }

    [Fact(Timeout = 60_000)]
    public async Task CP_FIN_002_contrato_de_pagos_codigos_eventos_serie_y_tipos_de_motivo()
    {
        await Task.CompletedTask;
        Assert.Equal("fin.pago_proveedor.registrado", EventosDeFinanzas.PagoProveedorRegistrado);
        Assert.Equal("fin.pago_proveedor.revertido", EventosDeFinanzas.PagoProveedorRevertido);
        Assert.Equal(
            ["fin.pago_proveedor.documento_no_es_del_proveedor", "fin.pago_proveedor.excede_adeudo", "fin.pago_proveedor.excede_saldo", "fin.pago_proveedor.forma_no_valida",
                "fin.pago_proveedor.proveedor_no_valido", "fin.pago_proveedor.sin_adeudo", "fin.pago_proveedor.ya_registrado", "fin.pago_proveedor.ya_revertido"],
            new[]
            {
                Plataforma.Finanzas.Dominio.ErroresFinanzas.PagoProveedorDocumentoNoEsDelProveedor, Plataforma.Finanzas.Dominio.ErroresFinanzas.PagoProveedorExcedeAdeudo,
                Plataforma.Finanzas.Dominio.ErroresFinanzas.PagoProveedorExcedeSaldo, Plataforma.Finanzas.Dominio.ErroresFinanzas.PagoProveedorFormaNoValida,
                Plataforma.Finanzas.Dominio.ErroresFinanzas.PagoProveedorProveedorNoValido, Plataforma.Finanzas.Dominio.ErroresFinanzas.PagoProveedorSinAdeudo,
                Plataforma.Finanzas.Dominio.ErroresFinanzas.PagoProveedorYaRegistrado, Plataforma.Finanzas.Dominio.ErroresFinanzas.PagoProveedorYaRevertido,
            }.Order(StringComparer.Ordinal));
        Assert.Equal('L', SeriesDeFolio.LetraDe("fin.pago_proveedor"));
        Assert.Equal(SeriesDeFolio.Catalogo.Count, SeriesDeFolio.Catalogo.Select(c => c.Letra).Distinct().Count());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_13_sin_aplicaciones_el_pago_va_del_mas_antiguo_al_mas_reciente_por_vencimiento_fecha_e_id()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var b = PorPagarEscenario.Base;
        var tardio = await e.DocumentoAsync(m.Admin, m.Proveedor, 300m, "T", b.AddDays(20));
        var medio = await e.DocumentoAsync(m.Admin, m.Proveedor, 200m, "M", b.AddDays(10));
        // Mismo vencimiento: gana el de fecha de documento anterior, aunque se haya capturado despues.
        var nuevoMismoVence = (await e.RegistrarAsync(m.Admin, m.Proveedor, 100m, folio: "N", fecha: b, vence: b.AddDays(5))).Valor.DocumentoPorPagarId;
        var viejoMismoVence = (await e.RegistrarAsync(m.Admin, m.Proveedor, 50m, folio: "V", fecha: b.AddDays(-1), vence: b.AddDays(5))).Valor.DocumentoPorPagarId;

        var r = await PagarAsync(m, 260.50m);
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Matches(@"^PA-0*1$", r.Propiedad("folio")!);
        Assert.Equal(["aplicaciones", "creadoEn", "estado", "fechaPago", "folio", "formaPago", "id", "importe", "observaciones", "proveedor", "proveedorId", "referencia", "revertidoEn", "saldoProveedor", "sucursalId", "version"], r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("vigente", r.Propiedad("estado"));
        Assert.Equal(260.50m, r.Cuerpo.GetProperty("importe").GetDecimal());
        Assert.Equal("Transferencia ficticia", r.Cuerpo.GetProperty("formaPago").GetProperty("descripcion").GetString());
        var aplicaciones = r.Cuerpo.GetProperty("aplicaciones").EnumerateArray().ToList();
        Assert.Equal(["V", "N", "M"], aplicaciones.Select(a => a.GetProperty("folioProveedor").GetString()));
        Assert.Equal([50m, 100m, 110.50m], aplicaciones.Select(a => a.GetProperty("importe").GetDecimal()));
        Assert.Equal([0m, 0m, 89.50m], aplicaciones.Select(a => a.GetProperty("saldoDespues").GetDecimal()));
        Assert.Equal(300m + 89.50m, r.Cuerpo.GetProperty("saldoProveedor").GetDecimal());
        Assert.Equal(0m, await SaldoAsync(m, viejoMismoVence));
        Assert.Equal(0m, await SaldoAsync(m, nuevoMismoVence));
        Assert.Equal(89.50m, await SaldoAsync(m, medio));
        Assert.Equal(300m, await SaldoAsync(m, tardio));
        Assert.Equal("saldado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = {Gu(viejoMismoVence.ToString())}"));
        Assert.Equal("abierto", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = {Gu(medio.ToString())}"));
        Assert.Equal(3, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'pago'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_pago_proveedor' AND accion = 'crear'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.pago_proveedor.registrado'"));
        await e.AssertSaldosIgualesAlLibroAsync();

        var detalle = await e.ObtenerAsync($"{Ruta}/{r.Propiedad("id")}", m.Admin);
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        Assert.Equal(3, detalle.Cuerpo.GetProperty("aplicaciones").GetArrayLength());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_003_un_pago_no_excede_lo_que_se_debe_y_el_limite_exacto_si_se_acepta()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "A", PorPagarEscenario.Base.AddDays(5));
        var otro = await e.DocumentoAsync(m.Admin, m.Proveedor, 50.25m, "B", PorPagarEscenario.Base.AddDays(6));

        var excede = await PagarAsync(m, 150.26m);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, excede.Estado);
        Assert.Equal("fin.pago_proveedor.excede_adeudo", excede.Codigo);
        Assert.Equal(150.25m, excede.Cuerpo.GetProperty("adeudo").GetDecimal());
        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor"));
        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor_aplicacion"));
        Assert.Equal(100m, await SaldoAsync(m, doc));

        var exacto = await PagarAsync(m, 150.25m);
        Assert.Equal(HttpStatusCode.Created, exacto.Estado);
        Assert.Equal(0m, await SaldoAsync(m, doc));
        Assert.Equal(0m, await SaldoAsync(m, otro));
        Assert.Equal(0m, exacto.Cuerpo.GetProperty("saldoProveedor").GetDecimal());

        var sinDeuda = await PagarAsync(m, 1m);
        Assert.Equal("fin.pago_proveedor.sin_adeudo", sinDeuda.Codigo);
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor"));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_003_con_aplicaciones_se_aplica_exactamente_lo_indicado_y_lo_demas_se_rechaza_sin_guardar()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var b = PorPagarEscenario.Base;
        var uno = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "U", b.AddDays(5));
        var dos = await e.DocumentoAsync(m.Admin, m.Proveedor, 200m, "D", b.AddDays(6));
        var otroProveedor = await e.ProveedorAsync(m.Admin, "Otro Proveedor Ficticio");
        var ajeno = await e.DocumentoAsync(m.Admin, otroProveedor, 80m, "X", b.AddDays(5));

        foreach (var (cuerpo, codigo) in new (object[] Aplicaciones, string Codigo)[]
        {
            ([new { documentoPorPagarId = uno, importe = 60m }], "core.datos_invalidos"),
            ([new { documentoPorPagarId = uno, importe = 100m }, new { documentoPorPagarId = uno, importe = 0.01m }], "core.datos_invalidos"),
            ([new { documentoPorPagarId = uno, importe = -10m }, new { documentoPorPagarId = dos, importe = 110m }], "core.datos_invalidos"),
            ([new { documentoPorPagarId = uno, importe = 100.01m }, new { documentoPorPagarId = dos, importe = 0m }], "core.datos_invalidos"),
            ([new { documentoPorPagarId = ajeno, importe = 100m }], "fin.pago_proveedor.documento_no_es_del_proveedor"),
            ([new { documentoPorPagarId = Guid.CreateVersion7(), importe = 100m }], "fin.pago_proveedor.documento_no_es_del_proveedor"),
        })
        {
            var r = await PagarAsync(m, 100m, cuerpo);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal(codigo, r.Codigo);
        }

        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor"));
        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor_aplicacion"));

        // Solo lo indicado, aunque el otro sea mas antiguo.
        var ok = await PagarAsync(m, 110m, [new { documentoPorPagarId = dos, importe = 110m }]);
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal(100m, await SaldoAsync(m, uno));
        Assert.Equal(90m, await SaldoAsync(m, dos));
        Assert.Equal(80m, await SaldoAsync(m, ajeno));

        // Un documento al que ya se pago todo: el saldo bajo.
        var bajo = await PagarAsync(m, 91m, [new { documentoPorPagarId = dos, importe = 91m }]);
        Assert.Equal("fin.pago_proveedor.excede_saldo", bajo.Codigo);
        Assert.Equal(90m, bajo.Cuerpo.GetProperty("saldo").GetDecimal());
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_004_validaciones_proveedor_forma_fecha_y_ningun_campo_derivado_se_acepta()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        _ = await e.DocumentoAsync(m.Admin, m.Proveedor, 500m, "A", PorPagarEscenario.Base.AddDays(5));
        var cliente = await e.ClienteAsync(m.Admin, "Solo Cliente Ficticio de Pagos");
        var motivoReversa = m.Motivo;

        foreach (var importe in new[] { 0m, -1m, 10.001m })
        {
            Assert.Equal("core.datos_invalidos", (await PagarAsync(m, importe)).Codigo);
        }

        Assert.Equal("fin.pago_proveedor.proveedor_no_valido", (await PagarAsync(m, 10m, proveedor: cliente)).Codigo);
        Assert.Equal("fin.pago_proveedor.proveedor_no_valido", (await PagarAsync(m, 10m, proveedor: Guid.CreateVersion7().ToString())).Codigo);
        var otraForma = await e.PublicarAsync(Ruta, m.Admin, new { pagoId = Guid.CreateVersion7(), proveedorId = m.Proveedor, formaPagoId = motivoReversa, importe = 10m });
        Assert.Equal("fin.pago_proveedor.forma_no_valida", otraForma.Codigo);
        var futura = await e.PublicarAsync(Ruta, m.Admin, new { pagoId = Guid.CreateVersion7(), proveedorId = m.Proveedor, formaPagoId = m.Forma, importe = 10m, fechaPago = "2999-01-01" });
        Assert.Equal("core.datos_invalidos", futura.Codigo);
        foreach (var ajeno in new object[] { new { saldo = 0 }, new { saldoProveedor = 0 }, new { folio = "X-1" }, new { estado = "revertido" } })
        {
            var dic = System.Text.Json.JsonSerializer.SerializeToElement(ajeno).EnumerateObject().First();
            var cuerpo = new Dictionary<string, object?> { ["pagoId"] = Guid.CreateVersion7(), ["proveedorId"] = m.Proveedor, ["formaPagoId"] = m.Forma, ["importe"] = 10m, [dic.Name] = dic.Value };
            var r = await e.PublicarAsync(Ruta, m.Admin, cuerpo);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.datos_invalidos", r.Codigo);
        }

        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor"));
        foreach (var metodo in new[] { HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
        {
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(metodo, $"{Ruta}/{Guid.CreateVersion7()}", m.Admin, new { saldo = 0 })).Estado);
        }

        var hoy = await e.PublicarAsync(Ruta, m.Admin, new { pagoId = Guid.CreateVersion7(), proveedorId = m.Proveedor, formaPagoId = m.Forma, importe = 10m, fechaPago = "2026-01-05", observaciones = "Anterior a hoy" });
        Assert.Equal(HttpStatusCode.Created, hoy.Estado);
        Assert.Equal("2026-01-05", hoy.Propiedad("fechaPago"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_14_la_idempotencia_incluye_el_importe_y_el_mismo_pago_no_se_registra_dos_veces()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 1000m, "A", PorPagarEscenario.Base.AddDays(5));
        var pago = Guid.CreateVersion7();

        var primero = await PagarAsync(m, 300m, pagoId: pago, clave: "clave-pago-1");
        Assert.Equal(HttpStatusCode.Created, primero.Estado);
        var repetido = await PagarAsync(m, 300m, pagoId: pago, clave: "clave-pago-1");
        Assert.Equal(HttpStatusCode.Created, repetido.Estado);
        Assert.Equal(primero.Propiedad("id"), repetido.Propiedad("id"));
        Assert.Equal(primero.Propiedad("folio"), repetido.Propiedad("folio"));

        // La misma clave con otro importe no se toma por la misma operacion.
        var otroImporte = await PagarAsync(m, 301m, pagoId: pago, clave: "clave-pago-1");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, otroImporte.Estado);
        Assert.Equal("core.idempotencia.cuerpo_distinto", otroImporte.Codigo);

        // El mismo pagoId con una clave nueva (y aun con otro importe): 409 con el registro original.
        var conOtraClave = await PagarAsync(m, 301m, pagoId: pago, clave: "clave-pago-2");
        Assert.Equal(HttpStatusCode.Conflict, conOtraClave.Estado);
        Assert.Equal("fin.pago_proveedor.ya_registrado", conOtraClave.Codigo);
        Assert.Equal(300m, conOtraClave.Cuerpo.GetProperty("pago").GetProperty("importe").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor"));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.pago_proveedor.registrado'"));
        Assert.Equal(700m, await SaldoAsync(m, doc));

        // La respuesta perdida se recupera con GET (SPEC-FIN-002 §8).
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{pago}", m.Admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{Guid.CreateVersion7()}", m.Admin)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_permiso_sucursal_y_listado_filtran_y_no_muestran_lo_ajeno()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var sinPermiso = await e.UsuarioCxpAsync("lector", PermisosDeFinanzas.CxpConsultar);
        var otra = await e.UsuarioEnLaSegundaSucursalAsync("otra", PorPagarEscenario.Todos);
        var b = PorPagarEscenario.Base;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 400m, "A", b.AddDays(5));
        var otroProveedor = await e.ProveedorAsync(m.Admin, "Segundo Proveedor Ficticio");
        _ = await e.DocumentoAsync(m.Admin, otroProveedor, 90m, "B", b.AddDays(5));
        var uno = await PagarAsync(m, 100m);
        var dos = await PagarAsync(m, 40m, proveedor: otroProveedor);
        Assert.Equal(HttpStatusCode.Created, uno.Estado);
        Assert.Equal(HttpStatusCode.Created, dos.Estado);

        Assert.Equal(HttpStatusCode.Forbidden, (await PagarAsync(m, 10m, token: sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta, sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await RevertirAsync(m, uno.Propiedad("id")!, 1, null, token: sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.EnviarAsync(HttpMethod.Get, Ruta, null)).Estado);

        var lista = await e.ObtenerAsync(Ruta, m.Admin);
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync($"{Ruta}?proveedorId={m.Proveedor}", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync($"{Ruta}?desde=2026-01-01&hasta=2999-01-01", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync($"{Ruta}?desde=2999-01-01", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync($"{Ruta}?folio={uno.Propiedad("folio")}", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync($"{Ruta}?desde=ayer", m.Admin)).Estado);

        Assert.Equal(0, (await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta, otra)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{Ruta}/{uno.Propiedad("id")}", otra)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Post, $"{Ruta}/{uno.Propiedad("id")}/revertir", otra, new { operacionId = Guid.CreateVersion7(), motivoId = m.Motivo, version = 1 })).Estado);
        // La segunda sucursal tiene su serie: lo que sigue muere por la regla y no por falta de folio.
        var serie = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/core/series", otra, new { tipoDocumento = "fin.pago_proveedor", prefijo = "PB-", siguiente = 1, longitud = 5 });
        Assert.Equal(HttpStatusCode.Created, serie.Estado);
        // Un pagoId de otra sucursal no se revela: la segunda no recibe el pago de la primera con un 409.
        var ajeno = await e.DesdeLaSegundaAsync(HttpMethod.Post, Ruta, otra, new { pagoId = uno.Propiedad("id"), proveedorId = m.Proveedor, formaPagoId = m.Forma, importe = 100m });
        Assert.Equal("fin.pago_proveedor.sin_adeudo", ajeno.Codigo);
        Assert.False(ajeno.Cuerpo.TryGetProperty("pago", out _));
        Assert.Equal(2, await e.ContarAsync("fin_pago_proveedor"));
        // DN-22: un documento de la primera sucursal no se paga desde la segunda.
        var desdeOtra = await e.DesdeLaSegundaAsync(
            HttpMethod.Post, Ruta, otra, new { pagoId = Guid.CreateVersion7(), proveedorId = m.Proveedor, formaPagoId = m.Forma, importe = 10m, aplicaciones = new[] { new { documentoPorPagarId = doc, importe = 10m } } });
        Assert.Equal("fin.pago_proveedor.documento_no_es_del_proveedor", desdeOtra.Codigo);
        Assert.Equal(300m, await SaldoAsync(m, doc));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V1B_15_la_reversa_exige_autorizacion_de_otra_persona_compensa_cada_aplicacion_y_deja_bitacora_y_evento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var b = PorPagarEscenario.Base;
        var uno = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "U", b.AddDays(5));
        var dos = await e.DocumentoAsync(m.Admin, m.Proveedor, 200m, "D", b.AddDays(6));
        var pago = await PagarAsync(m, 150.40m);
        var id = pago.Propiedad("id")!;
        Assert.Equal(0m, await SaldoAsync(m, uno));
        Assert.Equal(149.60m, await SaldoAsync(m, dos));

        // Sin autorizacion: 428, nada cambia.
        var pide = await RevertirAsync(m, id, 1, null);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("fin.cxp.autorizar_reversa", pide.Propiedad("accion"));
        Assert.Equal(150.40m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.True(pide.Cuerpo.GetProperty("motivoRequerido").GetBoolean());
        var enLaSolicitud = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}", m.Supervisor);
        Assert.Equal("fin.pago_proveedor", enLaSolicitud.Propiedad("documentoTipo"));
        Assert.Equal(id, enLaSolicitud.Propiedad("documentoId"));
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_pago_proveedor WHERE id = {Gu(id)}"));
        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa'"));
        var solicitud = Guid.Parse(pide.Propiedad("solicitudId")!);

        // Quien la pide no la aprueba (BR-CORE-011): sigue sin servir.
        var propia = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Admin, new { motivo = "propia" });
        Assert.NotEqual(HttpStatusCode.OK, propia.Estado);
        var sinAprobar = await RevertirAsync(m, id, 1, solicitud);
        Assert.NotEqual(HttpStatusCode.OK, sinAprobar.Estado);
        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa'"));

        await e.AprobarAsync(m.Supervisor, solicitud);
        var operacion = Guid.CreateVersion7();
        var ok = await RevertirAsync(m, id, 1, solicitud, operacion);
        Assert.Equal(HttpStatusCode.OK, ok.Estado);
        Assert.Equal("revertido", ok.Propiedad("estado"));
        Assert.Equal(100m, await SaldoAsync(m, uno));
        Assert.Equal(200m, await SaldoAsync(m, dos));
        Assert.Equal("abierto", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = {Gu(uno.ToString())}"));
        Assert.Equal(2, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa' AND compensa_a_id IS NOT NULL"));
        Assert.Equal(2, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa' AND importe IN (100, 50.40)"));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor", $"estado = 'revertido' AND reversa_operacion_id = {Gu(operacion.ToString())} AND reversa_autorizacion_id = {Gu(solicitud.ToString())} AND version = 2"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'fin_pago_proveedor' AND accion = 'revertir' AND autorizacion_id = {Gu(solicitud.ToString())}"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.pago_proveedor.revertido'"));
        await e.AssertSaldosIgualesAlLibroAsync();

        // Ya revertido: 409 con el registro; una segunda reversa no escribe nada.
        var otra = await RevertirAsync(m, id, 2, null);
        Assert.Equal(HttpStatusCode.Conflict, otra.Estado);
        Assert.Equal("fin.pago_proveedor.ya_revertido", otra.Codigo);
        Assert.Equal("revertido", otra.Cuerpo.GetProperty("pago").GetProperty("estado").GetString());
        Assert.Equal(2, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa'"));

        // Con el pago revertido el documento vuelve a poder cancelarse solo cuando no tiene aplicaciones vigentes y el saldo se paga de nuevo sin exceder.
        Assert.Equal(HttpStatusCode.Created, (await PagarAsync(m, 300m)).Estado);
        Assert.Equal(0m, await SaldoAsync(m, uno) + await SaldoAsync(m, dos));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_004_la_autorizacion_se_liga_al_pago_y_a_su_importe_y_los_demas_datos_se_validan_antes()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 1000m, "A", PorPagarEscenario.Base.AddDays(5));
        var p1 = (await PagarAsync(m, 100m)).Propiedad("id")!;
        var p2 = (await PagarAsync(m, 200m)).Propiedad("id")!;

        // Aprobada para otro pago.
        var deP2 = await AutorizacionAsync(m, p2, 1);
        var cruzada = await RevertirAsync(m, p1, 1, deP2);
        Assert.Equal("core.autorizacion.no_valida", cruzada.Codigo);

        // Aprobada para otro pago del mismo importe: solo el identificador del pago la distingue.
        var p4 = (await PagarAsync(m, 100m)).Propiedad("id")!;
        var deP4 = await AutorizacionAsync(m, p4, 1);
        Assert.Equal("core.autorizacion.no_valida", (await RevertirAsync(m, p1, 1, deP4)).Codigo);

        // Aprobada para este pago pero por otro importe.
        var (_, otroImporte) = await e.ConAutorizacionAsync(
            m.Admin, s => s.GetRequiredService<Plataforma.Core.Contratos.IAutorizaciones>().ExigirAsync(
                new Plataforma.Core.Contratos.PeticionDeAutorizacion(PermisosDeFinanzas.CxpAutorizarReversa, "fin.pago_proveedor", Guid.Parse(p1), 99.99m, Plataforma.Core.Contratos.UnidadDeValor.Importe, 0m, true), CancellationToken.None));
        await e.AprobarAsync(m.Supervisor, otroImporte!.SolicitudId);
        Assert.Equal("core.autorizacion.no_valida", (await RevertirAsync(m, p1, 1, otroImporte.SolicitudId)).Codigo);

        Assert.Equal(0, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa'"));
        Assert.Equal(600m, await SaldoAsync(m, doc));

        // Un solo uso: la de P2 sirve una vez para P2 y no vuelve a servir.
        Assert.Equal(HttpStatusCode.OK, (await RevertirAsync(m, p2, 1, deP2)).Estado);
        var p3 = (await PagarAsync(m, 200m)).Propiedad("id")!;
        Assert.Equal("core.autorizacion.no_valida", (await RevertirAsync(m, p3, 1, deP2)).Codigo);

        // Datos que se validan antes de pedir autorizacion: version vieja, motivo de otro tipo, campos que faltan.
        var antes = await e.ContarAsync("core_autorizacion");
        Assert.Equal(HttpStatusCode.Conflict, (await RevertirAsync(m, p1, 9, null)).Estado);
        Assert.Equal("core.datos_invalidos", (await RevertirAsync(m, p1, 1, null, motivo: m.Forma)).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync($"{Ruta}/{p1}/revertir", m.Admin, new { motivoId = m.Motivo, version = 1 })).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync($"{Ruta}/{p1}/revertir", m.Admin, new { operacionId = Guid.CreateVersion7(), motivoId = m.Motivo, version = 1, importe = 10m })).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await RevertirAsync(m, Guid.CreateVersion7().ToString(), 1, null)).Estado);
        Assert.Equal(antes, await e.ContarAsync("core_autorizacion"));

        // Un mismo operacionId no sirve para dos pagos distintos.
        var operacion = Guid.CreateVersion7();
        var deP1 = await AutorizacionAsync(m, p1, 1);
        Assert.Equal(HttpStatusCode.OK, (await RevertirAsync(m, p1, 1, deP1, operacion)).Estado);
        var deP3 = await AutorizacionAsync(m, p3, 1);
        Assert.Equal("core.datos_invalidos", (await RevertirAsync(m, p3, 1, deP3, operacion)).Codigo);
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_pago_proveedor WHERE id = {Gu(p3)}"));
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
    public async Task AC_V1B_16_dos_pagos_simultaneos_al_mismo_documento_se_serializan_en_el_candado_y_el_saldo_nunca_es_negativo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "A", PorPagarEscenario.Base.AddDays(5));
        Task<RespuestaHttp> a, c;
        await using (var retenido = await Retencion.TomarAsync(e, m.Proveedor))
        {
            a = Task.Run(() => PagarAsync(m, 60m, [new { documentoPorPagarId = doc, importe = 60m }]));
            c = Task.Run(() => PagarAsync(m, 60m));
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
            Assert.False(a.IsCompleted || c.IsCompleted, "Un pago termino sin esperar el candado del proveedor.");
            await retenido.SoltarAsync();
        }

        var respuestas = await Task.WhenAll(a, c).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], respuestas.Select(r => r.Estado).Order());
        Assert.Contains(respuestas.Select(r => r.Codigo), codigo => codigo is "fin.pago_proveedor.excede_adeudo" or "fin.pago_proveedor.excede_saldo");
        Assert.Equal(40m, await SaldoAsync(m, doc));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor"));
        Assert.Equal(0, await e.ContarAsync("fin_documento_pagar", "saldo < 0"));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V1B_16_la_reversa_tambien_espera_el_candado_del_proveedor()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        _ = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "A", PorPagarEscenario.Base.AddDays(5));
        var pago = (await PagarAsync(m, 100m)).Propiedad("id")!;
        var autorizacion = await AutorizacionAsync(m, pago, 1);
        Task<RespuestaHttp> reversa;
        await using (var retenido = await Retencion.TomarAsync(e, m.Proveedor))
        {
            reversa = Task.Run(() => RevertirAsync(m, pago, 1, autorizacion));
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 1);
            Assert.False(reversa.IsCompleted, "La reversa termino sin esperar el candado del proveedor.");
            await retenido.SoltarAsync();
        }

        Assert.Equal(HttpStatusCode.OK, (await reversa.WaitAsync(TimeSpan.FromSeconds(60))).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_V1B_16_dos_reversas_simultaneas_del_mismo_pago_una_gana_y_la_otra_es_409()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 100m, "A", PorPagarEscenario.Base.AddDays(5));
        var pago = (await PagarAsync(m, 100m)).Propiedad("id")!;
        var autorizacion = await AutorizacionAsync(m, pago, 1);
        Task<RespuestaHttp> a, c;
        await using (var retenido = await Retencion.TomarAsync(e, m.Proveedor))
        {
            a = Task.Run(() => RevertirAsync(m, pago, 1, autorizacion));
            c = Task.Run(() => RevertirAsync(m, pago, 1, autorizacion));
            await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 2);
            await retenido.SoltarAsync();
        }

        var respuestas = await Task.WhenAll(a, c).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respuestas.Select(r => r.Estado).Order());
        Assert.Equal(100m, await SaldoAsync(m, doc));
        Assert.Equal(1, await e.ContarAsync("fin_pago_proveedor_aplicacion", "tipo = 'reversa'"));
        await e.AssertSaldosIgualesAlLibroAsync();
    }
}

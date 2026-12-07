using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// IT-408 (C4), SPEC-COM-002 §5.4, FR-FIN-007, US-COM-017, AC-V1B-09 y 10, RP-COM-04 a 06. Permisos, rutas, errores, eventos y estados son literales propios (L4). Los importes y la tolerancia de 10.00 son de ejemplo
/// de la prueba: la tolerancia real es un dato del negocio que sigue pendiente (DN-11). Datos ficticios.
/// </summary>
public sealed class DocumentosProveedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(MarcoDeCompras C, string Administrativo, string SinCosto, string Autoriza, string SinPermiso, string MotivoCancelar)
    {
        public EscenarioDeSesion E => C.E;
    }

    private async Task<Marco> MarcoAsync()
    {
        var c = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        _ = await e.CrearUsuarioConRolAsync("administrativo", [PermisosDeCompras.DocumentoProveedorRegistrar, PermisosDeCatalogo.CostoConsultar]);
        _ = await e.CrearUsuarioConRolAsync("sincosto", [PermisosDeCompras.DocumentoProveedorRegistrar]);
        _ = await e.CrearUsuarioConRolAsync("autorizadif", [PermisosDeCompras.DocumentoProveedorAutorizarDiferencia]);
        _ = await e.CrearUsuarioConRolAsync("sinpermiso", [PermisosDeCompras.CompraRegistrar]);
        var motivo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", c.Admin, new { clave = "CDP", descripcion = "Motivo de cancelación", tipo = "cancelacionDocumentoProveedor" });
        Assert.True(motivo.Estado == HttpStatusCode.Created, motivo.Texto);
        return new Marco(c, await e.TokenDeAsync("administrativo"), await e.TokenDeAsync("sincosto"), await e.TokenDeAsync("autorizadif"), await e.TokenDeAsync("sinpermiso"), motivo.Propiedad("id")!);
    }

    private static object Factura(Guid id, string proveedor, string folio, decimal subtotal, decimal impuestos, string[] recepciones, string? autorizacion = null, string vence = "2026-02-09") =>
        new
        {
            documentoId = id,
            tipo = "factura",
            proveedorId = proveedor,
            folioProveedor = folio,
            fechaDocumento = "2026-01-10",
            vence,
            subtotal,
            impuestos,
            origenes = recepciones.Select(r => new { tipo = "com.recepcion", id = r }).ToArray(),
            autorizacionId = autorizacion,
        };

    private static object NotaDeCredito(Guid id, string proveedor, string folio, decimal subtotal, decimal impuestos, string[] devoluciones, string? autorizacion = null) =>
        new
        {
            documentoId = id,
            tipo = "notaCredito",
            proveedorId = proveedor,
            folioProveedor = folio,
            fechaDocumento = "2026-01-10",
            subtotal,
            impuestos,
            origenes = devoluciones.Select(r => new { tipo = "com.devolucion", id = r }).ToArray(),
            autorizacionId = autorizacion,
        };

    private static Task<RespuestaHttp> RegistrarAsync(Marco m, object cuerpo, string? token = null, string? clave = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, "/api/v1/com/documentos-proveedor", token ?? m.Administrativo, cuerpo, clave ?? Guid.NewGuid().ToString());

    private static Task<RespuestaHttp> CancelarAsync(Marco m, string id, int version, string? token = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/documentos-proveedor/{id}/cancelar", token ?? m.Administrativo, new { motivoId = m.MotivoCancelar, version }, Guid.NewGuid().ToString());

    private static async Task<PorPagarConsultado?> EnFinAsync(Marco m, string documento)
    {
        var r = await m.E.ComoAsync(
            m.C.Admin,
            async s =>
            {
                var c = await s.GetRequiredService<IPorPagar>().ConsultarAsync(new OrigenDeOperacion("com.documento_proveedor", Guid.Parse(documento)), CancellationToken.None);
                return Resultado.Correcto(c is null ? string.Empty : string.Join('|', c.Id, c.Importe.ToString(System.Globalization.CultureInfo.InvariantCulture), c.Saldo.ToString(System.Globalization.CultureInfo.InvariantCulture), c.Estado));
            });
        if (r.Valor.Length == 0)
        {
            return null;
        }

        var p = r.Valor.Split('|');
        return new PorPagarConsultado(Guid.Parse(p[0]), decimal.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture), p[3]);
    }

    private static async Task<int> SinDocumentoAsync(Marco m) =>
        (await m.E.ObtenerAsync($"/api/v1/com/recepciones?proveedorId={m.C.Proveedor}&sinDocumento=true", m.Administrativo)).Cuerpo.GetProperty("datos").GetArrayLength();

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_09_una_factura_de_dos_recepciones_crea_el_documento_por_pagar_por_el_total_y_un_origen_no_se_documenta_dos_veces()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r1 = await m.C.RecibidaAsync(6m, 100m, "REM-1");
        var r2 = await m.C.RecibidaAsync(4m, 100m, "REM-2");
        Assert.Equal(2, await SinDocumentoAsync(m));

        var id = Guid.CreateVersion7();
        var ok = await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-1", 1000m, 160m, [r1.Recepcion, r2.Recepcion]));
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal(1160m, ok.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal(1000m, ok.Cuerpo.GetProperty("importeReferencia").GetDecimal());
        Assert.Equal(0m, ok.Cuerpo.GetProperty("diferencia").GetDecimal());
        Assert.Equal("vigente", ok.Propiedad("estado"));
        Assert.Equal("2026-02-09", ok.Propiedad("vence"));
        var enFin = await EnFinAsync(m, id.ToString());
        Assert.NotNull(enFin);
        Assert.Equal(1160m, enFin!.Importe);
        Assert.Equal(1160m, enFin.Saldo);
        Assert.Equal("abierto", enFin.Estado);
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar", "importe = 1160.00 AND saldo = 1160.00 AND vence = '2026-02-09'"));
        Assert.Equal(ok.Cuerpo.GetProperty("porPagarId").GetString(), (await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM fin_documento_pagar LIMIT 1")));

        // CP: bitácora y evento de lo registrado, en la misma transacción (regla dura 11).
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'com_documento_proveedor' AND accion = 'registrar' AND entidad_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'com.documento_proveedor.registrado' AND CAST(cuerpo AS CHAR) LIKE '%{id}%'"));

        // Lo documentado deja de ofrecerse.
        Assert.Equal(0, await SinDocumentoAsync(m));

        // RP-COM-04: otra factura que cite cualquiera de las dos recepciones.
        var segunda = Guid.CreateVersion7();
        var repetida = await RegistrarAsync(m, Factura(segunda, m.C.Proveedor, "F-2", 600m, 96m, [r1.Recepcion]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal("com.documento_proveedor.origen_ya_documentado", repetida.Codigo);
        Assert.Equal(id.ToString(), repetida.Propiedad("documentoId"));
        Assert.Equal(1, await e.ContarAsync("com_documento_proveedor"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar"));
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{id}", m.Administrativo)).Estado);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/com/documentos-proveedor?tipo=factura&estado=vigente", m.Administrativo)).Cuerpo.GetProperty("datos").GetArrayLength());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_V1B_10_una_diferencia_sin_tolerancia_pide_428_con_el_valor_absoluto_y_la_autorizacion_vale_una_vez_para_ese_documento()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        var id = Guid.CreateVersion7();

        var pide = await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-10", 1010m, 161.6m, [r.Recepcion]));
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("com.documento_proveedor.autorizar_diferencia", pide.Propiedad("accion"));
        Assert.Equal("requiere-autorizacion", pide.Propiedad("tipo"));
        Assert.Equal(10m, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Equal("importe", pide.Propiedad("unidad"));
        Assert.True(pide.Cuerpo.GetProperty("motivoRequerido").GetBoolean());
        Assert.Equal(0, await e.ContarAsync("com_documento_proveedor"));
        Assert.Equal(0, await e.ContarAsync("fin_documento_pagar"));

        // Por debajo de lo recibido también pide, por el valor absoluto.
        var menos = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-11", 990m, 158.4m, [r.Recepcion]));
        Assert.Equal(HttpStatusCode.PreconditionRequired, menos.Estado);
        Assert.Equal(10m, menos.Cuerpo.GetProperty("valorSolicitado").GetDecimal());

        // Quien captura no se autoriza; sin el permiso tampoco; otra persona con el permiso, sí.
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Administrativo, new { motivo = "x" })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Autoriza, new { motivo = "Diferencia aceptada en la prueba" })).Estado);

        // La autorización es de ese folio y ese subtotal: con otro folio no vale.
        var otroFolio = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-12", 1010m, 161.6m, [r.Recepcion], solicitud));
        Assert.Equal("core.autorizacion.no_valida", otroFolio.Codigo);
        var otroSubtotal = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-10", 1020m, 163.2m, [r.Recepcion], solicitud));
        Assert.Equal("core.autorizacion.no_valida", otroSubtotal.Codigo);

        // La huella lleva el subtotal: la aprobada para 1010.00 (+10) no vale para 990.00 (-10, mismo valor absoluto).
        var simetrico = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-10", 990m, 161.6m, [r.Recepcion], solicitud));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, simetrico.Estado);
        Assert.Equal("core.autorizacion.no_valida", simetrico.Codigo);
        Assert.Equal(0, await e.ContarAsync("com_documento_proveedor"));

        var ok = await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-10", 1010m, 161.6m, [r.Recepcion], solicitud));
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal(10m, ok.Cuerpo.GetProperty("diferencia").GetDecimal());
        Assert.Equal(solicitud, ok.Propiedad("autorizacionId"));
        Assert.Equal(1171.6m, ok.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal(1171.6m, (await EnFinAsync(m, id.ToString()))!.Importe);

        // Un solo uso: cancelar libera la recepción y la misma autorización ya no sirve.
        Assert.Equal(HttpStatusCode.OK, (await CancelarAsync(m, id.ToString(), 1)).Estado);
        var reuso = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-10", 1010m, 161.6m, [r.Recepcion], solicitud));
        Assert.Equal("core.autorizacion.no_valida", reuso.Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task RP_COM_05_la_tolerancia_de_la_sucursal_deja_pasar_la_diferencia_igual_y_pide_autorizacion_apenas_arriba()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/com.tolerancia_documento_proveedor", m.C.Admin, new { nivel = "sucursal", valor = 10.00m })).Estado);
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");

        var arriba = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-1", 1010.01m, 0m, [r.Recepcion]));
        Assert.Equal(HttpStatusCode.PreconditionRequired, arriba.Estado);
        Assert.Equal(10.01m, arriba.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        var abajo = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-1", 989.99m, 0m, [r.Recepcion]));
        Assert.Equal(HttpStatusCode.PreconditionRequired, abajo.Estado);

        var igual = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-1", 1010m, 0m, [r.Recepcion]));
        Assert.Equal(HttpStatusCode.Created, igual.Estado);
        Assert.Equal(10m, igual.Cuerpo.GetProperty("diferencia").GetDecimal());
        Assert.Equal(JsonValueKindNulo, igual.Cuerpo.TryGetProperty("autorizacionId", out var a) ? a.ValueKind : JsonValueKindNulo);
    }

    private const System.Text.Json.JsonValueKind JsonValueKindNulo = System.Text.Json.JsonValueKind.Null;

    [Fact(Timeout = 240_000)]
    public async Task RP_COM_05_el_importe_de_referencia_resta_las_correcciones_de_la_recepcion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        var corregida = await m.C.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 8m, 0m);
        Assert.Equal(HttpStatusCode.Created, corregida.Estado);

        // Recibido neto: 8 a 100.
        var rec = (await e.ObtenerAsync($"/api/v1/com/recepciones?proveedorId={m.C.Proveedor}&sinDocumento=true", m.Administrativo)).Cuerpo.GetProperty("datos");
        Assert.Equal(800m, rec[0].GetProperty("importeRecibido").GetDecimal());
        var ok = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-1", 800m, 128m, [r.Recepcion]));
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal(800m, ok.Cuerpo.GetProperty("importeReferencia").GetDecimal());
        Assert.Equal(0m, ok.Cuerpo.GetProperty("diferencia").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task DN_14_la_nota_de_credito_liga_devoluciones_y_crea_el_saldo_a_favor_por_el_total_y_los_tipos_no_se_mezclan()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        var dev = await m.C.DevolverOkAsync(r.Recepcion, r.RecepcionLinea, 3m);
        var devolucion = dev.Propiedad("id")!;

        // Una factura no liga devoluciones ni una nota de crédito liga recepciones.
        var mal1 = await RegistrarAsync(m, new { documentoId = Guid.CreateVersion7(), tipo = "factura", proveedorId = m.C.Proveedor, folioProveedor = "F-1", fechaDocumento = "2026-01-10", vence = "2026-02-09", subtotal = 300m, impuestos = 0m, origenes = new[] { new { tipo = "com.devolucion", id = devolucion } } });
        Assert.Equal("com.documento_proveedor.origen_no_valido", mal1.Codigo);
        var mal2 = await RegistrarAsync(m, new { documentoId = Guid.CreateVersion7(), tipo = "notaCredito", proveedorId = m.C.Proveedor, folioProveedor = "NC-1", fechaDocumento = "2026-01-10", subtotal = 300m, impuestos = 0m, origenes = new[] { new { tipo = "com.recepcion", id = r.Recepcion } } });
        Assert.Equal("com.documento_proveedor.origen_no_valido", mal2.Codigo);
        var inexistente = await RegistrarAsync(m, NotaDeCredito(Guid.CreateVersion7(), m.C.Proveedor, "NC-1", 300m, 0m, [Guid.CreateVersion7().ToString()]));
        Assert.Equal("com.documento_proveedor.origen_no_valido", inexistente.Codigo);
        Assert.Equal(0, await e.ContarAsync("fin_saldo_favor_proveedor"));

        var id = Guid.CreateVersion7();
        var ok = await RegistrarAsync(m, NotaDeCredito(id, m.C.Proveedor, "NC-1", 300m, 48m, [devolucion]));
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.Equal("notaCredito", ok.Propiedad("tipo"));
        Assert.Equal(348m, ok.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal(300m, ok.Cuerpo.GetProperty("importeReferencia").GetDecimal());
        var enFin = await EnFinAsync(m, id.ToString());
        Assert.NotNull(enFin);
        Assert.Equal(348m, enFin!.Importe);
        Assert.Equal("vigente", enFin.Estado);

        // La devolución ya está en un documento vigente.
        var otra = await RegistrarAsync(m, NotaDeCredito(Guid.CreateVersion7(), m.C.Proveedor, "NC-2", 300m, 0m, [devolucion]));
        Assert.Equal("com.documento_proveedor.origen_ya_documentado", otra.Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task Con_FIN_deshabilitado_el_documento_se_registra_sin_adeudo_y_se_cancela_sin_llamarlo()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        await e.DeshabilitarAsync("fin");
        var id = Guid.CreateVersion7();
        var ok = await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-1", 1000m, 160m, [r.Recepcion]));
        Assert.Equal(HttpStatusCode.Created, ok.Estado);
        Assert.False(ok.Cuerpo.TryGetProperty("porPagarId", out var pp) && pp.ValueKind != System.Text.Json.JsonValueKind.Null);
        Assert.Equal(0, await e.ContarAsync("fin_documento_pagar"));
        Assert.Equal(HttpStatusCode.OK, (await CancelarAsync(m, id.ToString(), 1)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task RP_COM_06_cancelar_libera_los_origenes_y_el_folio_pero_con_pagos_en_FIN_no_se_cancela()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        var id = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-1", 1000m, 160m, [r.Recepcion]))).Estado);

        // Un folio vigente no se repite (el origen distinto no lo evita).
        var r2 = await m.C.RecibidaAsync(1m, 100m, "REM-2");
        var repetido = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-1", 100m, 16m, [r2.Recepcion]));
        Assert.Equal("com.documento_proveedor.repetido", repetido.Codigo);
        Assert.Equal(id.ToString(), repetido.Propiedad("documentoId"));

        // Con un pago aplicado en FIN, no se cancela y todo queda igual.
        var documentoFin = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM fin_documento_pagar LIMIT 1"));
        await e.AplicarComoPagoAsync(documentoFin, 100m);
        var conPagos = await CancelarAsync(m, id.ToString(), 1);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, conPagos.Estado);
        Assert.Equal("com.documento_proveedor.con_pagos", conPagos.Codigo);
        Assert.Equal("vigente", (await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{id}", m.Administrativo)).Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("com_documento_proveedor_origen", "vigente = 1"));
        Assert.Equal("abierto", (await EnFinAsync(m, id.ToString()))!.Estado);
        await e.RevertirComoReversaAsync(documentoFin);

        // Sin pagos: cancela, FIN cancela, los orígenes y el folio quedan libres y se puede capturar otra vez.
        var vieja = await CancelarAsync(m, id.ToString(), 99);
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        var cancelada = await CancelarAsync(m, id.ToString(), 1);
        Assert.Equal(HttpStatusCode.OK, cancelada.Estado);
        Assert.Equal("cancelado", cancelada.Propiedad("estado"));
        Assert.Equal("Motivo de cancelación", cancelada.Propiedad("motivo"));
        Assert.Equal("cancelado", (await EnFinAsync(m, id.ToString()))!.Estado);
        Assert.Equal(0, await e.ContarAsync("com_documento_proveedor_origen", "vigente = 1"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.documento_proveedor.cancelado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'com_documento_proveedor' AND accion = 'cancelar' AND entidad_id = UUID_TO_BIN('{id}')"));
        var otra = await CancelarAsync(m, id.ToString(), 2);
        Assert.Equal("com.documento_proveedor.estado_no_valido", otra.Codigo);
        Assert.Equal(2, await SinDocumentoAsync(m));
        Assert.Equal(HttpStatusCode.Created, (await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-1", 1000m, 160m, [r.Recepcion]))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task RP_COM_04_dos_documentos_que_ligan_la_misma_recepcion_se_serializan_en_la_compra_y_el_segundo_recibe_origen_ya_documentado()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        Task<RespuestaHttp>[] tareas = [];
        await m.C.RetenerLaCompraAsync(
            r.Compra,
            async () =>
            {
                tareas =
                [
                    RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-A", 1000m, 160m, [r.Recepcion])),
                    RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-B", 1000m, 160m, [r.Recepcion])),
                ];

                // Con la compra retenida por otra conexión, ninguna de las dos avanza: esperan su bloqueo.
                await Task.Delay(2500);
                Assert.All(tareas, t => Assert.False(t.IsCompleted));
                Assert.Equal(0, await e.ContarAsync("com_documento_proveedor"));
            });
        var respuestas = await Task.WhenAll(tareas);
        Assert.Equal(1, respuestas.Count(x => x.Estado == HttpStatusCode.Created));
        Assert.Equal(1, respuestas.Count(x => x.Codigo == "com.documento_proveedor.origen_ya_documentado"));
        Assert.Equal(1, await e.ContarAsync("com_documento_proveedor"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Permisos_aislamiento_idempotencia_y_validacion_del_documento_del_proveedor()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        var id = Guid.CreateVersion7();
        var cuerpo = Factura(id, m.C.Proveedor, "F-1", 1000m, 160m, [r.Recepcion]);

        Assert.Equal(HttpStatusCode.Forbidden, (await RegistrarAsync(m, cuerpo, m.SinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/com/documentos-proveedor", m.SinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/com/recepciones?sinDocumento=true", m.SinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.EnviarAsync(HttpMethod.Post, "/api/v1/com/documentos-proveedor", null, cuerpo)).Estado);
        Assert.Equal(0, await e.ContarAsync("com_documento_proveedor"));

        var clave = Guid.NewGuid().ToString();
        var primera = await RegistrarAsync(m, cuerpo, null, clave);
        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        var repetida = await RegistrarAsync(m, cuerpo, null, clave);
        Assert.Equal(HttpStatusCode.Created, repetida.Estado);
        Assert.Equal(primera.Texto, repetida.Texto);

        // El mismo documentoId con el mismo contenido y clave nueva devuelve lo guardado; con otro contenido, 409 con el id.
        Assert.Equal(id.ToString(), (await RegistrarAsync(m, cuerpo)).Propiedad("id"));
        var distinto = await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-1", 1001m, 160m, [r.Recepcion]));
        Assert.Equal(HttpStatusCode.Conflict, distinto.Estado);
        Assert.Equal("com.documento_proveedor.ya_registrada", distinto.Codigo);
        Assert.Equal(id.ToString(), distinto.Propiedad("id"));
        Assert.Equal(1, await e.ContarAsync("com_documento_proveedor"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar"));

        // Validación: factura sin vencimiento, vencimiento anterior, importes con tres decimales, sin orígenes, proveedor que no es proveedor.
        var r2 = await m.C.RecibidaAsync(1m, 10m, "REM-2");
        var sinVence = await RegistrarAsync(m, new { documentoId = Guid.CreateVersion7(), tipo = "factura", proveedorId = m.C.Proveedor, folioProveedor = "F-2", fechaDocumento = "2026-01-10", subtotal = 10m, impuestos = 0m, origenes = new[] { new { tipo = "com.recepcion", id = r2.Recepcion } } });
        Assert.Equal("core.datos_invalidos", sinVence.Codigo);
        Assert.Equal("core.datos_invalidos", (await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-2", 10m, 0m, [r2.Recepcion], vence: "2026-01-09"))).Codigo);
        Assert.Equal("core.datos_invalidos", (await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-2", 10.005m, 0m, [r2.Recepcion]))).Codigo);
        Assert.Equal("core.datos_invalidos", (await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-2", 10m, 0m, []))).Codigo);
        Assert.Equal("com.proveedor.no_valido", (await RegistrarAsync(m, Factura(Guid.CreateVersion7(), Guid.CreateVersion7().ToString(), "F-2", 10m, 0m, [r2.Recepcion]))).Codigo);
        Assert.Equal(1, await e.ContarAsync("com_documento_proveedor"));

        // Otro proveedor: la recepción no es de él.
        var otro = await e.TerceroOkAsync(m.C.Admin, "Proveedor Ficticio Dos", "DEF020202YY2", ["proveedor"]);
        Assert.Equal("com.documento_proveedor.origen_no_valido", (await RegistrarAsync(m, Factura(Guid.CreateVersion7(), otro, "F-3", 10m, 0m, [r2.Recepcion]))).Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{Guid.CreateVersion7()}", m.Administrativo)).Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/com/recepciones", m.Administrativo)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_COM_costos_sin_cat_costo_consultar_la_respuesta_omite_los_importes_de_referencia_y_la_bitacora_los_oculta()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/com.tolerancia_documento_proveedor", m.C.Admin, new { nivel = "sucursal", valor = 10.00m })).Estado);
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        var id = Guid.CreateVersion7();

        // Sin el permiso de costos se registra, pero la respuesta no trae ningún importe a costo de compra.
        var sin = await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-1", 1010m, 0m, [r.Recepcion]), m.SinCosto);
        Assert.Equal(HttpStatusCode.Created, sin.Estado);
        Assert.Equal(1010m, sin.Cuerpo.GetProperty("total").GetDecimal());
        Assert.False(sin.Cuerpo.TryGetProperty("importeReferencia", out _));
        Assert.False(sin.Cuerpo.TryGetProperty("diferencia", out _));
        Assert.All(sin.Cuerpo.GetProperty("origenes").EnumerateArray(), o => Assert.False(o.TryGetProperty("importeReferencia", out _)));
        var detalleSin = await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{id}", m.SinCosto);
        Assert.False(detalleSin.Cuerpo.TryGetProperty("importeReferencia", out _));
        Assert.False(detalleSin.Cuerpo.TryGetProperty("diferencia", out _));
        var listaSin = await e.ObtenerAsync("/api/v1/com/documentos-proveedor", m.SinCosto);
        Assert.False(listaSin.Cuerpo.GetProperty("datos")[0].TryGetProperty("diferencia", out _));

        // Con el permiso, todo sale.
        var con = await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{id}", m.Administrativo);
        Assert.Equal(1000m, con.Cuerpo.GetProperty("importeReferencia").GetDecimal());
        Assert.Equal(10m, con.Cuerpo.GetProperty("diferencia").GetDecimal());
        Assert.Equal(1000m, con.Cuerpo.GetProperty("origenes")[0].GetProperty("importeReferencia").GetDecimal());

        // Las recepciones sin documento: el importe recibido es un costo.
        var r2 = await m.C.RecibidaAsync(3m, 50m, "REM-2");
        Assert.False((await e.ObtenerAsync($"/api/v1/com/recepciones?proveedorId={m.C.Proveedor}&sinDocumento=true", m.SinCosto)).Cuerpo.GetProperty("datos")[0].TryGetProperty("importeRecibido", out _));
        Assert.Equal(150m, (await e.ObtenerAsync($"/api/v1/com/recepciones?proveedorId={m.C.Proveedor}&sinDocumento=true", m.Administrativo)).Cuerpo.GetProperty("datos")[0].GetProperty("importeRecibido").GetDecimal());
        Assert.NotNull(r2.Recepcion);

        // Bitácora: los importes de referencia se anotan con nombres de costo y se ocultan sin el permiso; lo que viene del papel del proveedor no.
        _ = await e.CrearUsuarioConRolAsync("auditor-costos", [PermisosDeCore.BitacoraConsultar, PermisosDeCatalogo.CostoConsultar]);
        _ = await e.CrearUsuarioConRolAsync("auditor", [PermisosDeCore.BitacoraConsultar]);
        var conCosto = await e.TokenDeAsync("auditor-costos");
        var sinCosto = await e.TokenDeAsync("auditor");
        var ruta = $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(-1).ToString("O"))}&hasta={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(1).ToString("O"))}&entidad=com_documento_proveedor&entidadId={id}&accion=registrar";
        var visible = (await e.ObtenerAsync(ruta, conCosto)).Cuerpo.GetProperty("datos")[0].GetProperty("valoresNuevos");
        Assert.Equal(1000m, visible.GetProperty("importeReferenciaDeDocumentoProveedor").GetDecimal());
        Assert.Equal(10m, visible.GetProperty("diferenciaDeDocumentoProveedor").GetDecimal());
        Assert.False(visible.TryGetProperty("importeReferencia", out _));
        Assert.False(visible.TryGetProperty("diferencia", out _));
        var oculto = (await e.ObtenerAsync(ruta, sinCosto)).Cuerpo.GetProperty("datos")[0].GetProperty("valoresNuevos");
        Assert.Equal("[oculto]", oculto.GetProperty("importeReferenciaDeDocumentoProveedor").GetString());
        Assert.Equal("[oculto]", oculto.GetProperty("diferenciaDeDocumentoProveedor").GetString());
        Assert.Equal(1010m, oculto.GetProperty("subtotal").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task Aislamiento_una_recepcion_o_un_documento_de_otra_sucursal_o_empresa_no_se_ligan_ni_se_ven()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var rSucursal = await m.C.RecibidaAsync(1m, 10m, "REM-S");
        var rEmpresa = await m.C.RecibidaAsync(1m, 10m, "REM-E");
        await e.EjecutarAsync($"UPDATE com_recepcion SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{rSucursal.Recepcion}')");
        await e.EjecutarAsync($"UPDATE com_recepcion SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}') WHERE id = UUID_TO_BIN('{rEmpresa.Recepcion}')");
        foreach (var ajena in new[] { rSucursal.Recepcion, rEmpresa.Recepcion })
        {
            var r = await RegistrarAsync(m, Factura(Guid.CreateVersion7(), m.C.Proveedor, "F-1", 10m, 0m, [ajena]));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("com.documento_proveedor.origen_no_valido", r.Codigo);
        }

        Assert.Equal(0, await e.ContarAsync("com_documento_proveedor"));
        Assert.Equal(0, await SinDocumentoAsync(m));

        // Un documento de otra sucursal o de otra empresa no se consulta ni se cancela: 404, igual que uno inexistente.
        var propia = await m.C.RecibidaAsync(1m, 10m, "REM-P");
        var propia2 = await m.C.RecibidaAsync(1m, 10m, "REM-Q");
        var enSucursal = Guid.CreateVersion7();
        var enEmpresa = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await RegistrarAsync(m, Factura(enSucursal, m.C.Proveedor, "F-2", 10m, 0m, [propia.Recepcion]))).Estado);
        Assert.Equal(HttpStatusCode.Created, (await RegistrarAsync(m, Factura(enEmpresa, m.C.Proveedor, "F-3", 10m, 0m, [propia2.Recepcion]))).Estado);
        await e.EjecutarAsync($"UPDATE com_documento_proveedor_origen SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE documento_id = UUID_TO_BIN('{enSucursal}')");
        await e.EjecutarAsync($"UPDATE com_documento_proveedor SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{enSucursal}')");
        await e.EjecutarAsync($"UPDATE com_documento_proveedor_origen SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}') WHERE documento_id = UUID_TO_BIN('{enEmpresa}')");
        await e.EjecutarAsync($"UPDATE com_documento_proveedor SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}') WHERE id = UUID_TO_BIN('{enEmpresa}')");
        foreach (var ajeno in new[] { enSucursal, enEmpresa })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{ajeno}", m.Administrativo)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await CancelarAsync(m, ajeno.ToString(), 1)).Estado);
        }

        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/com/documentos-proveedor", m.Administrativo)).Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(2, await e.ContarAsync("com_documento_proveedor", "estado = 'vigente'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Una_falla_de_IPorPagar_revierte_todo_COM_en_la_misma_transaccion()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        var id = Guid.CreateVersion7();

        // FIN ya tiene un adeudo con ese origen y datos distintos: IPorPagar rechaza y COM no deja nada.
        var previo = await e.RegistrarAsync(m.C.Admin, m.C.Proveedor, 5m, new OrigenDeOperacion("com.documento_proveedor", id), folio: "OTRO");
        Assert.True(previo.EsCorrecto, previo.Error?.Codigo);
        var falla = await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-1", 1000m, 160m, [r.Recepcion]));
        Assert.True((int)falla.Estado >= 400, falla.Texto);
        Assert.StartsWith("fin.", falla.Codigo);
        Assert.Equal(0, await e.ContarAsync("com_documento_proveedor"));
        Assert.Equal(0, await e.ContarAsync("com_documento_proveedor_origen"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'com_documento_proveedor'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.documento_proveedor.registrado'"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_pagar"));
        Assert.Equal(1, await SinDocumentoAsync(m));
    }

    [Fact(Timeout = 240_000)]
    public async Task Cancelar_con_un_motivo_inexistente_o_que_no_es_del_tipo_se_rechaza_y_el_documento_sigue_vigente()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        var r = await m.C.RecibidaAsync(10m, 100m, "REM-1");
        var id = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await RegistrarAsync(m, Factura(id, m.C.Proveedor, "F-1", 1000m, 160m, [r.Recepcion]))).Estado);
        var otroTipo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", m.C.Admin, new { clave = "OTRO", descripcion = "Motivo de otro tipo", tipo = "cancelacionCompra" });
        foreach (var motivo in new[] { Guid.CreateVersion7().ToString(), otroTipo.Propiedad("id") ?? Guid.CreateVersion7().ToString() })
        {
            var mal = await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/documentos-proveedor/{id}/cancelar", m.Administrativo, new { motivoId = motivo, version = 1 }, Guid.NewGuid().ToString());
            Assert.Equal(HttpStatusCode.UnprocessableEntity, mal.Estado);
            Assert.Equal("core.datos_invalidos", mal.Codigo);
        }

        Assert.Equal("vigente", (await e.ObtenerAsync($"/api/v1/com/documentos-proveedor/{id}", m.Administrativo)).Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("com_documento_proveedor_origen", "vigente = 1"));
    }
}

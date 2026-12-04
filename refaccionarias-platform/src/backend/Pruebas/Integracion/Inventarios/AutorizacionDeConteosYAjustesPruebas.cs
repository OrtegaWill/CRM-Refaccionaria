using System.Net;
using MySqlConnector;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>IT-142, hallazgos 4, 5 y 6 de la auditoría (SPEC-INV-002 §7, BR-CORE-004 y BR-CORE-011).</summary>
public sealed class AutorizacionDeConteosYAjustesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Admin, string A, string B, string C, string Almacen, string P, string Q, string Motivo);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        // A cuenta y pide; también autoriza sin tope. B autoriza hasta 2. C autoriza sin tope y no participa.
        var a = await e.UsuarioConLimiteAsync("pide", [PermisosDeInventarios.ConteoEjecutar, PermisosDeInventarios.AjusteSolicitar, PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        var b = await e.UsuarioConLimiteAsync("limitado", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], 2m);
        var c = await e.UsuarioConLimiteAsync("jefe", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        await e.SerieAsync(admin, "inv.conteo");
        await e.SerieAsync(admin, "inv.ajuste");
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var p = await e.ProductoAsync(admin, unidad, "AUT-P");
        var q = await e.ProductoAsync(admin, unidad, "AUT-Q");
        Assert.True((await e.EntradaAsync(admin, p, almacen, 10m, 6m)).EsCorrecto);
        return new Marco(e, admin, a, b, c, almacen, p, q, await e.MotivoAsync(admin));
    }

    private static async Task<string> ConteoCerradoAsync(Marco m)
    {
        var id = (await m.E.PublicarAsync("/api/v1/inv/conteos", m.A, new { almacenId = m.Almacen, tipo = "completo" })).Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.A, new { lineas = new[] { new { conceptoId = m.P, cantidad = 5 } }, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.A, new { version = 2 })).Estado);
        return id;
    }

    private static async Task<string> AjusteDeAAsync(Marco m)
    {
        var r = await m.E.PublicarAsync("/api/v1/inv/ajustes", m.A, new { clase = "merma", almacenId = m.Almacen, motivoId = m.Motivo, lineas = new[] { new { conceptoId = m.P, sentido = -1, cantidad = 5 } } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static async Task<string> PedirYAprobarAsync(Marco m, string ruta, object cuerpo, string aprobador)
    {
        var pide = await m.E.PublicarAsync(ruta, m.B, cuerpo);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        var aprobada = await m.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", aprobador, new { motivo = "prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        return solicitud;
    }

    private static async Task<(string Solicitud, RespuestaHttp Aprobacion)> PedirEIntentarAsync(Marco m, string ruta, object cuerpo, string aprobador)
    {
        var pide = await m.E.PublicarAsync(ruta, m.B, cuerpo);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        return (solicitud, await m.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", aprobador, new { motivo = "prueba" }));
    }

    private static void SeRechazaEnLaBandeja(RespuestaHttp aprobacion)
    {
        Assert.True(aprobacion.Estado == HttpStatusCode.UnprocessableEntity, aprobacion.Texto);
        Assert.Equal("core.autorizacion.autoautorizacion_no_permitida", aprobacion.Codigo);
    }

    private static Task PermitirAutoautorizacionAsync(Marco m) => PonerAutoautorizacionAsync(m, true);

    private static async Task PonerAutoautorizacionAsync(Marco m, bool valor)
    {
        var parametro = await m.E.ReemplazarAsync("/api/v1/core/parametros/core.autorizacion.autoautorizacion_permitida", m.Admin, new { nivel = "empresa", valor });
        Assert.True(parametro.Estado == HttpStatusCode.OK, parametro.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_011_quien_conto_no_aprueba_en_la_bandeja_ni_con_la_autoautorizacion_permitida()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        await PermitirAutoautorizacionAsync(m);
        var ruta = $"/api/v1/inv/conteos/{await ConteoCerradoAsync(m)}/autorizar";

        var (solicitud, aprobacion) = await PedirEIntentarAsync(m, ruta, new { version = 3 }, m.A);

        SeRechazaEnLaBandeja(aprobacion);
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND estado = 'pendiente'"));
        Assert.Equal("inv.conteo.autorizacion_del_contador", (await e.PublicarAsync(ruta, m.A, new { version = 3 })).Codigo);
        Assert.Equal(10m, await e.ExistenciaAsync(m.P, m.Almacen));
        Assert.Equal(0, await e.ContarAsync("inv_ajuste"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_011_quien_conto_una_linea_que_no_se_autoriza_tampoco_aprueba()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var d = await e.UsuarioConLimiteAsync("cuenta", [PermisosDeInventarios.ConteoEjecutar, PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        Assert.True((await e.EntradaAsync(m.Admin, m.Q, m.Almacen, 4m, 6m)).EsCorrecto);
        var id = (await e.PublicarAsync("/api/v1/inv/conteos", m.A, new { almacenId = m.Almacen, tipo = "completo" })).Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.A, new { lineas = new[] { new { conceptoId = m.P, cantidad = 5 } }, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", d, new { lineas = new[] { new { conceptoId = m.Q, cantidad = 4 } }, version = 2 })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.A, new { version = 3 })).Estado);
        var linea = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM inv_conteo_linea WHERE conteo_id = UUID_TO_BIN('{id}') AND concepto_id = UUID_TO_BIN('{m.P}')");

        var (_, aprobacion) = await PedirEIntentarAsync(m, $"/api/v1/inv/conteos/{id}/autorizar", new { version = 4, lineaIds = new[] { linea } }, d);

        SeRechazaEnLaBandeja(aprobacion);
        Assert.Equal(0, await e.ContarAsync("inv_ajuste"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_011_quien_pidio_el_ajuste_no_lo_aprueba_en_la_bandeja_con_la_autoautorizacion_apagada_ni_lo_ve_en_ella()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var ruta = $"/api/v1/inv/ajustes/{await AjusteDeAAsync(m)}/autorizar";

        var (solicitud, aprobacion) = await PedirEIntentarAsync(m, ruta, new { version = 1 }, m.A);

        SeRechazaEnLaBandeja(aprobacion);
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND estado = 'pendiente'"));
        Assert.Equal(10m, await e.ExistenciaAsync(m.P, m.Almacen));
        Assert.Equal(1, await e.ContarAsync("inv_ajuste", "estado = 'solicitado'"));
        Assert.DoesNotContain(solicitud, (await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", m.A)).Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(solicitud, (await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", m.C)).Texto, StringComparison.OrdinalIgnoreCase);

        // Un tercero con límite aprueba y el reenvío aplica el ajuste.
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.C, new { motivo = "prueba" })).Estado);
        var con = await e.PublicarAsync(ruta, m.B, new { version = 1, autorizacionId = solicitud });
        Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
        Assert.Equal(5m, await e.ExistenciaAsync(m.P, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_011_las_solicitudes_sin_excluidos_guardados_siguen_respaldadas_por_inventarios()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        foreach (var (ruta, version, codigo) in new[]
        {
            ($"/api/v1/inv/ajustes/{await AjusteDeAAsync(m)}/autorizar", 1, "inv.ajuste.autoautorizacion_no_permitida"),
            ($"/api/v1/inv/conteos/{await ConteoCerradoAsync(m)}/autorizar", 3, "inv.conteo.autorizacion_del_contador"),
        })
        {
            var pide = await e.PublicarAsync(ruta, m.B, new { version });
            var solicitud = pide.Propiedad("solicitudId")!;
            // Como quedaron las pedidas antes de core/0015.
            await e.EjecutarAsync($"UPDATE core_autorizacion SET excluidos = NULL WHERE id = UUID_TO_BIN('{solicitud}')");
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.A, new { motivo = "prueba" })).Estado);

            Assert.Equal(codigo, (await e.PublicarAsync(ruta, m.B, new { version, autorizacionId = solicitud })).Codigo);
        }

        Assert.Equal(10m, await e.ExistenciaAsync(m.P, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_011_con_la_autoautorizacion_permitida_quien_pidio_el_ajuste_lo_aprueba_y_queda_marcado()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        await PermitirAutoautorizacionAsync(m);
        var ruta = $"/api/v1/inv/ajustes/{await AjusteDeAAsync(m)}/autorizar";
        var solicitud = await PedirYAprobarAsync(m, ruta, new { version = 1 }, m.A);
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND autoautorizada = 1"));

        var con = await e.PublicarAsync(ruta, m.B, new { version = 1, autorizacionId = solicitud });

        Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
        Assert.Equal(1, await e.ContarAsync("inv_ajuste", "estado = 'autorizado' AND autoautorizada = 1"));
        Assert.Equal(5m, await e.ExistenciaAsync(m.P, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_004_el_motivo_del_conteo_y_del_ajuste_queda_ligado_a_la_autorizacion()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        foreach (var (ruta, version) in new[]
        {
            ($"/api/v1/inv/ajustes/{await AjusteDeAAsync(m)}/autorizar", 1),
            ($"/api/v1/inv/conteos/{await ConteoCerradoAsync(m)}/autorizar", 3),
        })
        {
            var solicitud = await PedirYAprobarAsync(m, ruta, new { version, motivo = "Motivo que se aprobó" }, m.C);

            var otro = await e.PublicarAsync(ruta, m.B, new { version, motivo = "Otro texto", autorizacionId = solicitud });
            Assert.Equal("core.autorizacion.no_valida", otro.Codigo);

            var igual = await e.PublicarAsync(ruta, m.B, new { version, motivo = "Motivo que se aprobó", autorizacionId = solicitud });
            Assert.True(igual.Estado == HttpStatusCode.OK, igual.Texto);
            Assert.True((await e.EntradaAsync(m.Admin, m.P, m.Almacen, 5m, 6m)).EsCorrecto);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_INV_005_la_captura_espera_el_almacen_y_no_mete_un_producto_que_ya_entro_a_otro_conteo_abierto()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var r = await e.ProductoAsync(m.Admin, await e.UnidadAsync(m.Admin, "OTRA"), "AUT-R");
        Assert.True((await e.EntradaAsync(m.Admin, r, m.Almacen, 1m, 1m)).EsCorrecto);
        var uno = (await e.PublicarAsync("/api/v1/inv/conteos", m.A, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { m.P } })).Propiedad("id")!;
        var dos = (await e.PublicarAsync("/api/v1/inv/conteos", m.A, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = new[] { r } })).Propiedad("id")!;
        Task<RespuestaHttp> captura;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();
            await using (var cmd = new MySqlCommand($"SELECT id FROM inv_almacen WHERE id = UUID_TO_BIN('{m.Almacen}') FOR UPDATE", conexion, tx))
            {
                _ = await cmd.ExecuteScalarAsync();
            }

            // La captura que ganó: agrega Q al primer conteo, todavía sin confirmar.
            await using (var cmd = new MySqlCommand(
                "INSERT INTO inv_conteo_linea (id, empresa_id, sucursal_id, conteo_id, concepto_id, existencia_foto, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, id, UUID_TO_BIN('{m.Q}'), 0, UTC_TIMESTAMP(6) FROM inv_conteo WHERE id = UUID_TO_BIN('{uno}')", conexion, tx))
            {
                Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
            }

            captura = e.PublicarAsync($"/api/v1/inv/conteos/{dos}/capturar", m.A, new { lineas = new[] { new { conceptoId = m.Q, cantidad = 1 } }, version = 1 });
            await Task.Delay(1500);
            Assert.False(captura.IsCompleted, "La captura de un producto nuevo debe esperar el bloqueo del almacén.");
            await tx.CommitAsync();
        }

        Assert.Equal("inv.conteo.producto_en_otro_conteo", (await captura).Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_conteo_linea", $"concepto_id = UUID_TO_BIN('{m.Q}')"));
    }
}

using System.Net;
using Plataforma.Caja.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>Cierre de caja (SPEC-POS-001 §5.1, DEC-149 y DEC-153; IT-045 parte 1): corte de un turno ajeno, diferencia reservada para quien autoriza y retiro rechazado. Datos ficticios; los literales son propios (L4).</summary>
public sealed class CierreDeCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Admin, string Cajero, string Otro, string Supervisor, string Caja, string Motivo);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var cajero = await e.ConPermisosAsync("cajero", EscenarioCaja.PermisosDeCajero);
        var otro = await e.ConPermisosAsync("otro", EscenarioCaja.PermisosDeCajero);
        var supervisor = await e.ConPermisosAsync("supervisor", EscenarioCaja.PermisosDeSupervisor);
        await e.FormasAsync(admin);
        return new Marco(e, admin, cajero, otro, supervisor, await e.CajaAsync(admin), await e.MotivoAsync(admin));
    }

    private static Task<RespuestaHttp> CortarComoAsync(Marco m, string token, string turno, int version, decimal efectivo, string? motivo, Guid? corteId = null, Guid? autorizacion = null) =>
        m.E.PublicarAsync(
            $"/api/v1/pos/turnos/{turno}/corte", token,
            new { corteId = corteId ?? Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = efectivo } }, version, motivo, autorizacionId = autorizacion });

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC149_el_supervisor_corta_el_turno_de_otro_con_motivo_y_el_turno_conserva_a_su_cajero()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        var otraCaja = await e.CajaAsync(m.Admin, "C2");
        await e.TurnoAsync(m.Supervisor, otraCaja, 10m);

        // Con alcance propio el turno ajeno no existe; sin motivo, 422; el turno sigue abierto.
        Assert.Equal(HttpStatusCode.NotFound, (await CortarComoAsync(m, m.Otro, turno, 1, 100m, "Me toca")).Estado);
        var sinMotivo = await CortarComoAsync(m, m.Supervisor, turno, 1, 100m, null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinMotivo.Estado);
        Assert.Equal("pos.turno.motivo_requerido", sinMotivo.Codigo);
        Assert.Equal("abierto", (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor)).Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("pos_corte", "tipo = 'corte'"));

        var cierre = await CortarComoAsync(m, m.Supervisor, turno, 1, 100m, "El cajero se fue sin cortar");
        Assert.Equal(HttpStatusCode.Created, cierre.Estado);
        Assert.Equal("Persona supervisor", cierre.Cuerpo.GetProperty("corte").GetProperty("realizadoPor").GetProperty("nombre").GetString());
        Assert.Equal("El cajero se fue sin cortar", cierre.Cuerpo.GetProperty("corte").GetProperty("motivo").GetString());
        Assert.Equal("Persona cajero", cierre.Cuerpo.GetProperty("turno").GetProperty("cajero").GetProperty("nombre").GetString());
        Assert.Equal("cerrado", cierre.Cuerpo.GetProperty("turno").GetProperty("estado").GetString());

        // Bitácora y evento llevan a los dos; el cajero ve el resultado al volver.
        var bitacora = await e.ConsultarEscalarAsync<string>("SELECT CAST(valores_nuevos AS CHAR) FROM core_bitacora WHERE entidad = 'pos_turno' AND accion = 'cerrar'");
        Assert.Contains("Persona supervisor", bitacora, StringComparison.Ordinal);
        Assert.Contains("Persona cajero", bitacora, StringComparison.Ordinal);
        Assert.Contains("El cajero se fue sin cortar", bitacora, StringComparison.Ordinal);
        var evento = await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'pos.turno.cerrado'");
        Assert.Contains("Persona supervisor", evento, StringComparison.Ordinal);
        Assert.Contains("Persona cajero", evento, StringComparison.Ordinal);
        var suyo = await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Cajero);
        Assert.Equal(HttpStatusCode.OK, suyo.Estado);
        Assert.Equal("cerrado", suyo.Propiedad("estado"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC153_declarar_cero_no_revela_lo_esperado_a_quien_corta_en_ninguna_respuesta_lista_ni_registro_y_quien_autoriza_lo_ve()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 777.77m);
        await e.PagoAsync(turno, "efectivo", 1234.56m);
        await e.PagoAsync(turno, "tarjeta", 321.45m);

        var cero = Guid.CreateVersion7();
        var pide = await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/corte", m.Cajero, new { corteId = cero, declarado = new[] { new { formaPagoId = "efectivo", importe = 0m }, new { formaPagoId = "tarjeta", importe = 0m } }, version = 1 });
        var repite = await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/corte", m.Cajero, new { corteId = cero, declarado = new[] { new { formaPagoId = "efectivo", importe = 0m }, new { formaPagoId = "tarjeta", importe = 0m } }, version = 1 });
        var solicitud = pide.Propiedad("solicitudId")!;
        var detalle = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", m.Cajero);
        var lista = await e.ObtenerAsync("/api/v1/core/autorizaciones", m.Cajero);

        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal(solicitud, repite.Propiedad("solicitudId"));
        Assert.True(pide.Cuerpo.GetProperty("reservada").GetBoolean());
        foreach (var r in new[] { pide, repite, detalle, lista })
        {
            foreach (var secreto in new[] { "2333.78", "2012.33", "1234.56", "321.45", "777.77", "valorSolicitado\":2", "limiteUsuario", "efectivo", "tarjeta", "esperado" })
            {
                Assert.DoesNotContain(secreto, r.Texto, StringComparison.Ordinal);
            }

            Assert.DoesNotContain(r.Original.Headers.Concat(r.Original.Content.Headers).SelectMany(h => h.Value).ToList(), v => v.Contains("2333.78", StringComparison.Ordinal) || v.Contains("2012.33", StringComparison.Ordinal));
        }

        // La huella del documento no sale: el cajero no puede recalcularla.
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        Assert.Equal(Guid.Empty.ToString(), detalle.Propiedad("documentoId"));
        Assert.Equal(0, detalle.Cuerpo.GetProperty("detalles").GetArrayLength());
        Assert.Equal(0, lista.Cuerpo.GetProperty("datos").GetArrayLength());
        foreach (var tabla in new[] { "core_bitacora", "syn_bandeja_salida" })
        {
            var volcado = await e.VolcarAsync(tabla);
            Assert.DoesNotContain("2333.78", volcado, StringComparison.Ordinal);
            Assert.DoesNotContain("2012.33", volcado, StringComparison.Ordinal);
        }

        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'autorizacion' AND accion = 'solicitar'"));

        // Quien autoriza ve el importe, las formas y la huella, y su autorización sirve solo para esa diferencia.
        var visto = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", m.Supervisor);
        Assert.Equal(2333.78m, visto.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        Assert.Contains("efectivo", visto.Texto, StringComparison.Ordinal);
        Assert.Contains("tarjeta", visto.Texto, StringComparison.Ordinal);
        Assert.NotEqual(Guid.Empty.ToString(), visto.Propiedad("documentoId"));
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/core/autorizaciones?estado=pendiente", m.Supervisor)).Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Supervisor, new { motivo = "Se recontó" })).Estado);
        Assert.Equal("core.autorizacion.no_valida", (await e.CorteAsync(m.Cajero, turno, 1, 5m, autorizacion: Guid.Parse(solicitud))).Codigo);
        var cierre = await e.PublicarAsync(
            $"/api/v1/pos/turnos/{turno}/corte", m.Cajero,
            new { corteId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 0m }, new { formaPagoId = "tarjeta", importe = 0m } }, version = 1, autorizacionId = Guid.Parse(solicitud) });
        Assert.Equal(HttpStatusCode.Created, cierre.Estado);

        // Ya cerrado, el cajero ve lo esperado.
        Assert.Equal(777.77m + 1234.56m, cierre.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC153_quien_corta_y_puede_autorizar_ve_la_diferencia_como_hasta_hoy()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var caja2 = await e.CajaAsync(m.Admin, "C2");
        var turno = await e.TurnoAsync(m.Supervisor, caja2, 50m);

        // Tiene pos.corte.autorizar_diferencia: ve el esperado de su turno abierto y no se le pide autorizar a otro.
        Assert.Equal(50m, (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo"));
        var cierre = await CortarComoAsync(m, m.Supervisor, turno, 1, 40m, null);
        Assert.Equal(HttpStatusCode.Created, cierre.Estado);
        Assert.Equal(-10m, cierre.Cuerpo.GetProperty("corte").GetProperty("diferenciaTotal").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC153_el_corte_ajeno_sigue_las_reglas_del_corte_normal_y_la_diferencia_la_ve_quien_autoriza_no_quien_corta()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 2417.63m);

        // Un cajero sin permiso de autorizar, que no es el del turno, no lo corta ni se entera de nada.
        var ajeno = await CortarComoAsync(m, m.Otro, turno, 1, 0m, "Prueba");
        Assert.Equal(HttpStatusCode.NotFound, ajeno.Estado);
        // Con decimales: un número entero corto puede salir dentro de un identificador al azar (L42).
        Assert.DoesNotContain("2417.63", ajeno.Texto, StringComparison.Ordinal);

        // Versión vieja y turno ya cerrado se responden como en el corte normal.
        Assert.Equal("core.version_obsoleta", (await CortarComoAsync(m, m.Supervisor, turno, 9, 2417.63m, "Cierre del día")).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await CortarComoAsync(m, m.Supervisor, turno, 1, 2417.63m, "Cierre del día")).Estado);
        Assert.Equal("pos.turno.transicion_invalida", (await CortarComoAsync(m, m.Supervisor, turno, 2, 2417.63m, "Cierre del día")).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC153_diez_retiros_rechazados_dejan_diez_registros_con_su_importe_y_ningun_movimiento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 123.45m);
        for (var i = 1; i <= 10; i++)
        {
            var r = await e.MovimientoAsync(m.Cajero, turno, "retiro", 500.37m + i, m.Motivo);
            Assert.Equal("pos.movimiento.excede_efectivo", r.Codigo);
        }

        Assert.Equal(0, await e.ContarAsync("pos_movimiento_caja"));
        Assert.Equal(10, await e.ContarAsync("core_bitacora", "entidad = 'pos_movimiento_caja' AND accion = 'rechazar'"));
        var volcado = await e.VolcarAsync("core_bitacora");
        Assert.Contains("510.37", volcado, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.movimiento.registrado'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_DEC149_cortar_un_turno_ajeno_exige_los_dos_permisos_realizar_y_autorizar_la_diferencia()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        // Solo autorizar la diferencia, sin poder realizar cortes: la ruta lo rechaza. Solo realizar, sin autorizar: el turno ajeno no existe para él.
        var soloAutoriza = await e.ConPermisosAsync("soloautoriza", PermisosDeCaja.CorteAutorizarDiferencia);
        Assert.Equal(HttpStatusCode.Forbidden, (await CortarComoAsync(m, soloAutoriza, turno, 1, 100m, "Sin permiso de cortar")).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await CortarComoAsync(m, m.Otro, turno, 1, 100m, "Sin permiso de ver todo")).Estado);
        Assert.Equal("abierto", (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor)).Propiedad("estado"));
        var ambos = await e.ConPermisosAsync("ambos", PermisosDeCaja.CorteRealizar, PermisosDeCaja.CorteAutorizarDiferencia);
        Assert.Equal(HttpStatusCode.Created, (await CortarComoAsync(m, ambos, turno, 1, 100m, "Tiene los dos permisos")).Estado);
    }
}

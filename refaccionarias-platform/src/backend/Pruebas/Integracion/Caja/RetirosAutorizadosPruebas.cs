using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>CP-POS-59, SPEC-POS-001 N7 (provisional; DEC-234): retiros y salidas de caja piden pos.movimiento.autorizar_retiro; la entrada no. Datos ficticios.</summary>
public sealed class RetirosAutorizadosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Cajero, string SoloCorte, string Autoriza, string Turno, string Motivo);

    private async Task<Marco> PrepararAsync(string quien)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        // Literales propios: el cajero real, quien solo ve el corte y quien autoriza retiros.
        var cajero = await e.ConPermisosAsync("cajero", "pos.turno.abrir", "pos.movimiento.registrar", "pos.corte.realizar");
        var soloCorte = await e.ConPermisosAsync("solocorte", "pos.turno.abrir", "pos.movimiento.registrar", "pos.corte.realizar", "pos.corte.autorizar_diferencia");
        var autoriza = await e.ConPermisosAsync("autoriza", "pos.turno.abrir", "pos.movimiento.registrar", "pos.movimiento.autorizar_retiro");
        await e.FormasAsync(admin);
        var caja = await e.CajaAsync(admin);
        var token = quien switch { "cajero" => cajero, "solocorte" => soloCorte, _ => autoriza };
        var turno = await e.TurnoAsync(token, caja, 500m);
        return new Marco(e, cajero, soloCorte, autoriza, turno, await e.MotivoAsync(admin));
    }

    private static string Quien(Marco m, string q) => q switch { "cajero" => m.Cajero, "solocorte" => m.SoloCorte, _ => m.Autoriza };

    [Theory(Timeout = 240_000)]
    [InlineData("cajero", "retiro")]
    [InlineData("cajero", "salida")]
    [InlineData("solocorte", "retiro")]
    [InlineData("solocorte", "salida")]
    public async Task CP_POS_59_BR_CORE_003_sin_el_permiso_de_autorizar_retiros_un_retiro_o_una_salida_son_403_y_no_se_guardan(string quien, string tipo)
    {
        var m = await PrepararAsync(quien);
        using var e = m.E;
        var r = await e.MovimientoAsync(Quien(m, quien), m.Turno, tipo, 10m, m.Motivo);

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, r.Codigo));
        Assert.Contains("pos.movimiento.autorizar_retiro", r.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("pos_movimiento_caja"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.movimiento.registrado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'pos_movimiento_caja' AND accion = 'rechazar' AND CAST(valores_nuevos AS CHAR) LIKE '%core.permiso.denegado%'"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("cajero")]
    [InlineData("solocorte")]
    [InlineData("autoriza")]
    public async Task CP_POS_59_la_entrada_no_pide_autorizacion(string quien)
    {
        var m = await PrepararAsync(quien);
        using var e = m.E;
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(Quien(m, quien), m.Turno, "entrada", 10m, m.Motivo)).Estado);
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'pos_movimiento_caja' AND JSON_TYPE(JSON_EXTRACT(valores_nuevos, '$.autorizadoPor')) = 'STRING'"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("retiro")]
    [InlineData("salida")]
    public async Task CP_POS_59_quien_tiene_el_permiso_registra_sin_solicitud_y_queda_quien_autorizo_en_bitacora_y_evento(string tipo)
    {
        var m = await PrepararAsync("autoriza");
        using var e = m.E;
        var r = await e.MovimientoAsync(m.Autoriza, m.Turno, tipo, 40m, m.Motivo);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(1, await e.ContarAsync("pos_movimiento_caja", $"tipo = '{tipo}'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'pos_movimiento_caja' AND accion = 'registrar' AND JSON_TYPE(JSON_EXTRACT(valores_nuevos, '$.autorizadoPor')) = 'STRING'"));
        // El valor es el de quien registró y autorizó, en la bitácora y en el evento.
        var quien = await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(creado_por)) FROM pos_movimiento_caja");
        Assert.Equal(quien, await e.ConsultarEscalarAsync<string>("SELECT LOWER(JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.autorizadoPor'))) FROM core_bitacora WHERE entidad = 'pos_movimiento_caja' AND accion = 'registrar'"));
        Assert.Equal(quien, await e.ConsultarEscalarAsync<string>("SELECT LOWER(JSON_UNQUOTE(JSON_EXTRACT(CAST(cuerpo AS CHAR), '$.autorizadoPor'))) FROM syn_bandeja_salida WHERE tipo = 'pos.movimiento.registrado'"));
        Assert.Equal(0, await e.ContarAsync("core_autorizacion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_POS_59_BR_POS_001_con_el_permiso_un_retiro_mayor_al_efectivo_sigue_rechazado()
    {
        var m = await PrepararAsync("autoriza");
        using var e = m.E;
        var r = await e.MovimientoAsync(m.Autoriza, m.Turno, "retiro", 500.01m, m.Motivo);
        Assert.Equal("pos.movimiento.excede_efectivo", r.Codigo);
    }
}

using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-191 (aviso 4 de la segunda revisión de IT-171; DEC-204, D-04): devolver un anticipo <b>en efectivo</b> por caja (<c>POST /pos/reembolsos</c>), pedido por un cajero y autorizado
/// por «Gerente de sucursal» o «Supervisor»; quien no tiene <c>ven.anticipo.autorizar</c> no lo autoriza (BR-VEN-012, BR-CORE-004, BR-CORE-011).
/// Cada usuario lleva una copia del rol de origen con alcance de la sucursal. Datos ficticios; rutas y códigos con literales propios (L4).
/// </summary>
public sealed class ReembolsoDeAnticipoPorRolPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(MarcoDeCobro M, string Cajero, string Turno, string Motivo, string Anticipo, string Pago, int Version);

    private static async Task<(string Id, string Token)> ConRolDeOrigenAsync(EscenarioDeSesion e, string usuario, string rol)
    {
        var copia = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) SELECT UUID_TO_BIN('{copia}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{rol} de {usuario}', 0, UTC_TIMESTAMP(3) FROM core_rol WHERE es_semilla = 1 AND nombre = '{rol}'");
        await e.EjecutarAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{copia}'), rp.permiso_id, rp.limite, UTC_TIMESTAMP(3) FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id WHERE r.es_semilla = 1 AND r.nombre = '{rol}'");
        var alta = await e.CrearUsuarioAsync(usuario);
        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{alta.Id}'), UUID_TO_BIN('{copia}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        await e.LiberarDelCambioDeContrasenaAsync(alta.Id);
        return (alta.Id.ToString(), await e.TokenDeAsync(usuario));
    }

    /// <summary>Un cajero con turno (fondo 500) recibe en efectivo un anticipo de 417.63.</summary>
    private async Task<Mundo> PrepararAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await m.E.SerieAsync(m.T.Admin, "ven.anticipo");
        var motivo = EscenarioVentas.NuevoId();
        await m.E.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DESISTE', 'Desiste', 'devolucionAnticipo', 1, UTC_TIMESTAMP(3))");
        var cliente = await m.E.ClienteAsync(m.T, "Cliente que desiste en caja");
        var cajero = (await ConRolDeOrigenAsync(m.E, "cajero-it191", "Cajero")).Token;
        var turno = await m.TurnoAbiertoAsync(cajero, m.Caja2, 500m);
        var anticipo = EscenarioVentas.NuevoId();
        var cobrado = await m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", cajero,
            new { documentoTipo = "ven.anticipo", documentoId = anticipo, pagos = new[] { MarcoDeCobro.Pago("efectivo", 417.63m) }, anticipo = new { importe = 417.63m, clienteId = cliente, observaciones = "Prueba" } }, null);
        Assert.True(cobrado.Estado == HttpStatusCode.Created, cobrado.Texto);
        var pago = cobrado.Cuerpo.GetProperty("pagos")[0].GetProperty("pagoId").GetString()!;
        var version = (await m.E.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", cajero)).Cuerpo.GetProperty("version").GetInt32();
        return new Mundo(m, cajero, turno, motivo, anticipo, pago, version);
    }

    private static object Reembolso(Mundo w, string operacion, Guid pago, string[]? autorizaciones) => new
    {
        tipo = "anticipo",
        operacionId = operacion,
        anticipoId = w.Anticipo,
        motivoId = w.Motivo,
        observaciones = "Desiste",
        version = w.Version,
        reembolsos = new[] { new { pagoId = pago, compensaAPagoId = w.Pago, formaPagoId = "efectivo", importe = 417.63m, referencia = (string?)null } },
        autorizacionIds = autorizaciones,
    };

    private static Task<RespuestaHttp> ReembolsarAsync(Mundo w, object cuerpo) => w.M.E.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", w.Cajero, cuerpo, null);

    private static Task<RespuestaHttp> AprobarAsync(Mundo w, string solicitud, string quien) =>
        w.M.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien, new { motivo = "Autorizado en la prueba" });

    private static async Task SinDineroDevueltoAsync(Mundo w)
    {
        Assert.Equal(0, await w.M.E.ContarAsync("pos_pago", "importe < 0"));
        Assert.Equal(0, await w.M.E.ContarAsync("ven_anticipo_aplicacion"));
        Assert.Equal(417.63m, (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{w.Anticipo}", w.Cajero)).Cuerpo.GetProperty("saldo").GetDecimal());
    }

    [Theory(Timeout = 300_000)]
    [InlineData("Gerente de sucursal")]
    [InlineData("Supervisor")]
    public async Task BR_VEN_012_BR_CORE_004_D04_gerente_y_supervisor_autorizan_devolver_en_efectivo_el_anticipo_que_pidio_el_cajero(string rol)
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var autoriza = await ConRolDeOrigenAsync(w.M.E, "autoriza-it191", rol);
        var operacion = EscenarioVentas.NuevoId();
        var pago = Guid.CreateVersion7();

        var pedida = await ReembolsarAsync(w, Reembolso(w, operacion, pago, null));
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        await SinDineroDevueltoAsync(w);

        var aprobada = await AprobarAsync(w, solicitud, autoriza.Token);
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var hecho = await ReembolsarAsync(w, Reembolso(w, operacion, pago, [solicitud]));
        Assert.True(hecho.Estado == HttpStatusCode.Created, hecho.Texto);

        Assert.Equal(1, await w.M.E.ContarAsync("pos_pago", $"importe = -417.63 AND forma_pago_id = 'efectivo' AND turno_id = UUID_TO_BIN('{w.Turno}')"));
        Assert.Equal(0m, (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{w.Anticipo}", w.Cajero)).Cuerpo.GetProperty("saldo").GetDecimal());
        var esperado = (await w.M.E.ObtenerAsync($"/api/v1/pos/turnos/{w.Turno}", w.M.Supervisor)).Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo");
        Assert.Equal(500m, esperado);
        Assert.Equal(1, await w.M.E.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND estado = 'usada' AND autorizador_id = UUID_TO_BIN('{autoriza.Id}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_004_D04_sin_ven_anticipo_autorizar_no_se_aprueba_ni_sale_efectivo_403()
    {
        var w = await PrepararAsync();
        using var marco = w.M;
        var otroCajero = (await ConRolDeOrigenAsync(w.M.E, "otro-cajero-it191", "Cajero")).Token;
        var operacion = EscenarioVentas.NuevoId();
        var pago = Guid.CreateVersion7();

        var pedida = await ReembolsarAsync(w, Reembolso(w, operacion, pago, null));
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;

        var negada = await AprobarAsync(w, solicitud, otroCajero);
        Assert.True(negada.Estado == HttpStatusCode.Forbidden, negada.Texto);
        Assert.Equal("core.permiso.denegado", negada.Codigo);
        var sinAprobar = await ReembolsarAsync(w, Reembolso(w, operacion, pago, [solicitud]));
        // La solicitud sigue pendiente: el reintento con ella es un rechazo de regla, no cualquier cosa distinta de 201 (ni un 500).
        Assert.True(sinAprobar.Estado == HttpStatusCode.UnprocessableEntity, sinAprobar.Texto);
        Assert.Equal("core.autorizacion.no_valida", sinAprobar.Codigo);
        Assert.Equal(1, await w.M.E.ContarAsync("core_autorizacion", "estado = 'pendiente'"));
        await SinDineroDevueltoAsync(w);
    }
}

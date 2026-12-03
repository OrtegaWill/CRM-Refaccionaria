using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>Quien cancela y devuelve, quien autoriza y los motivos de la prueba (IT-050). Todo ficticio.</summary>
internal sealed record MundoDeCorrecciones(EscenarioDeSesion E, Tienda T, string Cajero, string Gerente, string AdminFin, string MotivoCancelar, string MotivoDevolver);

/// <summary>Ayudas de las pruebas de cancelaciones y devoluciones (SPEC-VEN-003 §5.1): los literales de rutas y cuerpos van escritos aquí (L4).</summary>
internal static class EscenarioCorrecciones
{
    public static async Task<MundoDeCorrecciones> CrearAsync(MySqlDesechable mysql, string migraciones, Fallas? fallas = null)
    {
        var e = await EscenarioVentas.CrearAsync(mysql, migraciones, fallas);
        var t = await e.TiendaAsync();
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.venta.cancelar", "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.cancelacion.autorizar", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin");
        await e.SerieAsync(t.Admin, "ven.devolucion");
        var cancelar = EscenarioVentas.NuevoId();
        var devolver = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(Motivo(cancelar, "CANCEL", "cancelacionVenta"));
        await e.EjecutarAsync(Motivo(devolver, "DEVOL", "devolucionVenta"));
        return new MundoDeCorrecciones(e, t, cajero, gerente, adminFin, cancelar, devolver);
    }

    private static string Motivo(string id, string clave, string tipo) =>
        $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{clave}', 'Motivo {clave}', '{tipo}', 1, UTC_TIMESTAMP(3))";

    /// <summary>Vende (sin cobro: queda pendiente de cobro) y devuelve el identificador del documento.</summary>
    public static async Task<string> VenderAsync(this MundoDeCorrecciones m, IReadOnlyList<LineaDePrueba> lineas, string? cliente = null, bool aCredito = false)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await m.E.CalcularYVenderAsync(m.Cajero, id, lineas, cliente, aCredito);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    /// <summary>Lo que POS haría al cobrar: aplica un pago al documento dentro de una transacción.</summary>
    public static async Task CobrarAsync(this MundoDeCorrecciones m, string documento, decimal importe)
    {
        var r = await m.E.EnProcesoAsync(m.Cajero, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(documento), Guid.CreateVersion7(), importe, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
    }

    public static async Task<int> VersionAsync(this MundoDeCorrecciones m, string documento) =>
        (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.Cajero)).Cuerpo.GetProperty("version").GetInt32();

    public static async Task<string> AprobarSolicitudAsync(this MundoDeCorrecciones m, RespuestaHttp pedida)
    {
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var r = await m.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Gerente, new { motivo = "Autorizado en la prueba" });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return solicitud;
    }

    public static Task<RespuestaHttp> CancelarAsync(this MundoDeCorrecciones m, string documento, int version, string? cancelacionId = null, string? autorizacion = null, string? motivo = null, string? clave = null) =>
        m.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/ven/documentos/{documento}/cancelar", m.Cajero,
            new { cancelacionId = cancelacionId ?? EscenarioVentas.NuevoId(), motivoId = motivo ?? m.MotivoCancelar, observaciones = "Prueba", autorizacionId = autorizacion, version }, clave);

    /// <summary>Cancela como lo haría la pantalla: pide, el gerente aprueba y se reenvía con la autorización.</summary>
    public static async Task<RespuestaHttp> CancelarAutorizadaAsync(this MundoDeCorrecciones m, string documento, int? version = null, string? cancelacionId = null)
    {
        var v = version ?? await m.VersionAsync(documento);
        var id = cancelacionId ?? EscenarioVentas.NuevoId();
        var pedida = await m.CancelarAsync(documento, v, id);
        return await m.CancelarAsync(documento, v, id, await m.AprobarSolicitudAsync(pedida));
    }

    public static object Linea(string linea, decimal cantidad, string? destino = "vendible", string? almacen = null) => new { lineaId = linea, cantidad, destino, almacenId = almacen };

    public static Task<RespuestaHttp> CalcularDevolucionAsync(this MundoDeCorrecciones m, string documento, object[] lineas, string resolucion = "reembolso") =>
        m.E.PublicarAsync("/api/v1/ven/devoluciones/calcular", m.Cajero, new { documentoId = documento, lineas, resolucion });

    public static Task<RespuestaHttp> DevolverAsync(
        this MundoDeCorrecciones m, string documento, int version, object[] lineas, string resolucion = "saldoFavor", string? devolucionId = null, string[]? autorizaciones = null, string? motivo = null, string? clave = null) =>
        m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/devoluciones", m.Cajero,
            new { devolucionId = devolucionId ?? EscenarioVentas.NuevoId(), documentoId = documento, lineas, resolucion, motivoId = motivo ?? m.MotivoDevolver, observaciones = "Prueba", autorizacionIds = autorizaciones, version }, clave);

    /// <summary>Devuelve como la pantalla: pide (428), el gerente aprueba y se reenvía.</summary>
    public static async Task<RespuestaHttp> DevolverAutorizadaAsync(
        this MundoDeCorrecciones m, string documento, object[] lineas, string resolucion = "saldoFavor", string? devolucionId = null, int? version = null)
    {
        var v = version ?? await m.VersionAsync(documento);
        var id = devolucionId ?? EscenarioVentas.NuevoId();
        var pedida = await m.DevolverAsync(documento, v, lineas, resolucion, id);
        if (pedida.Estado != HttpStatusCode.PreconditionRequired)
        {
            return pedida;
        }

        return await m.DevolverAsync(documento, v, lineas, resolucion, id, [await m.AprobarSolicitudAsync(pedida)]);
    }

    /// <summary>Identificador del documento por cobrar de FIN que nació de la venta (no es el de la venta).</summary>
    public static async Task<Guid> PorCobrarAsync(this MundoDeCorrecciones m, string documento) =>
        Guid.Parse(await m.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM fin_documento_cobrar WHERE documento_venta_id = UUID_TO_BIN('{documento}')"));

    public static async Task<decimal> SaldoFinAsync(this MundoDeCorrecciones m, string documento) =>
        await m.E.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_cobrar WHERE documento_venta_id = UUID_TO_BIN('{documento}')");

    public static async Task<decimal> SaldoFavorAsync(this MundoDeCorrecciones m, string cliente) =>
        (await m.E.EnProcesoAsync(m.Cajero, async s => Resultado.Correcto(await s.GetRequiredService<ISaldosFavor>().ConsultarAsync(Guid.Parse(cliente), CancellationToken.None)))).Valor.SaldoTotal;

    /// <summary>Sin ninguna propiedad ni valor de costo en la respuesta (criterio 9).</summary>
    public static void AssertSinCosto(RespuestaHttp r, params string[] valoresDeCosto)
    {
        Assert.DoesNotContain("costo", r.Texto, StringComparison.OrdinalIgnoreCase);
        foreach (var valor in valoresDeCosto)
        {
            Assert.DoesNotContain(valor, r.Texto, StringComparison.Ordinal);
        }
    }
}

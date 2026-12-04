using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-224, CM-1 (arquitectura-modular §6): cancelar y devolver no omiten su parte de INV ni de FIN. Si la venta movió inventario o es a crédito y el módulo está apagado, 422 sin dejar nada.
/// El módulo se apaga escribiendo su estado, como quedó en una instalación anterior a esta regla. Literales propios (L4). Datos ficticios.
/// </summary>
public sealed class CorreccionesSinModuloPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MundoDeCorrecciones> MundoAsync() => EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Task ModuloAsync(MundoDeCorrecciones m, string modulo, bool habilitado) =>
        m.E.EjecutarAsync(
            $"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{modulo}', {(habilitado ? 1 : 0)}, UTC_TIMESTAMP(3)) "
            + $"ON DUPLICATE KEY UPDATE habilitado = {(habilitado ? 1 : 0)}");

    private static async Task<string> LineaDeAsync(MundoDeCorrecciones m, string doc) =>
        (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

    private static async Task AssertRechazadasAsync(MundoDeCorrecciones m, string doc, string codigo)
    {
        var linea = await LineaDeAsync(m, doc);
        var version = await m.VersionAsync(doc);
        object[] sinReingreso = [EscenarioCorrecciones.Linea(linea, 1m, "noReingresa")];
        var respuestas = new[]
        {
            await m.CancelarAsync(doc, version),
            await m.CalcularDevolucionAsync(doc, sinReingreso),
            await m.DevolverAsync(doc, version, sinReingreso),
        };
        foreach (var r in respuestas)
        {
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
            Assert.Equal(codigo, r.Codigo);
        }

        Assert.Equal(0, await m.E.ContarAsync("ven_cancelacion"));
        Assert.Equal(0, await m.E.ContarAsync("ven_devolucion"));
        Assert.Equal(0, await m.E.ContarAsync("ven_documento", "estado = 'cancelado'"));
        Assert.Equal(version, await m.VersionAsync(doc));
    }

    [Fact(Timeout = 240_000)]
    public async Task CM_1_una_venta_que_movio_inventario_no_se_cancela_ni_se_devuelve_con_INV_apagado()
    {
        var m = await MundoAsync();
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "CM1-INV", 100m, existencia: 20m, costo: 41.37m);
        var doc = await m.VenderAsync([new(p, 3m)]);

        await ModuloAsync(m, "inv", habilitado: false);
        await AssertRechazadasAsync(m, doc, "ven.inventario.modulo_no_disponible");

        // Una venta hecha ya sin INV no movió nada: se cancela como siempre.
        var sinMovimiento = await m.VenderAsync([new(p, 1m)]);
        var cancelada = await m.CancelarAutorizadaAsync(sinMovimiento);
        Assert.True(cancelada.Estado == HttpStatusCode.Created, cancelada.Texto);

        await ModuloAsync(m, "inv", habilitado: true);
        var ahora = await m.CancelarAutorizadaAsync(doc);
        Assert.True(ahora.Estado == HttpStatusCode.Created, ahora.Texto);
        Assert.Equal(20m, await m.E.ExistenciaAsync(p, m.T.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task CM_1_una_venta_a_credito_no_se_cancela_ni_se_devuelve_con_FIN_apagado()
    {
        var m = await MundoAsync();
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "CM1-FIN", 100m, existencia: 20m, costo: 41.37m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente a crédito");
        _ = await m.E.LineaOkAsync(m.AdminFin, cliente, 5000m, 30);
        var doc = await m.VenderAsync([new(p, 3m)], cliente, aCredito: true);
        var saldo = await m.SaldoFinAsync(doc);

        await ModuloAsync(m, "fin", habilitado: false);
        await AssertRechazadasAsync(m, doc, "ven.credito.modulo_no_disponible");
        Assert.Equal(saldo, await m.SaldoFinAsync(doc));
        Assert.Equal(17m, await m.E.ExistenciaAsync(p, m.T.Almacen));

        await ModuloAsync(m, "fin", habilitado: true);
        var ahora = await m.CancelarAutorizadaAsync(doc);
        Assert.True(ahora.Estado == HttpStatusCode.Created, ahora.Texto);
        Assert.Equal(0m, await m.SaldoFinAsync(doc));
    }
}

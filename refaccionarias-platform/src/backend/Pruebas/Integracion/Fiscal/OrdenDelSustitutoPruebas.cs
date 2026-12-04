using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Aplicacion;
using Plataforma.Fiscal.Aplicacion.Comprobantes;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 puntos 8 y 13: la cola que anota el timbrado de un sustituto y la cancelación de ese sustituto bloquean en el mismo orden (original y después sustituto).
/// La prueba arma el cruce reteniendo la entrada de la cola con una conexión aparte; cancelar se llama sin la repetición de la ruta, así que un 1213 sube como excepción.
/// </summary>
public sealed class OrdenDelSustitutoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task BR_FIS_002_anotar_el_timbrado_del_sustituto_y_cancelarlo_a_la_vez_no_se_interbloquean()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var token = await EscenarioFiscal.UsuarioAsync(e, "cancela", "fis.factura.cancelar", "fis.comprobante.consultar");
        var original = await m.ComprobanteAsync();
        _ = await m.ProcesarAsync();
        Assert.Equal("timbrado", await m.EstadoAsync(original));
        var sustituto = Guid.CreateVersion7();
        var r = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{original}/sustituir", token,
            new { comprobanteId = sustituto, usoCfdi = "G03", formaPago = "01", observaciones = "Corregida en la prueba", version = await VersionAsync(e, original) },
            Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var version = await VersionAsync(e, sustituto);
        var entrada = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{sustituto}')");

        // Al enviar (sin transacción abierta) otra conexión retiene la entrada: la cola se detendrá al anotar, ya con sus comprobantes bloqueados.
        await using var retencion = new MySqlConnection(e.Cadena);
        MySqlTransaction? retenida = null;
        m.Espia.Observador = async () =>
        {
            await retencion.OpenAsync();
            retenida = await retencion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
            await using var orden = new MySqlCommand($"SELECT id FROM fis_cola WHERE id = UUID_TO_BIN('{entrada}') FOR UPDATE", retencion, retenida);
            _ = await orden.ExecuteScalarAsync();
            return string.Empty;
        };

        var cola = Task.Run(m.VueltaAsync);
        await EsperarBloqueadasAsync(e, 1);
        var cancelacion = Task.Run(() => e.EnOperacionAsync(async s =>
        {
            var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None);
            Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
            return await s.GetRequiredService<CancelarComprobante>().CancelarAsync(
                sesion.Valor, sustituto, new PeticionDeCancelacion(Guid.CreateVersion7(), "02", "A la vez que la cola", null, version), CancellationToken.None);
        }));
        await EsperarBloqueadasAsync(e, 2);
        await retenida!.CommitAsync();

        var falloDeCola = await Record.ExceptionAsync(() => cola);
        var falloDeCancelacion = await Record.ExceptionAsync(() => cancelacion);
        Assert.True(falloDeCola is null && falloDeCancelacion is null, $"Interbloqueo. Cola: {falloDeCola?.Message} | Cancelación: {falloDeCancelacion?.Message}");

        // La cola gana: el sustituto queda timbrado, la 01 del original pedida una vez, y la cancelación ve la versión vieja sin escribir nada.
        var c = await cancelacion;
        Assert.False(c.EsCorrecto);
        Assert.Equal("core.version_obsoleta", c.Error!.Codigo);
        Assert.Equal("timbrado", await m.EstadoAsync(sustituto));
        Assert.Equal("cancelacionEnProceso", await m.EstadoAsync(original));
        Assert.Equal(1, await e.ContarAsync("fis_cola", $"operacion = 'cancelar' AND comprobante_id = UUID_TO_BIN('{original}')"));
        Assert.Equal(0, await e.ContarAsync("fis_cola", $"operacion = 'cancelar' AND comprobante_id = UUID_TO_BIN('{sustituto}')"));
    }

    private static Task<int> VersionAsync(EscenarioDeSesion e, Guid comprobante) =>
        e.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{comprobante}')");

    /// <summary>Espera, con tope, a que haya al menos <paramref name="esperas"/> transacciones de esta base esperando un bloqueo; la conexión que pregunta no cuenta.</summary>
    private static async Task EsperarBloqueadasAsync(EscenarioDeSesion e, int esperas)
    {
        var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");
        for (var i = 0; i < 200; i++)
        {
            var n = await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}' AND p.id <> CONNECTION_ID()");
            if (n >= esperas)
            {
                return;
            }

            await Task.Delay(150);
        }

        Assert.Fail($"No llegaron a esperar {esperas} transacciones.");
    }
}

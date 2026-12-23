using System.Globalization;
using Plataforma.Anfitrion.Central;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-713 (SPEC-INS-002 §2.1; CA-11; BR-CORE-003): <c>registrar-respaldo</c> avanza <c>purgable_hasta</c> con un respaldo verificado, nunca lo baja, nunca pasa
/// de lo recibido, respeta la época y deja bitácora solo si cambió. Dos sucursales A y B de una misma empresa, en época 1. Literales propios (L4).
/// </summary>
public sealed class RespaldoDelCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid A = EscenarioDeSesion.SucursalId;
    private static readonly Guid B = EscenarioDeSesion.OtraSucursalId;

    private static string Pg(Guid g) => $"UUID_TO_BIN('{g}')";

    private static async Task<EscenarioCentral> ConEstadoAsync(EscenarioCentral c, long recibidoA = 50, long recibidoB = 30)
    {
        foreach (var (sucursal, recibido) in new[] { (A, recibidoA), (B, recibidoB) })
        {
            _ = await c.EjecutarSqlAsync(
                "INSERT INTO syn_estado_sucursal (sucursal_id, empresa_id, epoca, recibido_hasta, aplicado_hasta, purgable_hasta, actualizado_en) VALUES ("
                + $"{Pg(sucursal)}, {Pg(EscenarioDeSesion.EmpresaId)}, 1, {recibido.ToString(CultureInfo.InvariantCulture)}, 0, 0, UTC_TIMESTAMP(3))");
        }

        return c;
    }

    private static async Task<long> PurgableAsync(EscenarioCentral c, Guid sucursal) =>
        Convert.ToInt64(await c.EscalarAsync($"SELECT purgable_hasta FROM syn_estado_sucursal WHERE sucursal_id = {Pg(sucursal)}"), CultureInfo.InvariantCulture);

    private static async Task<long> BitacorasAsync(EscenarioCentral c) =>
        Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'purgable_avanzado'"), CultureInfo.InvariantCulture);

    /// <summary>El hexadecimal crudo de la columna, que es lo que da <c>mysql -N</c> con <c>HEX(sucursal_id)</c>.</summary>
    private static async Task<string> HexAsync(EscenarioCentral c, Guid sucursal) =>
        (string)(await c.EscalarAsync($"SELECT HEX(sucursal_id) FROM syn_estado_sucursal WHERE sucursal_id = {Pg(sucursal)}"))!;

    private static async Task<int> CorrerAsync(EscenarioCentral c, string[] args, string? instantanea, StringWriter? errores = null)
    {
        var archivo = Path.Combine(Path.GetTempPath(), "respaldo-" + Guid.NewGuid().ToString("N") + ".tsv");
        try
        {
            var todos = instantanea is null ? args : [.. args, "--instantanea", archivo];
            if (instantanea is not null)
            {
                await File.WriteAllTextAsync(archivo, instantanea);
            }

            return await ComandosDelCentral.EjecutarAsync(
                todos, new StringWriter(), errores ?? new StringWriter(), b => b.Configuration["Plataforma:BaseDatos:CadenaConexion"] = c.Cadena);
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    private static string Linea(string hex, int epoca, long valor) => $"{hex}\t{epoca.ToString(CultureInfo.InvariantCulture)}\t{valor.ToString(CultureInfo.InvariantCulture)}\n";

    [Fact(Timeout = 300_000)]
    public async Task IT713_7_CA11_sin_respaldo_o_con_respaldo_fallido_nada_avanza_y_no_hay_bitacora()
    {
        await using var c = await ConEstadoAsync(await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto));

        Assert.Equal((0, 0), (await PurgableAsync(c, A), await PurgableAsync(c, B)));
        var hexA = await HexAsync(c, A);

        Assert.Equal(ComandosDelCentral.Correcto, await CorrerAsync(c, ["registrar-respaldo", "--resultado", "fallido"], null));
        Assert.Equal(ComandosDelCentral.Correcto, await CorrerAsync(c, ["registrar-respaldo", "--resultado", "fallido"], Linea(hexA, 1, 50)));
        Assert.Equal((0, 0), (await PurgableAsync(c, A), await PurgableAsync(c, B)));
        Assert.Equal(0L, await BitacorasAsync(c));
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await CorrerAsync(c, ["registrar-respaldo", "--resultado", "correcto"], null));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_7_CA11_un_respaldo_correcto_avanza_cada_sucursal_y_nunca_la_baja()
    {
        await using var c = await ConEstadoAsync(await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var hexA = await HexAsync(c, A);
        var hexB = await HexAsync(c, B);

        Assert.Equal(ComandosDelCentral.Correcto, await CorrerAsync(c, ["registrar-respaldo", "--resultado", "correcto"], Linea(hexA, 1, 50) + Linea(hexB, 1, 30)));
        Assert.Equal((50, 30), (await PurgableAsync(c, A), await PurgableAsync(c, B)));
        Assert.Equal(2L, await BitacorasAsync(c));
        Assert.Equal(
            2L, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'estado_sucursal' AND empresa_id IS NOT NULL AND valores_nuevos LIKE '%purgableHasta%'"), CultureInfo.InvariantCulture));

        // Un valor menor no baja lo que ya hay y no escribe bitácora nueva.
        Assert.Equal(ComandosDelCentral.Correcto, await CorrerAsync(c, ["registrar-respaldo", "--resultado", "correcto"], Linea(hexA, 1, 20)));
        Assert.Equal(50, await PurgableAsync(c, A));
        Assert.Equal(2L, await BitacorasAsync(c));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_7_CA11_la_epoca_distinta_y_el_tope_de_lo_recibido_se_respetan()
    {
        await using var c = await ConEstadoAsync(await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto), recibidoA: 40);
        var hexA = await HexAsync(c, A);

        // Época 1 en la instantánea cuando la fila ya está en la 2: no cambia.
        _ = await c.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET epoca = 2 WHERE sucursal_id = {Pg(A)}");
        Assert.Equal(ComandosDelCentral.Correcto, await CorrerAsync(c, ["registrar-respaldo", "--resultado", "correcto"], Linea(hexA, 1, 40)));
        Assert.Equal(0, await PurgableAsync(c, A));
        Assert.Equal(0L, await BitacorasAsync(c));

        // Recibido 40 y la instantánea dice 60: queda en 40.
        Assert.Equal(ComandosDelCentral.Correcto, await CorrerAsync(c, ["registrar-respaldo", "--resultado", "correcto"], Linea(hexA, 2, 60)));
        Assert.Equal(40, await PurgableAsync(c, A));
        Assert.Equal(1L, await BitacorasAsync(c));
    }

    [Theory(Timeout = 300_000)]
    [InlineData("no-es-hexadecimal\t1\t5\n")]
    [InlineData("{0}\t1\n")]
    [InlineData("{0}\tuno\t5\n")]
    [InlineData("{0}\t1\t-5\n")]
    [InlineData("{0}\t0\t5\n")]
    public async Task IT713_7_CA11_una_linea_mala_sale_con_2_y_no_cambia_ninguna_fila(string mala)
    {
        await using var c = await ConEstadoAsync(await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var hexA = await HexAsync(c, A);
        var hexB = await HexAsync(c, B);

        // La primera línea es buena: la mala, que va después, la anula con todo lo demás.
        var contenido = Linea(hexA, 1, 50) + mala.Replace("{0}", hexB, StringComparison.Ordinal);
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await CorrerAsync(c, ["registrar-respaldo", "--resultado", "correcto"], contenido));

        Assert.Equal((0, 0), (await PurgableAsync(c, A), await PurgableAsync(c, B)));
        Assert.Equal(0L, await BitacorasAsync(c));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_7_una_sucursal_que_no_existe_se_ignora()
    {
        await using var c = await ConEstadoAsync(await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var hexA = await HexAsync(c, A);

        Assert.Equal(
            ComandosDelCentral.Correcto,
            await CorrerAsync(c, ["registrar-respaldo", "--resultado", "correcto"], Linea("0123456789ABCDEF0123456789ABCDEF", 1, 9) + Linea(hexA, 1, 50)));
        Assert.Equal(50, await PurgableAsync(c, A));
        Assert.Equal(1L, await BitacorasAsync(c));
    }

    /// <summary>IT-784 (D5): una instantánea vacía, o solo con líneas en blanco, sale con 0 y no toca ninguna fila ni escribe bitácora.</summary>
    [Theory(Timeout = 300_000)]
    [InlineData("")]
    [InlineData("\n\n")]
    public async Task IT784_3_CA11_una_instantanea_vacia_sale_con_0_y_no_toca_nada(string contenido)
    {
        await using var c = await ConEstadoAsync(await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var estado = "SELECT GROUP_CONCAT(CONCAT_WS('|', HEX(sucursal_id), epoca, recibido_hasta, aplicado_hasta, purgable_hasta, actualizado_en) ORDER BY sucursal_id SEPARATOR ';') FROM syn_estado_sucursal";
        var antes = (string)(await c.EscalarAsync(estado))!;
        var bitacoraAntes = Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora"), CultureInfo.InvariantCulture);
        var archivo = Path.Combine(Path.GetTempPath(), "respaldo-vacio-" + Guid.NewGuid().ToString("N") + ".tsv");
        try
        {
            await File.WriteAllTextAsync(archivo, contenido);
            using var salida = new StringWriter();
            using var errores = new StringWriter();

            var codigo = await ComandosDelCentral.EjecutarAsync(
                ["registrar-respaldo", "--resultado", "correcto", "--instantanea", archivo], salida, errores, b => b.Configuration["Plataforma:BaseDatos:CadenaConexion"] = c.Cadena);

            Assert.Equal(ComandosDelCentral.Correcto, codigo);
            Assert.Equal("Respaldo registrado: 0 sucursales avanzaron, 0 sin cambio." + Environment.NewLine, salida.ToString());
            Assert.Equal(string.Empty, errores.ToString());
        }
        finally
        {
            File.Delete(archivo);
        }

        Assert.Equal(antes, (string)(await c.EscalarAsync(estado))!);
        Assert.Equal(bitacoraAntes, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora"), CultureInfo.InvariantCulture));
        Assert.Equal((0, 0), (await PurgableAsync(c, A), await PurgableAsync(c, B)));
    }
}

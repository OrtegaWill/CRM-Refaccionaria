using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Verificacion;

/// <summary>
/// PI-PLA-06 y PI-PLA-07 (lista de liberación 4.2, 4.5 y 5.3): el comando <c>verificar-datos</c> pasa con datos sanos, falla con saldos, folios o referencias
/// rotos como los dejaría una restauración o una migración mala, y no escribe nada. Corre el punto de entrada real en producción. Datos ficticios.
/// </summary>
public sealed class VerificarDatosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    internal static async Task<(int Salida, string Texto)> VerificarAsync(string cadena, params string[] mas)
    {
        var salida = new StringWriter();
        var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(["verificar-datos", .. mas], salida, errores, (WebApplicationBuilder constructor) =>
        {
            constructor.Environment.EnvironmentName = "Production";
            constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            });
        });
        return (codigo, salida.ToString() + errores);
    }

    /// <summary>Corre el comando y exige que las líneas de los módulos pedidos pasen y que aparezcan las esperadas.</summary>
    internal static async Task ExigirSanosAsync(string cadena, string[] modulos, params string[] esperadas)
    {
        var (_, texto) = await VerificarAsync(cadena);
        foreach (var modulo in modulos)
        {
            Assert.DoesNotContain("FALLA " + modulo + ".", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("FALLA " + modulo + ":", texto, StringComparison.Ordinal);
        }

        foreach (var esperada in esperadas)
        {
            Assert.Contains(esperada, texto, StringComparison.Ordinal);
        }
    }

    /// <summary>Cada comprobación nombrada debe fallar tras la corrupción.</summary>
    internal static async Task ExigirFallasAsync(string cadena, params string[] codigos)
    {
        var (salida, texto) = await VerificarAsync(cadena);
        Assert.True(salida == 1, texto);
        foreach (var codigo in codigos)
        {
            Assert.Contains($"FALLA {codigo}:", texto, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task PI_PLA_06_verificar_datos_pasa_con_datos_sanos_y_falla_con_saldos_folios_o_referencias_rotos_sin_escribir()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var inventarios = await e.AdminAsync("inventarios");
        var almacen = await e.AlmacenAsync(inventarios);
        var unidad = await e.UnidadAsync(inventarios);
        var primero = await e.ProductoAsync(inventarios, unidad, "VRF-1");
        var segundo = await e.ProductoAsync(inventarios, unidad, "VRF-2");
        Assert.True((await e.EntradaAsync(inventarios, primero, almacen, 10m, 5m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(inventarios, segundo, almacen, 4m, 5m)).EsCorrecto);
        var conteo = await e.PublicarAsync("/api/v1/inv/conteos", inventarios, new { almacenId = almacen, tipo = "completo" });
        Assert.True(conteo.Propiedad("id") is not null, conteo.Texto);
        var finanzas = await e.UsuarioFinAsync("finanzas");
        await e.SerieDeAbonosAsync(finanzas);
        await e.SerieAsync(inventarios, "ven.venta");
        var cliente = await e.LineaOkAsync(finanzas, await e.ClienteAsync(finanzas, "Cliente de verificacion"), 10_000m, 30);
        var documento = await e.VentaConFolioAsync(finanzas, cliente, 500m, 1);
        Assert.True((await e.AbonarAsync(finanzas, cliente, 120m)).EsCorrecto);
        var eventos = await e.ContarAsync("syn_bandeja_salida");

        var sana = await VerificarAsync(e.Cadena);

        Assert.True(sana.Salida == 0, sana.Texto);
        Assert.Contains("pasa  inv.saldos: revisados=2 fallas=0", sana.Texto, StringComparison.Ordinal);
        Assert.Contains("pasa  fin.saldos: revisados=1 fallas=0", sana.Texto, StringComparison.Ordinal);
        Assert.Contains("pasa  fin.folios.fin_abono: revisados=1 fallas=0", sana.Texto, StringComparison.Ordinal);
        Assert.Contains("pasa  inv.folios.inv_conteo: revisados=1 fallas=0", sana.Texto, StringComparison.Ordinal);
        Assert.Contains("pasa  core.folios.series:", sana.Texto, StringComparison.Ordinal);
        Assert.Contains("Módulos sin verificación de datos (no se revisaron):", sana.Texto, StringComparison.Ordinal);
        // D-31 (DEC-194): con módulos sin revisar el veredicto es parcial; conserva «Resultado: PASA», que leen los guiones del instalador, y el código 0.
        Assert.Contains("Resultado: PASA (parcial: hay módulos sin revisar).", sana.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Resultado: PASA.", sana.Texto, StringComparison.Ordinal);

        await e.EjecutarAsync($"UPDATE inv_saldo SET existencia = existencia + 3 WHERE concepto_id = UUID_TO_BIN('{primero}')");
        await e.EjecutarAsync($"DELETE FROM inv_saldo WHERE concepto_id = UUID_TO_BIN('{segundo}')");
        await e.EjecutarAsync($"UPDATE fin_documento_cobrar SET saldo = 41 WHERE id = UUID_TO_BIN('{documento.DocumentoPorCobrarId}')");
        await e.EjecutarAsync("UPDATE core_serie_folio SET siguiente = 1, folios_emitidos = 0 WHERE tipo_documento IN ('fin.abono', 'inv.conteo')");
        await e.EjecutarAsync("UPDATE core_serie_folio SET folios_emitidos = siguiente WHERE tipo_documento = 'ven.venta'");
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; UPDATE inv_conteo_linea SET conteo_id = UUID_TO_BIN('00000000-0000-7000-8000-0000000dead1') LIMIT 1; SET FOREIGN_KEY_CHECKS = 1");

        var rota = await VerificarAsync(e.Cadena);

        Assert.True(rota.Salida == 1, rota.Texto);
        foreach (var esperado in new[]
        {
            "FALLA inv.saldos: revisados=1 fallas=1",
            "FALLA inv.saldos.faltantes: revisados=2 fallas=1",
            "FALLA fin.saldos: revisados=1 fallas=1",
            "FALLA fin.folios.fin_abono: revisados=1 fallas=1",
            "FALLA inv.folios.inv_conteo: revisados=1 fallas=1",
            "FALLA core.folios.series:",
            "FALLA inv.huerfanas.inv_conteo_linea.conteo_id: revisados=2 fallas=1",
            "Resultado: FALLA. No se corrigió ningún dato.",
        })
        {
            Assert.Contains(esperado, rota.Texto, StringComparison.Ordinal);
        }

        // Solo lee: ni deja registro de verificación, ni publica, ni corrige.
        Assert.Equal(0, await e.ContarAsync("inv_verificacion"));
        Assert.Equal(0, await e.ContarAsync("fin_verificacion"));
        Assert.Equal(eventos, await e.ContarAsync("syn_bandeja_salida"));
        Assert.Equal(41m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar"));
        Assert.Equal(13m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(existencia) FROM inv_saldo"));

        var mal = await VerificarAsync(e.Cadena, "--corregir", "si");
        Assert.Equal(ComandosDelServidor.UsoIncorrecto, mal.Salida);
    }
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-1273 (SPEC-SYN-005 §5 y §7; pendiente de IT-962): el central conserva a lo más 20 desafíos de emergencia vivos por PC, descarta el más viejo y no
/// toca los de otra PC. Todos se emiten con el caso de uso de la ruta, sin sembrar filas. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class TopeDeDesafiosVivosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    [Fact(Timeout = 300_000)]
    public async Task IT1273_tras_21_desafios_quedan_20_vivos_sin_el_mas_viejo_y_los_de_otra_PC_no_cuentan()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        using var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-1273-1");
        using var otra = await e.Sucursal.NuevaPcActivaAsync(token, "caja-1273-2");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        await AbrirEmergenciaAsync(e);

        // La otra PC pide primero: su desafío es el más viejo de la tabla, así que un tope sin filtro de PC lo borraría.
        var deLaOtra = await EmitirAsync(e, otra.Id, "10.73.1.1");

        // Un origen distinto por emisión (la espera por origen es otro límite) y un segundo entre una y otra: el orden es cierto y ninguno vence.
        var emitidos = new List<string>();
        for (var i = 1; i <= 21; i++)
        {
            emitidos.Add(await EmitirAsync(e, pc.Id, $"10.73.0.{i}"));
        }

        Assert.Equal(21, emitidos.Distinct(StringComparer.Ordinal).Count());

        // Criterio 1: exactamente 20 sin consumir ni vencer.
        Assert.Equal(20, await VivosAsync(e, pc.Id));

        // Criterio 2: falta el primero y están los otros 20, incluido el recién emitido.
        Assert.False(await EstaVivoAsync(e, pc.Id, emitidos[0]), "El desafío más viejo sigue vivo.");
        foreach (var desafio in emitidos.Skip(1))
        {
            Assert.True(await EstaVivoAsync(e, pc.Id, desafio), $"Falta el desafío {emitidos.IndexOf(desafio) + 1} de 21.");
        }

        // Criterio 3: los 21 de la primera no tocaron el de la otra, y emitir para la otra no reduce los de la primera.
        Assert.True(await EstaVivoAsync(e, otra.Id, deLaOtra), "Se descartó el desafío de otra PC.");
        _ = await EmitirAsync(e, otra.Id, "10.73.1.2");
        Assert.Equal(2, await VivosAsync(e, otra.Id));
        Assert.Equal(20, await VivosAsync(e, pc.Id));
        Assert.True(await EstaVivoAsync(e, pc.Id, emitidos[1]), "Emitir para otra PC descartó un desafío de la primera.");
    }

    private static async Task AbrirEmergenciaAsync(SucursalEnlazada e)
    {
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        var abierta = await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>()
            .EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "Servidor caído (prueba ficticia)", CancellationToken.None);
        Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);
    }

    /// <summary>Emite un desafío de emergencia en el central, un segundo después del anterior.</summary>
    private static async Task<string> EmitirAsync(SucursalEnlazada e, Guid pcId, string origen)
    {
        e.Central.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        var r = await alcance.ServiceProvider.GetRequiredService<EmitirDesafioDeEmergencia>().EjecutarAsync(pcId, origen, CancellationToken.None);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        Assert.NotNull(r.Valor.Desafio);
        return r.Valor.Desafio.Desafio;
    }

    private static Task<long> VivosAsync(SucursalEnlazada e, Guid pcId, string condicion = "") =>
        e.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_desafio WHERE pc_id = {Bin(pcId)} AND consumido_en IS NULL "
            + $"AND vence_en > '{e.Central.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}'{condicion}");

    private static async Task<bool> EstaVivoAsync(SucursalEnlazada e, Guid pcId, string desafio) =>
        await VivosAsync(e, pcId, $" AND resumen = UNHEX('{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(desafio)))}')") == 1;
}

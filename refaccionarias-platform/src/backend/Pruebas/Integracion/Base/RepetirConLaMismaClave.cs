using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// Ayuda «repetir con la misma clave» (P-20; regla dura 11, SPEC-CORE-002 §6.3): el servidor confirmó, la respuesta se perdió y el cliente
/// vuelve a enviar lo mismo con la misma <c>Idempotency-Key</c>. Exige que no haya un solo efecto más y que reciba la respuesta original.
/// </summary>
public static class RepetirConLaMismaClave
{
    /// <summary>Efectos comunes a toda operación: se cuentan sus filas, porque la bandeja puede marcar envíos sin que haya un evento nuevo.</summary>
    private static readonly string[] TablasComunes = ["core_bitacora", "syn_bandeja_salida"];

    /// <param name="e">Escenario.</param>
    /// <param name="metodo">Método de la operación que crea o cambia.</param>
    /// <param name="ruta">Ruta.</param>
    /// <param name="token">Sesión de quien la envía.</param>
    /// <param name="cuerpo">Cuerpo; el mismo en los dos envíos.</param>
    /// <param name="tablas">Tablas de negocio que la operación escribe (documento, líneas, movimientos, saldos): se comparan fila por fila.</param>
    /// <returns>La primera respuesta, la «perdida», para seguir la prueba.</returns>
    public static async Task<RespuestaHttp> ExigirSinDuplicarAsync(
        this EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, object? cuerpo, params string[] tablas)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(tablas);
        Assert.NotEmpty(tablas);
        var cabecera = ("Idempotency-Key", Guid.NewGuid().ToString("N"));
        Task<RespuestaHttp> Enviar() => e.EnviarAsync(metodo, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, cabecera);

        var antes = await FotografiarAsync(e, tablas);
        var primera = await Enviar();
        Assert.True(primera.Numero is >= 200 and < 300, $"{metodo} {ruta}: el primer envío debe terminar bien y dio {primera.Numero}: {primera.Texto}");
        var confirmada = await FotografiarAsync(e, tablas);

        // Control: una tabla mal elegida no cambiaría nunca y la comparación de abajo pasaría sin probar nada.
        foreach (var tabla in tablas)
        {
            Assert.True(antes[tabla] != confirmada[tabla], $"{metodo} {ruta}: control. El primer envío no cambió {tabla}; la lista de tablas de la prueba está mal.");
        }

        var segunda = await Enviar();
        var repetida = await FotografiarAsync(e, tablas);

        var duplicadas = confirmada.Keys.Where(t => confirmada[t] != repetida[t]).ToList();
        Assert.True(duplicadas.Count == 0, $"{metodo} {ruta}: repetir con la misma clave duplicó o cambió efectos en: {string.Join(", ", duplicadas)}.");
        Assert.True(
            primera.Estado == segunda.Estado && primera.Texto == segunda.Texto,
            $"{metodo} {ruta}: el reenvío no recibió la respuesta original.{Environment.NewLine}Original ({primera.Numero}): {primera.Texto}{Environment.NewLine}Reenvío ({segunda.Numero}): {segunda.Texto}");
        Assert.True(segunda.Original.Headers.Contains("Idempotency-Replayed"), $"{metodo} {ruta}: el reenvío no viene marcado con Idempotency-Replayed.");
        return primera;
    }

    private static async Task<Dictionary<string, string>> FotografiarAsync(EscenarioDeSesion e, string[] tablas)
    {
        var foto = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var tabla in TablasComunes)
        {
            foto[tabla] = (await e.ContarAsync(tabla)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        foreach (var tabla in tablas)
        {
            foto[tabla] = await e.VolcarAsync(tabla);
        }

        return foto;
    }
}

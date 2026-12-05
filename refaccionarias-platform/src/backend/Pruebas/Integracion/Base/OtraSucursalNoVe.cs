using System.Text.Json;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// Ayuda «otra sucursal no ve» (P-21; BR-CORE-001, BR-CORE-002): un dato de la Sucursal Uno, visto desde la segunda sucursal de la misma
/// empresa por un usuario con permiso. Para empresa u organización ajenas sirve <see cref="PlantillaDeAislamiento"/>. No es para datos que
/// son de toda la empresa (terceros, catálogo).
/// </summary>
public static class OtraSucursalNoVe
{
    /// <param name="e">Escenario.</param>
    /// <param name="propio">Sesión de la Sucursal Uno, dueña del dato.</param>
    /// <param name="ajeno">Sesión de <see cref="SegundaSucursal.UsuarioEnLaSegundaSucursalAsync"/>, con los mismos permisos.</param>
    /// <param name="id">Identificador del recurso de la Sucursal Uno.</param>
    /// <param name="porId">Operaciones sobre el recurso (lectura y escritura), con cuerpo válido: desde la segunda, 404 igual al de un id inexistente.</param>
    /// <param name="listas">Rutas de lista que desde la Sucursal Uno traen el recurso (con filtro o tamaño suficiente).</param>
    /// <param name="tablas">Tablas que las escrituras tocarían: los intentos ajenos las dejan igual.</param>
    public static async Task ExigirOtraSucursalNoVeAsync(
        this EscenarioDeSesion e, string propio, string ajeno, string id,
        IReadOnlyList<OperacionSobreRecurso> porId, IReadOnlyList<string> listas, params string[] tablas)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(porId);
        ArgumentNullException.ThrowIfNull(listas);
        ArgumentNullException.ThrowIfNull(tablas);
        Assert.True(porId.Count + listas.Count > 0, "No hay nada que probar.");
        Assert.True(porId.All(o => o.Metodo == HttpMethod.Get) || tablas.Length > 0, "Con escrituras hay que decir qué tablas no deben cambiar.");
        Task<RespuestaHttp> Ajena(OperacionSobreRecurso o, string de) => e.DesdeLaSegundaAsync(o.Metodo, o.Ruta(de), ajeno, o.Cuerpo?.Invoke(de));

        foreach (var lista in listas)
        {
            var mia = await e.ObtenerAsync(lista, propio);
            Assert.True(mia.Numero == 200 && Contiene(mia, id), $"{lista}: control. La sucursal dueña debe ver el recurso {id}: {mia.Numero} {mia.Texto}");
            var otra = await e.DesdeLaSegundaAsync(HttpMethod.Get, lista, ajeno);
            Assert.True(otra.Numero == 200, $"{lista} desde otra sucursal debe responder 200 y dio {otra.Numero}: {otra.Texto}");
            Assert.False(Contiene(otra, id), $"{lista}: se filtra a otra sucursal el recurso {id}: {otra.Texto}");
        }

        var antes = await FotografiarAsync(e, tablas);
        foreach (var operacion in porId)
        {
            var inventado = Guid.NewGuid().ToString();
            var inexistente = await Ajena(operacion, inventado);
            var respuesta = await Ajena(operacion, id);
            Assert.True(respuesta.Numero == 404, $"{operacion.Nombre}: se filtra a otra sucursal; debe dar 404 y dio {respuesta.Numero}: {respuesta.Texto}");
            Assert.True(
                inexistente.Numero == 404 && SinCorrelacion(inexistente.Texto) == SinCorrelacion(respuesta.Texto),
                $"{operacion.Nombre}: la respuesta de un recurso de otra sucursal se distingue de la de uno inexistente.{Environment.NewLine}Ajeno: {respuesta.Texto}{Environment.NewLine}Inexistente: {inexistente.Texto}");
        }

        Assert.True(antes == await FotografiarAsync(e, tablas), "Un intento desde otra sucursal cambió: " + string.Join(", ", tablas));

        // Control, al final porque las escrituras sí cambian el dato: desde la dueña la ruta existe y la operación es válida.
        foreach (var operacion in porId)
        {
            var mia = await e.EnviarAsync(operacion.Metodo, operacion.Ruta(id), propio, operacion.Cuerpo?.Invoke(id));
            Assert.True(mia.Numero is >= 200 and < 300, $"{operacion.Nombre}: control. Desde la sucursal dueña debe terminar bien y dio {mia.Numero}: {mia.Texto}");
        }
    }

    private static bool Contiene(RespuestaHttp r, string id) => r.Texto.Contains(id, StringComparison.OrdinalIgnoreCase);

    private static async Task<string> FotografiarAsync(EscenarioDeSesion e, string[] tablas)
    {
        var foto = new System.Text.StringBuilder();
        foreach (var tabla in tablas)
        {
            foto.AppendLine(tabla).Append(await e.VolcarAsync(tabla));
        }

        return foto.ToString();
    }

    private static string SinCorrelacion(string cuerpo) =>
        string.Join("|", JsonElement.Parse(cuerpo).EnumerateObject().Where(p => p.Name != "correlacion").Select(p => $"{p.Name}={p.Value.GetRawText()}"));
}

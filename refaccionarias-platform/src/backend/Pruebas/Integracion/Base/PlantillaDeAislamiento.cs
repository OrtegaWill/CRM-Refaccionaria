using System.Text.Json;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>Una operación sobre un recurso que lleva su identificador en la ruta (y, si hace falta, en el cuerpo).</summary>
/// <param name="Nombre">Para el mensaje de falla: qué operación es.</param>
/// <param name="Metodo">Método HTTP.</param>
/// <param name="Ruta">Ruta, dado el identificador del recurso.</param>
/// <param name="Cuerpo">Cuerpo, dado el identificador del recurso; nulo si no lleva.</param>
public sealed record OperacionSobreRecurso(string Nombre, HttpMethod Metodo, Func<string, string> Ruta, Func<string, object?>? Cuerpo = null);

/// <summary>Estado y cuerpo de lo que contestó el servidor, sin depender de HTTP ni de la forma del cliente de la prueba.</summary>
public sealed record RespuestaDeAislamiento(int Estado, string Cuerpo);

/// <summary>
/// Plantilla de prueba de aislamiento, reutilizable por todos los módulos (SPEC-CORE-001 §10; BR-CORE-001; FR-CORE-018). Para cada
/// operación y cada recurso ajeno (de otra empresa u otra organización) exige tres cosas:
/// <list type="number">
/// <item>responde 404: el recurso no existe para quien pregunta;</item>
/// <item>la respuesta es idéntica a la de un identificador inexistente (mismo tipo, código, mensaje y detalle): no hay forma de
/// saber si el recurso ajeno existe.</item>
/// </list>
/// <see cref="ExigirQueNadaCambioAsync"/> agrega que los intentos no cambian la base. Y un control: con un recurso propio la misma operación no responde 404, así la prueba no pasa porque la ruta no exista.
/// </summary>
public static class PlantillaDeAislamiento
{
    /// <param name="enviar">Manda la petición con la sesión del usuario que pregunta.</param>
    /// <param name="operaciones">Operaciones por probar sobre un recurso.</param>
    /// <param name="idsAjenos">Identificadores de recursos que existen pero son de otra empresa u organización.</param>
    /// <param name="idPropio">Identificador de un recurso propio, para el control.</param>
    public static async Task ExigirNoEncontradoAsync(
        Func<HttpMethod, string, object?, Task<RespuestaDeAislamiento>> enviar,
        IReadOnlyList<OperacionSobreRecurso> operaciones,
        IReadOnlyList<string> idsAjenos,
        string idPropio)
    {
        ArgumentNullException.ThrowIfNull(enviar);
        ArgumentNullException.ThrowIfNull(operaciones);
        ArgumentNullException.ThrowIfNull(idsAjenos);
        Assert.NotEmpty(idsAjenos);

        foreach (var operacion in operaciones)
        {
            var inexistente = await enviar(operacion.Metodo, operacion.Ruta(Guid.NewGuid().ToString()), operacion.Cuerpo?.Invoke(Guid.NewGuid().ToString()));
            Assert.True(inexistente.Estado == 404, $"{operacion.Nombre}: un identificador inexistente debe dar 404 y dio {inexistente.Estado}.");

            foreach (var ajeno in idsAjenos)
            {
                var respuesta = await enviar(operacion.Metodo, operacion.Ruta(ajeno), operacion.Cuerpo?.Invoke(ajeno));
                Assert.True(respuesta.Estado == 404, $"{operacion.Nombre} sobre el recurso ajeno {ajeno} debe dar 404 y dio {respuesta.Estado}: {respuesta.Cuerpo}");
                Assert.True(
                    SinCorrelacion(inexistente.Cuerpo) == SinCorrelacion(respuesta.Cuerpo),
                    $"{operacion.Nombre}: la respuesta de un recurso ajeno distingue de la de uno inexistente.{Environment.NewLine}Ajeno: {respuesta.Cuerpo}{Environment.NewLine}Inexistente: {inexistente.Cuerpo}");
            }

            var propio = await enviar(operacion.Metodo, operacion.Ruta(idPropio), operacion.Cuerpo?.Invoke(idPropio));
            Assert.True(propio.Estado != 404, $"{operacion.Nombre}: control. Con un recurso propio no debe dar 404; la ruta o los datos de la prueba están mal. Cuerpo: {propio.Cuerpo}");
        }
    }

    /// <summary>Misma operación sobre los recursos ajenos, para las operaciones que cambian algo: la base queda igual.</summary>
    public static async Task ExigirQueNadaCambioAsync(
        Func<HttpMethod, string, object?, Task<RespuestaDeAislamiento>> enviar,
        IReadOnlyList<OperacionSobreRecurso> operaciones,
        IReadOnlyList<string> idsAjenos,
        Func<Task<string>> fotografia)
    {
        var antes = await fotografia();
        foreach (var operacion in operaciones)
        {
            foreach (var ajeno in idsAjenos)
            {
                await enviar(operacion.Metodo, operacion.Ruta(ajeno), operacion.Cuerpo?.Invoke(ajeno));
            }
        }

        Assert.Equal(antes, await fotografia());
    }

    /// <summary>El cuerpo de error sin la correlación, que es distinta en cada petición.</summary>
    private static string SinCorrelacion(string cuerpo)
    {
        using var documento = JsonDocument.Parse(cuerpo);
        var campos = documento.RootElement.EnumerateObject().Where(p => p.Name != "correlacion").Select(p => $"{p.Name}={p.Value.GetRawText()}");
        return string.Join("|", campos);
    }
}

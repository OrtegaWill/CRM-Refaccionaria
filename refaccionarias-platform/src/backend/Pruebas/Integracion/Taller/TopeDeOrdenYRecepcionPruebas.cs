using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1235 (SPEC-TAL-001 §6.1, ADR-011): el cuerpo válido más grande de «Abrir» y de «Editar recepción» se acepta de verdad, con 201 y 200. Los máximos van como literales (L4):
/// motivo y síntomas de 2000, condiciones y observaciones de 2000, nota de lectura de 300, 100 puntos (el máximo de activos de una lista) con respuesta y nota de 500, y 100
/// pertenencias de 300. El texto es «€»: un carácter y 3 bytes en UTF-8, lo más que ocupa sin escapar, como lo manda la pantalla. Datos ficticios.
/// </summary>
public sealed class TopeDeOrdenYRecepcionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly JsonSerializerOptions SinEscapar = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string T(int n) => new('€', n);

    [Fact(Timeout = 400_000)]
    public async Task IT1235_el_cuerpo_valido_mas_grande_de_abrir_y_de_editar_la_recepcion_no_da_413()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = await m.ListaAsync([.. Enumerable.Range(0, 100).Select(i => (object)new { texto = $"Punto ficticio {i}", tipoRespuesta = "texto", obligatorio = false })]);
        var recepcion = new Dictionary<string, object?>
        {
            ["lecturaUso"] = 9_999_999_999.9999m,
            ["lecturaMenorNota"] = T(300),
            ["nivelCombustible"] = "lleno",
            ["condiciones"] = T(2000),
            ["observaciones"] = T(2000),
            ["listaId"] = lista.Propiedad("id"),
            ["respuestas"] = Enumerable.Range(0, 100).Select(i => new { puntoId = EscenarioTaller.PuntoId(lista, i), respuesta = T(500), nota = T(500) }).ToArray(),
            ["pertenencias"] = Enumerable.Range(0, 100).Select(i => new { clase = "pertenencia", descripcion = T(300) }).ToArray(),
        };
        var ordenId = EscenarioTaller.NuevoId();
        var apertura = EscenarioTaller.Apertura(m.Cliente, m.Unidad, ordenId: ordenId, motivo: T(2000), sintomas: T(2000), recepcion: recepcion);

        var (abierta, bytesAlAbrir) = await EnviarAsync(m, HttpMethod.Post, EscenarioTaller.Ruta, apertura);
        var (editada, bytesAlEditar) = await EnviarAsync(m, HttpMethod.Put, $"{EscenarioTaller.Ruta}/{ordenId}/recepcion", new Dictionary<string, object?>(recepcion) { ["version"] = 1 });

        Assert.True(abierta == HttpStatusCode.Created && editada == HttpStatusCode.OK, $"Abrir: {bytesAlAbrir} bytes dieron {(int)abierta} (201). Editar recepción: {bytesAlEditar} bytes dieron {(int)editada} (200).");
        Assert.All(new[] { bytesAlAbrir, bytesAlEditar }, b => Assert.InRange(b, (256 * 1024) + 1, 512 * 1024));
        Assert.Equal(100, await e.ContarAsync("tal_verificacion_respuesta", "CHAR_LENGTH(respuesta) = 500 AND CHAR_LENGTH(nota) = 500"));
        Assert.Equal(100, await e.ContarAsync("tal_pertenencia", "CHAR_LENGTH(descripcion) = 300 AND retirada = 0"));
    }

    private static async Task<(HttpStatusCode Estado, int Bytes)> EnviarAsync(MundoDeTaller m, HttpMethod metodo, string ruta, object cuerpo)
    {
        var texto = JsonSerializer.Serialize(cuerpo, SinEscapar);
        using var peticion = new HttpRequestMessage(metodo, ruta) { Content = new StringContent(texto, Encoding.UTF8, "application/json") };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + m.Asesor);
        peticion.Headers.Add("Idempotency-Key", EscenarioTaller.NuevoId());
        using var respuesta = await m.E.Cliente.SendAsync(peticion);
        return (respuesta.StatusCode, Encoding.UTF8.GetByteCount(texto));
    }
}

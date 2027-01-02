using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Plataforma.Crm.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-1420 (catalogo-api §1): en las rutas con sesión de la sucursal, un <c>charset</c> que no se reconoce responde el 400 del contrato, sin error en el
/// registro, y los que se reconocen se siguen atendiendo. Rutas de INV, TER y CRM. Rutas, códigos y estados con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class CharsetNoReconocidoConSesionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static async Task<(HttpStatusCode Estado, string Texto)> EnviarAsync(
        EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, string tipoDeContenido, string cuerpo)
    {
        using var peticion = new HttpRequestMessage(metodo, ruta) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(cuerpo)) };
        Assert.True(peticion.Content.Headers.TryAddWithoutValidation("Content-Type", tipoDeContenido));
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);

        using var respuesta = await e.Cliente.SendAsync(peticion);
        return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1420_2_charset_inexistente_responde_400_del_contrato_y_el_reconocido_se_atiende()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.UsuarioAsync("admin", [.. EscenarioInventarios.Todos.Union(EscenarioTerceros.Todos), PermisosDeCrm.ActividadRegistrar]);
        var tercero = await e.TerceroOkAsync(token, "Cliente Ficticio IT-1420");
        var fecha = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        (HttpMethod Metodo, string Ruta, Func<int, string> Cuerpo)[] altas =
        [
            (HttpMethod.Post, "/api/v1/inv/almacenes", n => JsonSerializer.Serialize(new { clave = "ALM" + n, nombre = "Almacén " + n, tipo = "vendible" })),
            (HttpMethod.Post, "/api/v1/ter/terceros", n => JsonSerializer.Serialize(new { tipoPersona = "moral", nombre = "Comercial Ficticia " + "ABC"[n], confirmaDistinto = true })),
            (HttpMethod.Post, "/api/v1/crm/tareas", n => JsonSerializer.Serialize(new { terceroId = tercero, asunto = "Tarea " + n, fechaCompromiso = fecha })),
        ];
        var rechazadas = altas.Select(a => (a.Metodo, a.Ruta, Cuerpo: a.Cuerpo(0)))
            .Append((HttpMethod.Put, $"/api/v1/ter/terceros/{tercero}/condiciones", "{}"));
        e.Registro.Limpiar();

        foreach (var (metodo, ruta, cuerpo) in rechazadas)
        {
            var (estado, texto) = await EnviarAsync(e, metodo, ruta, token, "application/json; charset=no-existe", cuerpo);

            Assert.True(estado == HttpStatusCode.BadRequest, $"{ruta}: se esperaba 400 y llegó {(int)estado}: {texto}");
            var json = JsonElement.Parse(texto);
            Assert.Equal("core.peticion_mal_formada", json.GetProperty("codigo").GetString());
            Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("correlacion").GetString()));
        }

        Assert.Empty(e.Registro.Lineas.Where(l => l.Nivel >= LogLevel.Error).Select(l => l.Mensaje));

        // Lo reconocido se atiende como siempre: la misma alta, con datos válidos, se crea.
        string[] reconocidos = ["", "; charset=utf-8", "; charset=UTF-8"];
        foreach (var (metodo, ruta, cuerpo) in altas)
        {
            for (var n = 0; n < reconocidos.Length; n++)
            {
                var (estado, texto) = await EnviarAsync(e, metodo, ruta, token, "application/json" + reconocidos[n], cuerpo(n));

                Assert.True(estado == HttpStatusCode.Created, $"{ruta} «{reconocidos[n]}»: se esperaba 201 y llegó {(int)estado}: {texto}");
            }
        }
    }
}

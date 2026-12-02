using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>Ayudas de las pruebas de CAT: usuarios con permisos y altas por HTTP. Los datos son ficticios y de prueba.</summary>
internal static class EscenarioCatalogo
{
    public static readonly string[] TodosLosPermisos =
    [
        PermisosDeCatalogo.ProductoConsultar, PermisosDeCatalogo.ProductoAdministrar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.CostoConsultar,
    ];

    public static async Task<string> UsuarioAsync(this EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos.Length == 0 ? TodosLosPermisos : permisos);
        return await e.TokenDeAsync(nombre);
    }

    public static Task<RespuestaHttp> ConClaveAsync(this EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, object? cuerpo, string? clave) =>
        e.EnviarAsync(metodo, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, clave is null ? [] : [("Idempotency-Key", clave)]);

    public static async Task<string> UnidadAsync(this EscenarioDeSesion e, string token, string clave = "PZA")
    {
        var r = await e.PublicarAsync("/api/v1/cat/unidades", token, new { clave, nombre = "Pieza " + clave });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static async Task<RespuestaHttp> ConceptoAsync(this EscenarioDeSesion e, string token, string unidadId, string codigo, string tipo = "producto", decimal? costo = null, string nombre = "Concepto de prueba", object? extra = null)
    {
        var cuerpo = new Dictionary<string, object?> { ["tipo"] = tipo, ["codigo"] = codigo, ["nombre"] = nombre, ["unidadMedidaId"] = unidadId };
        if (costo is not null)
        {
            cuerpo["costoReferencia"] = costo;
        }

        foreach (var p in extra?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(extra);
        }

        return await e.PublicarAsync("/api/v1/cat/conceptos", token, cuerpo);
    }

    public static async Task<string> ConceptoOkAsync(this EscenarioDeSesion e, string token, string unidadId, string codigo, decimal? costo = null, string tipo = "producto")
    {
        var r = await e.ConceptoAsync(token, unidadId, codigo, tipo, costo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static async Task<string> ListaAsync(this EscenarioDeSesion e, string token, string clave = "MOSTRADOR")
    {
        var r = await e.PublicarAsync("/api/v1/cat/listas-precio", token, new { clave, nombre = "Lista " + clave });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto + string.Join("\n", e.Registro.Lineas.Where(l => l.Nivel >= Microsoft.Extensions.Logging.LogLevel.Error).Select(l => l.Mensaje)));
        return r.Propiedad("id")!;
    }

    public static Task<RespuestaHttp> PrecioAsync(this EscenarioDeSesion e, string token, string concepto, string lista, decimal importe, DateTimeOffset? desde = null, object? autorizacionId = null) =>
        e.PublicarAsync("/api/v1/cat/precios", token, new { conceptoId = concepto, listaPrecioId = lista, importe, vigenteDesde = desde, autorizacionId });

    public static decimal Importe(this RespuestaHttp r, string propiedad) => r.Cuerpo.GetProperty(propiedad).GetDecimal();
}

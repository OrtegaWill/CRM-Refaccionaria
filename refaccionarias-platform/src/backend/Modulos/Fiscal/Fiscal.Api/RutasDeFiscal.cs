using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Fiscal.Aplicacion.Comprobantes;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// Rutas de configuración de FIS (SPEC-FIS-001 §6.1 punto 6). Ninguna acepta empresa ni sucursal, no existe <c>DELETE</c>, toda escritura es idempotente y todas responden
/// <c>Cache-Control: no-store</c>. Ninguna respuesta lleva llave, contraseña ni credencial (punto 14).
/// </summary>
internal static class RutasDeFiscal
{
    public static void Mapear(IEndpointRouteBuilder raiz)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteDeArchivos = new RequestSizeLimitAttribute((3 * AdministrarCertificados.MaximoDeArchivo) + 4096);
        var grupo = raiz.MapGroup(string.Empty).AddEndpointFilter(async (contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return await siguiente(contexto);
        });
        const string Emisor = PermisosDeFiscal.EmisorAdministrar;
        const string Claves = PermisosDeFiscal.ClaveAdministrar;

        // Facturar (punto 6): 201 en pendiente sin esperar al proveedor; 200 si ya existía para el mismo receptor; 409 BR-FIS-002 si lo ampara otro.
        grupo.MapPost("/comprobantes", async (HttpContext http, IContextoOperacion c, SolicitarComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeComprobante>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.SolicitarAsync(c.SesionRequerida, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo == ErroresFiscales.CodigoYaAmparado
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            return r.Valor.YaExistia
                ? RespuestasApi.Json(new { yaExistia = true, comprobante = r.Valor.Comprobante })
                : RespuestasApi.Creado($"/api/v1/fis/comprobantes/{r.Valor.Comprobante.Id}", r.Valor.Comprobante);
        }).ConPermiso(PermisosDeFiscal.FacturaEmitir).Idempotente().WithMetadata(limite);

        // Resolver a mano un comprobante por confirmar que pide atención (punto 8, caso 4): la única puerta manual.
        grupo.MapPost("/comprobantes/{id:guid}/resolver", async (Guid id, HttpContext http, IContextoOperacion c, ResolverComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeResolver>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.ResolverAsync(c.SesionRequerida, id, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo == ErroresFiscales.CodigoTransicionNoValida
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            return RespuestasApi.Json(r.Valor);
        }).ConPermiso(PermisosDeFiscal.FacturaCancelar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/emisor", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida.EmpresaId, ct))).ConPermiso(Emisor);

        grupo.MapPut("/emisor", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeEmisor>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limite);

        grupo.MapGet("/sucursal", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerSucursalAsync(c.SesionRequerida, ct))).ConPermiso(Emisor);

        grupo.MapPut("/sucursal", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeSucursalFiscal>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarSucursalAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limite);

        grupo.MapGet("/emisor/certificados", async (HttpContext http, IContextoOperacion c, AdministrarCertificados caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Emisor);

        grupo.MapPost("/emisor/certificados", async (HttpContext http, IContextoOperacion c, AdministrarCertificados caso, CancellationToken ct) =>
        {
            if (!http.Request.HasFormContentType)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var forma = await http.Request.ReadFormAsync(ct);
            var cer = await LeerArchivoAsync(forma.Files.GetFile("cer"), ct);
            var llave = await LeerArchivoAsync(forma.Files.GetFile("key"), ct);
            var esDeSello = string.Equals(forma["esDeSello"].ToString(), "true", StringComparison.OrdinalIgnoreCase);
            var r = await caso.RegistrarAsync(c.SesionRequerida, cer, llave, forma["contrasena"].ToString(), esDeSello, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/fis/emisor/certificados/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limiteDeArchivos).DisableAntiforgery();

        grupo.MapPost("/emisor/certificados/{id:guid}/retirar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarCertificados caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeVersion>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RetirarAsync(c.SesionRequerida, id, p.Version, ct));
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limite);

        grupo.MapGet("/preparacion", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, ApoyoFiscal apoyo, CancellationToken ct) =>
            await apoyo.ExigirAlgunoAsync(ct) is { } sinPermiso ? RespuestasApi.ErrorDeRegla(http, sinPermiso) : RespuestasApi.Json(await caso.PrepararAsync(c.SesionRequerida, ct))).ConSesion();

        grupo.MapGet("/catalogos", async (HttpContext http, ConsultarCatalogos caso, CancellationToken ct) => RespuestasApi.Respuesta(http, await caso.ResumenAsync(ct))).ConSesion();

        grupo.MapGet("/catalogos/{catalogo}", async (string catalogo, HttpContext http, ConsultarCatalogos caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !TryLeerDia(http, "vigenteEn", out var vigenteEn))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            return RespuestasApi.Respuesta(http, await caso.BuscarAsync(catalogo, ParametrosDeConsulta.Texto(http, "q"), vigenteEn, pagina, ct));
        }).ConSesion();

        grupo.MapGet("/claves-concepto", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarClavesAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Claves);

        grupo.MapPut("/claves-concepto", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeClaveConcepto>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarClaveAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Claves).Idempotente().WithMetadata(limite);

        grupo.MapGet("/claves-concepto/faltantes", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var r = await caso.FaltantesAsync(c.SesionRequerida.EmpresaId, ct);
            return r.EsCorrecto ? RespuestasApi.Json(new { faltantes = r.Valor }) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Claves);

        grupo.MapGet("/unidades", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarUnidadesAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Claves);

        grupo.MapPut("/unidades", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeUnidad>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarUnidadAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Claves).Idempotente().WithMetadata(limite);

        grupo.MapGet("/impuestos", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarImpuestosAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Claves);

        grupo.MapPut("/impuestos", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeImpuesto>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarImpuestoAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Claves).Idempotente().WithMetadata(limite);

        grupo.MapGet("/formas-pago", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarFormasAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Claves);

        grupo.MapPut("/formas-pago", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeFormaPago>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarFormaAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Claves).Idempotente().WithMetadata(limite);

        grupo.MapGet("/receptores/{terceroId:guid}", async (Guid terceroId, HttpContext http, IContextoOperacion c, AdministrarReceptores caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida.EmpresaId, terceroId, ct))).ConPermiso(PermisosDeFiscal.FacturaEmitir);

        grupo.MapPut("/receptores/{terceroId:guid}", async (Guid terceroId, HttpContext http, IContextoOperacion c, AdministrarReceptores caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeReceptor>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarAsync(c.SesionRequerida, terceroId, p, ct));
        }).ConPermiso(PermisosDeFiscal.FacturaEmitir).Idempotente().WithMetadata(limite);
    }

    /// <summary>Una fecha de calendario <c>AAAA-MM-DD</c>; ausente es válida, ilegible no.</summary>
    private static bool TryLeerDia(HttpContext http, string nombre, out DateOnly? valor)
    {
        valor = null;
        var texto = ParametrosDeConsulta.Texto(http, nombre);
        if (texto is null)
        {
            return true;
        }

        if (!DateOnly.TryParseExact(texto, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dia))
        {
            return false;
        }

        valor = dia;
        return true;
    }

    /// <summary>Lee el archivo en memoria, sin tocar el disco. Más de 64 KB se trata como vacío: el caso de uso responde 422 (punto 14).</summary>
    private static async Task<byte[]> LeerArchivoAsync(IFormFile? archivo, CancellationToken cancelacion)
    {
        if (archivo is null || archivo.Length == 0 || archivo.Length > AdministrarCertificados.MaximoDeArchivo)
        {
            return archivo is { Length: > AdministrarCertificados.MaximoDeArchivo } ? new byte[AdministrarCertificados.MaximoDeArchivo + 1] : [];
        }

        using var memoria = new MemoryStream();
        await archivo.CopyToAsync(memoria, cancelacion);
        return memoria.ToArray();
    }
}

public sealed record PeticionDeVersion(int? Version);

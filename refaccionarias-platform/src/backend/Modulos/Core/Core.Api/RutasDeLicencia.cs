using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion.Licencias;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Licencias;

namespace Plataforma.Core.Api;

/// <summary>
/// Rutas de la licencia (SPEC-SYN-004 §8; IT-599): ver (<c>core.parametro.editar</c>), instalar y comprobar desde archivo (<c>core.modulo.habilitar</c>).
/// La licencia la instala la sucursal aunque haya central: sin <c>.EscrituraDelCentral()</c>. El cuerpo es el archivo de licencia tal cual (texto) o un
/// formulario con el archivo. Las escrituras no llevan clave de idempotencia: instalar el mismo archivo otra vez no cambia nada (D5).
/// </summary>
internal static class RutasDeLicencia
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/licencia", async (HttpContext http, ConsultarLicencia caso, CancellationToken ct) => Responder(http, await caso.ConsultarAsync(ct)))
            .ConPermiso(PermisosDeCore.ParametroEditar);
        // DEC-265 (límite técnico): el verificador acepta hasta TamanoMaximo; el tope nunca es menor, más el margen de los bordes de multipart.
        var limite = new RequestSizeLimitAttribute(VerificadorDeLicencia.TamanoMaximo + RutasComunes.LimiteDeCuerpo);
        grupo.MapPost("/licencia", async (HttpContext http, InstalarLicencia instalar, ConsultarLicencia consultar, CancellationToken ct) =>
        {
            var instalada = await instalar.InstalarAsync(await LeerArchivoAsync(http, ct), ct);
            return instalada.EsCorrecto ? Responder(http, await consultar.ConsultarAsync(ct)) : Error(http, instalada.Error!);
        }).ConPermiso(PermisosDeCore.ModuloHabilitar).WithMetadata(limite);
        grupo.MapPost("/licencia/comprobar", async (HttpContext http, InstalarLicencia caso, CancellationToken ct) =>
            Responder(http, await caso.ComprobarAsync(await LeerArchivoAsync(http, ct), ct)))
            .ConPermiso(PermisosDeCore.ModuloHabilitar).WithMetadata(limite);
    }

    private static IResult Responder<T>(HttpContext http, Resultado<T> resultado) =>
        resultado.EsCorrecto ? RutasComunes.Json(resultado.Valor!) : Error(http, resultado.Error!);

    // El número anterior (o el mismo con otro contenido) es conflicto: 409. Lo demás de la licencia, 422.
    private static IResult Error(HttpContext http, ErrorRegla error) =>
        error.Codigo == ErroresCore.CodigoLicenciaNumeroAnterior
            ? RutasComunes.Error(http, StatusCodes.Status409Conflict, RutasComunes.TipoConflicto, error)
            : RutasComunes.ErrorDeRegla(http, error);

    // Lee a lo más el tope del verificador más uno: un archivo mayor lo rechaza el verificador sin leer todo.
    private static async Task<string?> LeerArchivoAsync(HttpContext http, CancellationToken ct)
    {
        if (http.Request.HasFormContentType)
        {
            var formulario = await http.Request.ReadFormAsync(ct);
            var archivo = formulario.Files.GetFile("archivo") ?? (formulario.Files.Count > 0 ? formulario.Files[0] : null);
            if (archivo is null)
            {
                return formulario.TryGetValue("archivo", out var texto) ? texto.ToString() : null;
            }

            using var lectorDeArchivo = new StreamReader(archivo.OpenReadStream());
            return await LeerConTopeAsync(lectorDeArchivo, ct);
        }

        using var lector = new StreamReader(http.Request.Body);
        return await LeerConTopeAsync(lector, ct);
    }

    private static async Task<string> LeerConTopeAsync(StreamReader lector, CancellationToken ct)
    {
        var bufer = new char[VerificadorDeLicencia.TamanoMaximo + 1];
        var leidos = 0;
        int n;
        while (leidos < bufer.Length && (n = await lector.ReadAsync(bufer.AsMemory(leidos), ct)) > 0)
        {
            leidos += n;
        }

        return new string(bufer, 0, leidos);
    }
}

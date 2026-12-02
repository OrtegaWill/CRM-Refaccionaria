using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

internal sealed record PeticionDeVentaDePrueba(Guid? ConceptoId, Guid? AlmacenId, bool Falla = false);

/// <summary>
/// Módulo que solo existe en pruebas y hace, con los servicios reales de la aplicación, lo que hará VEN en el mostrador (SPEC-SYN-002 §13.1): una venta con piezas pide la
/// salida a INV (que publica su evento a media operación) y después toma el folio; una venta solo de servicios toma el folio y después publica. Los datos son ficticios.
/// </summary>
internal sealed class ModuloDeMostradorDePrueba : IModulo
{
    public const string TipoDeFolio = "pruebab-venta";
    public const string EventoDeVenta = "pruebab.venta.confirmada";

    public ModuloDeclaracion Declaracion { get; } = new("pruebab", [], []);

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        grupo.MapPost(
            "/venta-con-piezas",
            (PeticionDeVentaDePrueba peticion, IContextoOperacion contexto, IConexionOperacion operacion, IMovimientosPorDocumento inventario, IFolios folios, IEventos eventos, CancellationToken ct) =>
                VenderAsync(peticion, contexto, operacion, inventario, folios, eventos, ct)).ConSesion().Idempotente();

        grupo.MapPost(
            "/venta-de-servicios",
            (PeticionDeVentaDePrueba peticion, IContextoOperacion contexto, IConexionOperacion operacion, IMovimientosPorDocumento inventario, IFolios folios, IEventos eventos, CancellationToken ct) =>
                VenderAsync(peticion with { ConceptoId = null }, contexto, operacion, inventario, folios, eventos, ct)).ConSesion().Idempotente();
    }

    private static async Task<IResult> VenderAsync(
        PeticionDeVentaDePrueba peticion, IContextoOperacion contexto, IConexionOperacion operacion, IMovimientosPorDocumento inventario, IFolios folios, IEventos eventos, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        string? texto = null;
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                if (peticion.ConceptoId is { } concepto)
                {
                    var salida = await inventario.RegistrarSalidasAsync(
                        [new SalidaDeInventario(new OrigenDocumento("ven.documento_linea", Guid.NewGuid(), Guid.NewGuid()), "salida_venta", concepto, peticion.AlmacenId!.Value, 1m, null)], ct);
                    if (!salida.EsCorrecto)
                    {
                        return Resultado.Fallo(salida.Error!);
                    }
                }

                var folio = await folios.SiguienteAsync(sesion.SucursalId, TipoDeFolio, ct);
                if (!folio.EsCorrecto)
                {
                    return Resultado.Fallo(folio.Error!);
                }

                texto = folio.Valor.Texto;
                _ = await eventos.PublicarAsync(new EventoNuevo(sesion.EmpresaId, sesion.SucursalId, EventoDeVenta, 1, $"{{\"folio\":\"{texto}\"}}", DateTimeOffset.UtcNow), ct);
                return peticion.Falla ? Resultado.Fallo(new ErrorRegla("pruebab.falla", "Falla pedida por la prueba.")) : Resultado.Correcto();
            },
            cancelacion);
        return resultado.EsCorrecto
            ? Results.Json(new { folio = texto }, statusCode: StatusCodes.Status201Created)
            : Results.Json(new { codigo = resultado.Error!.Codigo }, statusCode: StatusCodes.Status422UnprocessableEntity);
    }
}

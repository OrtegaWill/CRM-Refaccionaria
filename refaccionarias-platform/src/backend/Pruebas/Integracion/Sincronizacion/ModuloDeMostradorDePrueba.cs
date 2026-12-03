using System.Collections.Concurrent;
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

internal sealed record PeticionDeOperacionCompleta(Guid DocumentoId, Guid PrimerConceptoId, Guid SegundoConceptoId, Guid AlmacenId, Guid? AutorizacionId, bool Reservada = false);

internal sealed record PeticionDeConflicto(Guid DocumentoId, bool Reintentable);

internal sealed record PeticionDeMuchosEventos(int Cuantos, bool OtraSucursal = false);

/// <summary>
/// Módulo que solo existe en pruebas y hace, con los servicios reales de la aplicación, lo que hará VEN en el mostrador (SPEC-SYN-002 §13.1): una venta con piezas pide la
/// salida a INV (que publica su evento a media operación) y después toma el folio; una venta solo de servicios toma el folio y después publica. Los datos son ficticios.
/// </summary>
internal sealed class ModuloDeMostradorDePrueba : IModulo
{
    public const string TipoDeFolio = "pruebab-venta";
    public const string EventoDeVenta = "pruebab.venta.confirmada";

    public const string Autorizar = "pruebab.venta.autorizar";
    public const string EventoNumerado = "pruebab.evento.numerado";

    /// <summary>Veces que corrió la operación completa de cada documento (cada intento cuenta).</summary>
    public static readonly ConcurrentDictionary<Guid, int> Intentos = new();

    public ModuloDeclaracion Declaracion { get; } = new("pruebab", [], [new PermisoDeclarado(Autorizar, "Autorizar ventas de prueba", AdmiteLimite: true)]);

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

        grupo.MapPost("/operacion-completa", OperacionCompletaAsync).ConSesion().Idempotente();
        grupo.MapPost("/muchos-eventos", MuchosEventosAsync).ConSesion().Idempotente();

        // Un rechazo 409 que la propia operación decide: con «reintentable» pide volver a enviar; con otro código es un conflicto de negocio.
        grupo.MapPost(
            "/conflicto",
            async (PeticionDeConflicto peticion, IConexionOperacion operacion, CancellationToken ct) =>
            {
                _ = Intentos.AddOrUpdate(peticion.DocumentoId, 1, (_, n) => n + 1);
                var codigo = peticion.Reintentable ? "pruebab.operacion.reintentable" : "pruebab.documento.en_conflicto";
                _ = await operacion.EjecutarAsync(_ => Task.FromResult(Resultado.Fallo(new ErrorRegla(codigo, "Rechazo pedido por la prueba."))), ct);
                return Results.Json(new { codigo }, statusCode: StatusCodes.Status409Conflict);
            }).ConSesion().Idempotente();
    }

    /// <summary>
    /// Una operación con todos los efectos transversales, en el orden en que los haría VEN: consume una autorización, deja bitácora, saca dos piezas (INV publica cada
    /// movimiento), publica su evento y toma folio. La prueba retiene la segunda pieza para forzar el reintento.
    /// </summary>
    private static async Task<IResult> OperacionCompletaAsync(
        PeticionDeOperacionCompleta peticion, IContextoOperacion contexto, IConexionOperacion operacion, IAutorizaciones autorizaciones, IBitacora bitacora,
        IMovimientosPorDocumento inventario, IFolios folios, IEventos eventos, ComandosSql sql, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        string? texto = null;
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                _ = Intentos.AddOrUpdate(peticion.DocumentoId, 1, (_, n) => n + 1);

                // La espera por un bloqueo, de un segundo y solo en la conexión de esta operación (no se toca nada global del MySQL compartido).
                _ = await sql.EjecutarAsync("SET SESSION innodb_lock_wait_timeout = 1", ct);
                var autorizada = await autorizaciones.ExigirAsync(
                    new PeticionDeAutorizacion(Autorizar, "pruebab-documento", peticion.DocumentoId, 10m, UnidadDeValor.Porcentaje, 5m, false, peticion.AutorizacionId, ReservadoParaQuienAutoriza: peticion.Reservada), ct);
                if (!autorizada.EsCorrecto)
                {
                    return Resultado.Fallo(autorizada.Error!);
                }

                await bitacora.RegistrarAsync(new EntradaDeBitacora("pruebab-documento", peticion.DocumentoId, "vender"), ct);
                foreach (var concepto in new[] { peticion.PrimerConceptoId, peticion.SegundoConceptoId })
                {
                    var salida = await inventario.RegistrarSalidasAsync(
                        [new SalidaDeInventario(new OrigenDocumento("ven.documento_linea", peticion.DocumentoId, Guid.NewGuid()), "salida_venta", concepto, peticion.AlmacenId, 1m, null)], ct);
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
                return Resultado.Correcto();
            },
            cancelacion);
        return resultado.EsCorrecto
            ? Results.Json(new { folio = texto }, statusCode: StatusCodes.Status201Created)
            : Results.Json(new { codigo = resultado.Error!.Codigo }, statusCode: StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary>Publica muchos eventos numerados en una sola operación; con <c>otraSucursal</c>, los impares van a la segunda sucursal de la empresa.</summary>
    private static async Task<IResult> MuchosEventosAsync(PeticionDeMuchosEventos peticion, IContextoOperacion contexto, IConexionOperacion operacion, IEventos eventos, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                for (var i = 1; i <= peticion.Cuantos; i++)
                {
                    var sucursal = peticion.OtraSucursal && i % 2 == 1 ? Plataforma.Pruebas.Integracion.Core.EscenarioDeSesion.OtraSucursalId : sesion.SucursalId;
                    _ = await eventos.PublicarAsync(
                        new EventoNuevo(sesion.EmpresaId, sucursal, EventoNumerado, 1, "{\"n\":" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}", DateTimeOffset.UtcNow), ct);
                }

                return Resultado.Correcto();
            },
            cancelacion);
        return Results.Json(new { publicados = peticion.Cuantos }, statusCode: StatusCodes.Status201Created);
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

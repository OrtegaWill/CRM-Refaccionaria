using System.Text.Json;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion.Sincronizacion;

/// <summary>
/// La existencia en red por el flujo de cambios (SPEC-SYN-002 §8.8; SPEC-INV-003 §5.3; IT-617). En el central, al aplicar <c>inv.existencia.publicada</c>, se registra un cambio
/// del mismo tipo y versión para cada sucursal de la empresa con enlace no revocado, sin la de origen, en la transacción de la aplicación: si se revierte, no queda ningún cambio.
/// El cuerpo se vuelve a escribir solo con sucursal, fecha de corte y, por concepto, el disponible: nada más viaja (sin costos). Un cuerpo cuya sucursal no es la del sobre se rechaza.
/// </summary>
public static class CambioDeExistenciaEnRed
{
    public static string Tipo => EventosDeInventarios.ExistenciaPublicada;

    public static int Version => CargasDeEventosDeRed.Version;

    /// <summary>En el central: registra el cambio para cada destino. <c>Error</c> si el cuerpo no se puede leer, no es válido o es de otra sucursal.</summary>
    public static async Task<ResultadoDeAplicacion> RegistrarAsync(IRegistroDeCambios registro, SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(registro);
        ArgumentNullException.ThrowIfNull(sobre);
        if (Leer(sobre.Datos) is not { } carga || carga.SucursalId != sobre.SucursalId)
        {
            return ResultadoDeAplicacion.Error("El cuerpo de inv.existencia.publicada no es válido o no es de la sucursal del sobre.");
        }

        if (carga.Conceptos.Count == 0)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        var cuerpo = JsonSerializer.Serialize(
            new CargaExistenciaPublicada(carga.SucursalId, carga.FechaCorte, [.. carga.Conceptos.Select(c => new ConceptoPublicado(c.ConceptoId, c.Disponible))]),
            RespuestasApi.OpcionesJson);
        foreach (var destino in await registro.DestinosAsync(sobre.EmpresaId, sobre.SucursalId, cancelacion))
        {
            _ = await registro.RegistrarAsync(sobre.EmpresaId, destino, Tipo, Version, cuerpo, cancelacion);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>El cuerpo leído y válido (sucursal, conceptos presentes y ningún disponible negativo), o nulo.</summary>
    internal static CargaExistenciaPublicada? Leer(string datos)
    {
        try
        {
            var carga = JsonSerializer.Deserialize<CargaExistenciaPublicada>(datos, RespuestasApi.OpcionesJson);
            return carga is { Conceptos: not null } && carga.SucursalId != Guid.Empty && carga.Conceptos.All(c => c is not null && c.Disponible >= 0) ? carga : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// En la sucursal: aplica los cambios de INV que bajaron del central (SPEC-SYN-002 §8.8), en la transacción que abre SYN. SYN ya comprobó que el cambio es de la empresa y la
/// sucursal del enlace. El sobre se arma con la sucursal de ORIGEN que trae el cuerpo (la del cambio es la propia): <c>sucursalId</c> en la existencia en red (IT-617) y
/// <c>sucursalEmisoraId</c> en traspasos y solicitudes (IT-686).
/// <para>Existencia: <see cref="AplicarExistenciaRed.AplicarOmitiendoDesconocidosAsync"/>, solo un corte más nuevo pisa al guardado y un concepto desconocido se omite (D2).</para>
/// <para>Traspasos y solicitudes: los mismos casos de uso que el central usa para la copia de la otra sucursal (<see cref="AplicarSolicitudRed"/>, <see cref="AplicarTraspasoEntrante"/>,
/// <see cref="ReflejarRecepcion"/>, <see cref="AplicarTraspasoCerrado"/>), idempotentes. Una referencia que la sucursal aún no tiene (concepto, solicitud, traspaso) es <c>Falta</c>:
/// el flujo se detiene y se reintenta, nunca se salta (IT-686, D1).</para>
/// </summary>
public sealed class AplicadorDeCambiosDeInventarios(
    AplicarExistenciaRed existencia, AplicarSolicitudRed solicitudes, AplicarTraspasoEntrante entrantes, ReflejarRecepcion recepciones, AplicarTraspasoCerrado cierres)
    : IAplicadorDeCambio
{
    public IReadOnlyList<string> Tipos { get; } = [CambioDeExistenciaEnRed.Tipo, .. CambiosDeTraspasosEnRed.Tipos];

    public IReadOnlyList<int> Versiones { get; } = [CambioDeExistenciaEnRed.Version];

    public Task<ResultadoDeAplicacion> AplicarAsync(SobreDeCambio cambio, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cambio);
        if (cambio.Tipo != CambioDeExistenciaEnRed.Tipo)
        {
            return TraspasoOSolicitudAsync(cambio, cancelacion);
        }

        if (CambioDeExistenciaEnRed.Leer(cambio.Datos) is not { } carga)
        {
            return Task.FromResult(ResultadoDeAplicacion.Error("El cuerpo del cambio de existencia en red no es válido."));
        }

        return existencia.AplicarOmitiendoDesconocidosAsync(cambio.EmpresaId, cambio.SucursalId, Sobre(cambio, carga.SucursalId), cancelacion);
    }

    private static SobreDeEvento Sobre(SobreDeCambio cambio, Guid origen) =>
        new(cambio.Id, cambio.Tipo, cambio.Version, cambio.OrganizacionId, cambio.EmpresaId, origen, null, null, cambio.Id, 1, cambio.Cursor, cambio.Ocurrio, cambio.Datos);

    private async Task<ResultadoDeAplicacion> TraspasoOSolicitudAsync(SobreDeCambio cambio, CancellationToken cancelacion)
    {
        if (!CambiosDeTraspasosEnRed.Tipos.Contains(cambio.Tipo) || cambio.Version != CambiosDeTraspasosEnRed.Version)
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que INV no aplica: {cambio.Tipo} v{cambio.Version}.");
        }

        if (CambiosDeTraspasosEnRed.LeerEmisora(cambio.Datos) is not { } emisora || emisora == cambio.SucursalId)
        {
            return ResultadoDeAplicacion.Error($"El cambio {cambio.Tipo} no dice qué otra sucursal lo publicó.");
        }

        var sobre = Sobre(cambio, emisora);
        return cambio.Tipo switch
        {
            EventosDeInventarios.TraspasoEnviado => await entrantes.AplicarAsync(cambio.EmpresaId, cambio.SucursalId, sobre, cancelacion),
            EventosDeInventarios.TraspasoRecibido => await recepciones.AplicarAsync(cambio.EmpresaId, cambio.SucursalId, sobre, cancelacion),
            EventosDeInventarios.TraspasoCerrado => await cierres.AplicarAsync(cambio.EmpresaId, cambio.SucursalId, sobre, cancelacion),
            _ => await solicitudes.AplicarAsync(cambio.EmpresaId, cambio.SucursalId, sobre, cancelacion),
        };
    }
}

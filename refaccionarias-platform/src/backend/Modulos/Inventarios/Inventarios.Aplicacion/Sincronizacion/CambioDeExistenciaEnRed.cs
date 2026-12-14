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
/// En la sucursal: aplica el cambio de existencia en red que bajó del central (SPEC-SYN-002 §8.8; IT-617). Arma el sobre con la sucursal de ORIGEN que trae el cuerpo (la del cambio
/// es la propia) y llama a <see cref="AplicarExistenciaRed"/>, en la transacción que abre SYN: solo un corte más nuevo pisa al guardado y un concepto que la sucursal aún no conoce
/// se omite sin detener el flujo (D2). SYN ya comprobó que el cambio es de la empresa y la sucursal del enlace.
/// </summary>
public sealed class AplicadorDeCambiosDeInventarios(AplicarExistenciaRed existencia) : IAplicadorDeCambio
{
    public IReadOnlyList<string> Tipos { get; } = [CambioDeExistenciaEnRed.Tipo];

    public IReadOnlyList<int> Versiones { get; } = [CambioDeExistenciaEnRed.Version];

    public Task<ResultadoDeAplicacion> AplicarAsync(SobreDeCambio cambio, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cambio);
        if (CambioDeExistenciaEnRed.Leer(cambio.Datos) is not { } carga)
        {
            return Task.FromResult(ResultadoDeAplicacion.Error("El cuerpo del cambio de existencia en red no es válido."));
        }

        var sobre = new SobreDeEvento(
            cambio.Id, cambio.Tipo, cambio.Version, cambio.OrganizacionId, cambio.EmpresaId, carga.SucursalId, null, null, cambio.Id, 1, cambio.Cursor, cambio.Ocurrio, cambio.Datos);
        return existencia.AplicarOmitiendoDesconocidosAsync(cambio.EmpresaId, cambio.SucursalId, sobre, cancelacion);
    }
}

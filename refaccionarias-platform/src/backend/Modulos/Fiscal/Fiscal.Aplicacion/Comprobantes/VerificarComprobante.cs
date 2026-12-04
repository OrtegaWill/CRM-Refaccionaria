using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

public sealed record PeticionDeVerificacion(int? Version);

/// <summary>
/// <c>POST /comprobantes/{id}/verificar</c> (SPEC-FIS-001 §6.1 puntos 6 y 8): fuerza la consulta por referencia de un comprobante incierto y responde con el estado que quede. Nunca envía a
/// timbrar. La consulta ocurre sin bloqueos; después se bloquea y se vuelve a comprobar.
/// </summary>
public sealed class VerificarComprobante(
    ComandosSql sql, IReloj reloj, IEnumerable<IProveedorTimbrado> proveedores, ProcesadorDeCola cola, RegistroFiscal registro, LecturaDeComprobantes lectura)
{
    public async Task<Resultado<ComprobanteDto>> VerificarAsync(SesionActual sesion, Guid id, PeticionDeVerificacion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        if (p.Version is null)
        {
            return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.DatoInvalido("version", "Es obligatorio."));
        }

        var previo = await ComprobanteConSuEntrada.SinBloquearAsync(sql, sesion, id, ct);
        if (Comprobar(previo, p.Version.Value) is { } error)
        {
            return Resultado.Fallo<ComprobanteDto>(error);
        }

        var adaptador = proveedores.FirstOrDefault(x => string.Equals(x.Clave, previo!.Proveedor, StringComparison.Ordinal));
        if (adaptador is null)
        {
            return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.ProveedorNoConfigurado());
        }

        var busqueda = await new ProveedorProtegido(adaptador, cola.TiempoMaximo).BuscarAsync(ReferenciaDeEnvio.De(id), ct);

        var actual = await ComprobanteConSuEntrada.BloquearAsync(sql, sesion, id, ct);
        if (Comprobar(actual, p.Version.Value) is { } cambio)
        {
            return Resultado.Fallo<ComprobanteDto>(cambio);
        }

        var encontrado = await cola.AnotarVerificacionAsync(actual!.ColaId!.Value, sesion, id, busqueda, Utiles.Truncar(reloj.Ahora), ct);
        var quedo = (await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, id, ct))!;
        await registro.BitacoraAsync(
            "fis_comprobante",
            id,
            "verificar",
            new Dictionary<string, object?> { ["estado"] = actual.Estado, ["version"] = actual.Version },
            new Dictionary<string, object?> { ["resultado"] = encontrado, ["estado"] = quedo.Estado },
            ct);
        return Resultado.Correcto(quedo);
    }

    private static ErrorRegla? Comprobar(ComprobanteConSuEntrada? c, int version)
    {
        if (c is null)
        {
            return ErroresFiscales.NoExiste("Comprobante");
        }

        if (c.Version != version)
        {
            return ErroresFiscales.VersionObsoleta("Comprobante");
        }

        return c.EstadoCola == "porConfirmar" ? null : ErroresFiscales.TransicionNoValida("Solo se verifica un comprobante que se está confirmando con el proveedor");
    }
}

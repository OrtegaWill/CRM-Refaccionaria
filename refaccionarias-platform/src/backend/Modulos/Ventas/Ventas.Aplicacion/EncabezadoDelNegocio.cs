using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Lo que el PDF muestra del negocio. Un dato que no está configurado es nulo y se omite: nada se inventa.</summary>
public sealed record EncabezadoDelNegocio(string? Nombre, string? IdentificadorFiscal);

/// <summary>El punto único del que sale el encabezado del PDF (IT-047 parte 2): lo lee del contrato de CORE <see cref="IDatosDelComprobante"/>.</summary>
public interface IEncabezadoDelNegocio
{
    Task<EncabezadoDelNegocio> ObtenerAsync(Guid empresaId, CancellationToken cancelacion);
}

/// <summary>
/// Implementa <see cref="IEncabezadoDelNegocio"/> con la razón social y el identificador fiscal que CORE tiene de la empresa de la sesión. Lo que CORE no tenga se omite y
/// una empresa distinta a la de la sesión no devuelve nada (BR-CORE-001). El nombre del tipo es el que registra <c>VentasModulo</c> (fuera de la reserva de IT-051) y se conserva
/// hasta que el coordinador lo renombre; ya no es «sin configurar».
/// </summary>
public sealed class EncabezadoSinConfigurar(IDatosDelComprobante datos, IContextoOperacion contexto) : IEncabezadoDelNegocio
{
    public async Task<EncabezadoDelNegocio> ObtenerAsync(Guid empresaId, CancellationToken cancelacion)
    {
        if (contexto.Sesion is not { } sesion || sesion.EmpresaId != empresaId)
        {
            return new EncabezadoDelNegocio(null, null);
        }

        var empresa = (await datos.ObtenerAsync(cancelacion)).Empresa;
        return new EncabezadoDelNegocio(Vacio(empresa?.Nombre), Vacio(empresa?.IdentificadorFiscal));
    }

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}

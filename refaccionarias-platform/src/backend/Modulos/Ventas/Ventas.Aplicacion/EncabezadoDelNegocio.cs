namespace Plataforma.Ventas.Aplicacion;

/// <summary>Lo que el PDF muestra del negocio. Un dato que no está configurado es nulo y se omite: nada se inventa.</summary>
public sealed record EncabezadoDelNegocio(string? Nombre, string? IdentificadorFiscal);

/// <summary>
/// El punto único del que sale el encabezado del PDF (IT-047 parte 2). PENDIENTE DE CONECTAR: IT-045 crea en CORE <c>IDatosDelComprobante</c> con el nombre y el identificador fiscal; cuando
/// llegue a la rama principal, la implementación de este contrato lo lee y se retira <see cref="EncabezadoSinConfigurar"/>. Hasta entonces el encabezado queda vacío.
/// </summary>
public interface IEncabezadoDelNegocio
{
    Task<EncabezadoDelNegocio> ObtenerAsync(Guid empresaId, CancellationToken cancelacion);
}

/// <summary>Sin datos del negocio configurados: ni nombre ni identificador fiscal.</summary>
public sealed class EncabezadoSinConfigurar : IEncabezadoDelNegocio
{
    public Task<EncabezadoDelNegocio> ObtenerAsync(Guid empresaId, CancellationToken cancelacion) => Task.FromResult(new EncabezadoDelNegocio(null, null));
}

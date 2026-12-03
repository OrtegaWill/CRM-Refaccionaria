namespace Plataforma.Core.Contratos;

/// <summary>La empresa tal como se imprime en un comprobante. <paramref name="Direccion"/> es nula mientras CORE no tenga dónde guardarla: nada se inventa (IT-045).</summary>
public sealed record EmpresaDelComprobante(string Nombre, string IdentificadorFiscal, string? Direccion);

/// <summary>La sucursal tal como se imprime en un comprobante.</summary>
public sealed record SucursalDelComprobante(string Codigo, string Nombre, string? Direccion);

/// <summary>Los datos de la empresa y de la sucursal de la sesión para encabezar un comprobante (SPEC-POS-001 §5.1). Sin costos ni datos de ningún cliente.</summary>
public sealed record DatosDelComprobante(EmpresaDelComprobante? Empresa, SucursalDelComprobante? Sucursal);

/// <summary>Contrato de CORE para el encabezado de los comprobantes: lo que no esté configurado viaja nulo y el módulo que imprime lo omite.</summary>
public interface IDatosDelComprobante
{
    Task<DatosDelComprobante> ObtenerAsync(CancellationToken cancelacion);

    /// <summary>Lo mismo para una empresa y una sucursal dadas, sin leer la sesión: lo usan las tareas en segundo plano (IT-056, exportación de reportes). Una sucursal que no sea de la empresa devuelve nulos.</summary>
    Task<DatosDelComprobante> ObtenerAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);
}

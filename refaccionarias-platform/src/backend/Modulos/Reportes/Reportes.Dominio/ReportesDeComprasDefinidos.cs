using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>Los reportes de compras de SPEC-REP-002 §5.1 (módulo requerido: COM; permiso <c>rep.compras.consultar</c>). Los importes son columnas de costo: sin <c>cat.costo.consultar</c> no existen (CP-REP-61).</summary>
public static class ReportesDeComprasDefinidos
{
    private const string Modulo = "com";
    private const string Grupo = "Compras";

    private static readonly FiltroDeReporte Desde = new("desde", "Desde", "fecha", true);
    private static readonly FiltroDeReporte Hasta = new("hasta", "Hasta", "fecha", true);

    private static readonly IReadOnlyList<FiltroDeReporte> FiltrosDeProducto =
    [
        new("proveedorId", "Proveedor", "id"), new("almacenId", "Almacén", "id"), new("conceptoId", "Producto", "id"), new("categoriaId", "Categoría", "id"), new("marcaId", "Marca", "id"), new("q", "Buscar", "texto"),
    ];

    private static Dictionary<string, IReadOnlyList<ColumnaDeReporte>> Unica(IReadOnlyList<ColumnaDeReporte> columnas) =>
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>> { [string.Empty] = columnas };

    private static readonly IReadOnlyList<ColumnaDeReporte> DeProducto =
    [
        new("codigo", "Código", "codigo"), new("nombre", "Producto", "texto"), new("categoria", "Categoría", "texto"), new("marca", "Marca", "texto"), new("unidad", "Unidad", "texto"),
    ];

    public static DefinicionDeReporte ComprasPorProveedor { get; } = new(
        "compras-proveedor", "Compras por proveedor", Grupo, Modulo, TiempoDeReporte.Periodo, PermisosDeReportes.ComprasConsultar, null,
        [Desde, Hasta, .. FiltrosDeProducto], [], string.Empty,
        Unica([new("proveedor", "Proveedor", "texto"), new("almacen", "Almacén", "texto"), .. DeProducto,
            new("cantidadRecibida", "Cantidad recibida", "cantidad"), new("cantidadDevuelta", "Cantidad devuelta", "cantidad"), new("cantidadNeta", "Cantidad neta", "cantidad"),
            new("importeRecibido", "Recibido", "importe", true), new("importeDevuelto", "Devuelto", "importe", true), new("importe", "Compra neta", "importe", true)]),
        "proveedor", null,
        [TotalDeReporte.Suma("cantidadRecibida"), TotalDeReporte.Suma("cantidadDevuelta"), TotalDeReporte.Suma("cantidadNeta"),
            TotalDeReporte.Suma("importeRecibido", esCosto: true), TotalDeReporte.Suma("importeDevuelto", esCosto: true), TotalDeReporte.Suma("importe", esCosto: true)]);

    public static DefinicionDeReporte PendientesDeRecibir { get; } = new(
        "pendientes-recibir", "Pendientes de recibir", Grupo, Modulo, TiempoDeReporte.Momento, PermisosDeReportes.ComprasConsultar, null,
        FiltrosDeProducto, [], string.Empty,
        Unica([new("folio", "Orden", "codigo"), new("proveedor", "Proveedor", "texto"), new("almacen", "Almacén", "texto"), .. DeProducto,
            new("ordenada", "Ordenada", "cantidad"), new("recibida", "Recibida", "cantidad"), new("pendiente", "Pendiente", "cantidad"), new("fechaEsperada", "Fecha esperada", "fecha"), new("diasDeAtraso", "Días de atraso", "entero")]),
        "-diasDeAtraso", null,
        [TotalDeReporte.Suma("lineas", "Líneas", "entero"), TotalDeReporte.Suma("ordenada"), TotalDeReporte.Suma("recibida"), TotalDeReporte.Suma("pendiente")]);

    public static DefinicionDeReporte OrdenesAbiertas { get; } = new(
        "ordenes-abiertas", "Requisiciones y órdenes abiertas", Grupo, Modulo, TiempoDeReporte.Momento, PermisosDeReportes.ComprasConsultar, null,
        [new("proveedorId", "Proveedor", "id"), new("tipo", "Tipo", "lista", Opciones: ["requisicion", "orden"])], [], string.Empty,
        Unica([new("tipo", "Tipo", "texto"), new("folio", "Folio", "codigo"), new("estado", "Estado", "texto"), new("proveedor", "Proveedor", "texto"), new("creado", "Creado", "fechaHora"),
            new("antiguedadEnDias", "Antigüedad (días)", "entero"), new("importe", "Importe", "importe", true)]),
        "-antiguedadEnDias", null,
        [TotalDeReporte.Suma("registros"), TotalDeReporte.Suma("requisiciones", "Requisiciones", "entero"), TotalDeReporte.Suma("ordenes", "Órdenes", "entero"), TotalDeReporte.Suma("importe", esCosto: true)]);

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [ComprasPorProveedor, PendientesDeRecibir, OrdenesAbiertas];
}

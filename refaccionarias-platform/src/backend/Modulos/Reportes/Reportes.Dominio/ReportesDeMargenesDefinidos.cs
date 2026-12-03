using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>
/// Márgenes (módulo VEN) y excepciones (módulo CORE) de SPEC-REP-001 §2.5. Las columnas de costo y de margen llevan <c>EsCosto</c>: sin <c>cat.costo.consultar</c> no existen (§6.1 punto 3). Los
/// reportes de margen exigen <c>rep.margen.consultar</c>; el de excepciones, <c>core.bitacora.consultar</c>. Ninguno tiene permiso de alcance propio.
/// </summary>
public static class ReportesDeMargenesDefinidos
{
    public const string PermisoDeBitacora = "core.bitacora.consultar";
    public const string PermisoDeCosto = "cat.costo.consultar";

    public static readonly IReadOnlyList<string> AgrupacionesDeMargenes = ["producto", "marca", "categoria"];

    private static readonly IReadOnlyList<FiltroDeReporte> FiltrosPeriodo =
    [
        new("desde", "Desde", "fecha", true),
        new("hasta", "Hasta", "fecha", true),
    ];

    private static readonly ColumnaDeReporte VentaSinImpuesto = new("ventaSinImpuesto", "Venta sin impuesto", "importe");
    private static readonly ColumnaDeReporte VentaSinCosto = new("ventaSinCosto", "Venta sin costo", "importe", EsCosto: true);
    private static readonly ColumnaDeReporte Costo = new("costo", "Costo", "importe", EsCosto: true);
    private static readonly ColumnaDeReporte Margen = new("margen", "Margen", "importe", EsCosto: true);
    private static readonly ColumnaDeReporte MargenPorcentaje = new("margenPorcentaje", "Margen %", "porcentaje", EsCosto: true);

    private static IReadOnlyList<ColumnaDeReporte> DeMargenes(ColumnaDeReporte grupo, bool conCantidad) =>
        [grupo, .. conCantidad ? new[] { new ColumnaDeReporte("cantidadNeta", "Cantidad neta", "cantidad") } : [], VentaSinImpuesto, VentaSinCosto, Costo, Margen, MargenPorcentaje];

    public static DefinicionDeReporte Margenes { get; } = new(
        "margenes", "Márgenes", "Márgenes", "ven", TiempoDeReporte.Periodo, PermisosDeReportes.MargenConsultar, null,
        [.. FiltrosPeriodo, new("agrupar", "Agrupar por", "lista", Opciones: AgrupacionesDeMargenes), new("vendedorId", "Vendedor", "id"), new("marca", "Marca", "texto"), new("categoria", "Categoría", "texto")],
        AgrupacionesDeMargenes, "producto",
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            ["producto"] = DeMargenes(new("producto", "Producto", "texto"), true),
            ["marca"] = DeMargenes(new("marca", "Marca", "texto"), false),
            ["categoria"] = DeMargenes(new("categoria", "Categoría", "texto"), false),
        },
        "-ventaSinImpuesto", null,
        [
            TotalDeReporte.Suma("ventaSinImpuesto"), TotalDeReporte.Suma("ventaSinCosto"), TotalDeReporte.Suma("costo"), TotalDeReporte.Suma("margen"),
            TotalDeReporte.Derivado("margenPorcentaje", t => t["margen"] is decimal margen && t["ventaSinImpuesto"] is decimal venta && t["ventaSinCosto"] is decimal sinCosto ? TotalDeReporte.Porcentaje(margen, venta - sinCosto) : null),
            TotalDeReporte.Suma("redondeo", "Ajuste por redondeo", "importe"),
        ]);

    public static DefinicionDeReporte BajoMargen { get; } = new(
        "ventas-bajo-margen", "Ventas bajo margen", "Márgenes", "ven", TiempoDeReporte.Periodo, PermisosDeReportes.MargenConsultar, null,
        [.. FiltrosPeriodo, new("vendedorId", "Vendedor", "id"), new("autorizadorId", "Autorizador", "id")], [], string.Empty,
        Unica(
        [
            new("fecha", "Fecha", "fechaHora"), new("folio", "Folio", "codigo"), new("cliente", "Cliente", "texto"), new("vendedor", "Vendedor", "persona"), new("codigo", "Código", "codigo"),
            new("descripcion", "Descripción", "texto"), new("cantidad", "Cantidad", "cantidad"), new("precioSinImpuesto", "Precio sin impuesto", "costo"), VentaSinImpuesto,
            new("costoUnitario", "Costo unitario", "costo", EsCosto: true), Costo, Margen, MargenPorcentaje, new("autorizador", "Autorizador", "persona"), new("cancelada", "Cancelada después", "logico"),
        ]),
        "-fecha", null,
        [TotalDeReporte.Suma("lineas", "Líneas", "entero"), TotalDeReporte.Suma("ventaSinImpuesto"), TotalDeReporte.Suma("costo"), TotalDeReporte.Suma("margen")]);

    /// <summary>Valor, unidad y descripción de una solicitud reservada no se ordenan: el orden revelaría el importe (DEC-153).</summary>
    public static DefinicionDeReporte Excepciones { get; } = new(
        "excepciones", "Excepciones y autorizaciones", "Control", "core", TiempoDeReporte.Periodo, PermisoDeBitacora, null,
        [
            .. FiltrosPeriodo, new("accion", "Acción", "texto"), new("estado", "Estado", "lista", Opciones: ["pendiente", "aprobada", "rechazada", "vencida", "usada"]), new("solicitanteId", "Solicitante", "id"),
            new("autorizadorId", "Autorizador", "id"), new("soloAutoautorizadas", "Solo autoautorizadas", "logico"),
        ],
        [], string.Empty,
        Unica(
        [
            new("solicitadaEn", "Solicitada", "fechaHora"), new("accion", "Acción", "texto"), new("descripcion", "Descripción", "texto", SinOrden: true), new("valorSolicitado", "Valor solicitado", "costo", SinOrden: true),
            new("unidad", "Unidad", "texto", SinOrden: true), new("motivo", "Motivo", "texto"), new("solicitante", "Solicitante", "persona"), new("autorizador", "Autorizador", "persona"), new("estado", "Estado", "texto"),
            new("resueltaEn", "Resuelta", "fechaHora"), new("notaResolucion", "Nota de resolución", "texto"), new("autoautorizada", "Autoautorizada", "logico"),
        ]),
        "-solicitadaEn", null,
        [
            TotalDeReporte.Suma("pendientes", "Pendientes", "entero"), TotalDeReporte.Suma("aprobadas", "Aprobadas", "entero"), TotalDeReporte.Suma("rechazadas", "Rechazadas", "entero"),
            TotalDeReporte.Suma("vencidas", "Vencidas", "entero"), TotalDeReporte.Suma("usadas", "Usadas", "entero"), TotalDeReporte.Suma("autoautorizadas", "Autoautorizadas", "entero"),
        ]);

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [Margenes, BajoMargen, Excepciones];

    private static Dictionary<string, IReadOnlyList<ColumnaDeReporte>> Unica(IReadOnlyList<ColumnaDeReporte> columnas) =>
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>> { [string.Empty] = columnas };
}

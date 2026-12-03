using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>Los reportes de ventas de SPEC-REP-001 §2.2 (módulo requerido: VEN).</summary>
public static class ReportesDeVentasDefinidos
{
    private static readonly ColumnaDeReporte Documentos = new("documentos", "Documentos", "entero");
    private static readonly ColumnaDeReporte VentaBruta = new("ventaBruta", "Venta bruta", "importe");
    private static readonly ColumnaDeReporte Cancelado = new("cancelado", "Cancelado", "importe");
    private static readonly ColumnaDeReporte Devuelto = new("devuelto", "Devuelto", "importe");
    private static readonly ColumnaDeReporte VentaNeta = new("ventaNeta", "Venta neta", "importe");
    private static readonly ColumnaDeReporte Impuestos = new("impuestos", "Impuestos", "importe");
    private static readonly ColumnaDeReporte VentaNetaSinImpuesto = new("ventaNetaSinImpuesto", "Venta neta sin impuesto", "importe");

    public static readonly IReadOnlyList<string> AgrupacionesDeVentas = ["dia", "vendedor", "producto", "marca", "categoria", "caja", "formaPago"];

    private static readonly IReadOnlyList<FiltroDeReporte> FiltrosPeriodo =
    [
        new("desde", "Desde", "fecha", true),
        new("hasta", "Hasta", "fecha", true),
    ];

    private static IReadOnlyList<ColumnaDeReporte> DeVentas(ColumnaDeReporte grupo) => [grupo, Documentos, VentaBruta, Cancelado, Devuelto, VentaNeta, Impuestos, VentaNetaSinImpuesto];

    public static DefinicionDeReporte Ventas { get; } = new(
        "ventas", "Ventas por periodo", "Ventas", "ven", TiempoDeReporte.Periodo, PermisosDeReportes.VentasConsultar, PermisosDeReportes.VentasConsultarPropias,
        [.. FiltrosPeriodo, new("agrupar", "Agrupar por", "lista", Opciones: AgrupacionesDeVentas), new("vendedorId", "Vendedor", "id"), new("cajaId", "Caja", "id"), new("clienteId", "Cliente", "id"), new("conceptoId", "Producto", "id"), new("marca", "Marca", "texto"), new("categoria", "Categoría", "texto")],
        AgrupacionesDeVentas, "dia",
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            ["dia"] = DeVentas(new("dia", "Día", "fecha")),
            ["vendedor"] = DeVentas(new("vendedor", "Vendedor", "persona")),
            ["producto"] = DeVentas(new("producto", "Producto", "texto")),
            ["marca"] = DeVentas(new("marca", "Marca", "texto")),
            ["categoria"] = DeVentas(new("categoria", "Categoría", "texto")),
            ["caja"] = DeVentas(new("caja", "Caja", "texto")),
            ["formaPago"] = [new("formaPago", "Forma de pago", "texto"), new("cobradoNeto", "Cobrado neto", "importe")],
        },
        "-ventaNeta", new Dictionary<string, string> { ["dia"] = "dia", ["formaPago"] = "-cobradoNeto" },
        [.. TotalDeReporte.Sumas("documentos", "ventaBruta", "cancelado", "devuelto", "ventaNeta", "impuestos", "ventaNetaSinImpuesto"), TotalDeReporte.Suma("redondeo", "Ajuste por redondeo", "importe")]);

    public static DefinicionDeReporte Descuentos { get; } = new(
        "descuentos", "Descuentos", "Ventas", "ven", TiempoDeReporte.Periodo, PermisosDeReportes.VentasConsultar, PermisosDeReportes.VentasConsultarPropias,
        [.. FiltrosPeriodo, new("vendedorId", "Vendedor", "id")], [], string.Empty,
        Unica([new("tipo", "Tipo de descuento", "texto"), new("lineas", "Líneas", "entero"), new("otorgado", "Otorgado", "importe"), new("cancelado", "Cancelado", "importe"), new("neto", "Neto", "importe")]),
        "-neto", null,
        [.. TotalDeReporte.Sumas("lineas", "otorgado", "cancelado", "neto"), TotalDeReporte.Suma("redondeo", "Ajuste por redondeo", "importe")]);

    public static DefinicionDeReporte DescuentosAutorizados { get; } = new(
        "descuentos-autorizados", "Descuentos y precios autorizados", "Ventas", "ven", TiempoDeReporte.Periodo, PermisosDeReportes.VentasConsultar, PermisosDeReportes.VentasConsultarPropias,
        [.. FiltrosPeriodo, new("vendedorId", "Vendedor", "id"), new("autorizadorId", "Autorizador", "id"), new("excepcion", "Excepción", "lista", Opciones: ["descuento", "precio"])], [], string.Empty,
        Unica(
        [
            new("fecha", "Fecha", "fechaHora"), new("folio", "Folio", "codigo"), new("cliente", "Cliente", "texto"), new("vendedor", "Vendedor", "persona"), new("codigo", "Código", "codigo"),
            new("descripcion", "Descripción", "texto"), new("cantidad", "Cantidad", "cantidad"), new("excepcion", "Excepción", "texto"), new("precioLista", "Precio de lista", "costo"),
            new("precioAplicado", "Precio aplicado", "costo"), new("descuentoPorcentaje", "Descuento %", "porcentaje"), new("descuentoMonto", "Descuento", "importe"),
            new("autorizador", "Autorizador", "persona"), new("heredada", "Heredada", "logico"), new("cancelada", "Cancelada después", "logico"),
        ]),
        "-fecha", null,
        [TotalDeReporte.Suma("lineas", "Líneas", "entero"), TotalDeReporte.Suma("descuentoMonto")]);

    public static DefinicionDeReporte Devoluciones { get; } = new(
        "devoluciones", "Devoluciones y cancelaciones", "Ventas", "ven", TiempoDeReporte.Periodo, PermisosDeReportes.VentasConsultar, PermisosDeReportes.VentasConsultarPropias,
        [.. FiltrosPeriodo, new("tipo", "Tipo", "lista", Opciones: ["cancelacion", "devolucion"]), new("vendedorId", "Vendedor", "id"), new("motivoId", "Motivo", "id"), new("autorizadorId", "Autorizador", "id")], [], string.Empty,
        Unica(
        [
            new("fecha", "Fecha", "fechaHora"), new("tipo", "Tipo", "texto"), new("folio", "Folio", "codigo"), new("folioVenta", "Folio de la venta", "codigo"), new("fechaVenta", "Fecha de la venta", "fechaHora"),
            new("cliente", "Cliente", "texto"), new("vendedor", "Vendedor", "persona"), new("importe", "Importe", "importe"), new("reembolsado", "Reembolsado", "importe"), new("aSaldoFavor", "A saldo a favor", "importe"),
            new("sinDinero", "Sin dinero", "importe"), new("motivo", "Motivo", "texto"), new("autorizador", "Autorizador", "persona"), new("autorizadorPlazo", "Autorizador del plazo", "persona"), new("registro", "Registro", "fechaHora"),
        ]),
        "-fecha", null,
        [TotalDeReporte.Suma("cancelaciones", "Cancelaciones", "entero"), TotalDeReporte.Suma("importeCancelaciones", "Importe de cancelaciones", "importe"), TotalDeReporte.Suma("devoluciones", "Devoluciones", "entero"), TotalDeReporte.Suma("importeDevoluciones", "Importe de devoluciones", "importe"), .. TotalDeReporte.Sumas("importe", "reembolsado", "aSaldoFavor", "sinDinero")]);

    public static DefinicionDeReporte MasVendidos { get; } = new(
        "mas-vendidos", "Más vendidos", "Ventas", "ven", TiempoDeReporte.Periodo, PermisosDeReportes.VentasConsultar, PermisosDeReportes.VentasConsultarPropias,
        [.. FiltrosPeriodo, new("por", "Ordenar por", "lista", Opciones: ["importe", "cantidad"]), new("marca", "Marca", "texto"), new("categoria", "Categoría", "texto"), new("tipoConcepto", "Tipo de concepto", "texto")], [], string.Empty,
        Unica(
        [
            new("lugar", "Lugar", "entero"), new("codigo", "Código", "codigo"), new("descripcion", "Descripción", "texto"), new("marca", "Marca", "texto"), new("categoria", "Categoría", "texto"),
            new("unidad", "Unidad", "texto"), new("cantidadNeta", "Cantidad neta", "cantidad"), new("ventaNeta", "Venta neta", "importe"), new("documentos", "Documentos", "entero"),
        ]),
        "-ventaNeta", null,
        [.. TotalDeReporte.Sumas("ventaNeta")]);

    public static DefinicionDeReporte Vendedores { get; } = new(
        "vendedores", "Rendimiento de vendedores", "Ventas", "ven", TiempoDeReporte.Periodo, PermisosDeReportes.VentasConsultar, PermisosDeReportes.VentasConsultarPropias,
        [.. FiltrosPeriodo, new("vendedorId", "Vendedor", "id")], [], string.Empty,
        Unica(
        [
            new("vendedor", "Vendedor", "persona"), Documentos, VentaBruta, Cancelado, Devuelto, VentaNeta, new("descuento", "Descuento", "importe"), new("descuentoPromedio", "Descuento promedio %", "porcentaje"),
            new("devoluciones", "Devoluciones", "entero"), new("porcentajeDevuelto", "% devuelto", "porcentaje"),
        ]),
        "-ventaNeta", null,
        [
            .. TotalDeReporte.Sumas("documentos", "ventaBruta", "cancelado", "devuelto", "ventaNeta", "descuento", "devoluciones"),
            TotalDeReporte.DeTodo("descuentoPromedio"),
            TotalDeReporte.Derivado("porcentajeDevuelto", t => t["ventaBruta"] is decimal bruta && t["devuelto"] is decimal devuelto ? TotalDeReporte.Porcentaje(devuelto, bruta) : null),
        ]);

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [Ventas, Descuentos, DescuentosAutorizados, Devoluciones, MasVendidos, Vendedores];

    private static Dictionary<string, IReadOnlyList<ColumnaDeReporte>> Unica(IReadOnlyList<ColumnaDeReporte> columnas) =>
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>> { [string.Empty] = columnas };
}

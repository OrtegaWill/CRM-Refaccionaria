using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>
/// Los reportes de traspasos entre sucursales de SPEC-REP-002 §5.2 (módulo requerido: INV; permiso <c>rep.inventario.consultar</c>). El costo de envío y lo que se deriva de él son columnas y totales de costo:
/// sin <c>cat.costo.consultar</c> no existen (CP-REP-61). «Existencia en red» no está aquí: es de <c>inv.existencia.consultar</c> y de INV.
/// </summary>
public static class ReportesDeTraspasosDefinidos
{
    public const string Modulo = "inv";
    private const string Grupo = "Inventario";

    /// <summary>Estados de un traspaso que ya salió de la sucursal de origen (los que el reporte puede mostrar).</summary>
    public static readonly IReadOnlyList<string> Estados = ["enviado", "recibido_parcial", "recibido", "cerrado"];

    private static readonly FiltroDeReporte Desde = new("desde", "Desde", "fecha", true);
    private static readonly FiltroDeReporte Hasta = new("hasta", "Hasta", "fecha", true);
    private static readonly FiltroDeReporte Destino = new("sucursalDestinoId", "Sucursal destino", "id");
    private static readonly FiltroDeReporte Producto = new("conceptoId", "Producto", "id");

    private static readonly IReadOnlyList<FiltroDeReporte> FiltrosDeProducto =
    [
        Destino, Producto, new("categoriaId", "Categoría", "id"), new("marcaId", "Marca", "id"), new("q", "Buscar", "texto"),
    ];

    private static readonly IReadOnlyList<ColumnaDeReporte> DeProducto =
    [
        new("codigo", "Código", "codigo"), new("nombre", "Producto", "texto"), new("categoria", "Categoría", "texto"), new("marca", "Marca", "texto"), new("unidad", "Unidad", "texto"),
    ];

    private static Dictionary<string, IReadOnlyList<ColumnaDeReporte>> Unica(IReadOnlyList<ColumnaDeReporte> columnas) =>
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>> { [string.Empty] = columnas };

    public static DefinicionDeReporte Traspasos { get; } = new(
        "traspasos", "Traspasos entre sucursales", Grupo, Modulo, TiempoDeReporte.Periodo, PermisosDeReportes.InventarioConsultar, null,
        [Desde, Hasta, new("estado", "Estado", "lista", Opciones: Estados), Destino, Producto], [], string.Empty,
        Unica([new("folio", "Folio", "codigo"), new("origen", "Sucursal origen", "texto"), new("destino", "Sucursal destino", "texto"), new("estado", "Estado", "texto"), new("enviadoEn", "Enviado", "fechaHora"),
            new("enviado", "Enviado (cant.)", "cantidad"), new("recibido", "Recibido", "cantidad"), new("danado", "Dañado", "cantidad"), new("diferencia", "Diferencia", "cantidad"), new("diasEnTransito", "Días en tránsito", "entero")]),
        "enviadoEn", null,
        [TotalDeReporte.Suma("traspasos", "Traspasos", "entero"), TotalDeReporte.Suma("enviado"), TotalDeReporte.Suma("recibido"), TotalDeReporte.Suma("danado"), TotalDeReporte.Suma("diferencia")]);

    public static DefinicionDeReporte EnTransito { get; } = new(
        "en-transito", "Existencias en tránsito", Grupo, Modulo, TiempoDeReporte.Momento, PermisosDeReportes.InventarioConsultar, null,
        FiltrosDeProducto, [], string.Empty,
        Unica([new("destino", "Sucursal destino", "texto"), .. DeProducto, new("enTransito", "En tránsito", "cantidad")]),
        "codigo", null,
        [TotalDeReporte.Suma("productos", "Productos", "entero"), TotalDeReporte.Suma("enTransito")]);

    public static DefinicionDeReporte DiferenciasDeTraspaso { get; } = new(
        "diferencias-traspaso", "Diferencias de traspaso", Grupo, Modulo, TiempoDeReporte.Periodo, PermisosDeReportes.InventarioConsultar, null,
        [Desde, Hasta, .. FiltrosDeProducto], [], string.Empty,
        Unica([new("folio", "Traspaso", "codigo"), new("origen", "Sucursal origen", "texto"), new("destino", "Sucursal destino", "texto"), .. DeProducto,
            new("enviado", "Enviado", "cantidad"), new("recibido", "Recibido", "cantidad"), new("danado", "Dañado", "cantidad"), new("faltante", "Faltante", "cantidad"),
            new("ajusteFolio", "Ajuste", "codigo"), new("ajusteEstado", "Estado del ajuste", "texto"), new("cerradoEn", "Cerrado", "fechaHora"),
            new("costoEnvio", "Costo de envío", "costo", true), new("valorFaltante", "Valor del faltante", "importe", true), new("valorDanado", "Valor dañado", "importe", true)]),
        "cerradoEn", null,
        [TotalDeReporte.Suma("lineas", "Líneas", "entero"), TotalDeReporte.Suma("enviado"), TotalDeReporte.Suma("recibido"), TotalDeReporte.Suma("danado"), TotalDeReporte.Suma("faltante"),
            TotalDeReporte.Suma("valorFaltante", esCosto: true), TotalDeReporte.Suma("valorDanado", esCosto: true)]);

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [Traspasos, EnTransito, DiferenciasDeTraspaso];
}

using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>Los reportes de inventario de SPEC-REP-001 §2.3 (módulo requerido: INV; permiso <c>rep.inventario.consultar</c>). Costo y valor son columnas de costo: sin <c>cat.costo.consultar</c> no existen.</summary>
public static class ReportesDeInventarioDefinidos
{
    private const string Modulo = "inv";

    private static readonly IReadOnlyList<ColumnaDeReporte> Comunes =
    [
        new("almacen", "Almacén", "texto"), new("codigo", "Código", "codigo"), new("nombre", "Producto", "texto"), new("categoria", "Categoría", "texto"), new("marca", "Marca", "texto"), new("unidad", "Unidad", "texto"),
    ];

    private static readonly IReadOnlyList<FiltroDeReporte> FiltrosComunes =
    [
        new("almacenId", "Almacén", "id"), new("tipoAlmacen", "Tipo de almacén", "lista", Opciones: ["vendible", "noVendible"]), new("conceptoId", "Producto", "id"),
        new("categoriaId", "Categoría", "id"), new("marcaId", "Marca", "id"), new("q", "Buscar", "texto"),
    ];

    private static IReadOnlyList<ColumnaDeReporte> Con(params ColumnaDeReporte[] propias) => [.. Comunes, .. propias];

    private static Dictionary<string, IReadOnlyList<ColumnaDeReporte>> Unica(IReadOnlyList<ColumnaDeReporte> columnas) =>
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>> { [string.Empty] = columnas };

    private static DefinicionDeReporte Definir(string clave, string titulo, TiempoDeReporte tiempo, IEnumerable<FiltroDeReporte> extra, IReadOnlyList<ColumnaDeReporte> columnas, string orden, params string[] totales) =>
        new(clave, titulo, "Inventario", Modulo, tiempo, PermisosDeReportes.InventarioConsultar, null, [.. extra, .. FiltrosComunes], [], string.Empty, Unica(columnas), orden, null, [.. totales.Select(Total)]);

    // «Productos sin costo» cuenta productos distintos: se pide con todas las sucursales juntas, no se suma.
    private static TotalDeReporte Total(string clave) => clave == "sinCosto" ? TotalDeReporte.DeTodo(clave) : TotalDeReporte.Suma(clave);

    private static readonly FiltroDeReporte Desde = new("desde", "Desde", "fecha", true);
    private static readonly FiltroDeReporte Hasta = new("hasta", "Hasta", "fecha", true);

    public static DefinicionDeReporte Existencias { get; } = Definir(
        "existencias", "Existencias y valuación", TiempoDeReporte.Momento, [new FiltroDeReporte("fecha", "Al cierre de", "fecha"), new FiltroDeReporte("incluirCero", "Incluir saldos en cero", "logico")],
        Con(
            new("existencia", "Existencia", "cantidad"), new("reservado", "Reservado", "cantidad"), new("disponible", "Disponible", "cantidad"), new("enTransito", "En tránsito", "cantidad"),
            new("costoPromedio", "Costo promedio", "costo", true), new("valor", "Valor", "importe", true), new("negativa", "Negativa", "logico")),
        "codigo", "productos", "negativas", "valor", "valorPositivo", "valorNegativo", "valorEnTransito", "sinCosto");

    public static DefinicionDeReporte PorAgotarse { get; } = Definir(
        "por-agotarse", "Por agotarse", TiempoDeReporte.Momento, [],
        Con(
            new("existencia", "Existencia", "cantidad"), new("disponible", "Disponible", "cantidad"), new("enTransito", "En tránsito", "cantidad"), new("minimo", "Mínimo", "cantidad"),
            new("puntoReorden", "Punto de reorden", "cantidad"), new("maximo", "Máximo", "cantidad"), new("sugerido", "Sugerido", "cantidad")),
        "codigo", "productos");

    public static DefinicionDeReporte SinMovimiento { get; } = Definir(
        "sin-movimiento", "Sin movimiento", TiempoDeReporte.Momento, [new FiltroDeReporte("dias", "Días sin salida", "entero", true)],
        Con(
            new("existencia", "Existencia", "cantidad"), new("ultimaSalida", "Última salida", "fechaHora"), new("ultimaEntrada", "Última entrada", "fechaHora"), new("diasSinSalida", "Días sin salida", "entero"),
            new("valor", "Valor", "importe", true)),
        "-diasSinSalida", "productos", "valor");

    public static DefinicionDeReporte KardexResumido { get; } = Definir(
        "kardex-resumido", "Kardex resumido", TiempoDeReporte.Periodo, [Desde, Hasta],
        Con(new("inicial", "Inicial", "cantidad"), new("entradas", "Entradas", "cantidad"), new("salidas", "Salidas", "cantidad"), new("final", "Final", "cantidad")),
        "codigo", "productos");

    public static DefinicionDeReporte Negativos { get; } = Definir(
        "negativos", "Existencias negativas pendientes", TiempoDeReporte.Momento, [],
        Con(
            new("fecha", "Fecha", "fechaHora"), new("cantidad", "Cantidad", "cantidad"), new("regularizada", "Regularizada", "cantidad"), new("pendiente", "Pendiente", "cantidad"),
            new("autorizador", "Autorizador", "persona"), new("existenciaActual", "Existencia actual", "cantidad")),
        "-fecha", "registros");

    public static DefinicionDeReporte Reservas { get; } = Definir(
        "reservas", "Reservas activas", TiempoDeReporte.Momento, [],
        Con(
            new("fecha", "Fecha", "fechaHora"), new("origenTipo", "Origen", "texto"), new("origenId", "Documento de origen", "codigo"), new("cantidad", "Cantidad", "cantidad"), new("consumida", "Consumida", "cantidad"),
            new("pendiente", "Pendiente", "cantidad"), new("vigenteHasta", "Vigente hasta", "fechaHora"), new("vencida", "Vencida", "logico"), new("creadaPor", "Creada por", "persona")),
        "-fecha", "reservas", "vencidas");

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [Existencias, PorAgotarse, SinMovimiento, KardexResumido, Negativos, Reservas];
}

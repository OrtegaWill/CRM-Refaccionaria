using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>Reportes de caja (POS) y cartera (FIN) de SPEC-REP-001 §2.4 y las agrupaciones de ventas que dependen de caja.</summary>
public static class ReportesDeCajaDefinidos
{
    private static readonly FiltroDeReporte Desde = new("desde", "Desde", "fecha", true);
    private static readonly FiltroDeReporte Hasta = new("hasta", "Hasta", "fecha", true);
    private static readonly IReadOnlyList<string> AgrupacionesDeCobros = ["formaPago", "dia", "caja", "cajero", "turno"];

    private static IReadOnlyList<ColumnaDeReporte> DeCobros(ColumnaDeReporte grupo, params ColumnaDeReporte[] extra) =>
        [grupo, .. extra, new("operaciones", "Operaciones", "entero"), new("cobrado", "Cobrado", "importe"), new("devuelto", "Devuelto", "importe"), new("neto", "Neto", "importe"), new("deVentas", "De ventas", "importe"), new("deAbonos", "De abonos", "importe"), new("cambioEntregado", "Cambio entregado", "importe")];

    public static DefinicionDeReporte Cortes { get; } = new(
        "cortes", "Cortes de caja", "Caja y cartera", "pos", TiempoDeReporte.Periodo, PermisosDeReportes.CajaConsultar, PermisosDeReportes.CajaConsultarPropios,
        [Desde, Hasta, new("cajaId", "Caja", "id"), new("cajeroId", "Cajero", "id"), new("soloConDiferencia", "Solo con diferencia", "logico")], [], string.Empty,
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            [string.Empty] =
            [
                new("caja", "Caja", "texto"), new("cajero", "Cajero", "persona"), new("estado", "Estado", "texto"), new("abiertoEn", "Abierto en", "fechaHora"), new("cerradoEn", "Cerrado en", "fechaHora"),
                new("fondoInicial", "Fondo inicial", "importe"), new("esperado", "Esperado", "importe"), new("declarado", "Declarado", "importe"), new("diferencia", "Diferencia", "importe"),
                new("tolerancia", "Tolerancia", "importe"), new("autorizador", "Autorizador", "persona"), new("cortadoPor", "Cortado por", "persona"), new("motivo", "Motivo", "texto"),
                new("declaraciones", "Declaraciones", "entero"), new("reaperturas", "Reaperturas", "entero"),
            ],
        },
        "-abiertoEn", null, [.. TotalDeReporte.Sumas("turnos", "turnosAbiertos", "esperado", "declarado", "diferencia", "faltantes", "sobrantes")]);

    public static DefinicionDeReporte Cobros { get; } = new(
        "cobros", "Cobros por forma de pago", "Caja y cartera", "pos", TiempoDeReporte.Periodo, PermisosDeReportes.CajaConsultar, PermisosDeReportes.CajaConsultarPropios,
        [Desde, Hasta, new("agrupar", "Agrupar por", "lista", Opciones: AgrupacionesDeCobros), new("formaPagoId", "Forma de pago", "texto"), new("cajaId", "Caja", "id"), new("cajeroId", "Cajero", "id")],
        AgrupacionesDeCobros, "formaPago",
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            ["formaPago"] = DeCobros(new("formaPago", "Forma de pago", "texto")),
            ["dia"] = DeCobros(new("dia", "Día", "fecha")),
            ["caja"] = DeCobros(new("caja", "Caja", "texto")),
            ["cajero"] = DeCobros(new("cajero", "Cajero", "persona")),
            ["turno"] = DeCobros(new("turno", "Turno", "texto"), new ColumnaDeReporte("abiertoEn", "Abierto en", "fechaHora")),
        },
        "-neto", new Dictionary<string, string> { ["formaPago"] = "formaPago", ["dia"] = "dia", ["turno"] = "abiertoEn" },
        [.. TotalDeReporte.Sumas("operaciones", "cobrado", "devuelto", "neto", "deVentas", "deAbonos", "cambioEntregado")]);

    public static DefinicionDeReporte Cartera { get; } = new(
        "cartera", "Cartera por cliente", "Caja y cartera", "fin", TiempoDeReporte.Momento, PermisosDeReportes.CajaConsultar, null,
        [new("clienteId", "Cliente", "id"), new("soloVencidos", "Solo vencidos", "logico")], [], string.Empty,
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            [string.Empty] =
            [
                new("cliente", "Cliente", "texto"), new("documentos", "Documentos", "entero"), new("saldo", "Saldo", "importe"), new("saldoDeSaldosIniciales", "De saldos iniciales", "importe"), new("porVencer", "Por vencer", "importe"), new("vencido", "Vencido", "importe"),
                new("diasMaximo", "Días máximo vencido", "entero"), new("limite", "Límite de crédito", "importe"), new("saldoAFavor", "Saldo a favor", "importe"),
            ],
        },
        "-vencido", null, [TotalDeReporte.DeTodo("clientes"), .. TotalDeReporte.Sumas("documentos", "saldo", "saldoDeSaldosIniciales", "porVencer", "vencido"), TotalDeReporte.DeTodo("saldoAFavor")]);

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [Cortes, Cobros, Cartera];
}

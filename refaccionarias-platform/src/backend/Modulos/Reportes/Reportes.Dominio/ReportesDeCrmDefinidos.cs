using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>Indicadores de CRM (SPEC-REP-002 §5.4; módulo requerido: CRM; permiso <c>rep.crm.consultar</c>). Los tres son «al momento».</summary>
public static class ReportesDeCrmDefinidos
{
    private const string Modulo = "crm";
    private const string Grupo = "CRM";

    public static DefinicionDeReporte Oportunidades { get; } = new(
        "crm-oportunidades", "Oportunidades por etapa", Grupo, Modulo, TiempoDeReporte.Momento, PermisosDeReportes.CrmConsultar, null,
        [], [], string.Empty,
        Unica([new("orden", "Orden", "entero"), new("etapa", "Etapa", "texto"), new("moneda", "Moneda", "codigo"), new("oportunidades", "Oportunidades", "entero"), new("importeEstimado", "Importe estimado", "importe")]),
        "orden", null,
        [.. TotalDeReporte.Sumas("oportunidades", "importeEstimado")]);

    public static DefinicionDeReporte SinCompra { get; } = new(
        "crm-sin-compra", "Clientes sin compra", Grupo, Modulo, TiempoDeReporte.Momento, PermisosDeReportes.CrmConsultar, null,
        [new("dias", "Días sin compra", "entero", true)], [], string.Empty,
        Unica(
        [
            new("cliente", "Cliente", "texto"), new("ultimaCompra", "Última compra", "fecha"), new("diasSinCompra", "Días sin compra", "entero"), new("folio", "Folio", "codigo"),
            new("importe", "Importe de la última compra", "importe", SinOrden: true), new("moneda", "Moneda", "codigo"),
        ]),
        "ultimaCompra", null,
        [TotalDeReporte.DeTodo("clientes")]);

    public static DefinicionDeReporte PorVencer { get; } = new(
        "crm-por-vencer", "Actividades por vencer", Grupo, Modulo, TiempoDeReporte.Momento, PermisosDeReportes.CrmConsultar, null,
        [new("dias", "Próximos días", "entero", true)], [], string.Empty,
        Unica([new("responsable", "Responsable", "persona"), new("actividades", "Actividades", "entero"), new("vencenHoy", "Vencen hoy", "entero"), new("proximoVencimiento", "Próximo vencimiento", "fecha")]),
        "proximoVencimiento", null,
        [TotalDeReporte.DeTodo("responsables", "Responsables", "entero"), TotalDeReporte.Suma("actividades"), TotalDeReporte.Suma("vencenHoy")]);

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [Oportunidades, SinCompra, PorVencer];

    private static Dictionary<string, IReadOnlyList<ColumnaDeReporte>> Unica(IReadOnlyList<ColumnaDeReporte> columnas) =>
        new() { [string.Empty] = columnas };
}

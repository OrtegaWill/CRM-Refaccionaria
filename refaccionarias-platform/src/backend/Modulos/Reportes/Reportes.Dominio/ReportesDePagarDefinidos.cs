using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>Por pagar y antigüedad de saldos (SPEC-REP-002 §5.1; módulo requerido: FIN; permiso <c>rep.pagar.consultar</c>). Antigüedad por cobrar exige además <c>rep.caja.consultar</c>.</summary>
public static class ReportesDePagarDefinidos
{
    private const string Modulo = "fin";
    private const string Grupo = "Por pagar";

    /// <summary>Tope técnico de rangos: cada uno es una columna y un total declarado.</summary>
    public const int MaximoDeRangos = 8;

    public static string ClaveDeRango(int posicion) => "rango" + posicion;

    public static DefinicionDeReporte PorPagar { get; } = new(
        "por-pagar", "Por pagar por proveedor", Grupo, Modulo, TiempoDeReporte.Momento, PermisosDeReportes.PagarConsultar, null,
        [new("proveedorId", "Proveedor", "id"), new("soloVencidos", "Solo vencidos", "logico")], [], string.Empty,
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            [string.Empty] =
            [
                new("proveedor", "Proveedor", "texto"), new("documentos", "Documentos", "entero"), new("saldo", "Saldo", "importe"), new("porVencer", "Por vencer", "importe"), new("vencido", "Vencido", "importe"),
                new("diasMaximo", "Días máximo vencido", "entero"), new("saldoAFavor", "Saldo a favor", "importe"),
            ],
        },
        "-vencido", null, [TotalDeReporte.DeTodo("proveedores", "Proveedores", "entero"), .. TotalDeReporte.Sumas("documentos", "saldo", "porVencer", "vencido"), TotalDeReporte.DeTodo("saldoAFavor", "Saldo a favor", "importe")]);

    /// <summary>Las columnas de los rangos salen de la configuración y no están aquí: las agrega el ejecutor (sin orden).</summary>
    public static DefinicionDeReporte Antiguedad { get; } = new(
        "antiguedad", "Antigüedad de saldos", Grupo, Modulo, TiempoDeReporte.Momento, PermisosDeReportes.PagarConsultar, null,
        [new("tipo", "Tipo", "lista", Opciones: ["pagar", "cobrar"]), new("corte", "Fecha de corte", "fecha")], [], string.Empty,
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            [string.Empty] = [new("tercero", "Proveedor o cliente", "texto"), new("porVencer", "Por vencer", "importe"), new("fueraDeRango", "Vencido fuera de rangos", "importe"), new("saldo", "Saldo", "importe")],
        },
        "-saldo", null,
        [
            TotalDeReporte.DeTodo("terceros", "Proveedores o clientes", "entero"), .. TotalDeReporte.Sumas("saldo", "porVencer", "fueraDeRango"),
            .. Enumerable.Range(1, MaximoDeRangos).Select(i => TotalDeReporte.Suma(ClaveDeRango(i), "Rango " + i, "importe")),
        ]);

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [PorPagar, Antiguedad];
}

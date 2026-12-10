using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Nombres y filtros comunes de los reportes de traspasos (SPEC-REP-002 §5.2). INV devuelve ids y cifras; REP cruza el nombre de la sucursal (CORE) y la clasificación del producto (CAT).</summary>
internal static class ComposicionDeTraspasos
{
    public const string SinNombre = "Sin nombre";

    /// <summary>Un filtro de sucursal de otra empresa o inexistente es 404 (SPEC-REP-002 §6.1), nunca un reporte vacío.</summary>
    public static async Task<Resultado<FiltroDeTraspasosParaReporte>> FiltroAsync(ISucursales sucursales, ContextoDeEjecucion contexto, bool conEstado, CancellationToken cancelacion)
    {
        var estado = conEstado ? contexto.Texto("estado") : null;
        if (estado is not null && !ReportesDeTraspasosDefinidos.Estados.Contains(estado))
        {
            return Resultado.Fallo<FiltroDeTraspasosParaReporte>(ErroresReportes.DatosInvalidos("estado", "Use enviado, recibido_parcial, recibido o cerrado."));
        }

        var destino = contexto.Identificador("sucursalDestinoId");
        if (destino is { } d && await sucursales.ConsultarAsync(contexto.Alcance.EmpresaId, d, cancelacion) is null)
        {
            return Resultado.Fallo<FiltroDeTraspasosParaReporte>(ErroresReportes.NoExiste());
        }

        return Resultado.Correcto(new FiltroDeTraspasosParaReporte(estado, destino, contexto.Identificador("conceptoId")));
    }

    public static async Task<IReadOnlyDictionary<Guid, string>> NombresAsync(ISucursales sucursales, Guid empresaId, IEnumerable<Guid> ids, CancellationToken cancelacion)
    {
        var nombres = new Dictionary<Guid, string>();
        foreach (var id in ids.Distinct())
        {
            if (await sucursales.ConsultarAsync(empresaId, id, cancelacion) is { } s)
            {
                nombres[id] = s.Nombre;
            }
        }

        return nombres;
    }

    public static string Nombre(IReadOnlyDictionary<Guid, string> nombres, Guid id) => nombres.TryGetValue(id, out var n) ? n : SinNombre;

    public static Dictionary<string, object?> Producto(ClasificacionDeConcepto c) => new()
    {
        ["codigo"] = c.Codigo,
        ["nombre"] = c.Nombre,
        ["categoria"] = c.Categoria ?? "Sin categoría",
        ["marca"] = c.Marca ?? "Sin marca",
        ["unidad"] = c.UnidadClave,
        ["conceptoId"] = c.ConceptoId,
    };
}

/// <summary><c>traspasos</c> (§5.2): por traspaso enviado en el periodo desde las sucursales del alcance, con folio, origen, destino, estado, enviado, recibido, dañado, diferencia y días en tránsito (hoy − enviado, si no está cerrado).</summary>
public sealed class ReporteDeTraspasos(IConsultasInventario inventario, ISucursales sucursales, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeTraspasosDefinidos.Traspasos;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var filtro = await ComposicionDeTraspasos.FiltroAsync(sucursales, contexto, true, cancelacion);
        if (!filtro.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(filtro.Error!);
        }

        var filas = await inventario.TraspasosAsync(contexto.Alcance, filtro.Valor!, contexto.Periodo!, reloj.Ahora, cancelacion);
        var nombres = await ComposicionDeTraspasos.NombresAsync(sucursales, contexto.Alcance.EmpresaId, filas.SelectMany(f => new[] { f.SucursalOrigenId, f.SucursalDestinoId }), cancelacion);
        decimal enviado = 0m, recibido = 0m, danado = 0m, diferencia = 0m;
        var datos = new List<Dictionary<string, object?>>(filas.Count);
        foreach (var f in filas)
        {
            datos.Add(new Dictionary<string, object?>
            {
                ["id"] = f.Id,
                ["folio"] = f.Folio,
                ["origen"] = ComposicionDeTraspasos.Nombre(nombres, f.SucursalOrigenId),
                ["destino"] = ComposicionDeTraspasos.Nombre(nombres, f.SucursalDestinoId),
                ["destinoId"] = f.SucursalDestinoId,
                ["estado"] = f.Estado,
                ["enviadoEn"] = f.EnviadoEn,
                ["enviado"] = f.Enviado,
                ["recibido"] = f.Recibido,
                ["danado"] = f.Danado,
                ["diferencia"] = f.Diferencia,
                ["diasEnTransito"] = f.DiasEnTransito,
            });
            enviado += f.Enviado;
            recibido += f.Recibido;
            danado += f.Danado;
            diferencia += f.Diferencia;
        }

        var totales = new Dictionary<string, object?> { ["traspasos"] = datos.Count, ["enviado"] = enviado, ["recibido"] = recibido, ["danado"] = danado, ["diferencia"] = diferencia };
        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, false), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "enviadoEn", "folio"), totales, datos.Count, []));
    }
}

/// <summary><c>en-transito</c> (§5.2): Σ en tránsito por producto y sucursal destino, al momento. Lo calcula INV desde los traspasos no cerrados (BR-INV-002); sin costo.</summary>
public sealed class ReporteDeEnTransito(IConsultasInventario inventario, IConsultasCatalogo catalogo, ISucursales sucursales) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeTraspasosDefinidos.EnTransito;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var filtro = await ComposicionDeTraspasos.FiltroAsync(sucursales, contexto, false, cancelacion);
        if (!filtro.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(filtro.Error!);
        }

        var filas = await inventario.EnTransitoAsync(contexto.Alcance, filtro.Valor!, cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        var nombres = await ComposicionDeTraspasos.NombresAsync(sucursales, contexto.Alcance.EmpresaId, clasificadas.Select(x => x.Fila.SucursalDestinoId), cancelacion);
        decimal total = 0m;
        var datos = new List<Dictionary<string, object?>>(clasificadas.Count);
        foreach (var (f, c) in clasificadas)
        {
            var fila = ComposicionDeTraspasos.Producto(c);
            fila["destino"] = ComposicionDeTraspasos.Nombre(nombres, f.SucursalDestinoId);
            fila["destinoId"] = f.SucursalDestinoId;
            fila["enTransito"] = f.EnTransito;
            total += f.EnTransito;
            datos.Add(fila);
        }

        var totales = new Dictionary<string, object?> { ["productos"] = datos.Count, ["enTransito"] = total };
        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, false), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "destino", "codigo"), totales, datos.Count, []));
    }
}

/// <summary><c>diferencias-traspaso</c> (§5.2): faltantes y daños de los traspasos cerrados en el periodo, por traspaso, producto y sucursal, con su ajuste y su estado. El costo de envío y su valor, solo con <c>cat.costo.consultar</c>.</summary>
public sealed class ReporteDeDiferenciasDeTraspaso(IConsultasInventario inventario, IConsultasCatalogo catalogo, ISucursales sucursales) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeTraspasosDefinidos.DiferenciasDeTraspaso;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var conCosto = contexto.Alcance.ConCosto;
        var filtro = await ComposicionDeTraspasos.FiltroAsync(sucursales, contexto, false, cancelacion);
        if (!filtro.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(filtro.Error!);
        }

        var filas = await inventario.DiferenciasDeTraspasoAsync(contexto.Alcance, filtro.Valor!, contexto.Periodo!, cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        var nombres = await ComposicionDeTraspasos.NombresAsync(sucursales, contexto.Alcance.EmpresaId, clasificadas.SelectMany(x => new[] { x.Fila.SucursalOrigenId, x.Fila.SucursalDestinoId }), cancelacion);
        decimal enviado = 0m, recibido = 0m, danado = 0m, faltante = 0m, valorFaltante = 0m, valorDanado = 0m;
        var datos = new List<Dictionary<string, object?>>(clasificadas.Count);
        foreach (var (f, c) in clasificadas)
        {
            var fila = ComposicionDeTraspasos.Producto(c);
            fila["id"] = f.TraspasoId;
            fila["folio"] = f.Folio;
            fila["origen"] = ComposicionDeTraspasos.Nombre(nombres, f.SucursalOrigenId);
            fila["destino"] = ComposicionDeTraspasos.Nombre(nombres, f.SucursalDestinoId);
            fila["enviado"] = f.Enviado;
            fila["recibido"] = f.Recibido;
            fila["danado"] = f.Danado;
            fila["faltante"] = f.Faltante;
            fila["ajusteId"] = f.AjusteId;
            fila["ajusteFolio"] = f.AjusteFolio;
            fila["ajusteEstado"] = f.AjusteEstado;
            fila["cerradoEn"] = f.CerradoEn;
            enviado += f.Enviado;
            recibido += f.Recibido;
            danado += f.Danado;
            faltante += f.Faltante;
            if (conCosto)
            {
                var costo = f.CostoEnvio ?? 0m;
                var vf = ReglasDeReporte.ACentavos(f.Faltante * costo);
                var vd = ReglasDeReporte.ACentavos(f.Danado * costo);
                fila["costoEnvio"] = f.CostoEnvio;
                fila["valorFaltante"] = vf;
                fila["valorDanado"] = vd;
                valorFaltante += vf;
                valorDanado += vd;
            }

            datos.Add(fila);
        }

        var totales = new Dictionary<string, object?> { ["lineas"] = datos.Count, ["enviado"] = enviado, ["recibido"] = recibido, ["danado"] = danado, ["faltante"] = faltante };
        if (conCosto)
        {
            totales["valorFaltante"] = valorFaltante;
            totales["valorDanado"] = valorDanado;
        }

        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, conCosto), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "cerradoEn", "folio", "codigo"), totales, datos.Count, []));
    }
}

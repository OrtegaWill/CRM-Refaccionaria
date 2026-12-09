using System.Globalization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Reportes.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Nombres y filtros comunes de los reportes de compras (SPEC-REP-002 §5.1). COM devuelve ids y cifras; REP cruza proveedor (TER), producto y marca (CAT) y almacén (INV).</summary>
internal static class ComposicionDeCompras
{
    public const string SinNombre = "Sin nombre";

    public static FiltroDeComprasParaReporte Filtro(ContextoDeEjecucion contexto) => new(contexto.Identificador("proveedorId"), contexto.Identificador("conceptoId"), contexto.Identificador("almacenId"));

    public static async Task<IReadOnlyDictionary<Guid, string>> ProveedoresAsync(ITerceros terceros, ContextoDeEjecucion contexto, IEnumerable<Guid> ids, CancellationToken cancelacion) =>
        await terceros.NombresAsync(contexto.Alcance.EmpresaId, [.. ids.Distinct()], cancelacion);

    /// <summary>Los nombres de los almacenes que INV conoce en el alcance. Solo se conocen los que tuvieron movimiento en el periodo o, al momento, los que tienen saldo; el resto sale como «Sin nombre» y su id viaja en <c>almacenId</c>.</summary>
    public static async Task<IReadOnlyDictionary<Guid, string>> AlmacenesAsync(IConsultasInventario inventario, ContextoDeEjecucion contexto, CancellationToken cancelacion) =>
        (await inventario.OpcionesDeAlmacenAsync(contexto.Alcance, contexto.Periodo, cancelacion)).ToDictionary(a => a.Id, a => a.Nombre);

    public static string Nombre(IReadOnlyDictionary<Guid, string> nombres, Guid? id) => id is { } i && nombres.TryGetValue(i, out var n) ? n : SinNombre;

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

/// <summary><c>compras-proveedor</c> (§5.1, CP-REP-55): recepciones confirmadas (con sus correcciones) menos devoluciones del periodo, por proveedor, producto y almacén. Sin <c>cat.costo.consultar</c> solo viajan cantidades.</summary>
public sealed class ReporteDeComprasPorProveedor(IConsultasCompras compras, IConsultasCatalogo catalogo, ITerceros terceros, IConsultasInventario inventario) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeComprasDefinidos.ComprasPorProveedor;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var conCosto = contexto.Alcance.ConCosto;
        var filas = await compras.ComprasPorProveedorAsync(contexto.Alcance, ComposicionDeCompras.Filtro(contexto), contexto.Periodo!, cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        var proveedores = await ComposicionDeCompras.ProveedoresAsync(terceros, contexto, clasificadas.Select(x => x.Fila.ProveedorId), cancelacion);
        var almacenes = await ComposicionDeCompras.AlmacenesAsync(inventario, contexto, cancelacion);
        decimal recibido = 0m, devuelto = 0m, cantidadRecibida = 0m, cantidadDevuelta = 0m;
        var datos = new List<Dictionary<string, object?>>(clasificadas.Count);
        foreach (var (f, c) in clasificadas)
        {
            var fila = ComposicionDeCompras.Producto(c);
            fila["proveedor"] = ComposicionDeCompras.Nombre(proveedores, f.ProveedorId);
            fila["proveedorId"] = f.ProveedorId;
            fila["almacen"] = ComposicionDeCompras.Nombre(almacenes, f.AlmacenId);
            fila["almacenId"] = f.AlmacenId;
            fila["cantidadRecibida"] = f.CantidadRecibida;
            fila["cantidadDevuelta"] = f.CantidadDevuelta;
            fila["cantidadNeta"] = f.CantidadRecibida - f.CantidadDevuelta;
            cantidadRecibida += f.CantidadRecibida;
            cantidadDevuelta += f.CantidadDevuelta;
            if (conCosto)
            {
                var r = ReglasDeReporte.ACentavos(f.ImporteRecibido ?? 0m);
                var d = ReglasDeReporte.ACentavos(f.ImporteDevuelto ?? 0m);
                fila["importeRecibido"] = r;
                fila["importeDevuelto"] = d;
                fila["importe"] = r - d;
                recibido += r;
                devuelto += d;
            }

            datos.Add(fila);
        }

        var totales = new Dictionary<string, object?> { ["cantidadRecibida"] = cantidadRecibida, ["cantidadDevuelta"] = cantidadDevuelta, ["cantidadNeta"] = cantidadRecibida - cantidadDevuelta };
        if (conCosto)
        {
            totales["importeRecibido"] = recibido;
            totales["importeDevuelto"] = devuelto;
            totales["importe"] = recibido - devuelto;
        }

        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, conCosto), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "proveedor", "codigo", "almacen"), totales, datos.Count, []));
    }
}

/// <summary><c>pendientes-recibir</c> (§5.1, CP-REP-56): por línea de orden enviada, ordenado menos recibido, con fecha esperada y días de atraso (hoy de la sucursal). Al momento.</summary>
public sealed class ReporteDePendientesDeRecibir(IConsultasCompras compras, IConsultasCatalogo catalogo, ITerceros terceros, IConsultasInventario inventario, IZonaDeLaSucursal zona, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeComprasDefinidos.PendientesDeRecibir;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), reloj.Ahora, cancelacion);
        var filas = await compras.PendientesDeRecibirAsync(contexto.Alcance, ComposicionDeCompras.Filtro(contexto), hoy, cancelacion);
        var clasificadas = await ComposicionDeReportes.ClasificarAsync(catalogo, contexto, filas, f => f.ConceptoId, cancelacion);
        var proveedores = await ComposicionDeCompras.ProveedoresAsync(terceros, contexto, clasificadas.Select(x => x.Fila.ProveedorId), cancelacion);
        var almacenes = await ComposicionDeCompras.AlmacenesAsync(inventario, contexto, cancelacion);
        decimal ordenada = 0m, recibida = 0m, pendiente = 0m;
        var datos = new List<Dictionary<string, object?>>(clasificadas.Count);
        foreach (var (f, c) in clasificadas)
        {
            var fila = ComposicionDeCompras.Producto(c);
            fila["id"] = f.LineaId;
            fila["ordenId"] = f.OrdenId;
            fila["folio"] = f.Folio;
            fila["proveedor"] = ComposicionDeCompras.Nombre(proveedores, f.ProveedorId);
            fila["proveedorId"] = f.ProveedorId;
            fila["almacen"] = f.AlmacenId is null ? "Sin almacén" : ComposicionDeCompras.Nombre(almacenes, f.AlmacenId);
            fila["almacenId"] = f.AlmacenId;
            fila["ordenada"] = f.Ordenada;
            fila["recibida"] = f.Recibida;
            fila["pendiente"] = f.Pendiente;
            fila["fechaEsperada"] = f.FechaEsperada?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            fila["diasDeAtraso"] = f.DiasDeAtraso;
            ordenada += f.Ordenada;
            recibida += f.Recibida;
            pendiente += f.Pendiente;
            datos.Add(fila);
        }

        var totales = new Dictionary<string, object?> { ["lineas"] = datos.Count, ["ordenada"] = ordenada, ["recibida"] = recibida, ["pendiente"] = pendiente };
        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, false), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "folio", "codigo"), totales, datos.Count, []));
    }
}

/// <summary><c>ordenes-abiertas</c> (§5.1): requisiciones <c>registrada</c> o <c>enAtencion</c> y órdenes <c>borrador</c>, <c>autorizada</c> o <c>enviada</c>, con su antigüedad. El importe de las órdenes solo con costo.</summary>
public sealed class ReporteDeOrdenesAbiertas(IConsultasCompras compras, ITerceros terceros, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeComprasDefinidos.OrdenesAbiertas;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var tipo = contexto.Texto("tipo");
        if (tipo is not null and not "requisicion" and not "orden")
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("tipo", "Use requisicion u orden."));
        }

        var conCosto = contexto.Alcance.ConCosto;
        var proveedorId = contexto.Identificador("proveedorId");
        var filas = (await compras.OrdenesAbiertasAsync(contexto.Alcance, reloj.Ahora, cancelacion))
            .Where(f => (tipo is null || f.Tipo == tipo) && (proveedorId is null || f.ProveedorId == proveedorId)).ToList();
        var proveedores = await ComposicionDeCompras.ProveedoresAsync(terceros, contexto, filas.Where(f => f.ProveedorId is not null).Select(f => f.ProveedorId!.Value), cancelacion);
        decimal importe = 0m;
        var datos = new List<Dictionary<string, object?>>(filas.Count);
        foreach (var f in filas)
        {
            var fila = new Dictionary<string, object?>
            {
                ["id"] = f.Id,
                ["tipo"] = f.Tipo,
                ["folio"] = f.Folio,
                ["estado"] = f.Estado,
                ["proveedor"] = f.ProveedorId is null ? null : ComposicionDeCompras.Nombre(proveedores, f.ProveedorId),
                ["proveedorId"] = f.ProveedorId,
                ["creado"] = f.Creado,
                ["antiguedadEnDias"] = f.AntiguedadEnDias,
            };
            if (conCosto)
            {
                var valor = f.Importe is { } i ? ReglasDeReporte.ACentavos(i) : (decimal?)null;
                fila["importe"] = valor;
                importe += valor ?? 0m;
            }

            datos.Add(fila);
        }

        var totales = new Dictionary<string, object?> { ["registros"] = datos.Count, ["requisiciones"] = filas.Count(f => f.Tipo == "requisicion"), ["ordenes"] = filas.Count(f => f.Tipo == "orden") };
        if (conCosto)
        {
            totales["importe"] = importe;
        }

        return Resultado.Correcto(new ResultadoDeEjecucion(ComposicionDeReportes.Columnas(Definicion, conCosto), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "folio", "tipo"), totales, datos.Count, []));
    }
}

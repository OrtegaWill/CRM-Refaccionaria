using System.Globalization;
using Plataforma.Caja.Contratos;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Una opción de un filtro: lo que la pantalla muestra (<see cref="Nombre"/>) y lo que manda de vuelta (<see cref="Id"/>). Nunca se pide escribir un identificador.</summary>
public sealed record OpcionDeFiltro(string Id, string Nombre);

/// <summary>Lo que una fuente necesita para buscar opciones: el reporte, el alcance (con el usuario propio si lo hay), el periodo (nulo en los reportes «al momento») y la búsqueda.</summary>
public sealed record ContextoDeOpciones(DefinicionDeReporte Definicion, SesionActual Sesion, AlcanceDeReporte Alcance, PeriodoDeReporte? Periodo, string Filtro, string? Busqueda);

/// <summary>
/// De dónde salen las opciones de un filtro (SPEC-REP-001 §6.1, precisiones al construir). Cada módulo con filtros de este tipo (ventas, caja, inventario…) agrega una fuente; REP busca la primera que
/// atienda ese reporte y ese filtro. La fuente devuelve todo lo que aparece en el periodo dentro del alcance; REP busca por nombre, ordena y pagina.
/// </summary>
public interface IFuenteDeOpciones
{
    bool Atiende(DefinicionDeReporte definicion, string filtro);

    Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion);
}

/// <summary>Opciones de los reportes de VEN: vendedor, autorizador, marca, categoría, cliente y motivo.</summary>
public sealed class OpcionesDeVentas(IConsultasVentas ventas, IUsuarios usuarios) : IFuenteDeOpciones
{
    private static readonly string[] Filtros = ["vendedorId", "autorizadorId", "marca", "categoria", "clienteId", "motivoId"];

    public bool Atiende(DefinicionDeReporte definicion, string filtro)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return definicion.Modulo == "ven" && Filtros.Contains(filtro);
    }

    public async Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (contexto.Filtro is "clienteId" or "motivoId")
        {
            var conNombre = await ventas.OpcionesConNombreAsync(contexto.Alcance, contexto.Periodo!, contexto.Filtro, cancelacion);
            return [.. conNombre.Where(o => o.Id is not null && o.Texto is not null).Select(o => new OpcionDeFiltro(o.Id!.Value.ToString(), o.Texto!))];
        }

        var esTexto = contexto.Filtro is "marca" or "categoria";
        var r = await ventas.OpcionesAsync(contexto.Alcance, contexto.Periodo!, contexto.Definicion.Clave, contexto.Filtro, esTexto ? contexto.Busqueda : null, cancelacion);
        if (esTexto)
        {
            return [.. r.Where(o => o.Texto is not null).Select(o => new OpcionDeFiltro(o.Texto!, o.Texto!))];
        }

        return await OpcionesDePersonas.NombrarAsync(usuarios, r.Where(o => o.Id is not null).Select(o => o.Id!.Value), contexto, cancelacion);
    }
}

/// <summary>Opciones de <c>excepciones</c>: solicitante, autorizador y acción.</summary>
public sealed class OpcionesDeExcepciones(IConsultasAutorizaciones autorizaciones, IUsuarios usuarios) : IFuenteDeOpciones
{
    private static readonly string[] Filtros = ["solicitanteId", "autorizadorId", "accion"];

    public bool Atiende(DefinicionDeReporte definicion, string filtro)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return definicion.Modulo == "core" && Filtros.Contains(filtro);
    }

    public async Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var r = await autorizaciones.OpcionesAsync(contexto.Alcance, contexto.Periodo!, contexto.Filtro, cancelacion);
        if (contexto.Filtro == "accion")
        {
            return [.. r.Where(o => o.Texto is not null).Select(o => new OpcionDeFiltro(o.Texto!, o.Texto!))];
        }

        return await OpcionesDePersonas.NombrarAsync(usuarios, r.Where(o => o.Id is not null).Select(o => o.Id!.Value), contexto, cancelacion);
    }
}

/// <summary>Opciones de caja y cajero (POS): lo que tuvo turno en el periodo. La caja también filtra las ventas, por eso la atiende en los reportes de VEN.</summary>
public sealed class OpcionesDeCaja(IConsultasCaja caja, IUsuarios usuarios) : IFuenteDeOpciones
{
    public bool Atiende(DefinicionDeReporte definicion, string filtro)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return (filtro == "cajaId" && definicion.Modulo is "pos" or "ven") || (filtro == "cajeroId" && definicion.Modulo == "pos");
    }

    public async Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var r = await caja.OpcionesAsync(contexto.Alcance, contexto.Periodo!, contexto.Filtro, cancelacion);
        return contexto.Filtro == "cajaId"
            ? [.. r.Where(o => o.Texto is not null).Select(o => new OpcionDeFiltro(o.Id.ToString(), o.Texto!))]
            : await OpcionesDePersonas.NombrarAsync(usuarios, r.Select(o => o.Id), contexto, cancelacion);
    }
}

/// <summary>
/// Opciones de «Sucursal destino» de los reportes de traspasos (IT-475): las sucursales ACTIVAS de la empresa de la sesión (nunca las de otra empresa; BR-CORE-001), por nombre.
/// </summary>
public sealed class OpcionesDeSucursalDestino(ISucursales sucursales) : IFuenteDeOpciones
{
    private static readonly string[] Reportes = ["traspasos", "en-transito", "diferencias-traspaso"];

    public bool Atiende(DefinicionDeReporte definicion, string filtro)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return filtro == "sucursalDestinoId" && Reportes.Contains(definicion.Clave);
    }

    public async Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var activas = await sucursales.ListarActivasAsync(contexto.Alcance.EmpresaId, cancelacion);
        return [.. activas.Select(x => new OpcionDeFiltro(x.Id.ToString(), x.Nombre))];
    }
}

/// <summary>Opciones de almacén (INV): con movimiento en el periodo (kardex) o con saldo (reportes al momento).</summary>
public sealed class OpcionesDeAlmacen(IConsultasInventario inventario) : IFuenteDeOpciones
{
    public bool Atiende(DefinicionDeReporte definicion, string filtro)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return definicion.Modulo == "inv" && filtro == "almacenId";
    }

    public async Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var r = await inventario.OpcionesDeAlmacenAsync(contexto.Alcance, contexto.Periodo, cancelacion);
        return [.. r.Select(o => new OpcionDeFiltro(o.Id.ToString(), o.Nombre))];
    }
}

/// <summary>
/// Producto en los reportes de VEN: los vendidos (o corregidos) en el periodo según las ventas por producto, con el alcance del reporte; el código y el nombre son los actuales de CAT, y la búsqueda
/// encuentra por cualquiera de los dos.
/// </summary>
public sealed class OpcionesDeProductoVendido(IConsultasVentas ventas, IConsultasCatalogo catalogo) : IFuenteDeOpciones
{
    public bool Atiende(DefinicionDeReporte definicion, string filtro)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return definicion.Modulo == "ven" && filtro == "conceptoId";
    }

    public async Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var r = await ventas.VentasAsync(contexto.Alcance, contexto.Periodo!, new FiltroDeVentas(AgrupacionDeVentas.Producto), new PaginaDeReporte(0, int.MaxValue, null), cancelacion);
        var clasificaciones = await OpcionesDeCatalogo.ClasificarAsync(catalogo, contexto.Alcance.EmpresaId, r.Filas.Where(f => f.GrupoId is not null).Select(f => f.GrupoId!.Value), cancelacion);
        return OpcionesDeCatalogo.Productos(clasificaciones);
    }
}

/// <summary>
/// Producto, categoría y marca de los reportes de inventario: los de los productos que aparecen en el reporte (al momento o en el periodo), con la clasificación actual de CAT. En <c>existencias</c>
/// entran también los saldos en cero (la consulta puede pedirlos o ir a una fecha pasada). INV no lee costos: las opciones se piden sin costo.
/// </summary>
public sealed class OpcionesDeProductoEnInventario(IConsultasInventario inventario, IConsultasCatalogo catalogo, IReloj reloj) : IFuenteDeOpciones
{
    private static readonly string[] Filtros = ["conceptoId", "categoriaId", "marcaId"];

    public bool Atiende(DefinicionDeReporte definicion, string filtro)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return definicion.Modulo == "inv" && Filtros.Contains(filtro);
    }

    public async Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var clasificaciones = await OpcionesDeCatalogo.ClasificarAsync(catalogo, contexto.Alcance.EmpresaId, await ConceptosAsync(contexto, cancelacion), cancelacion);
        return contexto.Filtro switch
        {
            "categoriaId" => OpcionesDeCatalogo.Distintas(clasificaciones.Select(c => (c.CategoriaId, c.Categoria))),
            "marcaId" => OpcionesDeCatalogo.Distintas(clasificaciones.Select(c => (c.MarcaId, c.Marca))),
            _ => OpcionesDeCatalogo.Productos(clasificaciones),
        };
    }

    private async Task<IEnumerable<Guid>> ConceptosAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        var alcance = contexto.Alcance;
        var filtro = new FiltroDeInventarioParaReporte();
        return contexto.Definicion.Clave switch
        {
            "por-agotarse" => (await inventario.PorAgotarseAsync(alcance, filtro, cancelacion)).Filas.Select(f => f.ConceptoId),
            "kardex-resumido" => (await inventario.KardexResumidoAsync(alcance, filtro, contexto.Periodo!, cancelacion)).Select(f => f.ConceptoId),
            "negativos" => (await inventario.NegativosAsync(alcance, filtro, cancelacion)).Select(f => f.ConceptoId),
            "reservas" => (await inventario.ReservasAsync(alcance, filtro, reloj.Ahora, cancelacion)).Select(f => f.ConceptoId),
            _ => (await inventario.ExistenciasAsync(alcance, filtro with { IncluirCero = contexto.Definicion.Clave == "existencias" }, null, cancelacion)).Select(f => f.ConceptoId),
        };
    }
}

/// <summary>Cliente de <c>cartera</c>: quien tiene adeudo hoy en el alcance; FIN ya trae el nombre que le pide a TER.</summary>
public sealed class OpcionesDeClienteDeCartera(IConsultasCartera cartera, IZonaDeLaSucursal zona, IReloj reloj) : IFuenteDeOpciones
{
    public bool Atiende(DefinicionDeReporte definicion, string filtro)
    {
        ArgumentNullException.ThrowIfNull(definicion);
        return definicion.Modulo == "fin" && filtro == "clienteId";
    }

    public async Task<IReadOnlyList<OpcionDeFiltro>> BuscarAsync(ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var sucursal = contexto.Alcance.SucursalIds.Contains(contexto.Sesion.SucursalId) ? contexto.Sesion.SucursalId : contexto.Alcance.SucursalIds[0];
        var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, sucursal, reloj.Ahora, cancelacion);
        var filas = await cartera.CarteraAsync(contexto.Alcance, hoy, new FiltroDeCartera(null, false), cancelacion);
        return [.. filas.DistinctBy(f => f.ClienteId).Select(f => new OpcionDeFiltro(f.ClienteId.ToString(), f.Cliente))];
    }
}

/// <summary>Cruce común de identificadores de producto con la clasificación de CAT, en lotes de 1,000.</summary>
internal static class OpcionesDeCatalogo
{
    private const int Lote = 1_000;

    public static async Task<List<ClasificacionDeConcepto>> ClasificarAsync(IConsultasCatalogo catalogo, Guid empresaId, IEnumerable<Guid> conceptoIds, CancellationToken cancelacion)
    {
        var resultado = new List<ClasificacionDeConcepto>();
        foreach (var lote in conceptoIds.Distinct().Chunk(Lote))
        {
            resultado.AddRange(await catalogo.ClasificacionAsync(empresaId, lote, cancelacion));
        }

        return resultado;
    }

    public static IReadOnlyList<OpcionDeFiltro> Productos(IEnumerable<ClasificacionDeConcepto> clasificaciones) =>
        [.. clasificaciones.Select(c => new OpcionDeFiltro(c.ConceptoId.ToString(), $"{c.Codigo} · {c.Nombre}"))];

    public static IReadOnlyList<OpcionDeFiltro> Distintas(IEnumerable<(Guid? Id, string? Nombre)> valores) =>
        [.. valores.Where(v => v.Id is not null && v.Nombre is not null).DistinctBy(v => v.Id).Select(v => new OpcionDeFiltro(v.Id!.Value.ToString(), v.Nombre!))];
}

/// <summary>Resolución común de personas: con alcance propio, solo la de la sesión; el nombre sale de <see cref="IUsuarios"/> (un identificador sin usuario no aparece).</summary>
public static class OpcionesDePersonas
{
    public static async Task<IReadOnlyList<OpcionDeFiltro>> NombrarAsync(IUsuarios usuarios, IEnumerable<Guid> ids, ContextoDeOpciones contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(usuarios);
        ArgumentNullException.ThrowIfNull(contexto);
        var lista = ids.Distinct().ToList();
        if (contexto.Alcance.SoloUsuarioId is { } solo)
        {
            lista = [.. lista.Where(i => i == solo)];
        }

        var nombres = await usuarios.ObtenerAsync(lista, cancelacion);
        return [.. lista.Where(nombres.ContainsKey).Select(i => new OpcionDeFiltro(i.ToString(), nombres[i].Nombre))];
    }
}

/// <summary>
/// <c>GET /rep/{reporte}/opciones/{filtro}?desde&amp;hasta&amp;q&amp;pagina&amp;tamano</c>: con el permiso, el módulo y el alcance del reporte, quién o qué aparece en el periodo. Con alcance propio, solo la persona
/// de la sesión. Solo lectura, en la misma vista consistente que un reporte.
/// </summary>
public sealed class ConsultarOpcionesDeReporte(
    IEnumerable<IEjecutorDeReporte> ejecutores,
    IEnumerable<IFuenteDeOpciones> fuentes,
    IPermisos permisos,
    IModulosHabilitados modulos,
    IParametros parametros,
    IPeriodosDeReporte periodos,
    IAlcanceDeConsulta alcances,
    ComandosSql sql)
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(30);

    public async Task<Resultado<object>> ConsultarAsync(SesionActual sesion, string clave, string filtro, IReadOnlyDictionary<string, string> p, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var d = ejecutores.FirstOrDefault(e => e.Definicion.Clave == clave)?.Definicion;
        if (d is null)
        {
            return Resultado.Fallo<object>(ErroresReportes.NoExiste());
        }

        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var general = concedidos.Tiene(d.PermisoGeneral);
        if (!general && !(d.PermisoPropio is not null && concedidos.Tiene(d.PermisoPropio)))
        {
            return Resultado.Fallo<object>(ErroresReportes.PermisoDenegado());
        }

        if (!await modulos.EstaHabilitadoAsync(d.Modulo, sesion, cancelacion))
        {
            return Resultado.Fallo<object>(ErroresReportes.ModuloDeshabilitado());
        }

        var fuente = d.Filtros.Any(f => f.Clave == filtro) ? fuentes.FirstOrDefault(f => f.Atiende(d, filtro)) : null;
        if (fuente is null)
        {
            return Resultado.Fallo<object>(ErroresReportes.NoExiste());
        }

        var pagina = Entero(p, "pagina", 1);
        var tamano = Entero(p, "tamano", ReglasDeReporte.TamanoPorOmision);
        if (pagina < 1 || tamano < 1)
        {
            throw new PeticionDeReporteMalFormadaException();
        }

        tamano = Math.Min(tamano, ReglasDeReporte.TamanoMaximo);
        Guid? solo = general ? null : sesion.UsuarioId;
        IReadOnlyList<Guid> sucursales = [sesion.SucursalId];
        if (p.TryGetValue("alcance", out var alc) && alc == "empresa")
        {
            sucursales = await alcances.SucursalesConPermisoAsync(sesion.UsuarioId, sesion.EmpresaId, general ? d.PermisoGeneral : d.PermisoPropio!, cancelacion);
            if (sucursales.Count == 0 || !general)
            {
                return Resultado.Fallo<object>(ErroresReportes.AlcanceNoPermitido());
            }
        }

        PeriodoDeReporte? periodo = null;
        if (d.Tiempo == TiempoDeReporte.Periodo)
        {
            var maximo = await EnteroDeParametroAsync(ParametrosDeReportes.PeriodoMaximoDias, 93, cancelacion);
            var maximoExportacion = await EnteroDeParametroAsync(ParametrosDeReportes.PeriodoMaximoExportacionDias, 1100, cancelacion);
            var fechas = ReglasDeReporte.ValidarPeriodo(Fecha(p, "desde"), Fecha(p, "hasta"), maximo, maximoExportacion);
            if (!fechas.EsCorrecto)
            {
                return Resultado.Fallo<object>(fechas.Error!);
            }

            periodo = await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, fechas.Valor.Desde, fechas.Valor.Hasta, cancelacion);
        }

        // Las opciones nunca llevan costo: se piden siempre con ConCosto en falso.
        var contexto = new ContextoDeOpciones(d, sesion, new AlcanceDeReporte(sesion.EmpresaId, sucursales, solo, false), periodo, filtro, p.TryGetValue("q", out var q) && !string.IsNullOrWhiteSpace(q) ? q.Trim() : null);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
        limite.CancelAfter(Limite);
        IReadOnlyList<OpcionDeFiltro> todas;
        try
        {
            await sql.EjecutarAsync("SET TRANSACTION ISOLATION LEVEL REPEATABLE READ", limite.Token);
            await sql.EjecutarAsync("START TRANSACTION READ ONLY", limite.Token);
            try
            {
                todas = await fuente.BuscarAsync(contexto, limite.Token);
            }
            finally
            {
                await sql.EjecutarAsync("COMMIT", CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (!cancelacion.IsCancellationRequested)
        {
            return Resultado.Fallo<object>(ErroresReportes.ConsultaDemasiadoAmplia());
        }

        var filtradas = contexto.Busqueda is null ? todas : [.. todas.Where(o => o.Nombre.Contains(contexto.Busqueda, StringComparison.CurrentCultureIgnoreCase))];
        var ordenadas = filtradas.OrderBy(o => o.Nombre, StringComparer.CurrentCultureIgnoreCase).ThenBy(o => o.Id, StringComparer.Ordinal).ToList();
        return Resultado.Correcto<object>(new
        {
            datos = ordenadas.Skip(new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar).Take(tamano).Select(o => new { id = o.Id, nombre = o.Nombre }),
            pagina,
            tamano,
            total = ordenadas.Count,
        });
    }

    private async Task<int> EnteroDeParametroAsync(string codigo, int omision, CancellationToken cancelacion)
    {
        var r = await parametros.ObtenerAsync(codigo, cancelacion);
        return r.EsCorrecto ? r.Valor.Entero : omision;
    }

    private static int Entero(IReadOnlyDictionary<string, string> p, string clave, int omision) =>
        p.TryGetValue(clave, out var v) && v.Length > 0 ? (int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new PeticionDeReporteMalFormadaException()) : omision;

    private static DateOnly? Fecha(IReadOnlyDictionary<string, string> p, string clave) =>
        p.TryGetValue(clave, out var v) && v.Length > 0
            ? (DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : throw new PeticionDeReporteMalFormadaException())
            : null;
}

using Plataforma.Compartido.Datos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Las cotizaciones como documentos por seguir de CRM (SPEC-CRM-001 §6.1 punto 2, <see cref="IDocumentosPorSeguir"/>). Sin sesión: empresa, sucursal y responsable llegan como datos, de solo lectura.
/// Responsable = quien la creó; importe = el total; nombre = la copia del cliente. Decide la fecha de vigencia, no la tarea de vencimiento. No viajan líneas, costo ni margen.
/// </summary>
public sealed class DocumentosPorSeguirDeCotizaciones(ComandosSql sql) : IDocumentosPorSeguir
{
    private const string Columnas = "id, folio, cliente_id, cliente_nombre, creado_por, total, moneda, vigente_hasta, estado";

    public string Modulo => DeclaracionVentas.Codigo;

    public string Tipo => CotizacionDeOrigen.TipoDeOrigen;

    public string Titulo => "Cotizaciones";

    public string PermisoRequerido => PermisosDeVentas.CotizacionCrear;

    public string PermisoVerTodos => PermisosDeVentas.CotizacionConsultarTodas;

    private static DateTime Dia(DateOnly d) => d.ToDateTime(TimeOnly.MinValue);

    private static DocumentoPorSeguir Leer(System.Data.Common.DbDataReader l, DateOnly? hoy = null)
    {
        var vigente = DateOnly.FromDateTime(l.GetDateTime(7));
        var estado = l.GetString(8);
        if (estado == "abierta" && hoy is { } h && vigente < h)
        {
            estado = "vencida";
        }

        return new DocumentoPorSeguir(l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetString(3), Utiles.GuidONulo(l, 4), l.GetDecimal(5), l.GetString(6), vigente, estado);
    }

    private static (string Donde, List<(string, object?)> P) Base(AlcanceDeSeguimiento alcance)
    {
        var donde = "empresa_id = @e AND sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", alcance.EmpresaId), ("@s", alcance.SucursalId) };
        if (alcance.SoloResponsableId is { } propio)
        {
            donde += " AND creado_por = @propio";
            p.Add(("@propio", propio));
        }

        return (donde, p);
    }

    public async Task<PaginaDeDocumentosPorSeguir> ListarAsync(AlcanceDeSeguimiento alcance, FiltroDeSeguimiento filtro, int saltar, int tomar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(filtro);
        var (donde, p) = Base(alcance);
        if (filtro.ResponsableId is { } responsable)
        {
            donde += " AND creado_por = @resp";
            p.Add(("@resp", responsable));
        }

        if (filtro.TerceroId is { } tercero)
        {
            donde += " AND cliente_id = @cli";
            p.Add(("@cli", tercero));
        }

        string orden;
        switch (filtro.Vista)
        {
            case VistaDeSeguimiento.Vencidos:
                donde += " AND estado IN ('vencida', 'abierta') AND vigente_hasta >= @desdeV AND vigente_hasta < @hoy";
                p.Add(("@desdeV", Dia(filtro.Hoy.AddDays(-filtro.DiasVencidos))));
                orden = "vigente_hasta DESC, id DESC";
                break;
            case VistaDeSeguimiento.PorVencer:
                donde += " AND estado = 'abierta' AND vigente_hasta >= @hoy AND vigente_hasta <= @limite";
                p.Add(("@limite", Dia(filtro.Hoy.AddDays(filtro.DiasPorVencer))));
                orden = "vigente_hasta, id";
                break;
            case VistaDeSeguimiento.Todos:
                // Abiertos y vencidos juntos: las vigentes y las que vencieron en los últimos días (como «vencidos»).
                donde += " AND ((estado = 'abierta' AND vigente_hasta >= @desdeV) OR (estado = 'vencida' AND vigente_hasta >= @desdeV AND vigente_hasta < @hoy))";
                p.Add(("@desdeV", Dia(filtro.Hoy.AddDays(-filtro.DiasVencidos))));
                orden = "vigente_hasta, id";
                break;
            default:
                donde += " AND estado = 'abierta' AND vigente_hasta >= @hoy";
                orden = "vigente_hasta, id";
                break;
        }

        p.Add(("@hoy", Dia(filtro.Hoy)));
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ven_cotizacion WHERE {donde}", cancelacion, [.. p]);
        if (tomar <= 0 || total == 0)
        {
            return new PaginaDeDocumentosPorSeguir(total, []);
        }

        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM ven_cotizacion WHERE {donde} ORDER BY {orden} LIMIT @n OFFSET @o", l => Leer(l, filtro.Hoy), cancelacion, [.. p, ("@n", tomar), ("@o", Math.Max(0, saltar))]);
        return new PaginaDeDocumentosPorSeguir(total, filas);
    }

    public async Task<IReadOnlyDictionary<Guid, DocumentoPorSeguir>> ObtenerAsync(AlcanceDeSeguimiento alcance, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, DocumentoPorSeguir>();
        }

        var (donde, p) = Base(alcance);
        var lista = string.Join(", ", ids.Select((_, i) => "@id" + i));
        p.AddRange(ids.Select((id, i) => ("@id" + i, (object?)id)));
        var filas = await sql.ListarAsync($"SELECT {Columnas} FROM ven_cotizacion WHERE {donde} AND id IN ({lista})", l => Leer(l), cancelacion, [.. p]);
        return filas.ToDictionary(f => f.Id);
    }

    public async Task<CierresDeDocumentos> CierresAsync(AlcanceDeSeguimiento alcance, PeriodoDeCierres periodo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        var (donde, p) = Base(alcance);
        p.AddRange([("@inicio", periodo.Inicio.UtcDateTime), ("@fin", periodo.FinExcluido.UtcDateTime), ("@vDesde", Dia(periodo.Desde.AddDays(-1))), ("@vHasta", Dia(periodo.Hasta.AddDays(-1))), ("@hoy", Dia(periodo.Hoy))]);
        var parametros = p.ToArray();

        // Convertida: el día local de actualizado_en. Los límites del periodo ya son los instantes de la zona de la sucursal.
        var convertidas = (int)await sql.ContarAsync(
            $"SELECT COUNT(*) FROM ven_cotizacion WHERE {donde} AND estado = 'convertida' AND actualizado_en >= @inicio AND actualizado_en < @fin", cancelacion, parametros);

        // Vencida (o abierta con vigencia pasada): se cierra el día siguiente a vigente_hasta, o sea vigente_hasta entre Desde-1 y Hasta-1.
        var vencidas = (int)await sql.ContarAsync(
            $"SELECT COUNT(*) FROM ven_cotizacion WHERE {donde} AND (estado = 'vencida' OR (estado = 'abierta' AND vigente_hasta < @hoy)) AND vigente_hasta >= @vDesde AND vigente_hasta <= @vHasta",
            cancelacion, parametros);

        // Perdida: el menor entre el día local de actualizado_en y el día siguiente a vigente_hasta. Ese mínimo cae en el periodo si ninguno es anterior a Desde
        // y alguno no pasa de Hasta; con los instantes de la zona de la sucursal, sin aplicar funciones a la columna.
        var perdidas = (int)await sql.ContarAsync(
            $"SELECT COUNT(*) FROM ven_cotizacion WHERE {donde} AND estado = 'perdida' AND actualizado_en >= @inicio AND vigente_hasta >= @vDesde AND (actualizado_en < @fin OR vigente_hasta <= @vHasta)",
            cancelacion, parametros);
        return new CierresDeDocumentos(convertidas, vencidas, perdidas);
    }
}

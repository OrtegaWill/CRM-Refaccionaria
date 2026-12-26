using System.Data.Common;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Una fila de <c>rep_exportacion</c> (SPEC-REP-001 §6.1 punto 4).</summary>
public sealed record Exportacion(
    Guid Id, Guid EmpresaId, Guid SucursalId, string Reporte, string Filtros, string Formato, string Alcance, string Estado, Guid? ArchivoId, Guid SolicitoId, DateTimeOffset SolicitadoEn,
    DateTimeOffset? IniciadoEn, DateTimeOffset? TerminadoEn, DateTimeOffset? VenceEn, bool ConCosto, Guid? SoloUsuarioId, string Permisos, int HorasDeVida, int Intentos, int? Filas, string? Nombre, string? ErrorCodigo, int Version, string? Sucursales = null)
{
    public const string Pendiente = "pendiente";
    public const string Procesando = "procesando";
    public const string Lista = "lista";
    public const string Fallida = "fallida";
    public const string Caducada = "caducada";
    public const int EnCursoMaximas = 3;
    public const int IntentosMaximos = 3;
    public const int ListasMaximas = 20;

    public Dictionary<string, string> Parametros => JsonSerializer.Deserialize<Dictionary<string, string>>(Filtros) ?? [];
}

/// <summary>
/// Filtros ya validados de la lista del administrador (IT-892): el periodo en instantes (<see cref="HastaExcluido"/> excluido), quién la pidió, la sucursal, el estado como lo ve la pantalla
/// y la clave del reporte. Ninguno trae la empresa ni las sucursales permitidas: esas salen de la sesión (BR-CORE-001, BR-CORE-002).
/// </summary>
public sealed record FiltrosDeExportaciones(DateTimeOffset? Desde, DateTimeOffset? HastaExcluido, Guid? SolicitoId, Guid? SucursalId, string? Estado, string? Reporte);

/// <summary>Acceso a <c>rep_exportacion</c>: todo con <c>empresa_id</c>, y lo del solicitante con <c>solicito_id</c>.</summary>
public sealed class RepositorioDeExportaciones(ComandosSql sql)
{
    private const string Columnas =
        "id, empresa_id, sucursal_id, reporte, CAST(filtros AS CHAR), formato, alcance, estado, archivo_id, solicito_id, solicitado_en, iniciado_en, terminado_en, vence_en, con_costo, solo_usuario_id, CAST(permisos AS CHAR), horas_de_vida, intentos, filas, nombre_archivo, error_codigo, version, CAST(sucursales_generadas AS CHAR)";

    public Task<Exportacion?> PorIdAsync(Guid empresaId, Guid id, bool paraActualizar, CancellationToken cancelacion) =>
        sql.PrimeroAsync($"SELECT {Columnas} FROM rep_exportacion WHERE id = @i AND empresa_id = @e{(paraActualizar ? " FOR UPDATE" : string.Empty)}", Leer, cancelacion, ("@i", id), ("@e", empresaId));

    public Task<Exportacion?> PorIdDelSolicitanteAsync(Guid empresaId, Guid solicitanteId, Guid id, CancellationToken cancelacion) =>
        sql.PrimeroAsync($"SELECT {Columnas} FROM rep_exportacion WHERE id = @i AND empresa_id = @e AND solicito_id = @u", Leer, cancelacion, ("@i", id), ("@e", empresaId), ("@u", solicitanteId));

    public Task<Exportacion?> EnCursoAsync(Guid empresaId, Guid solicitanteId, byte[] huella, CancellationToken cancelacion) =>
        sql.PrimeroAsync($"SELECT {Columnas} FROM rep_exportacion WHERE empresa_id = @e AND solicito_id = @u AND huella_en_curso = @h", Leer, cancelacion, ("@e", empresaId), ("@u", solicitanteId), ("@h", huella));

    public Task<IReadOnlyList<Exportacion>> DelSolicitanteAsync(Guid empresaId, Guid solicitanteId, int saltar, int tomar, CancellationToken cancelacion) =>
        sql.ListarAsync($"SELECT {Columnas} FROM rep_exportacion WHERE empresa_id = @e AND solicito_id = @u ORDER BY solicitado_en DESC, id DESC LIMIT @t OFFSET @s", Leer, cancelacion, ("@e", empresaId), ("@u", solicitanteId), ("@t", tomar), ("@s", saltar));

    public Task<long> ContarDelSolicitanteAsync(Guid empresaId, Guid solicitanteId, CancellationToken cancelacion) =>
        sql.ContarAsync("SELECT COUNT(*) FROM rep_exportacion WHERE empresa_id = @e AND solicito_id = @u", cancelacion, ("@e", empresaId), ("@u", solicitanteId));

    /// <summary>
    /// Las exportaciones de la empresa en las sucursales permitidas (IT-892, lista del administrador), de la más reciente a la más antigua. Siempre con <c>empresa_id</c> y
    /// <c>sucursal_id IN</c> la lista que da la sesión; cada valor va como parámetro, nunca concatenado.
    /// </summary>
    public Task<IReadOnlyList<Exportacion>> DeLaEmpresaAsync(
        Guid empresaId, IReadOnlyCollection<Guid> sucursalIds, FiltrosDeExportaciones filtros, DateTimeOffset ahora, int saltar, int tomar, CancellationToken cancelacion)
    {
        var (condicion, parametros) = CondicionDeLaEmpresa(empresaId, sucursalIds, filtros, ahora);
        parametros.Add(("@t", tomar));
        parametros.Add(("@o", saltar));
        return sql.ListarAsync($"SELECT {Columnas} FROM rep_exportacion WHERE {condicion} ORDER BY solicitado_en DESC, id DESC LIMIT @t OFFSET @o", Leer, cancelacion, parametros.ToArray());
    }

    public Task<long> ContarDeLaEmpresaAsync(Guid empresaId, IReadOnlyCollection<Guid> sucursalIds, FiltrosDeExportaciones filtros, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var (condicion, parametros) = CondicionDeLaEmpresa(empresaId, sucursalIds, filtros, ahora);
        return sql.ContarAsync($"SELECT COUNT(*) FROM rep_exportacion WHERE {condicion}", cancelacion, parametros.ToArray());
    }

    /// <summary>
    /// La condición de la lista del administrador. «lista» y «caducada» siguen la misma regla que la pantalla: una lista vencida ya se muestra como caducada aunque el procesador todavía no la
    /// haya pasado.
    /// </summary>
    private static (string Condicion, List<(string Nombre, object? Valor)> Parametros) CondicionDeLaEmpresa(
        Guid empresaId, IReadOnlyCollection<Guid> sucursalIds, FiltrosDeExportaciones filtros, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(sucursalIds);
        ArgumentNullException.ThrowIfNull(filtros);
        if (sucursalIds.Count == 0)
        {
            throw new ArgumentException("Sin sucursales permitidas no hay lista.", nameof(sucursalIds));
        }

        var parametros = new List<(string Nombre, object? Valor)> { ("@e", empresaId) };
        var marcas = new List<string>();
        foreach (var sucursal in sucursalIds)
        {
            var marca = "@s" + marcas.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            marcas.Add(marca);
            parametros.Add((marca, sucursal));
        }

        var condicion = "empresa_id = @e AND sucursal_id IN (" + string.Join(", ", marcas) + ")";
        if (filtros.Desde is { } desde)
        {
            condicion += " AND solicitado_en >= @d";
            parametros.Add(("@d", desde));
        }

        if (filtros.HastaExcluido is { } hasta)
        {
            condicion += " AND solicitado_en < @h";
            parametros.Add(("@h", hasta));
        }

        if (filtros.SolicitoId is { } solicito)
        {
            condicion += " AND solicito_id = @u";
            parametros.Add(("@u", solicito));
        }

        if (filtros.SucursalId is { } sucursalFiltro)
        {
            condicion += " AND sucursal_id = @f";
            parametros.Add(("@f", sucursalFiltro));
        }

        if (filtros.Reporte is { } reporte)
        {
            condicion += " AND reporte = @r";
            parametros.Add(("@r", reporte));
        }

        switch (filtros.Estado)
        {
            case null:
                break;
            case Exportacion.Lista:
                condicion += " AND estado = 'lista' AND (vence_en IS NULL OR vence_en > @a)";
                parametros.Add(("@a", ahora));
                break;
            case Exportacion.Caducada:
                condicion += " AND (estado = 'caducada' OR (estado = 'lista' AND vence_en <= @a))";
                parametros.Add(("@a", ahora));
                break;
            default:
                condicion += " AND estado = @x";
                parametros.Add(("@x", filtros.Estado));
                break;
        }

        return (condicion, parametros);
    }

    public Task<long> ContarEnCursoAsync(Guid empresaId, Guid solicitanteId, CancellationToken cancelacion) =>
        sql.ContarAsync("SELECT COUNT(*) FROM rep_exportacion WHERE empresa_id = @e AND solicito_id = @u AND estado IN ('pendiente', 'procesando')", cancelacion, ("@e", empresaId), ("@u", solicitanteId));

    /// <summary>La más antigua que alguien puede tomar: pendiente, o «procesando» desde antes de <paramref name="limite"/> (el proceso que la llevaba se detuvo).</summary>
    public Task<Exportacion?> SiguientePendienteAsync(DateTimeOffset limite, CancellationToken cancelacion) =>
        sql.PrimeroAsync(
            $"SELECT {Columnas} FROM rep_exportacion WHERE estado = 'pendiente' OR (estado = 'procesando' AND iniciado_en < @l) ORDER BY solicitado_en, id LIMIT 1", Leer, cancelacion, ("@l", limite));

    public Task<IReadOnlyList<Exportacion>> VencidasAsync(DateTimeOffset ahora, CancellationToken cancelacion) =>
        sql.ListarAsync($"SELECT {Columnas} FROM rep_exportacion WHERE estado = 'lista' AND vence_en <= @a ORDER BY vence_en, id LIMIT 100", Leer, cancelacion, ("@a", ahora));

    /// <summary>Las listas de la persona más allá de las <paramref name="conservar"/> más recientes: sobran y se caducan.</summary>
    public Task<IReadOnlyList<Exportacion>> ListasExcedentesAsync(Guid empresaId, Guid solicitanteId, int conservar, CancellationToken cancelacion) =>
        sql.ListarAsync(
            $"SELECT {Columnas} FROM rep_exportacion WHERE empresa_id = @e AND solicito_id = @u AND estado = 'lista' ORDER BY terminado_en DESC, id DESC LIMIT 1000 OFFSET @c", Leer, cancelacion,
            ("@e", empresaId), ("@u", solicitanteId), ("@c", conservar));

    /// <summary>Crea la fila de cupo de la persona si falta. Va en su propia transacción corta (no toma el bloqueo del alta), para que dos primeras peticiones no se crucen.</summary>
    public Task<int> CrearCupoAsync(Guid empresaId, Guid solicitanteId, DateTimeOffset ahora, CancellationToken cancelacion) =>
        sql.EjecutarAsync("INSERT IGNORE INTO rep_exportacion_cupo (solicito_id, empresa_id, creado_en) VALUES (@u, @e, @a)", cancelacion, ("@u", solicitanteId), ("@e", empresaId), ("@a", ahora));

    /// <summary>Serializa las altas de una misma persona: una actualización sin cambio de valor toma el bloqueo de su fila de cupo hasta que termine la transacción.</summary>
    public async Task BloquearCupoAsync(Guid solicitanteId, CancellationToken cancelacion) =>
        _ = await sql.EjecutarAsync("UPDATE rep_exportacion_cupo SET creado_en = creado_en WHERE solicito_id = @u", cancelacion, ("@u", solicitanteId));

    public static string Json(IReadOnlyDictionary<string, string> d) => JsonSerializer.Serialize(d);

    private static Exportacion Leer(DbDataReader l)
    {
        static Guid? G(DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);
        static DateTimeOffset? F(DbDataReader l, int i) => l.IsDBNull(i) ? null : new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(i), DateTimeKind.Utc));
        return new Exportacion(
            l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetString(5), l.GetString(6), l.GetString(7), G(l, 8), l.GetGuid(9), F(l, 10)!.Value,
            F(l, 11), F(l, 12), F(l, 13), l.GetBoolean(14), G(l, 15), l.GetString(16), l.GetInt32(17), l.GetInt32(18), l.IsDBNull(19) ? null : l.GetInt32(19), l.IsDBNull(20) ? null : l.GetString(20),
            l.IsDBNull(21) ? null : l.GetString(21), l.GetInt32(22), l.IsDBNull(23) ? null : l.GetString(23));
    }
}

/// <summary>Bitácora y evento de cada exportación y descarga, sin contenido (BR-CORE-003), dentro de la transacción de la operación.</summary>
public sealed class RegistroDeExportaciones(IBitacora bitacora, IEventos eventos, IReloj reloj)
{
    public Task BitacoraAsync(Guid id, string accion, string reporte, string filtros, string formato, int? filas, CancellationToken cancelacion) =>
        bitacora.RegistrarAsync(
            new EntradaDeBitacora("rep_exportacion", id, accion, null, new Dictionary<string, object?> { ["reporte"] = reporte, ["filtros"] = filtros, ["formato"] = formato, ["filas"] = filas }), cancelacion);

    /// <summary>La consulta de la lista del administrador (IT-892): solo los filtros y cuántas filas encontró, nunca las filas.</summary>
    public Task ConsultaAsync(Guid id, string filtros, long total, CancellationToken cancelacion) =>
        bitacora.RegistrarAsync(new EntradaDeBitacora("rep_exportacion", id, "consultadas", null, new Dictionary<string, object?> { ["filtros"] = filtros, ["total"] = total }), cancelacion);

    public Task EventoAsync(Guid empresaId, Guid sucursalId, string tipo, object cuerpo, CancellationToken cancelacion) =>
        eventos.PublicarAsync(new EventoNuevo(empresaId, sucursalId, tipo, 1, JsonSerializer.Serialize(cuerpo, RespuestasApi.OpcionesJson), reloj.Ahora), cancelacion);
}

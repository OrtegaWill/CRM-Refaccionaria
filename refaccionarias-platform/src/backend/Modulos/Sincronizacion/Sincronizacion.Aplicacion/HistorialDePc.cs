using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Un elemento del historial de una PC en el portal (IT-695; SPEC-SYN-003 §6). <c>Clase</c>: <c>sesion</c> (resultado <c>iniciada|cerrada|rechazada</c>),
/// <c>rechazo</c> (resultado <c>rechazada</c>, motivo <c>suspendida|revocada</c>, <c>Ocurrio</c> = primera, <c>Hasta</c> = última) u <c>orden</c>
/// (resultado = estado visible, <c>UsuarioId</c> = quien la pidió, <c>Motivo</c> = detalle).
/// </summary>
public sealed record ElementoDeHistorialDePc(
    Guid Id, DateTimeOffset Ocurrio, string Clase, string Resultado, string? Motivo, Guid? UsuarioId, string? TipoDeOrden, int? Cuantas, DateTimeOffset? Hasta);

/// <summary>Una página del historial; <c>Siguiente</c> es el cursor opaco de la página que sigue, o nulo si no hay más.</summary>
public sealed record PaginaDeHistorialDePc(IReadOnlyList<ElementoDeHistorialDePc> Elementos, string? Siguiente);

/// <summary>
/// Historial de una PC en el central (IT-695): mezcla, del más reciente al más antiguo y con orden total (<c>ocurrio</c> desc, <c>id</c> desc), los accesos
/// (por el contrato <see cref="IAccesosDeSucursal"/> de CORE: SYN no lee sus tablas), los rechazos (<c>syn_pc_rechazo_recibido</c>) y las órdenes de esa PC
/// (<c>syn_orden</c>). El <c>id</c> se compara como lo hace MySQL con <c>BINARY(16)</c>: byte a byte en el orden de la base. Cursor opaco = base64url de
/// la fecha (milisegundos Unix) y el id del último elemento. Siempre con la empresa y la sucursal en el filtro (BR-CORE-001).
/// </summary>
public sealed class ConsultarHistorialDePc(IConexionOperacion operacion, IAccesosDeSucursal accesos, IReloj reloj)
{
    public const int TamanoPorOmision = 50;
    public const int TamanoMaximo = 200;

    public const string Sesion = "sesion";
    public const string Rechazo = "rechazo";
    public const string Orden = "orden";

    private const string EstadoVisible =
        "CASE WHEN o.estado = 'pendiente' AND o.vence_en <= @ahora AND o.tipo <> 'reanudarVenta' AND NOT (o.tipo = 'suspenderVenta' AND EXISTS (SELECT 1 FROM syn_emergencia m "
        + "WHERE m.orden_id = o.id AND m.estado IN ('emergencia', 'conciliando'))) THEN 'vencida' ELSE o.estado END";

    private const string RechazoAntesDelCursor = "(@cursor = 0 OR primera < @fecha OR (primera = @fecha AND id < @id))";
    private const string OrdenAntesDelCursor = "(@cursor = 0 OR o.creado_en < @fecha OR (o.creado_en = @fecha AND o.id < @id))";

    /// <summary>Valida <paramref name="antesDe"/> y <paramref name="tamano"/> (texto de la consulta) y devuelve la página; inválidos: 422 <c>syn.datos_invalidos</c>.</summary>
    public async Task<Resultado<PaginaDeHistorialDePc>> EjecutarAsync(
        Guid empresaId, Guid sucursalId, Guid pcId, string? antesDe, string? tamano, CancellationToken cancelacion)
    {
        var errores = new List<DetalleError>();
        var limite = TamanoPorOmision;
        if (tamano is not null
            && (!int.TryParse(tamano, NumberStyles.None, CultureInfo.InvariantCulture, out limite) || limite < 1 || limite > TamanoMaximo))
        {
            errores.Add(new DetalleError("tamano", $"Debe ser un entero de 1 a {TamanoMaximo}."));
        }

        CursorDeAccesos? cursor = null;
        if (antesDe is not null)
        {
            cursor = CursorDeHistorialDePc.Leer(antesDe);
            if (cursor is null)
            {
                errores.Add(new DetalleError("antesDe", "No es un cursor válido."));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeHistorialDePc>(ErroresSincronizacion.DatosInvalidos(errores));
        }

        var deAccesos = await accesos.ListarDePcAsync(empresaId, sucursalId, pcId, cursor, limite, cancelacion);
        var sql = new ComandosSql(operacion);
        var parametros = new List<(string, object?)>
        {
            ("@e", empresaId), ("@s", sucursalId), ("@cursor", cursor is null ? 0 : 1), ("@fecha", cursor is null ? DateTime.UnixEpoch : cursor.Ocurrio.UtcDateTime),
            ("@id", cursor?.Id ?? Guid.Empty), ("@limite", limite + 1),
        };
        var rechazos = await sql.ListarAsync(
            "SELECT id, motivo, primera, ultima, cuantas FROM syn_pc_rechazo_recibido WHERE empresa_id = @e AND sucursal_id = @s AND dispositivo_id = @d AND "
            + RechazoAntesDelCursor + " ORDER BY primera DESC, id DESC LIMIT @limite",
            l => new ElementoDeHistorialDePc(
                l.GetGuid(0), ComandosSql.Fecha(l, 2), Rechazo, EventoDeSesionRegistrada.Rechazada, l.GetString(1), null, null, l.GetInt32(4), ComandosSql.Fecha(l, 3)),
            cancelacion, [.. parametros, ("@d", pcId)]);
        var ordenes = await sql.ListarAsync(
            "SELECT o.id, o.creado_en, " + EstadoVisible + ", o.detalle, o.solicitada_por, o.tipo FROM syn_orden o "
            + "WHERE o.empresa_id = @e AND o.sucursal_id = @s AND LOWER(JSON_UNQUOTE(JSON_EXTRACT(o.cuerpo, '$.dispositivoId'))) = @pc AND "
            + OrdenAntesDelCursor + " ORDER BY o.creado_en DESC, o.id DESC LIMIT @limite",
            l => new ElementoDeHistorialDePc(
                l.GetGuid(0), ComandosSql.Fecha(l, 1), Orden, l.GetString(2), ComandosSql.TextoONulo(l, 3), l.GetGuid(4), l.GetString(5), null, null),
            cancelacion, [.. parametros, ("@pc", pcId.ToString("D", CultureInfo.InvariantCulture)), ("@ahora", reloj.Ahora)]);

        var todos = deAccesos
            .Select(a => new ElementoDeHistorialDePc(a.Id, a.Ocurrio, Sesion, a.Resultado, a.Motivo, a.UsuarioId, null, null, null))
            .Concat(rechazos)
            .Concat(ordenes)
            .Order(OrdenDelHistorial.Instancia)
            .ToList();
        var pagina = todos.Take(limite).ToList();

        // Hay más si alguna fuente trajo más de lo que cabe; los accesos llegan a lo más «limite», así que una página llena de ellos también sigue.
        var hayMas = todos.Count > limite || deAccesos.Count >= limite;
        var siguiente = hayMas && pagina.Count > 0 ? CursorDeHistorialDePc.Escribir(pagina[^1].Ocurrio, pagina[^1].Id) : null;
        return Resultado.Correcto(new PaginaDeHistorialDePc(pagina, siguiente));
    }

    /// <summary>(<c>ocurrio</c> desc, <c>id</c> desc), con el id comparado byte a byte como <c>BINARY(16)</c> (orden RFC 4122 de <c>GuidFormat=Binary16</c>).</summary>
    private sealed class OrdenDelHistorial : IComparer<ElementoDeHistorialDePc>
    {
        public static readonly OrdenDelHistorial Instancia = new();

        public int Compare(ElementoDeHistorialDePc? x, ElementoDeHistorialDePc? y)
        {
            ArgumentNullException.ThrowIfNull(x);
            ArgumentNullException.ThrowIfNull(y);
            var porFecha = y.Ocurrio.CompareTo(x.Ocurrio);
            return porFecha != 0 ? porFecha : CursorDeHistorialDePc.CompararIds(y.Id, x.Id);
        }
    }
}

/// <summary>Cursor opaco del historial de una PC: base64url de «milisegundos Unix:id». Un texto que no se lee así no es un cursor.</summary>
public static class CursorDeHistorialDePc
{
    public static string Escribir(DateTimeOffset ocurrio, Guid id) =>
        Base64Url.EncodeToString(Encoding.ASCII.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{ocurrio.ToUnixTimeMilliseconds()}:{id:N}")));

    public static CursorDeAccesos? Leer(string texto)
    {
        if (string.IsNullOrEmpty(texto) || texto.Length > 100)
        {
            return null;
        }

        try
        {
            var partes = Encoding.ASCII.GetString(Base64Url.DecodeFromChars(texto)).Split(':');
            return partes.Length == 2
                && long.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ms)
                && ms <= DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
                && Guid.TryParseExact(partes[1], "N", out var id)
                ? new CursorDeAccesos(DateTimeOffset.FromUnixTimeMilliseconds(ms), id)
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Compara dos ids como MySQL compara su <c>BINARY(16)</c>.</summary>
    public static int CompararIds(Guid a, Guid b)
    {
        Span<byte> x = stackalloc byte[16];
        Span<byte> y = stackalloc byte[16];
        _ = a.TryWriteBytes(x, bigEndian: true, out _);
        _ = b.TryWriteBytes(y, bigEndian: true, out _);
        return x.SequenceCompareTo(y);
    }
}

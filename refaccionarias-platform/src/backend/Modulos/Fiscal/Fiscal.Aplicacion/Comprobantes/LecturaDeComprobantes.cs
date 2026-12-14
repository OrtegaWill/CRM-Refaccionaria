using System.Data.Common;
using System.Security.Cryptography;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>Un documento de venta que el comprobante ampara, sustituye o corrige. <see cref="Folio"/> es la copia del folio de venta tomada al solicitar.</summary>
public sealed record DocumentoDeComprobanteDto(Guid DocumentoId, string Folio, string Papel, decimal Total, bool Activo);

public sealed record EmisorDeComprobanteDto(string Rfc, string Nombre, string RegimenFiscal, string LugarExpedicion);

public sealed record ReceptorDeComprobanteDto(Guid? TerceroId, string Rfc, string Nombre, string RegimenFiscal, string CodigoPostal);

public sealed record RelacionadoDeComprobanteDto(Guid Id, string Uuid, string TipoRelacion);

public sealed record RechazoDeComprobanteDto(string Codigo, string? Mensaje, string QueHacer);

/// <summary>La última cancelación pedida (punto 6). <see cref="Rechazo"/>: por qué no procedió, si volvió a <c>timbrado</c>; <see cref="SustitutoUuid"/>, con motivo 01.</summary>
public sealed record CancelacionDeComprobanteDto(string? Motivo, string Estado, DateTimeOffset SolicitadaEn, DateTimeOffset? CanceladoEn, string? Rechazo = null, string? SustitutoUuid = null);

/// <summary>El intento anterior o el siguiente de una nota de crédito (enmienda de DEC-195): <c>folio</c> lleva serie y número.</summary>
public sealed record IntentoRelacionadoDto(Guid Id, string Folio, string Estado);

/// <summary>
/// El comprobante como lo devuelve la API (SPEC-FIS-001 §6.1 punto 6). Nunca lleva XML, certificado ni llave. <see cref="Acciones"/> depende de los permisos de la sesión y del estado
/// (<see cref="AccionesDelComprobante"/>).
/// </summary>
public sealed record ComprobanteDto(
    Guid Id,
    string Tipo,
    string Estado,
    bool RequiereAtencion,
    string? AtencionMotivo,
    string Ambiente,
    string Serie,
    string Folio,
    DateTime Fecha,
    string? Uuid,
    DateTimeOffset? TimbradoEn,
    EmisorDeComprobanteDto Emisor,
    ReceptorDeComprobanteDto Receptor,
    string UsoCfdi,
    string? FormaPago,
    string? MetodoPago,
    string Moneda,
    decimal Subtotal,
    decimal Descuento,
    decimal Impuestos,
    decimal Total,
    IReadOnlyList<DocumentoDeComprobanteDto> Documentos,
    IReadOnlyList<RelacionadoDeComprobanteDto> Relacionados,
    RechazoDeComprobanteDto? Rechazo,
    CancelacionDeComprobanteDto? Cancelacion,
    IReadOnlyList<string> Acciones,
    int Version,
    DateTimeOffset CreadoEn)
{
    /// <summary>El egreso fallido que este reintenta.</summary>
    public IntentoRelacionadoDto? ReintentoDe { get; init; }

    /// <summary>El egreso que reintentó a este.</summary>
    public IntentoRelacionadoDto? ReintentadoPor { get; init; }
}

/// <summary>Filtros de <c>GET /comprobantes</c> (punto 6).</summary>
public sealed record FiltroDeComprobantes(
    string? Q, string? Tipo, string? Estado, bool? RequiereAtencion, DateTimeOffset? Desde, DateTimeOffset? Hasta, Guid? DocumentoId, Guid? TerceroId)
{
    /// <summary>Días de la zona de la sucursal, completos y ambos incluidos.</summary>
    public DateOnly? DesdeDia { get; init; }

    public DateOnly? HastaDia { get; init; }

    /// <summary>Solo los egresos con la acción <c>reintentar</c> disponible para la sesión: las notas por rehacer.</summary>
    public bool? Reintentable { get; init; }

    public static IReadOnlyList<string> Tipos { get; } = ["ingreso", "global", "egreso"];

    public static IReadOnlyList<string> Estados { get; } = ["pendiente", "porConfirmar", "timbrado", "rechazado", "descartado", "cancelacionEnProceso", "cancelado"];
}

/// <summary>Una entrada viva de la cola: qué espera, desde cuándo y por qué.</summary>
public sealed record EntradaDeColaDto(
    Guid ComprobanteId,
    string Serie,
    string Folio,
    string ReceptorNombre,
    decimal Total,
    string Operacion,
    string Estado,
    string EstadoComprobante,
    bool RequiereAtencion,
    string? AtencionMotivo,
    int Intentos,
    string? UltimaFalla,
    DateTimeOffset ProximoEn,
    DateTimeOffset? EnviadoEn,
    DateTimeOffset CreadoEn);

public sealed record PaginaDeColaDto(IReadOnlyList<EntradaDeColaDto> Datos, int Pagina, int Tamano, int Total, bool Detenida, string? Motivo);

/// <summary>El XML timbrado, byte por byte como lo devolvió el proveedor, y su folio fiscal.</summary>
public sealed record XmlTimbrado(string Uuid, byte[] Contenido);

/// <summary>Estado fiscal de un documento de venta (punto 7): <c>{ documentoId, amparado, comprobanteId, tipo, estado, uuid? }</c>.</summary>
public sealed record EstadoFiscalDeDocumentoDto(Guid DocumentoId, bool Amparado, Guid? ComprobanteId, string? Tipo, string? Estado, string? Uuid);

/// <summary>Lee comprobantes de la sucursal. Siempre filtra por empresa y sucursal (BR-CORE-001): lo ajeno no existe.</summary>
public sealed class LecturaDeComprobantes(ComandosSql sql, IPermisos permisos)
{
    private const string QueHacerConUnRechazo = "La venta quedó libre: corrija el dato que señala el mensaje y vuelva a facturarla.";

    private const string QueHacerConUnaNotaRechazada = "La devolución sigue sin nota de crédito: corrija el dato que señala el mensaje y vuelva a emitirla.";

    private const string Columnas =
        "id, tipo, estado, requiere_atencion, atencion_motivo, ambiente, serie, folio, fecha, uuid, timbrado_en, emisor_rfc, emisor_nombre, emisor_regimen, lugar_expedicion, " +
        "receptor_tercero_id, receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, forma_pago, metodo_pago, moneda, subtotal, descuento, impuestos, total, " +
        "rechazo_codigo, rechazo_mensaje, cancelacion_motivo, cancelacion_solicitada_en, cancelado_en, version, creado_en, " +
        "cancelacion_rechazo, CONVERT(cancelacion_sustituto_uuid USING utf8mb4)";

    public async Task<ComprobanteDto?> ObtenerAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM fis_comprobante WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", Leer, cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId));
        return filas.Count == 0 ? null : (await CompletarAsync(empresaId, sucursalId, filas, cancelacion))[0];
    }

    /// <summary>Del más reciente al más antiguo (<c>-creadoEn</c>), con el identificador de desempate.</summary>
    public async Task<PaginaDeDatos<ComprobanteDto>> ListarAsync(Guid empresaId, Guid sucursalId, FiltroDeComprobantes filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var condicion = "c.empresa_id = @e AND c.sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", empresaId), ("@s", sucursalId) };
        void Y(string sqlDeCondicion, string nombre, object? valor)
        {
            condicion += " AND " + sqlDeCondicion;
            p.Add((nombre, valor));
        }

        const string Documento = "EXISTS (SELECT 1 FROM fis_comprobante_documento d WHERE d.comprobante_id = c.id AND d.empresa_id = c.empresa_id AND d.sucursal_id = c.sucursal_id AND ";
        if (!string.IsNullOrWhiteSpace(filtro.Q))
        {
            var texto = "%" + filtro.Q.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            condicion +=
                " AND (c.folio LIKE @q OR CONCAT(c.serie, c.folio) LIKE @q OR c.receptor_nombre LIKE @q OR c.receptor_rfc LIKE @qmay OR LOWER(c.uuid) LIKE @qmin OR " + Documento + "d.documento_folio LIKE @q))";
            p.Add(("@q", texto));
            p.Add(("@qmay", texto.ToUpperInvariant()));
            p.Add(("@qmin", texto.ToLowerInvariant()));
        }

        if (filtro.Tipo is { } tipo)
        {
            Y("c.tipo = @tipo", "@tipo", tipo);
        }

        if (filtro.Estado is { } estado)
        {
            Y("c.estado = @estado", "@estado", estado);
        }

        if (filtro.RequiereAtencion is { } atencion)
        {
            Y("c.requiere_atencion = @atencion", "@atencion", atencion);
        }

        if (filtro.Desde is { } desde)
        {
            Y("c.creado_en >= @desde", "@desde", desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            Y("c.creado_en <= @hasta", "@hasta", hasta);
        }

        if (filtro.DesdeDia is not null || filtro.HastaDia is not null)
        {
            var zona = await ZonaDeLaSucursalAsync(empresaId, sucursalId, cancelacion);
            if (filtro.DesdeDia is { } primero)
            {
                Y("c.creado_en >= @desdeDia", "@desdeDia", InicioDelDia(primero, zona));
            }

            if (filtro.HastaDia is { } ultimo)
            {
                Y("c.creado_en < @hastaDia", "@hastaDia", InicioDelDia(ultimo.AddDays(1), zona));
            }
        }

        if (filtro.DocumentoId is { } documento)
        {
            Y(Documento + "d.documento_venta_id = @doc)", "@doc", documento);
        }

        if (filtro.TerceroId is { } tercero)
        {
            Y("c.receptor_tercero_id = @ter", "@ter", tercero);
        }

        if (filtro.Reintentable == true)
        {
            condicion += (await permisos.DeLaSesionAsync(cancelacion)).Tiene(PermisosDeFiscal.FacturaEmitir) ? " AND " + ReintentarNotaDeCredito.CondicionReintentable : " AND FALSE";
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM fis_comprobante c WHERE {condicion}", cancelacion, [.. p]);
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM fis_comprobante c WHERE {condicion} ORDER BY c.creado_en DESC, c.id DESC LIMIT @tomar OFFSET @saltar",
            Leer, cancelacion, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return new PaginaDeDatos<ComprobanteDto>(await CompletarAsync(empresaId, sucursalId, filas, cancelacion), pagina.Pagina, pagina.Tamano, total);
    }

    /// <summary>La zona de <c>fis_sucursal</c>; sin ella (no hay comprobantes posibles) se toma UTC.</summary>
    private async Task<TimeZoneInfo> ZonaDeLaSucursalAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var nombre = Utiles.Primero(await sql.ListarAsync(
            "SELECT zona_horaria FROM fis_sucursal WHERE empresa_id = @e AND sucursal_id = @s", l => l.GetString(0), cancelacion, ("@e", empresaId), ("@s", sucursalId)));
        return nombre is not null && ZonasHorarias.Buscar(nombre) is { } zona ? zona : TimeZoneInfo.Utc;
    }

    private static DateTimeOffset InicioDelDia(DateOnly dia, TimeZoneInfo zona)
    {
        var local = dia.ToDateTime(TimeOnly.MinValue);
        // Donde el cambio de horario salta la medianoche, el día empieza una hora después.
        if (zona.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zona));
    }

    /// <summary>Lo que no ha terminado en la cola de la sucursal, en orden de envío, y si la cola de la empresa está detenida.</summary>
    public async Task<PaginaDeColaDto> ColaAsync(Guid empresaId, Guid sucursalId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        const string Viva = "q.empresa_id = @e AND q.sucursal_id = @s AND q.estado <> 'terminada'";
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM fis_cola q WHERE {Viva}", cancelacion, ("@e", empresaId), ("@s", sucursalId));
        var datos = await sql.ListarAsync(
            "SELECT c.id, c.serie, c.folio, c.receptor_nombre, c.total, q.operacion, q.estado, c.estado, c.requiere_atencion, c.atencion_motivo, q.intentos, q.ultima_falla, q.proximo_en, q.enviado_en, q.creado_en " +
            "FROM fis_cola q JOIN fis_comprobante c ON c.id = q.comprobante_id AND c.empresa_id = q.empresa_id AND c.sucursal_id = q.sucursal_id " +
            $"WHERE {Viva} ORDER BY q.secuencia LIMIT @tomar OFFSET @saltar",
            l => new EntradaDeColaDto(
                l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetDecimal(4), l.GetString(5), l.GetString(6), l.GetString(7), l.GetBoolean(8), Utiles.TextoONulo(l, 9), l.GetInt32(10),
                Utiles.TextoONulo(l, 11), Utiles.Fecha(l, 12), Utiles.FechaONula(l, 13), Utiles.Fecha(l, 14)),
            cancelacion, ("@e", empresaId), ("@s", sucursalId), ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar));
        var detenida = await sql.ListarAsync(
            "SELECT cola_detenida, cola_motivo FROM fis_emisor WHERE empresa_id = @e", l => Tuple.Create(l.GetBoolean(0), Utiles.TextoONulo(l, 1)), cancelacion, ("@e", empresaId));
        var estaDetenida = detenida.Count > 0 && detenida[0].Item1;
        return new PaginaDeColaDto(datos, pagina.Pagina, pagina.Tamano, total, estaDetenida, estaDetenida ? detenida[0].Item2 : null);
    }

    /// <summary>
    /// El XML timbrado guardado. Sin timbre no hay descarga (<c>fis.comprobante.sin_timbrar</c>). Si los bytes no corresponden a su SHA-256, no se entregan: es un error interno.
    /// </summary>
    public async Task<Resultado<XmlTimbrado>> XmlAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT c.uuid, x.contenido, x.sha256 FROM fis_comprobante c " +
            "LEFT JOIN fis_comprobante_xml x ON x.comprobante_id = c.id AND x.empresa_id = c.empresa_id AND x.sucursal_id = c.sucursal_id AND x.tipo = 'timbrado' " +
            "WHERE c.id = @i AND c.empresa_id = @e AND c.sucursal_id = @s",
            l => Tuple.Create(Utiles.TextoONulo(l, 0), l.IsDBNull(1) ? null : (byte[])l.GetValue(1), l.IsDBNull(2) ? null : Utiles.Bytes(l, 2)),
            cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId));
        if (filas.Count == 0)
        {
            return Resultado.Fallo<XmlTimbrado>(ErroresFiscales.NoExiste("Comprobante"));
        }

        var (uuid, contenido, sha) = filas[0];
        if (uuid is null || contenido is null || sha is null)
        {
            return Resultado.Fallo<XmlTimbrado>(ErroresFiscales.SinTimbrar());
        }

        return SHA256.HashData(contenido).AsSpan().SequenceEqual(sha)
            ? Resultado.Correcto(new XmlTimbrado(uuid, contenido))
            : throw new InvalidOperationException($"El XML timbrado del comprobante {id} no corresponde a su SHA-256 (SPEC-FIS-001 §6.1 punto 16).");
    }

    /// <summary>
    /// <c>GET /documentos/{documentoId}</c> (punto 7, «Ofrece»): si el documento de venta está amparado y por cuál comprobante. Sin fila viva responde <c>amparado: false</c>: FIS no lee las
    /// tablas de Ventas para saber si el documento existe.
    /// </summary>
    public async Task<EstadoFiscalDeDocumentoDto> EstadoDeDocumentoAsync(Guid empresaId, Guid sucursalId, Guid documentoId, CancellationToken cancelacion)
    {
        var fila = Utiles.Primero(await sql.ListarAsync(
            "SELECT c.id, c.tipo, c.estado, c.uuid FROM fis_comprobante_documento d " +
            "JOIN fis_comprobante c ON c.id = d.comprobante_id AND c.empresa_id = d.empresa_id AND c.sucursal_id = d.sucursal_id " +
            "WHERE d.ampara_activo = @d AND d.empresa_id = @e AND d.sucursal_id = @s",
            l => new EstadoFiscalDeDocumentoDto(documentoId, true, l.GetGuid(0), l.GetString(1), l.GetString(2), Utiles.TextoONulo(l, 3)),
            cancelacion, ("@d", documentoId), ("@e", empresaId), ("@s", sucursalId)));
        return fila ?? new EstadoFiscalDeDocumentoDto(documentoId, false, null, null, null, null);
    }

    /// <summary>El comprobante vivo que ampara el documento (fila <c>activo = 1</c> con papel <c>ampara</c>), o nulo.</summary>
    public async Task<Guid?> QuienAmparaAsync(Guid empresaId, Guid sucursalId, Guid documentoId, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            "SELECT comprobante_id FROM fis_comprobante_documento WHERE ampara_activo = @d AND empresa_id = @e AND sucursal_id = @s",
            l => Tuple.Create(l.GetGuid(0)), cancelacion, ("@d", documentoId), ("@e", empresaId), ("@s", sucursalId))) is [var t, ..] ? t.Item1 : null;

    private async Task<IReadOnlyList<ComprobanteDto>> CompletarAsync(Guid empresaId, Guid sucursalId, IReadOnlyList<ComprobanteDto> filas, CancellationToken cancelacion)
    {
        if (filas.Count == 0)
        {
            return filas;
        }

        var nombres = string.Join(", ", filas.Select((_, n) => "@c" + n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        (string, object?)[] p =
            [("@e", empresaId), ("@s", sucursalId), .. filas.Select((f, n) => ("@c" + n.ToString(System.Globalization.CultureInfo.InvariantCulture), (object?)f.Id))];
        var donde = $"WHERE comprobante_id IN ({nombres}) AND empresa_id = @e AND sucursal_id = @s";
        var documentos = (await sql.ListarAsync(
                $"SELECT comprobante_id, documento_venta_id, documento_folio, papel, total, activo FROM fis_comprobante_documento {donde} ORDER BY documento_folio, documento_venta_id",
                l => Tuple.Create(l.GetGuid(0), new DocumentoDeComprobanteDto(l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetDecimal(4), l.GetBoolean(5))), cancelacion, p))
            .ToLookup(t => t.Item1, t => t.Item2);
        var relacionados = (await sql.ListarAsync(
                $"SELECT comprobante_id, relacionado_id, uuid_relacionado, tipo_relacion FROM fis_comprobante_relacion {donde} ORDER BY relacionado_id",
                l => Tuple.Create(l.GetGuid(0), new RelacionadoDeComprobanteDto(l.GetGuid(1), l.GetString(2), l.GetString(3))), cancelacion, p))
            .ToLookup(t => t.Item1, t => t.Item2);
        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var situaciones = (await sql.ListarAsync(
                "SELECT c.id, " +
                "(SELECT q.estado FROM fis_cola q WHERE q.comprobante_id = c.id AND q.empresa_id = c.empresa_id AND q.sucursal_id = c.sucursal_id AND q.operacion = 'timbrar' ORDER BY q.secuencia DESC LIMIT 1), " +
                "(SELECT s.estado FROM fis_comprobante s WHERE s.sustituye_a_id = c.id AND s.empresa_id = c.empresa_id AND s.sucursal_id = c.sucursal_id " +
                "AND s.estado NOT IN ('rechazado', 'descartado', 'cancelado') LIMIT 1), " +
                "EXISTS (SELECT 1 FROM fis_comprobante_relacion r JOIN fis_comprobante g ON g.id = r.comprobante_id AND g.empresa_id = r.empresa_id AND g.sucursal_id = r.sucursal_id " +
                "WHERE r.relacionado_id = c.id AND r.empresa_id = c.empresa_id AND r.sucursal_id = c.sucursal_id AND g.tipo = 'egreso' AND g.estado NOT IN ('rechazado', 'descartado', 'cancelado')), " +
                "o.estado, o.cancelacion_motivo, o.cancelacion_rechazo IS NOT NULL, " +
                ReintentarNotaDeCredito.DevolucionConEgresoVivo + " " +
                "FROM fis_comprobante c LEFT JOIN fis_comprobante o ON o.id = c.sustituye_a_id AND o.empresa_id = c.empresa_id AND o.sucursal_id = c.sucursal_id " +
                $"WHERE c.id IN ({nombres}) AND c.empresa_id = @e AND c.sucursal_id = @s",
                l => Tuple.Create(
                    l.GetGuid(0), Utiles.TextoONulo(l, 1), Utiles.TextoONulo(l, 2), Convert.ToInt64(l.GetValue(3), System.Globalization.CultureInfo.InvariantCulture) != 0,
                    Utiles.TextoONulo(l, 4) is { } original
                        && !new OriginalBloqueado(original, Utiles.TextoONulo(l, 5), Convert.ToInt64(l.GetValue(6), System.Globalization.CultureInfo.InvariantCulture) != 0).SustitutoCancelable,
                    Convert.ToInt64(l.GetValue(7), System.Globalization.CultureInfo.InvariantCulture) != 0),
                cancelacion, p))
            .ToDictionary(t => t.Item1);
        // Los intentos de una nota de crédito: el fallido que cada uno reintenta y el que lo reintentó.
        var intentos = await sql.ListarAsync(
            "SELECT n.reintento_de_id, n.id, CONCAT(n.serie, n.folio), n.estado, o.id, CONCAT(o.serie, o.folio), o.estado FROM fis_comprobante n " +
            "JOIN fis_comprobante o ON o.id = n.reintento_de_id AND o.empresa_id = n.empresa_id AND o.sucursal_id = n.sucursal_id " +
            $"WHERE n.empresa_id = @e AND n.sucursal_id = @s AND (n.id IN ({nombres}) OR n.reintento_de_id IN ({nombres}))",
            l => (Nuevo: new IntentoRelacionadoDto(l.GetGuid(1), l.GetString(2), l.GetString(3)), Anterior: new IntentoRelacionadoDto(l.GetGuid(4), l.GetString(5), l.GetString(6))),
            cancelacion, p);
        var reintentoDe = intentos.ToDictionary(x => x.Nuevo.Id, x => x.Anterior);
        var reintentadoPor = intentos.ToDictionary(x => x.Anterior.Id, x => x.Nuevo);
        return [.. filas.Select(f =>
        {
            var s = situaciones[f.Id];
            var propios = documentos[f.Id].ToList();
            var situacion = new SituacionDelComprobante(
                f.Tipo, f.Estado, s.Item2, s.Item3, s.Item4, s.Item5, propios.Count(d => d is { Papel: "ampara", Activo: true }), reintentadoPor.ContainsKey(f.Id), s.Item6);
            return f with
            {
                Documentos = propios,
                Relacionados = [.. relacionados[f.Id]],
                Acciones = AccionesDelComprobante.De(concedidos, situacion),
                ReintentoDe = reintentoDe.GetValueOrDefault(f.Id),
                ReintentadoPor = reintentadoPor.GetValueOrDefault(f.Id),
            };
        })];
    }

    private static ComprobanteDto Leer(DbDataReader l)
    {
        var estado = l.GetString(2);
        var rechazo = Utiles.TextoONulo(l, 28) is { } codigo ? new RechazoDeComprobanteDto(codigo, Utiles.TextoONulo(l, 29), l.GetString(1) == EmisionDeNotasDeCredito.Tipo ? QueHacerConUnaNotaRechazada : QueHacerConUnRechazo) : null;
        var cancelacion = Utiles.FechaONula(l, 31) is { } solicitada
            ? new CancelacionDeComprobanteDto(Utiles.TextoONulo(l, 30), estado, solicitada, Utiles.FechaONula(l, 32), Utiles.TextoONulo(l, 35), Utiles.TextoONulo(l, 36))
            : null;
        return new ComprobanteDto(
            l.GetGuid(0), l.GetString(1), estado, l.GetBoolean(3), Utiles.TextoONulo(l, 4), l.GetString(5), l.GetString(6), l.GetString(7), l.GetDateTime(8), Utiles.TextoONulo(l, 9),
            Utiles.FechaONula(l, 10), new EmisorDeComprobanteDto(l.GetString(11), l.GetString(12), l.GetString(13), l.GetString(14)),
            new ReceptorDeComprobanteDto(Utiles.GuidONulo(l, 15), l.GetString(16), l.GetString(17), l.GetString(18), l.GetString(19)),
            l.GetString(20), Utiles.TextoONulo(l, 21), Utiles.TextoONulo(l, 22), l.GetString(23), l.GetDecimal(24), l.GetDecimal(25), l.GetDecimal(26), l.GetDecimal(27),
            [], [], rechazo, cancelacion, [], l.GetInt32(33), Utiles.Fecha(l, 34));
    }
}

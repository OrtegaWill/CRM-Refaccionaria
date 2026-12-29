using Microsoft.Extensions.Options;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

public sealed record AutorizacionDto(
    Guid Id,
    string Accion,
    string DocumentoTipo,
    Guid DocumentoId,
    decimal? ValorSolicitado,
    string Unidad,
    string? Motivo,
    PersonaDto Solicitante,
    string Estado,
    DateTimeOffset SolicitadaEn,
    DateTimeOffset VenceEn,
    DateTimeOffset? ResueltaEn,
    PersonaDto? Autorizador,
    bool Autoautorizada,
    string Descripcion,
    IReadOnlyList<DetalleDeAutorizacion> Detalles,
    bool MotivoRequerido,
    bool Reservada = false);

/// <summary>Cuerpo de <c>aprobar</c> y <c>rechazar</c>: un motivo opcional y, si autoriza otra persona en la misma terminal, sus credenciales.</summary>
public sealed record CuerpoDeResolucion(string? Motivo, CredencialesDeAutorizador? Credenciales);

public sealed record CredencialesDeAutorizador(string? NombreAcceso, string? Contrasena);

/// <summary>Resultado de resolver: la autorización resuelta, o que las credenciales del autorizador no valieron (el fallo ya se contó).</summary>
public sealed record ResultadoDeResolucion(AutorizacionDto? Autorizacion, bool CredencialesNoValidas)
{
    public static ResultadoDeResolucion Resuelta(AutorizacionDto autorizacion) => new(autorizacion, false);

    public static ResultadoDeResolucion Rechazo() => new(null, true);
}

internal static class FilasDeAutorizacion
{
    private const string Columnas =
        "SELECT a.id, a.accion, a.documento_tipo, a.documento_id, a.valor_solicitado, a.unidad, a.motivo, a.solicitante_id, s.nombre, "
        + "CASE WHEN a.estado IN ('pendiente', 'aprobada') AND a.vence_en <= @ahora THEN 'vencida' ELSE a.estado END, "
        + "a.solicitada_en, a.vence_en, a.resuelta_en, a.autorizador_id, u.nombre, a.autoautorizada, a.version, a.estado, a.nota_resolucion, "
        + "a.descripcion, a.detalles, a.motivo_requerido, a.reservada ";

    private const string Origen =
        "FROM core_autorizacion a JOIN core_usuario s ON s.id = a.solicitante_id LEFT JOIN core_usuario u ON u.id = a.autorizador_id ";

    public const string Seleccion = Columnas + Origen;

    /// <summary>La selección más <c>excluidos</c>, que no se entrega en la respuesta.</summary>
    public const string SeleccionConExcluidos = Columnas + ", CAST(a.excluidos AS CHAR) " + Origen;

    public const int ColumnaDeExcluidos = 23;

    public static AutorizacionDto Mapa(System.Data.Common.DbDataReader l) => new(
        l.GetGuid(0),
        l.GetString(1),
        l.GetString(2),
        l.GetGuid(3),
        l.IsDBNull(4) ? null : l.GetDecimal(4),
        l.GetString(5),
        ComandosSql.TextoONulo(l, 6),
        new PersonaDto(l.GetGuid(7), l.GetString(8)),
        l.GetString(9),
        ComandosSql.Fecha(l, 10),
        ComandosSql.Fecha(l, 11),
        ComandosSql.FechaONula(l, 12),
        l.IsDBNull(13) ? null : new PersonaDto(l.GetGuid(13), l.GetString(14)),
        l.GetBoolean(15),
        l.IsDBNull(19) ? DescripcionPorOmision : l.GetString(19),
        LeerDetalles(l.IsDBNull(20) ? null : l.GetString(20)),
        l.GetBoolean(21),
        l.GetBoolean(22));

    /// <summary>Lo único que lee quien pidió una solicitud reservada sin poder autorizarla (DEC-153).</summary>
    public const string DescripcionReservada = "Hay una diferencia que otra persona debe autorizar";

    /// <summary>
    /// Una solicitud reservada, vista por quien no tiene el permiso de autorizar su acción: sin valor, sin detalles, sin descripción de lo que se pide y sin el documento
    /// (que es una huella de la diferencia y se podría recalcular por fuerza bruta). Las demás solicitudes y quien sí puede autorizar la ven completa.
    /// </summary>
    public static AutorizacionDto Ocultar(AutorizacionDto a, ConjuntoDePermisos concedidos) =>
        a.Reservada && !concedidos.Tiene(a.Accion)
            ? a with { ValorSolicitado = null, DocumentoId = Guid.Empty, Descripcion = DescripcionReservada, Detalles = [] }
            : a;

    /// <summary>Lo que se muestra de una solicitud anterior a core/0008, que no guardó su descripción.</summary>
    public const string DescripcionPorOmision = "Excepción a la política que necesita autorización";

    private static readonly System.Text.Json.JsonSerializerOptions OpcionesJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    public static IReadOnlyList<DetalleDeAutorizacion> LeerDetalles(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : System.Text.Json.JsonSerializer.Deserialize<List<DetalleDeAutorizacion>>(json, OpcionesJson) ?? [];

    public const int ExcluidosMaximos = 100;

    /// <summary>
    /// Las exclusiones tal como se guardan: una por persona (gana la que no admite el parámetro). Un identificador vacío o más de
    /// <see cref="ExcluidosMaximos"/> personas son un error de programación del módulo que pide.
    /// </summary>
    public static string? PrepararExcluidos(IReadOnlyList<ExclusionDeAutorizador>? excluidos)
    {
        var unicos = (excluidos ?? [])
            .GroupBy(x => x.UsuarioId)
            .Select(g => new ExclusionDeAutorizador(g.Key, g.All(x => x.SalvoAutoautorizacion)))
            .ToList();
        if (unicos.Exists(x => x.UsuarioId == Guid.Empty) || unicos.Count > ExcluidosMaximos)
        {
            throw new ArgumentException($"Los excluidos de una autorización son personas identificadas, {ExcluidosMaximos} como máximo (BR-CORE-011).", nameof(excluidos));
        }

        return unicos.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(unicos, OpcionesJson);
    }

    public static IReadOnlyList<ExclusionDeAutorizador> LeerExcluidos(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : System.Text.Json.JsonSerializer.Deserialize<List<ExclusionDeAutorizador>>(json, OpcionesJson) ?? [];

    /// <summary>La descripción y los detalles se guardan recortados a lo que cabe en pantalla; sin descripción se guarda la frase por omisión.</summary>
    public static (string Descripcion, string? DetallesJson) Preparar(PeticionDeAutorizacion p)
    {
        var descripcion = string.IsNullOrWhiteSpace(p.Descripcion) ? DescripcionPorOmision : Recortar(p.Descripcion, 300);
        var detalles = (p.Detalles ?? [])
            .Where(d => !string.IsNullOrWhiteSpace(d.Etiqueta) && !string.IsNullOrWhiteSpace(d.Valor))
            .Take(12)
            .Select(d => new DetalleDeAutorizacion(Recortar(d.Etiqueta, 60), Recortar(d.Valor, 200)))
            .ToList();
        return (descripcion, detalles.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(detalles, OpcionesJson));
    }

    private static string Recortar(string texto, int maximo)
    {
        var limpio = texto.Trim();
        return limpio.Length <= maximo ? limpio : limpio[..maximo];
    }
}

/// <summary>
/// El lado de los módulos (<see cref="IAutorizaciones"/>): pedir una autorización cuando una operación se sale de la política y consumirla
/// cuando la operación se reenvía con <c>autorizacionId</c> (SPEC-CORE-002 §6.1, BR-CORE-004). La solicitud se guarda en su propia
/// transacción: la operación original se revierte y la solicitud queda. Consumir bloquea la fila: una autorización sirve una sola vez.
/// <para><b>Orden de bloqueo (IT-1238):</b> toda fila existente de <c>core_autorizacion</c> se bloquea primero por su llave primaria y después sus índices. Por eso se busca sin bloqueo
/// y solo se bloquea por <c>id</c>; un <c>FOR UPDATE</c> o <c>FOR SHARE</c> que busque por un índice secundario invierte el orden y se bloquea mutuamente con aprobar o consumir.</para>
/// </summary>
public sealed class ServicioDeAutorizaciones(
    IConexionOperacion operacion,
    ComandosSql sql,
    IContextoOperacion contexto,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    FabricaDeOperaciones fabrica,
    IParametros parametros,
    IBitacora bitacora) : IAutorizaciones
{
    public async Task<Resultado<Guid>> ExigirAsync(PeticionDeAutorizacion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        ArgumentException.ThrowIfNullOrWhiteSpace(peticion.Accion);
        ArgumentException.ThrowIfNullOrWhiteSpace(peticion.DocumentoTipo);
        _ = FilasDeAutorizacion.PrepararExcluidos(peticion.Excluidos);
        var sesion = contexto.SesionRequerida;
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Una autorización se consume dentro de la transacción de la operación (SPEC-CORE-002 §6.1).");
        }

        var ahora = reloj.Ahora;
        var unidad = NombreDeUnidad(peticion.Unidad);
        var valor = Math.Round(peticion.ValorSolicitado, 4, MidpointRounding.AwayFromZero);
        if (peticion.AutorizacionId is not { } id)
        {
            return await ExigirSinIdentificadorAsync(peticion, sesion, unidad, valor, ahora, cancelacion);
        }

        var filas = await sql.ListarAsync(
            "SELECT estado, solicitante_id, accion, documento_tipo, documento_id, vence_en, valor_solicitado, unidad FROM core_autorizacion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            l => (Estado: l.GetString(0), Solicitante: l.GetGuid(1), Accion: l.GetString(2), Tipo: l.GetString(3), Doc: l.GetGuid(4), Vence: ComandosSql.Fecha(l, 5),
                Valor: l.IsDBNull(6) ? (decimal?)null : l.GetDecimal(6), Unidad: l.GetString(7)),
            cancelacion,
            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        // BR-CORE-004: una autorización sirve solo para lo que autoriza: acción, documento, valor y unidad exactos, y de quien la pidió.
        if (filas is not [var a]
            || a.Solicitante != sesion.UsuarioId || a.Accion != peticion.Accion || a.Tipo != peticion.DocumentoTipo || a.Doc != peticion.DocumentoId
            || a.Valor != valor || a.Unidad != unidad
            || a.Estado is not ("aprobada" or "pendiente"))
        {
            return Resultado.Fallo<Guid>(ErroresTransversales.AutorizacionNoValida());
        }

        if (a.Vence <= ahora)
        {
            // Venció y se puede volver a pedir: 428 nuevo con otra solicitud.
            throw new RequiereAutorizacionException(await SolicitarAsync(peticion with { AutorizacionId = null }, sesion, cancelacion));
        }

        if (a.Estado != "aprobada")
        {
            return Resultado.Fallo<Guid>(ErroresTransversales.AutorizacionNoValida());
        }

        return await ConsumirAsync(id, sesion, ahora, cancelacion);
    }

    /// <summary>
    /// Repetir la operación sin <c>autorizacionId</c> (SPEC-CORE-002 §5.1, DEC-125): usa la autorización aprobada, vigente y sin usar de esta
    /// misma persona con la misma acción, documento, valor y unidad; si hay una pendiente igual, responde con la misma solicitud; si no, pide otra.
    /// </summary>
    private async Task<Resultado<Guid>> ExigirSinIdentificadorAsync(
        PeticionDeAutorizacion peticion, SesionActual sesion, string unidad, decimal valor, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        // Una sola lectura para las dos: si alguien aprueba mientras tanto, se ve pendiente o aprobada, nunca ninguna. Va sin bloqueo para no invertir el orden (ver la clase);
        // el uso único lo garantiza ConsumirAsync, que bloquea por llave primaria y vuelve a exigir «aprobada» sobre lo último confirmado.
        for (var intento = 0; intento < 3; intento++)
        {
            var vigentes = await sql.ListarAsync(
                "SELECT id, estado, descripcion, detalles FROM core_autorizacion FORCE INDEX (ix_core_autorizacion_empresa_id_estado_solicitada_en) WHERE empresa_id = @e AND sucursal_id = @s AND solicitante_id = @u AND accion = @a AND documento_tipo = @dt "
                + "AND documento_id = @di AND valor_solicitado = @v AND unidad = @un AND vence_en > @ahora AND estado IN ('aprobada', 'pendiente') "
                + "ORDER BY estado = 'aprobada' DESC, solicitada_en, id LIMIT 1 FOR UPDATE",
                l => (Id: l.GetGuid(0), Estado: l.GetString(1), Descripcion: l.IsDBNull(2) ? FilasDeAutorizacion.DescripcionPorOmision : l.GetString(2),
                    Detalles: FilasDeAutorizacion.LeerDetalles(l.IsDBNull(3) ? null : l.GetString(3))),
                cancelacion,
                ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId), ("@a", peticion.Accion), ("@dt", peticion.DocumentoTipo),
                ("@di", peticion.DocumentoId), ("@v", valor), ("@un", unidad), ("@ahora", ahora));
            if (vigentes is not [var vigente])
            {
                throw new RequiereAutorizacionException(await SolicitarAsync(peticion, sesion, cancelacion));
            }

            if (vigente.Estado == "pendiente")
            {
                // Lo guardado al pedir, no lo de este intento: la solicitud es la misma (DEC-137).
                throw new RequiereAutorizacionException(
                    new SolicitudDeAutorizacion(vigente.Id, peticion.Accion, peticion.MotivoRequerido, peticion.ValorSolicitado, peticion.Unidad, peticion.LimiteUsuario, vigente.Descripcion, vigente.Detalles, peticion.ReservadoParaQuienAutoriza));
            }

            var consumida = await ConsumirAsync(vigente.Id, sesion, ahora, cancelacion);
            if (consumida.EsCorrecto)
            {
                return consumida;
            }

            // Otra operación la usó entre la lectura y el bloqueo: ya no cuenta, se busca de nuevo.
        }

        return Resultado.Fallo<Guid>(ErroresTransversales.AutorizacionNoValida());
    }

    public async Task<ResolucionDeAutorizacion?> ResolucionAsync(Guid autorizacionId, CancellationToken cancelacion) =>
        (await ResolucionesAsync([autorizacionId], cancelacion)).GetValueOrDefault(autorizacionId);

    public Task<IReadOnlyDictionary<Guid, ResolucionDeAutorizacion>> ResolucionesAsync(IReadOnlyCollection<Guid> autorizacionIds, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return new ResolucionesParaReportes(sql).ResolucionesAsync(sesion.EmpresaId, sesion.SucursalId, autorizacionIds, cancelacion);
    }

    private async Task<Resultado<Guid>> ConsumirAsync(Guid id, SesionActual sesion, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var consumidas = await sql.EjecutarAsync(
            "UPDATE core_autorizacion SET estado = 'usada', usada_en = @ahora, version = version + 1, actualizado_en = @ahora, actualizado_por = @u WHERE id = @id AND estado = 'aprobada' AND vence_en > @ahora",
            cancelacion, ("@ahora", ahora), ("@u", sesion.UsuarioId), ("@id", id));
        if (consumidas != 1)
        {
            return Resultado.Fallo<Guid>(ErroresTransversales.AutorizacionNoValida());
        }

        // Todo lo que la operación escriba a partir de aquí lleva esta autorización en la bitácora (BR-CORE-004).
        operacion.Auditoria.AutorizacionId = id;
        await bitacora.RegistrarAsync(new EntradaDeBitacora("autorizacion", id, "usar", null, new Dictionary<string, object?> { ["estado"] = "usada" }, id), cancelacion);
        return Resultado.Correcto(id);
    }

    /// <summary>
    /// Deja una sola solicitud pendiente por persona, acción, documento, valor y unidad, aunque lleguen varias peticiones iguales a la vez: la
    /// garantía es el índice único de <c>clave_pendiente</c> (core/0007). Quien pierde la carrera recibe la solicitud que ganó, con el mismo
    /// identificador. Una pendiente vencida se marca «vencida» antes de insertar para que no impida la nueva; se busca y se marca por clave
    /// primaria, sin bloqueos de rango. La ganadora también se lee sin bloqueo: ya confirmó (el índice único esperó por ella) y en lectura confirmada se ve.
    /// </summary>
    private async Task<SolicitudDeAutorizacion> SolicitarAsync(PeticionDeAutorizacion p, SesionActual sesion, CancellationToken cancelacion)
    {
        var minutos = (await parametros.ObtenerAsync("core.autorizacion.vigencia_minutos", cancelacion)).Valor.Entero;
        var ahora = reloj.Ahora;
        var unidad = NombreDeUnidad(p.Unidad);
        var valor = Math.Round(p.ValorSolicitado, 4, MidpointRounding.AwayFromZero);
        const string MismaClave =
            "empresa_id = @e AND sucursal_id = @s AND solicitante_id = @u AND accion = @a AND documento_tipo = @dt AND documento_id = @di AND valor_solicitado = @v AND unidad = @un";
        (string, object?)[] clave =
        [
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId), ("@a", p.Accion), ("@dt", p.DocumentoTipo), ("@di", p.DocumentoId),
            ("@v", valor), ("@un", unidad),
        ];
        var (descripcion, detallesJson) = FilasDeAutorizacion.Preparar(p);
        var excluidosJson = FilasDeAutorizacion.PrepararExcluidos(p.Excluidos);
        var id = identificadores.Nuevo();
        var resultadoId = id;
        await using var propia = fabrica.Nueva();
        propia.Auditoria.UsuarioId = sesion.UsuarioId;
        propia.Auditoria.DispositivoId = sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId;
        propia.Auditoria.EmpresaId = sesion.EmpresaId;
        propia.Auditoria.SucursalId = sesion.SucursalId;
        propia.Auditoria.Correlacion = operacion.Auditoria.Correlacion;
        var propiaSql = new ComandosSql(propia);
        _ = await propia.EjecutarAsync(
            async ct =>
            {
                for (var intento = 0; intento < 3; intento++)
                {
                    foreach (var vieja in await propiaSql.ListarAsync(
                        $"SELECT id FROM core_autorizacion WHERE {MismaClave} AND estado = 'pendiente' AND vence_en <= @ahora", l => l.GetGuid(0), ct, [.. clave, ("@ahora", ahora)]))
                    {
                        _ = await propiaSql.EjecutarAsync(
                            "UPDATE core_autorizacion SET estado = 'vencida', version = version + 1, actualizado_en = @ahora, actualizado_por = @u WHERE id = @id AND estado = 'pendiente'",
                            ct, ("@ahora", ahora), ("@u", sesion.UsuarioId), ("@id", vieja));
                    }

                    try
                    {
                        _ = await propiaSql.EjecutarAsync(
                            "INSERT INTO core_autorizacion (id, empresa_id, sucursal_id, accion, documento_tipo, documento_id, valor_solicitado, unidad, motivo, solicitante_id, estado, solicitada_en, vence_en, autoautorizada, creado_en, creado_por, dispositivo_id, version, descripcion, detalles, motivo_requerido, reservada, excluidos) "
                            + "VALUES (@id, @e, @s, @a, @dt, @di, @v, @un, @m, @u, 'pendiente', @ahora, @vence, 0, @ahora, @u, @d, 1, @desc, @det, @mr, @res, @exc)",
                            ct,
                            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", p.Accion), ("@dt", p.DocumentoTipo), ("@di", p.DocumentoId), ("@v", valor),
                            ("@un", unidad), ("@m", string.IsNullOrWhiteSpace(p.Motivo) ? null : p.Motivo.Trim()), ("@u", sesion.UsuarioId), ("@ahora", ahora),
                            ("@vence", ahora.AddMinutes(minutos)), ("@d", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId),
                            ("@desc", descripcion), ("@det", detallesJson), ("@mr", p.MotivoRequerido), ("@res", p.ReservadoParaQuienAutoriza), ("@exc", excluidosJson));
                    }
                    catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
                    {
                        // Otra petición igual ganó: se devuelve su solicitud, la misma para todas.
                        var ganadora = await propiaSql.ListarAsync(
                            $"SELECT id FROM core_autorizacion WHERE {MismaClave} AND estado = 'pendiente' AND vence_en > @ahora ORDER BY solicitada_en, id LIMIT 1",
                            l => l.GetGuid(0), ct, [.. clave, ("@ahora", ahora)]);
                        if (ganadora is [var existente])
                        {
                            resultadoId = existente;
                            return Resultado.Correcto();
                        }

                        continue;
                    }

                    await EscritorDeBitacora.EscribirAsync(
                        propia, "autorizacion", id, "solicitar", null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["accion"] = p.Accion, ["documentoTipo"] = p.DocumentoTipo, ["valorSolicitado"] = p.ReservadoParaQuienAutoriza ? null : p.ValorSolicitado }),
                        null, null, null, ct);
                    return Resultado.Correcto();
                }

                throw new InvalidOperationException("No se pudo dejar una sola solicitud pendiente (SPEC-CORE-002 §6.1).");
            },
            cancelacion);
        return new SolicitudDeAutorizacion(resultadoId, p.Accion, p.MotivoRequerido, p.ValorSolicitado, p.Unidad, p.LimiteUsuario, descripcion, FilasDeAutorizacion.LeerDetalles(detallesJson), p.ReservadoParaQuienAutoriza);
    }

    public static string NombreDeUnidad(UnidadDeValor unidad) => unidad switch
    {
        UnidadDeValor.Porcentaje => "porcentaje",
        UnidadDeValor.Importe => "importe",
        _ => "cantidad",
    };
}

/// <summary>
/// Consultas del autorizador (SPEC-CORE-002 §5.1): solo ve las solicitudes de su sucursal que puede resolver, porque tiene el permiso de la
/// acción con un límite que alcanza el valor pedido.
/// </summary>
public sealed class ConsultarAutorizaciones(ComandosSql sql, IContextoOperacion contexto, IPermisos permisos, IReloj reloj, IParametros parametros)
{
    private const int Tope = 1000;

    public async Task<PaginaDeDatos<AutorizacionDto>> ListarAsync(string? estado, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var filas = await sql.ListarAsync(
            FilasDeAutorizacion.SeleccionConExcluidos
            + "WHERE a.empresa_id = @e AND a.sucursal_id = @s AND (@estado IS NULL OR (CASE WHEN a.estado IN ('pendiente', 'aprobada') AND a.vence_en <= @ahora THEN 'vencida' ELSE a.estado END) = @estado) "
            + $"ORDER BY a.solicitada_en DESC, a.id DESC LIMIT {Tope}",
            l => (Dto: FilasDeAutorizacion.Mapa(l), Excluidos: ComandosSql.TextoONulo(l, FilasDeAutorizacion.ColumnaDeExcluidos)),
            cancelacion,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@estado", string.IsNullOrWhiteSpace(estado) ? null : estado), ("@ahora", reloj.Ahora));
        // SPEC-CORE-002 §5.1: tampoco se lista al excluido que no podría aprobarla.
        var autoautorizacion = await parametros.ObtenerAsync("core.autorizacion.autoautorizacion_permitida", cancelacion);
        var permitida = autoautorizacion.EsCorrecto && autoautorizacion.Valor.EsVerdadero;
        var visibles = filas
            .Where(f => PuedeResolver(concedidos, f.Dto)
                && !FilasDeAutorizacion.LeerExcluidos(f.Excluidos).Any(x => x.UsuarioId == sesion.UsuarioId && !(x.SalvoAutoautorizacion && permitida)))
            .Select(f => f.Dto)
            .ToList();
        return new PaginaDeDatos<AutorizacionDto>([.. visibles.Skip(pagina.Saltar).Take(pagina.Tamano).Select(a => FilasDeAutorizacion.Ocultar(a, concedidos))], pagina.Pagina, pagina.Tamano, visibles.Count);
    }

    public async Task<Resultado<AutorizacionDto>> ObtenerAsync(Guid id, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            FilasDeAutorizacion.Seleccion + "WHERE a.id = @id AND a.empresa_id = @e AND a.sucursal_id = @s",
            FilasDeAutorizacion.Mapa, cancelacion, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@ahora", reloj.Ahora));
        if (filas is not [var a])
        {
            return Resultado.Fallo<AutorizacionDto>(ErroresCore.NoExiste("Autorización"));
        }

        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        return a.Solicitante.Id == sesion.UsuarioId || concedidos.Tiene(a.Accion)
            ? Resultado.Correcto(FilasDeAutorizacion.Ocultar(a, concedidos))
            : Resultado.Fallo<AutorizacionDto>(ErroresCore.NoExiste("Autorización"));
    }

    private static bool PuedeResolver(ConjuntoDePermisos concedidos, AutorizacionDto a) =>
        concedidos.De(a.Accion) is { } p && (p.Limite is null || a.ValorSolicitado is null || a.ValorSolicitado <= p.Limite);
}

/// <summary>
/// Aprueba o rechaza una solicitud (SPEC-CORE-002 §6.1, BR-CORE-011). Sin credenciales resuelve el usuario de la sesión; con credenciales,
/// esa otra persona en la misma terminal, sin abrir sesión: las credenciales se verifican como en el inicio de sesión y un fallo cuenta
/// para el bloqueo de la cuenta (DEC-085). El autorizador necesita el permiso de la acción con un límite que alcance el valor y no puede ser
/// el solicitante salvo que el parámetro de la empresa lo permita (queda marcada).
/// </summary>
public sealed class ResolverAutorizacion(
    IConexionOperacion operacion,
    ComandosSql sql,
    IContextoOperacion contexto,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IParametros parametros,
    IPermisos permisosDeLaSesion,
    IRepositorioUsuarios usuarios,
    IRepositorioAsignaciones asignaciones,
    IRepositorioSucursales sucursales,
    IRepositorioSesiones sesiones,
    IPermisosDeAdministracion administracion,
    IOptions<OpcionesDeSesion> opciones,
    IEventos eventos)
{
    /// <summary>Tipo del evento que deja una autorización aprobada o rechazada (SPEC-SYN-002 §13.3; DEC-139).</summary>
    public const string EventoResuelta = "core.autorizacion.resuelta";

    private readonly AccesosDeSesion _accesos = new(eventos, sucursales);

    public Task<Resultado<ResultadoDeResolucion>> EjecutarAsync(Guid id, bool aprobar, CuerpoDeResolucion cuerpo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cuerpo);
        return operacion.EjecutarAsync(ct => ResolverAsync(id, aprobar, cuerpo, ct), cancelacion);
    }

    private async Task<Resultado<ResultadoDeResolucion>> ResolverAsync(Guid id, bool aprobar, CuerpoDeResolucion cuerpo, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var ahora = reloj.Ahora;
        // Solo la solicitud: sin «OF a» también bloquearía a la persona que la pidió, cuya fila usan todas sus operaciones (IT-1238).
        var filas = await sql.ListarAsync(
            FilasDeAutorizacion.Seleccion + "WHERE a.id = @id AND a.empresa_id = @e AND a.sucursal_id = @s FOR UPDATE OF a",
            FilasDeAutorizacion.Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@ahora", ahora));
        if (filas is not [var solicitud])
        {
            return Resultado.Fallo<ResultadoDeResolucion>(ErroresCore.NoExiste("Autorización"));
        }

        if (cuerpo.Motivo is { Length: > 300 })
        {
            return Resultado.Fallo<ResultadoDeResolucion>(ErroresCore.DatosInvalidos([new DetalleError("motivo", "Máximo 300 caracteres.")]));
        }

        // H1 (DEC-137): si la solicitud exige motivo, se exige también desde la bandeja, al aprobar y al rechazar.
        if (solicitud.MotivoRequerido && string.IsNullOrWhiteSpace(cuerpo.Motivo))
        {
            return Resultado.Fallo<ResultadoDeResolucion>(ErroresTransversales.MotivoRequerido());
        }

        // Quién autoriza y qué permisos tiene.
        Guid autorizadorId;
        ConjuntoDePermisos concedidos;
        if (cuerpo.Credenciales is { } credenciales)
        {
            var verificado = await VerificarCredencialesAsync(credenciales, sesion, ahora, ct);
            if (verificado is null)
            {
                return Resultado.Correcto(ResultadoDeResolucion.Rechazo());
            }

            (autorizadorId, concedidos) = verificado.Value;
        }
        else
        {
            autorizadorId = sesion.UsuarioId;
            concedidos = await permisosDeLaSesion.DeLaSesionAsync(ct);
        }

        if (concedidos.De(solicitud.Accion) is not { } permiso)
        {
            return Resultado.Fallo<ResultadoDeResolucion>(ErroresDeCanal.PermisoDenegado());
        }

        if (solicitud.Estado != "pendiente")
        {
            return Resultado.Fallo<ResultadoDeResolucion>(ErroresTransversales.TransicionDeAutorizacionInvalida(solicitud.Estado));
        }

        var autoautorizada = false;
        if (aprobar)
        {
            // BR-CORE-011: además de quien pidió, quienes el módulo excluyó al pedir; la exclusión que no admite el parámetro no la salva nada.
            var excluidos = await sql.ListarAsync(
                "SELECT CAST(excluidos AS CHAR) FROM core_autorizacion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                l => ComandosSql.TextoONulo(l, 0), ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
            var exclusion = FilasDeAutorizacion.LeerExcluidos(excluidos[0]).FirstOrDefault(x => x.UsuarioId == autorizadorId);
            if (exclusion is { SalvoAutoautorizacion: false })
            {
                return Resultado.Fallo<ResultadoDeResolucion>(ErroresTransversales.AutoautorizacionNoPermitida());
            }

            if (exclusion is not null || autorizadorId == solicitud.Solicitante.Id)
            {
                var permitida = await parametros.ObtenerAsync("core.autorizacion.autoautorizacion_permitida", ct);
                if (!permitida.EsCorrecto || !permitida.Valor.EsVerdadero)
                {
                    return Resultado.Fallo<ResultadoDeResolucion>(ErroresTransversales.AutoautorizacionNoPermitida());
                }

                autoautorizada = true;
            }

            if (permiso.Limite is { } limite && solicitud.ValorSolicitado is { } valor && valor > limite)
            {
                return Resultado.Fallo<ResultadoDeResolucion>(ErroresTransversales.LimiteInsuficiente());
            }
        }

        // Precisión 2: el motivo es el de la solicitud si estaba vacío; si no, la nota de quien resuelve.
        var motivo = string.IsNullOrWhiteSpace(cuerpo.Motivo) ? null : cuerpo.Motivo.Trim();
        var alMotivo = motivo is not null && string.IsNullOrWhiteSpace(solicitud.Motivo);
        _ = await sql.EjecutarAsync(
            "UPDATE core_autorizacion SET estado = @estado, autorizador_id = @a, resuelta_en = @ahora, autoautorizada = @auto, "
            + "motivo = CASE WHEN @alMotivo = 1 THEN @motivo ELSE motivo END, nota_resolucion = CASE WHEN @alMotivo = 1 THEN nota_resolucion ELSE @motivo END, "
            + "version = version + 1, actualizado_en = @ahora, actualizado_por = @u WHERE id = @id",
            ct,
            ("@estado", aprobar ? "aprobada" : "rechazada"), ("@a", autorizadorId), ("@ahora", ahora), ("@auto", autoautorizada), ("@alMotivo", alMotivo), ("@motivo", motivo),
            ("@u", sesion.UsuarioId), ("@id", id));
        await EscritorDeBitacora.EscribirAsync(
            operacion,
            "autorizacion",
            id,
            aprobar ? "aprobar" : "rechazar",
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = "pendiente" }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = aprobar ? "aprobada" : "rechazada", ["autoautorizada"] = autoautorizada }),
            autorizadorId, null, id, ct);

        var resuelta = await sql.ListarAsync(FilasDeAutorizacion.Seleccion + "WHERE a.id = @id", FilasDeAutorizacion.Mapa, ct, ("@id", id), ("@ahora", ahora));
        await eventos.PublicarAsync(
            new EventoNuevo(sesion.EmpresaId, sesion.SucursalId, EventoResuelta, 1, System.Text.Json.JsonSerializer.Serialize(CuerpoDelEvento(resuelta[0]), OpcionesDelEvento), ahora), ct);
        return Resultado.Correcto(ResultadoDeResolucion.Resuelta(resuelta[0]));
    }

    private static readonly System.Text.Json.JsonSerializerOptions OpcionesDelEvento = new(System.Text.Json.JsonSerializerDefaults.Web);

    /// <summary>
    /// El evento lleva lo que el reporte de excepciones necesita: quién pidió, quién resolvió, qué, y cuánto. Nunca lleva credenciales ni contraseñas. Una solicitud reservada
    /// (DEC-153) viaja sin valor, unidad, motivo, descripción, detalles ni documento: son la huella de la diferencia y quien cortó la caja no debe poder deducirla de un
    /// evento que pueda leer. Lo que sí dice, lo ve ya por su propia respuesta.
    /// </summary>
    internal static object CuerpoDelEvento(AutorizacionDto a) =>
        a.Reservada
            ? (object)new
            {
                autorizacionId = a.Id,
                accion = a.Accion,
                documentoTipo = a.DocumentoTipo,
                estado = a.Estado,
                solicitanteId = a.Solicitante.Id,
                autorizadorId = a.Autorizador?.Id,
                solicitadaEn = a.SolicitadaEn,
                resueltaEn = a.ResueltaEn,
                autoautorizada = a.Autoautorizada,
                reservada = true,
            }
            : CuerpoCompleto(a);

    private static object CuerpoCompleto(AutorizacionDto a) => new
    {
        autorizacionId = a.Id,
        accion = a.Accion,
        documentoTipo = a.DocumentoTipo,
        documentoId = a.DocumentoId,
        estado = a.Estado,
        valorSolicitado = a.ValorSolicitado,
        unidad = a.Unidad,
        motivo = a.Motivo,
        descripcion = a.Descripcion,
        detalles = a.Detalles,
        solicitanteId = a.Solicitante.Id,
        autorizadorId = a.Autorizador?.Id,
        solicitadaEn = a.SolicitadaEn,
        resueltaEn = a.ResueltaEn,
        autoautorizada = a.Autoautorizada,
        reservada = false,
    };

    /// <summary>
    /// Verifica a otra persona en la misma terminal como el inicio de sesión: busca la cuenta de la organización, gasta siempre una derivación
    /// y cuenta el fallo para el bloqueo. Cualquier rechazo (cuenta inexistente, bloqueada, sin asignación o con contraseña por cambiar) es el
    /// mismo: nulo.
    /// </summary>
    private async Task<(Guid UsuarioId, ConjuntoDePermisos Permisos)?> VerificarCredencialesAsync(
        CredencialesDeAutorizador credenciales, SesionActual sesion, DateTimeOffset ahora, CancellationToken ct)
    {
        var configuracion = opciones.Value;
        var nombre = (credenciales.NombreAcceso ?? string.Empty).Trim();
        var contrasena = credenciales.Contrasena ?? string.Empty;
        var usuario = nombre.Length is > 0 and <= Usuario.LongitudNombreAcceso
            ? await usuarios.BuscarParaAutenticarAsync(sesion.OrganizacionId, nombre, ct)
            : null;
        var cabe = contrasena.Length <= PoliticaDeContrasena.LongitudMaxima;
        var correcta = usuario is not null && cabe
            ? DerivacionDeContrasena.Verificar(contrasena, usuario.ResumenContrasena)
            : DerivacionDeContrasena.VerificarContraNadie(cabe ? contrasena : string.Empty, configuracion.IteracionesContrasena);
        var origen = new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId);
        var ubicacion = await sucursales.BuscarUbicacionAsync(sesion.SucursalId, ct);

        if (!correcta)
        {
            if (usuario is { Estado: EstadoDeUsuario.Activo } && !usuario.TieneBloqueoTemporal(ahora) && ubicacion is not null)
            {
                var fallo = usuario.RegistrarFalloDeAcceso(ahora, configuracion.PoliticaDeBloqueo, ZonaDelNegocio.DiaLocal(ahora, ubicacion.ZonaHoraria), origen);
                await usuarios.GuardarAsync(ct);
                await RegistroDeBloqueos.AnotarAsync(fallo, sesiones, identificadores, usuario.Id, sesion.SucursalId, sesion.DispositivoId, ahora, _accesos, ct);
            }

            return null;
        }

        if (usuario is not { Estado: EstadoDeUsuario.Activo } || usuario.TieneBloqueoTemporal(ahora) || usuario.ContrasenaTemporalVencida(ahora)
            || usuario.DebeCambiarContrasena || ubicacion is null || !await asignaciones.CubreSucursalAsync(usuario.Id, ubicacion, ct))
        {
            return null;
        }

        usuario.RegistrarAccesoCorrecto(ahora, origen);
        await usuarios.GuardarAsync(ct);
        var evaluables = await asignaciones.EvaluablesDelUsuarioAsync(usuario.Id, ct);
        return (usuario.Id, EvaluadorDePermisos.Evaluar(new UbicacionEvaluable(sesion.SucursalId, sesion.EmpresaId, sesion.OrganizacionId), evaluables, administracion.ExigeAlcanceDeEmpresa));
    }
}

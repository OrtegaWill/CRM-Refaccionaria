using System.Globalization;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Parámetros del envío, la recepción y el latido (SPEC-SYN-002 §12: valores de prueba, revisables; ninguno es dato del negocio). Los usan
/// la sucursal y el central con la misma sección.
/// </summary>
public sealed class OpcionesDelEnlace
{
    public const string Seccion = "Plataforma:Sincronizacion:Enlace";

    /// <summary><c>syn.envio.intervalo_segundos</c>: cada cuánto despiertan el envío y el latido (§12: 60 s).</summary>
    public int IntervaloSegundos { get; set; } = 60;

    /// <summary>Tope de eventos por lote (§12: 500).</summary>
    public int EventosPorLote { get; set; } = 500;

    /// <summary>Tope de bytes del cuerpo del lote, sin comprimir (§12: 1 MB). El central responde 413 por encima.</summary>
    public int BytesPorLote { get; set; } = 1024 * 1024;

    /// <summary><c>syn.reloj.desfase_maximo_segundos</c> (§12: 120 s).</summary>
    public int DesfaseMaximoSegundos { get; set; } = 120;

    /// <summary>
    /// Tope de la espera creciente ante falla (§8.1 punto 4; IT-411, D-411-1). Valor técnico revisable, no dato del negocio: la espera empieza en el
    /// intervalo de envío, se duplica con cada falla seguida, lleva azar entre la mitad y el total, y no pasa de 15 minutos, para que una sucursal
    /// que vuelve de una caída larga del central no tarde más de eso en notarlo ni lo golpee con todas las demás a la vez.
    /// </summary>
    public int EsperaMaximaSegundos { get; set; } = 900;

    /// <summary>
    /// Versión mínima de la aplicación de la sucursal que acepta el central (422 <c>syn.version.no_soportada</c> con <c>versionMinima</c>; IT-411,
    /// D-411-2). Valor técnico revisable: vacía por omisión (no hay versiones publicadas hasta SYN-05), y entonces el central acepta cualquiera.
    /// </summary>
    public string VersionMinima { get; set; } = string.Empty;

    /// <summary>
    /// Tope de llamadas de un enlace por minuto a <c>/eventos</c> y <c>/latido</c> (§10; IT-411, D-411-3); por encima, 429 con <c>Retry-After</c>.
    /// Valor técnico revisable: una sucursal al día hace dos o tres por minuto; 600 deja ponerse al día tras días sin red (lotes seguidos) sin
    /// dejar que un enlace robado o descompuesto acapare el central. 0 lo apaga.
    /// </summary>
    public int LlamadasPorMinutoPorEnlace { get; set; } = 600;

    /// <summary>Si la tarea del servidor envía sola. Las pruebas la apagan y llaman las vueltas a mano.</summary>
    public bool EnvioAutomatico { get; set; } = true;
}

/// <summary>Sobre de un evento tal como viaja en <c>POST /eventos</c> (SPEC-SYN-002 §7.1).</summary>
public sealed record SobreDeEnlace(
    Guid Id,
    string Tipo,
    int Version,
    Guid OrganizacionId,
    Guid EmpresaId,
    Guid SucursalId,
    Guid? DispositivoId,
    Guid? UsuarioId,
    Guid? OperacionId,
    int Epoca,
    long Secuencia,
    DateTimeOffset Ocurrio,
    JsonElement Datos);

public sealed record LoteDeEventos(int Epoca, long Desde, IReadOnlyList<SobreDeEnlace> Eventos);

/// <summary>Respuesta 200 de <c>POST /eventos</c>.</summary>
public sealed record ConfirmacionDeLote(long RecibidoHasta, long AplicadoHasta, long PurgableHasta);

/// <summary>Rechazo de un lote: estado HTTP, error y los datos que la sucursal necesita para seguir (§7.1).</summary>
public sealed record RechazoDeLote(int Estado, ErrorRegla Error, long? RecibidoHasta = null, int? EpocaVigente = null, string? VersionMinima = null);

/// <summary>Versión mínima de la sucursal (D-411-2): con mínimo configurado, una versión ausente, ilegible o menor no se acepta.</summary>
public static class VersionDeLaSucursal
{
    public static bool NoSoportada(string? version, string minima) =>
        !string.IsNullOrWhiteSpace(minima) && Version.TryParse(minima, out var minimo)
        && (!Version.TryParse(version, out var actual) || actual < minimo);
}

/// <summary>
/// Tope de llamadas por enlace en ventanas de un minuto (§10; D-411-3), en memoria del proceso del central: el central es un solo proceso, y
/// al reiniciarse la cuenta vuelve a cero, lo que solo afloja el tope un minuto. Devuelve cuánto esperar si se pasó, o <c>null</c>.
/// </summary>
public sealed class TopeDeLlamadasDelEnlace(IReloj reloj, Microsoft.Extensions.Options.IOptions<OpcionesDelEnlace> opciones)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, (long Minuto, int Llamadas)> _cuentas = new();

    public TimeSpan? Contar(Guid enlaceId)
    {
        var tope = opciones.Value.LlamadasPorMinutoPorEnlace;
        if (tope <= 0)
        {
            return null;
        }

        var ahora = reloj.Ahora;
        var minuto = ahora.ToUnixTimeSeconds() / 60;
        var cuenta = _cuentas.AddOrUpdate(enlaceId, (minuto, 1), (_, previa) => previa.Minuto == minuto ? (minuto, previa.Llamadas + 1) : (minuto, 1));
        return cuenta.Llamadas <= tope ? null : TimeSpan.FromSeconds(((minuto + 1) * 60) - ahora.ToUnixTimeSeconds());
    }
}

public sealed record RespuestaDeRecepcion(ConfirmacionDeLote? Confirmacion, RechazoDeLote? Rechazo);

public sealed record VersionActiva(string Ambito, long Numero);

/// <summary>
/// Cuerpo del latido (§7.1). <c>Reloj</c> es la hora de la sucursal al mandarlo. <c>EnEspera</c> (IT-705, política de precios E7): opcional y al final,
/// sin subir la versión del contrato; una sucursal anterior no lo manda y su latido sigue siendo válido.
/// </summary>
public sealed record LatidoDeSucursal(
    int Epoca, string? Version, long SecuenciaActual, long Pendientes, IReadOnlyList<VersionActiva>? Versiones, DateTimeOffset Reloj, JsonElement? Disco, JsonElement? Respaldo,
    IReadOnlyList<VersionRechazada>? Rechazadas = null, IReadOnlyList<VersionActiva>? EnEspera = null);

/// <summary>Resultado del latido en el central: la respuesta, o el rechazo (409 <c>syn.lote.epoca</c>) sin entregar órdenes ni cambios (IT-618).</summary>
public sealed record ResultadoDelLatido(RespuestaDeLatido? Respuesta, RechazoDeLote? Rechazo);

public sealed record RespuestaDeLatido(
    DateTimeOffset HoraCentral, long RecibidoHasta, long AplicadoHasta, long PurgableHasta, IReadOnlyList<VersionActiva> VersionesDisponibles, bool HayCambios,
    IReadOnlyList<object> Ordenes, object? Licencia);

/// <summary>Lo que comparten la recepción y el latido del central.</summary>
internal static class EstadoDeLaSucursal
{
    /// <summary>Crea la fila de la sucursal en una transacción propia y confirmada: crearla dentro de la recepción haría que dos primeros lotes simultáneos se interbloquearan.</summary>
    public static Task AsegurarAsync(IConexionOperacion operacion, IdentidadDelEnlace identidad, DateTimeOffset ahora, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                _ = await new ComandosSql(operacion).EjecutarAsync(
                    "INSERT IGNORE INTO syn_estado_sucursal (sucursal_id, empresa_id, epoca, actualizado_en) VALUES (@s, @e, @epoca, @ahora)",
                    ct, ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId), ("@epoca", identidad.Epoca), ("@ahora", ahora));
                return Resultado.Correcto();
            },
            cancelacion);

    /// <summary>Alerta mientras no exista el sistema de avisos (SC-034, T-d): renglón de bitácora con tipo propio y marca en el estado de la sucursal.</summary>
    public static Task AlertarAsync(
        IConexionOperacion operacion, IdentidadDelEnlace identidad, string alerta, IReadOnlyDictionary<string, object?> detalle, DateTimeOffset ahora, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                _ = await new ComandosSql(operacion).EjecutarAsync(
                    "UPDATE syn_estado_sucursal SET alerta = @alerta, alerta_en = @ahora, actualizado_en = @ahora WHERE sucursal_id = @s",
                    ct, ("@alerta", alerta), ("@ahora", ahora), ("@s", identidad.SucursalId));
                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, identidad.EnlaceId, alerta, null, EscritorDeBitacora.Serializar(detalle),
                    null, null, null, ct, identidad.EmpresaId, identidad.SucursalId, ahora);
                return Resultado.Correcto();
            },
            cancelacion);

    /// <summary>
    /// Alerta de la conciliación (SPEC-SYN-002 §8.10; SC-039). Va dentro de la transacción de quien ya bloqueó la fila de la sucursal. Nunca pisa la marca
    /// de otra causa. Si el día ya estaba en alerta (<paramref name="diaRepetido"/>), no repite el renglón de bitácora ni mueve la fecha de la marca.
    /// </summary>
    public static async Task AlertarConciliacionAsync(
        IConexionOperacion operacion, IdentidadDelEnlace identidad, bool diaRepetido, IReadOnlyDictionary<string, object?> detalle, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        _ = await new ComandosSql(operacion).EjecutarAsync(
            "UPDATE syn_estado_sucursal SET alerta = @alerta, alerta_en = @ahora, actualizado_en = @ahora WHERE sucursal_id = @s AND empresa_id = @e "
            + "AND (alerta IS NULL OR (alerta = @alerta AND @repetido = 0))",
            cancelacion, ("@alerta", EstadosDeConciliacion.AlertaDeConciliacion), ("@ahora", ahora), ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId),
            ("@repetido", diaRepetido ? 1 : 0));
        if (!diaRepetido)
        {
            await EscritorDeBitacora.EscribirAsync(
                operacion, ReglasDelEnlace.EntidadDeBitacora, identidad.EnlaceId, EstadosDeConciliacion.AlertaDeConciliacion, null, EscritorDeBitacora.Serializar(detalle),
                null, null, null, cancelacion, identidad.EmpresaId, identidad.SucursalId, ahora);
        }
    }

    /// <summary>
    /// Apaga la alerta de la conciliación, y solo esa, si la sucursal no tiene ningún día sin cuadrar (SPEC-SYN-002 §8.10; SC-039). Deja un renglón de
    /// bitácora si la apagó. Va dentro de la transacción de quien ya bloqueó la fila de la sucursal y guardó el día recibido.
    /// </summary>
    public static async Task ApagarConciliacionAsync(
        IConexionOperacion operacion, IdentidadDelEnlace identidad, IReadOnlyDictionary<string, object?> detalle, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var sql = new ComandosSql(operacion);
        var sinCuadrar = await sql.ContarAsync(
            "SELECT COUNT(*) FROM syn_conciliacion WHERE sucursal_id = @s AND empresa_id = @e AND estado <> 'cuadra'",
            cancelacion, ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId));
        if (sinCuadrar > 0)
        {
            return;
        }

        var apagadas = await sql.EjecutarAsync(
            "UPDATE syn_estado_sucursal SET alerta = NULL, alerta_en = NULL, actualizado_en = @ahora WHERE sucursal_id = @s AND empresa_id = @e AND alerta = @alerta",
            cancelacion, ("@ahora", ahora), ("@s", identidad.SucursalId), ("@e", identidad.EmpresaId), ("@alerta", EstadosDeConciliacion.AlertaDeConciliacion));
        if (apagadas > 0)
        {
            await EscritorDeBitacora.EscribirAsync(
                operacion, ReglasDelEnlace.EntidadDeBitacora, identidad.EnlaceId, EstadosDeConciliacion.AlertaResuelta, null, EscritorDeBitacora.Serializar(detalle),
                null, null, null, cancelacion, identidad.EmpresaId, identidad.SucursalId, ahora);
        }
    }
}

/// <summary>
/// Recepción de un lote en el central (<c>POST /eventos</c>; SPEC-SYN-002 §8.2). En una transacción, con la fila de la sucursal bloqueada:
/// <list type="number">
/// <item>Cada evento debe ser de la organización, la empresa y la sucursal del enlace; si uno no lo es, se rechaza el lote completo (403, PS-55) y se alerta.</item>
/// <item>La época debe ser la vigente del enlace (409 con <c>epocaVigente</c>).</item>
/// <item><c>desde</c> mayor que lo recibido más uno es un hueco: 409 con <c>recibidoHasta</c> y no se guarda nada. Un hueco nunca se salta.</item>
/// <item>Lo ya recibido se compara por <c>id</c> y resumen: igual, se confirma sin tocar nada (BR-SYN-004); otro contenido o la misma secuencia con otro
/// evento, 409 <c>syn.lote.secuencia_usada</c> y alerta.</item>
/// <item>Lo nuevo se inserta y se avanza <c>recibido_hasta</c>. Se confirma al guardar; aplicar es otro paso (§4 punto 4).</item>
/// </list>
/// El resumen lo calcula MySQL sobre el sobre convertido a su JSON normalizado (§7.3: reordena las claves), nunca sobre el texto recibido.
/// </summary>
public sealed class RecibirEventos(
    IConexionOperacion operacion, IReloj reloj, Microsoft.Extensions.Options.IOptions<OpcionesDelEnlace> opciones, SenalDeAplicacion aplicacion)
{
    public const string AlertaIdentidad = "alerta_identidad";
    public const string AlertaSecuencia = "alerta_secuencia";
    private const int FilasPorInsercion = 100;

    /// <summary>El sobre sin la identidad (que se compara aparte), como objeto JSON de MySQL; su texto normalizado es lo que se resume.</summary>
    private const string Normalizado =
        "JSON_OBJECT('id', {0}id, 'tipo', {0}tipo, 'version', {0}version, 'dispositivoId', {0}dispositivo, 'usuarioId', {0}usuario, "
        + "'operacionId', {0}operacionTexto, 'epoca', {0}epoca, 'secuencia', {0}secuencia, 'ocurrio', {0}ocurrioTexto, 'datos', CAST({0}datos AS JSON))";

    public async Task<RespuestaDeRecepcion> EjecutarAsync(IdentidadDelEnlace identidad, LoteDeEventos lote, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(identidad);
        ArgumentNullException.ThrowIfNull(lote);
        var ahora = reloj.Ahora;
        if (lote.Eventos.Count == 0 || lote.Desde < 1 || lote.Eventos.Select((e, i) => e.Secuencia != lote.Desde + i || e.Epoca != lote.Epoca).Any(x => x))
        {
            return Rechazo(new RechazoDeLote(422, ErroresSincronizacion.LoteNoValido()));
        }

        // Identidad de cada evento contra el enlace (§8.2 punto 1), antes de tocar nada.
        var ajeno = lote.Eventos.FirstOrDefault(e => e.OrganizacionId != identidad.OrganizacionId || e.EmpresaId != identidad.EmpresaId || e.SucursalId != identidad.SucursalId);
        await EstadoDeLaSucursal.AsegurarAsync(operacion, identidad, ahora, cancelacion);
        if (ajeno is not null)
        {
            await EstadoDeLaSucursal.AlertarAsync(
                operacion, identidad, AlertaIdentidad,
                new Dictionary<string, object?> { ["eventoId"] = ajeno.Id, ["secuencia"] = ajeno.Secuencia, ["empresaId"] = ajeno.EmpresaId, ["sucursalId"] = ajeno.SucursalId },
                ahora, cancelacion);
            return Rechazo(new RechazoDeLote(403, ErroresSincronizacion.IdentidadDistinta()));
        }

        // Época vigente más uno: el servidor se restauró y la adopta (§8.9 punto 2; IT-618). Menor o salto mayor: 409 al comparar dentro de la recepción.
        await EpocaDelCentral.AdoptarSiSigueAsync(operacion, identidad, lote.Epoca, ahora, cancelacion);
        var respuesta = (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await RecibirAsync(identidad, lote, ahora, ct)), cancelacion)).Valor;
        if (respuesta.Rechazo is null)
        {
            // Recibido no es aplicado (§4 punto 4): la tarea del central aplica después; se le avisa para que no espere el intervalo.
            aplicacion.Avisar();
        }

        if (respuesta.Rechazo?.Error.Codigo == ErroresSincronizacion.CodigoSecuenciaUsada)
        {
            await EstadoDeLaSucursal.AlertarAsync(
                operacion, identidad, AlertaSecuencia, new Dictionary<string, object?> { ["desde"] = lote.Desde, ["eventos"] = lote.Eventos.Count }, ahora, cancelacion);
        }

        return respuesta;
    }

    private static string NormalizadoCon(string prefijo) => Normalizado.Replace("{0}", prefijo, StringComparison.Ordinal);

    private static RespuestaDeRecepcion Rechazo(RechazoDeLote rechazo) => new(null, rechazo);

    private async Task<RespuestaDeRecepcion> RecibirAsync(IdentidadDelEnlace identidad, LoteDeEventos lote, DateTimeOffset ahora, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);

        // El bloqueo de la fila de la sucursal serializa sus lotes: dos copias del mismo lote a la vez se ven una a la otra.
        var estado = (await sql.ListarAsync(
            "SELECT recibido_hasta, aplicado_hasta, purgable_hasta, version_aplicacion FROM syn_estado_sucursal WHERE sucursal_id = @s FOR UPDATE",
            l => (Recibido: l.GetInt64(0), Aplicado: l.GetInt64(1), Purgable: l.GetInt64(2), Version: l.IsDBNull(3) ? null : l.GetString(3)), ct, ("@s", identidad.SucursalId)))[0];

        // D-411-2: la versión es la que la sucursal informó en su último latido; sin latido todavía, no hay con qué compararla y se recibe.
        var minima = opciones.Value.VersionMinima;
        if (estado.Version is not null && VersionDeLaSucursal.NoSoportada(estado.Version, minima))
        {
            return Rechazo(new RechazoDeLote(422, ErroresSincronizacion.VersionNoSoportada(), VersionMinima: minima));
        }

        var vigente = await EpocaDelCentral.VigenteAsync(sql, identidad, ct);
        if (lote.Epoca != vigente)
        {
            return Rechazo(new RechazoDeLote(409, ErroresSincronizacion.LoteDeOtraEpoca(), EpocaVigente: vigente));
        }

        if (lote.Desde > estado.Recibido + 1)
        {
            return Rechazo(new RechazoDeLote(409, ErroresSincronizacion.LoteConHueco(), RecibidoHasta: estado.Recibido));
        }

        // Lo ya recibido: mismo id, misma secuencia y mismo resumen, o el lote se rechaza entero.
        foreach (var repetido in lote.Eventos.Where(e => e.Secuencia <= estado.Recibido))
        {
            var igual = await sql.ContarAsync(
                "SELECT COUNT(*) FROM syn_bandeja_entrada WHERE sucursal_id = @s AND epoca = @ep AND secuencia = @secuencia AND id = @idBinario "
                + "AND resumen = UNHEX(SHA2(CAST(" + NormalizadoCon("@") + " AS CHAR), 256))",
                ct, [("@s", identidad.SucursalId), ("@ep", lote.Epoca), ("@idBinario", repetido.Id), .. Parametros(repetido, "")]);
            // Un repetido que en su primera llegada se confirmó como ya recibido en otra época (punto 6) no tiene fila en esta secuencia.
            if (igual != 1 && !(await SecuenciaLibreAsync(sql, identidad, repetido, ct) && await YaRecibidoEnOtroLugarAsync(sql, identidad, repetido, ct)))
            {
                return Rechazo(new RechazoDeLote(409, ErroresSincronizacion.SecuenciaUsada()));
            }
        }

        var nuevos = lote.Eventos.Where(e => e.Secuencia > estado.Recibido).ToList();
        if (nuevos.Count == 0)
        {
            return new RespuestaDeRecepcion(new ConfirmacionDeLote(estado.Recibido, estado.Aplicado, estado.Purgable), null);
        }

        // Un id que ya llegó con otra época o secuencia: si es el mismo evento (mismo contenido, de esta sucursal), es un pendiente del respaldo que
        // la sucursal renumeró al restaurar (§8.9; IT-618, punto 6) y se confirma sin guardarlo otra vez; si no, es otro evento con la misma identidad.
        var ids = string.Join(", ", nuevos.Select((_, i) => "@i" + i.ToString(CultureInfo.InvariantCulture)));
        var existentes = (await sql.ListarAsync(
            "SELECT id FROM syn_bandeja_entrada WHERE id IN (" + ids + ")", l => l.GetGuid(0), ct,
            [.. nuevos.Select((e, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)e.Id))])).ToHashSet();
        foreach (var existente in nuevos.Where(e => existentes.Contains(e.Id)))
        {
            if (!await YaRecibidoEnOtroLugarAsync(sql, identidad, existente, ct))
            {
                return Rechazo(new RechazoDeLote(409, ErroresSincronizacion.SecuenciaUsada()));
            }
        }

        foreach (var grupo in nuevos.Where(e => !existentes.Contains(e.Id)).Chunk(FilasPorInsercion))
        {
            await InsertarAsync(sql, identidad, grupo, ahora, ct);
        }

        var hasta = nuevos[^1].Secuencia;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_estado_sucursal SET recibido_hasta = @hasta, epoca = @ep, ultima_llamada_en = @ahora, actualizado_en = @ahora WHERE sucursal_id = @s",
            ct, ("@hasta", hasta), ("@ep", lote.Epoca), ("@ahora", ahora), ("@s", identidad.SucursalId));
        return new RespuestaDeRecepcion(new ConfirmacionDeLote(hasta, estado.Aplicado, estado.Purgable), null);
    }

    private static async Task<bool> SecuenciaLibreAsync(ComandosSql sql, IdentidadDelEnlace identidad, SobreDeEnlace e, CancellationToken ct) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM syn_bandeja_entrada WHERE sucursal_id = @s AND epoca = @ep AND secuencia = @sec", ct, ("@s", identidad.SucursalId), ("@ep", e.Epoca), ("@sec", e.Secuencia)) == 0;

    /// <summary>
    /// El mismo evento ya está guardado en otra época o secuencia de esta sucursal: mismo <c>id</c> y mismo resumen cuando se calcula con la época y la
    /// secuencia con que llegó la primera vez (las únicas partes del sobre que la renumeración cambia).
    /// </summary>
    private static async Task<bool> YaRecibidoEnOtroLugarAsync(ComandosSql sql, IdentidadDelEnlace identidad, SobreDeEnlace e, CancellationToken ct) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM syn_bandeja_entrada b WHERE b.id = @idBinario AND b.sucursal_id = @s AND NOT (b.epoca = @epocaLlegada AND b.secuencia = @secuenciaLlegada) "
            + "AND b.resumen = UNHEX(SHA2(CAST(" + NormalizadoCon("@").Replace("'epoca', @epoca", "'epoca', b.epoca", StringComparison.Ordinal)
                .Replace("'secuencia', @secuencia", "'secuencia', b.secuencia", StringComparison.Ordinal) + " AS CHAR), 256))",
            ct, [("@idBinario", e.Id), ("@s", identidad.SucursalId), ("@epocaLlegada", e.Epoca), ("@secuenciaLlegada", e.Secuencia), .. Parametros(e, "")]) == 1;

    private static async Task InsertarAsync(ComandosSql sql, IdentidadDelEnlace identidad, SobreDeEnlace[] grupo, DateTimeOffset ahora, CancellationToken ct)
    {
        var texto = new StringBuilder(
            "INSERT INTO syn_bandeja_entrada (id, organizacion_id, empresa_id, sucursal_id, epoca, secuencia, operacion_id, tipo, version_tipo, cuerpo, resumen, "
            + "ocurrio_en, usuario_id, dispositivo_id, recibido_en, estado) VALUES ");
        var parametros = new List<(string, object?)> { ("@org", identidad.OrganizacionId), ("@emp", identidad.EmpresaId), ("@suc", identidad.SucursalId), ("@ahora", ahora) };
        for (var i = 0; i < grupo.Length; i++)
        {
            var e = grupo[i];
            var p = "@p" + i.ToString(CultureInfo.InvariantCulture);
            _ = texto.Append(i == 0 ? string.Empty : ", ")
                .Append(CultureInfo.InvariantCulture, $"({p}idBinario, @org, @emp, @suc, {p}epoca, {p}secuencia, {p}operacionBinario, {p}tipo, {p}version, {p}datos, ")
                .Append("UNHEX(SHA2(CAST(").Append(NormalizadoCon(p)).Append(" AS CHAR), 256)), ")
                .Append(CultureInfo.InvariantCulture, $"{p}ocurrio, {p}usuarioBinario, {p}dispositivoBinario, @ahora, 'recibido')");
            parametros.AddRange(Parametros(e, p[1..]));
            parametros.Add((p + "idBinario", e.Id));
            parametros.Add((p + "operacionBinario", e.OperacionId));
            parametros.Add((p + "usuarioBinario", e.UsuarioId));
            parametros.Add((p + "dispositivoBinario", e.DispositivoId));
            parametros.Add((p + "ocurrio", e.Ocurrio.UtcDateTime));
        }

        _ = await sql.EjecutarAsync(texto.ToString(), ct, [.. parametros]);
    }

    /// <summary>Los parámetros del sobre normalizado: identificadores y hora como texto fijo, para que el resumen no dependa de cómo se enlazan.</summary>
    private static (string, object?)[] Parametros(SobreDeEnlace e, string prefijo) =>
    [
        ("@" + prefijo + "id", e.Id.ToString()),
        ("@" + prefijo + "tipo", e.Tipo),
        ("@" + prefijo + "version", e.Version),
        ("@" + prefijo + "dispositivo", e.DispositivoId?.ToString()),
        ("@" + prefijo + "usuario", e.UsuarioId?.ToString()),
        ("@" + prefijo + "operacionTexto", e.OperacionId?.ToString()),
        ("@" + prefijo + "epoca", e.Epoca),
        ("@" + prefijo + "secuencia", e.Secuencia),
        ("@" + prefijo + "ocurrioTexto", e.Ocurrio.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)),
        ("@" + prefijo + "datos", e.Datos.GetRawText()),
    ];
}

/// <summary>
/// Latido en el central (<c>POST /latido</c>; SPEC-SYN-002 §7.1 y §9.3). Guarda lo que la sucursal informa y mide el desfase de su reloj; si
/// pasa de <c>syn.reloj.desfase_maximo_segundos</c>, marca y deja bitácora (SC-034, T-d). Responde lo recibido, lo aplicado y lo purgable
/// (0 mientras no haya respaldo verificado del central, T-c). Versiones disponibles desde SYN-05 (IT-503); cambios y órdenes desde SYN-06 (IT-584); licencia, después.
/// </summary>
public sealed class RecibirLatido(
    IConexionOperacion operacion, IReloj reloj, Microsoft.Extensions.Options.IOptions<OpcionesDelEnlace> opciones,
    Microsoft.Extensions.Options.IOptions<OpcionesDeCambiosYOrdenes> cambiosYOrdenes)
{
    public const string AccionDesfase = "desfase_reloj";

    public async Task<ResultadoDelLatido> EjecutarAsync(IdentidadDelEnlace identidad, LatidoDeSucursal latido, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(identidad);
        ArgumentNullException.ThrowIfNull(latido);
        var ahora = reloj.Ahora;
        await EstadoDeLaSucursal.AsegurarAsync(operacion, identidad, ahora, cancelacion);
        var desfase = (int)Math.Round((latido.Reloj - ahora).TotalSeconds, MidpointRounding.AwayFromZero);
        var marca = Math.Abs(desfase) > opciones.Value.DesfaseMaximoSegundos;
        await EpocaDelCentral.AdoptarSiSigueAsync(operacion, identidad, latido.Epoca, ahora, cancelacion);
        return (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);

                // Época (§8.9 punto 2; IT-618): la fila de la sucursal primero, como la recepción y la adopción; un servidor viejo no guarda nada ni recibe
                // órdenes ni cambios.
                _ = await sql.ListarAsync("SELECT epoca FROM syn_estado_sucursal WHERE sucursal_id = @s FOR UPDATE", l => l.GetInt32(0), ct, ("@s", identidad.SucursalId));
                var vigente = await EpocaDelCentral.VigenteAsync(sql, identidad, ct);
                if (latido.Epoca != vigente)
                {
                    return Resultado.Correcto(new ResultadoDelLatido(null, new RechazoDeLote(409, ErroresSincronizacion.LoteDeOtraEpoca(), EpocaVigente: vigente)));
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE syn_estado_sucursal SET ultimo_latido_en = @ahora, ultima_llamada_en = @ahora, version_aplicacion = @version, secuencia_actual = @secuencia, "
                    + "pendientes = @pendientes, disco = @disco, respaldo = @respaldo, desfase_segundos = @desfase, marca_desfase = @marca, actualizado_en = @ahora WHERE sucursal_id = @s",
                    ct, ("@ahora", ahora), ("@version", latido.Version is { Length: <= 40 } v ? v : null), ("@secuencia", latido.SecuenciaActual), ("@pendientes", latido.Pendientes),
                    ("@disco", latido.Disco?.GetRawText()), ("@respaldo", latido.Respaldo?.GetRawText()), ("@desfase", desfase), ("@marca", marca ? 1 : 0), ("@s", identidad.SucursalId));
                if (marca)
                {
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, ReglasDelEnlace.EntidadDeBitacora, identidad.EnlaceId, AccionDesfase, null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["desfaseSegundos"] = desfase, ["relojSucursal"] = latido.Reloj, ["horaCentral"] = ahora }),
                        null, null, null, ct, identidad.EmpresaId, identidad.SucursalId, ahora);
                }

                var estado = (await sql.ListarAsync(
                    "SELECT recibido_hasta, aplicado_hasta, purgable_hasta FROM syn_estado_sucursal WHERE sucursal_id = @s",
                    l => (Recibido: l.GetInt64(0), Aplicado: l.GetInt64(1), Purgable: l.GetInt64(2)), ct, ("@s", identidad.SucursalId)))[0];
                // Versiones (SYN-05, IT-503): lo que la sucursal activó o rechazó, y la última publicada de cada ámbito de su empresa.
                var disponibles = await VersionesDelLatido.RegistrarAsync(sql, identidad, latido, ahora, ct);
                // Versiones en espera (IT-705): después de lo activo y lo rechazado, sin pisarlo.
                await EsperasDelLatido.RegistrarAsync(sql, identidad, latido.EnEspera, ahora, ct);
                // Cambios y órdenes (SYN-06, IT-584): solo los de la sucursal y la empresa del token.
                var (hayCambios, ordenes) = await CambiosYOrdenesDelLatido.LeerAsync(sql, identidad, cambiosYOrdenes.Value.OrdenesPorLatido, ahora, ct);
                return Resultado.Correcto(new ResultadoDelLatido(new RespuestaDeLatido(ahora, estado.Recibido, estado.Aplicado, estado.Purgable, disponibles, hayCambios, ordenes, null), null));
            },
            cancelacion)).Valor;
    }
}

using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Parámetros de la aplicación en el central (SPEC-SYN-002 §8.3; IT-419, D-419-1 y D-419-5). Valores técnicos revisables, no datos del negocio.
/// </summary>
public sealed class OpcionesDeAplicacion
{
    public const string Seccion = "Plataforma:Sincronizacion:Aplicacion";

    /// <summary>Cada cuánto despierta la tarea del central si nadie la avisa (D-419-5: 5 s).</summary>
    public int IntervaloSegundos { get; set; } = 5;

    /// <summary>Sucursales que se aplican a la vez (§8.3 punto 1; D-419-5: 4).</summary>
    public int SucursalesEnParalelo { get; set; } = 4;

    /// <summary><c>syn.aplicacion.horas_en_espera</c>: pasadas, una operación a la que le falta una referencia va a revisión (§8.3 punto 4; 24 h).</summary>
    public int HorasEnEspera { get; set; } = 24;

    /// <summary>Operaciones que se intentan por vuelta y sucursal (D-419-5: 200).</summary>
    public int OperacionesPorVuelta { get; set; } = 200;

    /// <summary>
    /// Tipos de evento informativos, los únicos que la cola de revisión deja descartar (§8.4; D-419-1). DEC-299: los trece de <c>aut.*</c> y
    /// <c>rep.exportacion.*</c> que la sucursal publica y el central no aplica. Son literales a propósito: SYN no importa las constantes de AUT ni REP.
    /// La configuración <c>TiposInformativos</c> agrega a esta lista.
    /// </summary>
    public IList<string> TiposInformativos { get; } =
    [
        "aut.aplicacion.registrada",
        "aut.aplicacion.actualizada",
        "aut.aplicacion.revisada",
        "aut.referencia_cruzada.registrada",
        "aut.referencia_cruzada.actualizada",
        "aut.vinculo.registrado",
        "aut.vinculo.actualizado",
        "aut.numero_alterno.registrado",
        "aut.numero_alterno.actualizado",
        "aut.version.activada",
        "aut.unidad_vehiculo.actualizado",
        "rep.exportacion.solicitada",
        "rep.exportacion.terminada",
    ];

    /// <summary>Si la tarea del central aplica sola. Las pruebas la apagan y llaman las vueltas a mano.</summary>
    public bool AplicacionAutomatica { get; set; } = true;
}

/// <summary>
/// Marca del alcance en el que el central aplica una operación: mientras está activa, la bandeja de salida no escribe nada (§7.2: en el central no
/// hay eco).
/// </summary>
public sealed class AplicacionEnCurso
{
    public bool Activa { get; set; }
}

/// <summary>Aviso a la tarea del central de que llegaron eventos nuevos (la recepción lo da al confirmar un lote).</summary>
public sealed class SenalDeAplicacion : IDisposable
{
    private readonly SemaphoreSlim _senal = new(0, 1);

    public void Avisar()
    {
        if (_senal.CurrentCount == 0)
        {
            try
            {
                _senal.Release();
            }
            catch (SemaphoreFullException)
            {
                // Ya había un aviso pendiente.
            }
        }
    }

    public Task<bool> EsperarAsync(TimeSpan tope, CancellationToken cancelacion) => _senal.WaitAsync(tope, cancelacion);

    public void Dispose() => _senal.Dispose();
}

/// <summary>Estados y motivos de la aplicación y de la cola de revisión (syn/0013).</summary>
public static class ReglasDeAplicacion
{
    public const string Recibido = "recibido";
    public const string Aplicado = "aplicado";
    public const string EnEspera = "enEspera";
    public const string EnRevision = "enRevision";
    public const string Descartado = "descartado";
    public const string Cerrada = "cerrada";

    public const string MotivoFalta = "falta";
    public const string MotivoDetras = "detras";
    public const string MotivoEsperaVencida = "esperaVencida";
    public const string MotivoOtraEmpresa = "otraEmpresa";
    public const string MotivoError = "error";
    public const string MotivoVersion = "version";
    public const string MotivoSinAplicador = "sinAplicador";

    public const string Reintentar = "reintentar";
    public const string Descartar = "descartar";

    public const string EntidadDeBitacora = "revision";
    public const string AlertaIdentidadAjena = "alerta_identidad_ajena";

    /// <summary>Referencia que se reporta cuando el propio sobre no es de la empresa o la sucursal del enlace.</summary>
    public const string ReferenciaDeEvento = "syn.evento";
}

/// <summary>
/// Tope de tamaño de <c>filas</c> (la copia completa de un evento) en el central (IT-680). Valores técnicos, no datos del negocio: 1 MiB es el tope de
/// bytes de un lote completo (SPEC-SYN-002 §12, <c>BytesPorLote</c>), así que un evento sano no lo alcanza solo; 5,000 filas son ese mismo MiB a unos
/// 200 bytes por fila, holgado para el documento más largo de mostrador (cientos de líneas con sus aplicaciones) y cierra la puerta a miles de filas
/// mínimas que pasan por debajo del tope de bytes. Se cuentan las dos cosas: filas (todas las listas de <c>filas</c>) y bytes (UTF-8 del JSON tal
/// como quedó guardado). Justo en el tope se aplica; por encima, la operación entera va a revisión antes de que ningún aplicador escriba.
/// </summary>
public static class TopeDeFilas
{
    /// <summary>Filas como máximo en <c>filas</c> de un evento (suma de todas sus listas).</summary>
    public const int MaximoDeFilas = 5_000;

    /// <summary>Bytes UTF-8 como máximo del JSON de <c>filas</c> de un evento.</summary>
    public const int MaximoDeBytes = 1024 * 1024;

    /// <summary>Código del motivo, en el detalle de la revisión.</summary>
    public const string Codigo = "syn.aplicacion.filas_excede_el_tope";

    /// <summary>El motivo si el <c>filas</c> del cuerpo pasa del tope; nulo si no hay <c>filas</c>, cabe, o el cuerpo no es JSON (eso lo decide el aplicador).</summary>
    public static string? Excede(string datos)
    {
        JsonElement raiz;
        try
        {
            raiz = JsonElement.Parse(datos);
        }
        catch (JsonException)
        {
            return null;
        }

        if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("filas", out var filas))
        {
            return null;
        }

        var bytes = Encoding.UTF8.GetByteCount(filas.GetRawText());
        long cuantas = filas.ValueKind switch
        {
            JsonValueKind.Array => filas.GetArrayLength(),
            JsonValueKind.Object => filas.EnumerateObject().Where(t => t.Value.ValueKind == JsonValueKind.Array).Sum(t => (long)t.Value.GetArrayLength()),
            _ => 0,
        };
        return cuantas > MaximoDeFilas || bytes > MaximoDeBytes
            ? string.Create(CultureInfo.InvariantCulture, $"{Codigo}: {cuantas} filas y {bytes} bytes; el tope es {MaximoDeFilas} filas y {MaximoDeBytes} bytes")
            : null;
    }
}

/// <summary>Resultado de una vuelta de aplicación de una sucursal. <c>Ocupada</c>: otra tarea tiene el candado de la sucursal y esta no hizo nada.</summary>
public sealed record VueltaDeAplicacion(bool Ocupada, int Aplicadas, int Detenidas);

internal sealed record EnlaceDeAplicacion(Guid OrganizacionId, Guid EmpresaId, Guid SucursalId);

/// <summary>Una revisión sin cerrar. <c>Epoca</c> y <c>Primera</c> son las de su primer evento en orden (época, secuencia) (IT-642).</summary>
internal sealed record RevisionAbierta(Guid Id, Guid Operacion, string Estado, string Motivo, int Epoca, long Primera, DateTimeOffset DetenidaEn, HashSet<ReferenciaDeEvento> Claves);

/// <summary>Por qué no se aplicó una operación: el resultado del aplicador (o el que puso SYN) y el motivo de la revisión.</summary>
internal sealed record Desenlace(ResultadoDeAplicacion Resultado, string Motivo);

/// <summary>Los aplicadores y conversores del alcance: busca el aplicador de cada tipo y lleva el cuerpo por la cadena de conversores (§9.2).</summary>
internal sealed class CatalogoDeAplicadores(IEnumerable<IAplicadorDeEvento> aplicadores, IEnumerable<IConversorDeEvento> conversores)
{
    private const int TopeDeConversiones = 100;
    private readonly List<IAplicadorDeEvento> _aplicadores = [.. aplicadores];
    private readonly List<IConversorDeEvento> _conversores = [.. conversores];

    public IAplicadorDeEvento? Aplicador(string tipo) => _aplicadores.FirstOrDefault(a => a.Tipos.Contains(tipo, StringComparer.Ordinal));

    /// <summary>El sobre en una versión que su aplicador sabe aplicar, o el motivo por el que no se puede.</summary>
    public (SobreDeEvento? Sobre, IAplicadorDeEvento? Aplicador, string? Motivo) Preparar(SobreDeEvento sobre)
    {
        var aplicador = Aplicador(sobre.Tipo);
        if (aplicador is null)
        {
            return (null, null, ReglasDeAplicacion.MotivoSinAplicador);
        }

        var actual = sobre;
        for (var paso = 0; !aplicador.Versiones.Contains(actual.Version); paso++)
        {
            var conversor = _conversores.FirstOrDefault(c => c.Tipo == actual.Tipo && c.DeVersion == actual.Version);
            if (conversor is null || paso >= TopeDeConversiones)
            {
                return (null, aplicador, ReglasDeAplicacion.MotivoVersion);
            }

            actual = actual with { Version = actual.Version + 1, Datos = conversor.Convertir(actual.Datos) };
        }

        return (actual, aplicador, null);
    }

    /// <summary>Los documentos o registros que toca la operación: la unión de las claves de sus eventos que se pueden preparar.</summary>
    public HashSet<ReferenciaDeEvento> Claves(IEnumerable<SobreDeEvento> eventos)
    {
        var claves = new HashSet<ReferenciaDeEvento>();
        foreach (var evento in eventos)
        {
            if (Preparar(evento) is { Sobre: { } sobre, Aplicador: { } aplicador })
            {
                claves.UnionWith(aplicador.Claves(sobre));
            }
        }

        return claves;
    }
}

/// <summary>
/// Aplicación en el central de lo recibido de una sucursal (SPEC-SYN-002 §8.3; IT-419). Una sola a la vez por sucursal (candado con nombre,
/// fuera de la transacción); varias sucursales en paralelo. En orden de secuencia, la unidad es la operación (todos los eventos con el mismo
/// <c>operacion_id</c>; sin él, cada evento), en una transacción: cada evento pasa por sus conversores y por el aplicador de su módulo, y al final
/// se marcan aplicados y se mueve <c>aplicado_hasta</c>. Si algo no se aplica, se revierte la operación completa y se registra en la cola:
/// <c>Falta</c> espera (y se reintenta en las vueltas siguientes hasta <c>syn.aplicacion.horas_en_espera</c>), lo demás va a revisión, y
/// <c>OtraEmpresa</c> además alerta. Una operación detenida solo detiene a las posteriores con una clave común. El central copia, no recalcula
/// (§4 principio 6): el cuerpo llega tal cual al aplicador. Una cancelación o una falla de la conexión a media operación no registra nada
/// (D-419-4): se revierte y se repite en la siguiente vuelta.
/// Orden de bloqueos: candado de la sucursal → <c>syn_estado_sucursal</c> (el mismo primero que la recepción) → eventos de la operación → filas del
/// módulo → <c>syn_revision</c>.
/// </summary>
public sealed class AplicarPendientes(
    IConexionOperacion operacion, ICandadoPorClave candado, IServiceScopeFactory alcances, IReloj reloj, IGeneradorIdentificador identificadores,
    IOptions<OpcionesDeAplicacion> opciones)
{
    public const string Candado = "syn.aplicacion";

    private const string ColumnasDeEvento =
        "id, tipo, version_tipo, organizacion_id, empresa_id, sucursal_id, dispositivo_id, usuario_id, operacion_id, epoca, secuencia, ocurrio_en, CAST(cuerpo AS CHAR)";

    public Task<VueltaDeAplicacion> EjecutarAsync(Guid sucursalId, CancellationToken cancelacion) =>
        EnExclusivaAsync(sucursalId, ct => VueltaAsync(sucursalId, ct), new VueltaDeAplicacion(true, 0, 0), cancelacion);

    internal Task<T> EnExclusivaAsync<T>(Guid sucursalId, Func<CancellationToken, Task<T>> trabajo, T siOcupado, CancellationToken cancelacion) =>
        candado.EnExclusivaAsync(Candado, sucursalId.ToString(), trabajo, siOcupado, cancelacion);

    /// <summary>Una vuelta sobre la sucursal; quien llama ya tiene su candado.</summary>
    internal async Task<VueltaDeAplicacion> VueltaAsync(Guid sucursalId, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        if (await LeerEnlaceAsync(sql, sucursalId, ct) is not { } enlace)
        {
            return new VueltaDeAplicacion(false, 0, 0);
        }

        var abiertas = await LeerAbiertasAsync(sql, sucursalId, ct);
        var unidades = await UnidadesDeLaVueltaAsync(sql, sucursalId, Math.Max(opciones.Value.OperacionesPorVuelta, 1), ct);

        await using var alcance = alcances.CreateAsyncScope();
        var catalogo = Catalogo(alcance.ServiceProvider);
        int aplicadas = 0, detenidas = 0;
        foreach (var clave in unidades)
        {
            var eventos = await LeerEventosAsync(sql, sucursalId, clave, [ReglasDeAplicacion.Recibido, ReglasDeAplicacion.EnEspera], false, ct);
            if (eventos.Count == 0)
            {
                continue;
            }

            var claves = catalogo.Claves(eventos);
            _ = abiertas.TryGetValue(clave, out var propia);
            if (Bloqueo(abiertas, clave, eventos[0].Epoca, eventos[0].Secuencia, claves) is { } bloqueo)
            {
                if (propia is null)
                {
                    abiertas[clave] = await RegistrarAsync(
                        enlace, clave, eventos, new Desenlace(ResultadoDeAplicacion.Error("detrás de otra operación detenida"), ReglasDeAplicacion.MotivoDetras), bloqueo.Id,
                        claves, 0, null, ct);
                    detenidas++;
                }

                continue;
            }

            if (await IntentarAsync(enlace, clave, [ReglasDeAplicacion.Recibido, ReglasDeAplicacion.EnEspera], null, ct) is not { } desenlace)
            {
                _ = abiertas.Remove(clave);
                aplicadas++;
                continue;
            }

            // Solo vence quien ya esperaba por una falta: la que esperaba detrás de otra empieza a contar ahora (RegistrarAsync).
            if (desenlace.Motivo == ReglasDeAplicacion.MotivoFalta && propia is { Motivo: ReglasDeAplicacion.MotivoFalta }
                && reloj.Ahora - propia.DetenidaEn >= TimeSpan.FromHours(opciones.Value.HorasEnEspera))
            {
                desenlace = desenlace with { Motivo = ReglasDeAplicacion.MotivoEsperaVencida };
            }

            abiertas[clave] = await RegistrarAsync(enlace, clave, eventos, desenlace, null, claves, 1, null, ct);
            detenidas++;
        }

        return new VueltaDeAplicacion(false, aplicadas, detenidas);
    }

    /// <summary>
    /// Las operaciones de la vuelta, en orden de época y secuencia (IT-618: lo que quedó sin aplicar de una época anterior va antes que la nueva): las que esperan (las más antiguas primero) sin pasar de tres cuartos del tope, y las nuevas
    /// en el resto; así una cola larga de espera no deja fuera para siempre a lo que llega después. Con tope 1, solo una (la más antigua).
    /// </summary>
    internal static async Task<IReadOnlyList<Guid>> UnidadesDeLaVueltaAsync(ComandosSql sql, Guid sucursalId, int tope, CancellationToken ct)
    {
        const string Consulta =
            "SELECT COALESCE(operacion_id, id), MIN(secuencia), MIN(epoca) FROM syn_bandeja_entrada WHERE sucursal_id = @s AND estado IN (@recibido, @espera) "
            + "GROUP BY COALESCE(operacion_id, id) HAVING SUM(estado = @espera) {0} 0 ORDER BY MIN(epoca), MIN(secuencia) LIMIT @n";
        var reservadas = tope >= 2 ? Math.Max(1, tope / 4) : 0;
        var enEspera = await sql.ListarAsync(
            string.Format(CultureInfo.InvariantCulture, Consulta, ">"), l => (Clave: l.GetGuid(0), Primera: l.GetInt64(1), Epoca: l.GetInt32(2)), ct,
            ("@s", sucursalId), ("@recibido", ReglasDeAplicacion.Recibido), ("@espera", ReglasDeAplicacion.EnEspera), ("@n", tope - reservadas));
        var nuevas = tope - enEspera.Count <= 0
            ? []
            : await sql.ListarAsync(
                string.Format(CultureInfo.InvariantCulture, Consulta, "="), l => (Clave: l.GetGuid(0), Primera: l.GetInt64(1), Epoca: l.GetInt32(2)), ct,
                ("@s", sucursalId), ("@recibido", ReglasDeAplicacion.Recibido), ("@espera", ReglasDeAplicacion.EnEspera), ("@n", tope - enEspera.Count));
        return [.. enEspera.Concat(nuevas).OrderBy(u => u.Epoca).ThenBy(u => u.Primera).Select(u => u.Clave)];
    }

    /// <summary>
    /// La revisión abierta más antigua que toca algo de la operación y empieza antes que ella (§8.3 punto 5). El orden es (época, secuencia): la época
    /// nueva vuelve a empezar en 1 (§8.9, IT-642). <paramref name="epoca"/> y <paramref name="primera"/> son las del primer evento de la operación.
    /// </summary>
    internal static RevisionAbierta? Bloqueo(IReadOnlyDictionary<Guid, RevisionAbierta> abiertas, Guid clave, int epoca, long primera, HashSet<ReferenciaDeEvento> claves) =>
        abiertas.Values
            .Where(r => r.Operacion != clave && (r.Epoca < epoca || (r.Epoca == epoca && r.Primera < primera)) && r.Claves.Overlaps(claves))
            .OrderBy(r => r.Epoca).ThenBy(r => r.Primera).FirstOrDefault();

    internal static CatalogoDeAplicadores Catalogo(IServiceProvider proveedor) =>
        new(proveedor.GetServices<IAplicadorDeEvento>(), proveedor.GetServices<IConversorDeEvento>());

    internal static Task<EnlaceDeAplicacion?> LeerEnlaceAsync(ComandosSql sql, Guid sucursalId, CancellationToken ct) =>
        sql.PrimeroAsync(
            "SELECT organizacion_id, empresa_id FROM syn_sucursal_enlace WHERE sucursal_vigente = @s",
            l => new EnlaceDeAplicacion(l.GetGuid(0), l.GetGuid(1), sucursalId), ct, ("@s", sucursalId));

    /// <summary>Bloquea la fila de la sucursal en <c>syn_estado_sucursal</c> (primer bloqueo, como en la recepción) y devuelve su época.</summary>
    internal static async Task<int> BloquearEstadoAsync(ComandosSql sql, Guid sucursalId, CancellationToken ct)
    {
        var filas = await sql.ListarAsync("SELECT epoca FROM syn_estado_sucursal WHERE sucursal_id = @s FOR UPDATE", l => l.GetInt32(0), ct, ("@s", sucursalId));
        return filas.Count > 0 ? filas[0] : 1;
    }

    internal static async Task<Dictionary<Guid, RevisionAbierta>> LeerAbiertasAsync(ComandosSql sql, Guid sucursalId, CancellationToken ct)
    {
        var revisiones = (await sql.ListarAsync(
            // La época sale de los eventos de la operación en ESTA sucursal (sin columna nueva, D1); con eventos en dos épocas, la menor (D2).
            "SELECT r.id, r.operacion_id, r.estado, r.motivo, r.primera_secuencia, r.detenida_en, "
            + "COALESCE((SELECT MIN(b.epoca) FROM syn_bandeja_entrada b WHERE b.sucursal_id = r.sucursal_id "
            + "AND (b.operacion_id = r.operacion_id OR (b.operacion_id IS NULL AND b.id = r.operacion_id))), 1) "
            + "FROM syn_revision r WHERE r.sucursal_id = @s AND r.estado <> @cerrada",
            l => new RevisionAbierta(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), Convert.ToInt32(l.GetValue(6), CultureInfo.InvariantCulture), l.GetInt64(4), Utc(l.GetDateTime(5)), []),
            ct, ("@s", sucursalId), ("@cerrada", ReglasDeAplicacion.Cerrada))).ToDictionary(r => r.Id);
        foreach (var (revision, tipo, id) in await sql.ListarAsync(
                     "SELECT c.revision_id, c.tipo, c.clave_id FROM syn_revision_clave c JOIN syn_revision r ON r.id = c.revision_id "
                     + "WHERE c.sucursal_id = @s AND r.estado <> @cerrada",
                     l => (l.GetGuid(0), l.GetString(1), l.GetGuid(2)), ct, ("@s", sucursalId), ("@cerrada", ReglasDeAplicacion.Cerrada)))
        {
            if (revisiones.TryGetValue(revision, out var abierta))
            {
                _ = abierta.Claves.Add(new ReferenciaDeEvento(tipo, id));
            }
        }

        return revisiones.Values.ToDictionary(r => r.Operacion);
    }

    internal static async Task<IReadOnlyList<SobreDeEvento>> LeerEventosAsync(
        ComandosSql sql, Guid sucursalId, Guid clave, IReadOnlyList<string> estados, bool bloquear, CancellationToken ct)
    {
        var parametros = new List<(string, object?)> { ("@s", sucursalId), ("@k", clave) };
        parametros.AddRange(estados.Select((e, i) => ("@e" + i.ToString(CultureInfo.InvariantCulture), (object?)e)));
        // IT-796: el orden se resuelve con una consulta ANGOSTA (id, época, secuencia: ~30 B por fila); ordenar filas con el cuerpo JSON (hasta 1 MiB)
        // agotaba la memoria de ordenación de MySQL (Out of sort memory) con el valor por omisión. El bloqueo FOR UPDATE queda en esta consulta.
        var claves = await sql.ListarAsync(
            "SELECT id, epoca, secuencia FROM syn_bandeja_entrada WHERE sucursal_id = @s AND (operacion_id = @k OR (operacion_id IS NULL AND id = @k)) "
            + "AND estado IN (" + string.Join(", ", estados.Select((_, i) => "@e" + i.ToString(CultureInfo.InvariantCulture))) + ") ORDER BY epoca, secuencia"
            + (bloquear ? " FOR UPDATE" : string.Empty),
            l => l.GetGuid(0), ct, [.. parametros]);
        var porId = new Dictionary<Guid, SobreDeEvento>(claves.Count);
        const int Lote = 100;
        for (var desde = 0; desde < claves.Count; desde += Lote)
        {
            var ids = claves.Skip(desde).Take(Lote).ToList();
            var marcas = ids.Select((_, i) => "@i" + i.ToString(CultureInfo.InvariantCulture)).ToList();
            var leidos = await sql.ListarAsync(
                $"SELECT {ColumnasDeEvento} FROM syn_bandeja_entrada WHERE sucursal_id = @s AND id IN ({string.Join(", ", marcas)})",
                l => new SobreDeEvento(
                    l.GetGuid(0), l.GetString(1), l.GetInt32(2), l.GetGuid(3), l.GetGuid(4), l.GetGuid(5), l.IsDBNull(6) ? null : l.GetGuid(6),
                    l.IsDBNull(7) ? null : l.GetGuid(7), clave, l.GetInt32(9), l.GetInt64(10), Utc(l.GetDateTime(11)), l.GetString(12)),
                ct, [("@s", sucursalId), .. ids.Select((id, i) => (marcas[i], (object?)id))]);
            foreach (var evento in leidos)
            {
                porId[evento.Id] = evento;
            }
        }

        // El orden lo da la lista de claves, no el SQL; una fila que desapareció entre las dos lecturas se omite.
        return [.. claves.Where(porId.ContainsKey).Select(id => porId[id])];
    }

    /// <summary>
    /// Intenta aplicar la operación completa en una transacción propia, en un alcance nuevo marcado «aplicando» (sin eco). Devuelve nulo si se
    /// aplicó (o ya no había nada que aplicar); si no, por qué no, y la transacción quedó revertida. <paramref name="alConfirmar"/> corre dentro de
    /// la misma transacción, solo si se aplicó (la bitácora de quien la reintentó).
    /// </summary>
    internal async Task<Desenlace?> IntentarAsync(
        EnlaceDeAplicacion enlace, Guid clave, IReadOnlyList<string> estados, Func<IConexionOperacion, CancellationToken, Task>? alConfirmar, CancellationToken cancelacion)
    {
        await using var alcance = alcances.CreateAsyncScope();
        var proveedor = alcance.ServiceProvider;
        proveedor.GetRequiredService<AplicacionEnCurso>().Activa = true;
        var conexion = proveedor.GetRequiredService<IConexionOperacion>();
        var catalogo = Catalogo(proveedor);
        Desenlace? desenlace = null;
        _ = await ReintentoDeOperacion.EjecutarAsync(
            conexion, "syn.aplicacion",
            (_, c) => conexion.EjecutarAsync(
                async ct =>
                {
                    desenlace = null;
                    var sql = new ComandosSql(conexion);
                    var ahora = reloj.Ahora;
                    var epoca = await BloquearEstadoAsync(sql, enlace.SucursalId, ct);
                    var eventos = await LeerEventosAsync(sql, enlace.SucursalId, clave, estados, true, ct);
                    if (eventos.Count == 0)
                    {
                        return Resultado.Correcto();
                    }

                    // IT-680: el tope de `filas` se revisa en TODOS los eventos antes de aplicar el primero: nada queda a medias.
                    foreach (var evento in eventos)
                    {
                        if (TopeDeFilas.Excede(evento.Datos) is { } excede)
                        {
                            desenlace = new Desenlace(new ResultadoDeAplicacion(TipoDeAplicacion.Error, new ReferenciaDeEvento(ReglasDeAplicacion.ReferenciaDeEvento, evento.Id), excede), ReglasDeAplicacion.MotivoError);
                            return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                        }
                    }

                    foreach (var evento in eventos)
                    {
                        desenlace = await AplicarEventoAsync(conexion, catalogo, enlace, evento, ct);
                        if (desenlace is not null)
                        {
                            return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                        }
                    }

                    var ids = eventos.Select((e, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)e.Id)).ToList();
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_bandeja_entrada SET estado = @aplicado, aplicado_en = @ahora WHERE sucursal_id = @s AND id IN (" + string.Join(", ", ids.Select(i => i.Item1)) + ")",
                        ct, [("@aplicado", ReglasDeAplicacion.Aplicado), ("@ahora", ahora), ("@s", enlace.SucursalId), .. ids]);
                    await CerrarAsync(sql, enlace.SucursalId, clave, "aplicada", null, null, ahora, ct);
                    await AvanzarAplicadoHastaAsync(sql, enlace.SucursalId, epoca, ahora, ct);
                    if (alConfirmar is not null)
                    {
                        await alConfirmar(conexion, ct);
                    }

                    return Resultado.Correcto();
                },
                c),
            null, cancelacion);
        return desenlace;
    }

    private static async Task<Desenlace?> AplicarEventoAsync(
        IConexionOperacion conexion, CatalogoDeAplicadores catalogo, EnlaceDeAplicacion enlace, SobreDeEvento evento, CancellationToken ct)
    {
        // §8.3 punto 6 y BR-CORE-001/002: el sobre mismo debe ser de la organización, la empresa y la sucursal del enlace.
        if (evento.OrganizacionId != enlace.OrganizacionId || evento.EmpresaId != enlace.EmpresaId || evento.SucursalId != enlace.SucursalId)
        {
            return new Desenlace(ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(ReglasDeAplicacion.ReferenciaDeEvento, evento.Id)), ReglasDeAplicacion.MotivoOtraEmpresa);
        }

        var (sobre, aplicador, motivo) = catalogo.Preparar(evento);
        if (sobre is null || aplicador is null)
        {
            return new Desenlace(ResultadoDeAplicacion.Error(motivo == ReglasDeAplicacion.MotivoVersion ? "sin conversor de versión" : "sin aplicador del tipo"), motivo!);
        }

        ResultadoDeAplicacion resultado;
        try
        {
            resultado = await aplicador.AplicarAsync(sobre, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !ErroresDeBloqueo.Es(ex) && conexion.Conexion.State == ConnectionState.Open && ex is not DbException { IsTransient: true })
        {
            // Una excepción del aplicador es un error de la operación (§8.3 punto 4); el detalle no lleva el mensaje, que podría citar datos del negocio.
            resultado = ResultadoDeAplicacion.Error(ex.GetType().Name);
        }

        return resultado.Tipo switch
        {
            TipoDeAplicacion.Aplicado => null,
            TipoDeAplicacion.Falta => new Desenlace(resultado, ReglasDeAplicacion.MotivoFalta),
            TipoDeAplicacion.OtraEmpresa => new Desenlace(resultado, ReglasDeAplicacion.MotivoOtraEmpresa),
            _ => new Desenlace(resultado, ReglasDeAplicacion.MotivoError),
        };
    }

    /// <summary>
    /// Registra (o actualiza) la operación detenida en la cola, con sus claves, y pone sus eventos en <c>enEspera</c> o <c>enRevision</c>. Con
    /// <c>OtraEmpresa</c>, alerta (SC-034, T-d): bitácora con tipo propio y marca en <c>syn_estado_sucursal</c>. <paramref name="enLaMisma"/> corre en la
    /// misma transacción (la bitácora de quien la reintentó).
    /// </summary>
    internal async Task<RevisionAbierta> RegistrarAsync(
        EnlaceDeAplicacion enlace, Guid clave, IReadOnlyList<SobreDeEvento> eventos, Desenlace desenlace, Guid? detrasDe, HashSet<ReferenciaDeEvento> claves, int intentos,
        Func<IConexionOperacion, Guid, CancellationToken, Task>? enLaMisma, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var ahora = reloj.Ahora;
                var estado = desenlace.Motivo is ReglasDeAplicacion.MotivoFalta or ReglasDeAplicacion.MotivoDetras ? ReglasDeAplicacion.EnEspera : ReglasDeAplicacion.EnRevision;
                _ = await BloquearEstadoAsync(sql, enlace.SucursalId, ct);
                var existente = (await sql.ListarAsync(
                    "SELECT id, detenida_en, motivo FROM syn_revision WHERE sucursal_id = @s AND operacion_id = @k FOR UPDATE",
                    l => (Id: l.GetGuid(0), DetenidaEn: Utc(l.GetDateTime(1)), Motivo: l.GetString(2)), ct, ("@s", enlace.SucursalId), ("@k", clave))).ToList();
                var referencia = desenlace.Resultado.Referencia;
                var detalle = desenlace.Resultado.Detalle is { Length: > 400 } largo ? largo[..400] : desenlace.Resultado.Detalle;
                Guid id;
                DateTimeOffset detenidaEn;
                if (existente.Count == 0)
                {
                    id = identificadores.Nuevo();
                    detenidaEn = ahora;
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO syn_revision (id, empresa_id, sucursal_id, operacion_id, primera_secuencia, ultima_secuencia, estado, motivo, referencia_tipo, referencia_id, "
                        + "detalle, detras_de, intentos, detenida_en, actualizado_en) VALUES (@id, @e, @s, @k, @primera, @ultima, @estado, @motivo, @rt, @ri, @detalle, @detras, "
                        + "@intentos, @ahora, @ahora)",
                        ct, ("@id", id), ("@e", enlace.EmpresaId), ("@s", enlace.SucursalId), ("@k", clave), ("@primera", eventos[0].Secuencia), ("@ultima", eventos[^1].Secuencia),
                        ("@estado", estado), ("@motivo", desenlace.Motivo), ("@rt", referencia?.Tipo), ("@ri", referencia?.Id), ("@detalle", detalle), ("@detras", detrasDe),
                        ("@intentos", intentos), ("@ahora", ahora));
                }
                else
                {
                    (id, detenidaEn, var motivoAnterior) = existente[0];

                    // La espera por una falta se cuenta desde que empieza a faltar, no desde que esperaba por otra causa (§8.3 punto 4).
                    if (desenlace.Motivo == ReglasDeAplicacion.MotivoFalta && motivoAnterior != ReglasDeAplicacion.MotivoFalta)
                    {
                        detenidaEn = ahora;
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_revision SET estado = @estado, motivo = @motivo, referencia_tipo = @rt, referencia_id = @ri, detalle = @detalle, detras_de = @detras, "
                        + "intentos = intentos + @intentos, detenida_en = @detenida, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND sucursal_id = @s",
                        ct, ("@detenida", detenidaEn), ("@estado", estado), ("@motivo", desenlace.Motivo), ("@rt", referencia?.Tipo), ("@ri", referencia?.Id), ("@detalle", detalle), ("@detras", detrasDe),
                        ("@intentos", intentos), ("@ahora", ahora), ("@id", id), ("@s", enlace.SucursalId));
                }

                _ = await sql.EjecutarAsync("DELETE FROM syn_revision_clave WHERE revision_id = @id AND sucursal_id = @s", ct, ("@id", id), ("@s", enlace.SucursalId));
                foreach (var grupo in claves.Chunk(100))
                {
                    var valores = grupo.Select((_, i) => $"(@id, @s, @t{i.ToString(CultureInfo.InvariantCulture)}, @c{i.ToString(CultureInfo.InvariantCulture)})");
                    var parametros = new List<(string, object?)> { ("@id", id), ("@s", enlace.SucursalId) };
                    for (var i = 0; i < grupo.Length; i++)
                    {
                        parametros.Add(("@t" + i.ToString(CultureInfo.InvariantCulture), grupo[i].Tipo));
                        parametros.Add(("@c" + i.ToString(CultureInfo.InvariantCulture), grupo[i].Id));
                    }

                    _ = await sql.EjecutarAsync("INSERT INTO syn_revision_clave (revision_id, sucursal_id, tipo, clave_id) VALUES " + string.Join(", ", valores), ct, [.. parametros]);
                }

                var ids = eventos.Select((e, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)e.Id)).ToList();
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_bandeja_entrada SET estado = @estado WHERE sucursal_id = @s AND estado IN (@recibido, @espera, @revision) AND id IN ("
                    + string.Join(", ", ids.Select(i => i.Item1)) + ")",
                    ct, [("@estado", estado), ("@s", enlace.SucursalId), ("@recibido", ReglasDeAplicacion.Recibido), ("@espera", ReglasDeAplicacion.EnEspera),
                        ("@revision", ReglasDeAplicacion.EnRevision), .. ids]);
                if (desenlace.Motivo == ReglasDeAplicacion.MotivoOtraEmpresa)
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_estado_sucursal SET alerta = @alerta, alerta_en = @ahora, actualizado_en = @ahora WHERE sucursal_id = @s",
                        ct, ("@alerta", ReglasDeAplicacion.AlertaIdentidadAjena), ("@ahora", ahora), ("@s", enlace.SucursalId));
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, ReglasDeAplicacion.EntidadDeBitacora, id, ReglasDeAplicacion.AlertaIdentidadAjena, null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                        {
                            ["operacionId"] = clave,
                            ["primeraSecuencia"] = eventos[0].Secuencia,
                            ["referenciaTipo"] = referencia?.Tipo,
                            ["referenciaId"] = referencia?.Id,
                        }),
                        null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);
                }

                if (enLaMisma is not null)
                {
                    await enLaMisma(operacion, id, ct);
                }

                return Resultado.Correcto(new RevisionAbierta(id, clave, estado, desenlace.Motivo, eventos[0].Epoca, eventos[0].Secuencia, detenidaEn, claves));
            },
            cancelacion)).Valor;

    /// <summary>Cierra la revisión de la operación, si la hay, y borra sus claves.</summary>
    internal static async Task CerrarAsync(ComandosSql sql, Guid sucursalId, Guid clave, string resolucion, Guid? usuario, string? nota, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "DELETE FROM syn_revision_clave WHERE sucursal_id = @s AND revision_id IN (SELECT id FROM syn_revision WHERE sucursal_id = @s AND operacion_id = @k)",
            ct, ("@s", sucursalId), ("@k", clave));
        _ = await sql.EjecutarAsync(
            "UPDATE syn_revision SET estado = @cerrada, resolucion = @resolucion, resuelto_por = @usuario, resuelto_en = @ahora, nota = @nota, actualizado_en = @ahora, "
            + "version = version + 1 WHERE sucursal_id = @s AND operacion_id = @k AND estado <> @cerrada",
            ct, ("@cerrada", ReglasDeAplicacion.Cerrada), ("@resolucion", resolucion), ("@usuario", usuario), ("@ahora", ahora), ("@nota", nota), ("@s", sucursalId), ("@k", clave));
    }

    /// <summary><c>aplicado_hasta</c> = la mayor secuencia tal que todo lo anterior está aplicado o descartado (sin hueco; §7.1).</summary>
    internal static Task<int> AvanzarAplicadoHastaAsync(ComandosSql sql, Guid sucursalId, int epoca, DateTimeOffset ahora, CancellationToken ct) =>
        sql.EjecutarAsync(
            "UPDATE syn_estado_sucursal SET aplicado_hasta = COALESCE((SELECT MIN(b.secuencia) - 1 FROM syn_bandeja_entrada b WHERE b.sucursal_id = @s AND b.epoca = @ep "
            + "AND b.estado NOT IN (@aplicado, @descartado)), recibido_hasta), actualizado_en = @ahora WHERE sucursal_id = @s",
            ct, ("@s", sucursalId), ("@ep", epoca), ("@aplicado", ReglasDeAplicacion.Aplicado), ("@descartado", ReglasDeAplicacion.Descartado), ("@ahora", ahora));

    internal static DateTimeOffset Utc(DateTime valor) => new(DateTime.SpecifyKind(valor, DateTimeKind.Utc));
}

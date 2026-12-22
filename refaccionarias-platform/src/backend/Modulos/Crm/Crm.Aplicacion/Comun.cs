using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>Una persona (usuario o contacto) o un tercero en una respuesta: identificador y nombre.</summary>
public sealed record PersonaDto(Guid Id, string Nombre);

public sealed record RelacionadoDto(string Tipo, Guid Id, string Folio);

public sealed record InteraccionDto(
    Guid Id, PersonaDto Tercero, PersonaDto? Contacto, string Tipo, DateTimeOffset Momento, string Resumen, PersonaDto Autor, RelacionadoDto? Relacionado, DateTimeOffset CreadaEn);

public sealed record TareaDto(
    Guid Id, PersonaDto Tercero, string Asunto, PersonaDto Responsable, DateOnly FechaCompromiso, string Estado, string? Vencimiento, string? Resultado, DateTimeOffset? CerradaEn,
    PersonaDto? CerradaPor, string Origen, RelacionadoDto? Relacionado, PersonaDto? CreadaPor, DateTimeOffset CreadaEn, int Version);

/// <summary>La fila de <c>crm_interaccion</c> tal como está guardada. También es la foto completa del evento (DEC-139).</summary>
public sealed record FilaDeInteraccion(
    Guid Id, Guid EmpresaId, Guid SucursalId, Guid TerceroId, Guid? ContactoId, string Tipo, DateTimeOffset Momento, string Resumen, string? RelacionadoTipo, Guid? RelacionadoId,
    string? RelacionadoFolio, DateTimeOffset CreadoEn, Guid CreadoPor, Guid? DispositivoId);

/// <summary>La fila de <c>crm_tarea</c> tal como está guardada. También es la foto completa del evento (DEC-139).</summary>
public sealed record FilaDeTarea(
    Guid Id, Guid EmpresaId, Guid SucursalId, Guid TerceroId, string Asunto, Guid ResponsableId, DateOnly FechaCompromiso, string Estado, string? Resultado, DateTimeOffset? CerradaEn,
    Guid? CerradaPor, string Origen, string? OrigenClave, string? RelacionadoTipo, Guid? RelacionadoId, string? RelacionadoFolio, DateOnly? VencidaAvisadaPara, DateTimeOffset CreadoEn,
    Guid? CreadoPor, Guid? DispositivoId, DateTimeOffset? ActualizadoEn, Guid? ActualizadoPor, int Version);

internal static class Utiles
{
    public static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    public static T? Primero<T>(IReadOnlyList<T> lista)
        where T : class => lista.Count > 0 ? lista[0] : null;

    public static DateTime Dia(DateOnly fecha) => fecha.ToDateTime(TimeOnly.MinValue);

    public static string ListaDeParametros(string prefijo, int cuantos) => string.Join(", ", Enumerable.Range(0, cuantos).Select(i => prefijo + i));

    public static (string, object?)[] Parametros<T>(string prefijo, IEnumerable<T> valores) => [.. valores.Select((v, i) => (prefijo + i, (object?)v))];

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];

    /// <summary>Parámetros de origen: <c>@ahora</c>, <c>@u</c> (usuario) y <c>@dsp</c> (terminal; nulo si la sesión no tiene).</summary>
    public static (string, object?)[] Origen(SesionActual sesion, DateTimeOffset ahora) =>
        [("@ahora", Truncar(ahora)), ("@u", sesion.UsuarioId), ("@dsp", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId)];

    public static DateOnly DiaDe(DbDataReader l, int i) => DateOnly.FromDateTime(l.GetDateTime(i));

    public static DateOnly? DiaONulo(DbDataReader l, int i) => l.IsDBNull(i) ? null : DateOnly.FromDateTime(l.GetDateTime(i));

    public static string? TextoONulo(DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    public static Guid? GuidONulo(DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static DateTimeOffset Fecha(DbDataReader l, int i) => new(DateTime.SpecifyKind(l.GetDateTime(i), DateTimeKind.Utc));

    public static DateTimeOffset? FechaONula(DbDataReader l, int i) => l.IsDBNull(i) ? null : Fecha(l, i);

    public const string ColumnasDeTarea =
        "id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, estado, resultado, cerrada_en, cerrada_por, origen, origen_clave, relacionado_tipo, relacionado_id, "
        + "relacionado_folio, vencida_avisada_para, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version";

    public static FilaDeTarea LeerTarea(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), l.GetGuid(5), DiaDe(l, 6), l.GetString(7), TextoONulo(l, 8), FechaONula(l, 9), GuidONulo(l, 10), l.GetString(11),
        TextoONulo(l, 12), TextoONulo(l, 13), GuidONulo(l, 14), TextoONulo(l, 15), DiaONulo(l, 16), Fecha(l, 17), GuidONulo(l, 18), GuidONulo(l, 19), FechaONula(l, 20), GuidONulo(l, 21), l.GetInt32(22));

    public const string ColumnasDeInteraccion =
        "id, empresa_id, sucursal_id, tercero_id, contacto_id, tipo, momento, resumen, relacionado_tipo, relacionado_id, relacionado_folio, creado_en, creado_por, dispositivo_id";

    public static FilaDeInteraccion LeerInteraccion(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), GuidONulo(l, 4), l.GetString(5), Fecha(l, 6), l.GetString(7), TextoONulo(l, 8), GuidONulo(l, 9), TextoONulo(l, 10),
        Fecha(l, 11), l.GetGuid(12), GuidONulo(l, 13));

    public static RelacionadoDto? Relacionado(string? tipo, Guid? id, string? folio) => tipo is null || id is null || folio is null ? null : new RelacionadoDto(tipo, id.Value, folio);
}

/// <summary>
/// Escribe lo que toda operación de CRM deja: la bitácora con el valor anterior y el nuevo (BR-CORE-003) y el evento en la bandeja de salida, ambos en la transacción de la
/// operación (regla dura 11). <b>Nunca lleva el texto</b> de <c>resumen</c>, <c>asunto</c> ni <c>resultado</c> (SPEC-CRM-001 §6.1 punto 7, NFR-PRO-01): la bitácora la lee otra gente y no se borra.
/// </summary>
public sealed class RegistroDeCrm(ComandosSql sql, IBitacora bitacora, IEventos eventos, IReloj reloj)
{
    public const int VersionDeEvento = 1;

    public Task BitacoraAsync(string entidad, Guid id, string accion, IReadOnlyDictionary<string, object?>? anteriores, IReadOnlyDictionary<string, object?>? nuevos, CancellationToken cancelacion) =>
        bitacora.RegistrarAsync(new EntradaDeBitacora(entidad, id, accion, anteriores, nuevos), cancelacion);

    /// <summary>El cuerpo de un evento: la foto completa de la fila en camelCase y, si cambió, la <c>versionAnterior</c> (DEC-139).</summary>
    public static string Cuerpo(object foto, int? versionAnterior) => CuerpoComoObjeto(foto, versionAnterior).ToJsonString(RespuestasApi.OpcionesJson);

    private static JsonObject CuerpoComoObjeto(object foto, int? versionAnterior)
    {
        var cuerpo = JsonSerializer.SerializeToNode(foto, RespuestasApi.OpcionesJson)!.AsObject();
        if (versionAnterior is not null)
        {
            cuerpo["versionAnterior"] = JsonValue.Create(versionAnterior.Value);
        }

        return cuerpo;
    }

    /// <summary>
    /// Publica el evento con el campo opcional <c>filas</c> (SPEC-SYN-002 §7.3; IT-753): la fila que cambió, tal como quedó en la transacción, para que el central la copie sin
    /// recalcular (<see cref="Sincronizacion.TablasDeCrmReplicadas"/>). Sin subir la versión del evento ni cambiar los campos de siempre.
    /// </summary>
    public async Task EventoAsync(Guid empresaId, Guid sucursalId, string tipo, object foto, int? versionAnterior, CancellationToken cancelacion)
    {
        var cuerpo = CuerpoComoObjeto(foto, versionAnterior);
        if (Sincronizacion.TablasDeCrmReplicadas.TiposConFilas.Contains(tipo, StringComparer.Ordinal))
        {
            cuerpo["filas"] = await Sincronizacion.TablasDeCrmReplicadas.LeerAsync(sql, empresaId, tipo, JsonElement.Parse(cuerpo.ToJsonString()), cancelacion);
        }

        _ = await eventos.PublicarAsync(new EventoNuevo(empresaId, sucursalId, tipo, VersionDeEvento, cuerpo.ToJsonString(RespuestasApi.OpcionesJson), reloj.Ahora), cancelacion);
    }
}

/// <summary>Nombres de usuarios y de terceros para las respuestas, siempre por contrato de su módulo (nunca por sus tablas).</summary>
internal sealed class Nombres(IUsuarios usuarios, ITerceros terceros)
{
    private readonly Dictionary<Guid, string> _usuarios = [];
    private readonly Dictionary<Guid, string> _terceros = [];

    public async Task CargarAsync(Guid empresaId, IEnumerable<Guid?> usuarioIds, IEnumerable<Guid> terceroIds, CancellationToken cancelacion)
    {
        var u = usuarioIds.Where(i => i is not null).Select(i => i!.Value).Where(i => !_usuarios.ContainsKey(i)).Distinct().ToList();
        if (u.Count > 0)
        {
            foreach (var (id, resumen) in await usuarios.ObtenerAsync(u, cancelacion))
            {
                _usuarios[id] = resumen.Nombre;
            }
        }

        var t = terceroIds.Where(i => !_terceros.ContainsKey(i)).Distinct().ToList();
        if (t.Count > 0)
        {
            foreach (var (id, nombre) in await terceros.NombresAsync(empresaId, t, cancelacion))
            {
                _terceros[id] = nombre;
            }
        }
    }

    public PersonaDto Usuario(Guid id) => new(id, _usuarios.GetValueOrDefault(id, string.Empty));

    public PersonaDto? UsuarioONulo(Guid? id) => id is null ? null : Usuario(id.Value);

    public PersonaDto Tercero(Guid id) => new(id, _terceros.GetValueOrDefault(id, string.Empty));

    public TareaDto Tarea(FilaDeTarea f, DateOnly hoy, int diasPorVencer) => new(
        f.Id, Tercero(f.TerceroId), f.Asunto, Usuario(f.ResponsableId), f.FechaCompromiso, f.Estado, ReglasDeSeguimiento.Vencimiento(f.Estado, f.FechaCompromiso, hoy, diasPorVencer), f.Resultado,
        f.CerradaEn, UsuarioONulo(f.CerradaPor), f.Origen, Utiles.Relacionado(f.RelacionadoTipo, f.RelacionadoId, f.RelacionadoFolio), UsuarioONulo(f.CreadoPor), f.CreadoEn, f.Version);
}

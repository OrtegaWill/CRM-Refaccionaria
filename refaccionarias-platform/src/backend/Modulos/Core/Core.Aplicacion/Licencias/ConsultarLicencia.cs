using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Licencias;

namespace Plataforma.Core.Aplicacion.Licencias;

public sealed record AlcanceDeLicenciaDto(string Nivel, Guid Id);

/// <summary>Un derecho con su estado (§7). <c>Usado</c>: lo que hoy cuenta su código en su alcance (§5.3); nulo si el código no se cuenta o no se pudo contar.</summary>
public sealed record DerechoDto(
    string Tipo, string Codigo, AlcanceDeLicenciaDto Alcance, int? Valor, int? Usado, string Modalidad, DateOnly Desde, DateOnly? Hasta, int GraciaDias, string Estado);

public sealed record AvisoDeLicenciaDto(string Codigo, string Mensaje);

/// <summary>Cómo se vio el reloj (§9.3): la última lectura, la fecha con la que se calculan los estados y los días operados desde la hora confiable.</summary>
public sealed record RelojDeLicenciaDto(
    string Lectura, DateOnly? FechaEfectiva, DateTimeOffset? UltimaHoraConfiable, DateTimeOffset? MayorHoraVista, int DiasOperados, bool Dudoso);

/// <summary><c>GET /core/licencia</c> (SPEC-SYN-004 §8). <c>Estado</c>: <c>activa</c> o <c>sin_licencia</c>; <c>Organizacion</c> es su identificador.</summary>
public sealed record LicenciaDto(
    string Estado, long? Numero, Guid Organizacion, IReadOnlyList<DerechoDto> Derechos, IReadOnlyList<AvisoDeLicenciaDto> Avisos, RelojDeLicenciaDto Reloj, string? Contacto);

/// <summary><c>POST /core/licencia/comprobar</c>: lo que traería la licencia, sin instalarla.</summary>
public sealed record ComprobacionDeLicenciaDto(long Numero, Guid Organizacion, DateTimeOffset EmitidaEn, IReadOnlyList<DerechoDto> Derechos, string Contacto);

/// <summary>
/// Consulta de la licencia de la organización de la sesión (SPEC-SYN-004 §8; IT-599, puntos 4 a 6). Lee el reloj y guarda el tiempo (por eso corre en una
/// transacción), vuelve a verificar los archivos guardados y calcula cada derecho con la fecha efectiva. El uso de PCs lo cuenta SYN por
/// <see cref="IConteoDePcs"/>; sucursales y usuarios, CORE.
/// </summary>
public sealed class ConsultarLicencia(
    IConexionOperacion operacion, ComandosSql sql, IContextoOperacion contexto, IReloj reloj, IRelojMonotonico monotonico, IOptions<OpcionesDeLicencia> opciones,
    IEnumerable<IConteoDePcs> conteosDePcs, IOptions<OpcionesDeArchivos> archivos, ILogger<ConsultarLicencia> registro)
{
    /// <summary>Nombre de la tarea periódica que lee el reloj.</summary>
    public const string Tarea = "core.licencia.reloj";

    private OpcionesDeLicencia Opciones => opciones.Value;

    private RelojDeLicencia Reloj => new(sql, reloj, monotonico, Opciones);

    public Task<Resultado<LicenciaDto>> ConsultarAsync(CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var organizacion = contexto.SesionRequerida.OrganizacionId;
                var zona = await ZonaAsync(sql, organizacion, ct);
                var tiempo = await Reloj.LeerYGuardarAsync(organizacion, Reloj.Umbrales(zona), ct);
                var vigente = await LicenciaVigente.CargarAsync(
                    sql, Verificador(Opciones), organizacion, () => CopiaDeLicencia.Leer(archivos.Value, organizacion, registro), ct);
                return Resultado.Correcto(await ArmarAsync(organizacion, zona, tiempo, vigente, ct));
            },
            cancelacion);

    /// <summary>La tarea periódica: lee el reloj de cada organización que tiene licencias guardadas, cada una en su transacción. Devuelve cuántas leyó.</summary>
    public async Task<int> LeerRelojDeTodasAsync(CancellationToken cancelacion)
    {
        var organizaciones = await sql.ListarAsync("SELECT DISTINCT organizacion_id FROM core_licencia", l => l.GetGuid(0), cancelacion);
        foreach (var organizacion in organizaciones)
        {
            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    var zona = await ZonaAsync(sql, organizacion, ct);
                    _ = await Reloj.LeerYGuardarAsync(organizacion, Reloj.Umbrales(zona), ct);
                    return Resultado.Correcto(true);
                },
                cancelacion);
        }

        return organizaciones.Count;
    }

    internal static VerificadorDeLicencia Verificador(OpcionesDeLicencia opciones) => new(opciones.RaicesPublicas);

    /// <summary>
    /// La zona con la que el reloj se pasa a fecha: la de la empresa dueña de la organización (o la más antigua), UTC si no se conoce. La licencia es de
    /// la organización, que no tiene zona propia.
    /// </summary>
    internal static async Task<TimeZoneInfo> ZonaAsync(ComandosSql sql, Guid organizacion, CancellationToken ct)
    {
        var id = await sql.EscalarAsync(
            "SELECT e.zona_horaria FROM core_empresa e LEFT JOIN core_organizacion o ON o.id = e.organizacion_id AND o.empresa_duena_id = e.id "
            + "WHERE e.organizacion_id = @o ORDER BY o.id IS NULL, e.creado_en, e.id LIMIT 1", ct, ("@o", organizacion)) as string;
        try
        {
            return string.IsNullOrWhiteSpace(id) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    internal static DateOnly Hoy(TiempoDeLicencia tiempo, TimeZoneInfo zona, DateTimeOffset ahora) =>
        tiempo.FechaEfectiva(zona) ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, zona).DateTime);

    internal static async Task<IReadOnlyDictionary<string, IReadOnlyCollection<string>>> RequiereAsync(ComandosSql sql, CancellationToken ct) =>
        (await sql.ListarAsync("SELECT codigo, requiere FROM core_modulo", l => (l.GetString(0), l.GetString(1)), ct))
            .ToDictionary(f => f.Item1, f => (IReadOnlyCollection<string>)f.Item2.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.Ordinal);

    internal static DerechoDto Dto(Derecho d, EstadoDeDerecho estado, int? usado) => new(
        d.Tipo switch { TipoDeDerecho.Modulo => "modulo", TipoDeDerecho.Limite => "limite", _ => "servicio" },
        d.Codigo,
        new AlcanceDeLicenciaDto(d.Alcance.Nivel switch { NivelDeAlcance.Organizacion => "organizacion", NivelDeAlcance.Empresa => "empresa", _ => "sucursal" }, d.Alcance.Id),
        d.Valor,
        usado,
        d.Modalidad switch { ModalidadDeDerecho.Renta => "renta", ModalidadDeDerecho.PagoUnico => "pagoUnico", ModalidadDeDerecho.Prueba => "prueba", _ => "cortesia" },
        d.Desde,
        d.Hasta,
        d.GraciaDias,
        Texto(estado));

    internal static string Texto(EstadoDeDerecho estado) => estado switch
    {
        EstadoDeDerecho.PorIniciar => "por_iniciar",
        EstadoDeDerecho.Vigente => "vigente",
        EstadoDeDerecho.PorVencer => "por_vencer",
        EstadoDeDerecho.EnGracia => "en_gracia",
        _ => "vencido",
    };

    private async Task<LicenciaDto> ArmarAsync(Guid organizacion, TimeZoneInfo zona, TiempoGuardado tiempo, LicenciaVigente vigente, CancellationToken ct)
    {
        var hoy = Hoy(tiempo.Tiempo, zona, reloj.Ahora);
        var efectivos = new DerechosEfectivos(vigente.Actual, Math.Max(Opciones.DiasDeAviso, 0), await RequiereAsync(sql, ct), vigente.Anterior);
        var avisos = new List<AvisoDeLicenciaDto>();
        var derechos = new List<DerechoDto>();
        var contacto = vigente.Actual?.Contacto;
        var sufijo = string.IsNullOrWhiteSpace(contacto) ? string.Empty : " " + contacto;
        foreach (var (derecho, estado) in efectivos.Estados(hoy))
        {
            derechos.Add(Dto(derecho, estado, derecho.Tipo == TipoDeDerecho.Limite ? await UsadoAsync(organizacion, derecho.Codigo, derecho.Alcance, ct) : null));
            var hasta = derecho.Hasta?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            switch (estado)
            {
                case EstadoDeDerecho.PorVencer:
                    avisos.Add(new("licencia.derecho_por_vencer", $"El derecho «{derecho.Codigo}» vence el {hasta}.{sufijo}"));
                    break;
                case EstadoDeDerecho.EnGracia:
                    avisos.Add(new("licencia.derecho_en_gracia", $"El derecho «{derecho.Codigo}» venció el {hasta} y está en gracia.{sufijo}"));
                    break;
                case EstadoDeDerecho.Vencido:
                    avisos.Add(new("licencia.derecho_vencido", $"El derecho «{derecho.Codigo}» venció el {hasta}.{sufijo}"));
                    break;
            }
        }

        if (vigente.Danada)
        {
            avisos.Add(new(
                "licencia.no_verifica",
                vigente.Actual is null
                    ? "La licencia guardada no verifica: se opera sin licencia, sin límites, hasta instalarla de nuevo."
                    : "La licencia guardada no verifica: rige la anterior válida hasta instalarla de nuevo."));
        }

        if (tiempo.Lectura == LecturaDelReloj.Atrasado)
        {
            avisos.Add(new("licencia.reloj_atrasado", "El reloj del servidor está atrasado: corrija la fecha, porque también afecta las fechas de la operación."));
        }
        else if (tiempo.Tiempo.RelojDudoso || tiempo.Lectura == LecturaDelReloj.Dudoso)
        {
            avisos.Add(new("licencia.reloj_dudoso", "El reloj del servidor está adelantado más de lo creíble: no vence nada por esa hora hasta corregirlo o confirmarla."));
        }

        var t = tiempo.Tiempo;
        var relojDto = new RelojDeLicenciaDto(
            tiempo.Lectura switch { LecturaDelReloj.Atrasado => "atrasado", LecturaDelReloj.Dudoso => "dudoso", _ => "normal" },
            t.FechaEfectiva(zona), t.UltimaHoraConfiable, t.MayorHoraVista, t.DiasEfectivos, t.RelojDudoso);
        return new LicenciaDto(
            vigente.Actual is null ? "sin_licencia" : "activa", vigente.Actual?.Numero, organizacion, derechos, avisos, relojDto, contacto);
    }

    // Lo que cuenta cada código (§5.3), siempre dentro de la organización de la sesión. Un código que no se cuenta: nulo.
    private async Task<int?> UsadoAsync(Guid organizacion, string codigo, AlcanceDeDerecho alcance, CancellationToken ct)
    {
        switch (codigo)
        {
            case "pcs":
                return conteosDePcs.FirstOrDefault() is { } conteo ? await conteo.ContarAsync(await SucursalesAsync(organizacion, alcance, soloActivas: false, ct), ct) : null;
            case "sucursales":
                return (await SucursalesAsync(organizacion, alcance, soloActivas: true, ct)).Count;
            case "usuarios":
                var (condicion, id) = alcance.Nivel switch
                {
                    NivelDeAlcance.Organizacion => ("1 = 1", alcance.Id),
                    NivelDeAlcance.Empresa =>
                        ("(a.tipo_alcance = 'organizacion' OR (a.tipo_alcance = 'empresa' AND a.alcance_id = @id) OR (a.tipo_alcance = 'sucursal' AND a.alcance_id IN "
                        + "(SELECT s.id FROM core_sucursal s WHERE s.empresa_id = @id)))", alcance.Id),
                    _ => ("(a.tipo_alcance = 'organizacion' OR (a.tipo_alcance = 'sucursal' AND a.alcance_id = @id) OR (a.tipo_alcance = 'empresa' AND a.alcance_id = "
                        + "(SELECT s.empresa_id FROM core_sucursal s WHERE s.id = @id)))", alcance.Id),
                };
                if (alcance.Nivel == NivelDeAlcance.Organizacion && alcance.Id != organizacion)
                {
                    return 0;
                }

                return (int)await sql.ContarAsync(
                    "SELECT COUNT(DISTINCT u.id) FROM core_usuario u JOIN core_asignacion_rol a ON a.usuario_id = u.id "
                    + $"WHERE u.organizacion_id = @o AND u.estado <> 'desactivado' AND {condicion}", ct, ("@o", organizacion), ("@id", id));
            default:
                return null;
        }
    }

    private async Task<IReadOnlyList<Guid>> SucursalesAsync(Guid organizacion, AlcanceDeDerecho alcance, bool soloActivas, CancellationToken ct)
    {
        var filtro = alcance.Nivel switch
        {
            NivelDeAlcance.Organizacion => "e.organizacion_id = @id",
            NivelDeAlcance.Empresa => "s.empresa_id = @id",
            _ => "s.id = @id",
        };
        return await sql.ListarAsync(
            $"SELECT s.id FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE e.organizacion_id = @o AND {filtro}"
            + (soloActivas ? " AND s.estado = 'activa'" : string.Empty),
            l => l.GetGuid(0), ct, ("@o", organizacion), ("@id", alcance.Id));
    }
}

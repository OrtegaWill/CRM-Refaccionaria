using System.Data.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Licencias;

namespace Plataforma.Core.Aplicacion.Licencias;

/// <summary>
/// Lo que cuenta cada código de tope (SPEC-SYN-004 §5.3), siempre dentro de la organización dada. Lo comparten la consulta (<c>usado</c> de
/// <c>GET /core/licencia</c>) y las altas (IT-685): una sola definición de qué cuenta. Un código que no se cuenta, o PCs sin SYN cargado: nulo.
/// </summary>
internal sealed class ConteoDeLicencia(ComandosSql sql, IEnumerable<IConteoDePcs> conteosDePcs)
{
    /// <summary>Lo que cuenta <paramref name="codigo"/> en <paramref name="alcance"/>; nulo si no se cuenta. Solo para <c>usuarios</c>, con
    /// <paramref name="usuario"/> cuenta únicamente a esa persona (1 si ya cuenta en el alcance, 0 si no).</summary>
    public async Task<int?> UsadoAsync(Guid organizacion, string codigo, AlcanceDeDerecho alcance, Guid? usuario, CancellationToken ct)
    {
        switch (codigo)
        {
            case CodigosDeTope.Pcs:
                return conteosDePcs.FirstOrDefault() is { } conteo ? await conteo.ContarAsync(await SucursalesAsync(organizacion, alcance, soloActivas: false, ct), ct) : null;
            case CodigosDeTope.Sucursales:
                return (await SucursalesAsync(organizacion, alcance, soloActivas: true, ct)).Count;
            case CodigosDeTope.Usuarios:
                var condicion = alcance.Nivel switch
                {
                    NivelDeAlcance.Organizacion => "1 = 1",
                    NivelDeAlcance.Empresa =>
                        "(a.tipo_alcance = 'organizacion' OR (a.tipo_alcance = 'empresa' AND a.alcance_id = @id) OR (a.tipo_alcance = 'sucursal' AND a.alcance_id IN "
                        + "(SELECT s.id FROM core_sucursal s WHERE s.empresa_id = @id)))",
                    _ => "(a.tipo_alcance = 'organizacion' OR (a.tipo_alcance = 'sucursal' AND a.alcance_id = @id) OR (a.tipo_alcance = 'empresa' AND a.alcance_id = "
                        + "(SELECT s.empresa_id FROM core_sucursal s WHERE s.id = @id)))",
                };
                if (alcance.Nivel == NivelDeAlcance.Organizacion && alcance.Id != organizacion)
                {
                    return 0;
                }

                return (int)await sql.ContarAsync(
                    "SELECT COUNT(DISTINCT u.id) FROM core_usuario u JOIN core_asignacion_rol a ON a.usuario_id = u.id "
                    + $"WHERE u.organizacion_id = @o AND u.estado <> 'desactivado' AND {condicion}" + (usuario is null ? string.Empty : " AND u.id = @u"),
                    ct, ("@o", organizacion), ("@id", alcance.Id), ("@u", usuario));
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

/// <summary>
/// <see cref="ILicencias"/> de CORE (SPEC-SYN-004 §5.1, §7, §8 y §10; IT-685): los topes en las altas y los módulos contratados, con la licencia
/// guardada (la misma que muestra la consulta) y la fecha efectiva del último tiempo guardado, que aquí se lee sin bloquear ni escribir.
/// <list type="bullet">
/// <item>Sin licencia instalada nada se limita, ni se bloquea la organización (CP-SYN-111).</item>
/// <item>Con un tope que aplica, bloquea la fila de la organización antes de contar: dos altas a la vez se turnan y la segunda ve la primera (§10).
/// Orden de bloqueos: lo que el alta tomó antes (por ejemplo, la empresa), luego la organización.</item>
/// <item>Una falla del programa al leer, verificar o calcular se registra y deja pasar (§10). Un error de la base (<see cref="DbException"/>, también
/// envuelto) o una cancelación se propagan: la transacción del alta se revierte y el reintento de la operación decide.</item>
/// </list>
/// </summary>
public sealed partial class TopesDeLicencia(
    ComandosSql sql, IReloj reloj, IRelojMonotonico monotonico, IOptions<OpcionesDeLicencia> opciones, IEnumerable<IConteoDePcs> conteosDePcs,
    IOptions<OpcionesDeArchivos> archivos, ILogger<TopesDeLicencia> registro) : ILicencias
{
    private sealed record Evaluacion(Licencia Licencia, DerechosEfectivos Efectivos, DateOnly Hoy);

    public Task<Resultado> PuedeAgregarAsync(string codigo, LugarDelAlta lugar, bool repone, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codigo);
        ArgumentNullException.ThrowIfNull(lugar);
        return DecidirAsync(codigo, lugar.OrganizacionId, () => Task.FromResult<IReadOnlyList<LugarDelAlta>>([lugar]), null, repone, cancelacion);
    }

    /// <summary>
    /// Una asignación de rol hace contar al usuario en su alcance (§5.3: usuarios activos con algún rol). Con alcance de sucursal, el lugar es la
    /// sucursal; con alcance de empresa, la empresa y cada una de sus sucursales. En los alcances donde el usuario ya cuenta no se agrega nada y su
    /// tope no se aplica; un usuario desactivado no cuenta (D2: volver a tener rol sí cuenta como agregar).
    /// </summary>
    public Task<Resultado> PuedeAsignarRolAsync(Guid usuarioId, Guid organizacionId, Guid empresaId, Guid? sucursalId, CancellationToken cancelacion) =>
        DecidirAsync(
            CodigosDeTope.Usuarios,
            organizacionId,
            async () => sucursalId is { } sucursal
                ? [new LugarDelAlta(organizacionId, empresaId, sucursal)]
                : await LugaresDeEmpresaAsync(organizacionId, empresaId, cancelacion),
            usuarioId,
            repone: false,
            cancelacion);

    /// <summary>
    /// Reactivar a un usuario desactivado que conserva roles lo vuelve a contar (§5.3; IT-685, ciclo 1): en cada alcance de sus asignaciones, como si
    /// las recibiera de nuevo. Sin asignaciones no cuenta y no se limita.
    /// </summary>
    public Task<Resultado> PuedeReactivarUsuarioAsync(Guid usuarioId, Guid organizacionId, CancellationToken cancelacion) =>
        DecidirAsync(
            CodigosDeTope.Usuarios,
            organizacionId,
            async () =>
            {
                var asignaciones = await sql.ListarAsync(
                    "SELECT a.tipo_alcance, a.alcance_id, s.empresa_id FROM core_asignacion_rol a LEFT JOIN core_sucursal s ON a.tipo_alcance = 'sucursal' AND s.id = a.alcance_id "
                    + "WHERE a.usuario_id = @u ORDER BY a.tipo_alcance, a.alcance_id",
                    l => (Tipo: l.GetString(0), Id: l.GetGuid(1), Empresa: ComandosSql.GuidONulo(l, 2)), cancelacion, ("@u", usuarioId));
                var lugares = new List<LugarDelAlta>();
                foreach (var (tipo, id, empresa) in asignaciones)
                {
                    switch (tipo)
                    {
                        case "sucursal" when empresa is { } deLaSucursal:
                            lugares.Add(new LugarDelAlta(organizacionId, deLaSucursal, id));
                            break;
                        case "empresa":
                            lugares.AddRange(await LugaresDeEmpresaAsync(organizacionId, id, cancelacion));
                            break;
                        case "organizacion":
                            lugares.Add(new LugarDelAlta(organizacionId, null, null));
                            foreach (var deLaOrganizacion in await sql.ListarAsync(
                                "SELECT id FROM core_empresa WHERE organizacion_id = @o ORDER BY id", l => l.GetGuid(0), cancelacion, ("@o", organizacionId)))
                            {
                                lugares.AddRange(await LugaresDeEmpresaAsync(organizacionId, deLaOrganizacion, cancelacion));
                            }

                            break;
                    }
                }

                return lugares.Distinct().ToList();
            },
            usuarioId,
            repone: false,
            cancelacion);

    public async Task<Resultado> ModuloContratadoAsync(string modulo, LugarDelAlta lugar, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modulo);
        ArgumentNullException.ThrowIfNull(lugar);
        try
        {
            if (await EvaluarAsync(lugar.OrganizacionId, cancelacion) is not { } evaluacion)
            {
                return Resultado.Correcto();
            }

            // Lo que no se menciona no se limita (§5.1): una licencia sin ningún derecho de módulo (por sucursal, por PC) no limita los módulos.
            if (!evaluacion.Licencia.Derechos.Any(d => d.Tipo == TipoDeDerecho.Modulo)
                || evaluacion.Efectivos.ModuloContratado(modulo, Dominio(lugar), evaluacion.Hoy))
            {
                return Resultado.Correcto();
            }

            return Resultado.Fallo(ErroresCore.LicenciaModuloNoContratado(modulo, evaluacion.Licencia.Contacto));
        }
        catch (Exception ex) when (EsFallaDelPrograma(ex))
        {
            LogFallaAlComprobar(registro, ex);
            return Resultado.Correcto();
        }
    }

    /// <summary>
    /// Verdadero si la excepción es del programa (se registra y se deja pasar, §10); falso si es de la base o una cancelación, en cualquier nivel de
    /// la cadena: esas no se tragan.
    /// </summary>
    internal static bool EsFallaDelPrograma(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is DbException or OperationCanceledException)
            {
                return false;
            }
        }

        return true;
    }

    // La empresa y cada una de sus sucursales.
    private async Task<IReadOnlyList<LugarDelAlta>> LugaresDeEmpresaAsync(Guid organizacionId, Guid empresaId, CancellationToken ct)
    {
        var deLaEmpresa = await sql.ListarAsync(
            "SELECT s.id FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE e.organizacion_id = @o AND s.empresa_id = @e ORDER BY s.id",
            l => l.GetGuid(0), ct, ("@o", organizacionId), ("@e", empresaId));
        return [new LugarDelAlta(organizacionId, empresaId, null), .. deLaEmpresa.Select(s => new LugarDelAlta(organizacionId, empresaId, s))];
    }

    private async Task<Resultado> DecidirAsync(
        string codigo, Guid organizacion, Func<Task<IReadOnlyList<LugarDelAlta>>> lugaresDelAlta, Guid? usuario, bool repone, CancellationToken ct)
    {
        try
        {
            if (await EvaluarAsync(organizacion, ct) is not { } evaluacion)
            {
                return Resultado.Correcto();
            }

            var lugares = await lugaresDelAlta();
            var conTope = lugares.SelectMany(l => evaluacion.Efectivos.Topes(codigo, Dominio(l), evaluacion.Hoy))
                .Where(t => t.Tope is not null).Select(t => t.Alcance).Distinct().ToList();
            if (conTope.Count == 0)
            {
                return Resultado.Correcto();
            }

            // §10: dos altas a la vez con un solo lugar se turnan. Se bloquea antes de contar; la segunda espera y cuenta lo que dejó la primera.
            _ = await sql.EscalarAsync("SELECT id FROM core_organizacion WHERE id = @o FOR UPDATE", ct, ("@o", organizacion));
            var conteo = new ConteoDeLicencia(sql, conteosDePcs);
            var usados = new Dictionary<AlcanceDeDerecho, int?>();
            foreach (var alcance in conTope)
            {
                var usado = await conteo.UsadoAsync(organizacion, codigo, alcance, null, ct);
                if (usado is not null && usuario is { } persona && await conteo.UsadoAsync(organizacion, codigo, alcance, persona, ct) > 0)
                {
                    usado = null;
                }

                usados[alcance] = usado;
            }

            foreach (var lugar in lugares)
            {
                var decision = evaluacion.Efectivos.PuedeAgregar(codigo, Dominio(lugar), evaluacion.Hoy, a => usados.GetValueOrDefault(a), repone);
                if (!decision.Puede)
                {
                    return Resultado.Fallo(ErroresCore.LicenciaTopeAlcanzado(
                        codigo, decision.Tope ?? 0, decision.Usado ?? 0, evaluacion.Licencia.Contacto, decision.SoloReponer));
                }
            }

            return Resultado.Correcto();
        }
        catch (Exception ex) when (EsFallaDelPrograma(ex))
        {
            LogFallaAlComprobar(registro, ex);
            return Resultado.Correcto();
        }
    }

    // La licencia que rige y la fecha efectiva; nula sin licencia. Mismo cálculo que la consulta, sin escribir el tiempo.
    private async Task<Evaluacion?> EvaluarAsync(Guid organizacion, CancellationToken ct)
    {
        var configuracion = opciones.Value;
        var vigente = await LicenciaVigente.CargarAsync(
            sql, ConsultarLicencia.Verificador(configuracion), organizacion, () => CopiaDeLicencia.Leer(archivos.Value, organizacion, registro), ct);
        if (vigente.Actual is not { } licencia)
        {
            return null;
        }

        var zona = await ConsultarLicencia.ZonaAsync(sql, organizacion, ct);
        var tiempo = await new RelojDeLicencia(sql, reloj, monotonico, configuracion).CargarAsync(organizacion, ct, bloquear: false);
        var efectivos = new DerechosEfectivos(licencia, Math.Max(configuracion.DiasDeAviso, 0), await ConsultarLicencia.RequiereAsync(sql, ct), vigente.Anterior);
        return new Evaluacion(licencia, efectivos, ConsultarLicencia.Hoy(tiempo.Tiempo, zona, reloj.Ahora));
    }

    private static LugarDeLicencia Dominio(LugarDelAlta lugar) => new(lugar.OrganizacionId, lugar.EmpresaId, lugar.SucursalId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falló la comprobación de la licencia en un alta; se deja pasar (SPEC-SYN-004 §10).")]
    private static partial void LogFallaAlComprobar(ILogger registro, Exception ex);
}

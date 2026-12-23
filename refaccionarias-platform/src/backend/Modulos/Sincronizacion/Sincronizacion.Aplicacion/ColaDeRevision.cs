using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Una operación detenida en la cola de revisión del central (SPEC-SYN-002 §8.4; syn/0013).</summary>
public sealed record RevisionDto(
    Guid Id, Guid SucursalId, Guid OperacionId, long PrimeraSecuencia, long UltimaSecuencia, string Estado, string Motivo, string? ReferenciaTipo, Guid? ReferenciaId,
    string? Detalle, int Intentos, DateTimeOffset DetenidaEn, string? Resolucion, Guid? ResueltoPor, DateTimeOffset? ResueltoEn, string? Nota, int Version);

internal static class FilaDeRevision
{
    public const string Columnas =
        "id, sucursal_id, operacion_id, primera_secuencia, ultima_secuencia, estado, motivo, referencia_tipo, referencia_id, detalle, intentos, detenida_en, resolucion, "
        + "resuelto_por, resuelto_en, nota, version";

    public static RevisionDto Leer(System.Data.Common.DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetInt64(3), l.GetInt64(4), l.GetString(5), l.GetString(6), ComandosSql.TextoONulo(l, 7),
        l.IsDBNull(8) ? null : l.GetGuid(8), ComandosSql.TextoONulo(l, 9), l.GetInt32(10), AplicarPendientes.Utc(l.GetDateTime(11)), ComandosSql.TextoONulo(l, 12),
        l.IsDBNull(13) ? null : l.GetGuid(13), l.IsDBNull(14) ? null : AplicarPendientes.Utc(l.GetDateTime(14)), ComandosSql.TextoONulo(l, 15), l.GetInt32(16));

    public static async Task<RevisionDto?> LeerAsync(ComandosSql sql, Guid empresaId, Guid revisionId, bool bloquear, CancellationToken ct) =>
        await sql.PrimeroAsync(
            $"SELECT {Columnas} FROM syn_revision WHERE id = @id AND empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty),
            Leer, ct, ("@id", revisionId), ("@e", empresaId));
}

/// <summary>
/// La cola de revisión de la empresa de la sesión del portal (SPEC-SYN-002 §8.4): las operaciones detenidas de sus sucursales, las abiertas primero
/// y en el orden en que se detuvieron. La ruta y el permiso (<c>syn.revision.resolver</c>) son del portal (SYN-003).
/// </summary>
public sealed class ConsultarRevisiones(IConexionOperacion operacion)
{
    private const int Tope = 500;

    public Task<IReadOnlyList<RevisionDto>> EjecutarAsync(SesionDelPortal sesion, bool soloAbiertas, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return new ComandosSql(operacion).ListarAsync(
            $"SELECT {FilaDeRevision.Columnas} FROM syn_revision WHERE empresa_id = @e" + (soloAbiertas ? " AND estado <> @cerrada" : string.Empty)
            + " ORDER BY estado = @cerrada, detenida_en, id LIMIT " + Tope.ToString(System.Globalization.CultureInfo.InvariantCulture),
            FilaDeRevision.Leer, cancelacion, ("@e", sesion.EmpresaId), ("@cerrada", ReglasDeAplicacion.Cerrada));
    }

    /// <summary>
    /// La cola de las sucursales dadas (IT-654, SPEC-SYN-003 §6): cada par empresa y sucursal sale del alcance de la sesión del portal, nunca de la
    /// petición; <paramref name="motivo"/> solo filtra. Las abiertas primero y en el orden en que se detuvieron, con el mismo tope.
    /// </summary>
    public async Task<IReadOnlyList<RevisionDto>> EjecutarAsync(
        IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales, string? motivo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        if (sucursales.Count == 0)
        {
            return [];
        }

        var (filtro, parametros) = Alcance(sucursales);
        if (motivo is not null)
        {
            filtro += " AND motivo = @motivo";
            parametros.Add(("@motivo", motivo));
        }

        parametros.Add(("@cerrada", ReglasDeAplicacion.Cerrada));
        return await new ComandosSql(operacion).ListarAsync(
            $"SELECT {FilaDeRevision.Columnas} FROM syn_revision WHERE {filtro} ORDER BY estado = @cerrada, detenida_en, id LIMIT "
            + Tope.ToString(System.Globalization.CultureInfo.InvariantCulture),
            FilaDeRevision.Leer, cancelacion, [.. parametros]);
    }

    /// <summary>
    /// La sucursal de una revisión, buscada solo entre las sucursales dadas (las visibles para la sesión del portal); fuera de ellas, nulo (IT-654, D1).
    /// </summary>
    public async Task<Guid?> SucursalDeAsync(IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales, Guid revisionId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        if (sucursales.Count == 0)
        {
            return null;
        }

        var (filtro, parametros) = Alcance(sucursales);
        parametros.Add(("@id", revisionId));
        var filas = await new ComandosSql(operacion).ListarAsync(
            $"SELECT sucursal_id FROM syn_revision WHERE id = @id AND ({filtro})", l => l.GetGuid(0), cancelacion, [.. parametros]);
        return filas.Count == 0 ? null : filas[0];
    }

    private static (string Filtro, List<(string, object?)> Parametros) Alcance(IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales)
    {
        var parametros = new List<(string, object?)>();
        var condiciones = new List<string>();
        foreach (var (empresaId, sucursalId) in sucursales.Distinct())
        {
            var i = condiciones.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            condiciones.Add($"(empresa_id = @e{i} AND sucursal_id = @s{i})");
            parametros.Add(("@e" + i, empresaId));
            parametros.Add(("@s" + i, sucursalId));
        }

        return ("(" + string.Join(" OR ", condiciones) + ")", parametros);
    }
}

/// <summary>
/// Resolver una operación de la cola de revisión (SPEC-SYN-002 §8.4; FR-SYN-009; IT-419, D-419-1 y D-419-6). Toda resolución pide nota y deja
/// bitácora con quién, la acción y la nota, en la misma transacción que el cambio. Acciones:
/// <list type="bullet">
/// <item><c>reintentar</c>: aplica la operación ahora (si no va detrás de otra detenida que toca lo mismo); si vuelve a fallar, sigue abierta con un
/// intento más. Si se aplica, corre una vuelta de la sucursal para lo que esperaba detrás.</item>
/// <item><c>descartar</c>: solo si todos sus eventos son de tipos informativos (lista del negocio, vacía por omisión: hoy siempre se rechaza);
/// nunca dinero, inventario ni documentos.</item>
/// </list>
/// La revisión debe ser de la empresa de la sesión (404 si no); una ya cerrada da 409. Corre con el candado de la sucursal, como la aplicación.
/// </summary>
public sealed class ResolverRevision(
    IConexionOperacion operacion, AplicarPendientes aplicar, IServiceScopeFactory alcances, IReloj reloj, IOptions<OpcionesDeAplicacion> opciones)
{
    public const int LargoDeNota = 500;

    public async Task<Resultado<RevisionDto>> EjecutarAsync(SesionDelPortal sesion, Guid revisionId, string? accion, string? nota, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        nota = nota?.Trim();
        if (string.IsNullOrEmpty(nota) || nota.Length > LargoDeNota)
        {
            return Resultado.Fallo<RevisionDto>(ErroresSincronizacion.NotaObligatoria());
        }

        if (accion is not (ReglasDeAplicacion.Reintentar or ReglasDeAplicacion.Descartar))
        {
            return Resultado.Fallo<RevisionDto>(ErroresSincronizacion.AccionDeRevisionNoValida());
        }

        var fila = await FilaDeRevision.LeerAsync(new ComandosSql(operacion), sesion.EmpresaId, revisionId, false, cancelacion);
        if (fila is null)
        {
            return Resultado.Fallo<RevisionDto>(ErroresSincronizacion.NoExiste("Revisión"));
        }

        if (fila.Estado == ReglasDeAplicacion.Cerrada)
        {
            return Resultado.Fallo<RevisionDto>(ErroresSincronizacion.RevisionYaResuelta());
        }

        return await aplicar.EnExclusivaAsync(
            fila.SucursalId,
            ct => accion == ReglasDeAplicacion.Descartar ? DescartarAsync(sesion, fila, nota, ct) : ReintentarAsync(sesion, fila, nota, ct),
            Resultado.Fallo<RevisionDto>(ErroresSincronizacion.RevisionOcupada()),
            cancelacion);
    }

    private async Task<Resultado<RevisionDto>> DescartarAsync(SesionDelPortal sesion, RevisionDto fila, string nota, CancellationToken cancelacion)
    {
        var informativos = opciones.Value.TiposInformativos.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var ahora = reloj.Ahora;
                var epoca = await AplicarPendientes.BloquearEstadoAsync(sql, fila.SucursalId, ct);
                var actual = await FilaDeRevision.LeerAsync(sql, sesion.EmpresaId, fila.Id, true, ct);
                if (actual is null || actual.Estado == ReglasDeAplicacion.Cerrada)
                {
                    return Resultado.Fallo<RevisionDto>(ErroresSincronizacion.RevisionYaResuelta());
                }

                var eventos = await AplicarPendientes.LeerEventosAsync(
                    sql, actual.SucursalId, actual.OperacionId, [ReglasDeAplicacion.EnEspera, ReglasDeAplicacion.EnRevision], true, ct);
                if (eventos.Count == 0 || eventos.Any(e => !informativos.Contains(e.Tipo)))
                {
                    return Resultado.Fallo<RevisionDto>(ErroresSincronizacion.NoDescartable());
                }

                var ids = eventos.Select((e, i) => ("@i" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), (object?)e.Id)).ToList();
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_bandeja_entrada SET estado = @descartado WHERE sucursal_id = @s AND id IN (" + string.Join(", ", ids.Select(i => i.Item1)) + ")",
                    ct, [("@descartado", ReglasDeAplicacion.Descartado), ("@s", actual.SucursalId), .. ids]);
                await AplicarPendientes.CerrarAsync(sql, actual.SucursalId, actual.OperacionId, "descartada", sesion.UsuarioId, nota, ahora, ct);
                _ = await AplicarPendientes.AvanzarAplicadoHastaAsync(sql, actual.SucursalId, epoca, ahora, ct);
                await BitacoraAsync(operacion, sesion, actual, ReglasDeAplicacion.Descartar, nota, "descartada", ahora, ct);
                return Resultado.Correcto((await FilaDeRevision.LeerAsync(sql, sesion.EmpresaId, fila.Id, false, ct))!);
            },
            cancelacion);
        if (resultado.EsCorrecto)
        {
            // Lo que esperaba detrás de la descartada sigue en la misma vuelta.
            _ = await aplicar.VueltaAsync(fila.SucursalId, cancelacion);
        }

        return resultado;
    }

    private async Task<Resultado<RevisionDto>> ReintentarAsync(SesionDelPortal sesion, RevisionDto fila, string nota, CancellationToken cancelacion)
    {
        var sql = new ComandosSql(operacion);
        if (await AplicarPendientes.LeerEnlaceAsync(sql, fila.SucursalId, cancelacion) is not { } enlace)
        {
            return Resultado.Fallo<RevisionDto>(ErroresSincronizacion.EnlaceNoValido());
        }

        var estados = new[] { ReglasDeAplicacion.EnEspera, ReglasDeAplicacion.EnRevision };
        var eventos = await AplicarPendientes.LeerEventosAsync(sql, fila.SucursalId, fila.OperacionId, estados, false, cancelacion);
        if (eventos.Count == 0)
        {
            return Resultado.Fallo<RevisionDto>(ErroresSincronizacion.RevisionYaResuelta());
        }

        HashSet<ReferenciaDeEvento> claves;
        await using (var alcance = alcances.CreateAsyncScope())
        {
            claves = AplicarPendientes.Catalogo(alcance.ServiceProvider).Claves(eventos);
        }

        var abiertas = await AplicarPendientes.LeerAbiertasAsync(sql, fila.SucursalId, cancelacion);
        if (AplicarPendientes.Bloqueo(abiertas, fila.OperacionId, eventos[0].Epoca, eventos[0].Secuencia, claves) is { } bloqueo)
        {
            // Va detrás de otra detenida que toca lo mismo: aplicarla antes rompería el orden (§8.3 punto 5).
            _ = await aplicar.RegistrarAsync(
                enlace, fila.OperacionId, eventos, new Desenlace(ResultadoDeAplicacion.Error("detrás de otra operación detenida"), ReglasDeAplicacion.MotivoDetras), bloqueo.Id,
                claves, 1, (c, id, ct) => BitacoraAsync(c, sesion, fila, ReglasDeAplicacion.Reintentar, nota, ReglasDeAplicacion.MotivoDetras, reloj.Ahora, ct), cancelacion);
            return Resultado.Correcto((await FilaDeRevision.LeerAsync(sql, sesion.EmpresaId, fila.Id, false, cancelacion))!);
        }

        var desenlace = await aplicar.IntentarAsync(
            enlace, fila.OperacionId, estados,
            async (c, ct) =>
            {
                _ = await new ComandosSql(c).EjecutarAsync(
                    "UPDATE syn_revision SET resuelto_por = @u, nota = @nota WHERE id = @id AND sucursal_id = @s",
                    ct, ("@u", sesion.UsuarioId), ("@nota", nota), ("@id", fila.Id), ("@s", fila.SucursalId));
                await BitacoraAsync(c, sesion, fila, ReglasDeAplicacion.Reintentar, nota, "aplicada", reloj.Ahora, ct);
            },
            cancelacion);
        if (desenlace is null)
        {
            _ = await aplicar.VueltaAsync(fila.SucursalId, cancelacion);
        }
        else
        {
            if (desenlace.Motivo == ReglasDeAplicacion.MotivoFalta && fila.Motivo == ReglasDeAplicacion.MotivoFalta && reloj.Ahora - fila.DetenidaEn >= TimeSpan.FromHours(opciones.Value.HorasEnEspera))
            {
                desenlace = desenlace with { Motivo = ReglasDeAplicacion.MotivoEsperaVencida };
            }

            _ = await aplicar.RegistrarAsync(
                enlace, fila.OperacionId, eventos, desenlace, null, claves, 1,
                (c, id, ct) => BitacoraAsync(c, sesion, fila, ReglasDeAplicacion.Reintentar, nota, desenlace.Motivo, reloj.Ahora, ct), cancelacion);
        }

        return Resultado.Correcto((await FilaDeRevision.LeerAsync(sql, sesion.EmpresaId, fila.Id, false, cancelacion))!);
    }

    private static Task BitacoraAsync(
        IConexionOperacion conexion, SesionDelPortal sesion, RevisionDto fila, string accion, string nota, string resultado, DateTimeOffset ahora, CancellationToken ct) =>
        EscritorDeBitacora.EscribirAsync(
            conexion, ReglasDeAplicacion.EntidadDeBitacora, fila.Id, accion,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = fila.Estado, ["motivo"] = fila.Motivo }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["resultado"] = resultado, ["nota"] = nota, ["operacionId"] = fila.OperacionId }),
            sesion.UsuarioId, null, null, ct, sesion.EmpresaId, fila.SucursalId, ahora);
}

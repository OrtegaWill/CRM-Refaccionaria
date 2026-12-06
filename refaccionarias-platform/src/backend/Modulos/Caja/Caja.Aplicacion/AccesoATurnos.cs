using System.Data.Common;
using Plataforma.Caja.Contratos;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>Un turno tal como está en la base. <c>Estado</c> es <c>abierto</c> o <c>cerrado</c>.</summary>
public sealed record TurnoFila(Guid Id, Guid CajaId, Guid UsuarioId, string Estado, DateTimeOffset AbiertoEn, DateTimeOffset? CerradoEn, decimal FondoInicial, int Reaperturas, int Version);

/// <summary>
/// Lo que comparten los casos de uso que operan un turno: leerlo (con bloqueo cuando se va a cambiar), calcular el efectivo esperado y armar su respuesta.
/// <b>Corte a ciegas (FR-POS-007):</b> el esperado de un turno abierto solo sale para quien tiene <c>pos.corte.autorizar_diferencia</c>; con el turno cerrado lo ve
/// quien puede ver el turno. Ninguna otra respuesta, error, evento ni bitácora lo lleva antes del cierre.
/// </summary>
public sealed class AccesoATurnos(ComandosSql sql, IPermisos permisos, IUsuarios usuarios, IFormasDePago formas, IConsultaDeDocumentos documentos, IZonaDeLaSucursal zona, IReloj reloj)
{
    public const string Seleccion = "SELECT id, caja_id, usuario_id, estado, abierto_en, cerrado_en, fondo_inicial, reaperturas, version FROM pos_turno ";

    public static TurnoFila Mapa(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), ComandosSql.Fecha(l, 4), Lectura.FechaONula(l, 5), l.GetDecimal(6), l.GetInt32(7), l.GetInt32(8));

    /// <summary>El turno de la empresa y la sucursal de la sesión. <paramref name="bloqueo"/> es <c>FOR UPDATE</c> o <c>FOR SHARE</c> (los cobros y los movimientos de entrada) o nulo.</summary>
    public Task<TurnoFila?> LeerAsync(SesionActual sesion, Guid id, string? bloqueo, CancellationToken ct) =>
        sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s " + bloqueo, Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    /// <summary>Quien tiene este permiso ve todos los turnos de la sucursal y el efectivo esperado de un turno abierto.</summary>
    public Task<bool> VeTodosAsync(CancellationToken ct) => permisos.TieneAsync(PermisosDeCaja.CorteAutorizarDiferencia, ct);

    /// <summary>
    /// Quien puede cortar el turno de otra persona (DEC-149: <c>pos.corte.realizar</c> con alcance de sucursal). El permiso no distingue alcance propio de alcance de sucursal; lo que
    /// distingue al supervisor y al gerente del cajero es el mismo permiso que ya les da ver todos los turnos de la sucursal (§5.1, duda T5). Cambia aquí si el negocio fija otro.
    /// </summary>
    public async Task<bool> PuedeCortarAjenosAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeCaja.CorteRealizar, ct) && await VeTodosAsync(ct);

    public async Task<bool> PuedeVerAsync(SesionActual sesion, TurnoFila t, CancellationToken ct) => t.UsuarioId == sesion.UsuarioId || await VeTodosAsync(ct);

    /// <summary>El esperado de cada forma de pago con lo ya confirmado: pagos, cambio, devoluciones, entradas, salidas y retiros (SPEC-POS-001 §5.1).</summary>
    public async Task<IReadOnlyDictionary<string, decimal>> EsperadoAsync(SesionActual sesion, TurnoFila t, CancellationToken ct) =>
        (await EsperadosAsync(sesion, [t], ct))[t.Id];

    /// <summary><see cref="EsperadoAsync"/> de varios turnos con las mismas consultas que uno solo.</summary>
    private async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, decimal>>> EsperadosAsync(SesionActual sesion, IReadOnlyList<TurnoFila> turnos, CancellationToken ct)
    {
        var (en, parametros) = DeLaSucursal(sesion, turnos.Select(t => t.Id));
        var pagos = (await sql.ListarAsync(
            $"SELECT turno_id, forma_pago_id, SUM(importe), SUM(cambio) FROM pos_pago WHERE turno_id IN ({en}) AND empresa_id = @e AND sucursal_id = @s GROUP BY turno_id, forma_pago_id",
            l => (Turno: l.GetGuid(0), Pagos: new PagosDeForma(l.GetString(1), l.GetDecimal(2), l.GetDecimal(3))), ct, parametros)).ToLookup(f => f.Turno, f => f.Pagos);
        var movimientos = (await sql.ListarAsync(
            $"SELECT turno_id, tipo, SUM(importe) FROM pos_movimiento_caja WHERE turno_id IN ({en}) AND empresa_id = @e AND sucursal_id = @s GROUP BY turno_id, tipo",
            l => (Turno: l.GetGuid(0), Tipo: l.GetString(1), Suma: l.GetDecimal(2)), ct, parametros)).ToLookup(f => f.Turno, f => (f.Tipo, f.Suma));
        var efectivo = await formas.ClaveDeEfectivoAsync(sesion.EmpresaId, ct);
        return turnos.ToDictionary(
            t => t.Id,
            t => CalculoDelCorte.Esperado(
                t.FondoInicial, efectivo, pagos[t.Id], new MovimientosDelTurno(Suma(movimientos[t.Id], "entrada"), Suma(movimientos[t.Id], "salida"), Suma(movimientos[t.Id], "retiro"))));
    }

    /// <summary>El efectivo que hay en la caja ahora. Es lo que limita una salida o un retiro (criterio 7); nunca se devuelve.</summary>
    public async Task<decimal> EfectivoAsync(SesionActual sesion, TurnoFila t, CancellationToken ct)
    {
        var efectivo = await formas.ClaveDeEfectivoAsync(sesion.EmpresaId, ct);
        return efectivo is null ? 0m : (await EsperadoAsync(sesion, t, ct)).GetValueOrDefault(efectivo);
    }

    private static decimal Suma(IEnumerable<(string Tipo, decimal Suma)> filas, string tipo) => filas.Where(f => f.Tipo == tipo).Sum(f => f.Suma);

    private static IReadOnlyList<ImporteDeFormaDto> Lista(IEnumerable<KeyValuePair<string, decimal>> valores) =>
        [.. valores.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => new ImporteDeFormaDto(v.Key, v.Value))];

    /// <summary>Los marcadores de un <c>IN</c> con esos identificadores (al menos uno) y sus parámetros, más la empresa y la sucursal de la sesión.</summary>
    private static (string Marcadores, (string Nombre, object? Valor)[] Parametros) DeLaSucursal(SesionActual sesion, IEnumerable<Guid> ids)
    {
        var distintos = ids.Distinct().ToArray();
        return (
            string.Join(", ", distintos.Select((_, i) => "@i" + i)),
            [.. distintos.Select((id, i) => ("@i" + i, (object?)id)), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)]);
    }

    /// <summary>El esperado guardado en el corte vigente de un turno cerrado.</summary>
    public async Task<IReadOnlyList<ImporteDeFormaDto>> EsperadoDelCorteAsync(SesionActual sesion, Guid turnoId, CancellationToken ct) =>
        [.. (await EsperadosDeCortesAsync(sesion, [turnoId], ct))[turnoId]];

    private async Task<ILookup<Guid, ImporteDeFormaDto>> EsperadosDeCortesAsync(SesionActual sesion, IReadOnlyList<Guid> turnoIds, CancellationToken ct)
    {
        var (en, parametros) = DeLaSucursal(sesion, turnoIds);
        var filas = await sql.ListarAsync(
            $"SELECT c.turno_id, f.forma_pago_id, f.esperado FROM pos_corte_forma f JOIN pos_corte c ON c.id = f.corte_id WHERE c.turno_id IN ({en}) AND c.tipo = 'corte' AND c.estado = 'vigente' "
            + "AND c.empresa_id = @e AND c.sucursal_id = @s AND f.esperado IS NOT NULL ORDER BY f.forma_pago_id",
            l => (Turno: l.GetGuid(0), Importe: new ImporteDeFormaDto(l.GetString(1), l.GetDecimal(2))), ct, parametros);
        return filas.ToLookup(f => f.Turno, f => f.Importe);
    }

    public async Task<TurnoDto> ComoDtoAsync(SesionActual sesion, TurnoFila t, CancellationToken ct) => (await ComoDtosAsync(sesion, [t], ct))[0];

    /// <summary>
    /// Las respuestas de varios turnos, en el mismo orden, con un número de consultas que no depende de cuántos sean (IT-376, C4). Lo que cada quien ve se decide igual que
    /// para uno: el esperado de un turno abierto solo se calcula para quien tiene <c>pos.corte.autorizar_diferencia</c>.
    /// </summary>
    public async Task<IReadOnlyList<TurnoDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<TurnoFila> turnos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(turnos);
        if (turnos.Count == 0)
        {
            return [];
        }

        var (enCajas, deCajas) = DeLaSucursal(sesion, turnos.Select(t => t.CajaId));
        var cajas = (await sql.ListarAsync(
            $"SELECT id, clave, nombre FROM pos_caja WHERE id IN ({enCajas}) AND empresa_id = @e AND sucursal_id = @s", l => new CajaDeTurnoDto(l.GetGuid(0), l.GetString(1), l.GetString(2)), ct,
            deCajas)).ToDictionary(c => c.Id);
        var personas = await usuarios.ObtenerAsync(turnos.Select(t => t.UsuarioId), ct);
        var (enTurnos, deTurnos) = DeLaSucursal(sesion, turnos.Select(t => t.Id));
        var cobros = (await sql.ListarAsync(
            $"SELECT turno_id, COUNT(*) FROM pos_pago WHERE turno_id IN ({enTurnos}) AND importe > 0 AND empresa_id = @e AND sucursal_id = @s GROUP BY turno_id",
            l => (Turno: l.GetGuid(0), Cuantos: (int)l.GetInt64(1)), ct, deTurnos)).ToDictionary(f => f.Turno, f => f.Cuantos);

        Guid[] cerrados = [.. turnos.Where(t => t.Estado == "cerrado").Select(t => t.Id)];
        var deCortes = cerrados.Length == 0 ? null : await EsperadosDeCortesAsync(sesion, cerrados, ct);
        TurnoFila[] abiertos = [.. turnos.Where(t => t.Estado != "cerrado")];
        var calculados = abiertos.Length > 0 && await VeTodosAsync(ct) ? await EsperadosAsync(sesion, abiertos, ct) : null;
        var pendientes = await documentos.ContarPendientesDeCobroAsync([.. turnos.Select(t => t.UsuarioId).Distinct()], ct);
        var zonaHoraria = turnos.Any(t => t.Estado == "abierto") ? await zona.ZonaHorariaAsync(ct) : null;

        return
        [
            .. turnos.Select(t =>
            {
                IReadOnlyList<ImporteDeFormaDto>? esperado = null;
                if (t.Estado == "cerrado")
                {
                    esperado = [.. deCortes![t.Id]];
                }
                else if (calculados is not null)
                {
                    esperado = Lista(calculados[t.Id]);
                }

                var caja = cajas.GetValueOrDefault(t.CajaId) ?? throw new InvalidOperationException("Un turno sin caja.");
                return new TurnoDto(
                    t.Id, caja, Lectura.Persona(personas, t.UsuarioId), t.Estado, t.AbiertoEn, t.FondoInicial, t.CerradoEn, t.Reaperturas,
                    t.Estado == "abierto" && DiaLocal(t.AbiertoEn, zonaHoraria!) < DiaLocal(reloj.Ahora, zonaHoraria!),
                    new ResumenDeTurnoDto(cobros.GetValueOrDefault(t.Id), pendientes.GetValueOrDefault(t.UsuarioId), esperado), t.Version);
            }),
        ];
    }

    /// <summary>El día local con la zona ya leída (una vez por página): la misma regla de CORE, una zona desconocida cuenta como UTC.</summary>
    private static DateOnly DiaLocal(DateTimeOffset instante, string zonaHoraria)
    {
        var info = (string.IsNullOrWhiteSpace(zonaHoraria) ? null : ZonasHorarias.Buscar(zonaHoraria)) ?? TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, info).DateTime);
    }

    /// <summary>Los documentos pendientes de cobro que capturó el cajero del turno (§7): los cuenta VEN, con su contrato de lectura. Solo un conteo, sin dinero.</summary>
    public async Task<int> PendientesCapturadosAsync(Guid cajeroId, CancellationToken ct) =>
        (await documentos.ContarPendientesDeCobroAsync([cajeroId], ct)).GetValueOrDefault(cajeroId);

    /// <summary>Verdadero si el turno se abrió en un día local anterior al de hoy, en la zona de la sucursal (§8).</summary>
    public async Task<bool> DeDiaAnteriorAsync(DateTimeOffset abiertoEn, CancellationToken ct) =>
        await zona.FechaLocalAsync(abiertoEn, ct) < await zona.FechaLocalAsync(reloj.Ahora, ct);

    public static Dictionary<string, object?> Valores(TurnoFila t) => new() { ["estado"] = t.Estado, ["reaperturas"] = t.Reaperturas, ["fondoInicial"] = t.FondoInicial };
}

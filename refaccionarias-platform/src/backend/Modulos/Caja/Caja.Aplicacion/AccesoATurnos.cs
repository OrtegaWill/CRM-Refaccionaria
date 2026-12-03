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
    public async Task<IReadOnlyDictionary<string, decimal>> EsperadoAsync(SesionActual sesion, TurnoFila t, CancellationToken ct)
    {
        var pagos = await sql.ListarAsync(
            "SELECT forma_pago_id, SUM(importe), SUM(cambio) FROM pos_pago WHERE turno_id = @t AND empresa_id = @e AND sucursal_id = @s GROUP BY forma_pago_id",
            l => new PagosDeForma(l.GetString(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@t", t.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var filas = await sql.ListarAsync(
            "SELECT tipo, SUM(importe) FROM pos_movimiento_caja WHERE turno_id = @t AND empresa_id = @e AND sucursal_id = @s GROUP BY tipo",
            l => (Tipo: l.GetString(0), Suma: l.GetDecimal(1)), ct, ("@t", t.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var movimientos = new MovimientosDelTurno(Suma(filas, "entrada"), Suma(filas, "salida"), Suma(filas, "retiro"));
        var efectivo = await formas.ClaveDeEfectivoAsync(sesion.EmpresaId, ct);
        return CalculoDelCorte.Esperado(t.FondoInicial, efectivo, pagos, movimientos);
    }

    /// <summary>El efectivo que hay en la caja ahora. Es lo que limita una salida o un retiro (criterio 7); nunca se devuelve.</summary>
    public async Task<decimal> EfectivoAsync(SesionActual sesion, TurnoFila t, CancellationToken ct)
    {
        var efectivo = await formas.ClaveDeEfectivoAsync(sesion.EmpresaId, ct);
        return efectivo is null ? 0m : (await EsperadoAsync(sesion, t, ct)).GetValueOrDefault(efectivo);
    }

    private static decimal Suma(IReadOnlyList<(string Tipo, decimal Suma)> filas, string tipo) => filas.Where(f => f.Tipo == tipo).Sum(f => f.Suma);

    private static IReadOnlyList<ImporteDeFormaDto> Lista(IEnumerable<KeyValuePair<string, decimal>> valores) =>
        [.. valores.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => new ImporteDeFormaDto(v.Key, v.Value))];

    /// <summary>El esperado guardado en el corte vigente de un turno cerrado.</summary>
    public async Task<IReadOnlyList<ImporteDeFormaDto>> EsperadoDelCorteAsync(SesionActual sesion, Guid turnoId, CancellationToken ct) =>
        await sql.ListarAsync(
            "SELECT f.forma_pago_id, f.esperado FROM pos_corte_forma f JOIN pos_corte c ON c.id = f.corte_id WHERE c.turno_id = @t AND c.tipo = 'corte' AND c.estado = 'vigente' "
            + "AND c.empresa_id = @e AND c.sucursal_id = @s AND f.esperado IS NOT NULL ORDER BY f.forma_pago_id",
            l => new ImporteDeFormaDto(l.GetString(0), l.GetDecimal(1)), ct, ("@t", turnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    public async Task<TurnoDto> ComoDtoAsync(SesionActual sesion, TurnoFila t, CancellationToken ct)
    {
        var caja = await sql.PrimeroAsync(
            "SELECT id, clave, nombre FROM pos_caja WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", l => new CajaDeTurnoDto(l.GetGuid(0), l.GetString(1), l.GetString(2)), ct,
            ("@c", t.CajaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))
            ?? throw new InvalidOperationException("Un turno sin caja.");
        var personas = await usuarios.ObtenerAsync([t.UsuarioId], ct);
        var cobros = (int)await sql.ContarAsync(
            "SELECT COUNT(*) FROM pos_pago WHERE turno_id = @t AND importe > 0 AND empresa_id = @e AND sucursal_id = @s", ct, ("@t", t.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

        IReadOnlyList<ImporteDeFormaDto>? esperado = null;
        if (t.Estado == "cerrado")
        {
            esperado = await EsperadoDelCorteAsync(sesion, t.Id, ct);
        }
        else if (await VeTodosAsync(ct))
        {
            esperado = Lista(await EsperadoAsync(sesion, t, ct));
        }

        var diaAnterior = t.Estado == "abierto" && await DeDiaAnteriorAsync(t.AbiertoEn, ct);

        return new TurnoDto(
            t.Id, caja, Lectura.Persona(personas, t.UsuarioId), t.Estado, t.AbiertoEn, t.FondoInicial, t.CerradoEn, t.Reaperturas, diaAnterior,
            new ResumenDeTurnoDto(cobros, await PendientesCapturadosAsync(t.UsuarioId, ct), esperado), t.Version);
    }

    /// <summary>Los documentos pendientes de cobro que capturó el cajero del turno (§7): los cuenta VEN, con su contrato de lectura. Solo un conteo, sin dinero.</summary>
    public async Task<int> PendientesCapturadosAsync(Guid cajeroId, CancellationToken ct) =>
        (await documentos.PendientesDeCobroAsync(new FiltroDePendientes(null, null, null, null, cajeroId), 1, 1, ct)).Total;

    /// <summary>Verdadero si el turno se abrió en un día local anterior al de hoy, en la zona de la sucursal (§8).</summary>
    public async Task<bool> DeDiaAnteriorAsync(DateTimeOffset abiertoEn, CancellationToken ct) =>
        await zona.FechaLocalAsync(abiertoEn, ct) < await zona.FechaLocalAsync(reloj.Ahora, ct);

    public static Dictionary<string, object?> Valores(TurnoFila t) => new() { ["estado"] = t.Estado, ["reaperturas"] = t.Reaperturas, ["fondoInicial"] = t.FondoInicial };
}

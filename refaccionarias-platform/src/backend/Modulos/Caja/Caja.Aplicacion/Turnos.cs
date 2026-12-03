using Plataforma.Caja.Contratos;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

public sealed record PeticionDeTurno(Guid? CajaId, decimal? FondoInicial);

public sealed record FiltroDeTurnos(string? Estado, Guid? CajaId, Guid? CajeroId, DateTimeOffset? Desde, DateTimeOffset? Hasta);

/// <summary>
/// Apertura y consulta de turnos (SPEC-POS-001 §5.1, BR-POS-005). Un turno abierto por caja y uno por cajero: las dos llaves únicas de la base lo garantizan aunque
/// dos aperturas lleguen a la vez. El turno de un cobro es siempre el abierto del usuario de la sesión; ninguna ruta acepta <c>turnoId</c> ni <c>cajeroId</c> para eso.
/// </summary>
public sealed class AdministrarTurnos(
    IConexionOperacion operacion, ComandosSql sql, AccesoATurnos acceso, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private sealed record CajaFila(Guid Id, bool Activa, Guid? PcId);

    private static object EventoDeApertura(TurnoFila t) =>
        new { turnoId = t.Id, cajaId = t.CajaId, cajeroId = t.UsuarioId, estado = t.Estado, abiertoEn = t.AbiertoEn, fondoInicial = t.FondoInicial, reaperturas = t.Reaperturas, version = t.Version };

    public Task<Resultado<TurnoDto>> AbrirAsync(SesionActual sesion, PeticionDeTurno datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var cajaId = Validacion.Identificador("cajaId", datos.CajaId, errores);
                var fondo = Validacion.Importe("fondoInicial", datos.FondoInicial, true, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.DatosInvalidos(errores));
                }

                // La caja se bloquea: dos aperturas a la vez de la misma caja se turnan y la segunda ve el turno de la primera (BR-POS-005).
                var caja = await sql.PrimeroAsync(
                    "SELECT id, activa, pc_id FROM pos_caja WHERE id = @c AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    l => new CajaFila(l.GetGuid(0), l.GetBoolean(1), Lectura.GuidONulo(l, 2)), ct, ("@c", cajaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (caja is null)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.NoExiste());
                }

                if (!caja.Activa)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.CajaInactiva());
                }

                var suya = await sql.EscalarAsync(
                    "SELECT id FROM pos_caja WHERE empresa_id = @e AND sucursal_id = @s AND pc_id = @pc AND id <> @c LIMIT 1", ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@pc", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId), ("@c", cajaId));
                if (suya is not null)
                {
                    return Resultado.Fallo<TurnoDto>(new ErrorRegla(ErroresCaja.CodigoCajaNoCorrespondeALaTerminal, "La PC de esta sesión tiene otra caja asignada."));
                }

                var resultado = await RevisarDisponibilidadAsync(sesion, cajaId!.Value, ct);
                if (resultado is not null)
                {
                    return Resultado.Fallo<TurnoDto>(resultado);
                }

                var actor = Actor.De(sesion);
                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO pos_turno (id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, fondo_inicial, reaperturas, " + Utiles.ColumnasDeCreacion
                        + ") VALUES (@id, @e, @s, @c, @u, 'abierto', @ahora, @f, 0, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", cajaId), ("@f", fondo)));
                }
                catch (Exception ex) when (Utiles.EsLlave(ex, "uq_pos_turno_caja_abierta_id") || Utiles.EsLlave(ex, "uq_pos_turno_usuario_abierto_id"))
                {
                    // La llave única es la última barrera: se vuelve a mirar para decir cuál regla se violó.
                    return Resultado.Fallo<TurnoDto>(await RevisarDisponibilidadAsync(sesion, cajaId!.Value, ct) ?? ErroresCaja.CajaConTurnoAbiertoYa());
                }

                var turno = (await acceso.LeerAsync(sesion, id, null, ct))!;
                await registro.BitacoraAsync("pos_turno", id, "abrir", null, new Dictionary<string, object?> { ["cajaId"] = turno.CajaId, ["fondoInicial"] = turno.FondoInicial }, ct);
                await registro.EventoAsync(actor, EventosDeCaja.TurnoAbierto, EventoDeApertura(turno), ct);
                return Resultado.Correcto(await acceso.ComoDtoAsync(sesion, turno, ct));
            },
            cancelacion);
    }

    /// <summary>La caja o el usuario ya tienen un turno abierto: el error que corresponde, o nulo si la apertura puede seguir.</summary>
    private async Task<ErrorRegla?> RevisarDisponibilidadAsync(SesionActual sesion, Guid cajaId, CancellationToken ct)
    {
        if (await sql.ContarAsync("SELECT COUNT(*) FROM pos_turno WHERE caja_id = @c AND estado = 'abierto' AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", cajaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0)
        {
            return ErroresCaja.CajaConTurnoAbiertoYa();
        }

        var propio = await sql.PrimeroAsync(
            AccesoATurnos.Seleccion + "WHERE usuario_id = @u AND estado = 'abierto' AND empresa_id = @e AND sucursal_id = @s", AccesoATurnos.Mapa, ct, ("@u", sesion.UsuarioId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return propio is null ? null : ErroresCaja.UsuarioConTurnoAbierto(propio.Id, await acceso.DeDiaAnteriorAsync(propio.AbiertoEn, ct));
    }

    /// <summary>El turno abierto del usuario de la sesión; nunca el de otra persona.</summary>
    public async Task<Resultado<TurnoDto>> ActualAsync(SesionActual sesion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var turno = await sql.PrimeroAsync(
            AccesoATurnos.Seleccion + "WHERE usuario_id = @u AND estado = 'abierto' AND empresa_id = @e AND sucursal_id = @s", AccesoATurnos.Mapa, ct, ("@u", sesion.UsuarioId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return turno is null ? Resultado.Fallo<TurnoDto>(ErroresCaja.TurnoNoAbiertoDelUsuario()) : Resultado.Correcto(await acceso.ComoDtoAsync(sesion, turno, ct));
    }

    /// <summary>Un turno ajeno responde igual que uno que no existe (§5.1, duda T5).</summary>
    public async Task<Resultado<TurnoDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var turno = await acceso.LeerAsync(sesion, id, null, ct);
        return turno is null || !await acceso.PuedeVerAsync(sesion, turno, ct) ? Resultado.Fallo<TurnoDto>(ErroresCaja.NoExiste()) : Resultado.Correcto(await acceso.ComoDtoAsync(sesion, turno, ct));
    }

    public async Task<Resultado<PaginaDeDatos<TurnoDto>>> ListarAsync(SesionActual sesion, FiltroDeTurnos filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.Estado is not null and not ("abierto" or "cerrado"))
        {
            return Resultado.Fallo<PaginaDeDatos<TurnoDto>>(ErroresCaja.DatoInvalido("estado", "Debe ser abierto o cerrado."));
        }

        // El cajero ve solo los suyos aunque pida otro cajero: el filtro por persona solo lo usa quien ve todos.
        var veTodos = await acceso.VeTodosAsync(ct);
        var cajero = veTodos ? filtro.CajeroId : sesion.UsuarioId;
        const string Condicion =
            "WHERE empresa_id = @e AND sucursal_id = @s AND (@u IS NULL OR usuario_id = @u) AND (@est IS NULL OR estado = @est) AND (@c IS NULL OR caja_id = @cj) "
            + "AND (@desde IS NULL OR abierto_en >= @desde) AND (@hasta IS NULL OR abierto_en <= @hasta) ";
        (string, object?)[] p =
        [
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", cajero), ("@est", filtro.Estado), ("@c", filtro.CajaId), ("@cj", filtro.CajaId),
            ("@desde", filtro.Desde is { } d ? Utiles.Truncar(d) : null), ("@hasta", filtro.Hasta is { } h ? Utiles.Truncar(h) : null),
        ];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM pos_turno " + Condicion, ct, p);
        var filas = await sql.ListarAsync(AccesoATurnos.Seleccion + Condicion + "ORDER BY abierto_en DESC, id DESC LIMIT @n OFFSET @o", AccesoATurnos.Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<TurnoDto>();
        foreach (var f in filas)
        {
            datos.Add(await acceso.ComoDtoAsync(sesion, f, ct));
        }

        return Resultado.Correcto(new PaginaDeDatos<TurnoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }
}

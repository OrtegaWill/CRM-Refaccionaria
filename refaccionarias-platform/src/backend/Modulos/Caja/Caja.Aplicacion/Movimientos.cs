using Plataforma.Caja.Contratos;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

public sealed record PeticionDeMovimiento(Guid? MovimientoId, string? Tipo, decimal? Importe, Guid? MotivoId, string? Observaciones);

/// <summary>
/// Entradas, salidas y retiros de efectivo del turno (SPEC-POS-001 §5.1, BR-POS-001). Solo sobre el turno abierto del propio usuario. Un movimiento nunca se edita ni se
/// borra: se corrige con el contrario. El turno se bloquea con <c>FOR UPDATE</c> para una salida o un retiro (dos retiros a la vez no pueden dejar el efectivo en negativo,
/// criterio 7) y con <c>FOR SHARE</c> para una entrada; el corte lo toma con <c>FOR UPDATE</c>, de modo que un movimiento en vuelo termina antes del corte o encuentra
/// el turno cerrado (criterio 4). El error de exceso no dice cuánto efectivo hay.
/// </summary>
public sealed class AdministrarMovimientos(
    IConexionOperacion operacion, ComandosSql sql, AccesoATurnos acceso, IMotivos motivos, IUsuarios usuarios, IPermisos permisos, RegistroDeCambios registro, IReloj reloj)
{
    /// <summary>El tipo del catálogo <c>motivos</c> de CORE que sirve para un movimiento de caja.</summary>
    public const string TipoDeMotivo = "movimientoCaja";

    private static readonly string[] Tipos = ["entrada", "salida", "retiro"];

    private const string Seleccion = "SELECT id, tipo, importe, motivo_id, observaciones, creado_por, creado_en, turno_id FROM pos_movimiento_caja ";

    private sealed record Fila(Guid Id, string Tipo, decimal Importe, Guid MotivoId, string? Observaciones, Guid? CreadoPor, DateTimeOffset CreadoEn, Guid TurnoId);

    private static Fila Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetDecimal(2), l.GetGuid(3), Lectura.TextoONulo(l, 4), Lectura.GuidONulo(l, 5), ComandosSql.Fecha(l, 6), l.GetGuid(7));

    private static MovimientoDto Dto(Fila f, IReadOnlyDictionary<Guid, UsuarioResumen> personas, IReadOnlyDictionary<Guid, string?>? motivos = null) =>
        new(f.Id, f.Tipo, f.Importe, new MotivoDeMovimientoDto(f.MotivoId, motivos?.GetValueOrDefault(f.MotivoId)), f.Observaciones, Lectura.Persona(personas, f.CreadoPor), f.CreadoEn);

    private async Task<IReadOnlyDictionary<Guid, string?>> DescripcionesAsync(Guid empresaId, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var d = new Dictionary<Guid, string?>();
        foreach (var id in ids.Distinct())
        {
            d[id] = await motivos.DescripcionAsync(empresaId, id, ct);
        }

        return d;
    }

    public async Task<Resultado<MovimientoDto>> RegistrarAsync(SesionActual sesion, Guid turnoId, PeticionDeMovimiento datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        var rechazado = false;
        var causa = ErroresCaja.CodigoMovimientoExcedeEfectivo;
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var id = Validacion.Identificador("movimientoId", datos.MovimientoId, errores);
                var importe = Validacion.Importe("importe", datos.Importe, false, errores);
                var observaciones = Validacion.Texto("observaciones", datos.Observaciones, 2000, false, errores);
                var tipo = datos.Tipo;
                if (tipo is null || !Tipos.Contains(tipo))
                {
                    errores.Add(new DetalleError("tipo", "Debe ser entrada, salida o retiro."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<MovimientoDto>(ErroresCaja.DatosInvalidos(errores));
                }

                if (datos.MotivoId is not { } motivoId || motivoId == Guid.Empty || !await motivos.ExisteActivoDeTipoAsync(sesion.EmpresaId, motivoId, TipoDeMotivo, ct))
                {
                    return Resultado.Fallo<MovimientoDto>(ErroresCaja.MovimientoMotivoRequerido());
                }

                // Retiros y salidas piden pos.movimiento.autorizar_retiro (SPEC-POS-001 N7, DEC-234; provisional): quien lo tiene autoriza con el propio acto, como en el corte,
                // y no se pide a otra persona. El permiso de consulta del corte no basta. La entrada no lo necesita.
                if (tipo != "entrada" && !await permisos.TieneAsync(PermisosDeCaja.MovimientoAutorizarRetiro, ct))
                {
                    rechazado = true;
                    causa = ErroresCaja.CodigoPermisoDenegado;
                    return Resultado.Fallo<MovimientoDto>(ErroresCaja.MovimientoRequiereAutorizacion());
                }

                // Un reintento con otra clave de idempotencia no duplica el dinero: el identificador de la terminal es la llave primaria (§5.1).
                var existente = await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (existente is not null)
                {
                    return Resultado.Fallo<MovimientoDto>(Repetido(existente, await usuarios.ObtenerAsync(new[] { existente.CreadoPor }.OfType<Guid>(), ct)));
                }

                var turno = await acceso.LeerAsync(sesion, turnoId, tipo == "entrada" ? "FOR SHARE" : "FOR UPDATE", ct);
                if (turno is null)
                {
                    return Resultado.Fallo<MovimientoDto>(ErroresCaja.NoExiste());
                }

                if (turno.Estado != "abierto" || turno.UsuarioId != sesion.UsuarioId)
                {
                    return Resultado.Fallo<MovimientoDto>(ErroresCaja.SinTurnoAbierto());
                }

                if (tipo != "entrada" && importe > await acceso.EfectivoAsync(sesion, turno, ct))
                {
                    rechazado = true;
                    return Resultado.Fallo<MovimientoDto>(ErroresCaja.MovimientoExcedeEfectivo());
                }

                var actor = Actor.De(sesion);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO pos_movimiento_caja (id, empresa_id, sucursal_id, turno_id, tipo, importe, motivo_id, observaciones, " + Utiles.ColumnasDeCreacion
                        + ") VALUES (@id, @e, @s, @t, @tipo, @imp, @m, @obs, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", turnoId), ("@tipo", tipo), ("@imp", importe), ("@m", motivoId), ("@obs", observaciones)));
                }
                catch (Exception ex) when (Utiles.EsLlave(ex, "PRIMARY"))
                {
                    var otro = (await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))!;
                    return Resultado.Fallo<MovimientoDto>(Repetido(otro, await usuarios.ObtenerAsync([sesion.UsuarioId], ct)));
                }

                var creado = (await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))!;

                // La bitácora y el evento llevan el movimiento, nunca el efectivo que había (corte a ciegas).
                await registro.BitacoraAsync(
                    "pos_movimiento_caja", id!.Value, "registrar", null,
                    new Dictionary<string, object?> { ["turnoId"] = turnoId, ["tipo"] = tipo, ["importe"] = importe, ["motivoId"] = motivoId, ["observaciones"] = observaciones, ["autorizadoPor"] = tipo == "entrada" ? null : sesion.UsuarioId }, ct);
                await registro.EventoAsync(
                    actor, EventosDeCaja.MovimientoRegistrado,
                    new { movimientoId = id, turnoId, cajaId = turno.CajaId, tipo, importe, motivoId, observaciones, creadoEn = creado.CreadoEn, autorizadoPor = tipo == "entrada" ? null : (Guid?)sesion.UsuarioId }, ct);
                return Resultado.Correcto(Dto(creado, await usuarios.ObtenerAsync([sesion.UsuarioId], ct), await DescripcionesAsync(sesion.EmpresaId, [motivoId], ct)));
            },
            cancelacion);

        // Un retiro rechazado por exceder el efectivo o por falta del permiso de autorizar queda en bitácora, en su propia transacción (la anterior se revirtió): repetirlo permite adivinar cuánto hay (DEC-153).
        // Lleva lo que se pidió, nunca el efectivo que había.
        if (rechazado)
        {
            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    await registro.BitacoraAsync(
                        "pos_movimiento_caja", datos.MovimientoId ?? Guid.Empty, "rechazar", null,
                        new Dictionary<string, object?>
                        {
                            ["turnoId"] = turnoId,
                            ["tipo"] = datos.Tipo,
                            ["importe"] = datos.Importe,
                            ["motivoId"] = datos.MotivoId,
                            ["observaciones"] = datos.Observaciones,
                            ["causa"] = causa,
                        }, ct);
                    return Resultado.Correcto();
                },
                cancelacion);
        }

        return resultado;
    }

    private static ErrorRegla Repetido(Fila f, IReadOnlyDictionary<Guid, UsuarioResumen> personas) =>
        new(ErroresCaja.CodigoMovimientoYaRegistrado, "Ese movimiento ya se registró.") { Datos = new Dictionary<string, object?> { ["movimiento"] = Dto(f, personas) } };

    public async Task<Resultado<PaginaDeDatos<MovimientoDto>>> ListarAsync(SesionActual sesion, Guid turnoId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var turno = await acceso.LeerAsync(sesion, turnoId, null, ct);
        if (turno is null || !await acceso.PuedeVerAsync(sesion, turno, ct))
        {
            return Resultado.Fallo<PaginaDeDatos<MovimientoDto>>(ErroresCaja.NoExiste());
        }

        const string Condicion = "WHERE turno_id = @t AND empresa_id = @e AND sucursal_id = @s ";
        (string, object?)[] p = [("@t", turnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM pos_movimiento_caja " + Condicion, ct, p);
        var filas = await sql.ListarAsync(Seleccion + Condicion + "ORDER BY creado_en, id LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var personas = await usuarios.ObtenerAsync(filas.Select(f => f.CreadoPor).OfType<Guid>().Distinct(), ct);
        var descripciones = await DescripcionesAsync(sesion.EmpresaId, filas.Select(f => f.MotivoId), ct);
        return Resultado.Correcto(new PaginaDeDatos<MovimientoDto>([.. filas.Select(f => Dto(f, personas, descripciones))], pagina.Pagina, pagina.Tamano, total));
    }
}

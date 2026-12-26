using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Aplicacion.Portal;

// SPEC-SYN-003 §6 (fila «Invitaciones»), §8.5 y §8.6; BR-CORE-003 (IT-804). Sin migración: cancelar deja la invitación vencida (D1).

/// <summary>Una invitación vista por el administrador: nunca lleva el código ni su resumen.</summary>
public sealed record InvitacionDelPortalDto(
    Guid Id, string Correo, string Tipo, string Estado, DateTimeOffset VenceEn, Guid? InvitadoPor, DateTimeOffset? UsadaEn, DateTimeOffset CreadoEn);

/// <summary>Listar las invitaciones de la organización de la sesión, con su estado derivado (pendiente, usada o vencida).</summary>
public sealed class ListarInvitaciones(ComandosSql sql, IReloj reloj, IPermisosDelPortal permisos)
{
    public const string Pendiente = "pendiente";
    public const string Usada = "usada";
    public const string Vencida = "vencida";

    public async Task<Resultado<PaginaDeDatos<InvitacionDelPortalDto>>> EjecutarAsync(
        SesionDePortal sesion, string? estado, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(pagina);
        if (!permisos.EnOrganizacion(sesion, PermisosDeCore.UsuarioAdministrar))
        {
            return Resultado.Fallo<PaginaDeDatos<InvitacionDelPortalDto>>(ErroresDeInvitaciones.PermisoDenegado);
        }

        var filtro = string.IsNullOrWhiteSpace(estado) ? null : estado.Trim();
        if (filtro is not null && filtro is not (Pendiente or Usada or Vencida))
        {
            return Resultado.Fallo<PaginaDeDatos<InvitacionDelPortalDto>>(ErroresCore.DatosInvalidos([new DetalleError("estado", "Use pendiente, usada o vencida.")]));
        }

        var ahora = Hora.Truncar(reloj.Ahora);
        const string Donde =
            "organizacion_id = @o AND (@e IS NULL OR (@e = 'usada' AND usada_en IS NOT NULL) OR (@e = 'pendiente' AND usada_en IS NULL AND vence_en > @ahora)"
            + " OR (@e = 'vencida' AND usada_en IS NULL AND vence_en <= @ahora))";
        (string, object?)[] parametros = [("@o", sesion.OrganizacionId), ("@e", filtro), ("@ahora", ahora)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM core_invitacion WHERE " + Donde, cancelacion, parametros);
        var filas = await sql.ListarAsync(
            "SELECT id, correo, tipo, vence_en, invitado_por, usada_en, creado_en FROM core_invitacion WHERE " + Donde
            + " ORDER BY creado_en DESC, id LIMIT @tamano OFFSET @saltar",
            l =>
            {
                var usada = ComandosSql.FechaONula(l, 5);
                var vence = ComandosSql.Fecha(l, 3);
                var derivado = usada is not null ? Usada : vence > ahora ? Pendiente : Vencida;
                return new InvitacionDelPortalDto(l.GetGuid(0), l.GetString(1), l.GetString(2), derivado, vence, ComandosSql.GuidONulo(l, 4), usada, ComandosSql.Fecha(l, 6));
            },
            cancelacion,
            [.. parametros, ("@tamano", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<InvitacionDelPortalDto>(filas, pagina.Pagina, pagina.Tamano, total));
    }
}

/// <summary>
/// Cancelar una invitación pendiente: la deja vencida (sin migración). Bloquea la fila antes de decidir, así una aceptación simultánea no gana después de
/// cancelar. Ya vencida: 204 sin segunda bitácora. Usada: 409. De otra organización o inexistente: 404.
/// </summary>
public sealed class CancelarInvitacion(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IPermisosDelPortal permisos)
{
    public Task<Resultado> EjecutarAsync(SesionDePortal sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!permisos.EnOrganizacion(sesion, PermisosDeCore.UsuarioAdministrar))
        {
            return Task.FromResult(Resultado.Fallo(ErroresDeInvitaciones.PermisoDenegado));
        }

        return operacion.EjecutarAsync(async ct =>
        {
            var ahora = Hora.Truncar(reloj.Ahora);
            var fila = await sql.PrimeroAsync(
                "SELECT usada_en, vence_en, tipo FROM core_invitacion WHERE id = @id AND organizacion_id = @o FOR UPDATE",
                l => new { Usada = ComandosSql.FechaONula(l, 0), Vence = ComandosSql.Fecha(l, 1), Tipo = l.GetString(2) },
                ct, ("@id", id), ("@o", sesion.OrganizacionId));
            if (fila is null)
            {
                return Resultado.Fallo(ErroresCore.NoExiste("Invitación"));
            }

            if (fila.Usada is not null)
            {
                return Resultado.Fallo(ErroresDelPortal.InvitacionYaUsada);
            }

            if (fila.Vence <= ahora)
            {
                return Resultado.Correcto();
            }

            // IT-917: la hora del cambio se toma al escribir, después de la espera por el bloqueo; si la invitación venció mientras esperaba, el UPDATE no toca nada.
            var alCancelar = Hora.Truncar(reloj.Ahora);
            var cambiadas = await sql.EjecutarAsync(
                "UPDATE core_invitacion SET vence_en = @ahora, version = version + 1 WHERE id = @id AND organizacion_id = @o AND usada_en IS NULL AND vence_en > @ahora",
                ct, ("@ahora", alCancelar), ("@id", id), ("@o", sesion.OrganizacionId));
            if (cambiadas == 0)
            {
                // Sin filas no hay bitácora ni cambio: se responde lo que dice el estado real (defensa en profundidad).
                var real = await sql.PrimeroAsync(
                    "SELECT usada_en FROM core_invitacion WHERE id = @id AND organizacion_id = @o FOR UPDATE",
                    l => new { Usada = ComandosSql.FechaONula(l, 0) }, ct, ("@id", id), ("@o", sesion.OrganizacionId));
                return real is null
                    ? Resultado.Fallo(ErroresCore.NoExiste("Invitación"))
                    : real.Usada is not null ? Resultado.Fallo(ErroresDelPortal.InvitacionYaUsada) : Resultado.Correcto();
            }

            ahora = alCancelar;
            await EscritorDeBitacora.EscribirAsync(
                operacion, "core_invitacion", id, "cancelar", EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["venceEn"] = fila.Vence }),
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["venceEn"] = ahora, ["tipo"] = fila.Tipo, ["canceladaPor"] = sesion.UsuarioId }),
                sesion.UsuarioId, null, null, ct, ahora: ahora);
            return Resultado.Correcto();
        }, cancelacion);
    }
}

internal static class ErroresDeInvitaciones
{
    public static ErrorRegla PermisoDenegado { get; } = new(ErroresDeCanal.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal.");
}

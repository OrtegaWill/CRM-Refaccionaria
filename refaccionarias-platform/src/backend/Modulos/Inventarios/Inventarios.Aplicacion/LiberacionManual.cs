using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>Cuerpo de <c>POST /inv/reservas/{id}/liberar</c>: <c>{ motivo, version }</c>.</summary>
public sealed record PeticionDeLiberacion(string? Motivo, int? Version);

/// <summary>Liberación manual de una reserva (SPEC-INV-001 §5.1): libera lo pendiente, queda en bitácora y publica <c>inv.reserva.liberada</c> para el módulo dueño del documento.</summary>
public sealed class LiberarReservaManual(IConexionOperacion operacion, ComandosSql sql, Reservas reservas, ConsultarExistencias consultas, RegistroDeCambios registro)
{
    public Task<Resultado<ReservaDto>> EjecutarAsync(SesionActual sesion, Guid id, PeticionDeLiberacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                var motivo = Validacion.Texto("motivo", datos.Motivo, 200, errores);
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ReservaDto>(errores.Any(e => e.Campo == "motivo") ? ErroresInventarios.ReservaMotivoRequerido() : ErroresInventarios.DatosInvalidos(errores));
                }

                var actual = await sql.ListarAsync(
                    "SELECT estado, version FROM inv_reserva WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => (Estado: l.GetString(0), Version: l.GetInt32(1)), ct,
                    ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (actual.Count == 0)
                {
                    return Resultado.Fallo<ReservaDto>(ErroresInventarios.NoExiste());
                }

                if (actual[0].Version != datos.Version)
                {
                    return Resultado.Fallo<ReservaDto>(ErroresInventarios.VersionObsoleta());
                }

                if (actual[0].Estado != EstadosDeReserva.Activa)
                {
                    return Resultado.Fallo<ReservaDto>(ErroresInventarios.ReservaTransicion());
                }

                var liberada = await reservas.LiberarAsync(Actor.De(sesion), [id], motivo, datos.Version, ct);
                if (!liberada.EsCorrecto)
                {
                    return Resultado.Fallo<ReservaDto>(liberada.Error!);
                }

                await registro.BitacoraAsync(
                    "inv_reserva", id, "liberar", new Dictionary<string, object?> { ["estado"] = EstadosDeReserva.Activa },
                    new Dictionary<string, object?> { ["estado"] = EstadosDeReserva.Liberada, ["motivo"] = motivo }, ct);
                return await consultas.ObtenerReservaAsync(sesion, id, ct);
            },
            cancelacion);
    }
}

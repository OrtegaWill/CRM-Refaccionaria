using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Comando del servidor <c>desbloquear-usuario --nombre-acceso &lt;n&gt;</c> (DEC-101). Quien tiene acceso al servidor ya es de
/// confianza, así que no hay sesión ni permiso: se libera la cuenta bloqueada por intentos o por tres bloqueos en un día y se
/// reinician sus contadores. No cambia la contraseña, no levanta un bloqueo puesto por un administrador (para eso existe la ruta) y
/// deja una fila en el historial de accesos con el motivo <c>desbloqueo_por_comando</c>. La política de bloqueo no se toca.
/// </summary>
public sealed class DesbloquearDesdeElServidor(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    IRepositorioSesiones sesiones,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<UsuarioDto>> EjecutarAsync(string? nombreAcceso, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var nombre = Usuario.NormalizarNombreAcceso(nombreAcceso, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.DatosInvalidos(errores));
                }

                var encontrados = await usuarios.BuscarPorNombreAccesoParaModificarAsync(nombre, ct);
                if (encontrados.Count == 0)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NoExiste("Usuario"));
                }

                if (encontrados.Count > 1)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NombreAccesoAmbiguo());
                }

                var usuario = encontrados[0];
                var ahora = reloj.Ahora;
                var liberado = usuario.LiberarBloqueoPorIntentos(ahora, OrigenDelCambio.Anonimo);
                if (!liberado.EsCorrecto)
                {
                    return Resultado.Fallo<UsuarioDto>(liberado.Error!);
                }

                try
                {
                    await usuarios.GuardarAsync(ct);
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.VersionObsoleta("Usuario"));
                }

                await sesiones.AgregarAsync(
                    Sesion.Rechazar(identificadores.Nuevo(), MotivosDeSesion.DesbloqueoPorComando, usuario.Id, null, null, ahora), ct);
                return Resultado.Correcto(UsuarioDto.De(usuario));
            },
            cancelacion);
}

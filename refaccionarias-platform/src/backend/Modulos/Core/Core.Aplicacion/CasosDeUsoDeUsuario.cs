using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Crea un usuario en una organización que existe (FR-CORE-004, UC-CORE-02). La contraseña se valida contra la política
/// y se guarda derivada; la cuenta nace con la obligación de cambiarla en el primer acceso (FR-CORE-005).
/// </summary>
public sealed class CrearUsuario(
    IConexionOperacion operacion,
    IRepositorioOrganizaciones organizaciones,
    IRepositorioUsuarios usuarios,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IOptions<OpcionesDeSesion> opciones)
{
    public Task<Resultado<UsuarioDto>> EjecutarAsync(
        Guid organizacionId,
        string? nombreAcceso,
        string? nombre,
        string? contrasena,
        OrigenDelCambio origen,
        CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (await organizaciones.BuscarAsync(organizacionId, ct) is null)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NoExiste("Organización"));
                }

                var configuracion = opciones.Value;
                // Se acumulan los errores de todos los campos para contestar todo de una vez.
                var errores = new List<DetalleError>();
                Usuario.ValidarDatos(nombreAcceso, nombre, errores);
                PoliticaDeContrasena.Validar("contrasena", contrasena, configuracion.LongitudMinimaContrasena, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.DatosInvalidos(errores));
                }

                // Se deriva solo cuando todo lo demás es válido: derivar cuesta decenas de milisegundos.
                var resumen = DerivacionDeContrasena.Derivar(contrasena!, configuracion.IteracionesContrasena);
                var creado = Usuario.Crear(identificadores.Nuevo(), organizacionId, nombreAcceso, nombre, resumen, reloj.Ahora, origen);
                if (!creado.EsCorrecto)
                {
                    return Resultado.Fallo<UsuarioDto>(creado.Error!);
                }

                var usuario = creado.Valor;
                if (await usuarios.ExisteNombreAccesoAsync(organizacionId, usuario.NombreAcceso, ct))
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NombreAccesoRepetido());
                }

                try
                {
                    await usuarios.AgregarAsync(usuario, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NombreAccesoRepetido());
                }

                return Resultado.Correcto(UsuarioDto.De(usuario));
            },
            cancelacion);
}

/// <summary>Cambio de estado de un usuario: bloquear, desbloquear o desactivar (FR-CORE-004). Efecto desde la siguiente petición (PS-06).</summary>
public abstract class CambiarEstadoDeUsuario(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    IReloj reloj)
{
    protected abstract Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen);

    public Task<Resultado<UsuarioDto>> EjecutarAsync(
        Guid organizacionId, Guid usuarioId, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var usuario = await usuarios.BuscarParaModificarAsync(organizacionId, usuarioId, ct);
                if (usuario is null)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NoExiste("Usuario"));
                }

                var aplicado = Aplicar(usuario, reloj.Ahora, origen);
                if (!aplicado.EsCorrecto)
                {
                    return Resultado.Fallo<UsuarioDto>(aplicado.Error!);
                }

                try
                {
                    await usuarios.GuardarAsync(ct);
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.VersionObsoleta("Usuario"));
                }

                return Resultado.Correcto(UsuarioDto.De(usuario));
            },
            cancelacion);
}

public sealed class BloquearUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, reloj)
{
    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.Bloquear(ahora, origen);
}

public sealed class DesbloquearUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, reloj)
{
    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.Desbloquear(ahora, origen);
}

public sealed class DesactivarUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, reloj)
{
    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.Desactivar(ahora, origen);
}

/// <summary>Crea un rol con su estructura mínima en una empresa de la organización (IT-005, T2). Los permisos del rol son del paso 4.</summary>
public sealed class CrearRol(
    IConexionOperacion operacion,
    IRepositorioEmpresas empresas,
    IRepositorioRoles roles,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<RolDto>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, string? nombre, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (await empresas.BuscarAsync(organizacionId, empresaId, ct) is null)
                {
                    return Resultado.Fallo<RolDto>(ErroresCore.NoExiste("Empresa"));
                }

                var creado = Rol.Crear(identificadores.Nuevo(), empresaId, nombre, esSemilla: false, reloj.Ahora, origen);
                if (!creado.EsCorrecto)
                {
                    return Resultado.Fallo<RolDto>(creado.Error!);
                }

                var rol = creado.Valor;
                if (await roles.ExisteNombreAsync(empresaId, rol.Nombre, ct))
                {
                    return Resultado.Fallo<RolDto>(ErroresCore.NombreDeRolRepetido());
                }

                try
                {
                    await roles.AgregarAsync(rol, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<RolDto>(ErroresCore.NombreDeRolRepetido());
                }

                return Resultado.Correcto(RolDto.De(rol));
            },
            cancelacion);
}

/// <summary>
/// Asigna un rol a un usuario con un alcance: la organización, una empresa o una sucursal (FR-CORE-004). El usuario, el rol y
/// el alcance deben ser de la misma organización; lo que es de otra se trata como inexistente (SPEC-CORE-001 §7).
/// </summary>
public sealed class AsignarRol(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    IRepositorioRoles roles,
    IRepositorioEmpresas empresas,
    IRepositorioSucursales sucursales,
    IRepositorioAsignaciones asignaciones,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<AsignacionRolDto>> EjecutarAsync(
        Guid organizacionId,
        Guid usuarioId,
        Guid rolId,
        TipoDeAlcance tipoAlcance,
        Guid alcanceId,
        OrigenDelCambio origen,
        CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (await usuarios.BuscarAsync(organizacionId, usuarioId, ct) is null)
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.NoExiste("Usuario"));
                }

                if (await roles.BuscarOrganizacionDelRolAsync(rolId, ct) != organizacionId)
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.NoExiste("Rol"));
                }

                if (!await AlcanceEsDeLaOrganizacionAsync(organizacionId, tipoAlcance, alcanceId, ct))
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.NoExiste("Alcance"));
                }

                if (await asignaciones.ExisteAsync(usuarioId, rolId, tipoAlcance, alcanceId, ct))
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.AsignacionRepetida());
                }

                var asignacion = AsignacionRol.Crear(identificadores.Nuevo(), usuarioId, rolId, tipoAlcance, alcanceId, reloj.Ahora, origen);
                try
                {
                    await asignaciones.AgregarAsync(asignacion, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.AsignacionRepetida());
                }

                return Resultado.Correcto(AsignacionRolDto.De(asignacion));
            },
            cancelacion);

    private async Task<bool> AlcanceEsDeLaOrganizacionAsync(Guid organizacionId, TipoDeAlcance tipo, Guid alcanceId, CancellationToken cancelacion) =>
        tipo switch
        {
            TipoDeAlcance.Organizacion => alcanceId == organizacionId,
            TipoDeAlcance.Empresa => await empresas.BuscarAsync(organizacionId, alcanceId, cancelacion) is not null,
            TipoDeAlcance.Sucursal => (await sucursales.BuscarUbicacionAsync(alcanceId, cancelacion))?.OrganizacionId == organizacionId,
            _ => false,
        };
}

/// <summary>
/// Cambio de la propia contraseña (FR-CORE-005). Pide la actual: una equivocada cuenta como fallo de acceso, para que un
/// token robado no sirva para adivinarla. La nueva cumple la política y levanta la obligación de cambiarla. Las demás
/// sesiones activas del usuario se cierran: quien tuviera la contraseña vieja no conserva el acceso; la actual sigue.
/// </summary>
public sealed class CambiarContrasena(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    IRepositorioSesiones sesiones,
    IReloj reloj,
    IOptions<OpcionesDeSesion> opciones)
{
    public Task<Resultado<ResultadoDeCambioDeContrasena>> EjecutarAsync(
        Guid organizacionId,
        Guid usuarioId,
        Guid? sesionActualId,
        string? contrasenaActual,
        string? contrasenaNueva,
        OrigenDelCambio origen,
        CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var configuracion = opciones.Value;
                var errores = new List<DetalleError>();
                PoliticaDeContrasena.Validar("contrasenaNueva", contrasenaNueva, configuracion.LongitudMinimaContrasena, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ResultadoDeCambioDeContrasena>(ErroresCore.DatosInvalidos(errores));
                }

                var usuario = await usuarios.BuscarParaModificarAsync(organizacionId, usuarioId, ct);
                if (usuario is null)
                {
                    return Resultado.Fallo<ResultadoDeCambioDeContrasena>(ErroresCore.NoExiste("Usuario"));
                }

                var ahora = reloj.Ahora;
                if (usuario.TieneBloqueoTemporal(ahora))
                {
                    return Resultado.Correcto(ResultadoDeCambioDeContrasena.BloqueoTemporal);
                }

                if (!DerivacionDeContrasena.Verificar(contrasenaActual ?? string.Empty, usuario.ResumenContrasena))
                {
                    usuario.RegistrarFalloDeAcceso(ahora, configuracion.Bloqueo, origen);
                    await usuarios.GuardarAsync(ct);
                    return Resultado.Correcto(ResultadoDeCambioDeContrasena.ContrasenaActualIncorrecta);
                }

                usuario.CambiarContrasena(DerivacionDeContrasena.Derivar(contrasenaNueva!, configuracion.IteracionesContrasena), ahora, origen);
                foreach (var otra in (await sesiones.ListarActivasParaModificarAsync(usuarioId, ct)).Where(x => x.Id != sesionActualId))
                {
                    otra.Cerrar(MotivosDeSesion.ContrasenaCambiada, ahora, origen);
                }

                try
                {
                    await usuarios.GuardarAsync(ct);
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo<ResultadoDeCambioDeContrasena>(ErroresCore.VersionObsoleta("Usuario"));
                }

                return Resultado.Correcto(ResultadoDeCambioDeContrasena.Cambiada);
            },
            cancelacion);
}

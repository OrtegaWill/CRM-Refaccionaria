using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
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

/// <summary>
/// Cambio de estado de un usuario: bloquear, desbloquear, desactivar o reactivar (FR-CORE-004, DEC-080). Efecto desde la
/// siguiente petición (PS-06). Si el cambio puede dejar a una empresa sin administrador, se revisa dentro de la misma
/// transacción y se revierte (SPEC-CORE-001 §7).
/// </summary>
public abstract class CambiarEstadoDeUsuario(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    GuardiaDeAdministradores guardia,
    IReloj reloj)
{
    /// <summary>Verdadero si el cambio quita la capacidad de administrar (bloquear o desactivar).</summary>
    protected virtual bool PuedeQuitarAdministrador => false;

    protected abstract Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen);

    public Task<Resultado<UsuarioDto>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, Guid usuarioId, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var usuario = await usuarios.BuscarDeEmpresaParaModificarAsync(organizacionId, empresaId, usuarioId, ct);
                if (usuario is null)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NoExiste("Usuario"));
                }

                var antes = PuedeQuitarAdministrador
                    ? await guardia.TomarAsync(usuarioId, ct)
                    : null;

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

                if (antes is not null && !await guardia.ConservaAsync(antes, ct))
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.UltimoAdministrador());
                }

                return Resultado.Correcto(UsuarioDto.De(usuario));
            },
            cancelacion);
}

public sealed class BloquearUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, GuardiaDeAdministradores guardia, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, guardia, reloj)
{
    protected override bool PuedeQuitarAdministrador => true;

    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.Bloquear(ahora, origen);
}

public sealed class DesbloquearUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, GuardiaDeAdministradores guardia, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, guardia, reloj)
{
    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.Desbloquear(ahora, origen);
}

public sealed class DesactivarUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, GuardiaDeAdministradores guardia, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, guardia, reloj)
{
    protected override bool PuedeQuitarAdministrador => true;

    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.Desactivar(ahora, origen);
}

/// <summary>Un administrador reactiva a un usuario desactivado (DEC-080, confirmada en DEC-083). Nada se borró: conserva su historia.</summary>
public sealed class ReactivarUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, GuardiaDeAdministradores guardia, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, guardia, reloj)
{
    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.Reactivar(ahora, origen);
}

/// <summary>Edita el nombre de un usuario con la versión que el cliente leyó (FR-CORE-004).</summary>
public sealed class EditarUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, IReloj reloj)
{
    public Task<Resultado<UsuarioDto>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, Guid usuarioId, int versionEsperada, string? nombre, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var usuario = await usuarios.BuscarDeEmpresaParaModificarAsync(organizacionId, empresaId, usuarioId, ct);
                if (usuario is null)
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NoExiste("Usuario"));
                }

                var editado = usuario.Editar(versionEsperada, nombre, reloj.Ahora, origen);
                if (!editado.EsCorrecto)
                {
                    return Resultado.Fallo<UsuarioDto>(editado.Error!);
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

/// <summary>
/// Asigna un rol a un usuario con un alcance (FR-CORE-004). El usuario es de la organización; el rol, de la empresa de la sesión
/// (un rol de otra empresa, o uno semilla, se trata como inexistente para quien administra: SPEC-CORE-001 §7). El alcance debe
/// estar dentro de la empresa del rol: la empresa o una de sus sucursales; la organización se rechaza con 422 y otra empresa o
/// una sucursal de otra empresa responde como inexistente (DEC-080, DEC-091).
/// </summary>
public sealed class AsignarRol(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    IRepositorioRoles roles,
    IRepositorioSucursales sucursales,
    IRepositorioAsignaciones asignaciones,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    // solicitante: los permisos de quien asigna; el rol no puede contener nada que él no tenga (DEC-091, punto 2).
    public Task<Resultado<AsignacionRolDto>> EjecutarAsync(
        Guid organizacionId,
        Guid empresaId,
        Guid usuarioId,
        Guid rolId,
        TipoDeAlcance tipoAlcance,
        Guid alcanceId,
        ConjuntoDePermisos solicitante,
        OrigenDelCambio origen,
        CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (await usuarios.BuscarDeEmpresaAsync(organizacionId, empresaId, usuarioId, ct) is null)
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.NoExiste("Usuario"));
                }

                var rol = await roles.BuscarVisibleAsync(empresaId, rolId, ct);
                if (rol is null)
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.NoExiste("Rol"));
                }

                // Un rol semilla no tiene empresa: no se asigna, se copia primero (DEC-080).
                if (rol.EmpresaId is not { } empresaDelRol)
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.AsignacionFueraDeLaEmpresa());
                }

                var dentro = await AlcanceDeLaEmpresaAsync(organizacionId, empresaDelRol, tipoAlcance, alcanceId, ct);
                if (dentro is null)
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.NoExiste("Alcance"));
                }

                if (!dentro.Value)
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.AsignacionFueraDeLaEmpresa());
                }

                var concedidos = await roles.PermisosDelRolAsync(rolId, ct);
                if (ControlDeEscalada.Excede(solicitante, concedidos.Select(c => (c.Permiso, c.Limite))))
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.EscaladaDePermisos());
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

    /// <returns>Nulo si el alcance no existe para quien asigna (inexistente o de otra empresa); verdadero si está dentro de la empresa del rol; falso si es la organización.</returns>
    private async Task<bool?> AlcanceDeLaEmpresaAsync(Guid organizacionId, Guid empresaDelRol, TipoDeAlcance tipo, Guid alcanceId, CancellationToken cancelacion)
    {
        switch (tipo)
        {
            case TipoDeAlcance.Organizacion:
                return alcanceId == organizacionId ? false : null;
            case TipoDeAlcance.Empresa:
                // Otra empresa, aunque sea de la misma organización, no existe para quien asigna (DEC-091 y DEC-076 A): la
                // respuesta no distingue una empresa ajena de una inexistente.
                return alcanceId == empresaDelRol && await sucursales.ExisteEmpresaAsync(organizacionId, alcanceId, cancelacion) ? true : null;
            case TipoDeAlcance.Sucursal:
                var ubicacion = await sucursales.BuscarUbicacionAsync(alcanceId, cancelacion);
                return ubicacion?.OrganizacionId == organizacionId && ubicacion.EmpresaId == empresaDelRol ? true : null;
            default:
                return null;
        }
    }
}

/// <summary>
/// Quita una asignación de rol (cambio de rol, efecto inmediato: SPEC-CORE-001 §8). El rol debe ser de la empresa de la sesión.
/// Si con ello la empresa se queda sin administrador, se revierte (SPEC-CORE-001 §7).
/// </summary>
public sealed class QuitarAsignacion(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    IRepositorioRoles roles,
    IRepositorioAsignaciones asignaciones,
    GuardiaDeAdministradores guardia)
{
    public Task<Resultado> EjecutarAsync(
        Guid organizacionId, Guid empresaId, Guid usuarioId, Guid asignacionId, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (await usuarios.BuscarDeEmpresaAsync(organizacionId, empresaId, usuarioId, ct) is null)
                {
                    return Resultado.Fallo(ErroresCore.NoExiste("Usuario"));
                }

                var asignacion = await asignaciones.BuscarParaModificarAsync(usuarioId, asignacionId, ct);
                var rol = asignacion is null ? null : await roles.BuscarVisibleAsync(empresaId, asignacion.RolId, ct);
                if (asignacion is null || rol?.EmpresaId != empresaId)
                {
                    return Resultado.Fallo(ErroresCore.NoExiste("Asignación"));
                }

                var antes = await guardia.TomarDeEmpresasAsync([empresaId], ct);
                await asignaciones.QuitarAsync(asignacion, ct);
                return await guardia.ConservaAsync(antes, ct)
                    ? Resultado.Correcto()
                    : Resultado.Fallo(ErroresCore.UltimoAdministrador());
            },
            cancelacion);
}

/// <summary>
/// Evita que una empresa se quede sin administrador (SPEC-CORE-001 §7). Administrador de una empresa: usuario activo con una
/// asignación, con alcance de toda la empresa, de un rol de esa empresa que concede <c>core.usuario.administrar</c> y
/// <c>core.rol.administrar</c>. Toda operación que puede quitar a uno toma primero el bloqueo de la empresa (así dos operaciones
/// simultáneas se ejecutan en fila y la segunda ve lo que dejó la primera), cuenta antes, aplica su cambio y revisa después:
/// si había alguno y ya no queda ninguno, la operación se revierte.
/// </summary>
public sealed class GuardiaDeAdministradores(IRepositorioEmpresas empresas, IRepositorioAsignaciones asignaciones)
{
    /// <summary>Bloquea las empresas que el usuario administra hoy y cuenta sus administradores.</summary>
    public async Task<IReadOnlyDictionary<Guid, int>> TomarAsync(Guid usuarioId, CancellationToken cancelacion)
    {
        var bloqueadas = new HashSet<Guid>();
        var cuentas = new Dictionary<Guid, int>();
        while (true)
        {
            // Entre leer las empresas y bloquearlas otra operación pudo hacer administrador al usuario de otra más: se repite
            // hasta que el conjunto no cambie.
            var pendientes = (await asignaciones.EmpresasQueAdministraAsync(usuarioId, cancelacion)).Where(e => !bloqueadas.Contains(e)).Order().ToList();
            if (pendientes.Count == 0)
            {
                return cuentas;
            }

            foreach (var empresa in pendientes)
            {
                await empresas.BloquearAsync(empresa, cancelacion);
                bloqueadas.Add(empresa);
            }

            // Las cuentas se toman con todas las empresas ya bloqueadas, para que reflejen lo último confirmado.
            foreach (var empresa in bloqueadas)
            {
                cuentas[empresa] = await asignaciones.ContarAdministradoresAsync(empresa, cancelacion);
            }
        }
    }

    public async Task<IReadOnlyDictionary<Guid, int>> TomarDeEmpresasAsync(IEnumerable<Guid> idsDeEmpresas, CancellationToken cancelacion)
    {
        var cuentas = new Dictionary<Guid, int>();
        foreach (var empresa in idsDeEmpresas.Distinct().Order())
        {
            await empresas.BloquearAsync(empresa, cancelacion);
        }

        foreach (var empresa in idsDeEmpresas.Distinct())
        {
            cuentas[empresa] = await asignaciones.ContarAdministradoresAsync(empresa, cancelacion);
        }

        return cuentas;
    }

    /// <returns>Falso si alguna empresa tenía administradores y ahora no tiene ninguno.</returns>
    public async Task<bool> ConservaAsync(IReadOnlyDictionary<Guid, int> antes, CancellationToken cancelacion)
    {
        foreach (var (empresa, cuenta) in antes)
        {
            if (cuenta > 0 && await asignaciones.ContarAdministradoresAsync(empresa, cancelacion) == 0)
            {
                return false;
            }
        }

        return true;
    }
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

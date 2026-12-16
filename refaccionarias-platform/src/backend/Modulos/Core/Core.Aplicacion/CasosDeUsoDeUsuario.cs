using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Licencias;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Crea un usuario en una organización que existe (FR-CORE-004, UC-CORE-02). La contraseña se valida contra la política de
/// DEC-085 y se guarda derivada; es una contraseña temporal: la cuenta nace con la obligación de cambiarla en el primer acceso
/// (FR-CORE-005) y la temporal vence a las 48 horas. La empresa de la sesión queda como empresa de origen del usuario (DEC-091).
/// Un nombre de acceso que ya existe en otra empresa responde como un dato inválido, sin decir que existe (IT-015, pendiente D).
/// </summary>
public sealed class CrearUsuario(
    IConexionOperacion operacion,
    IRepositorioOrganizaciones organizaciones,
    IRepositorioUsuarios usuarios,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IGeneradorDeContrasenaTemporal generador,
    IOptions<OpcionesDeSesion> opciones)
{
    private const int IntentosDeGeneracion = 20;

    /// <summary>Alta con una contraseña elegida por quien llama (la política se valida). La usan las pruebas y las cargas de datos.</summary>
    public async Task<Resultado<UsuarioDto>> EjecutarAsync(
        Guid organizacionId,
        Guid empresaId,
        string? nombreAcceso,
        string? nombre,
        string? contrasena,
        OrigenDelCambio origen,
        CancellationToken cancelacion)
    {
        var r = await CrearAsync(organizacionId, empresaId, nombreAcceso, nombre, contrasena, origen, cancelacion);
        return r.EsCorrecto ? Resultado.Correcto(r.Valor.Usuario) : Resultado.Fallo<UsuarioDto>(r.Error!);
    }

    /// <summary>
    /// Alta con la contraseña temporal generada por el servidor (DEC-085): cumple la política, vence a las 48 horas y se entrega una
    /// sola vez en el resultado. Es la que usa la ruta <c>POST /core/usuarios</c>.
    /// </summary>
    public Task<Resultado<UsuarioConTemporal>> EjecutarConTemporalAsync(
        Guid organizacionId, Guid empresaId, string? nombreAcceso, string? nombre, OrigenDelCambio origen, CancellationToken cancelacion) =>
        CrearAsync(organizacionId, empresaId, nombreAcceso, nombre, null, origen, cancelacion);

    private Task<Resultado<UsuarioConTemporal>> CrearAsync(
        Guid organizacionId,
        Guid empresaId,
        string? nombreAcceso,
        string? nombre,
        string? contrasenaElegida,
        OrigenDelCambio origen,
        CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (await organizaciones.BuscarAsync(organizacionId, ct) is null)
                {
                    return Resultado.Fallo<UsuarioConTemporal>(ErroresCore.NoExiste("Organización"));
                }

                var configuracion = opciones.Value;
                // Se acumulan los errores de todos los campos para contestar todo de una vez.
                var errores = new List<DetalleError>();
                Usuario.ValidarDatos(nombreAcceso, nombre, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<UsuarioConTemporal>(ErroresCore.DatosInvalidos(errores));
                }

                var contrasena = contrasenaElegida;
                if (contrasena is null)
                {
                    contrasena = GenerarQueCumpla(nombreAcceso, configuracion);
                }

                var politica = new List<DetalleError>();
                PoliticaDeContrasena.Validar(
                    "contrasena", contrasena, nombreAcceso, configuracion.LongitudMinimaContrasena, configuracion.LongitudMaximaContrasena, politica);
                if (politica.Count > 0)
                {
                    return Resultado.Fallo<UsuarioConTemporal>(
                        ErroresCore.ContrasenaNoCumplePolitica(politica, configuracion.LongitudMinimaContrasena, configuracion.LongitudMaximaContrasena));
                }

                // Se deriva solo cuando todo lo demás es válido: derivar cuesta decenas de milisegundos. Se deriva antes de buscar el
                // nombre repetido para que el tiempo de la respuesta no distinga si el nombre existe.
                var resumen = DerivacionDeContrasena.Derivar(contrasena, configuracion.IteracionesContrasena);
                var ahora = reloj.Ahora;
                var venceEn = ahora + configuracion.VigenciaTemporal;
                var creado = Usuario.Crear(identificadores.Nuevo(), organizacionId, empresaId, nombreAcceso, nombre, resumen, venceEn, ahora, origen);
                if (!creado.EsCorrecto)
                {
                    return Resultado.Fallo<UsuarioConTemporal>(creado.Error!);
                }

                var usuario = creado.Valor;
                if (await usuarios.ExisteNombreAccesoAsync(organizacionId, usuario.NombreAcceso, ct))
                {
                    return Resultado.Fallo<UsuarioConTemporal>(
                        await usuarios.ExisteNombreAccesoEnEmpresaAsync(organizacionId, empresaId, usuario.NombreAcceso, ct)
                            ? ErroresCore.NombreAccesoRepetido()
                            : ErroresCore.NombreAccesoNoDisponible());
                }

                try
                {
                    await usuarios.AgregarAsync(usuario, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    // Una carrera: ya no se sabe de qué empresa es el otro. Se responde sin decir que el nombre existe.
                    return Resultado.Fallo<UsuarioConTemporal>(ErroresCore.NombreAccesoNoDisponible());
                }

                return Resultado.Correcto(new UsuarioConTemporal(UsuarioDto.De(usuario), contrasenaElegida is null ? contrasena : null, venceEn));
            },
            cancelacion);

    private string GenerarQueCumpla(string? nombreAcceso, OpcionesDeSesion configuracion)
    {
        for (var intento = 0; intento < IntentosDeGeneracion; intento++)
        {
            var candidata = generador.Generar();
            var errores = new List<DetalleError>();
            PoliticaDeContrasena.Validar("contrasena", candidata, nombreAcceso, configuracion.LongitudMinimaContrasena, configuracion.LongitudMaximaContrasena, errores);
            if (errores.Count == 0)
            {
                return candidata;
            }
        }

        throw new InvalidOperationException("El generador de contraseñas temporales no produjo ninguna que cumpla la política.");
    }
}

/// <summary>El alta con temporal generada: el usuario, la contraseña temporal (una sola vez) y su vencimiento. La temporal es nula si la eligió quien llama.</summary>
public sealed record UsuarioConTemporal(UsuarioDto Usuario, string? ContrasenaTemporal, DateTimeOffset VenceEn);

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

    /// <summary>Lo que se comprueba antes de aplicar el cambio, en la misma transacción. Por omisión, nada.</summary>
    protected virtual Task<Resultado> AntesDeAplicarAsync(Guid organizacionId, Usuario usuario, CancellationToken ct) => Task.FromResult(Resultado.Correcto());

    public Task<Resultado<UsuarioDto>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, Guid usuarioId, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var usuario = await usuarios.BuscarDeEmpresaParaModificarAsync(organizacionId, empresaId, usuarioId, ct);

                // DEC-102: sin autoridad sobre todas las empresas del usuario, responde igual que un usuario inexistente.
                if (usuario is null || (origen.UsuarioId is { } solicitante && !await guardia.AdministraTodasLasEmpresasDeAsync(solicitante, usuarioId, ct)))
                {
                    return Resultado.Fallo<UsuarioDto>(ErroresCore.NoExiste("Usuario"));
                }

                var antes = PuedeQuitarAdministrador
                    ? await guardia.TomarAsync(usuarioId, ct)
                    : null;

                var previo = await AntesDeAplicarAsync(organizacionId, usuario, ct);
                if (!previo.EsCorrecto)
                {
                    return Resultado.Fallo<UsuarioDto>(previo.Error!);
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

/// <summary>
/// Desbloqueo con el central activo (SPEC-SYN-002 §5, IT-511): el bloqueo por intentos es de la sucursal y se levanta aquí; el que puso un
/// administrador es estado del usuario, lo administra el central y responde <c>core.usuario.bloqueo_puesto_por_administrador</c>, que la
/// ruta traduce a <c>syn.dato.lo_administra_el_central</c>.
/// </summary>
public sealed class LiberarBloqueoDeUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, GuardiaDeAdministradores guardia, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, guardia, reloj)
{
    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.LiberarBloqueoPorIntentos(ahora, origen);
}

public sealed class DesactivarUsuario(IConexionOperacion operacion, IRepositorioUsuarios usuarios, GuardiaDeAdministradores guardia, IReloj reloj)
    : CambiarEstadoDeUsuario(operacion, usuarios, guardia, reloj)
{
    protected override bool PuedeQuitarAdministrador => true;

    protected override Resultado Aplicar(Usuario usuario, DateTimeOffset ahora, OrigenDelCambio origen) =>
        usuario.Desactivar(ahora, origen);
}

/// <summary>
/// Un administrador reactiva a un usuario desactivado (DEC-080, confirmada en DEC-083). Nada se borró: conserva su historia. Si conserva roles,
/// vuelve a contar para el tope <c>usuarios</c> de la licencia y se consulta antes de guardar (SPEC-SYN-004 §5.3; IT-685).
/// </summary>
public sealed class ReactivarUsuario(
    IConexionOperacion operacion, IRepositorioUsuarios usuarios, GuardiaDeAdministradores guardia, IReloj reloj, TopesDeLicencia licencias)
    : CambiarEstadoDeUsuario(operacion, usuarios, guardia, reloj)
{
    // Solo un desactivado se reactiva; en otro estado responde la transición inválida, sin preguntar a la licencia.
    protected override Task<Resultado> AntesDeAplicarAsync(Guid organizacionId, Usuario usuario, CancellationToken ct) =>
        usuario.Estado == EstadoDeUsuario.Desactivado
            ? licencias.PuedeReactivarUsuarioAsync(usuario.Id, organizacionId, ct)
            : Task.FromResult(Resultado.Correcto());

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
    IGeneradorIdentificador identificadores,
    IPermisosDeAdministracion administracion,
    TopesDeLicencia licencias)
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

                // Defensa interna (IT-015, DEC-091): por la API no se llega aquí. Administrar usuarios exige alcance de toda la empresa
                // (DEC-099, punto 8), y con él cualquier alcance de la empresa o de una de sus sucursales se alcanza; un alcance de organización
                // responde antes «fuera de la empresa». Solo se llega con un llamador interno cuyo origen tenga un alcance menor (la prueba
                // AC_IT015_5 llama a este caso de uso directo). Se conserva para que una futura ruta o proceso que asigne no escale alcance.
                if (origen.UsuarioId is { } solicitanteId && !await AlcanceAlcanzaAsync(solicitanteId, empresaDelRol, tipoAlcance, alcanceId, ct))
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.AlcanceExcedeElPropio());
                }

                var concedidos = await roles.PermisosDelRolAsync(rolId, ct);
                if (ControlDeEscalada.Excede(solicitante, concedidos.Select(c => (c.Permiso, c.Limite))))
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.EscaladaDePermisos());
                }

                // Un permiso que exige alcance de empresa no se concede con alcance de sucursal: se rechaza aquí con un 422 claro.
                if (tipoAlcance == TipoDeAlcance.Sucursal)
                {
                    var exigen = concedidos.Select(c => c.Permiso).Where(administracion.ExigeAlcanceDeEmpresa).Order(StringComparer.Ordinal).ToList();
                    if (exigen.Count > 0)
                    {
                        return Resultado.Fallo<AsignacionRolDto>(ErroresCore.PermisoExigeAlcanceDeEmpresa(exigen));
                    }
                }

                if (await asignaciones.ExisteAsync(usuarioId, rolId, tipoAlcance, alcanceId, ct))
                {
                    return Resultado.Fallo<AsignacionRolDto>(ErroresCore.AsignacionRepetida());
                }

                // IT-685 (SPEC-SYN-004 §5.3 y §8): con el rol, el usuario empieza a contar en el alcance; el tope se consulta antes de guardar.
                var cabe = await licencias.PuedeAsignarRolAsync(
                    usuarioId, organizacionId, empresaDelRol, tipoAlcance == TipoDeAlcance.Sucursal ? alcanceId : null, ct);
                if (!cabe.EsCorrecto)
                {
                    return Resultado.Fallo<AsignacionRolDto>(cabe.Error!);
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

    /// <summary>
    /// El alcance que se pide no es mayor que el de quien asigna (DEC-099, punto 8). El alcance de quien asigna es el de sus
    /// asignaciones de roles de la empresa que conceden <c>core.usuario.administrar</c>: toda la empresa cubre la empresa y
    /// cualquiera de sus sucursales; una sola sucursal solo cubre esa sucursal.
    /// </summary>
    private async Task<bool> AlcanceAlcanzaAsync(Guid solicitanteId, Guid empresaDelRol, TipoDeAlcance tipo, Guid alcanceId, CancellationToken cancelacion)
    {
        var propias = (await asignaciones.EvaluablesDelUsuarioAsync(solicitanteId, cancelacion))
            .Where(a => a.RolEmpresaId == empresaDelRol && a.Concesiones.Any(c => c.Permiso == PermisosDeCore.UsuarioAdministrar))
            .ToList();
        return tipo switch
        {
            TipoDeAlcance.Organizacion => propias.Any(a => a.Tipo == TipoDeAlcance.Organizacion),
            TipoDeAlcance.Empresa => propias.Any(a => a.Tipo is TipoDeAlcance.Empresa or TipoDeAlcance.Organizacion),
            _ => propias.Any(a => a.Tipo is TipoDeAlcance.Empresa or TipoDeAlcance.Organizacion || (a.Tipo == TipoDeAlcance.Sucursal && a.AlcanceId == alcanceId)),
        };
    }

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
    /// <summary>
    /// DEC-102: restablecer la contraseña, bloquear, desbloquear, desactivar y reactivar a un usuario con roles en varias empresas
    /// exige que quien lo hace administre usuarios con alcance de empresa en <b>todas</b> las empresas donde el usuario tiene
    /// asignaciones; si no, nadie le toca la cuenta a otra empresa. Quien administra una empresa es quien tiene una asignación con
    /// alcance de toda la empresa (o, en datos anteriores a DEC-080, de la organización) a un rol de ella que concede
    /// <see cref="PermisosDeCore.UsuarioAdministrar"/>. Un usuario sin asignaciones no tiene empresas: lo decide la visibilidad.
    /// </summary>
    public async Task<bool> AdministraTodasLasEmpresasDeAsync(Guid solicitanteId, Guid usuarioId, CancellationToken cancelacion)
    {
        var delUsuario = (await asignaciones.EmpresasConAsignacionesAsync(usuarioId, cancelacion)).ToHashSet();
        if (delUsuario.Count == 0)
        {
            return true;
        }

        var quePuedeAdministrar = (await asignaciones.EvaluablesDelUsuarioAsync(solicitanteId, cancelacion))
            .Where(a => a.RolEmpresaId is not null
                && a.Concesiones.Any(c => c.Permiso == PermisosDeCore.UsuarioAdministrar)
                && ((a.Tipo == TipoDeAlcance.Empresa && a.AlcanceId == a.RolEmpresaId) || a.Tipo == TipoDeAlcance.Organizacion))
            .Select(a => a.RolEmpresaId!.Value).ToHashSet();
        return delUsuario.IsSubsetOf(quePuedeAdministrar);
    }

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
/// token robado no sirva para adivinarla. La nueva cumple la política de DEC-085 (largo, sin el nombre de acceso, no común y no
/// igual a la actual ni a la anterior) y levanta la obligación de cambiarla. La regla «repetida» se revisa después de verificar la
/// actual: antes, un token robado podría usarla para comprobar candidatos sin que contara como fallo. Las demás sesiones activas
/// del usuario se cierran: quien tuviera la contraseña vieja no conserva el acceso; la actual sigue.
/// </summary>
public sealed class CambiarContrasena(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    IRepositorioSesiones sesiones,
    IRepositorioSucursales sucursales,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IOptions<OpcionesDeSesion> opciones,
    IEventos eventos)
{
    private readonly AccesosDeSesion _accesos = new(eventos, sucursales);

    public Task<Resultado<ResultadoDeCambioDeContrasena>> EjecutarAsync(
        SesionActual sesion,
        string? contrasenaActual,
        string? contrasenaNueva,
        CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var origen = new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var configuracion = opciones.Value;
                var usuario = await usuarios.BuscarParaAutenticarPorIdAsync(sesion.OrganizacionId, sesion.UsuarioId, ct);
                if (usuario is null)
                {
                    return Resultado.Fallo<ResultadoDeCambioDeContrasena>(ErroresCore.NoExiste("Usuario"));
                }

                var errores = new List<DetalleError>();
                PoliticaDeContrasena.Validar(
                    "contrasenaNueva", contrasenaNueva, usuario.NombreAcceso, configuracion.LongitudMinimaContrasena, configuracion.LongitudMaximaContrasena, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ResultadoDeCambioDeContrasena>(
                        ErroresCore.ContrasenaNoCumplePolitica(errores, configuracion.LongitudMinimaContrasena, configuracion.LongitudMaximaContrasena));
                }

                var ahora = reloj.Ahora;
                if (usuario.TieneBloqueoTemporal(ahora))
                {
                    return Resultado.Correcto(ResultadoDeCambioDeContrasena.BloqueoTemporal);
                }

                var actual = contrasenaActual ?? string.Empty;
                if (actual.Length > PoliticaDeContrasena.LongitudMaxima || !DerivacionDeContrasena.Verificar(actual, usuario.ResumenContrasena))
                {
                    var ubicacion = await sucursales.BuscarUbicacionAsync(sesion.SucursalId, ct);
                    var fallo = usuario.RegistrarFalloDeAcceso(
                        ahora, configuracion.PoliticaDeBloqueo, ZonaDelNegocio.DiaLocal(ahora, ubicacion?.ZonaHoraria), origen);
                    await usuarios.GuardarAsync(ct);
                    await RegistroDeBloqueos.AnotarAsync(fallo, sesiones, identificadores, usuario.Id, sesion.SucursalId, sesion.DispositivoId, ahora, ct, _accesos);
                    return Resultado.Correcto(ResultadoDeCambioDeContrasena.ContrasenaActualIncorrecta);
                }

                if (PoliticaDeContrasena.EsRepetida(contrasenaNueva!, usuario.ResumenContrasena, usuario.ResumenContrasenaAnterior))
                {
                    return Resultado.Fallo<ResultadoDeCambioDeContrasena>(ErroresCore.ContrasenaNoCumplePolitica(
                        [new DetalleError("contrasenaNueva", PoliticaDeContrasena.ReglaRepetida)],
                        configuracion.LongitudMinimaContrasena,
                        configuracion.LongitudMaximaContrasena));
                }

                usuario.CambiarContrasena(DerivacionDeContrasena.Derivar(contrasenaNueva!, configuracion.IteracionesContrasena), ahora, origen);
                var cerradas = (await sesiones.ListarActivasParaModificarAsync(usuario.Id, ct)).Where(x => x.Id != sesion.SesionId).ToList();
                foreach (var otra in cerradas)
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

                // Cada sesión cerrada sale como core.sesion.registrada «cerrada», en la misma transacción (IT-690).
                await _accesos.CerradasAsync(cerradas, ahora, ct);
                return Resultado.Correcto(ResultadoDeCambioDeContrasena.Cambiada);
            },
            cancelacion);
    }
}

/// <summary>La contraseña temporal que recibe el administrador, con su vencimiento. Se muestra una sola vez.</summary>
public sealed record ContrasenaTemporalEmitida(string ContrasenaTemporal, DateTimeOffset VenceEn);

/// <summary>
/// Un administrador restablece la contraseña de un usuario de su empresa con una temporal (DEC-085; DEC-099, punto 11). La
/// temporal es aleatoria, de 8 caracteres, cumple la política y no repite la actual ni la anterior; se muestra una sola vez y en
/// la base queda derivada. La cuenta debe cambiarla antes de seguir y la temporal vence en 48 horas. Se cierran todas las sesiones
/// del usuario y se reinician los contadores. El usuario se busca con la visibilidad de DEC-091: otra empresa recibe 404.
/// </summary>
public sealed class RestablecerContrasena(
    IConexionOperacion operacion,
    IRepositorioUsuarios usuarios,
    GuardiaDeAdministradores guardia,
    IRepositorioSesiones sesiones,
    IGeneradorDeContrasenaTemporal generador,
    IReloj reloj,
    IOptions<OpcionesDeSesion> opciones,
    IRepositorioSucursales sucursales,
    IEventos eventos)
{
    private readonly AccesosDeSesion _accesos = new(eventos, sucursales);

    private const int IntentosDeGeneracion = 20;

    public Task<Resultado<ContrasenaTemporalEmitida>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, Guid usuarioId, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var usuario = await usuarios.BuscarDeEmpresaParaModificarAsync(organizacionId, empresaId, usuarioId, ct);

                // DEC-102: sin autoridad sobre todas las empresas del usuario, responde igual que un usuario inexistente.
                if (usuario is null || (origen.UsuarioId is { } solicitante && !await guardia.AdministraTodasLasEmpresasDeAsync(solicitante, usuarioId, ct)))
                {
                    return Resultado.Fallo<ContrasenaTemporalEmitida>(ErroresCore.NoExiste("Usuario"));
                }

                var configuracion = opciones.Value;
                var temporal = GenerarQueCumpla(usuario, configuracion);
                var ahora = reloj.Ahora;
                var venceEn = ahora + configuracion.VigenciaTemporal;
                var restablecida = usuario.RestablecerContrasena(
                    DerivacionDeContrasena.Derivar(temporal, configuracion.IteracionesContrasena), venceEn, ahora, origen);
                if (!restablecida.EsCorrecto)
                {
                    return Resultado.Fallo<ContrasenaTemporalEmitida>(restablecida.Error!);
                }

                var cerradas = await sesiones.ListarActivasParaModificarAsync(usuario.Id, ct);
                foreach (var sesion in cerradas)
                {
                    sesion.Cerrar(MotivosDeSesion.ContrasenaRestablecida, ahora, origen);
                }

                try
                {
                    await usuarios.GuardarAsync(ct);
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo<ContrasenaTemporalEmitida>(ErroresCore.VersionObsoleta("Usuario"));
                }

                // Cada sesión cerrada sale como core.sesion.registrada «cerrada», en la misma transacción (IT-690).
                await _accesos.CerradasAsync(cerradas, ahora, ct);

                return Resultado.Correcto(new ContrasenaTemporalEmitida(temporal, venceEn));
            },
            cancelacion);

    /// <summary>Genera hasta que una cumpla las cuatro reglas; con un generador sano la primera casi siempre sirve.</summary>
    private string GenerarQueCumpla(Usuario usuario, OpcionesDeSesion configuracion)
    {
        for (var intento = 0; intento < IntentosDeGeneracion; intento++)
        {
            var candidata = generador.Generar();
            var errores = new List<DetalleError>();
            PoliticaDeContrasena.Validar(
                "contrasenaTemporal", candidata, usuario.NombreAcceso, configuracion.LongitudMinimaContrasena, configuracion.LongitudMaximaContrasena, errores);
            if (errores.Count == 0 && !PoliticaDeContrasena.EsRepetida(candidata, usuario.ResumenContrasena, usuario.ResumenContrasenaAnterior))
            {
                return candidata;
            }
        }

        throw new InvalidOperationException("El generador de contraseñas temporales no produjo ninguna que cumpla la política.");
    }
}

using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Aplicacion.Portal;

// SPEC-SYN-003 §4, §6 y §8.5 puntos 1 a 3 (IT-614). Una sola pieza calcula el alcance de la sesión del portal y cruza con él cada identificador que llega
// en la petición: la organización sale de la sesión, nunca de la petición, y todo SQL de aquí filtra por ella.

/// <summary>
/// Alcance de la sesión del portal y sus permisos. Un servicio por petición: el filtro de sesión lo establece después del segundo factor y las rutas (de
/// CORE y de los demás módulos, por <see cref="IPermisosDelPortal"/>) lo consultan. Sin caché entre peticiones: un cambio de rol rige en la siguiente.
/// </summary>
public sealed class AlcanceDelPortal(ComandosSql sql, IRepositorioAsignaciones asignaciones, IPermisosDeAdministracion administracion)
    : IPermisosDelPortal, ISesionDePortalActual
{
    private IReadOnlyList<AsignacionEvaluable>? _evaluables;
    private Guid _usuarioDeEvaluables;

    public SesionDePortal? Sesion { get; private set; }

    /// <summary>
    /// Calcula el contexto de la sesión leída: sucursales de la organización que cubre alguna asignación de la persona (todas, si administra la
    /// organización) y la empresa, si alcanza una sola. El operador de la plataforma no alcanza ninguna (CP-SYN-88).
    /// </summary>
    public async Task<SesionDePortal> EstablecerAsync(SesionDePortalLeida leida, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(leida);
        var administra = leida.AdministraOrganizacion && !leida.EsOperador;
        IReadOnlyList<Guid> sucursales = [];
        Guid? empresa = null;
        if (!leida.EsOperador)
        {
            var estructura = await sql.ListarAsync(
                "SELECT e.id, s.id FROM core_empresa e LEFT JOIN core_sucursal s ON s.empresa_id = e.id WHERE e.organizacion_id = @o ORDER BY e.id, s.id",
                l => (Empresa: l.GetGuid(0), Sucursal: l.IsDBNull(1) ? (Guid?)null : l.GetGuid(1)), cancelacion, ("@o", leida.OrganizacionId));
            var evaluables = await EvaluablesAsync(leida.UsuarioId, cancelacion);
            var empresas = new SortedSet<Guid>();
            var permitidas = new List<Guid>();
            foreach (var (empresaId, sucursalId) in estructura)
            {
                if (administra || CubreLaEmpresa(evaluables, empresaId, leida.OrganizacionId))
                {
                    _ = empresas.Add(empresaId);
                }

                if (sucursalId is { } s && (administra || evaluables.Any(a => EvaluadorDePermisos.Cubre(a, new UbicacionEvaluable(s, empresaId, leida.OrganizacionId)))))
                {
                    _ = empresas.Add(empresaId);
                    permitidas.Add(s);
                }
            }

            sucursales = permitidas;
            empresa = empresas.Count == 1 ? empresas.Min : null;
        }

        Sesion = new SesionDePortal(leida.SesionId, leida.UsuarioId, leida.OrganizacionId, empresa, sucursales, leida.EsOperador, administra);
        return Sesion;
    }

    public bool EnOrganizacion(SesionDePortal sesion, string permiso)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentException.ThrowIfNullOrWhiteSpace(permiso);
        return sesion.AdministraOrganizacion && !sesion.EsOperador;
    }

    public async Task<AlcanceResuelto> EnEmpresaAsync(SesionDePortal sesion, Guid empresaId, string permiso, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (sesion.EsOperador
            || await sql.EscalarAsync("SELECT 1 FROM core_empresa WHERE id = @e AND organizacion_id = @o", cancelacion, ("@e", empresaId), ("@o", sesion.OrganizacionId)) is null)
        {
            return AlcanceResuelto.NoExiste;
        }

        if (EnOrganizacion(sesion, permiso))
        {
            return new AlcanceResuelto(AccesoDelPortal.Permitido, empresaId);
        }

        var evaluables = await EvaluablesAsync(sesion.UsuarioId, cancelacion);
        var visible = CubreLaEmpresa(evaluables, empresaId, sesion.OrganizacionId)
            || (sesion.SucursalesPermitidas.Count > 0
                && (await sql.ListarAsync("SELECT id FROM core_sucursal WHERE empresa_id = @e", l => l.GetGuid(0), cancelacion, ("@e", empresaId))).Any(sesion.SucursalesPermitidas.Contains));
        if (!visible)
        {
            return AlcanceResuelto.NoExiste;
        }

        // Sucursal vacía: una asignación de sucursal no cubre la empresa entera (DEC-099).
        var permisos = EvaluadorDePermisos.Evaluar(new UbicacionEvaluable(Guid.Empty, empresaId, sesion.OrganizacionId), evaluables, administracion.ExigeAlcanceDeEmpresa);
        return new AlcanceResuelto(permisos.Tiene(permiso) ? AccesoDelPortal.Permitido : AccesoDelPortal.SinPermiso, empresaId);
    }

    public async Task<AlcanceResuelto> EnSucursalAsync(SesionDePortal sesion, Guid sucursalId, string permiso, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (sesion.EsOperador || !sesion.SucursalesPermitidas.Contains(sucursalId))
        {
            return AlcanceResuelto.NoExiste;
        }

        var filas = await sql.ListarAsync(
            "SELECT s.empresa_id, s.nombre FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE s.id = @s AND e.organizacion_id = @o",
            l => (EmpresaId: l.GetGuid(0), Nombre: l.GetString(1)), cancelacion, ("@s", sucursalId), ("@o", sesion.OrganizacionId));
        if (filas.Count == 0)
        {
            return AlcanceResuelto.NoExiste;
        }

        var (empresaId, nombre) = filas[0];
        if (EnOrganizacion(sesion, permiso))
        {
            return new AlcanceResuelto(AccesoDelPortal.Permitido, empresaId, nombre);
        }

        var permisos = EvaluadorDePermisos.Evaluar(
            new UbicacionEvaluable(sucursalId, empresaId, sesion.OrganizacionId), await EvaluablesAsync(sesion.UsuarioId, cancelacion), administracion.ExigeAlcanceDeEmpresa);
        return permisos.Tiene(permiso)
            ? new AlcanceResuelto(AccesoDelPortal.Permitido, empresaId, nombre)
            : new AlcanceResuelto(AccesoDelPortal.SinPermiso, empresaId);
    }

    /// <summary>Una asignación de empresa o de organización cuyo rol es de esa empresa (las de sucursal solo la hacen visible por su sucursal).</summary>
    private static bool CubreLaEmpresa(IReadOnlyList<AsignacionEvaluable> evaluables, Guid empresaId, Guid organizacionId) =>
        evaluables.Any(a => a.RolEmpresaId == empresaId
            && ((a.Tipo == TipoDeAlcance.Empresa && a.AlcanceId == empresaId) || (a.Tipo == TipoDeAlcance.Organizacion && a.AlcanceId == organizacionId)));

    private async Task<IReadOnlyList<AsignacionEvaluable>> EvaluablesAsync(Guid usuarioId, CancellationToken cancelacion)
    {
        if (_evaluables is null || _usuarioDeEvaluables != usuarioId)
        {
            _evaluables = await asignaciones.EvaluablesDelUsuarioAsync(usuarioId, cancelacion);
            _usuarioDeEvaluables = usuarioId;
        }

        return _evaluables;
    }
}

/// <summary>
/// Invitación del administrador de una organización (§7.1; IT-614): tipo <c>organizacion</c>, de un solo uso; quien la acepta administra toda su
/// organización en el portal. La primera la emite el comando del servidor <c>invitar-administrador</c> (que puede crear la organización, D1); las demás, un
/// administrador de la organización desde el portal. Nunca pone contraseña: la elige quien acepta.
/// </summary>
public sealed class InvitarAdministrador(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDelPortal> opciones,
    IRepositorioOrganizaciones organizaciones, RegistrarOrganizacion registrar)
{
    public const string Tipo = "organizacion";

    public Task<Resultado<InvitacionEmitida>> EjecutarAsync(string? correo, Guid organizacionId, Guid? invitadoPor, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            ct => EmisionDeInvitacion.EmitirAsync(operacion, sql, reloj, identificadores, opciones.Value, Tipo, correo, organizacionId, invitadoPor, ct), cancelacion);

    /// <summary>
    /// Con la ficha de adopción (SPEC-SYN-002 §8.6 paso 1; IT-727c): crea la organización con el identificador de la ficha e invita, en <b>una</b>
    /// transacción: si la invitación falla no queda organización. Si ya existe con ese identificador y nombre, solo invita. Otra con el mismo nombre y
    /// otro identificador se rechaza: hay que reinstalar el central (D-2), no se sustituye.
    /// </summary>
    public Task<Resultado<(bool Creada, InvitacionEmitida Invitacion)>> DesdeFichaAsync(string? correo, OrganizacionDeLaFicha ficha, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(ficha);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = reloj.Ahora;
                var nueva = Organizacion.Crear(ficha.Id, ficha.Nombre, ahora, OrigenDelCambio.Anonimo);
                if (!nueva.EsCorrecto)
                {
                    return Resultado.Fallo<(bool, InvitacionEmitida)>(nueva.Error!);
                }

                var existente = await organizaciones.BuscarAsync(ficha.Id, ct);
                if (existente is null && await organizaciones.ExisteNombreAsync(nueva.Valor.Nombre, ct))
                {
                    return Resultado.Fallo<(bool, InvitacionEmitida)>(new ErrorRegla(
                        ErroresCore.CodigoDatosInvalidos,
                        "Ya existe una organización con ese nombre y otro identificador: no se sustituye. Reinstale el central con borrado total (guía del central).",
                        [new DetalleError("nombre", "Nombre repetido con otro identificador.")]));
                }

                if (existente is not null && !string.Equals(existente.Nombre, nueva.Valor.Nombre, StringComparison.Ordinal))
                {
                    return Resultado.Fallo<(bool, InvitacionEmitida)>(new ErrorRegla(
                        ErroresCore.CodigoDatosInvalidos,
                        "La organización de la ficha ya existe con otro nombre: invite con --organizacion y su identificador.",
                        [new DetalleError("nombre", "El nombre no coincide.")]));
                }

                if (existente is null)
                {
                    await organizaciones.AgregarAsync(nueva.Valor, ct);
                }

                var invitacion = await EmisionDeInvitacion.EmitirAsync(operacion, sql, reloj, identificadores, opciones.Value, Tipo, correo, ficha.Id, null, ct);
                return invitacion.EsCorrecto
                    ? Resultado.Correcto((existente is null, invitacion.Valor))
                    : Resultado.Fallo<(bool, InvitacionEmitida)>(invitacion.Error!);
            },
            cancelacion);
    }

    /// <summary>D1: con un nombre que no existe, crea la organización y emite la invitación. Un nombre que ya existe se rechaza: se usa su identificador.</summary>
    public async Task<Resultado<(Guid OrganizacionId, InvitacionEmitida Invitacion)>> ConOrganizacionNuevaAsync(string? correo, string? nombre, CancellationToken cancelacion)
    {
        if (!CuentaDelPortal.TieneForma(CuentaDelPortal.Normalizar(correo)))
        {
            return Resultado.Fallo<(Guid, InvitacionEmitida)>(EmisionDeInvitacion.CorreoNoValido);
        }

        if (await organizaciones.ExisteNombreAsync((nombre ?? string.Empty).Trim(), cancelacion))
        {
            return Resultado.Fallo<(Guid, InvitacionEmitida)>(new ErrorRegla(
                ErroresCore.CodigoDatosInvalidos, "Ya existe una organización con ese nombre: use su identificador.", [new DetalleError("nombre", "Nombre repetido.")]));
        }

        var creada = await registrar.EjecutarAsync(nombre, OrigenDelCambio.Anonimo, cancelacion);
        if (!creada.EsCorrecto)
        {
            return Resultado.Fallo<(Guid, InvitacionEmitida)>(creada.Error!);
        }

        var invitacion = await EjecutarAsync(correo, creada.Valor.Id, null, cancelacion);
        return invitacion.EsCorrecto
            ? Resultado.Correcto((creada.Valor.Id, invitacion.Valor))
            : Resultado.Fallo<(Guid, InvitacionEmitida)>(invitacion.Error!);
    }
}

/// <summary>Emisión común de las invitaciones (operador y organización): correo válido, organización que existe, solo el resumen del código y bitácora.</summary>
internal static class EmisionDeInvitacion
{
    public static ErrorRegla CorreoNoValido { get; } = new(ErroresCore.CodigoDatosInvalidos, "Datos no válidos.", [new DetalleError("correo", "Correo no válido.")]);

    public static async Task<Resultado<InvitacionEmitida>> EmitirAsync(
        IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, OpcionesDelPortal opciones, string tipo, string? correo,
        Guid organizacionId, Guid? invitadoPor, CancellationToken ct)
    {
        var normalizado = CuentaDelPortal.Normalizar(correo);
        if (!CuentaDelPortal.TieneForma(normalizado) || normalizado.Length > Usuario.LongitudNombreAcceso)
        {
            return Resultado.Fallo<InvitacionEmitida>(CorreoNoValido);
        }

        if (await sql.EscalarAsync("SELECT 1 FROM core_organizacion WHERE id = @o", ct, ("@o", organizacionId)) is null)
        {
            return Resultado.Fallo<InvitacionEmitida>(new ErrorRegla(ErroresCore.CodigoNoExiste, "La organización no existe."));
        }

        var ahora = Hora.Truncar(reloj.Ahora);
        var (codigo, resumen) = TokenOpaco.Generar();
        var id = identificadores.Nuevo();
        var vence = ahora.AddHours(opciones.VigenciaInvitacionHoras);
        _ = await sql.EjecutarAsync(
            "INSERT INTO core_invitacion (id, correo, organizacion_id, tipo, resumen_codigo, vence_en, invitado_por, creado_en) VALUES (@id, @c, @o, @tipo, @r, @v, @por, @t)",
            ct, ("@id", id), ("@c", normalizado), ("@o", organizacionId), ("@tipo", tipo), ("@r", resumen), ("@v", vence), ("@por", (object?)invitadoPor), ("@t", ahora));
        await EscritorDeBitacora.EscribirAsync(
            operacion, "core_invitacion", id, "crear", null, EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["tipo"] = tipo, ["organizacionId"] = organizacionId }),
            invitadoPor, null, null, ct, ahora: ahora);
        return Resultado.Correcto(new InvitacionEmitida(id, codigo, vence));
    }
}

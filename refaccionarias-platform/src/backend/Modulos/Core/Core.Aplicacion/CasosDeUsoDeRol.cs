using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Un permiso que el cliente pide para un rol, con su límite si aplica (nulo: sin límite).</summary>
public sealed record ConcesionSolicitada(string? Permiso, decimal? Limite);

/// <summary>Lo que el cliente captura de un rol: el nombre y su conjunto completo de permisos.</summary>
public sealed record DatosDeRol(string? Nombre, IReadOnlyList<ConcesionSolicitada>? Permisos);

internal static class PermisosDeRol
{
    /// <summary>
    /// Resuelve los permisos pedidos contra el catálogo (FR-CORE-008): cada código debe existir y no repetirse, y un límite solo
    /// vale en un permiso que lo admite y no es negativo. Acumula todos los errores.
    /// </summary>
    public static async Task<Resultado<IReadOnlyList<(Permiso Permiso, decimal? Limite)>>> ResolverAsync(
        IRepositorioPermisos permisos, IReadOnlyList<ConcesionSolicitada>? pedidos, CancellationToken cancelacion)
    {
        var errores = new List<DetalleError>();
        var lista = pedidos ?? [];
        var codigos = lista.Select(p => (p.Permiso ?? string.Empty).Trim()).ToList();
        foreach (var repetido in codigos.GroupBy(c => c, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            errores.Add(new DetalleError("permisos", $"El permiso '{repetido.Key}' está repetido."));
        }

        var existentes = (await permisos.BuscarPorCodigosAsync([.. codigos.Distinct(StringComparer.Ordinal)], cancelacion))
            .ToDictionary(p => p.Codigo, StringComparer.Ordinal);
        var resueltos = new List<(Permiso, decimal?)>();
        for (var i = 0; i < lista.Count; i++)
        {
            if (!existentes.TryGetValue(codigos[i], out var permiso))
            {
                errores.Add(new DetalleError("permisos", $"El permiso '{codigos[i]}' no existe."));
                continue;
            }

            if (lista[i].Limite is { } limite && (!permiso.AdmiteLimite || limite < 0))
            {
                errores.Add(new DetalleError("permisos", $"El permiso '{codigos[i]}' no admite ese límite."));
                continue;
            }

            resueltos.Add((permiso, lista[i].Limite));
        }

        return errores.Count > 0
            ? Resultado.Fallo<IReadOnlyList<(Permiso, decimal?)>>(ErroresCore.DatosInvalidos(errores))
            : Resultado.Correcto<IReadOnlyList<(Permiso, decimal?)>>(resueltos);
    }
}

/// <summary>
/// Sin escalada (DEC-091, punto 2): nadie concede un permiso que no tiene ni con un límite mayor que el suyo. Un permiso sin
/// límite (nulo) es el mayor posible: quien lo tiene con tope no lo puede conceder sin tope.
/// </summary>
internal static class ControlDeEscalada
{
    /// <returns>Verdadero si alguna concesión pedida supera lo que tiene quien la pide.</returns>
    public static bool Excede(ConjuntoDePermisos solicitante, IEnumerable<(string Permiso, decimal? Limite)> pedidas) =>
        Excede(solicitante, pedidas, []);

    // yaConcedidas: lo que el rol ya concede antes del cambio; conservarlo, o bajarle el límite, no es conceder nada nuevo.
    public static bool Excede(
        ConjuntoDePermisos solicitante, IEnumerable<(string Permiso, decimal? Limite)> pedidas, IEnumerable<(string Permiso, decimal? Limite)> yaConcedidas)
    {
        ArgumentNullException.ThrowIfNull(solicitante);
        var previas = yaConcedidas.ToDictionary(c => c.Permiso, c => c.Limite, StringComparer.Ordinal);
        foreach (var (permiso, limite) in pedidas)
        {
            var propio = solicitante.De(permiso);
            if (propio is not null && Cubre(propio.Limite, limite))
            {
                continue;
            }

            if (previas.TryGetValue(permiso, out var previo) && Cubre(previo, limite))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>El tope <paramref name="tengo"/> alcanza para conceder <paramref name="pido"/> (nulo: sin tope).</summary>
    private static bool Cubre(decimal? tengo, decimal? pido) => tengo is null || (pido is not null && pido <= tengo);
}

/// <summary>Crea un rol de una empresa de la organización, con su conjunto de permisos (FR-CORE-007).</summary>
public sealed class CrearRol(
    IConexionOperacion operacion,
    IRepositorioEmpresas empresas,
    IRepositorioRoles roles,
    IRepositorioPermisos permisos,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<RolDetalleDto>> EjecutarAsync(
        Guid organizacionId, Guid empresaId, DatosDeRol datos, ConjuntoDePermisos solicitante, OrigenDelCambio origen, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (await empresas.BuscarAsync(organizacionId, empresaId, ct) is null)
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.NoExiste("Empresa"));
                }

                var resueltos = await PermisosDeRol.ResolverAsync(permisos, datos.Permisos, ct);
                var creado = Rol.Crear(identificadores.Nuevo(), empresaId, datos.Nombre, esSemilla: false, reloj.Ahora, origen);
                if (!creado.EsCorrecto || !resueltos.EsCorrecto)
                {
                    return Resultado.Fallo<RolDetalleDto>(JuntarErrores(creado.Error, resueltos.Error));
                }

                if (ControlDeEscalada.Excede(solicitante, resueltos.Valor.Select(r => (r.Permiso.Codigo, r.Limite))))
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.EscaladaDePermisos());
                }

                var rol = creado.Valor;
                return await GuardarAsync(roles, identificadores, reloj, rol, resueltos.Valor, origen, ct);
            },
            cancelacion);
    }

    internal static async Task<Resultado<RolDetalleDto>> GuardarAsync(
        IRepositorioRoles roles,
        IGeneradorIdentificador identificadores,
        IReloj reloj,
        Rol rol,
        IReadOnlyList<(Permiso Permiso, decimal? Limite)> resueltos,
        OrigenDelCambio origen,
        CancellationToken cancelacion)
    {
        if (await roles.ExisteNombreAsync(rol.EmpresaId!.Value, rol.Nombre, cancelacion))
        {
            return Resultado.Fallo<RolDetalleDto>(ErroresCore.NombreDeRolRepetido());
        }

        try
        {
            await roles.AgregarAsync(rol, cancelacion);
            await roles.ReemplazarPermisosAsync(rol, Concesiones(identificadores, reloj, rol, resueltos, origen), cancelacion);
            await roles.GuardarAsync(cancelacion);
        }
        catch (ConflictoDeUnicidadException)
        {
            return Resultado.Fallo<RolDetalleDto>(ErroresCore.NombreDeRolRepetido());
        }

        return Resultado.Correcto(RolDetalleDto.De(rol, [.. resueltos.Select(r => new ConcesionDeRol(r.Permiso.Codigo, r.Limite)).OrderBy(c => c.Permiso, StringComparer.Ordinal)]));
    }

    internal static List<RolPermiso> Concesiones(
        IGeneradorIdentificador identificadores,
        IReloj reloj,
        Rol rol,
        IEnumerable<(Permiso Permiso, decimal? Limite)> resueltos,
        OrigenDelCambio origen) =>
        [.. resueltos.Select(r => RolPermiso.Crear(identificadores.Nuevo(), rol.Id, r.Permiso.Id, r.Limite, reloj.Ahora, origen))];

    internal static ErrorRegla JuntarErrores(ErrorRegla? primero, ErrorRegla? segundo) =>
        primero is null
            ? segundo!
            : segundo is null
                ? primero
                : new ErrorRegla(primero.Codigo, primero.Mensaje, [.. primero.Detalle, .. segundo.Detalle]);
}

/// <summary>
/// Edita un rol de la empresa con la versión que el cliente leyó (FR-CORE-007): su nombre y su conjunto completo de permisos.
/// Un rol semilla no se edita (SPEC-CORE-001 §7). Si el cambio deja a la empresa sin administrador, se revierte.
/// </summary>
public sealed class EditarRol(
    IConexionOperacion operacion,
    IRepositorioRoles roles,
    IRepositorioPermisos permisos,
    GuardiaDeAdministradores guardia,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<RolDetalleDto>> EjecutarAsync(
        Guid empresaId, Guid rolId, int versionEsperada, DatosDeRol datos, ConjuntoDePermisos solicitante, OrigenDelCambio origen, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var rol = await roles.BuscarParaModificarAsync(empresaId, rolId, ct);
                if (rol is null)
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.NoExiste("Rol"));
                }

                var antes = rol.EmpresaId is { } dueña ? await guardia.TomarDeEmpresasAsync([dueña], ct) : null;
                var editado = rol.Editar(versionEsperada, datos.Nombre, reloj.Ahora, origen);
                var resueltos = await PermisosDeRol.ResolverAsync(permisos, datos.Permisos, ct);
                if (!editado.EsCorrecto && editado.Error!.Codigo is ErroresCore.CodigoRolSemillaNoEditable or ErroresCore.CodigoVersionObsoleta)
                {
                    return Resultado.Fallo<RolDetalleDto>(editado.Error);
                }

                if (!editado.EsCorrecto || !resueltos.EsCorrecto)
                {
                    return Resultado.Fallo<RolDetalleDto>(CrearRol.JuntarErrores(editado.Error, resueltos.Error));
                }

                var previas = await roles.PermisosDelRolAsync(rol.Id, ct);
                if (ControlDeEscalada.Excede(
                        solicitante, resueltos.Valor.Select(r => (r.Permiso.Codigo, r.Limite)), previas.Select(c => (c.Permiso, c.Limite))))
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.EscaladaDePermisos());
                }

                try
                {
                    await roles.ReemplazarPermisosAsync(rol, CrearRol.Concesiones(identificadores, reloj, rol, resueltos.Valor, origen), ct);
                    await roles.GuardarAsync(ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.NombreDeRolRepetido());
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.VersionObsoleta("Rol"));
                }

                if (antes is not null && !await guardia.ConservaAsync(antes, ct))
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.UltimoAdministrador());
                }

                return Resultado.Correcto(RolDetalleDto.De(
                    rol, [.. resueltos.Valor.Select(r => new ConcesionDeRol(r.Permiso.Codigo, r.Limite)).OrderBy(c => c.Permiso, StringComparer.Ordinal)]));
            },
            cancelacion);
    }
}

/// <summary>
/// Copia un rol de la empresa, o uno semilla, a un rol nuevo de la empresa con el mismo conjunto de permisos
/// (SPEC-CORE-001 §7: el rol semilla no se edita, se copia). El rol de otra empresa no existe para quien copia.
/// </summary>
public sealed class CopiarRol(
    IConexionOperacion operacion,
    IRepositorioRoles roles,
    IRepositorioPermisos permisos,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<RolDetalleDto>> EjecutarAsync(
        Guid empresaId, Guid rolOrigenId, string? nombre, ConjuntoDePermisos solicitante, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var origenRol = await roles.BuscarVisibleAsync(empresaId, rolOrigenId, ct);
                if (origenRol is null)
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.NoExiste("Rol"));
                }

                var creado = Rol.Crear(identificadores.Nuevo(), empresaId, nombre, esSemilla: false, reloj.Ahora, origen);
                if (!creado.EsCorrecto)
                {
                    return Resultado.Fallo<RolDetalleDto>(creado.Error!);
                }

                var rol = creado.Valor;
                var concedidos = await roles.PermisosDelRolAsync(rolOrigenId, ct);
                if (ControlDeEscalada.Excede(solicitante, concedidos.Select(c => (c.Permiso, c.Limite))))
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.EscaladaDePermisos());
                }

                if (await roles.ExisteNombreAsync(empresaId, rol.Nombre, ct))
                {
                    return Resultado.Fallo<RolDetalleDto>(ErroresCore.NombreDeRolRepetido());
                }

                // Los permisos del original ya existen en el catálogo: se resuelven igual que los de un rol nuevo.
                var resueltos = await PermisosDeRol.ResolverAsync(permisos, [.. concedidos.Select(c => new ConcesionSolicitada(c.Permiso, c.Limite))], ct);
                return await CrearRol.GuardarAsync(roles, identificadores, reloj, rol, resueltos.Valor, origen, ct);
            },
            cancelacion);
}

/// <summary>Consultas de roles y del catálogo de permisos (FR-CORE-007 y 008). Un rol de otra empresa no existe para quien pregunta.</summary>
public sealed class ConsultasDeRoles(IRepositorioRoles roles, IRepositorioPermisos permisos)
{
    public async Task<PaginaDeDatos<RolDto>> ListarAsync(Guid empresaId, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        (await roles.ListarVisiblesPaginaAsync(empresaId, pagina, cancelacion)).Convertir(RolDto.De);

    public async Task<Resultado<RolDetalleDto>> ObtenerAsync(Guid empresaId, Guid rolId, CancellationToken cancelacion) =>
        await roles.BuscarVisibleAsync(empresaId, rolId, cancelacion) is { } rol
            ? Resultado.Correcto(RolDetalleDto.De(rol, await roles.PermisosDelRolAsync(rol.Id, cancelacion)))
            : Resultado.Fallo<RolDetalleDto>(ErroresCore.NoExiste("Rol"));

    public async Task<IReadOnlyList<PermisoDto>> ListarPermisosAsync(CancellationToken cancelacion) =>
        [.. (await permisos.ListarAsync(cancelacion)).Select(PermisoDto.De)];
}

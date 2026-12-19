using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Todo llega por parámetros: el comando no inventa ningún dato del negocio (SPEC-INS-001 §4).</summary>
public sealed record DatosDePrimeraConfiguracion(
    string? Organizacion,
    string? RazonSocial,
    string? IdentificadorFiscal,
    string? SucursalCodigo,
    string? SucursalNombre,
    string? ZonaHoraria,
    string? AdminNombreAcceso,
    string? AdminNombre,
    string? Moneda,
    bool PreciosConImpuesto);

/// <summary>Lo que dejó la primera configuración. La contraseña temporal solo existe si el administrador se creó en esta ejecución.</summary>
public sealed record ResultadoDePrimeraConfiguracion(
    bool YaEstabaConfigurado,
    Guid OrganizacionId,
    Guid EmpresaId,
    Guid SucursalId,
    string AdminNombreAcceso,
    string? ContrasenaTemporal,
    DateTimeOffset? VenceEn,
    string? Aviso = null);

/// <summary>
/// Comando del servidor <c>primera-configuracion</c> (IT-021 punto 12, SPEC-INS-001 §4; DEC-101): crea la organización, la empresa, la
/// sucursal y el primer administrador, que recibe el rol «Administrador de empresa» (copia del semilla, con sus permisos) con alcance de toda la empresa (con él, los
/// permisos de CORE y el de administrar PC) y una contraseña temporal de 48 horas que obliga a cambiarla. Es idempotente: lo que ya existe
/// no se duplica; si todo existía, lo dice y no cambia nada. Todo ocurre en una sola transacción: si un paso falla no queda nada a medias.
/// Solo el administrador que se crea recibe contraseña; esta nunca se escribe en la bitácora ni en el registro.
/// </summary>
public sealed class PrimeraConfiguracion(
    IConexionOperacion operacion,
    IRepositorioOrganizaciones organizaciones,
    IRepositorioEmpresas empresas,
    IRepositorioSucursales sucursales,
    IRepositorioUsuarios usuarios,
    IRepositorioRoles roles,
    RegistrarOrganizacion registrarOrganizacion,
    CrearEmpresa crearEmpresa,
    CrearSucursal crearSucursal,
    CrearUsuario crearUsuario,
    CopiarRol copiarRol,
    AsignarRol asignarRol,
    SeriesDeSucursal series,
    IIdentidadDelServidor identidadLocal)
{
    public Task<Resultado<ResultadoDePrimeraConfiguracion>> EjecutarAsync(DatosDePrimeraConfiguracion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(ct => ConfigurarAsync(datos, ct), cancelacion);
    }

    private async Task<Resultado<ResultadoDePrimeraConfiguracion>> ConfigurarAsync(DatosDePrimeraConfiguracion datos, CancellationToken ct)
    {
        var origen = OrigenDelCambio.Anonimo;
        var creado = false;

        var nombreOrganizacion = datos.Organizacion?.Trim() ?? string.Empty;
        var organizacion = (await organizaciones.ListarAsync(ct)).FirstOrDefault(o => string.Equals(o.Nombre, nombreOrganizacion, StringComparison.OrdinalIgnoreCase));
        if (organizacion is null)
        {
            var r = await registrarOrganizacion.EjecutarAsync(datos.Organizacion, origen, ct);
            if (!r.EsCorrecto)
            {
                return Resultado.Fallo<ResultadoDePrimeraConfiguracion>(r.Error!);
            }

            organizacion = await organizaciones.BuscarAsync(r.Valor.Id, ct);
            creado = true;
        }

        var fiscal = datos.IdentificadorFiscal?.Trim() ?? string.Empty;
        var empresa = (await empresas.ListarAsync(organizacion!.Id, ct)).FirstOrDefault(e => string.Equals(e.IdentificadorFiscal, fiscal, StringComparison.OrdinalIgnoreCase));
        if (empresa is null)
        {
            var r = await crearEmpresa.EjecutarAsync(
                organizacion.Id, new DatosDeEmpresa(datos.RazonSocial, datos.IdentificadorFiscal, datos.Moneda, datos.ZonaHoraria, datos.PreciosConImpuesto), origen, ct);
            if (!r.EsCorrecto)
            {
                return Resultado.Fallo<ResultadoDePrimeraConfiguracion>(r.Error!);
            }

            empresa = await empresas.BuscarAsync(organizacion.Id, r.Valor.Id, ct);
            creado = true;
        }

        var codigo = datos.SucursalCodigo?.Trim() ?? string.Empty;
        var sucursal = (await sucursales.ListarAsync(empresa!.Id, ct)).FirstOrDefault(s => string.Equals(s.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
        if (sucursal is null)
        {
            var r = await crearSucursal.EjecutarAsync(organizacion.Id, empresa.Id, datos.SucursalCodigo, datos.SucursalNombre, origen, ct);
            if (!r.EsCorrecto)
            {
                return Resultado.Fallo<ResultadoDePrimeraConfiguracion>(r.Error!);
            }

            sucursal = await sucursales.BuscarAsync(empresa.Id, r.Valor.Id, ct);
            creado = true;
        }

        // IT-727a (DEC-293): esta base identifica SU sucursal. Solo se fija si aún no hay clave: repetir con otra sucursal no la cambia.
        var fijada = await identidadLocal.FijarSucursalLocalAsync(sucursal!.Id, ct);
        var aviso = fijada.EsCorrecto ? null : "Aviso: esta base ya tiene fijada otra sucursal como la suya (" + fijada.Error!.Codigo + "); no se cambió.";

        // DEC-143: todas las series de folio desde la primera instalación. Al actualizar una instalación anterior se crean solo las que faltan: no se renumera ni se toca ninguna existente.
        if (await series.CompletarAsync(sucursal!.Id, null, ct) > 0)
        {
            creado = true;
        }

        var existentes = await usuarios.BuscarPorNombreAccesoParaModificarAsync(datos.AdminNombreAcceso?.Trim() ?? string.Empty, ct);
        string? temporal = null;
        DateTimeOffset? vence = null;
        string acceso;
        if (existentes.Count > 0)
        {
            if (existentes.All(u => u.OrganizacionId != organizacion.Id))
            {
                return Resultado.Fallo<ResultadoDePrimeraConfiguracion>(ErroresCore.NombreAccesoNoDisponible());
            }

            acceso = existentes[0].NombreAcceso;
        }
        else
        {
            var r = await crearUsuario.EjecutarConTemporalAsync(organizacion.Id, empresa.Id, datos.AdminNombreAcceso, datos.AdminNombre, origen, ct);
            if (!r.EsCorrecto)
            {
                return Resultado.Fallo<ResultadoDePrimeraConfiguracion>(r.Error!);
            }

            var usuario = r.Valor.Usuario;
            acceso = usuario.NombreAcceso;
            temporal = r.Valor.ContrasenaTemporal;
            vence = r.Valor.VenceEn;

            // El rol semilla es de la plataforma (sin empresa); quien lo asigna actúa con los permisos que el propio rol concede.
            var visibles = await roles.ListarVisiblesPaginaAsync(empresa.Id, ParametrosDePagina.Normalizar(1, ParametrosDePagina.TamanoMaximo), ct);
            var semilla = visibles.Datos.FirstOrDefault(x => x.EsSemilla && x.Nombre == DeclaracionCore.RolAdministradorDeEmpresa);
            if (semilla is null)
            {
                return Resultado.Fallo<ResultadoDePrimeraConfiguracion>(ErroresCore.NoExiste("Rol semilla «" + DeclaracionCore.RolAdministradorDeEmpresa + "»"));
            }

            // Un rol semilla no se asigna (DEC-080): se copia a la empresa, con los mismos permisos y el mismo nombre, y se asigna la copia.
            var concedidos = new ConjuntoDePermisos((await roles.PermisosDelRolAsync(semilla.Id, ct)).Select(c => new PermisoConcedido(c.Permiso, c.Limite)));
            var propio = visibles.Datos.FirstOrDefault(x => x.EmpresaId == empresa.Id && x.Nombre == semilla.Nombre);
            var rolId = propio?.Id;
            if (rolId is null)
            {
                var copia = await copiarRol.EjecutarAsync(empresa.Id, semilla.Id, semilla.Nombre, concedidos, origen, ct);
                if (!copia.EsCorrecto)
                {
                    return Resultado.Fallo<ResultadoDePrimeraConfiguracion>(copia.Error!);
                }

                rolId = copia.Valor.Id;
            }

            var asignada = await asignarRol.EjecutarAsync(organizacion.Id, empresa.Id, usuario.Id, rolId.Value, TipoDeAlcance.Empresa, empresa.Id, concedidos, origen, ct);
            if (!asignada.EsCorrecto)
            {
                return Resultado.Fallo<ResultadoDePrimeraConfiguracion>(asignada.Error!);
            }

            creado = true;
        }

        return Resultado.Correcto(new ResultadoDePrimeraConfiguracion(!creado, organizacion.Id, empresa.Id, sucursal.Id, acceso, temporal, vence, aviso));
    }
}

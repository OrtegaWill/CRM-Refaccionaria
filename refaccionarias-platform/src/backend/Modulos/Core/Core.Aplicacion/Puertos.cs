using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>La base rechazó una escritura porque repetiría una llave única de negocio.</summary>
public sealed class ConflictoDeUnicidadException(Exception? interna = null)
    : Exception("La escritura repetiría una llave única de negocio.", interna);

/// <summary>La base rechazó una escritura porque el registro cambió desde que se leyó (concurrencia por versión).</summary>
public sealed class ConflictoDeVersionException(Exception? interna = null)
    : Exception("El registro cambió desde que se leyó.", interna);

/// <summary>
/// Persistencia de organizaciones. La implementa la infraestructura. Las escrituras suceden dentro de la transacción de
/// la operación y traducen los rechazos de la base a <see cref="ConflictoDeUnicidadException"/> y <see cref="ConflictoDeVersionException"/>.
/// </summary>
public interface IRepositorioOrganizaciones
{
    Task<bool> ExisteNombreAsync(string nombre, CancellationToken cancelacion);

    /// <summary>Si la organización aún no tiene empresa dueña, la fija (la primera empresa registrada, IT-482). Dentro de la transacción de la operación.</summary>
    Task AsignarDuenaSiFaltaAsync(Guid organizacionId, Guid empresaId, DateTimeOffset ahora, OrigenDelCambio origen, CancellationToken cancelacion);

    Task AgregarAsync(Organizacion organizacion, CancellationToken cancelacion);

    Task<Organizacion?> BuscarAsync(Guid id, CancellationToken cancelacion);

    Task<IReadOnlyList<Organizacion>> ListarAsync(CancellationToken cancelacion);
}

/// <summary>Persistencia de empresas. Toda búsqueda va acotada por la organización (BR-CORE-001).</summary>
public interface IRepositorioEmpresas
{
    Task<bool> ExisteIdentificadorFiscalAsync(Guid organizacionId, string identificadorFiscal, Guid? exceptoEmpresaId, CancellationToken cancelacion);

    Task AgregarAsync(Empresa empresa, CancellationToken cancelacion);

    /// <summary>Busca para modificar: la entidad queda seguida y <see cref="GuardarAsync"/> guarda sus cambios.</summary>
    Task<Empresa?> BuscarParaModificarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion);

    Task GuardarAsync(CancellationToken cancelacion);

    Task<Empresa?> BuscarAsync(Guid organizacionId, Guid id, CancellationToken cancelacion);

    Task<IReadOnlyList<Empresa>> ListarAsync(Guid organizacionId, CancellationToken cancelacion);

    /// <summary>
    /// Bloquea la fila de la empresa hasta el final de la operación (<c>SELECT … FOR UPDATE</c>). Toda operación que puede quitar
    /// a un administrador la toma primero, de modo que dos de ellas sobre la misma empresa se ejecutan una tras otra y cada una
    /// ve lo que dejó la anterior (SPEC-CORE-001 §7).
    /// </summary>
    Task BloquearAsync(Guid empresaId, CancellationToken cancelacion);
}

/// <summary>Persistencia de sucursales. Toda búsqueda va acotada por la empresa (BR-CORE-001).</summary>
public interface IRepositorioSucursales
{
    Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, CancellationToken cancelacion);

    Task AgregarAsync(Sucursal sucursal, CancellationToken cancelacion);

    /// <summary>Busca para modificar: la entidad queda seguida y <see cref="GuardarAsync"/> guarda sus cambios.</summary>
    Task<Sucursal?> BuscarParaModificarAsync(Guid empresaId, Guid id, CancellationToken cancelacion);

    Task GuardarAsync(CancellationToken cancelacion);

    Task<Sucursal?> BuscarAsync(Guid empresaId, Guid id, CancellationToken cancelacion);

    Task<IReadOnlyList<Sucursal>> ListarAsync(Guid empresaId, CancellationToken cancelacion);

    /// <summary>La empresa existe y pertenece a la organización: las sucursales cuelgan de una empresa de la organización de la sesión (IT-004, menor 4).</summary>
    Task<bool> ExisteEmpresaAsync(Guid organizacionId, Guid empresaId, CancellationToken cancelacion);

    Task<PaginaDeDatos<Sucursal>> ListarPaginaAsync(Guid empresaId, ParametrosDePagina pagina, CancellationToken cancelacion);

    /// <summary>La zona horaria de la empresa (para resolver la zona efectiva de una sucursal que hereda), o nulo si no existe.</summary>
    Task<string?> ZonaDeLaEmpresaAsync(Guid empresaId, CancellationToken cancelacion);

    /// <summary>Dónde está una sucursal en la jerarquía, sin acotar: la usan el inicio de sesión y la asignación de roles.</summary>
    Task<UbicacionDeSucursal?> BuscarUbicacionAsync(Guid sucursalId, CancellationToken cancelacion);

    /// <summary>Todas las sucursales de la base, sin acotar: solo para los comandos del servidor, que no tienen sesión (DEC-101).</summary>
    Task<IReadOnlyList<Sucursal>> ListarTodasAsync(CancellationToken cancelacion);
}

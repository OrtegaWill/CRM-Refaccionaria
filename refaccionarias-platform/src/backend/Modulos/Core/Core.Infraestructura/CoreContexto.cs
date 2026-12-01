using Microsoft.EntityFrameworkCore;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Infraestructura;

/// <summary>
/// Contexto de datos del módulo CORE (ADR-014 D2). Mapea solo las tablas con prefijo <c>core_</c>; las demás de CORE entran
/// con el código que las usa (regla 4 del flujo de implementación). El esquema lo definen los guiones SQL de
/// <c>database/migrations/core</c>; una prueba de integración compara este modelo con ese esquema.
/// </summary>
public sealed class CoreContexto(DbContextOptions<CoreContexto> opciones) : DbContext(opciones)
{
    public DbSet<Organizacion> Organizaciones => Set<Organizacion>();

    public DbSet<Empresa> Empresas => Set<Empresa>();

    public DbSet<Sucursal> Sucursales => Set<Sucursal>();

    public DbSet<Usuario> Usuarios => Set<Usuario>();

    public DbSet<Rol> Roles => Set<Rol>();

    public DbSet<Permiso> Permisos => Set<Permiso>();

    public DbSet<RolPermiso> RolesPermisos => Set<RolPermiso>();

    public DbSet<AsignacionRol> Asignaciones => Set<AsignacionRol>();

    public DbSet<Sesion> Sesiones => Set<Sesion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CoreContexto).Assembly);
    }
}

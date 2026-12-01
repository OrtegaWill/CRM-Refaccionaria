using Microsoft.EntityFrameworkCore;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Infraestructura;

/// <summary>
/// Contexto de datos del módulo SYN (ADR-014 D2). Mapea las tablas con prefijo <c>syn_</c>. Las tablas de CORE que aparecen
/// (<c>core_empresa</c>, <c>core_sucursal</c>, <c>core_usuario</c>) solo son destino de llaves foráneas, en el sentido de la
/// dependencia SYN → CORE: se mapean con su identificador y nada más, no se leen ni se escriben, y las migraciones del modelo las excluyen.
/// </summary>
public sealed class SincronizacionContexto(DbContextOptions<SincronizacionContexto> opciones) : DbContext(opciones)
{
    public DbSet<Dispositivo> Dispositivos => Set<Dispositivo>();

    public DbSet<CodigoActivacion> Codigos => Set<CodigoActivacion>();

    public DbSet<Desafio> Desafios => Set<Desafio>();

    public DbSet<IntentoDeActivacion> Intentos => Set<IntentoDeActivacion>();

    public DbSet<TipoDeDispositivo> Tipos => Set<TipoDeDispositivo>();

    public DbSet<ModuloDeTipo> ModulosDeTipos => Set<ModuloDeTipo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SincronizacionContexto).Assembly);
    }
}

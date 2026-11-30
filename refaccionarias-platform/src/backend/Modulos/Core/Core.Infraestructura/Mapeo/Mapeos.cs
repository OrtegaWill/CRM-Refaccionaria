using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Infraestructura.Mapeo;

/// <summary>Columnas comunes de las tablas de CORE (modelo-logico §1), con los tipos de modelo-fisico §2.</summary>
internal static class ColumnasComunes
{
    private static readonly ValueConverter<DateTimeOffset, DateTime> HoraUniversal = new(
        v => v.UtcDateTime,
        v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

    public static void Configurar<T>(EntityTypeBuilder<T> e, string tabla)
        where T : EntidadDeCore
    {
        e.ToTable(tabla);
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasColumnType("binary(16)").ValueGeneratedNever();
        e.Property(x => x.CreadoEn).HasColumnName("creado_en").HasColumnType("datetime(3)").HasConversion(HoraUniversal);
        e.Property(x => x.CreadoPor).HasColumnName("creado_por").HasColumnType("binary(16)");
        e.Property(x => x.DispositivoId).HasColumnName("dispositivo_id").HasColumnType("binary(16)");
        e.Property(x => x.ActualizadoEn).HasColumnName("actualizado_en").HasColumnType("datetime(3)").HasConversion(HoraUniversal);
        e.Property(x => x.ActualizadoPor).HasColumnName("actualizado_por").HasColumnType("binary(16)");
        e.Property(x => x.Version).HasColumnName("version").HasColumnType("int").IsConcurrencyToken();
    }
}

internal sealed class MapeoDeOrganizacion : IEntityTypeConfiguration<Organizacion>
{
    public void Configure(EntityTypeBuilder<Organizacion> e)
    {
        ColumnasComunes.Configurar(e, "core_organizacion");
        e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Organizacion.LongitudNombre).IsRequired();
        e.Property(x => x.Activo).HasColumnName("activo").HasColumnType("tinyint(1)");
        e.HasIndex(x => x.Nombre).IsUnique().HasDatabaseName("uq_core_organizacion_nombre");
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_organizacion_activo", "activo IN (0, 1)");
            t.HasCheckConstraint("ck_core_organizacion_nombre", "CHAR_LENGTH(TRIM(nombre)) > 0");
            t.HasCheckConstraint("ck_core_organizacion_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeEmpresa : IEntityTypeConfiguration<Empresa>
{
    public void Configure(EntityTypeBuilder<Empresa> e)
    {
        ColumnasComunes.Configurar(e, "core_empresa");
        e.Property(x => x.OrganizacionId).HasColumnName("organizacion_id").HasColumnType("binary(16)");
        e.Property(x => x.RazonSocial).HasColumnName("razon_social").HasMaxLength(Empresa.LongitudRazonSocial).IsRequired();
        e.Property(x => x.IdentificadorFiscal).HasColumnName("identificador_fiscal").HasMaxLength(50).IsRequired();
        e.Property(x => x.Moneda).HasColumnName("moneda").HasColumnType("char(3)").IsRequired();
        e.Property(x => x.ZonaHoraria).HasColumnName("zona_horaria").HasMaxLength(64).IsRequired();
        e.Property(x => x.PreciosConImpuesto).HasColumnName("precios_con_impuesto").HasColumnType("tinyint(1)");
        e.Property(x => x.Activo).HasColumnName("activo").HasColumnType("tinyint(1)");
        e.HasIndex(x => new { x.OrganizacionId, x.IdentificadorFiscal }).IsUnique()
            .HasDatabaseName("uq_core_empresa_organizacion_id_identificador_fiscal");
        e.HasOne<Organizacion>().WithMany().HasForeignKey(x => x.OrganizacionId)
            .HasConstraintName("fk_core_empresa_organizacion_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_empresa_razon_social", "CHAR_LENGTH(TRIM(razon_social)) > 0");
            t.HasCheckConstraint("ck_core_empresa_identificador_fiscal", "CHAR_LENGTH(identificador_fiscal) > 0");
            t.HasCheckConstraint("ck_core_empresa_moneda", "moneda REGEXP '^[A-Z]{3}$'");
            t.HasCheckConstraint("ck_core_empresa_zona_horaria", "CHAR_LENGTH(TRIM(zona_horaria)) > 0");
            t.HasCheckConstraint("ck_core_empresa_precios_con_impuesto", "precios_con_impuesto IN (0, 1)");
            t.HasCheckConstraint("ck_core_empresa_activo", "activo IN (0, 1)");
            t.HasCheckConstraint("ck_core_empresa_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeSucursal : IEntityTypeConfiguration<Sucursal>
{
    public void Configure(EntityTypeBuilder<Sucursal> e)
    {
        ColumnasComunes.Configurar(e, "core_sucursal");
        e.Property(x => x.EmpresaId).HasColumnName("empresa_id").HasColumnType("binary(16)");
        e.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(Sucursal.LongitudCodigo).IsRequired();
        e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Sucursal.LongitudNombre).IsRequired();
        e.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired()
            .HasConversion(v => Sucursal.NombreDeEstado(v), v => Sucursal.EstadoDeNombre(v));
        e.HasIndex(x => new { x.EmpresaId, x.Codigo }).IsUnique().HasDatabaseName("uq_core_sucursal_empresa_id_codigo");
        e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId)
            .HasConstraintName("fk_core_sucursal_empresa_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_sucursal_codigo", "CHAR_LENGTH(TRIM(codigo)) > 0");
            t.HasCheckConstraint("ck_core_sucursal_nombre", "CHAR_LENGTH(TRIM(nombre)) > 0");
            t.HasCheckConstraint("ck_core_sucursal_estado", "estado IN ('activa', 'suspendida', 'baja')");
            t.HasCheckConstraint("ck_core_sucursal_version", "version >= 1");
        });
    }
}

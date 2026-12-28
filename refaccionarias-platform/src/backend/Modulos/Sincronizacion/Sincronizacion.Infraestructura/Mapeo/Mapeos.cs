using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Infraestructura.Mapeo;

/// <summary>Destinos de llaves foráneas a tablas de CORE (solo el identificador; nunca se consultan).</summary>
internal sealed class EmpresaDeCore
{
    public Guid Id { get; init; }
}

internal sealed class SucursalDeCore
{
    public Guid Id { get; init; }
}

internal sealed class UsuarioDeCore
{
    public Guid Id { get; init; }
}

internal sealed class MapeoDeReferenciasDeCore : IEntityTypeConfiguration<EmpresaDeCore>, IEntityTypeConfiguration<SucursalDeCore>, IEntityTypeConfiguration<UsuarioDeCore>
{
    public void Configure(EntityTypeBuilder<EmpresaDeCore> e) => Referencia(e, "core_empresa");

    public void Configure(EntityTypeBuilder<SucursalDeCore> e) => Referencia(e, "core_sucursal");

    public void Configure(EntityTypeBuilder<UsuarioDeCore> e) => Referencia(e, "core_usuario");

    private static void Referencia<T>(EntityTypeBuilder<T> e, string tabla)
        where T : class
    {
        e.ToTable(tabla, t => t.ExcludeFromMigrations());
        e.HasKey("Id");
        e.Property<Guid>("Id").HasColumnName("id").HasColumnType("binary(16)").ValueGeneratedNever();
    }
}

internal static class Conversiones
{
    public static readonly ValueConverter<DateTimeOffset, DateTime> HoraUniversal = new(
        v => v.UtcDateTime,
        v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
}

internal sealed class MapeoDeTipo : IEntityTypeConfiguration<TipoDeDispositivo>
{
    public void Configure(EntityTypeBuilder<TipoDeDispositivo> e)
    {
        e.ToTable("syn_tipo_dispositivo");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasColumnType("binary(16)").ValueGeneratedNever();
        e.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(20).IsRequired().UseCollation("utf8mb4_bin");
        e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(100).IsRequired();
        e.Property(x => x.CreadoEn).HasColumnName("creado_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.Version).HasColumnName("version").HasColumnType("int");
        e.HasAlternateKey(x => x.Codigo).HasName("uq_syn_tipo_dispositivo_codigo");
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_syn_tipo_dispositivo_codigo", "codigo REGEXP '^[a-z][a-z0-9]{1,19}$'");
            t.HasCheckConstraint("ck_syn_tipo_dispositivo_nombre", "CHAR_LENGTH(TRIM(nombre)) > 0");
            t.HasCheckConstraint("ck_syn_tipo_dispositivo_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeModuloDeTipo : IEntityTypeConfiguration<ModuloDeTipo>
{
    public void Configure(EntityTypeBuilder<ModuloDeTipo> e)
    {
        e.ToTable("syn_tipo_dispositivo_modulo");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasColumnType("binary(16)").ValueGeneratedNever();
        e.Property(x => x.TipoId).HasColumnName("tipo_id").HasColumnType("binary(16)");
        e.Property(x => x.Modulo).HasColumnName("modulo").HasMaxLength(10).IsRequired().UseCollation("utf8mb4_bin");
        e.Property(x => x.CreadoEn).HasColumnName("creado_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.Version).HasColumnName("version").HasColumnType("int");
        e.HasIndex(x => new { x.TipoId, x.Modulo }).IsUnique().HasDatabaseName("uq_syn_tipo_dispositivo_modulo_tipo_id_modulo");
        e.HasOne<TipoDeDispositivo>().WithMany().HasForeignKey(x => x.TipoId)
            .HasConstraintName("fk_syn_tipo_dispositivo_modulo_tipo_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_syn_tipo_dispositivo_modulo_modulo", "modulo = '*' OR modulo REGEXP '^[a-z][a-z0-9]{1,9}$'");
            t.HasCheckConstraint("ck_syn_tipo_dispositivo_modulo_version", "version >= 1");
        });
    }
}

internal static class ColumnasComunes
{
    /// <summary>Identidad, origen y cambio (modelo-logico §1). Cada llave foránea lleva su índice (modelo-fisico §5).</summary>
    public static void Configurar<T>(EntityTypeBuilder<T> e, string tabla)
        where T : EntidadDeSincronizacion
    {
        e.ToTable(tabla);
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasColumnType("binary(16)").ValueGeneratedNever();
        e.Property(x => x.CreadoEn).HasColumnName("creado_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.CreadoPor).HasColumnName("creado_por").HasColumnType("binary(16)");
        e.Property(x => x.DispositivoOrigenId).HasColumnName("dispositivo_id").HasColumnType("binary(16)");
        e.Property(x => x.ActualizadoEn).HasColumnName("actualizado_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.ActualizadoPor).HasColumnName("actualizado_por").HasColumnType("binary(16)");
        e.Property(x => x.Version).HasColumnName("version").HasColumnType("int").IsConcurrencyToken();
        e.HasIndex(x => x.CreadoPor).HasDatabaseName($"ix_{tabla}_creado_por");
        e.HasIndex(x => x.ActualizadoPor).HasDatabaseName($"ix_{tabla}_actualizado_por");
        e.HasOne<UsuarioDeCore>().WithMany().HasForeignKey(x => x.CreadoPor)
            .HasConstraintName($"fk_{tabla}_creado_por").OnDelete(DeleteBehavior.Restrict);
        e.HasOne<UsuarioDeCore>().WithMany().HasForeignKey(x => x.ActualizadoPor)
            .HasConstraintName($"fk_{tabla}_actualizado_por").OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MapeoDeDispositivo : IEntityTypeConfiguration<Dispositivo>
{
    public void Configure(EntityTypeBuilder<Dispositivo> e)
    {
        ColumnasComunes.Configurar(e, "syn_dispositivo");
        e.Property(x => x.EmpresaId).HasColumnName("empresa_id").HasColumnType("binary(16)");
        e.Property(x => x.SucursalId).HasColumnName("sucursal_id").HasColumnType("binary(16)");
        e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Dispositivo.LongitudNombre).IsRequired();
        e.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(20).IsRequired().UseCollation("utf8mb4_bin");
        e.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired()
            .HasConversion(v => Dispositivo.NombreDeEstado(v), v => Dispositivo.EstadoDeNombre(v));
        e.Property(x => x.ClavePublica).HasColumnName("clave_publica").HasMaxLength(400).UseCollation("utf8mb4_bin");
        e.Property(x => x.Huella).HasColumnName("huella").HasColumnType("binary(32)");
        e.Property(x => x.Proteccion).HasColumnName("proteccion").HasMaxLength(10)
            .HasConversion(v => ProteccionDeLlaves.Nombre(v!.Value), v => ProteccionDeLlaves.DeNombre(v));
        e.Property(x => x.NombreDeclarado).HasColumnName("nombre_declarado").HasMaxLength(Dispositivo.LongitudDescripcion);
        e.Property(x => x.Navegador).HasColumnName("navegador").HasMaxLength(Dispositivo.LongitudDescripcion);
        e.Property(x => x.Sistema).HasColumnName("sistema").HasMaxLength(Dispositivo.LongitudDescripcion);
        e.Property(x => x.ActivadaEn).HasColumnName("activada_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.UltimaActividadEn).HasColumnName("ultima_actividad_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        // La unicidad del nombre solo entre las PCs no revocadas (DEC-112, 2) vive en la base (syn/0003): nombre_vigente es una columna
        // generada, nula si la PC está revocada, y el índice único va sobre ella. La aplicación nunca la escribe.
        e.Property<string?>("NombreVigente").HasColumnName("nombre_vigente").HasMaxLength(Dispositivo.LongitudNombre)
            .HasComputedColumnSql("CASE WHEN estado = 'revocada' THEN NULL ELSE nombre END", stored: false);
        e.HasIndex("SucursalId", "NombreVigente").IsUnique().HasDatabaseName("uq_syn_dispositivo_sucursal_id_nombre_vigente");

        // Lo mismo con la huella del equipo (ADR-018, syn/0028): huella_vigente es nula si la PC está revocada, así que dos PCs no revocadas
        // no comparten huella y una revocada libera la suya. La aplicación nunca la escribe.
        e.Property<byte[]?>("HuellaVigente").HasColumnName("huella_vigente").HasColumnType("binary(32)")
            .HasComputedColumnSql("CASE WHEN estado = 'revocada' THEN NULL ELSE huella END", stored: false);
        e.HasIndex("HuellaVigente").IsUnique().HasDatabaseName("uq_syn_dispositivo_huella_vigente");
        e.HasIndex(x => x.EmpresaId).HasDatabaseName("ix_syn_dispositivo_empresa_id");
        e.HasIndex(x => x.Tipo).HasDatabaseName("ix_syn_dispositivo_tipo");
        e.HasOne<EmpresaDeCore>().WithMany().HasForeignKey(x => x.EmpresaId)
            .HasConstraintName("fk_syn_dispositivo_empresa_id").OnDelete(DeleteBehavior.Restrict);
        e.HasOne<SucursalDeCore>().WithMany().HasForeignKey(x => x.SucursalId)
            .HasConstraintName("fk_syn_dispositivo_sucursal_id").OnDelete(DeleteBehavior.Restrict);
        e.HasOne<TipoDeDispositivo>().WithMany().HasForeignKey(x => x.Tipo).HasPrincipalKey(t => t.Codigo)
            .HasConstraintName("fk_syn_dispositivo_tipo").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_syn_dispositivo_nombre", "CHAR_LENGTH(TRIM(nombre)) > 0");
            t.HasCheckConstraint("ck_syn_dispositivo_estado", "estado IN ('pendiente', 'activa', 'suspendida', 'revocada')");
            t.HasCheckConstraint(
                "ck_syn_dispositivo_clave",
                "(estado IN ('activa', 'suspendida') AND (clave_publica IS NOT NULL OR huella IS NOT NULL) AND activada_en IS NOT NULL) OR (estado = 'pendiente' AND clave_publica IS NULL AND huella IS NULL) OR estado = 'revocada'");
            t.HasCheckConstraint("ck_syn_dispositivo_proteccion", "proteccion IS NULL OR proteccion IN ('tpm', 'software', 'archivo', 'enclave')");
            t.HasCheckConstraint("ck_syn_dispositivo_proteccion_con_huella", "huella IS NOT NULL OR proteccion IS NULL");
            t.HasCheckConstraint("ck_syn_dispositivo_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeCodigoDeActivacion : IEntityTypeConfiguration<CodigoActivacion>
{
    public void Configure(EntityTypeBuilder<CodigoActivacion> e)
    {
        ColumnasComunes.Configurar(e, "syn_codigo_activacion");
        e.Property(x => x.PcId).HasColumnName("pc_id").HasColumnType("binary(16)");
        e.Property(x => x.Resumen).HasColumnName("resumen").HasColumnType("binary(32)").IsRequired();
        e.Property(x => x.VenceEn).HasColumnName("vence_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.UsadoEn).HasColumnName("usado_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.HasIndex(x => x.Resumen).IsUnique().HasDatabaseName("uq_syn_codigo_activacion_resumen");
        e.HasIndex(x => x.PcId).HasDatabaseName("ix_syn_codigo_activacion_pc_id");
        e.HasOne<Dispositivo>().WithMany().HasForeignKey(x => x.PcId)
            .HasConstraintName("fk_syn_codigo_activacion_pc_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t => t.HasCheckConstraint("ck_syn_codigo_activacion_version", "version >= 1"));
    }
}

internal sealed class MapeoDeIntento : IEntityTypeConfiguration<IntentoDeActivacion>
{
    public void Configure(EntityTypeBuilder<IntentoDeActivacion> e)
    {
        e.ToTable("syn_intento_activacion");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasColumnType("binary(16)").ValueGeneratedNever();
        e.Property(x => x.Origen).HasColumnName("origen").HasMaxLength(64).IsRequired().UseCollation("utf8mb4_bin");
        e.Property(x => x.OcurridoEn).HasColumnName("ocurrido_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.ResumenCodigo).HasColumnName("resumen_codigo").HasColumnType("binary(32)");
        e.HasIndex(x => new { x.Origen, x.OcurridoEn }).HasDatabaseName("ix_syn_intento_activacion_origen_ocurrido_en");
        e.HasIndex(x => new { x.ResumenCodigo, x.OcurridoEn }).HasDatabaseName("ix_syn_intento_activacion_resumen_codigo_ocurrido_en");
        e.HasIndex(x => x.OcurridoEn).HasDatabaseName("ix_syn_intento_activacion_ocurrido_en");
        e.ToTable(t => t.HasCheckConstraint("ck_syn_intento_activacion_origen", "CHAR_LENGTH(origen) > 0"));
    }
}

internal sealed class MapeoDeDesafio : IEntityTypeConfiguration<Desafio>
{
    public void Configure(EntityTypeBuilder<Desafio> e)
    {
        e.ToTable("syn_desafio");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasColumnType("binary(16)").ValueGeneratedNever();
        e.Property(x => x.PcId).HasColumnName("pc_id").HasColumnType("binary(16)");
        e.Property(x => x.Resumen).HasColumnName("resumen").HasColumnType("binary(32)").IsRequired();
        e.Property(x => x.CreadoEn).HasColumnName("creado_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.VenceEn).HasColumnName("vence_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.ConsumidoEn).HasColumnName("consumido_en").HasColumnType("datetime(3)").HasConversion(Conversiones.HoraUniversal);
        e.Property(x => x.Origen).HasColumnName("origen").HasMaxLength(64).UseCollation("utf8mb4_bin");
        e.HasIndex(x => new { x.Origen, x.CreadoEn }).HasDatabaseName("ix_syn_desafio_origen_creado_en");
        e.ToTable(t => t.HasCheckConstraint("ck_syn_desafio_origen", "origen IS NULL OR CHAR_LENGTH(origen) > 0"));
        e.HasIndex(x => x.Resumen).IsUnique().HasDatabaseName("uq_syn_desafio_resumen");
        e.HasIndex(x => new { x.PcId, x.CreadoEn }).HasDatabaseName("ix_syn_desafio_pc_id_creado_en");
        e.HasIndex(x => x.VenceEn).HasDatabaseName("ix_syn_desafio_vence_en");
        e.HasOne<Dispositivo>().WithMany().HasForeignKey(x => x.PcId)
            .HasConstraintName("fk_syn_desafio_pc_id").OnDelete(DeleteBehavior.Restrict);
    }
}

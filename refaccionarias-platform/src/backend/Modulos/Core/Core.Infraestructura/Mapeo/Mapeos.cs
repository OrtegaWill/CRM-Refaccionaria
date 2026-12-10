using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Infraestructura.Mapeo;

/// <summary>Columnas comunes de las tablas de CORE (modelo-logico §1), con los tipos de modelo-fisico §2.</summary>
internal static class ColumnasComunes
{
    public static readonly ValueConverter<DateTimeOffset, DateTime> HoraUniversal = new(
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

        // Origen y cambio apuntan al usuario (IT-004 P7, core/0002). dispositivo_id nunca tiene llave foránea: la tabla de
        // dispositivos no es de CORE. Cada llave foránea lleva su índice (modelo-fisico §5).
        e.HasIndex(x => x.CreadoPor).HasDatabaseName($"ix_{tabla}_creado_por");
        e.HasIndex(x => x.ActualizadoPor).HasDatabaseName($"ix_{tabla}_actualizado_por");
        e.HasOne<Usuario>().WithMany().HasForeignKey(x => x.CreadoPor)
            .HasConstraintName($"fk_{tabla}_creado_por").OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ActualizadoPor)
            .HasConstraintName($"fk_{tabla}_actualizado_por").OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MapeoDeOrganizacion : IEntityTypeConfiguration<Organizacion>
{
    public void Configure(EntityTypeBuilder<Organizacion> e)
    {
        ColumnasComunes.Configurar(e, "core_organizacion");
        e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Organizacion.LongitudNombre).IsRequired();
        e.Property(x => x.Activo).HasColumnName("activo").HasColumnType("tinyint(1)");
        e.Property(x => x.EmpresaDuenaId).HasColumnName("empresa_duena_id").HasColumnType("binary(16)");
        e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaDuenaId)
            .HasConstraintName("fk_core_organizacion_empresa_duena_id").OnDelete(DeleteBehavior.Restrict);
        // MySQL crea para la llave foránea un índice con el nombre de la restricción; el modelo lo declara igual para que coincida con la base.
        e.HasIndex(x => x.EmpresaDuenaId).HasDatabaseName("fk_core_organizacion_empresa_duena_id");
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
        e.Property(x => x.ZonaHoraria).HasColumnName("zona_horaria").HasMaxLength(64);
        e.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired()
            .HasConversion(v => Sucursal.NombreDeEstado(v), v => Sucursal.EstadoDeNombre(v));
        e.HasIndex(x => new { x.EmpresaId, x.Codigo }).IsUnique().HasDatabaseName("uq_core_sucursal_empresa_id_codigo");
        e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId)
            .HasConstraintName("fk_core_sucursal_empresa_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_sucursal_codigo", "CHAR_LENGTH(TRIM(codigo)) > 0");
            t.HasCheckConstraint("ck_core_sucursal_nombre", "CHAR_LENGTH(TRIM(nombre)) > 0");
            t.HasCheckConstraint("ck_core_sucursal_zona_horaria", "zona_horaria IS NULL OR CHAR_LENGTH(TRIM(zona_horaria)) > 0");
            t.HasCheckConstraint("ck_core_sucursal_estado", "estado IN ('activa', 'suspendida', 'baja')");
            t.HasCheckConstraint("ck_core_sucursal_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeUsuario : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> e)
    {
        ColumnasComunes.Configurar(e, "core_usuario");
        e.Property(x => x.OrganizacionId).HasColumnName("organizacion_id").HasColumnType("binary(16)");
        e.Property(x => x.NombreAcceso).HasColumnName("nombre_acceso").HasMaxLength(Usuario.LongitudNombreAcceso).IsRequired()
            .UseCollation("utf8mb4_0900_as_ci");
        e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Usuario.LongitudNombre).IsRequired();
        e.Property(x => x.ResumenContrasena).HasColumnName("resumen_contrasena").HasMaxLength(255).IsRequired()
            .UseCollation("utf8mb4_bin");
        e.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired()
            .HasConversion(v => Usuario.NombreDeEstado(v), v => Usuario.EstadoDeNombre(v));
        e.Property(x => x.IntentosFallidos).HasColumnName("intentos_fallidos").HasColumnType("int");
        e.Property(x => x.BloqueadoHasta).HasColumnName("bloqueado_hasta").HasColumnType("datetime(3)").HasConversion(ColumnasComunes.HoraUniversal);
        e.Property(x => x.DebeCambiarContrasena).HasColumnName("debe_cambiar_contrasena").HasColumnType("tinyint(1)");
        e.Property(x => x.ResumenContrasenaAnterior).HasColumnName("resumen_contrasena_anterior").HasMaxLength(255)
            .UseCollation("utf8mb4_bin");
        e.Property(x => x.ContrasenaTemporalVenceEn).HasColumnName("contrasena_temporal_vence_en").HasColumnType("datetime(3)").HasConversion(ColumnasComunes.HoraUniversal);
        e.Property(x => x.BloqueosDelDia).HasColumnName("bloqueos_del_dia").HasColumnType("int");
        e.Property(x => x.DiaDeBloqueos).HasColumnName("dia_de_bloqueos").HasColumnType("date");
        e.Property(x => x.BloqueadoPorIntentos).HasColumnName("bloqueado_por_intentos").HasColumnType("tinyint(1)");
        e.Property(x => x.EmpresaOrigenId).HasColumnName("empresa_origen_id").HasColumnType("binary(16)");
        e.HasIndex(x => x.EmpresaOrigenId).HasDatabaseName("ix_core_usuario_empresa_origen_id");
        e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaOrigenId)
            .HasConstraintName("fk_core_usuario_empresa_origen_id").OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.OrganizacionId, x.NombreAcceso }).IsUnique()
            .HasDatabaseName("uq_core_usuario_organizacion_id_nombre_acceso");
        e.HasOne<Organizacion>().WithMany().HasForeignKey(x => x.OrganizacionId)
            .HasConstraintName("fk_core_usuario_organizacion_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_usuario_nombre_acceso", "CHAR_LENGTH(TRIM(nombre_acceso)) > 0");
            t.HasCheckConstraint("ck_core_usuario_nombre", "CHAR_LENGTH(TRIM(nombre)) > 0");
            t.HasCheckConstraint("ck_core_usuario_resumen_contrasena", "CHAR_LENGTH(resumen_contrasena) > 0");
            t.HasCheckConstraint("ck_core_usuario_estado", "estado IN ('activo', 'bloqueado', 'desactivado')");
            t.HasCheckConstraint("ck_core_usuario_intentos_fallidos", "intentos_fallidos >= 0");
            t.HasCheckConstraint("ck_core_usuario_debe_cambiar_contrasena", "debe_cambiar_contrasena IN (0, 1)");
            t.HasCheckConstraint("ck_core_usuario_bloqueos_del_dia", "bloqueos_del_dia >= 0");
            t.HasCheckConstraint("ck_core_usuario_bloqueado_por_intentos", "bloqueado_por_intentos IN (0, 1)");
            t.HasCheckConstraint("ck_core_usuario_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeRol : IEntityTypeConfiguration<Rol>
{
    public void Configure(EntityTypeBuilder<Rol> e)
    {
        ColumnasComunes.Configurar(e, "core_rol");
        e.Property(x => x.EmpresaId).HasColumnName("empresa_id").HasColumnType("binary(16)");
        e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Rol.LongitudNombre).IsRequired();
        e.Property(x => x.EsSemilla).HasColumnName("es_semilla").HasColumnType("tinyint(1)");
        e.HasIndex(x => new { x.EmpresaId, x.Nombre }).IsUnique().HasDatabaseName("uq_core_rol_empresa_id_nombre");
        e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId)
            .HasConstraintName("fk_core_rol_empresa_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_rol_nombre", "CHAR_LENGTH(TRIM(nombre)) > 0");
            t.HasCheckConstraint("ck_core_rol_es_semilla", "es_semilla IN (0, 1)");
            t.HasCheckConstraint("ck_core_rol_semilla_sin_empresa", "(es_semilla = 1) = (empresa_id IS NULL)");
            t.HasCheckConstraint("ck_core_rol_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDePermiso : IEntityTypeConfiguration<Permiso>
{
    public void Configure(EntityTypeBuilder<Permiso> e)
    {
        ColumnasComunes.Configurar(e, "core_permiso");
        e.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(100).IsRequired().UseCollation("utf8mb4_bin");
        e.Property(x => x.Modulo).HasColumnName("modulo").HasMaxLength(10).IsRequired();
        e.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(200).IsRequired();
        e.Property(x => x.AdmiteLimite).HasColumnName("admite_limite").HasColumnType("tinyint(1)");
        e.HasIndex(x => x.Codigo).IsUnique().HasDatabaseName("uq_core_permiso_codigo");
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_permiso_codigo", "CHAR_LENGTH(TRIM(codigo)) > 0 AND codigo LIKE CONCAT(modulo, '.%')");
            t.HasCheckConstraint("ck_core_permiso_descripcion", "CHAR_LENGTH(TRIM(descripcion)) > 0");
            t.HasCheckConstraint("ck_core_permiso_admite_limite", "admite_limite IN (0, 1)");
            t.HasCheckConstraint("ck_core_permiso_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeRolPermiso : IEntityTypeConfiguration<RolPermiso>
{
    public void Configure(EntityTypeBuilder<RolPermiso> e)
    {
        ColumnasComunes.Configurar(e, "core_rol_permiso");
        e.Property(x => x.RolId).HasColumnName("rol_id").HasColumnType("binary(16)");
        e.Property(x => x.PermisoId).HasColumnName("permiso_id").HasColumnType("binary(16)");
        e.Property(x => x.Limite).HasColumnName("limite").HasColumnType("decimal(14,4)");
        e.HasIndex(x => new { x.RolId, x.PermisoId }).IsUnique().HasDatabaseName("uq_core_rol_permiso_rol_id_permiso_id");
        e.HasIndex(x => x.PermisoId).HasDatabaseName("ix_core_rol_permiso_permiso_id");
        e.HasOne<Rol>().WithMany().HasForeignKey(x => x.RolId)
            .HasConstraintName("fk_core_rol_permiso_rol_id").OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Permiso>().WithMany().HasForeignKey(x => x.PermisoId)
            .HasConstraintName("fk_core_rol_permiso_permiso_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_rol_permiso_limite", "limite IS NULL OR limite >= 0");
            t.HasCheckConstraint("ck_core_rol_permiso_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeAsignacionRol : IEntityTypeConfiguration<AsignacionRol>
{
    public void Configure(EntityTypeBuilder<AsignacionRol> e)
    {
        ColumnasComunes.Configurar(e, "core_asignacion_rol");
        e.Property(x => x.UsuarioId).HasColumnName("usuario_id").HasColumnType("binary(16)");
        e.Property(x => x.RolId).HasColumnName("rol_id").HasColumnType("binary(16)");
        e.Property(x => x.TipoAlcance).HasColumnName("tipo_alcance").HasMaxLength(20).IsRequired()
            .HasConversion(v => AsignacionRol.NombreDeAlcance(v), v => AsignacionRol.AlcanceDeNombre(v));
        e.Property(x => x.AlcanceId).HasColumnName("alcance_id").HasColumnType("binary(16)");
        e.HasIndex(x => new { x.UsuarioId, x.RolId, x.TipoAlcance, x.AlcanceId }).IsUnique().HasDatabaseName("uq_core_asignacion_rol_alcance");
        e.HasIndex(x => x.RolId).HasDatabaseName("ix_core_asignacion_rol_rol_id");
        e.HasIndex(x => x.AlcanceId).HasDatabaseName("ix_core_asignacion_rol_alcance_id");
        e.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId)
            .HasConstraintName("fk_core_asignacion_rol_usuario_id").OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Rol>().WithMany().HasForeignKey(x => x.RolId)
            .HasConstraintName("fk_core_asignacion_rol_rol_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_asignacion_rol_tipo_alcance", "tipo_alcance IN ('organizacion', 'empresa', 'sucursal')");
            t.HasCheckConstraint("ck_core_asignacion_rol_version", "version >= 1");
        });
    }
}

internal sealed class MapeoDeSesion : IEntityTypeConfiguration<Sesion>
{
    public void Configure(EntityTypeBuilder<Sesion> e)
    {
        ColumnasComunes.Configurar(e, "core_sesion");
        e.Property(x => x.UsuarioId).HasColumnName("usuario_id").HasColumnType("binary(16)");
        e.Property(x => x.SucursalId).HasColumnName("sucursal_id").HasColumnType("binary(16)");
        e.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).IsRequired()
            .HasConversion(v => Sesion.NombreDeEstado(v), v => Sesion.EstadoDeNombre(v));
        e.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(40);
        e.Property(x => x.TokenAccesoResumen).HasColumnName("token_acceso_resumen").HasColumnType("binary(32)");
        e.Property(x => x.TokenRenovacionResumen).HasColumnName("token_renovacion_resumen").HasColumnType("binary(32)");
        e.Property(x => x.TokenRenovacionAnteriorResumen).HasColumnName("token_renovacion_anterior_resumen").HasColumnType("binary(32)");
        e.Property(x => x.AccesoVenceEn).HasColumnName("acceso_vence_en").HasColumnType("datetime(3)").HasConversion(ColumnasComunes.HoraUniversal);
        e.Property(x => x.RenovacionVenceEn).HasColumnName("renovacion_vence_en").HasColumnType("datetime(3)").HasConversion(ColumnasComunes.HoraUniversal);
        e.Property(x => x.CerradaEn).HasColumnName("cerrada_en").HasColumnType("datetime(3)").HasConversion(ColumnasComunes.HoraUniversal);
        e.HasIndex(x => x.TokenAccesoResumen).IsUnique().HasDatabaseName("uq_core_sesion_token_acceso_resumen");
        e.HasIndex(x => x.TokenRenovacionResumen).IsUnique().HasDatabaseName("uq_core_sesion_token_renovacion_resumen");
        e.HasIndex(x => x.TokenRenovacionAnteriorResumen).HasDatabaseName("ix_core_sesion_token_renovacion_anterior_resumen");
        e.HasIndex(x => new { x.UsuarioId, x.CreadoEn }).HasDatabaseName("ix_core_sesion_usuario_id_creado_en");
        e.HasIndex(x => x.SucursalId).HasDatabaseName("ix_core_sesion_sucursal_id");
        e.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId)
            .HasConstraintName("fk_core_sesion_usuario_id").OnDelete(DeleteBehavior.Restrict);
        e.HasOne<Sucursal>().WithMany().HasForeignKey(x => x.SucursalId)
            .HasConstraintName("fk_core_sesion_sucursal_id").OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("ck_core_sesion_estado", "estado IN ('activa', 'cerrada', 'rechazada')");
            t.HasCheckConstraint("ck_core_sesion_tokens", "(estado = 'activa' AND usuario_id IS NOT NULL AND sucursal_id IS NOT NULL AND token_acceso_resumen IS NOT NULL AND token_renovacion_resumen IS NOT NULL AND acceso_vence_en IS NOT NULL AND renovacion_vence_en IS NOT NULL AND motivo IS NULL AND cerrada_en IS NULL) OR (estado <> 'activa' AND token_acceso_resumen IS NULL AND token_renovacion_resumen IS NULL AND token_renovacion_anterior_resumen IS NULL AND motivo IS NOT NULL)");
            t.HasCheckConstraint("ck_core_sesion_cierre", "(estado = 'cerrada') = (cerrada_en IS NOT NULL)");
            t.HasCheckConstraint("ck_core_sesion_version", "version >= 1");
        });
    }
}

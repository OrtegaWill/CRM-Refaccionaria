using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>Reglas puras de usuario, sesión, rol y asignación (SPEC-CORE-001 §6 a §8; IT-005 P4, P5, P7).</summary>
public sealed class UsuarioYSesionPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Bloqueo = TimeSpan.FromMinutes(15);
    private static readonly OrigenDelCambio Origen = new(null, Guid.Parse("00000000-0000-7000-8000-0000000000d1"));
    private static readonly PoliticaDeBloqueo Politica = new(5, Bloqueo, 3);
    private static readonly DateOnly Hoy = new(2026, 11, 30);

    private static Usuario UsuarioValido(string acceso = "ana.ficticia") =>
        Usuario.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), acceso, "Ana Ficticia", "resumen-ficticio", Ahora.AddHours(48), Ahora, OrigenDelCambio.Anonimo).Valor;

    // ---- usuario ----

    [Fact]
    public void FR_CORE_005_un_usuario_nuevo_nace_activo_sin_fallos_y_debe_cambiar_su_contrasena()
    {
        var usuario = UsuarioValido();

        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);
        Assert.Equal(0, usuario.IntentosFallidos);
        Assert.True(usuario.DebeCambiarContrasena);
        Assert.Equal(1, usuario.Version);
        Assert.Equal(Ahora, usuario.CreadoEn);
    }

    [Theory]
    [InlineData("ana.ficticia")]
    [InlineData("  ana.ficticia  ")]
    [InlineData("ana@ficticia.example")]
    public void P7_el_nombre_de_acceso_se_guarda_sin_espacios_en_los_extremos(string captura)
    {
        Assert.Equal(captura.Trim(), UsuarioValido(captura).NombreAcceso);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ana ficticia")]
    [InlineData("ana\tficticia")]
    public void SPEC_CORE_001_7_un_nombre_de_acceso_vacio_o_con_espacios_se_rechaza(string? acceso)
    {
        var resultado = Usuario.Crear(Guid.NewGuid(), Guid.NewGuid(), null, acceso, "Ana", "resumen", Ahora.AddHours(48), Ahora, Origen);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoDatosInvalidos, resultado.Error!.Codigo);
        Assert.Contains(resultado.Error.Detalle, d => d.Campo == "nombreAcceso");
    }

    [Fact]
    public void Un_usuario_con_varios_datos_invalidos_los_reporta_todos_a_la_vez()
    {
        var resultado = Usuario.Crear(Guid.NewGuid(), Guid.NewGuid(), null, new string('a', 101), " ", "resumen", Ahora.AddHours(48), Ahora, Origen);

        Assert.Equal(["nombreAcceso", "nombre"], resultado.Error!.Detalle.Select(d => d.Campo));
    }

    [Fact]
    public void P4_el_quinto_fallo_consecutivo_bloquea_temporalmente_y_el_contador_vuelve_a_cero()
    {
        var usuario = UsuarioValido();

        for (var i = 1; i <= 4; i++)
        {
            Assert.Equal(ResultadoDeFallo.Contado, usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen));
            Assert.Equal(i, usuario.IntentosFallidos);
            Assert.False(usuario.TieneBloqueoTemporal(Ahora));
        }

        Assert.Equal(ResultadoDeFallo.BloqueoTemporal, usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen));

        Assert.True(usuario.TieneBloqueoTemporal(Ahora));
        Assert.True(usuario.TieneBloqueoTemporal(Ahora + Bloqueo - TimeSpan.FromSeconds(1)));
        Assert.False(usuario.TieneBloqueoTemporal(Ahora + Bloqueo));
        Assert.Equal(0, usuario.IntentosFallidos);
        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);
    }

    [Fact]
    public void P4_un_acceso_correcto_reinicia_el_contador_y_sin_nada_que_reiniciar_no_sube_la_version()
    {
        var usuario = UsuarioValido();
        usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen);
        usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen);
        var version = usuario.Version;

        usuario.RegistrarAccesoCorrecto(Ahora, Origen);
        Assert.Equal(0, usuario.IntentosFallidos);
        Assert.Equal(version + 1, usuario.Version);

        usuario.RegistrarAccesoCorrecto(Ahora, Origen);
        Assert.Equal(version + 1, usuario.Version);
    }

    [Fact]
    public void FR_CORE_004_bloquear_desbloquear_y_desactivar_siguen_sus_transiciones()
    {
        var usuario = UsuarioValido();

        Assert.False(usuario.Desbloquear(Ahora, Origen).EsCorrecto);
        Assert.True(usuario.Bloquear(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoDeUsuario.Bloqueado, usuario.Estado);
        Assert.Equal(ErroresCore.CodigoTransicionDeUsuarioInvalida, usuario.Bloquear(Ahora, Origen).Error!.Codigo);

        Assert.True(usuario.Desbloquear(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);

        Assert.True(usuario.Desactivar(Ahora, Origen).EsCorrecto);
        Assert.False(usuario.Bloquear(Ahora, Origen).EsCorrecto);
        Assert.False(usuario.Desbloquear(Ahora, Origen).EsCorrecto);
        Assert.False(usuario.Desactivar(Ahora, Origen).EsCorrecto);
    }

    [Fact]
    public void P4_desbloquear_a_un_usuario_bloqueado_por_un_administrador_limpia_el_contador_y_el_bloqueo_temporal()
    {
        var usuario = UsuarioValido();
        usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen);
        usuario.Bloquear(Ahora, Origen);

        usuario.Desbloquear(Ahora, Origen);

        Assert.Equal(0, usuario.IntentosFallidos);
        Assert.Null(usuario.BloqueadoHasta);
    }

    [Fact]
    public void FR_CORE_005_cambiar_la_contrasena_levanta_la_obligacion_y_limpia_los_fallos()
    {
        var usuario = UsuarioValido();
        usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen);

        usuario.CambiarContrasena("otro-resumen", Ahora, Origen);

        Assert.False(usuario.DebeCambiarContrasena);
        Assert.Equal("otro-resumen", usuario.ResumenContrasena);
        Assert.Equal(0, usuario.IntentosFallidos);
    }

    [Theory]
    [InlineData("activo", EstadoDeUsuario.Activo)]
    [InlineData("bloqueado", EstadoDeUsuario.Bloqueado)]
    [InlineData("desactivado", EstadoDeUsuario.Desactivado)]
    public void El_estado_de_usuario_se_guarda_con_su_nombre_y_vuelve(string nombre, EstadoDeUsuario estado)
    {
        Assert.Equal(nombre, Usuario.NombreDeEstado(estado));
        Assert.Equal(estado, Usuario.EstadoDeNombre(nombre));
        Assert.Throws<ArgumentOutOfRangeException>(() => Usuario.EstadoDeNombre("otro"));
    }

    // ---- rol y asignación ----

    [Fact]
    public void Un_rol_lleva_su_empresa_su_nombre_y_si_es_semilla()
    {
        var empresa = Guid.NewGuid();
        var rol = Rol.Crear(Guid.NewGuid(), empresa, "  Administrador  ", false, Ahora, Origen).Valor;

        Assert.Equal(empresa, rol.EmpresaId);
        Assert.Equal("Administrador", rol.Nombre);
        Assert.False(rol.EsSemilla);
        Assert.False(Rol.Crear(Guid.NewGuid(), empresa, " ", false, Ahora, Origen).EsCorrecto);
    }

    [Theory]
    [InlineData("organizacion", TipoDeAlcance.Organizacion)]
    [InlineData("empresa", TipoDeAlcance.Empresa)]
    [InlineData("sucursal", TipoDeAlcance.Sucursal)]
    public void El_tipo_de_alcance_se_guarda_con_su_nombre_y_vuelve(string nombre, TipoDeAlcance tipo)
    {
        Assert.Equal(nombre, AsignacionRol.NombreDeAlcance(tipo));
        Assert.Equal(tipo, AsignacionRol.AlcanceDeNombre(nombre));
        Assert.Throws<ArgumentOutOfRangeException>(() => AsignacionRol.AlcanceDeNombre("otro"));
    }

    // ---- sesión ----

    private static Sesion SesionNueva(byte[]? acceso = null, byte[]? renovacion = null) =>
        Sesion.Abrir(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            acceso ?? TokenOpaco.Generar().Resumen,
            renovacion ?? TokenOpaco.Generar().Resumen,
            TimeSpan.FromMinutes(15),
            TimeSpan.FromHours(12),
            Ahora);

    [Fact]
    public void P2_una_sesion_nueva_esta_activa_y_vence_segun_la_vida_de_cada_token()
    {
        var sesion = SesionNueva();

        Assert.Equal(EstadoDeSesion.Activa, sesion.Estado);
        Assert.Equal(Ahora.AddMinutes(15), sesion.AccesoVenceEn);
        Assert.Equal(Ahora.AddHours(12), sesion.RenovacionVenceEn);
        Assert.True(sesion.AccesoVigente(Ahora));
        Assert.True(sesion.AccesoVigente(Ahora.AddMinutes(15).AddTicks(-1)));
        Assert.False(sesion.AccesoVigente(Ahora.AddMinutes(15)));
        Assert.True(sesion.RenovacionVigente(Ahora.AddMinutes(15)));
        Assert.False(sesion.RenovacionVigente(Ahora.AddHours(12)));
    }

    [Fact]
    public void P2_renovar_rota_ambos_tokens_y_deja_el_de_renovacion_anterior_para_detectar_su_reutilizacion()
    {
        var viejoAcceso = TokenOpaco.Generar().Resumen;
        var viejoRenovacion = TokenOpaco.Generar().Resumen;
        var sesion = SesionNueva(viejoAcceso, viejoRenovacion);
        var nuevoAcceso = TokenOpaco.Generar().Resumen;
        var nuevoRenovacion = TokenOpaco.Generar().Resumen;

        sesion.Renovar(nuevoAcceso, nuevoRenovacion, TimeSpan.FromMinutes(15), Ahora.AddMinutes(10), Origen);

        Assert.Equal(nuevoAcceso, sesion.TokenAccesoResumen);
        Assert.Equal(nuevoRenovacion, sesion.TokenRenovacionResumen);
        Assert.Equal(viejoRenovacion, sesion.TokenRenovacionAnteriorResumen);
        Assert.Equal(Ahora.AddMinutes(25), sesion.AccesoVenceEn);
        Assert.Equal(2, sesion.Version);
    }

    [Fact]
    public void PS_07_cerrar_una_sesion_descarta_todos_los_resumenes_y_cerrarla_otra_vez_no_hace_nada()
    {
        var sesion = SesionNueva();

        sesion.Cerrar(MotivosDeSesion.CierreDelUsuario, Ahora.AddMinutes(1), Origen);
        var version = sesion.Version;
        sesion.Cerrar(MotivosDeSesion.OtroDispositivo, Ahora.AddMinutes(2), Origen);

        Assert.Equal(EstadoDeSesion.Cerrada, sesion.Estado);
        Assert.Null(sesion.TokenAccesoResumen);
        Assert.Null(sesion.TokenRenovacionResumen);
        Assert.Null(sesion.TokenRenovacionAnteriorResumen);
        Assert.Equal(MotivosDeSesion.CierreDelUsuario, sesion.Motivo);
        Assert.Equal(Ahora.AddMinutes(1), sesion.CerradaEn);
        Assert.Equal(version, sesion.Version);
        Assert.False(sesion.AccesoVigente(Ahora));
        Assert.False(sesion.RenovacionVigente(Ahora));
        Assert.Throws<InvalidOperationException>(() =>
            sesion.Renovar(TokenOpaco.Generar().Resumen, TokenOpaco.Generar().Resumen, TimeSpan.FromMinutes(1), Ahora, Origen));
    }

    [Fact]
    public void P5_un_intento_rechazado_guarda_el_motivo_real_y_ningun_token()
    {
        var sesion = Sesion.Rechazar(Guid.NewGuid(), MotivosDeSesion.SinAsignacion, Guid.NewGuid(), null, Guid.NewGuid(), Ahora);

        Assert.Equal(EstadoDeSesion.Rechazada, sesion.Estado);
        Assert.Equal(MotivosDeSesion.SinAsignacion, sesion.Motivo);
        Assert.Null(sesion.TokenAccesoResumen);
        Assert.Null(sesion.CreadoPor);
        Assert.False(sesion.AccesoVigente(Ahora));
    }

    // ---- P8: ejemplos neutros ----

    [Fact]
    public void P8_el_codigo_de_core_no_menciona_pais_ni_moneda_en_mensajes_ni_comentarios()
    {
        var carpeta = Path.Combine(RaizDeLaSolucion(), "Modulos", "Core");
        var archivos = Directory.EnumerateFiles(carpeta, "*.cs", SearchOption.AllDirectories)
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                     && !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(archivos);

        var hallazgos = archivos
            .Where(a => File.ReadAllText(a).Contains("MXN", StringComparison.Ordinal)
                     || File.ReadAllText(a).Contains("Mexico", StringComparison.OrdinalIgnoreCase)
                     || File.ReadAllText(a).Contains("México", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(hallazgos.Count == 0, string.Join(Environment.NewLine, hallazgos));
    }

    [Fact]
    public void P8_los_mensajes_de_validacion_de_moneda_y_zona_horaria_no_traen_ejemplos_de_un_pais()
    {
        var errores = new List<Plataforma.Compartido.DetalleError>();

        _ = Validaciones.Moneda("??", errores);
        _ = Validaciones.ZonaHoraria("Nada/Nada", errores);

        Assert.Equal(2, errores.Count);
        Assert.All(errores, e => Assert.DoesNotContain("MXN", e.Mensaje, StringComparison.Ordinal));
        Assert.All(errores, e => Assert.DoesNotContain("Mexico", e.Mensaje, StringComparison.OrdinalIgnoreCase));
    }

    private static string RaizDeLaSolucion()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "Plataforma.sln")))
        {
            directorio = directorio.Parent;
        }

        return directorio?.FullName ?? throw new InvalidOperationException("No se encontró Plataforma.sln hacia arriba.");
    }
}

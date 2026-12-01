using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>
/// Reglas puras de la política de acceso (IT-015; DEC-085, DEC-088, DEC-099): contraseña, bloqueos por fallos, vida de la sesión,
/// alcance de los permisos de administración y día local. Cada prueba lleva el criterio de IT-015 o la decisión que verifica.
/// </summary>
public sealed class PoliticaDeAccesoPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly OrigenDelCambio Origen = new(null, Guid.Parse("00000000-0000-7000-8000-0000000000d1"));
    private static readonly PoliticaDeBloqueo Politica = new(5, TimeSpan.FromMinutes(15), 3);
    private static readonly DateOnly Hoy = new(2026, 11, 30);

    private static Usuario UsuarioNuevo() =>
        Usuario.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ana", "Ana Ficticia", "resumen-ficticio", Ahora.AddHours(48), Ahora, Origen).Valor;

    private static List<DetalleError> Validar(string? contrasena, string? usuario = "ana", int minimo = 4, int maximo = 8)
    {
        var errores = new List<DetalleError>();
        PoliticaDeContrasena.Validar("contrasena", contrasena, usuario, minimo, maximo, errores);
        return errores;
    }

    // ---- política de contraseña (criterio 2) ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("123456789")]
    public void AC_IT015_2_la_regla_de_largo_rechaza_menos_de_cuatro_y_mas_de_ocho(string? contrasena)
    {
        Assert.Equal([PoliticaDeContrasena.ReglaLargo], Validar(contrasena).Select(d => d.Mensaje));
    }

    [Theory]
    [InlineData("Kd7q")]
    [InlineData("Kd7qPw2x")]
    [InlineData("qT9!zx")]
    public void AC_IT015_2_cuatro_y_ocho_caracteres_sin_exigir_especiales_cumplen(string contrasena)
    {
        Assert.Empty(Validar(contrasena));
    }

    [Theory]
    [InlineData("ana-K7q")]
    [InlineData("ANA-K7q")]
    [InlineData("xxAnaxx")]
    public void AC_IT015_2_la_regla_del_nombre_de_acceso_rechaza_contenerlo_sin_distinguir_mayusculas(string contrasena)
    {
        Assert.Equal([PoliticaDeContrasena.ReglaContieneUsuario], Validar(contrasena).Select(d => d.Mensaje));
    }

    [Theory]
    [InlineData("password")]
    [InlineData("PASSWORD")]
    [InlineData("Qwerty")]
    [InlineData("12345678")]
    [InlineData("hola1234")]
    [InlineData("Mexico1")]
    public void AC_IT015_2_la_regla_de_comunes_rechaza_la_lista_sin_distinguir_mayusculas(string contrasena)
    {
        Assert.Contains(PoliticaDeContrasena.ReglaComun, Validar(contrasena, usuario: "zzz", maximo: 12).Select(d => d.Mensaje));
    }

    [Fact]
    public void AC_IT015_2_la_lista_de_comunes_trae_unas_mil_y_una_contrasena_que_no_esta_pasa()
    {
        Assert.True(PoliticaDeContrasena.EsComun("password"));
        Assert.False(PoliticaDeContrasena.EsComun("Zq4mTr8w"));
        var texto = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Modulos", "Core", "Core.Dominio", "contrasenas-comunes.txt"));
        var entradas = texto.Count(l => l.Length > 0 && l[0] != '#');
        Assert.InRange(entradas, 900, 1200);
        Assert.Contains(texto, l => l.Contains("MIT", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT015_2_varias_reglas_incumplidas_se_informan_todas_pero_un_largo_invalido_no_evalua_las_demas()
    {
        Assert.Equal(
            [PoliticaDeContrasena.ReglaContieneUsuario, PoliticaDeContrasena.ReglaComun],
            Validar("password", usuario: "pass").Select(d => d.Mensaje));
        Assert.Equal([PoliticaDeContrasena.ReglaLargo], Validar("ana", usuario: "ana").Select(d => d.Mensaje));
    }

    [Fact]
    public void AC_IT015_2_la_regla_de_repetida_compara_con_la_derivacion_de_la_actual_y_de_la_anterior_nunca_en_claro()
    {
        var actual = DerivacionDeContrasena.Derivar("Actual77", 1000);
        var anterior = DerivacionDeContrasena.Derivar("Previa88", 1000);

        Assert.True(PoliticaDeContrasena.EsRepetida("Actual77", actual, anterior));
        Assert.True(PoliticaDeContrasena.EsRepetida("Previa88", actual, anterior));
        Assert.False(PoliticaDeContrasena.EsRepetida("Nueva99x", actual, anterior));
        Assert.False(PoliticaDeContrasena.EsRepetida("Previa88", actual, null));
        Assert.DoesNotContain("Actual77", actual, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_IT015_2_el_error_dice_que_regla_fallo_en_el_detalle_y_en_el_mensaje()
    {
        var error = ErroresCore.ContrasenaNoCumplePolitica(
            [new DetalleError("contrasena", PoliticaDeContrasena.ReglaLargo), new DetalleError("contrasena", PoliticaDeContrasena.ReglaComun)], 4, 8);

        Assert.Equal("core.usuario.contrasena_no_cumple_politica", error.Codigo);
        Assert.Equal(["largo", "comun"], error.Detalle.Select(d => d.Mensaje));
        Assert.Contains("de 4 a 8", error.Mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_IT015_2_la_contrasena_temporal_generada_son_ocho_caracteres_sin_ambiguos_y_cumple_la_politica()
    {
        var generador = new GeneradorDeContrasenaTemporal();
        var vistas = new HashSet<string>();
        for (var i = 0; i < 2000; i++)
        {
            var temporal = generador.Generar();
            vistas.Add(temporal);
            Assert.Equal(8, temporal.Length);
            Assert.DoesNotContain(temporal, c => "0O1lI".Contains(c, StringComparison.Ordinal));
        }

        Assert.True(vistas.Count > 1990, "El generador debe producir valores distintos.");
        // El nombre de acceso queda fuera del alfabeto (que excluye 0 y 1): la comparación no distingue mayúsculas y un nombre de letras aparece por azar (B1 de IT-015).
        Assert.All(vistas.Take(200), v => Assert.Empty(Validar(v, usuario: "0000")));
    }

    [Fact]
    public void DEC_085_los_valores_por_omision_son_los_del_negocio()
    {
        var o = new OpcionesDeSesion();

        Assert.Equal(4, o.LongitudMinimaContrasena);
        Assert.Equal(8, o.LongitudMaximaContrasena);
        Assert.Equal(5, o.IntentosMaximos);
        Assert.Equal(TimeSpan.FromMinutes(15), o.Bloqueo);
        Assert.Equal(3, o.BloqueosPorDia);
        Assert.Equal(TimeSpan.FromHours(48), o.VigenciaTemporal);
        Assert.Equal(TimeSpan.FromHours(10), o.VidaRenovacion);
        Assert.Equal(TimeSpan.FromMinutes(15), o.VidaAcceso);
        Assert.Empty(o.Validar());
    }

    [Theory]
    [InlineData("IntentosMaximos")]
    [InlineData("BloqueosPorDia")]
    [InlineData("VigenciaTemporalHoras")]
    [InlineData("LongitudMaximaContrasena")]
    public void DEC_085_un_valor_fuera_de_rango_se_reporta(string campo)
    {
        var o = new OpcionesDeSesion();
        switch (campo)
        {
            case "IntentosMaximos": o.IntentosMaximos = 0; break;
            case "BloqueosPorDia": o.BloqueosPorDia = 0; break;
            case "VigenciaTemporalHoras": o.VigenciaTemporalHoras = 0; break;
            default: o.LongitudMaximaContrasena = 3; break;
        }

        Assert.Contains(o.Validar(), p => p.Contains(campo, StringComparison.Ordinal));
    }

    // ---- bloqueos (criterio 4) ----

    [Fact]
    public void AC_IT015_4_el_quinto_fallo_bloquea_temporalmente_y_el_cuarto_no()
    {
        var usuario = UsuarioNuevo();
        for (var i = 1; i <= 4; i++)
        {
            Assert.Equal(ResultadoDeFallo.Contado, usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen));
            Assert.Equal(5 - i, usuario.IntentosRestantes(Ahora, Politica));
        }

        Assert.Equal(ResultadoDeFallo.BloqueoTemporal, usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen));
        Assert.True(usuario.TieneBloqueoTemporal(Ahora));
        Assert.Equal(0, usuario.IntentosRestantes(Ahora, Politica));
        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);
        Assert.Equal(1, usuario.BloqueosDelDia);
    }

    [Fact]
    public void AC_IT015_4_el_tercer_bloqueo_del_dia_deja_la_cuenta_bloqueada_hasta_que_un_administrador_la_libere()
    {
        var usuario = UsuarioNuevo();
        var resultados = new List<ResultadoDeFallo>();
        for (var bloqueo = 0; bloqueo < 3; bloqueo++)
        {
            for (var i = 0; i < 5; i++)
            {
                resultados.Add(usuario.RegistrarFalloDeAcceso(Ahora.AddMinutes(bloqueo * 20), Politica, Hoy, Origen));
            }
        }

        Assert.Equal(ResultadoDeFallo.BloqueoTemporal, resultados[4]);
        Assert.Equal(ResultadoDeFallo.BloqueoTemporal, resultados[9]);
        Assert.Equal(ResultadoDeFallo.ExigeAdministrador, resultados[14]);
        Assert.Equal(EstadoDeUsuario.Bloqueado, usuario.Estado);
        Assert.True(usuario.BloqueadoPorIntentos);
        Assert.Null(usuario.BloqueadoHasta);
        Assert.Equal(0, usuario.IntentosRestantes(Ahora, Politica));

        Assert.True(usuario.Desbloquear(Ahora, Origen).EsCorrecto);
        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);
        Assert.Equal(0, usuario.BloqueosDelDia);
        Assert.False(usuario.BloqueadoPorIntentos);
        Assert.Equal(5, usuario.IntentosRestantes(Ahora, Politica));
    }

    [Fact]
    public void AC_IT015_4_los_bloqueos_se_cuentan_por_dia_y_un_dia_nuevo_empieza_de_cero()
    {
        var usuario = UsuarioNuevo();
        void Bloquear(DateOnly dia)
        {
            for (var i = 0; i < 5; i++)
            {
                usuario.RegistrarFalloDeAcceso(Ahora, Politica, dia, Origen);
            }
        }

        Bloquear(Hoy);
        Bloquear(Hoy);
        Bloquear(Hoy.AddDays(1));

        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);
        Assert.Equal(1, usuario.BloqueosDelDia);
        Assert.Equal(Hoy.AddDays(1), usuario.DiaDeBloqueos);
    }

    [Fact]
    public void AC_IT015_4_un_acceso_correcto_reinicia_los_fallos_seguidos_pero_no_borra_los_bloqueos_del_dia()
    {
        var usuario = UsuarioNuevo();
        for (var i = 0; i < 5; i++)
        {
            usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen);
        }

        usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen);
        usuario.RegistrarAccesoCorrecto(Ahora, Origen);

        Assert.Equal(0, usuario.IntentosFallidos);
        Assert.Equal(1, usuario.BloqueosDelDia);
        Assert.Equal(5, usuario.IntentosRestantes(Ahora.AddMinutes(16), Politica));
    }

    [Fact]
    public void DEC_099_10_reactivar_a_un_usuario_reinicia_sus_contadores()
    {
        var usuario = UsuarioNuevo();
        for (var i = 0; i < 3; i++)
        {
            usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen);
        }

        usuario.Desactivar(Ahora, Origen);
        Assert.True(usuario.Reactivar(Ahora, Origen).EsCorrecto);

        Assert.Equal(0, usuario.IntentosFallidos);
        Assert.Equal(0, usuario.BloqueosDelDia);
        Assert.Null(usuario.BloqueadoHasta);
        Assert.Equal(5, usuario.IntentosRestantes(Ahora, Politica));
    }

    [Fact]
    public void DEC_099_11_restablecer_deja_la_contrasena_pendiente_con_vencimiento_guarda_la_anterior_y_levanta_solo_el_bloqueo_por_intentos()
    {
        var usuario = UsuarioNuevo();
        usuario.CambiarContrasena("resumen-uno", Ahora, Origen);
        for (var i = 0; i < 15; i++)
        {
            usuario.RegistrarFalloDeAcceso(Ahora, Politica, Hoy, Origen);
        }

        Assert.Equal(EstadoDeUsuario.Bloqueado, usuario.Estado);

        var restablecida = usuario.RestablecerContrasena("resumen-temporal", Ahora.AddHours(48), Ahora, Origen);

        Assert.True(restablecida.EsCorrecto);
        Assert.Equal(EstadoDeUsuario.Activo, usuario.Estado);
        Assert.True(usuario.DebeCambiarContrasena);
        Assert.Equal("resumen-temporal", usuario.ResumenContrasena);
        Assert.Equal("resumen-uno", usuario.ResumenContrasenaAnterior);
        Assert.False(usuario.ContrasenaTemporalVencida(Ahora.AddHours(47)));
        Assert.True(usuario.ContrasenaTemporalVencida(Ahora.AddHours(48)));
        Assert.Equal(0, usuario.BloqueosDelDia);
        Assert.Equal(0, usuario.IntentosFallidos);

        var manual = UsuarioNuevo();
        manual.Bloquear(Ahora, Origen);
        manual.RestablecerContrasena("resumen-temporal", Ahora.AddHours(48), Ahora, Origen);
        Assert.Equal(EstadoDeUsuario.Bloqueado, manual.Estado);
    }

    [Fact]
    public void DEC_099_11_no_se_restablece_la_contrasena_de_un_usuario_desactivado()
    {
        var usuario = UsuarioNuevo();
        usuario.Desactivar(Ahora, Origen);

        Assert.Equal(
            ErroresCore.CodigoTransicionDeUsuarioInvalida,
            usuario.RestablecerContrasena("resumen-temporal", Ahora.AddHours(48), Ahora, Origen).Error!.Codigo);
    }

    [Fact]
    public void DEC_085_cambiar_la_contrasena_quita_el_vencimiento_de_la_temporal_y_guarda_la_anterior()
    {
        var usuario = UsuarioNuevo();
        Assert.NotNull(usuario.ContrasenaTemporalVenceEn);

        usuario.CambiarContrasena("resumen-nuevo", Ahora, Origen);

        Assert.Null(usuario.ContrasenaTemporalVenceEn);
        Assert.False(usuario.ContrasenaTemporalVencida(Ahora.AddDays(30)));
        Assert.Equal("resumen-ficticio", usuario.ResumenContrasenaAnterior);
    }

    // ---- día local (criterio 4) ----

    [Theory]
    [InlineData("UTC", 2026, 11, 30)]
    [InlineData("America/Mexico_City", 2026, 11, 29)]
    [InlineData("Asia/Tokyo", 2026, 11, 30)]
    [InlineData("No/Existe", 2026, 11, 30)]
    public void AC_IT015_4_el_dia_se_cuenta_en_la_zona_horaria_de_la_empresa(string zona, int anio, int mes, int dia)
    {
        // 02:30 UTC del 30 de noviembre: en la Ciudad de México todavía es el 29 por la tarde.
        var instante = new DateTimeOffset(2026, 11, 30, 2, 30, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(anio, mes, dia), ZonaDelNegocio.DiaLocal(instante, zona));
    }

    // ---- vida de la sesión (criterio 8) ----

    private static Sesion SesionAbierta(TimeSpan acceso, TimeSpan sesion) =>
        Sesion.Abrir(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            TokenOpaco.Generar().Resumen, TokenOpaco.Generar().Resumen, acceso, sesion, Ahora);

    [Fact]
    public void AC_IT015_8_la_sesion_tiene_un_tope_desde_el_inicio_que_ninguna_renovacion_extiende()
    {
        var sesion = SesionAbierta(TimeSpan.FromMinutes(15), TimeSpan.FromHours(10));
        var tope = Ahora.AddHours(10);
        Assert.Equal(tope, sesion.RenovacionVenceEn);
        Assert.Equal(Ahora.AddMinutes(15), sesion.AccesoVenceEn);

        // Renovaciones cada 14 minutos hasta pasar el tope.
        var momento = Ahora;
        while (momento < tope)
        {
            momento = momento.AddMinutes(14);
            sesion.Renovar(TokenOpaco.Generar().Resumen, TokenOpaco.Generar().Resumen, TimeSpan.FromMinutes(15), momento, Origen);
            Assert.Equal(tope, sesion.RenovacionVenceEn);
            Assert.True(sesion.AccesoVenceEn <= tope);
        }

        Assert.Equal(tope, sesion.AccesoVenceEn);
        Assert.False(sesion.AccesoVigente(tope));
        Assert.False(sesion.RenovacionVigente(tope));
    }

    [Fact]
    public void AC_IT015_8_el_acceso_inicial_tampoco_pasa_del_tope()
    {
        var sesion = SesionAbierta(TimeSpan.FromHours(12), TimeSpan.FromHours(10));

        Assert.Equal(Ahora.AddHours(10), sesion.AccesoVenceEn);
    }

    // ---- alcance de los permisos de administración (criterio 5) ----

    private static readonly Guid Organizacion = Guid.Parse("00000000-0000-7000-8000-00000000f001");
    private static readonly Guid Empresa = Guid.Parse("00000000-0000-7000-8000-00000000f002");
    private static readonly Guid Sucursal = Guid.Parse("00000000-0000-7000-8000-00000000f003");
    private static readonly UbicacionEvaluable Aqui = new(Sucursal, Empresa, Organizacion);

    [Theory]
    [InlineData(PermisosDeCoreNombres.Usuario)]
    [InlineData(PermisosDeCoreNombres.Rol)]
    [InlineData(PermisosDeCoreNombres.SucursalPermiso)]
    public void DEC_099_8_una_asignacion_de_una_sola_sucursal_no_concede_los_permisos_de_administracion(string permiso)
    {
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui, [new AsignacionEvaluable(TipoDeAlcance.Sucursal, Sucursal, Empresa, [new ConcesionDeRol(permiso, null)])]);

        Assert.False(conjunto.Tiene(permiso));
    }

    [Theory]
    [InlineData(PermisosDeCoreNombres.Usuario, TipoDeAlcance.Empresa)]
    [InlineData(PermisosDeCoreNombres.Rol, TipoDeAlcance.Empresa)]
    [InlineData(PermisosDeCoreNombres.SucursalPermiso, TipoDeAlcance.Organizacion)]
    public void DEC_099_8_una_asignacion_de_toda_la_empresa_si_los_concede(string permiso, TipoDeAlcance alcance)
    {
        var id = alcance == TipoDeAlcance.Empresa ? Empresa : Organizacion;
        var conjunto = EvaluadorDePermisos.Evaluar(Aqui, [new AsignacionEvaluable(alcance, id, Empresa, [new ConcesionDeRol(permiso, null)])]);

        Assert.True(conjunto.Tiene(permiso));
    }

    [Fact]
    public void DEC_099_8_la_restriccion_es_solo_de_los_permisos_de_administracion_de_core()
    {
        var conjunto = EvaluadorDePermisos.Evaluar(
            Aqui,
            [new AsignacionEvaluable(TipoDeAlcance.Sucursal, Sucursal, Empresa, [new ConcesionDeRol("ven.venta.crear", null), new ConcesionDeRol(PermisosDeCore.UsuarioAdministrar, null)])]);

        Assert.True(conjunto.Tiene("ven.venta.crear"));
        Assert.False(conjunto.Tiene(PermisosDeCore.UsuarioAdministrar));
    }

    private static class PermisosDeCoreNombres
    {
        public const string Usuario = PermisosDeCore.UsuarioAdministrar;
        public const string Rol = PermisosDeCore.RolAdministrar;
        public const string SucursalPermiso = PermisosDeCore.SucursalAdministrar;
    }
}

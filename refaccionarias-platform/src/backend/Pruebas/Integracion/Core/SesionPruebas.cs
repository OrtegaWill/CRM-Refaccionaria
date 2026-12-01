using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// Inicio, validación, renovación y cierre de sesión contra MySQL 8.4 real y los guiones reales (SPEC-CORE-001 §6.1 y §8;
/// IT-005, tarea T4). Las pruebas de rutas HTTP están en <c>RutasDeSesionPruebas</c>. Los datos son ficticios.
/// </summary>
public sealed class SesionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> NuevoEscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static string Hex(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Alterar(string token) => (token[0] == 'A' ? "B" : "A") + token[1..];

    // ---- criterio 4: tokens emitidos, solo resúmenes en la base ----

    [Fact]
    public async Task AC_IT005_4_credenciales_correctas_en_un_dispositivo_reconocido_emiten_tokens_y_en_la_base_solo_quedan_sus_resumenes()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");

        var sesion = await e.IniciarCorrectamenteAsync("ana");

        Assert.Equal(usuario.Id, sesion.UsuarioId);
        Assert.Equal(EscenarioDeSesion.SucursalId, sesion.SucursalId);
        Assert.True(sesion.DebeCambiarContrasena);
        Assert.Equal(e.Reloj.Ahora.AddMinutes(15), sesion.Tokens.AccesoVenceEn);
        Assert.Equal(e.Reloj.Ahora.AddHours(12), sesion.Tokens.RenovacionVenceEn);
        Assert.NotEqual(sesion.Tokens.TokenAcceso, sesion.Tokens.TokenRenovacion);
        Assert.Equal(1, await e.ContarAsync("core_sesion", $"estado = 'activa' AND HEX(token_acceso_resumen) = '{Hex(sesion.Tokens.TokenAcceso)}' AND HEX(token_renovacion_resumen) = '{Hex(sesion.Tokens.TokenRenovacion)}'"));

        var volcado = await e.VolcarAsync("core_sesion") + await e.VolcarAsync("core_usuario");
        Assert.DoesNotContain(sesion.Tokens.TokenAcceso, volcado, StringComparison.Ordinal);
        Assert.DoesNotContain(sesion.Tokens.TokenRenovacion, volcado, StringComparison.Ordinal);
        Assert.Equal(EscenarioDeSesion.DispositivoId.ToString(), await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(dispositivo_id) FROM core_sesion"));
    }

    [Fact]
    public async Task AC_IT005_3_PS_08_ninguna_contrasena_en_claro_en_la_base_ni_en_el_registro()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        await e.IniciarAsync("ana");
        await e.IniciarAsync("ana", "contrasena-incorrecta-999");

        var base_ = await e.VolcarAsync("core_usuario") + await e.VolcarAsync("core_sesion");
        var guardado = await e.ConsultarEscalarAsync<string>("SELECT resumen_contrasena FROM core_usuario WHERE nombre_acceso = 'ana'");

        Assert.DoesNotContain(EscenarioDeSesion.Contrasena, base_, StringComparison.Ordinal);
        Assert.DoesNotContain("contrasena-incorrecta-999", base_, StringComparison.Ordinal);
        Assert.StartsWith("PBKDF2-SHA256$1000$", guardado, StringComparison.Ordinal);
        Assert.True(DerivacionDeContrasena.Verificar(EscenarioDeSesion.Contrasena, guardado));
        Assert.All(e.Registro.Lineas, l =>
        {
            Assert.DoesNotContain(EscenarioDeSesion.Contrasena, l.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("contrasena-incorrecta-999", l.Mensaje, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task AC_IT005_3_dos_usuarios_con_la_misma_contrasena_guardan_resumenes_distintos()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        await e.CrearUsuarioAsync("beto");

        Assert.Equal(2, await e.ConsultarEscalarAsync<long>("SELECT COUNT(DISTINCT resumen_contrasena) FROM core_usuario"));
    }

    // ---- criterio 5: dispositivo y asignación (P1, P5, PS-03) ----

    [Fact]
    public async Task AC_IT005_5_PS_03_sin_token_de_dispositivo_o_con_uno_desconocido_se_rechaza_como_dispositivo()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");

        var sin = await e.IniciarAsync("ana", dispositivo: null);
        var vacio = await e.IniciarAsync("ana", dispositivo: "  ");
        var desconocido = await e.IniciarAsync("ana", dispositivo: "dispositivo-que-nadie-conoce-0000000000");

        Assert.All([sin, vacio, desconocido], r => Assert.Equal(RechazoDeInicio.Dispositivo, r.Valor.Rechazo));
        Assert.Equal(0, await e.ContarAsync("core_sesion", "estado = 'activa'"));
        Assert.Equal(2, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo = 'dispositivo_ausente' AND usuario_id IS NULL AND sucursal_id IS NULL"));
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo = 'dispositivo_desconocido'"));
    }

    [Theory]
    [InlineData(EstadoDeDispositivo.Pendiente)]
    [InlineData(EstadoDeDispositivo.Bloqueado)]
    public async Task AC_IT005_5_PS_03_un_dispositivo_pendiente_o_bloqueado_se_rechaza_como_dispositivo(EstadoDeDispositivo estado)
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        e.Verificador.Conocer("terminal-ficticia-otra", new DispositivoVerificado(Guid.NewGuid(), EscenarioDeSesion.SucursalId, estado));

        var resultado = await e.IniciarAsync("ana", dispositivo: "terminal-ficticia-otra");

        Assert.Equal(RechazoDeInicio.Dispositivo, resultado.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo = 'dispositivo_no_activo'"));
    }

    [Fact]
    public async Task AC_IT005_5_un_dispositivo_de_una_sucursal_que_no_existe_se_rechaza_como_dispositivo()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        e.Verificador.Conocer("terminal-ficticia-huerfana", new DispositivoVerificado(Guid.NewGuid(), Guid.NewGuid(), EstadoDeDispositivo.Activo));

        var resultado = await e.IniciarAsync("ana", dispositivo: "terminal-ficticia-huerfana");

        Assert.Equal(RechazoDeInicio.Dispositivo, resultado.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'dispositivo_sin_sucursal' AND sucursal_id IS NULL"));
    }

    [Fact]
    public async Task AC_IT005_5_un_usuario_sin_asignacion_que_cubra_la_sucursal_se_rechaza_como_credencial_mala()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("sin-rol", alcance: null);
        await e.CrearUsuarioAsync("otra-sucursal", alcance: TipoDeAlcance.Sucursal, alcanceId: EscenarioDeSesion.OtraSucursalId);
        await e.CrearUsuarioAsync("otra-empresa", alcance: TipoDeAlcance.Empresa, alcanceId: EscenarioDeSesion.OtraEmpresaId, empresaDelRol: EscenarioDeSesion.OtraEmpresaId);

        foreach (var nombre in new[] { "sin-rol", "otra-sucursal", "otra-empresa" })
        {
            var resultado = await e.IniciarAsync(nombre);
            Assert.Equal(RechazoDeInicio.Credenciales, resultado.Valor.Rechazo);
        }

        var mala = await e.IniciarAsync("sin-rol", "contrasena-incorrecta-999");
        Assert.Equal(RechazoDeInicio.Credenciales, mala.Valor.Rechazo);
        Assert.Equal(3, await e.ContarAsync("core_sesion", "motivo = 'sin_asignacion'"));
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'credenciales'"));
        Assert.Equal(0, await e.ContarAsync("core_sesion", "estado = 'activa'"));
    }

    [Theory]
    [InlineData(TipoDeAlcance.Sucursal)]
    [InlineData(TipoDeAlcance.Empresa)]
    [InlineData(TipoDeAlcance.Organizacion)]
    public async Task SPEC_CORE_001_6_una_asignacion_a_la_sucursal_a_su_empresa_o_a_su_organizacion_cubre_la_sucursal(TipoDeAlcance alcance)
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana", alcance: alcance);

        var sesion = await e.IniciarCorrectamenteAsync("ana");

        Assert.Equal(EscenarioDeSesion.SucursalId, sesion.SucursalId);
    }

    [Fact]
    public async Task P5_el_usuario_inexistente_el_nombre_vacio_y_la_contrasena_demasiado_larga_se_rechazan_igual_y_el_intento_queda_en_el_historial()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");

        var inexistente = await e.IniciarAsync("nadie");
        var vacio = await e.IniciarAsync("   ");
        var larga = await e.IniciarAsync("ana", new string('x', 5000));
        var nombreLargo = await e.IniciarAsync(new string('a', 5000));

        Assert.All([inexistente, vacio, larga, nombreLargo], r => Assert.Equal(RechazoDeInicio.Credenciales, r.Valor.Rechazo));
        Assert.Equal(4, await e.ContarAsync("core_sesion", "estado = 'rechazada' AND motivo = 'credenciales'"));
        Assert.Equal(3, await e.ContarAsync("core_sesion", "usuario_id IS NULL"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos FROM core_usuario WHERE nombre_acceso = 'ana'"));
    }

    // ---- criterio 6: bloqueo por intentos (PS-05, CP-CORE-52) ----

    [Fact]
    public async Task AC_IT005_6_CP_CORE_52_PS_05_cinco_fallos_seguidos_bloquean_y_un_sexto_intento_correcto_tambien_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana", "contrasena-incorrecta-999")).Valor.Rechazo);
        }

        var sexto = await e.IniciarAsync("ana");

        Assert.Equal(RechazoDeInicio.Credenciales, sexto.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'bloqueo_temporal'"));
        Assert.Equal(0, await e.ContarAsync("core_sesion", "estado = 'activa'"));
        Assert.Equal(1, await e.ContarAsync("core_usuario", "bloqueado_hasta IS NOT NULL AND estado = 'activo'"));
        Assert.Equal(e.Reloj.Ahora.AddMinutes(EscenarioDeSesion.BloqueoMinutos), await LeerBloqueadoHastaAsync(e));
    }

    private static async Task<DateTimeOffset> LeerBloqueadoHastaAsync(EscenarioDeSesion e) =>
        new(DateTime.SpecifyKind(
            DateTime.Parse(await e.ConsultarEscalarAsync<string>("SELECT DATE_FORMAT(bloqueado_hasta, '%Y-%m-%d %H:%i:%s.%f') FROM core_usuario"), System.Globalization.CultureInfo.InvariantCulture),
            DateTimeKind.Utc));

    [Fact]
    public async Task AC_IT005_6_pasado_el_tiempo_de_bloqueo_se_puede_entrar_y_el_contador_empieza_de_cero()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        for (var i = 0; i < 5; i++)
        {
            await e.IniciarAsync("ana", "contrasena-incorrecta-999");
        }

        e.Reloj.Avanzar(TimeSpan.FromMinutes(EscenarioDeSesion.BloqueoMinutos).Subtract(TimeSpan.FromSeconds(1)));
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        Assert.NotNull(sesion);
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos FROM core_usuario"));
        Assert.Equal(0, await e.ContarAsync("core_usuario", "bloqueado_hasta IS NOT NULL"));
    }

    [Fact]
    public async Task AC_IT005_6_los_fallos_cuentan_solo_si_son_seguidos_y_un_acceso_correcto_reinicia_el_contador()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");

        for (var i = 0; i < 4; i++)
        {
            await e.IniciarAsync("ana", "contrasena-incorrecta-999");
        }

        await e.IniciarCorrectamenteAsync("ana");
        for (var i = 0; i < 4; i++)
        {
            await e.IniciarAsync("ana", "contrasena-incorrecta-999");
        }

        Assert.Equal(4, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos FROM core_usuario"));
        Assert.NotNull(await e.IniciarCorrectamenteAsync("ana"));
    }

    [Fact]
    public async Task AC_IT005_6_mientras_dura_el_bloqueo_los_intentos_no_se_cuentan_ni_lo_alargan()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        for (var i = 0; i < 5; i++)
        {
            await e.IniciarAsync("ana", "contrasena-incorrecta-999");
        }

        var hasta = await LeerBloqueadoHastaAsync(e);
        for (var i = 0; i < 4; i++)
        {
            await e.IniciarAsync("ana", "contrasena-incorrecta-999");
        }

        Assert.Equal(hasta, await LeerBloqueadoHastaAsync(e));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos FROM core_usuario"));
    }

    [Fact]
    public async Task AC_IT005_6_intentos_simultaneos_sobre_la_misma_cuenta_se_cuentan_todos_y_la_bloquean()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");

        var resultados = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => e.IniciarAsync("ana", "contrasena-incorrecta-999")));

        Assert.All(resultados, r => Assert.Equal(RechazoDeInicio.Credenciales, r.Valor.Rechazo));
        Assert.Equal(1, await e.ContarAsync("core_usuario", "bloqueado_hasta IS NOT NULL"));
        Assert.Equal(6, await e.ConsultarEscalarAsync<long>("SELECT version FROM core_usuario"));
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
    }

    // ---- criterio 7: usuario bloqueado (CP-CORE-51, PS-06) ----

    [Fact]
    public async Task AC_IT005_7_CP_CORE_51_un_usuario_bloqueado_no_puede_iniciar_sesion_y_el_intento_queda_registrado()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        await e.EnOperacionAsync(s => s.GetRequiredService<BloquearUsuario>().EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None));

        var resultado = await e.IniciarAsync("ana");

        Assert.Equal(RechazoDeInicio.Credenciales, resultado.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'usuario_bloqueado'"));
        Assert.Equal(0, await e.ContarAsync("core_sesion", "estado = 'activa'"));

        // Un administrador lo desbloquea y puede entrar.
        await e.EnOperacionAsync(s => s.GetRequiredService<DesbloquearUsuario>().EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.NotNull(await e.IniciarCorrectamenteAsync("ana"));
    }

    [Fact]
    public async Task AC_IT005_7_un_bloqueado_por_un_administrador_no_se_desbloquea_solo_con_el_tiempo()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        await e.EnOperacionAsync(s => s.GetRequiredService<BloquearUsuario>().EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None));

        e.Reloj.Avanzar(TimeSpan.FromDays(30));

        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT005_7_PS_06_un_usuario_bloqueado_con_sesion_activa_se_rechaza_en_la_siguiente_validacion()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        Assert.True((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);

        await e.EnOperacionAsync(s => s.GetRequiredService<BloquearUsuario>().EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None));

        var validada = await e.ValidarAsync(sesion.Tokens.TokenAcceso);
        Assert.False(validada.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoSesionNoValida, validada.Error!.Codigo);

        // También la renovación: un bloqueado no obtiene tokens nuevos y la sesión se cierra.
        var renovacion = await e.RenovarAsync(sesion.Tokens.TokenRenovacion);
        Assert.Equal(RechazoDeRenovacion.Sesion, renovacion.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'usuario_no_activo'"));
    }

    [Fact]
    public async Task AC_IT005_7_un_usuario_desactivado_no_inicia_sesion_y_su_sesion_activa_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        await e.EnOperacionAsync(s => s.GetRequiredService<DesactivarUsuario>().EjecutarAsync(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None));

        Assert.False((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'usuario_desactivado'"));
    }

    [Fact]
    public async Task El_bloqueo_temporal_por_intentos_no_corta_una_sesion_ya_abierta()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        for (var i = 0; i < 5; i++)
        {
            await e.IniciarAsync("ana", "contrasena-incorrecta-999");
        }

        Assert.True((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
    }

    // ---- criterio 8: tokens alterados, vencidos, rotación (PS-01, PS-02, PS-07) ----

    [Fact]
    public async Task AC_IT005_8_PS_01_PS_02_sin_token_con_token_alterado_o_vencido_la_validacion_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        var acceso = sesion.Tokens.TokenAcceso;

        Assert.True((await e.ValidarAsync(acceso)).EsCorrecto);
        Assert.False((await e.ValidarAsync(null)).EsCorrecto);
        Assert.False((await e.ValidarAsync(string.Empty)).EsCorrecto);
        Assert.False((await e.ValidarAsync(Alterar(acceso))).EsCorrecto);
        Assert.False((await e.ValidarAsync(acceso + "x")).EsCorrecto);
        Assert.False((await e.ValidarAsync(sesion.Tokens.TokenRenovacion)).EsCorrecto); // el de renovación no sirve como de acceso

        e.Reloj.Avanzar(TimeSpan.FromMinutes(15));
        var vencido = await e.ValidarAsync(acceso);
        Assert.False(vencido.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoSesionNoValida, vencido.Error!.Codigo);
    }

    [Fact]
    public async Task AC_IT005_8_una_sesion_valida_llena_el_contexto_de_la_operacion_con_la_sucursal_y_la_empresa_de_la_sesion()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        await using var alcance = e.Servicios.CreateAsyncScope();
        var contexto = alcance.ServiceProvider.GetRequiredService<IContextoOperacion>();
        Assert.Null(contexto.Sesion);
        Assert.Throws<InvalidOperationException>(() => contexto.SesionRequerida);

        var validada = await alcance.ServiceProvider.GetRequiredService<ValidarSesion>().EjecutarAsync(sesion.Tokens.TokenAcceso, CancellationToken.None);

        Assert.True(validada.EsCorrecto);
        var actual = contexto.SesionRequerida;
        Assert.Equal(new SesionActual(sesion.SesionId, usuario.Id, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, EscenarioDeSesion.DispositivoId, true), actual);
    }

    [Fact]
    public async Task AC_IT005_8_PS_07_renovar_entrega_tokens_nuevos_y_los_anteriores_dejan_de_servir()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(20)); // el de acceso ya venció

        var renovada = (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor;

        Assert.Equal(RechazoDeRenovacion.Ninguno, renovada.Rechazo);
        var tokens = renovada.Tokens!;
        Assert.NotEqual(sesion.Tokens.TokenAcceso, tokens.TokenAcceso);
        Assert.NotEqual(sesion.Tokens.TokenRenovacion, tokens.TokenRenovacion);
        Assert.Equal(e.Reloj.Ahora.AddMinutes(15), tokens.AccesoVenceEn);
        Assert.True((await e.ValidarAsync(tokens.TokenAcceso)).EsCorrecto);
        Assert.False((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);

        // En la base solo hay resúmenes de los nuevos.
        var volcado = await e.VolcarAsync("core_sesion");
        Assert.DoesNotContain(tokens.TokenAcceso, volcado, StringComparison.Ordinal);
        Assert.DoesNotContain(tokens.TokenRenovacion, volcado, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("core_sesion", $"HEX(token_renovacion_resumen) = '{Hex(tokens.TokenRenovacion)}' AND HEX(token_renovacion_anterior_resumen) = '{Hex(sesion.Tokens.TokenRenovacion)}'"));
    }

    [Fact]
    public async Task AC_IT005_8_PS_07_reutilizar_un_token_de_renovacion_ya_rotado_cierra_la_sesion_entera()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        var renovada = (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Tokens!;

        var reutilizada = await e.RenovarAsync(sesion.Tokens.TokenRenovacion);

        Assert.Equal(RechazoDeRenovacion.Sesion, reutilizada.Valor.Rechazo);
        Assert.False((await e.ValidarAsync(renovada.TokenAcceso)).EsCorrecto);
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(renovada.TokenRenovacion)).Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'renovacion_reutilizada' AND token_acceso_resumen IS NULL AND token_renovacion_resumen IS NULL AND cerrada_en IS NOT NULL"));
    }

    [Fact]
    public async Task AC_IT005_8_PS_07_renovar_desde_otro_dispositivo_se_rechaza_y_cierra_la_sesion()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        e.Verificador.Conocer("terminal-ficticia-ajena", new DispositivoVerificado(Guid.NewGuid(), EscenarioDeSesion.SucursalId, EstadoDeDispositivo.Activo));

        var otra = await e.RenovarAsync(sesion.Tokens.TokenRenovacion, "terminal-ficticia-ajena");

        Assert.Equal(RechazoDeRenovacion.Sesion, otra.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'otro_dispositivo'"));
        Assert.False((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT005_8_renovar_sin_dispositivo_o_con_uno_desconocido_se_rechaza_como_dispositivo_y_no_toca_la_sesion()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        Assert.Equal(RechazoDeRenovacion.Dispositivo, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion, null)).Valor.Rechazo);
        Assert.Equal(RechazoDeRenovacion.Dispositivo, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion, "dispositivo-que-nadie-conoce-0000000000")).Valor.Rechazo);

        Assert.True((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
        Assert.Equal(RechazoDeRenovacion.Ninguno, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Rechazo);
    }

    [Fact]
    public async Task AC_IT005_8_un_token_de_renovacion_alterado_o_vencido_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(null)).Valor.Rechazo);
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(Alterar(sesion.Tokens.TokenRenovacion))).Valor.Rechazo);
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(sesion.Tokens.TokenAcceso)).Valor.Rechazo); // el de acceso no sirve para renovar

        e.Reloj.Avanzar(TimeSpan.FromHours(12));
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'renovacion_vencida'"));
    }

    [Fact]
    public async Task AC_IT005_8_dos_renovaciones_simultaneas_con_el_mismo_token_dejan_solo_una_ganadora()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        var resultados = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => e.RenovarAsync(sesion.Tokens.TokenRenovacion)));

        Assert.Equal(1, resultados.Count(r => r.Valor.Rechazo == RechazoDeRenovacion.Ninguno));
        Assert.Equal(3, resultados.Count(r => r.Valor.Rechazo == RechazoDeRenovacion.Sesion));
    }

    // ---- cierre y historial (FR-CORE-006) ----

    [Fact]
    public async Task FR_CORE_006_cerrar_la_sesion_invalida_ambos_tokens_y_queda_en_el_historial()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        var actual = (await e.ValidarAsync(sesion.Tokens.TokenAcceso)).Valor;

        var cierre = await e.EnOperacionAsync(s => s.GetRequiredService<CerrarSesion>().EjecutarAsync(actual, CancellationToken.None));
        var otraVez = await e.EnOperacionAsync(s => s.GetRequiredService<CerrarSesion>().EjecutarAsync(actual, CancellationToken.None));

        Assert.True(cierre.EsCorrecto);
        Assert.True(otraVez.EsCorrecto);
        Assert.False((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'cierre_del_usuario'"));

        var historial = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultarHistorialDeAccesos>()
            .EjecutarAsync(EscenarioDeSesion.OrganizacionId, usuario.Id, 50, CancellationToken.None));
        Assert.Equal(EstadoDeSesion.Cerrada, Assert.Single(historial.Valor).Estado);
    }

    [Fact]
    public async Task FR_CORE_006_el_historial_de_accesos_trae_los_aceptados_y_los_rechazados_del_mas_reciente_al_mas_antiguo()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        await e.IniciarAsync("ana", "contrasena-incorrecta-999");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        await e.IniciarCorrectamenteAsync("ana");

        var historial = (await e.EnOperacionAsync(s => s.GetRequiredService<ConsultarHistorialDeAccesos>()
            .EjecutarAsync(EscenarioDeSesion.OrganizacionId, usuario.Id, 50, CancellationToken.None))).Valor;

        Assert.Equal([EstadoDeSesion.Activa, EstadoDeSesion.Rechazada], historial.Select(a => a.Estado));
        Assert.Equal("credenciales", historial[1].Motivo);
        var otraOrganizacion = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultarHistorialDeAccesos>()
            .EjecutarAsync(Guid.NewGuid(), usuario.Id, 50, CancellationToken.None));
        Assert.Equal(ErroresCore.CodigoNoExiste, otraOrganizacion.Error!.Codigo);
    }

    [Fact]
    public async Task FR_CORE_005_cambiar_la_contrasena_levanta_la_obligacion_y_la_anterior_deja_de_servir()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        const string Nueva = "contrasena-nueva-ficticia-456";

        var cambio = await e.EnOperacionAsync(s => s.GetRequiredService<CambiarContrasena>()
            .EjecutarAsync(EscenarioDeSesion.OrganizacionId, usuario.Id, null, EscenarioDeSesion.Contrasena, Nueva, new OrigenDelCambio(usuario.Id, null), CancellationToken.None));

        Assert.Equal(ResultadoDeCambioDeContrasena.Cambiada, cambio.Valor);
        Assert.Equal(RechazoDeInicio.Credenciales, (await e.IniciarAsync("ana")).Valor.Rechazo);
        var sesion = await e.IniciarCorrectamenteAsync("ana", Nueva);
        Assert.False(sesion.DebeCambiarContrasena);
        Assert.DoesNotContain(Nueva, await e.VolcarAsync("core_usuario"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FR_CORE_005_una_contrasena_actual_equivocada_cuenta_como_fallo_y_una_nueva_corta_se_rechaza()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        var origen = new OrigenDelCambio(usuario.Id, null);

        var equivocada = await e.EnOperacionAsync(s => s.GetRequiredService<CambiarContrasena>()
            .EjecutarAsync(EscenarioDeSesion.OrganizacionId, usuario.Id, null, "contrasena-incorrecta-999", "contrasena-nueva-ficticia-456", origen, CancellationToken.None));
        var corta = await e.EnOperacionAsync(s => s.GetRequiredService<CambiarContrasena>()
            .EjecutarAsync(EscenarioDeSesion.OrganizacionId, usuario.Id, null, EscenarioDeSesion.Contrasena, "corta", origen, CancellationToken.None));

        Assert.Equal(ResultadoDeCambioDeContrasena.ContrasenaActualIncorrecta, equivocada.Valor);
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos FROM core_usuario"));
        Assert.Equal(ErroresCore.CodigoDatosInvalidos, corta.Error!.Codigo);
        Assert.Contains(corta.Error.Detalle, d => d.Campo == "contrasenaNueva");
        Assert.NotNull(await e.IniciarCorrectamenteAsync("ana"));
    }

    // ---- D1: sucursal suspendida (DEC-076 A) ----

    [Fact]
    public async Task SPEC_CORE_001_6_una_sucursal_suspendida_no_acepta_sesiones_nuevas_ni_valida_las_abiertas_y_al_reactivarla_vuelve_a_funcionar()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var abierta = await e.IniciarCorrectamenteAsync("ana");
        var admin = OrigenDelCambio.Anonimo;

        var suspendida = await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>()
            .EjecutarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Guid.Empty, admin, CancellationToken.None));
        Assert.True(suspendida.EsCorrecto);

        var nueva = await e.IniciarAsync("ana");
        var mala = await e.IniciarAsync("ana", "contrasena-incorrecta-999");
        var validada = await e.ValidarAsync(abierta.Tokens.TokenAcceso);

        Assert.Equal(RechazoDeInicio.Credenciales, nueva.Valor.Rechazo);
        Assert.Equal(RechazoDeInicio.Credenciales, mala.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "motivo = 'sucursal_no_activa'"));
        Assert.False(validada.EsCorrecto);
        Assert.Equal(ErroresCore.CodigoSesionNoValida, validada.Error!.Codigo);

        await e.EnOperacionAsync(s => s.GetRequiredService<ReactivarSucursal>()
            .EjecutarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, admin, CancellationToken.None));
        Assert.True((await e.ValidarAsync(abierta.Tokens.TokenAcceso)).EsCorrecto);
        Assert.NotNull(await e.IniciarCorrectamenteAsync("ana"));
    }

    // ---- D2: cambiar la contraseña cierra las demás sesiones ----

    [Fact]
    public async Task FR_CORE_005_cambiar_la_contrasena_cierra_las_demas_sesiones_activas_y_deja_la_actual()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        var otraPersona = await e.CrearUsuarioAsync("beto");
        var actual = await e.IniciarCorrectamenteAsync("ana");
        var vieja1 = await e.IniciarCorrectamenteAsync("ana");
        var vieja2 = await e.IniciarCorrectamenteAsync("ana");
        var ajena = await e.IniciarCorrectamenteAsync("beto");

        var cambio = await e.EnOperacionAsync(s => s.GetRequiredService<CambiarContrasena>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, usuario.Id, actual.SesionId, EscenarioDeSesion.Contrasena, "contrasena-nueva-ficticia-456", new OrigenDelCambio(usuario.Id, null), CancellationToken.None));

        Assert.Equal(ResultadoDeCambioDeContrasena.Cambiada, cambio.Valor);
        Assert.True((await e.ValidarAsync(actual.Tokens.TokenAcceso)).EsCorrecto);
        Assert.False((await e.ValidarAsync(vieja1.Tokens.TokenAcceso)).EsCorrecto);
        Assert.False((await e.ValidarAsync(vieja2.Tokens.TokenAcceso)).EsCorrecto);
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(vieja1.Tokens.TokenRenovacion)).Valor.Rechazo);
        Assert.True((await e.ValidarAsync(ajena.Tokens.TokenAcceso)).EsCorrecto);
        Assert.Equal(2, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'contrasena_cambiada'"));
        Assert.Equal(2, await e.ContarAsync("core_sesion", "estado = 'activa'"));
        Assert.NotNull(otraPersona);
    }

    [Fact]
    public async Task FR_CORE_005_una_contrasena_actual_equivocada_no_cierra_ninguna_sesion()
    {
        using var e = await NuevoEscenarioAsync();
        var usuario = await e.CrearUsuarioAsync("ana");
        var actual = await e.IniciarCorrectamenteAsync("ana");
        var otra = await e.IniciarCorrectamenteAsync("ana");

        await e.EnOperacionAsync(s => s.GetRequiredService<CambiarContrasena>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, usuario.Id, actual.SesionId, "contrasena-incorrecta-999", "contrasena-nueva-ficticia-456", new OrigenDelCambio(usuario.Id, null), CancellationToken.None));

        Assert.True((await e.ValidarAsync(otra.Tokens.TokenAcceso)).EsCorrecto);
    }

    // ---- B2: conflictos de concurrencia en todas las ramas de renovar ----

    [Fact]
    public async Task AC_IT005_8_renovaciones_simultaneas_con_un_token_ya_rotado_nunca_terminan_en_error_del_servidor()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        var rotado = (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Tokens!;

        // El token viejo (reutilización) y el vigente a la vez, varias veces: cada petición termina en un resultado, no en una excepción.
        var tareas = Enumerable.Range(0, 6).Select(i => e.RenovarAsync(i % 2 == 0 ? sesion.Tokens.TokenRenovacion : rotado.TokenRenovacion)).ToList();
        var resultados = await Task.WhenAll(tareas);

        Assert.All(resultados, r => Assert.True(r.EsCorrecto));
        Assert.All(resultados.Where(r => r.Valor.Rechazo != RechazoDeRenovacion.Ninguno), r => Assert.Equal(RechazoDeRenovacion.Sesion, r.Valor.Rechazo));
    }

    [Fact]
    public async Task AC_IT005_8_renovar_y_cerrar_a_la_vez_nunca_terminan_en_error_del_servidor()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        var actual = (await e.ValidarAsync(sesion.Tokens.TokenAcceso)).Valor;

        var renovar = e.RenovarAsync(sesion.Tokens.TokenRenovacion);
        var cerrar = e.EnOperacionAsync(s => s.GetRequiredService<CerrarSesion>().EjecutarAsync(actual, CancellationToken.None));
        await Task.WhenAll(renovar, cerrar);

        Assert.True((await renovar).EsCorrecto);
        Assert.True((await cerrar).EsCorrecto || (await cerrar).Error!.Codigo == ErroresCore.CodigoVersionObsoleta);
    }

    // ---- m-b: el choque de versiones, provocado de forma controlada (no depende de la carrera) ----

    [Fact]
    public async Task AC_IT005_8_cerrar_con_un_choque_de_version_devuelve_version_obsoleta_y_no_deja_la_sesion_cerrada()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");
        var actual = (await e.ValidarAsync(sesion.Tokens.TokenAcceso)).Valor;

        e.Choque.Activo = true;
        var cierre = await e.EnOperacionAsync(s => s.GetRequiredService<CerrarSesion>().EjecutarAsync(actual, CancellationToken.None));
        e.Choque.Activo = false;

        Assert.Equal(ErroresCore.CodigoVersionObsoleta, cierre.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'activa'"));
        Assert.True((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
    }

    [Fact]
    public async Task AC_IT005_8_PS_01_cerrar_por_http_con_un_choque_de_version_responde_401_uniforme_y_no_409_ni_500()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var inicio = await EscenarioDeSesion.LeerJsonAsync(await e.PostAsync("/api/v1/core/sesiones", new { nombreAcceso = "ana", contrasena = EscenarioDeSesion.Contrasena }));
        var acceso = inicio.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;

        e.Choque.Activo = true;
        var respuesta = await e.CerrarPorHttpAsync(acceso);
        e.Choque.Activo = false;

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, respuesta.StatusCode);
        var cuerpo = await EscenarioDeSesion.LeerJsonAsync(respuesta);
        Assert.Equal("autenticacion", cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(ErroresCore.CodigoSesionNoValida, cuerpo.GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task AC_IT005_8_renovar_con_un_choque_de_version_se_rechaza_como_sesion_y_no_como_error_del_servidor()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        e.Choque.Activo = true;
        var rotacion = await e.RenovarAsync(sesion.Tokens.TokenRenovacion);
        e.Choque.Activo = false;

        Assert.Equal(RechazoDeRenovacion.Sesion, rotacion.Valor.Rechazo);
        Assert.Equal(RechazoDeRenovacion.Ninguno, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Rechazo);
    }

    // ---- m-a: renovar con la sucursal suspendida ----

    [Fact]
    public async Task SPEC_CORE_001_6_renovar_con_la_sucursal_suspendida_se_rechaza_y_cierra_la_sesion_y_tras_reactivar_hay_que_iniciar_de_nuevo()
    {
        using var e = await NuevoEscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var sesion = await e.IniciarCorrectamenteAsync("ana");

        await e.EnOperacionAsync(s => s.GetRequiredService<SuspenderSucursal>()
            .EjecutarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Guid.Empty, OrigenDelCambio.Anonimo, CancellationToken.None));
        var rechazada = await e.RenovarAsync(sesion.Tokens.TokenRenovacion);

        Assert.Equal(RechazoDeRenovacion.Sesion, rechazada.Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_sesion", "estado = 'cerrada' AND motivo = 'sucursal_no_activa' AND token_acceso_resumen IS NULL"));

        await e.EnOperacionAsync(s => s.GetRequiredService<ReactivarSucursal>()
            .EjecutarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.Equal(RechazoDeRenovacion.Sesion, (await e.RenovarAsync(sesion.Tokens.TokenRenovacion)).Valor.Rechazo);
        Assert.False((await e.ValidarAsync(sesion.Tokens.TokenAcceso)).EsCorrecto);
        Assert.NotNull(await e.IniciarCorrectamenteAsync("ana"));
    }
}

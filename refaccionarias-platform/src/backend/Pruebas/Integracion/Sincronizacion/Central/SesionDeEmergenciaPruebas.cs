using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Emergencia;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-609 (SPEC-SYN-005 §4, §7 y §9; ADR-015 punto 6; ADR-016; DV2-06 = B): las PCs llegan al central con su clave pública, la credencial de emergencia y la
/// sesión de emergencia atada a la PC. Central y sucursal en dos bases. Literales propios (L4); usuarios, contraseñas y nombres ficticios.
/// </summary>
public sealed class SesionDeEmergenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Credencial = "Faro-Lunar-Vela-2417";
    private const string Cajero = "cajero.emergencia";
    private const string SinPermiso = "cajero.sin.operar";
    private const string Gerente = "gerente.emergencia";

    private static readonly Guid CajeroId = Guid.Parse("00000000-0000-7000-8000-000000609001");
    private static readonly Guid SinPermisoId = Guid.Parse("00000000-0000-7000-8000-000000609002");
    private static readonly Guid GerenteId = Guid.Parse("00000000-0000-7000-8000-000000609003");
    private static readonly Guid RolOperarId = Guid.Parse("00000000-0000-7000-8000-000000609011");
    private static readonly Guid RolActivarId = Guid.Parse("00000000-0000-7000-8000-000000609012");

    private static readonly SesionDePortal PortalDelGerente =
        new(Guid.Parse("00000000-0000-7000-8000-000000609021"), GerenteId, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, [], false);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc, PcDePrueba otra, string token) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc { get; } = pc;

        public PcDePrueba Otra { get; } = otra;

        public string Token { get; } = token;

        public async ValueTask DisposeAsync()
        {
            Pc.Dispose();
            Otra.Dispose();
            await E.DisposeAsync();
        }
    }

    private static async Task<T> EnCentralAsync<T>(SucursalEnlazada e, Func<IServiceProvider, Task<T>> trabajo)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        return await trabajo(alcance.ServiceProvider);
    }

    /// <summary>Dos PCs activas en la sucursal, enviadas y aplicadas en el central; usuarios y roles ficticios en el central; sin emergencia abierta aún.</summary>
    private async Task<Montaje> MontarAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-emergencia-1");
        var otra = await e.Sucursal.NuevaPcActivaAsync(token, "caja-emergencia-2");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        foreach (var (id, nombre) in new[] { (CajeroId, Cajero), (SinPermisoId, SinPermiso), (GerenteId, Gerente) })
        {
            _ = await e.Central.EjecutarSqlAsync(
                "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, intentos_fallidos, debe_cambiar_contrasena, creado_en, version) "
                + $"VALUES ({Bin(id)}, {Bin(EscenarioDeSesion.OrganizacionId)}, '{nombre}', 'Persona Ficticia', 'sin-contrasena', 'activo', 0, 0, UTC_TIMESTAMP(3), 1)");
        }

        foreach (var (rol, permiso, usuarios) in new[] { (RolOperarId, "syn.emergencia.operar", new[] { CajeroId }), (RolActivarId, "syn.emergencia.activar", new[] { GerenteId, SinPermisoId }) })
        {
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES ({Bin(rol)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'Rol ficticio {permiso}', 0, UTC_TIMESTAMP(3))");
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT IGNORE INTO core_permiso (id, codigo, modulo, descripcion, creado_en) VALUES (UUID_TO_BIN(UUID()), '{permiso}', 'syn', 'Permiso de prueba', UTC_TIMESTAMP(3))");
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = '{permiso}'");
            foreach (var u in usuarios)
            {
                _ = await e.Central.EjecutarSqlAsync(
                    "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) "
                    + $"VALUES (UUID_TO_BIN(UUID()), {Bin(u)}, {Bin(rol)}, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, UTC_TIMESTAMP(3))");
            }
        }

        return new Montaje(e, pc, otra, token);
    }

    private static async Task AbrirEmergenciaAsync(SucursalEnlazada e, Guid sucursalId)
    {
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(sucursalId)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");
        var abierta = await EnCentralAsync(e, p => p.GetRequiredService<AbrirEmergencia>().EjecutarAsync(EscenarioCentral.Sesion, sucursalId, "Servidor caído (prueba ficticia)", CancellationToken.None));
        Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);
    }

    private static Task<Resultado<CredencialDeEmergenciaDto>> AltaAsync(SucursalEnlazada e, Guid usuarioId, string? contrasena = Credencial, SesionDePortal? sesion = null) =>
        EnCentralAsync(e, p => p.GetRequiredService<AdministrarCredencialDeEmergencia>().DarDeAltaAsync(
            sesion ?? PortalDelGerente, EscenarioDeSesion.SucursalId, usuarioId, contrasena, CancellationToken.None));

    private static async Task<string?> DesafioAsync(SucursalEnlazada e, Guid pcId, string origen)
    {
        var r = await EnCentralAsync(e, p => p.GetRequiredService<EmitirDesafioDeEmergencia>().EjecutarAsync(pcId, origen, CancellationToken.None));
        return r.Valor.Desafio?.Desafio;
    }

    private static Task<Resultado<SesionDeEmergenciaAbierta>> SesionAsync(SucursalEnlazada e, PruebaDePosesion prueba, string usuario, string? credencial, string origen) =>
        EnCentralAsync(e, p => p.GetRequiredService<AbrirSesionDeEmergencia>().EjecutarAsync(
            new ComandoDeSesionDeEmergencia(prueba, usuario, credencial, origen, "Navegador ficticio"), CancellationToken.None));

    /// <summary>Pide un desafío para la PC, lo firma (o no) y abre la sesión.</summary>
    private static async Task<SesionDeEmergenciaAbierta> EntrarAsync(
        Montaje m, PcDePrueba pc, string usuario = Cajero, string? credencial = Credencial, string origen = "10.0.0.1", Func<string, string>? firma = null)
    {
        var desafio = await DesafioAsync(m.E, pc.Id, origen);
        Assert.NotNull(desafio);
        var r = await SesionAsync(m.E, new PruebaDePosesion(pc.Id.ToString(), desafio, firma?.Invoke(desafio!) ?? pc.Firmar(desafio!)), usuario, credencial, origen);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor;
    }

    private static Task<SesionDeEmergencia?> LeerAsync(SucursalEnlazada e, string? token, Guid pcId) =>
        EnCentralAsync(e, p => p.GetRequiredService<LeerSesionDeEmergencia>().EjecutarAsync(token, pcId, CancellationToken.None));

    [Fact(Timeout = 300_000)]
    public async Task IT609_1_la_activacion_y_la_suspension_llegan_al_central_con_solo_la_clave_publica_y_repetir_no_cambia_nada()
    {
        await using var m = await MontarAsync();
        var e = m.E;
        // IT-692: registrar también publica; dos PCs = dos registros y dos activaciones.
        Assert.Equal(4, await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'syn.pc.actualizada'"));
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)} AND estado = 'activa' AND clave_publica IS NOT NULL AND activada_en IS NOT NULL "
            + $"AND sucursal_id = {Bin(EscenarioDeSesion.SucursalId)} AND empresa_id = {Bin(EscenarioDeSesion.EmpresaId)} AND navegador IS NULL AND sistema IS NULL"));
        Assert.Equal(
            await e.EnSucursalAsync($"SELECT CRC32(clave_publica) FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)}"),
            await e.EnCentralAsync($"SELECT CRC32(clave_publica) FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)}"));

        // Suspender en la sucursal llega al central con la versión nueva.
        var suspendida = await e.Sucursal.EnviarAsync(HttpMethod.Post, $"/api/v1/syn/dispositivos/{m.Otra.Id}/suspender", m.Token, new { }, EscenarioDeSesion.LaDeDesarrollo);
        Assert.Equal(HttpStatusCode.OK, suspendida.Estado);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        var version = await e.EnSucursalAsync($"SELECT version FROM syn_dispositivo WHERE id = {Bin(m.Otra.Id)}");
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Otra.Id)} AND estado = 'suspendida' AND version = {version}"));

        // Un evento viejo (versión menor) no regresa el estado: idempotente por id y versión.
        var viejo = PcsEnElCentral.Serializar(new PcReplicada(
            m.Otra.Id, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "caja-emergencia-2", "caja", "activa", "x", DateTimeOffset.UtcNow, 1));
        var aplicado = await EnCentralAsync(e, p => p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await p.GetServices<IAplicadorDeEvento>().OfType<AplicadorDePcs>().Single().AplicarAsync(
                new SobreDeEvento(Guid.NewGuid(), PcsEnElCentral.TipoDeEvento, 1, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId,
                    null, null, Guid.NewGuid(), 1, 99, DateTimeOffset.UtcNow, viejo), ct)), CancellationToken.None));
        Assert.Equal(TipoDeAplicacion.Aplicado, aplicado.Valor.Tipo);
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Otra.Id)} AND estado = 'suspendida' AND version = {version}"));

        // BR-CORE-001: un evento cuyo cuerpo es de otra sucursal que su sobre va a revisión como ajeno, sin escribir.
        var ajeno = PcsEnElCentral.Serializar(new PcReplicada(
            Guid.NewGuid(), EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, "caja-ajena", "caja", "activa", "x", DateTimeOffset.UtcNow, 2));
        var rechazado = await EnCentralAsync(e, p => p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await p.GetServices<IAplicadorDeEvento>().OfType<AplicadorDePcs>().Single().AplicarAsync(
                new SobreDeEvento(Guid.NewGuid(), PcsEnElCentral.TipoDeEvento, 1, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId,
                    null, null, Guid.NewGuid(), 1, 100, DateTimeOffset.UtcNow, ajeno), ct)), CancellationToken.None));
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, rechazado.Valor.Tipo);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_dispositivo WHERE nombre = 'caja-ajena'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT609_2_D4_la_credencial_la_da_de_alta_quien_tiene_activar_en_la_sucursal_con_la_regla_del_portal_y_sin_guardar_la_contrasena()
    {
        await using var m = await MontarAsync();
        var e = m.E;

        // Sin syn.emergencia.activar en la sucursal: 403 (el cajero solo trae operar).
        var sinActivar = await AltaAsync(e, CajeroId, sesion: PortalDelGerente with { UsuarioId = CajeroId });
        Assert.Equal("core.permiso.denegado", sinActivar.Error?.Codigo);
        Assert.Equal("core.no_existe", (await AltaAsync(e, CajeroId, sesion: PortalDelGerente with { EmpresaId = EscenarioDeSesion.OtraEmpresaId })).Error?.Codigo);
        Assert.Equal("core.datos_invalidos", (await AltaAsync(e, CajeroId, contrasena: "corta")).Error?.Codigo);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_credencial_central"));

        var alta = await AltaAsync(e, CajeroId);
        Assert.True(alta.EsCorrecto, alta.Error?.Codigo);
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_credencial_central WHERE usuario_id = {Bin(CajeroId)} AND estado = 'activa' AND creado_por = {Bin(GerenteId)} AND resumen NOT LIKE '%{Credencial}%'"));
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_credencial_central' AND accion = 'alta' AND usuario_id = {Bin(GerenteId)} AND valores_nuevos NOT LIKE '%{Credencial}%'"));

        // Otra alta del mismo usuario reemplaza la credencial (una por usuario); la baja la deja en baja.
        Assert.True((await AltaAsync(e, CajeroId, "Otra-Clave-Ficticia-8831")).EsCorrecto);
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_credencial_central"));
        var baja = await EnCentralAsync(e, p => p.GetRequiredService<AdministrarCredencialDeEmergencia>().DarDeBajaAsync(PortalDelGerente, CajeroId, CancellationToken.None));
        Assert.Equal("baja", baja.Valor.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT609_3_la_sesion_exige_emergencia_pc_activa_de_la_sucursal_firma_credencial_y_permiso_y_el_desafio_es_de_un_solo_uso()
    {
        await using var m = await MontarAsync();
        var e = m.E;
        Assert.True((await AltaAsync(e, CajeroId)).EsCorrecto);
        Assert.True((await AltaAsync(e, SinPermisoId)).EsCorrecto);

        // Mutación 1: sin emergencia abierta no hay desafío ni sesión, aunque se firme uno emitido por la ruta normal.
        Assert.Null(await DesafioAsync(e, m.Pc.Id, "10.0.1.1"));
        var normal = await EnCentralAsync(e, p => p.GetRequiredService<EmitirDesafio>().EjecutarAsync(m.Pc.Id, "10.0.1.2", CancellationToken.None));
        var texto = normal.Valor.Desafio!.Desafio;
        Assert.False((await SesionAsync(e, new PruebaDePosesion(m.Pc.Id.ToString(), texto, m.Pc.Firmar(texto)), Cajero, Credencial, "10.0.1.2")).Valor.Aceptada);

        await AbrirEmergenciaAsync(e, EscenarioDeSesion.SucursalId);

        // Mutación 4: la firma sin la credencial, y la credencial sin firma válida, no entran.
        Assert.False((await EntrarAsync(m, m.Pc, credencial: "Clave-Equivocada-0001", origen: "10.0.2.1")).Aceptada);
        Assert.False((await EntrarAsync(m, m.Pc, credencial: null, origen: "10.0.2.2")).Aceptada);
        Assert.False((await EntrarAsync(m, m.Pc, origen: "10.0.2.3", firma: _ => m.Otra.Firmar("otro texto"))).Aceptada);

        // Mutación 5: credencial correcta y firma válida, pero sin syn.emergencia.operar en esa sucursal.
        Assert.False((await EntrarAsync(m, m.Pc, usuario: SinPermiso, origen: "10.0.3.1")).Aceptada);

        // Mutación 3: el desafío se usa una vez; uno vencido no sirve.
        var desafio = await DesafioAsync(e, m.Pc.Id, "10.0.4.1");
        var prueba = new PruebaDePosesion(m.Pc.Id.ToString(), desafio, m.Pc.Firmar(desafio!));
        var primera = await SesionAsync(e, prueba, Cajero, Credencial, "10.0.4.1");
        Assert.True(primera.Valor.Aceptada);
        Assert.False((await SesionAsync(e, prueba, Cajero, Credencial, "10.0.4.1")).Valor.Aceptada);
        var vencido = await DesafioAsync(e, m.Pc.Id, "10.0.4.2");
        e.Central.Reloj.Avanzar(TimeSpan.FromSeconds(61));
        Assert.False((await SesionAsync(e, new PruebaDePosesion(m.Pc.Id.ToString(), vencido, m.Pc.Firmar(vencido!)), Cajero, Credencial, "10.0.4.2")).Valor.Aceptada);

        // Mutación 2: PC suspendida (llega por el evento) no entra; una PC de otra sucursal tampoco, aunque esa sucursal esté en emergencia.
        var suspender = await e.Sucursal.EnviarAsync(HttpMethod.Post, $"/api/v1/syn/dispositivos/{m.Otra.Id}/suspender", m.Token, new { }, EscenarioDeSesion.LaDeDesarrollo);
        Assert.Equal(HttpStatusCode.OK, suspender.Estado);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        Assert.Null(await DesafioAsync(e, m.Otra.Id, "10.0.5.1"));
        var suspendida = await EnCentralAsync(e, p => p.GetRequiredService<EmitirDesafio>().EjecutarAsync(m.Otra.Id, "10.0.5.2", CancellationToken.None));
        Assert.Null(suspendida.Valor.Desafio);

        _ = await e.Central.EjecutarSqlAsync(
            $"UPDATE syn_dispositivo SET sucursal_id = {Bin(EscenarioDeSesion.OtraSucursalId)}, estado = 'activa', nombre = 'caja-otra-sucursal' WHERE id = {Bin(m.Otra.Id)}");
        _ = await e.Central.EjecutarSqlAsync(
            $"INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, modo, estado, creado_en, actualizado_en) SELECT UUID_TO_BIN(UUID()), organizacion_id, empresa_id, {Bin(EscenarioDeSesion.OtraSucursalId)}, modo, 'porEnlazar', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM syn_sucursal_enlace LIMIT 1");
        await AbrirEmergenciaAsync(e, EscenarioDeSesion.OtraSucursalId);
        Assert.False((await EntrarAsync(m, m.Otra, origen: "10.0.5.3")).Aceptada);

        // Un rechazo deja el intento y la bitácora con su motivo; la aceptada, su sesión y su bitácora.
        Assert.True(await e.EnCentralAsync("SELECT COUNT(*) FROM core_intento_de_acceso WHERE resultado = 'rechazado'") >= 6);
        // Dos sin permiso: el usuario sin syn.emergencia.operar y el cajero desde la PC de la otra sucursal (su permiso es solo de la suya).
        Assert.Equal(2, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_sesion_emergencia' AND accion = 'rechazar' AND valores_nuevos LIKE '%sin_permiso%'"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM core_sesion_emergencia WHERE usuario_id = {Bin(CajeroId)} AND dispositivo_id = {Bin(m.Pc.Id)}"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_sesion_emergencia' AND accion = 'abrir'"));

        // Mutación 1: con la emergencia ya cerrada no hay desafío de emergencia ni sesión.
        _ = await e.Central.EjecutarSqlAsync("UPDATE syn_emergencia SET estado = 'cerrada'");
        Assert.Null(await DesafioAsync(e, m.Pc.Id, "10.0.7.1"));
        var trasCerrar = (await EnCentralAsync(e, p => p.GetRequiredService<EmitirDesafio>().EjecutarAsync(m.Pc.Id, "10.0.7.2", CancellationToken.None))).Valor.Desafio!.Desafio;
        Assert.False((await SesionAsync(e, new PruebaDePosesion(m.Pc.Id.ToString(), trasCerrar, m.Pc.Firmar(trasCerrar)), Cajero, Credencial, "10.0.7.2")).Valor.Aceptada);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT609_4_el_token_vale_10_horas_solo_desde_su_pc_y_deja_de_valer_al_cerrar_la_emergencia_o_dar_de_baja_la_credencial()
    {
        await using var m = await MontarAsync();
        var e = m.E;
        Assert.True((await AltaAsync(e, CajeroId)).EsCorrecto);
        await AbrirEmergenciaAsync(e, EscenarioDeSesion.SucursalId);

        var abierta = await EntrarAsync(m, m.Pc);
        Assert.True(abierta.Aceptada);
        Assert.Equal(e.Central.Reloj.Ahora.AddHours(10).ToUnixTimeMilliseconds(), abierta.VenceEn!.Value.ToUnixTimeMilliseconds());
        var leida = await LeerAsync(e, abierta.Token, m.Pc.Id);
        Assert.Equal((CajeroId, EscenarioDeSesion.SucursalId, m.Pc.Id), (leida?.UsuarioId, leida?.SucursalId, leida?.DispositivoId));

        // Mutación 6: desde otra PC no vale; pasadas las 10 horas tampoco.
        Assert.Null(await LeerAsync(e, abierta.Token, m.Otra.Id));
        e.Central.Reloj.Avanzar(TimeSpan.FromHours(10).Subtract(TimeSpan.FromSeconds(1)));
        Assert.NotNull(await LeerAsync(e, abierta.Token, m.Pc.Id));
        e.Central.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        Assert.Null(await LeerAsync(e, abierta.Token, m.Pc.Id));

        // D6: cerrar la emergencia invalida la sesión en el uso siguiente.
        var otra = await EntrarAsync(m, m.Pc, origen: "10.0.6.1");
        Assert.NotNull(await LeerAsync(e, otra.Token, m.Pc.Id));
        _ = await e.Central.EjecutarSqlAsync("UPDATE syn_emergencia SET estado = 'conciliando'");
        Assert.Null(await LeerAsync(e, otra.Token, m.Pc.Id));
        _ = await e.Central.EjecutarSqlAsync("UPDATE syn_emergencia SET estado = 'emergencia'");
        Assert.NotNull(await LeerAsync(e, otra.Token, m.Pc.Id));

        // La baja de la credencial cierra la sesión.
        var baja = await EnCentralAsync(e, p => p.GetRequiredService<AdministrarCredencialDeEmergencia>().DarDeBajaAsync(PortalDelGerente, CajeroId, CancellationToken.None));
        Assert.True(baja.EsCorrecto);
        Assert.Null(await LeerAsync(e, otra.Token, m.Pc.Id));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_sesion_emergencia WHERE cerrada_en IS NULL"));
    }

    /// <summary>Una orden escrita directo en el central (para las que el portal no emite: otra sucursal, otro tipo, otro estado).</summary>
    private static Task OrdenDirectaAsync(SucursalEnlazada e, Guid sucursalId, string tipo, Guid dispositivoId, string estado, string venceEn = "DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY)") =>
        e.Central.EjecutarSqlAsync(
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(sucursalId)}, '{tipo}', "
            + $"JSON_OBJECT('dispositivoId', '{dispositivoId}'), {Bin(GerenteId)}, {venceEn}, '{estado}', UTC_TIMESTAMP(3))");

    private static async Task EmitirAsync(SucursalEnlazada e, string tipo, Guid dispositivoId)
    {
        var orden = await EnCentralAsync(e, p => p.GetRequiredService<EmitirOrden>().EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, tipo, dispositivoId, CancellationToken.None));
        Assert.True(orden.EsCorrecto, orden.Error?.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT626_1_una_orden_revocarPc_pendiente_deja_fuera_a_la_pc_sin_desafio_sin_sesion_y_con_el_token_abierto_invalido_aun_vencida_su_hora()
    {
        await using var m = await MontarAsync();
        var e = m.E;
        Assert.True((await AltaAsync(e, CajeroId)).EsCorrecto);
        await AbrirEmergenciaAsync(e, EscenarioDeSesion.SucursalId);
        var previa = await EntrarAsync(m, m.Pc, origen: "10.6.26.1");

        // Mutaciones 4 y 5: no cuentan suspenderVenta, la orden de otra PC, la de otra sucursal, la rechazada, la ejecutada ni la vencida (D2).
        await OrdenDirectaAsync(e, EscenarioDeSesion.SucursalId, TiposDeOrden.SuspenderVenta, m.Pc.Id, "pendiente");
        await OrdenDirectaAsync(e, EscenarioDeSesion.SucursalId, TiposDeOrden.RevocarPc, Guid.Parse("00000000-0000-7000-8000-000000626099"), "pendiente");
        await OrdenDirectaAsync(e, EscenarioDeSesion.OtraSucursalId, TiposDeOrden.RevocarPc, m.Pc.Id, "pendiente");
        await OrdenDirectaAsync(e, EscenarioDeSesion.SucursalId, TiposDeOrden.RevocarPc, m.Pc.Id, "rechazada");
        await OrdenDirectaAsync(e, EscenarioDeSesion.SucursalId, TiposDeOrden.SuspenderPc, m.Pc.Id, "ejecutada");
        await OrdenDirectaAsync(e, EscenarioDeSesion.SucursalId, TiposDeOrden.SuspenderPc, m.Pc.Id, "vencida", "DATE_SUB(UTC_TIMESTAMP(3), INTERVAL 1 DAY)");
        Assert.NotNull(await LeerAsync(e, previa.Token, m.Pc.Id));
        Assert.True((await EntrarAsync(m, m.Pc, origen: "10.6.26.2")).Aceptada);

        // Mutaciones 1 y 3: el portal ordena revocar; el central aún la ve activa (la sucursal está caída), pero queda fuera y el token previo deja de valer.
        await EmitirAsync(e, TiposDeOrden.RevocarPc, m.Pc.Id);
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)} AND estado = 'activa'"));
        Assert.Null(await LeerAsync(e, previa.Token, m.Pc.Id));
        var desafio = await EnCentralAsync(e, p => p.GetRequiredService<EmitirDesafioDeEmergencia>().EjecutarAsync(m.Pc.Id, "10.6.26.3", CancellationToken.None));
        var desconocida = await EnCentralAsync(e, p => p.GetRequiredService<EmitirDesafioDeEmergencia>().EjecutarAsync(Guid.Parse("00000000-0000-7000-8000-000000626098"), "10.6.26.4", CancellationToken.None));
        Assert.Equal(desconocida.Valor, desafio.Valor);

        // Con un desafío de la ruta normal, firmado: no abre sesión; el rechazo es el de siempre (sin emergencia abierta: solo el intento, sin bitácora; D3).
        var normal = (await EnCentralAsync(e, p => p.GetRequiredService<EmitirDesafio>().EjecutarAsync(m.Pc.Id, "10.6.26.5", CancellationToken.None))).Valor.Desafio!.Desafio;
        var rechazada = await SesionAsync(e, new PruebaDePosesion(m.Pc.Id.ToString(), normal, m.Pc.Firmar(normal)), Cajero, Credencial, "10.6.26.5");
        Assert.Equal(SesionDeEmergenciaAbierta.Rechazada, rechazada.Valor);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_sesion_emergencia' AND accion = 'rechazar'"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_intento_de_acceso WHERE resultado = 'rechazado'"));

        // La otra PC de la sucursal sigue entrando.
        Assert.True((await EntrarAsync(m, m.Otra, origen: "10.6.26.6")).Aceptada);

        // Mutación 6 (D1): pasado su vence_en, sin latido que la marque vencida, la orden sigue contando.
        e.Central.Reloj.Avanzar(TimeSpan.FromHours(25));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE tipo = 'revocarPc' AND estado = 'pendiente' AND vence_en < '{e.Central.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'"));
        Assert.True((await EntrarAsync(m, m.Otra, origen: "10.6.26.9")).Aceptada);
        Assert.Null(await DesafioAsync(e, m.Pc.Id, "10.6.26.7"));

        // Mutación 5: si la sucursal la rechaza, la PC vuelve a entrar.
        _ = await e.Central.EjecutarSqlAsync($"UPDATE syn_orden SET estado = 'rechazada' WHERE estado = 'pendiente' AND tipo = 'revocarPc' AND sucursal_id = {Bin(EscenarioDeSesion.SucursalId)}");
        Assert.True((await EntrarAsync(m, m.Pc, origen: "10.6.26.8")).Aceptada);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT626_2_una_orden_suspenderPc_pendiente_tambien_deja_fuera_a_la_pc_y_a_su_sesion_abierta()
    {
        await using var m = await MontarAsync();
        var e = m.E;
        Assert.True((await AltaAsync(e, CajeroId)).EsCorrecto);
        await AbrirEmergenciaAsync(e, EscenarioDeSesion.SucursalId);
        var previa = await EntrarAsync(m, m.Otra, origen: "10.6.26.11");

        // Mutación 2: suspenderPc pendiente sobre la otra PC; la primera no se ve afectada.
        await EmitirAsync(e, TiposDeOrden.SuspenderPc, m.Otra.Id);
        Assert.Null(await LeerAsync(e, previa.Token, m.Otra.Id));
        Assert.Null(await DesafioAsync(e, m.Otra.Id, "10.6.26.12"));
        var normal = (await EnCentralAsync(e, p => p.GetRequiredService<EmitirDesafio>().EjecutarAsync(m.Otra.Id, "10.6.26.13", CancellationToken.None))).Valor.Desafio!.Desafio;
        Assert.False((await SesionAsync(e, new PruebaDePosesion(m.Otra.Id.ToString(), normal, m.Otra.Firmar(normal)), Cajero, Credencial, "10.6.26.13")).Valor.Aceptada);
        Assert.True((await EntrarAsync(m, m.Pc, origen: "10.6.26.14")).Aceptada);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT609_5_una_pc_revocada_por_orden_del_central_llega_revocada_y_no_abre_sesion_de_emergencia()
    {
        await using var m = await MontarAsync();
        var e = m.E;
        Assert.True((await AltaAsync(e, CajeroId)).EsCorrecto);

        // El portal ordena revocar la PC; la sucursal la recibe en el latido, la ejecuta y el evento sube al central.
        var orden = await EnCentralAsync(e, p => p.GetRequiredService<EmitirOrden>().EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "revocarPc", m.Pc.Id, CancellationToken.None));
        Assert.True(orden.EsCorrecto, orden.Error?.Codigo);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        _ = await e.EnAlcanceAsync(s => s.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));
        Assert.Equal(1, await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)} AND estado = 'revocada'"));
        // IT-692: dos registros, dos activaciones y la revocación.
        Assert.Equal(5, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'syn.pc.actualizada'"));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)} AND estado = 'revocada'"));

        // Con la emergencia abierta (pasado el plazo sin latido), la PC revocada no recibe desafío ni abre sesión; la otra sí.
        e.Central.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        await AbrirEmergenciaAsync(e, EscenarioDeSesion.SucursalId);
        Assert.Null(await DesafioAsync(e, m.Pc.Id, "10.0.8.1"));
        Assert.False((await SesionAsync(e, new PruebaDePosesion(m.Pc.Id.ToString(), new string('A', 43), m.Pc.Firmar(new string('A', 43))), Cajero, Credencial, "10.0.8.2")).Valor.Aceptada);
        Assert.True((await EntrarAsync(m, m.Otra, origen: "10.0.8.3")).Aceptada);
    }
}

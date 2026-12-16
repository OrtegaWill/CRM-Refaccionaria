using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Aplicacion.Emergencia;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-679b (propuesta de enmienda a SPEC-SYN-005 §5 bis; CP-SYN-120 a CP-SYN-122 y CP-SYN-124 a CP-SYN-126): abrir y pedir el cierre de una emergencia
/// desde el portal central, con dos organizaciones. Cubre las mutaciones 1 a 5 de la ficha. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EmergenciaDelPortalEscriturasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Motivo = "Servidor de la sucursal sin respuesta (ficticio 679b)";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-00000679b0b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-00000679b0b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-00000679b0b3");
    private static readonly Guid CerradaS2 = Guid.Parse("00000000-0000-7000-8000-00000679b0e2");
    private static readonly Guid QuienAbrio = Guid.Parse("00000000-0000-7000-8000-00000679b0c1");

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto, string Correo);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static async Task<long> ContarAsync(EscenarioCentral c, string sql) => Convert.ToInt64(await c.EscalarAsync(sql), System.Globalization.CultureInfo.InvariantCulture);

    private static string Parametro(Guid sucursal) =>
        "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
        + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(sucursal)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'";

    /// <summary>
    /// Central con S1 enlazada y configurada (sin emergencia), S2 enlazada sin configurar y con una emergencia ya cerrada, y una organización B con su sucursal
    /// enlazada y configurada.
    /// </summary>
    private async Task<EscenarioCentral> MontarAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var orden = Guid.CreateVersion7();
        var sentencias = new List<string>
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Bin(OrganizacionB)}, 'Organización Ficticia B', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Bin(EmpresaB)}, {Bin(OrganizacionB)}, 'Empresa Ficticia B', 'EMPB', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(SucursalB)}, {Bin(EmpresaB)}, 'B1', 'Ajena Ficticia', UTC_TIMESTAMP(3))",
            Parametro(S1),
            Parametro(SucursalB),
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
            + $"VALUES ({Bin(orden)}, {Bin(OrganizacionA)}, {Bin(EmpresaA)}, {Bin(S2)}, 'suspenderVenta', JSON_OBJECT('emergenciaId', '{CerradaS2}', 'epoca', 1), {Bin(QuienAbrio)}, "
            + "DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY), 'ejecutada', UTC_TIMESTAMP(3))",
            "INSERT INTO syn_emergencia (id, organizacion_id, empresa_id, sucursal_id, estado, epoca, motivo, abierta_por, abierta_en, orden_id, cerrada_por, cerrada_en, creado_por, creado_en) "
            + $"VALUES ({Bin(CerradaS2)}, {Bin(OrganizacionA)}, {Bin(EmpresaA)}, {Bin(S2)}, 'cerrada', 1, '{Motivo}', {Bin(QuienAbrio)}, UTC_TIMESTAMP(3), {Bin(orden)}, "
            + $"{Bin(QuienAbrio)}, UTC_TIMESTAMP(3), {Bin(QuienAbrio)}, UTC_TIMESTAMP(3))",
        };
        foreach (var (organizacion, empresa, sucursal) in new[] { (OrganizacionA, EmpresaA, S1), (OrganizacionA, EmpresaA, S2), (OrganizacionB, EmpresaB, SucursalB) })
        {
            sentencias.Insert(
                3,
                "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, clave_publica, huella_clave, enlazado_en, creado_en, actualizado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), {Bin(organizacion)}, {Bin(empresa)}, {Bin(sucursal)}, 'activo', 'nueva', 'clave-ficticia', UNHEX(SHA2(UUID(), 256)), "
                + "UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        }

        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return c;
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, organizacion, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return new Cuenta(n, usuario, secreto, correo);
    }

    /// <summary>Repite el segundo factor de todas las cuentas (pasa el plazo del código usado antes, para no repetirlo).</summary>
    private static async Task ConfirmarAsync(EscenarioCentral c, params Cuenta[] cuentas)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        foreach (var cuenta in cuentas)
        {
            var r = await cuenta.Navegador.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(cuenta.Secreto, Totp.PasoDe(c.Reloj.Ahora)) });
            Assert.True(r.Estado == HttpStatusCode.OK, $"{(int)r.Estado}: {r.Cuerpo}");
        }
    }

    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, Guid empresa, string tipo, Guid alcance, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(empresa)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, '{tipo}', {Bin(alcance)}, UTC_TIMESTAMP(3))");
    }

    /// <summary>Gerente de S1 (solo <c>activar</c> en S1), consultor de la empresa A (solo <c>syn.estado.consultar</c>), dueño de A y dueño de B.</summary>
    private static async Task<(Cuenta Gerente, Cuenta Consultor, Cuenta DuenoA, Cuenta DuenoB)> CuentasAsync(EscenarioCentral c)
    {
        var gerente = await CuentaAsync(c, OrganizacionA, "gerente.s1.b@ficticia.invalid", administra: false);
        await AsignarAsync(c, gerente.UsuarioId, EmpresaA, "sucursal", S1, "syn.emergencia.activar");
        var consultor = await CuentaAsync(c, OrganizacionA, "consultor.a.b@ficticia.invalid", administra: false);
        await AsignarAsync(c, consultor.UsuarioId, EmpresaA, "empresa", EmpresaA, "syn.estado.consultar");
        var duenoA = await CuentaAsync(c, OrganizacionA, "dueno.a.b@ficticia.invalid", administra: true);
        var duenoB = await CuentaAsync(c, OrganizacionB, "dueno.b.b@ficticia.invalid", administra: true);
        return (gerente, consultor, duenoA, duenoB);
    }

    private static Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)> AbrirAsync(Cuenta cuenta, Guid sucursal, object? cuerpo = null) =>
        cuenta.Navegador.EnviarAsync("POST", $"/sucursales/{sucursal}/emergencia", cuerpo ?? new { motivo = Motivo });

    private static Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)> CerrarAsync(Cuenta cuenta, Guid emergencia, object? cuerpo = null) =>
        cuenta.Navegador.EnviarAsync("POST", $"/emergencias/{emergencia}/cerrar", cuerpo ?? new { motivo = "La sucursal ya responde (ficticio 679b)" });

    private static async Task<Guid> AbiertaAsync(Cuenta cuenta, Guid sucursal)
    {
        var r = await AbrirAsync(cuenta, sucursal);
        Assert.True(r.Estado == HttpStatusCode.Created, $"{(int)r.Estado}: {r.Cuerpo}");
        return Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT679b_1_CP_SYN_120_121_122_abrir_pide_segundo_factor_cruza_el_alcance_y_deja_orden_y_bitacora_con_el_usuario_del_portal()
    {
        await using var c = await MontarAsync();
        var (gerente, consultor, duenoA, duenoB) = await CuentasAsync(c);

        // Sin sesión, 401; con solo la contraseña, 403.
        var anonimo = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.EnviarAsync("POST", $"/sucursales/{S1}/emergencia", new { motivo = Motivo })).Estado);
        var aMedias = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await aMedias.EnviarAsync("POST", "/sesiones", new { correo = gerente.Correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await aMedias.EnviarAsync("POST", $"/sucursales/{S1}/emergencia", new { motivo = Motivo })).Estado);

        // CP-SYN-121 y mutación 5: visible sin el permiso, 403; fuera del alcance (S2 para el gerente), de otra organización o inexistente, 404.
        var sinPermiso = await AbrirAsync(consultor, S1);
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (sinPermiso.Estado, Codigo(sinPermiso)));
        var fueraDeAlcance = await AbrirAsync(gerente, S2);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (fueraDeAlcance.Estado, Codigo(fueraDeAlcance)));
        Assert.Equal("core.no_existe", Codigo(await AbrirAsync(duenoB, S1)));
        Assert.Equal("core.no_existe", Codigo(await AbrirAsync(duenoA, SucursalB)));
        Assert.Equal("core.no_existe", Codigo(await AbrirAsync(duenoA, Guid.CreateVersion7())));
        Assert.Equal(0, await ContarAsync(c, "SELECT COUNT(*) FROM syn_emergencia WHERE estado <> 'cerrada'"));

        // CP-SYN-120 y mutación 1: pasado el plazo del segundo factor, 403 portal.sesion.confirmar y no se crea fila.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var sinFactor = await AbrirAsync(gerente, S1);
        Assert.Equal((HttpStatusCode.Forbidden, "portal.sesion.confirmar"), (sinFactor.Estado, Codigo(sinFactor)));
        Assert.Equal(0, await ContarAsync(c, "SELECT COUNT(*) FROM syn_emergencia WHERE estado <> 'cerrada'"));
        Assert.Equal(1, await ContarAsync(c, "SELECT COUNT(*) FROM syn_orden"));
        await ConfirmarAsync(c, gerente, duenoA, duenoB);

        // Sin el parámetro capturado (S2), 422 no_configurada.
        var sinConfigurar = await AbrirAsync(duenoA, S2);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.emergencia.no_configurada"), (sinConfigurar.Estado, Codigo(sinConfigurar)));

        // Latido de S1 más reciente que el plazo (30 min): por la ruta, 409 sucursal_en_linea (no 422) y no se crea fila.
        var latido = c.Reloj.Ahora.AddMinutes(-1).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO syn_estado_sucursal (sucursal_id, empresa_id, ultimo_latido_en, actualizado_en) VALUES ({Bin(S1)}, {Bin(EmpresaA)}, '{latido}', '{latido}')");
        var enLinea = await AbrirAsync(gerente, S1);
        Assert.Equal((HttpStatusCode.Conflict, "syn.emergencia.sucursal_en_linea"), (enLinea.Estado, Codigo(enLinea)));
        Assert.Equal(0, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE sucursal_id = {Bin(S1)}"));
        _ = await c.EjecutarSqlAsync($"DELETE FROM syn_estado_sucursal WHERE sucursal_id = {Bin(S1)}");

        // CP-SYN-122 y mutación 1: 201; la sucursal y la empresa salen de la ruta y del alcance, nunca del cuerpo.
        var abierta = await AbrirAsync(gerente, S1, new { motivo = Motivo, sucursalId = S2, empresaId = EscenarioDeSesion.OtraEmpresaId });
        Assert.True(abierta.Estado == HttpStatusCode.Created, $"{(int)abierta.Estado}: {abierta.Cuerpo}");
        var id = Guid.Parse(abierta.Cuerpo.GetProperty("id").GetString()!);
        Assert.Equal((S1.ToString(), "emergencia", gerente.UsuarioId.ToString()), (
            abierta.Cuerpo.GetProperty("sucursalId").GetString(), abierta.Cuerpo.GetProperty("estado").GetString(), abierta.Cuerpo.GetProperty("abiertaPor").GetString()));
        Assert.Equal(1, await ContarAsync(c,
            $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(id)} AND sucursal_id = {Bin(S1)} AND empresa_id = {Bin(EmpresaA)} AND organizacion_id = {Bin(OrganizacionA)} "
            + $"AND estado = 'emergencia' AND abierta_por = {Bin(gerente.UsuarioId)} AND cerrada_por IS NULL"));
        Assert.Equal(1, await ContarAsync(c,
            $"SELECT COUNT(*) FROM syn_orden o JOIN syn_emergencia m ON m.orden_id = o.id WHERE m.id = {Bin(id)} AND o.tipo = 'suspenderVenta' AND o.estado = 'pendiente' "
            + $"AND o.sucursal_id = {Bin(S1)} AND o.solicitada_por = {Bin(gerente.UsuarioId)}"));
        Assert.Equal(1, await ContarAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'abrir' AND entidad_id = {Bin(id)} AND usuario_id = {Bin(gerente.UsuarioId)} AND sucursal_id = {Bin(S1)}"));

        // Otra vez, 409 activa, sin segunda fila. La organización B abre la suya sin tocar la de A.
        var otraVez = await AbrirAsync(gerente, S1);
        Assert.Equal((HttpStatusCode.Conflict, "syn.emergencia.activa"), (otraVez.Estado, Codigo(otraVez)));
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE sucursal_id = {Bin(S1)}"));
        var deB = await AbiertaAsync(duenoB, SucursalB);
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(deB)} AND empresa_id = {Bin(EmpresaB)} AND abierta_por = {Bin(duenoB.UsuarioId)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT679b_2_CP_SYN_124_126_pedir_cierre_pasa_a_conciliando_una_vez_llena_cerrada_por_y_desde_cerrada_responde_409()
    {
        await using var c = await MontarAsync();
        var (gerente, consultor, duenoA, duenoB) = await CuentasAsync(c);
        var id = await AbiertaAsync(gerente, S1);
        var deB = await AbiertaAsync(duenoB, SucursalB);

        // Sin sesión 401; visible sin el permiso 403; fuera del alcance, de otra organización o inexistente 404 (mutación 5). Nada cambia.
        Assert.Equal(HttpStatusCode.Unauthorized, (await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", $"/emergencias/{id}/cerrar")).Estado);
        var sinPermiso = await CerrarAsync(consultor, id);
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (sinPermiso.Estado, Codigo(sinPermiso)));
        var deOtraOrganizacion = await CerrarAsync(duenoB, id);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (deOtraOrganizacion.Estado, Codigo(deOtraOrganizacion)));
        Assert.Equal("core.no_existe", Codigo(await CerrarAsync(gerente, deB)));
        Assert.Equal("core.no_existe", Codigo(await CerrarAsync(duenoA, deB)));
        Assert.Equal("core.no_existe", Codigo(await CerrarAsync(gerente, CerradaS2)));
        Assert.Equal("core.no_existe", Codigo(await CerrarAsync(gerente, Guid.CreateVersion7())));
        // Mutación 5, segunda capa: el caso de uso filtra por organización, empresa y sucursal aunque la ruta ya haya cruzado el alcance.
        foreach (var (ajena, sucursal) in new[]
        {
            (new SesionDelPortal(OrganizacionB, EmpresaB, duenoB.UsuarioId), S1),
            (new SesionDelPortal(OrganizacionA, EmpresaB, duenoA.UsuarioId), S1),
            (new SesionDelPortal(OrganizacionB, EmpresaA, duenoB.UsuarioId), S1),
            (new SesionDelPortal(OrganizacionA, EmpresaA, duenoA.UsuarioId), S2),
        })
        {
            await using var alcance = c.Servicios.CreateAsyncScope();
            var p = alcance.ServiceProvider;
            var r = await new PedirCierreDeEmergencia(p.GetRequiredService<Plataforma.Compartido.Datos.IConexionOperacion>(), p.GetRequiredService<Plataforma.Compartido.IReloj>())
                .EjecutarAsync(ajena, sucursal, id, null, CancellationToken.None);
            Assert.Equal("core.no_existe", r.Error?.Codigo);
        }

        Assert.Equal(2, await ContarAsync(c, "SELECT COUNT(*) FROM syn_emergencia WHERE estado = 'emergencia' AND cerrada_por IS NULL"));

        // Mutación 1: pasado el plazo del segundo factor, 403 portal.sesion.confirmar y sigue en emergencia.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var sinFactor = await CerrarAsync(gerente, id);
        Assert.Equal((HttpStatusCode.Forbidden, "portal.sesion.confirmar"), (sinFactor.Estado, Codigo(sinFactor)));
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(id)} AND estado = 'emergencia'"));
        await ConfirmarAsync(c, gerente, duenoA, duenoB);

        // Mutación 4: 202, conciliando, cerrada_por = el usuario del portal; cerrada_en y la verificación quedan para la conciliación.
        var cierre = await CerrarAsync(gerente, id);
        Assert.True(cierre.Estado == HttpStatusCode.Accepted, $"{(int)cierre.Estado}: {cierre.Cuerpo}");
        Assert.Equal(("conciliando", gerente.UsuarioId.ToString()), (cierre.Cuerpo.GetProperty("estado").GetString(), cierre.Cuerpo.GetProperty("cerradaPor").GetString()));
        Assert.Equal(1, await ContarAsync(c,
            $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(id)} AND estado = 'conciliando' AND cerrada_por = {Bin(gerente.UsuarioId)} AND cerrada_en IS NULL "
            + "AND resultado_verificacion IS NULL AND version = 2"));

        // CP-SYN-124 y mutación 3: repetida (sin cuerpo, y por otra persona), el mismo 202, sin otra transición ni otra bitácora; cerrada_por no cambia.
        var otraVez = await duenoA.Navegador.EnviarAsync("POST", $"/emergencias/{id}/cerrar");
        Assert.Equal((HttpStatusCode.Accepted, "conciliando", gerente.UsuarioId.ToString()), (
            otraVez.Estado, otraVez.Cuerpo.GetProperty("estado").GetString(), otraVez.Cuerpo.GetProperty("cerradaPor").GetString()));
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(id)} AND version = 2 AND cerrada_por = {Bin(gerente.UsuarioId)}"));
        Assert.Equal(1, await ContarAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'pedirCierre' AND entidad_id = {Bin(id)} AND usuario_id = {Bin(gerente.UsuarioId)} "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.estadoAnterior')) = 'emergencia' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.motivo')) LIKE 'La sucursal ya responde%'"));
        Assert.Equal(1, await ContarAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'pedirCierre'"));

        // CP-SYN-126 y mutación 3: desde cerrada, 409 transicion_invalida, sin cambio ni bitácora.
        var desdeCerrada = await CerrarAsync(duenoA, CerradaS2);
        Assert.Equal((HttpStatusCode.Conflict, "syn.emergencia.transicion_invalida"), (desdeCerrada.Estado, Codigo(desdeCerrada)));
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(CerradaS2)} AND estado = 'cerrada' AND version = 1 AND cerrada_por = {Bin(QuienAbrio)}"));
        Assert.Equal(1, await ContarAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'pedirCierre'"));

        // La de B siguió en emergencia; su dueño la cierra.
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(deB)} AND estado = 'emergencia'"));
        Assert.Equal(HttpStatusCode.Accepted, (await CerrarAsync(duenoB, deB)).Estado);
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(deB)} AND estado = 'conciliando' AND cerrada_por = {Bin(duenoB.UsuarioId)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT679b_3_CP_SYN_124_tres_cierres_a_la_vez_dan_202_con_una_sola_transicion_y_una_sola_bitacora()
    {
        await using var c = await MontarAsync();
        var (gerente, _, duenoA, _) = await CuentasAsync(c);
        var id = await AbiertaAsync(gerente, S1);

        // Una conexión aparte retiene la fila; las tres peticiones llegan y esperan ahí (con o sin FOR UPDATE en la lectura), y al soltarla corren en orden.
        var baseDeDatos = (string)(await c.EscalarAsync("SELECT DATABASE()"))!;
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        await using (var retener = new MySqlCommand($"SELECT id FROM syn_emergencia WHERE id = {Bin(id)} FOR UPDATE", conexion, transaccion))
        {
            _ = await retener.ExecuteScalarAsync();
        }

        var tareas = new[] { gerente, duenoA, gerente }.Select(cuenta => Task.Run(() => CerrarAsync(cuenta, id))).ToArray();
        for (var i = 0; ; i++)
        {
            var esperando = await ContarAsync(c,
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'");
            if (esperando >= 3)
            {
                break;
            }

            Assert.True(i < 300, "No llegaron a esperar las tres peticiones en la fila de la emergencia.");
            await Task.Delay(100);
        }

        Assert.All(tareas, t => Assert.False(t.IsCompleted, "Un cierre terminó sin esperar la fila de la emergencia."));
        await transaccion.CommitAsync();
        var respuestas = await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(90));

        // Mutación 2: sin el FOR UPDATE las tres leerían «emergencia» y habría tres transiciones y tres bitácoras.
        Assert.All(respuestas, r => Assert.Equal((HttpStatusCode.Accepted, "conciliando"), (r.Estado, r.Cuerpo.GetProperty("estado").GetString())));
        Assert.Single(respuestas.Select(r => r.Cuerpo.GetProperty("cerradaPor").GetString()).Distinct());
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(id)} AND estado = 'conciliando' AND version = 2 AND cerrada_por IS NOT NULL"));
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'pedirCierre' AND entidad_id = {Bin(id)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT679b_4_CP_SYN_125_pedido_el_cierre_el_desafio_de_emergencia_se_rechaza_y_el_token_vigente_deja_de_valer()
    {
        var cajeroId = Guid.Parse("00000000-0000-7000-8000-00000679b0d1");
        const string Credencial = "Musgo-Faro-Tilde-6791";
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        using var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-679b");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);

        var gerenteId = Guid.Parse("00000000-0000-7000-8000-00000679b0d2");
        var sentencias = new List<string> { Parametro(S1) };
        foreach (var (usuario, nombre, permiso) in new[] { (cajeroId, "cajero.679b", "syn.emergencia.operar"), (gerenteId, "gerente.679b", "syn.emergencia.activar") })
        {
            var rol = Guid.CreateVersion7();
            sentencias.AddRange(
            [
                "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, intentos_fallidos, debe_cambiar_contrasena, creado_en, version) "
                + $"VALUES ({Bin(usuario)}, {Bin(OrganizacionA)}, '{nombre}', 'Persona Ficticia', 'sin-contrasena', 'activo', 0, 0, UTC_TIMESTAMP(3), 1)",
                $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES ({Bin(rol)}, {Bin(EmpresaA)}, 'Rol ficticio {nombre}', 0, UTC_TIMESTAMP(3))",
                $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = '{permiso}'",
                $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'sucursal', {Bin(S1)}, UTC_TIMESTAMP(3))",
            ]);
        }

        foreach (var sql in sentencias)
        {
            _ = await e.Central.EjecutarSqlAsync(sql);
        }

        var portal = new SesionDePortal(Guid.CreateVersion7(), gerenteId, OrganizacionA, EmpresaA, [], false);
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var alta = await alcance.ServiceProvider.GetRequiredService<AdministrarCredencialDeEmergencia>().DarDeAltaAsync(portal, S1, cajeroId, Credencial, CancellationToken.None);
            Assert.True(alta.EsCorrecto, alta.Error?.Codigo);
        }

        Guid emergencia;
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var abierta = await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>().EjecutarAsync(EscenarioCentral.Sesion, S1, Motivo, CancellationToken.None);
            Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);
            emergencia = abierta.Valor.Id;
        }

        var desafio = await PostAsync(e, "/api/v1/syn/emergencia/sesion/desafio", new { dispositivoId = pc.Id });
        Assert.Equal(HttpStatusCode.OK, desafio.Estado);
        var texto = desafio.Cuerpo.GetProperty("desafio").GetString()!;
        var sesion = await PostAsync(e, "/api/v1/syn/emergencia/sesion", new { dispositivo = new { id = pc.Id, desafio = texto, firma = pc.Firmar(texto) }, usuario = "cajero.679b", credencial = Credencial });
        Assert.Equal(HttpStatusCode.OK, sesion.Estado);
        var vigente = sesion.Cuerpo.GetProperty("token").GetString();
        Assert.NotNull(await LeerAsync(e, vigente, pc.Id));

        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var p = alcance.ServiceProvider;
            var pedido = await new PedirCierreDeEmergencia(p.GetRequiredService<Plataforma.Compartido.Datos.IConexionOperacion>(), p.GetRequiredService<Plataforma.Compartido.IReloj>())
                .EjecutarAsync(EscenarioCentral.Sesion, S1, emergencia, null, CancellationToken.None);
            Assert.True(pedido.EsCorrecto, pedido.Error?.Codigo);
        }

        var rechazado = await PostAsync(e, "/api/v1/syn/emergencia/sesion/desafio", new { dispositivoId = pc.Id });
        Assert.Equal((HttpStatusCode.Forbidden, "core.sesion.dispositivo_no_autorizado"), (rechazado.Estado, rechazado.Cuerpo.GetProperty("codigo").GetString()));
        Assert.Null(await LeerAsync(e, vigente, pc.Id));
    }

    private static async Task<SesionDeEmergencia?> LeerAsync(SucursalEnlazada e, string? token, Guid pcId)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<LeerSesionDeEmergencia>().EjecutarAsync(token, pcId, CancellationToken.None);
    }

    private static async Task<(HttpStatusCode Estado, JsonElement Cuerpo)> PostAsync(SucursalEnlazada e, string ruta, object cuerpo)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(cuerpo, JsonSerializerOptions.Web);
        var contexto = await Servidor(e.Central).SendAsync(h =>
        {
            h.Request.Method = "POST";
            h.Request.Scheme = "https";
            h.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            h.Request.Path = ruta;
            h.Request.ContentType = "application/json";
            h.Request.ContentLength = bytes.Length;
            h.Request.Body = new MemoryStream(bytes);
            h.Connection.RemoteIpAddress = IPAddress.Parse("10.67.9.2");
        });
        using var lector = new StreamReader(contexto.Response.Body);
        var texto = await lector.ReadToEndAsync();
        return ((HttpStatusCode)contexto.Response.StatusCode, texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default);
    }
}

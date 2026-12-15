using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-679a (propuesta de enmienda a SPEC-SYN-005 §5 bis; CP-SYN-121, CP-SYN-127, CP-SYN-128 y CP-SYN-129): consultas de emergencia y credenciales de
/// emergencia en el portal central, con dos organizaciones. Solo el central: enlaces, emergencias y órdenes sembrados por SQL (las rutas solo leen).
/// Cubre las mutaciones 1 a 5 de la ficha. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EmergenciaEnElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Credencial = "otra frase ficticia de emergencia";
    private const string Motivo = "Servidor de la sucursal sin respuesta (ficticio 679)";
    private const string Verificacion = "Cuadro sin diferencias (ficticio 679)";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000006790b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000006790b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000006790b3");
    private static readonly Guid EmergenciaS1 = Guid.Parse("00000000-0000-7000-8000-0000006790e1");
    private static readonly Guid EmergenciaS2 = Guid.Parse("00000000-0000-7000-8000-0000006790e2");
    private static readonly Guid EmergenciaB = Guid.Parse("00000000-0000-7000-8000-0000006790e3");
    private static readonly Guid QuienAbrio = Guid.Parse("00000000-0000-7000-8000-0000006790c1");
    private static readonly Guid QuienCerro = Guid.Parse("00000000-0000-7000-8000-0000006790c2");

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static List<string> Sucursales(JsonElement cuerpo) =>
        [.. cuerpo.GetProperty("elementos").EnumerateArray().Select(e => e.GetProperty("sucursalId").GetString()!).Order(StringComparer.Ordinal)];

    private static async Task<long> ContarAsync(EscenarioCentral c, string sql) => Convert.ToInt64(await c.EscalarAsync(sql), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Central con S1 en emergencia, S2 con una emergencia cerrada (enlazadas) y una organización B con su sucursal enlazada en emergencia.
    /// </summary>
    private async Task<EscenarioCentral> MontarAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var sentencias = new List<string>
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Bin(OrganizacionB)}, 'Organización Ficticia B', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Bin(EmpresaB)}, {Bin(OrganizacionB)}, 'Empresa Ficticia B', 'EMPB', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(SucursalB)}, {Bin(EmpresaB)}, 'B1', 'Ajena Ficticia', UTC_TIMESTAMP(3))",
        };
        foreach (var (organizacion, empresa, sucursal) in new[] { (OrganizacionA, EmpresaA, S1), (OrganizacionA, EmpresaA, S2), (OrganizacionB, EmpresaB, SucursalB) })
        {
            sentencias.Add(
                "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, clave_publica, huella_clave, enlazado_en, creado_en, actualizado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), {Bin(organizacion)}, {Bin(empresa)}, {Bin(sucursal)}, 'activo', 'nueva', 'clave-ficticia', UNHEX(SHA2(UUID(), 256)), "
                + "UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        }

        sentencias.AddRange(Emergencia(EmergenciaS1, OrganizacionA, EmpresaA, S1, "emergencia", "pendiente", cerrada: false));
        sentencias.AddRange(Emergencia(EmergenciaS2, OrganizacionA, EmpresaA, S2, "cerrada", "ejecutada", cerrada: true));
        sentencias.AddRange(Emergencia(EmergenciaB, OrganizacionB, EmpresaB, SucursalB, "emergencia", "pendiente", cerrada: false));
        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return c;
    }

    private static string[] Emergencia(Guid id, Guid organizacion, Guid empresa, Guid sucursal, string estado, string estadoDeOrden, bool cerrada)
    {
        var orden = Guid.CreateVersion7();
        return
        [
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
            + $"VALUES ({Bin(orden)}, {Bin(organizacion)}, {Bin(empresa)}, {Bin(sucursal)}, 'suspenderVenta', JSON_OBJECT('emergenciaId', '{id}', 'epoca', 1), {Bin(QuienAbrio)}, "
            + $"DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY), '{estadoDeOrden}', UTC_TIMESTAMP(3))",
            "INSERT INTO syn_emergencia (id, organizacion_id, empresa_id, sucursal_id, estado, epoca, motivo, abierta_por, abierta_en, orden_id, cerrada_por, cerrada_en, "
            + "resultado_verificacion, creado_por, creado_en) "
            + $"VALUES ({Bin(id)}, {Bin(organizacion)}, {Bin(empresa)}, {Bin(sucursal)}, '{estado}', 1, '{Motivo}', {Bin(QuienAbrio)}, UTC_TIMESTAMP(3), {Bin(orden)}, "
            + (cerrada ? $"{Bin(QuienCerro)}, UTC_TIMESTAMP(3), '{Verificacion}'" : "NULL, NULL, NULL") + $", {Bin(QuienAbrio)}, UTC_TIMESTAMP(3))",
        ];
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
        return new Cuenta(n, usuario, secreto);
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
        var gerente = await CuentaAsync(c, OrganizacionA, "gerente.s1@ficticia.invalid", administra: false);
        await AsignarAsync(c, gerente.UsuarioId, EmpresaA, "sucursal", S1, "syn.emergencia.activar");
        var consultor = await CuentaAsync(c, OrganizacionA, "consultor.a@ficticia.invalid", administra: false);
        await AsignarAsync(c, consultor.UsuarioId, EmpresaA, "empresa", EmpresaA, "syn.estado.consultar");
        var duenoA = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid", administra: true);
        var duenoB = await CuentaAsync(c, OrganizacionB, "dueno.b@ficticia.invalid", administra: true);
        return (gerente, consultor, duenoA, duenoB);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT679a_1_CP_SYN_121_129_la_lista_y_el_detalle_solo_muestran_lo_permitido_y_lo_ajeno_responde_404()
    {
        await using var c = await MontarAsync();
        var (gerente, consultor, duenoA, duenoB) = await CuentasAsync(c);

        // CP-SYN-129 y mutación 2: el gerente de S1 solo ve S1; el consultor (syn.estado.consultar, sin activar) no ve ninguna.
        var lista = await gerente.Navegador.EnviarAsync("GET", "/emergencias");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var fila = Assert.Single(lista.Cuerpo.GetProperty("elementos").EnumerateArray());
        Assert.Equal((S1.ToString(), "Sucursal Uno", "emergencia", EmergenciaS1.ToString(), 1), (
            fila.GetProperty("sucursalId").GetString(), fila.GetProperty("nombre").GetString(), fila.GetProperty("estado").GetString(),
            fila.GetProperty("emergenciaId").GetString(), fila.GetProperty("epoca").GetInt32()));
        Assert.Equal("pendiente", fila.GetProperty("ordenSuspender").GetProperty("estado").GetString());
        Assert.Empty(Sucursales((await consultor.Navegador.EnviarAsync("GET", "/emergencias")).Cuerpo));

        // El dueño de A ve sus dos sucursales (S2 en normal: su emergencia ya se cerró) y nunca la de B; el de B, solo la suya.
        var deA = await duenoA.Navegador.EnviarAsync("GET", "/emergencias");
        Assert.Equal(new[] { S1.ToString(), S2.ToString() }.Order(StringComparer.Ordinal), Sucursales(deA.Cuerpo));
        Assert.Equal("normal", deA.Cuerpo.GetProperty("elementos").EnumerateArray().Single(e => e.GetProperty("sucursalId").GetString() == S2.ToString()).GetProperty("estado").GetString());
        Assert.Equal([SucursalB.ToString()], Sucursales((await duenoB.Navegador.EnviarAsync("GET", "/emergencias")).Cuerpo));

        // Detalle propio con motivo, abierta por, pasos vacíos; la cerrada con quién la cerró y el resultado de la verificación.
        var detalle = await gerente.Navegador.EnviarAsync("GET", $"/emergencias/{EmergenciaS1}");
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        Assert.Equal((Motivo, QuienAbrio.ToString(), "emergencia"), (
            detalle.Cuerpo.GetProperty("motivo").GetString(), detalle.Cuerpo.GetProperty("abiertaPor").GetString(), detalle.Cuerpo.GetProperty("estado").GetString()));
        Assert.Equal(0, detalle.Cuerpo.GetProperty("pasos").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, detalle.Cuerpo.GetProperty("cerradaPor").ValueKind);
        var cerrada = await duenoA.Navegador.EnviarAsync("GET", $"/emergencias/{EmergenciaS2}");
        Assert.Equal((QuienCerro.ToString(), Verificacion, "cerrada"), (
            cerrada.Cuerpo.GetProperty("cerradaPor").GetString(), cerrada.Cuerpo.GetProperty("resultadoVerificacion").GetString(), cerrada.Cuerpo.GetProperty("estado").GetString()));
        Assert.Equal("ejecutada", cerrada.Cuerpo.GetProperty("ordenSuspender").GetProperty("estado").GetString());

        // CP-SYN-121 y mutación 4: fuera del alcance (S2 para el gerente), de otra organización o inexistente, 404; visible sin el permiso, 403.
        Assert.Equal("core.no_existe", Codigo(await gerente.Navegador.EnviarAsync("GET", $"/emergencias/{EmergenciaS2}")));
        Assert.Equal("core.no_existe", Codigo(await duenoB.Navegador.EnviarAsync("GET", $"/emergencias/{EmergenciaS1}")));
        Assert.Equal("core.no_existe", Codigo(await duenoA.Navegador.EnviarAsync("GET", $"/emergencias/{EmergenciaB}")));
        Assert.Equal("core.no_existe", Codigo(await duenoA.Navegador.EnviarAsync("GET", $"/emergencias/{Guid.CreateVersion7()}")));
        var sinPermiso = await consultor.Navegador.EnviarAsync("GET", $"/emergencias/{EmergenciaS1}");
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (sinPermiso.Estado, Codigo(sinPermiso)));

        // Sin sesión, 401; con solo la contraseña (sin segundo factor), 403.
        var anonimo = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.EnviarAsync("GET", "/emergencias")).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.EnviarAsync("GET", $"/emergencias/{EmergenciaS1}")).Estado);
        var aMedias = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await aMedias.EnviarAsync("POST", "/sesiones", new { correo = "gerente.s1@ficticia.invalid", contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await aMedias.EnviarAsync("GET", "/emergencias")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT679a_2_CP_SYN_127_128_credenciales_con_segundo_factor_al_dar_de_alta_sin_resumen_y_la_baja_cierra_la_sesion()
    {
        await using var c = await MontarAsync();
        var (gerente, consultor, _, duenoB) = await CuentasAsync(c);
        var cajero = await CuentaAsync(c, OrganizacionA, "cajero.s1@ficticia.invalid", administra: false);
        var ruta = $"/sucursales/{S1}/credenciales-emergencia";

        // Alta: la sucursal y la empresa salen de la ruta y del alcance; las del cuerpo se ignoran (mutación 1).
        var alta = await gerente.Navegador.EnviarAsync("PUT", $"{ruta}/{cajero.UsuarioId}", new { contrasena = Credencial, sucursalId = S2, empresaId = EscenarioDeSesion.OtraEmpresaId });
        Assert.True(alta.Estado == HttpStatusCode.OK, $"{(int)alta.Estado}: {alta.Cuerpo}");
        Assert.Equal(("activa", S1.ToString()), (alta.Cuerpo.GetProperty("estado").GetString(), alta.Cuerpo.GetProperty("sucursalId").GetString()));
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM core_credencial_central WHERE usuario_id = {Bin(cajero.UsuarioId)} AND sucursal_id = {Bin(S1)} AND empresa_id = {Bin(EmpresaA)}"));
        var resumen = (string)(await c.EscalarAsync($"SELECT resumen FROM core_credencial_central WHERE usuario_id = {Bin(cajero.UsuarioId)}"))!;

        // CP-SYN-127 y mutación 3: ni el alta, ni la lista, ni la bitácora llevan el resumen.
        var lista = await gerente.Navegador.EnviarAsync("GET", ruta);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var credencial = Assert.Single(lista.Cuerpo.GetProperty("elementos").EnumerateArray());
        Assert.Equal(
            new[] { "actualizadaEn", "actualizadaPor", "altaEn", "altaPor", "estado", "nombreAcceso", "usuarioId" },
            credencial.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal((cajero.UsuarioId.ToString(), "activa", gerente.UsuarioId.ToString()), (
            credencial.GetProperty("usuarioId").GetString(), credencial.GetProperty("estado").GetString(), credencial.GetProperty("altaPor").GetString()));
        Assert.Equal(new[] { "estado", "sucursalId", "usuarioId", "version" }, alta.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        foreach (var texto in new[] { lista.Cuerpo.ToString(), alta.Cuerpo.ToString() })
        {
            Assert.DoesNotContain(resumen, texto, StringComparison.Ordinal);
            Assert.DoesNotContain("resumen", texto, StringComparison.OrdinalIgnoreCase);
        }

        // Mutación 5 (alta): bitácora con el usuario del portal y sin el resumen.
        Assert.Equal(1, await ContarAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_credencial_central' AND accion = 'alta' AND usuario_id = {Bin(gerente.UsuarioId)} AND sucursal_id = {Bin(S1)}"));
        Assert.Equal(0, await ContarAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE LOCATE('{resumen}', CONCAT(COALESCE(CAST(valores_anteriores AS CHAR), ''), COALESCE(CAST(valores_nuevos AS CHAR), ''))) > 0"));

        // CP-SYN-121: fuera del alcance (S2), de otra organización: 404; visible sin el permiso: 403. Nada cambia.
        Assert.Equal("core.no_existe", Codigo(await gerente.Navegador.EnviarAsync("PUT", $"/sucursales/{S2}/credenciales-emergencia/{cajero.UsuarioId}", new { contrasena = Credencial })));
        Assert.Equal("core.no_existe", Codigo(await duenoB.Navegador.EnviarAsync("PUT", $"{ruta}/{cajero.UsuarioId}", new { contrasena = Credencial })));
        Assert.Equal("core.permiso.denegado", Codigo(await consultor.Navegador.EnviarAsync("PUT", $"{ruta}/{cajero.UsuarioId}", new { contrasena = Credencial })));
        Assert.Equal("core.no_existe", Codigo(await gerente.Navegador.EnviarAsync("GET", $"/sucursales/{S2}/credenciales-emergencia")));
        Assert.Equal("core.no_existe", Codigo(await duenoB.Navegador.EnviarAsync("GET", ruta)));
        Assert.Equal("core.permiso.denegado", Codigo(await consultor.Navegador.EnviarAsync("GET", ruta)));
        Assert.Equal("core.no_existe", Codigo(await gerente.Navegador.EnviarAsync("DELETE", $"/sucursales/{S2}/credenciales-emergencia/{cajero.UsuarioId}")));
        Assert.Equal("core.no_existe", Codigo(await duenoB.Navegador.EnviarAsync("DELETE", $"{ruta}/{cajero.UsuarioId}")));
        Assert.Equal("core.permiso.denegado", Codigo(await consultor.Navegador.EnviarAsync("DELETE", $"{ruta}/{cajero.UsuarioId}")));
        Assert.Equal(1, await ContarAsync(c, $"SELECT version FROM core_credencial_central WHERE usuario_id = {Bin(cajero.UsuarioId)} AND estado = 'activa'"));

        // Mutación 1: pasado el plazo del segundo factor, el cambio pide repetirlo y no cambia nada; repetido, sí.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var sinFactor = await gerente.Navegador.EnviarAsync("PUT", $"{ruta}/{cajero.UsuarioId}", new { contrasena = Credencial + " dos" });
        Assert.Equal((HttpStatusCode.Forbidden, "portal.sesion.confirmar"), (sinFactor.Estado, Codigo(sinFactor)));
        Assert.Equal(1, await ContarAsync(c, $"SELECT version FROM core_credencial_central WHERE usuario_id = {Bin(cajero.UsuarioId)}"));

        // CP-SYN-128 y mutación 5: la baja no pide repetir el segundo factor, cierra la sesión de emergencia abierta y deja bitácora con el usuario del portal.
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO core_sesion_emergencia (id, organizacion_id, empresa_id, sucursal_id, usuario_id, dispositivo_id, emergencia_id, resumen, creado_en, vence_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {Bin(OrganizacionA)}, {Bin(EmpresaA)}, {Bin(S1)}, {Bin(cajero.UsuarioId)}, UUID_TO_BIN(UUID()), {Bin(EmergenciaS1)}, "
            + "UNHEX(SHA2(UUID(), 256)), UTC_TIMESTAMP(3), DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 10 HOUR))");
        var baja = await gerente.Navegador.EnviarAsync("DELETE", $"{ruta}/{cajero.UsuarioId}");
        Assert.True(baja.Estado == HttpStatusCode.OK, $"{(int)baja.Estado}: {baja.Cuerpo}");
        Assert.Equal("baja", baja.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(0, await ContarAsync(c, $"SELECT COUNT(*) FROM core_sesion_emergencia WHERE usuario_id = {Bin(cajero.UsuarioId)} AND cerrada_en IS NULL"));
        Assert.Equal(1, await ContarAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_credencial_central' AND accion = 'baja' AND usuario_id = {Bin(gerente.UsuarioId)}"));

        // Baja repetida: 200 sin cambio ni otra bitácora. La lista la sigue mostrando, de baja.
        var otraVez = await gerente.Navegador.EnviarAsync("DELETE", $"{ruta}/{cajero.UsuarioId}");
        Assert.Equal((HttpStatusCode.OK, "baja"), (otraVez.Estado, otraVez.Cuerpo.GetProperty("estado").GetString()));
        Assert.Equal(1, await ContarAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_credencial_central' AND accion = 'baja'"));
        Assert.Equal("baja", Assert.Single((await gerente.Navegador.EnviarAsync("GET", ruta)).Cuerpo.GetProperty("elementos").EnumerateArray()).GetProperty("estado").GetString());

        // Repetido el segundo factor, el alta vuelve a funcionar.
        Assert.Equal(HttpStatusCode.OK, (await gerente.Navegador.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(gerente.Secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        var otraAlta = await gerente.Navegador.EnviarAsync("PUT", $"{ruta}/{cajero.UsuarioId}", new { contrasena = Credencial + " dos" });
        Assert.True(otraAlta.Estado == HttpStatusCode.OK, $"{(int)otraAlta.Estado}: {otraAlta.Cuerpo}");

        // Con el permiso también en S2, la credencial de S1 no se da de baja por la ruta de S2 (la sucursal de la ruta manda); sin sesión, 401.
        await AsignarAsync(c, gerente.UsuarioId, EmpresaA, "sucursal", S2, "syn.emergencia.activar");
        Assert.Equal("core.no_existe", Codigo(await gerente.Navegador.EnviarAsync("DELETE", $"/sucursales/{S2}/credenciales-emergencia/{cajero.UsuarioId}")));
        Assert.Equal(1, await ContarAsync(c, $"SELECT COUNT(*) FROM core_credencial_central WHERE usuario_id = {Bin(cajero.UsuarioId)} AND estado = 'activa'"));
        var anonimo = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.EnviarAsync("GET", ruta)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.EnviarAsync("DELETE", $"{ruta}/{cajero.UsuarioId}")).Estado);
    }
}

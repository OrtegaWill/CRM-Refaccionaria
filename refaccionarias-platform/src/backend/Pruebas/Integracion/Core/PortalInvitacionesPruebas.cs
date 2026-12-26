using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-804 (SPEC-SYN-003 §6 «Invitaciones», §8.5 y §8.6; BR-CORE-003): listar y cancelar las invitaciones de la organización de la sesión. Dos
/// organizaciones, permiso, sesión reciente, bitácora, idempotencia y la carrera entre aceptar y cancelar. Datos y llaves ficticios.
/// </summary>
public sealed class PortalInvitacionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000008040b1");
    private static readonly Guid InvitacionB = Guid.Parse("00000000-0000-7000-8000-0000008040b2");
    private static readonly Guid InvitacionVencida = Guid.Parse("00000000-0000-7000-8000-0000008040a3");

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string CodigoDeError((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static string Hora(DateTimeOffset h) => h.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private async Task<EscenarioCentral> CentralAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{OrganizacionB}'), 'Organización Ficticia', UTC_TIMESTAMP(3))");
        return c;
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra = true)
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
        var codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo })).Estado);
        return new Cuenta(n, usuario, secreto);
    }

    private static async Task<(Guid Id, string Codigo)> InvitarAsync(Cuenta quien, string correo)
    {
        var r = await quien.Navegador.EnviarAsync("POST", "/invitaciones", new { correo });
        Assert.Equal(HttpStatusCode.Created, r.Estado);
        return (Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!), r.Cuerpo.GetProperty("codigo").GetString()!);
    }

    private static Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta)> AceptarAsync(EscenarioCentral c, string codigo) =>
        new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Socia Ficticia", contrasena = Contrasena });

    private static Task<object?> BitacorasAsync(EscenarioCentral c, Guid id) =>
        c.EscalarAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_invitacion' AND accion = 'cancelar' AND entidad_id = UUID_TO_BIN('{id}')");

    [Fact(Timeout = 300_000)]
    public async Task IT804_1_lista_las_invitaciones_de_la_organizacion_con_su_estado_y_sin_codigo_ni_resumen()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var pendiente = await InvitarAsync(dueno, "pendiente@ficticia.invalid");
        var usada = await InvitarAsync(dueno, "usada@ficticia.invalid");
        Assert.Equal(HttpStatusCode.Created, (await AceptarAsync(c, usada.Codigo)).Estado);
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO core_invitacion (id, correo, organizacion_id, tipo, resumen_codigo, vence_en, creado_en) "
            + $"VALUES (UUID_TO_BIN('{InvitacionVencida}'), 'vencida@ficticia.invalid', UUID_TO_BIN('{OrganizacionA}'), 'organizacion', UNHEX(SHA2('vencida-804', 256)), '{Hora(c.Reloj.Ahora.AddHours(-1))}', '{Hora(c.Reloj.Ahora.AddDays(-3))}')");

        var lista = await dueno.Navegador.EnviarAsync("GET", "/invitaciones");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var datos = lista.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        string Estado(Guid id) => datos.Single(d => d.GetProperty("id").GetString() == id.ToString()).GetProperty("estado").GetString()!;
        Assert.Equal("pendiente", Estado(pendiente.Id));
        Assert.Equal("usada", Estado(usada.Id));
        Assert.Equal("vencida", Estado(InvitacionVencida));
        Assert.Equal(4, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(dueno.UsuarioId.ToString(), datos.Single(d => d.GetProperty("id").GetString() == pendiente.Id.ToString()).GetProperty("invitadoPor").GetString());
        var texto = lista.Cuerpo.GetRawText();
        Assert.DoesNotContain(pendiente.Codigo, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("resumen", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("codigo", texto, StringComparison.OrdinalIgnoreCase);

        var soloPendientes = await dueno.Navegador.EnviarAsync("GET", "/invitaciones?estado=pendiente");
        Assert.Equal([pendiente.Id.ToString()], soloPendientes.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString()).ToList());
        var raro = await dueno.Navegador.EnviarAsync("GET", "/invitaciones?estado=cualquiera");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, raro.Estado);
        Assert.Equal("core.datos_invalidos", CodigoDeError(raro));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT804_2_las_de_otra_organizacion_no_salen_y_su_DELETE_es_404()
    {
        await using var c = await CentralAsync();
        var a = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        _ = await InvitarAsync(a, "propia@ficticia.invalid");
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO core_invitacion (id, correo, organizacion_id, tipo, resumen_codigo, vence_en, creado_en) "
            + $"VALUES (UUID_TO_BIN('{InvitacionB}'), 'ajena@ficticia.invalid', UUID_TO_BIN('{OrganizacionB}'), 'organizacion', UNHEX(SHA2('ajena-804', 256)), '{Hora(c.Reloj.Ahora.AddDays(2))}', '{Hora(c.Reloj.Ahora)}')");

        var lista = await a.Navegador.EnviarAsync("GET", "/invitaciones");
        Assert.DoesNotContain(InvitacionB.ToString(), lista.Cuerpo.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("ajena@", lista.Cuerpo.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        var borrar = await a.Navegador.EnviarAsync("DELETE", "/invitaciones/" + InvitacionB);
        Assert.Equal(HttpStatusCode.NotFound, borrar.Estado);
        Assert.Equal("core.no_existe", CodigoDeError(borrar));
        Assert.Equal(HttpStatusCode.NotFound, (await a.Navegador.EnviarAsync("DELETE", "/invitaciones/" + Guid.CreateVersion7())).Estado);
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_invitacion WHERE id = UUID_TO_BIN('{InvitacionB}') AND vence_en > '{Hora(c.Reloj.Ahora)}'"));
        Assert.Equal(0L, await BitacorasAsync(c, InvitacionB));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT804_3_sin_core_usuario_administrar_403_en_GET_y_en_DELETE()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var invitada = await InvitarAsync(dueno, "pendiente@ficticia.invalid");
        var sin = await CuentaAsync(c, OrganizacionA, "sin.permiso@ficticia.invalid", administra: false);
        var lista = await sin.Navegador.EnviarAsync("GET", "/invitaciones");
        Assert.Equal(HttpStatusCode.Forbidden, lista.Estado);
        Assert.Equal("core.permiso.denegado", CodigoDeError(lista));
        var borrar = await sin.Navegador.EnviarAsync("DELETE", "/invitaciones/" + invitada.Id);
        Assert.Equal(HttpStatusCode.Forbidden, borrar.Estado);
        Assert.Equal("core.permiso.denegado", CodigoDeError(borrar));
        Assert.Equal(0L, await BitacorasAsync(c, invitada.Id));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_invitacion WHERE id = UUID_TO_BIN('{invitada.Id}') AND vence_en > '{Hora(c.Reloj.Ahora)}'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT804_4_cancelar_una_pendiente_204_bitacora_y_aceptar_despues_es_invitacion_no_valida()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var invitada = await InvitarAsync(dueno, "equivocado@ficticia.invalid");
        Assert.Equal(HttpStatusCode.NoContent, (await dueno.Navegador.EnviarAsync("DELETE", "/invitaciones/" + invitada.Id)).Estado);
        Assert.Equal(1L, await BitacorasAsync(c, invitada.Id));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'core_invitacion' AND accion = 'cancelar' AND entidad_id = UUID_TO_BIN('{invitada.Id}') AND usuario_id = UUID_TO_BIN('{dueno.UsuarioId}')"));
        var estado = (await dueno.Navegador.EnviarAsync("GET", "/invitaciones?estado=vencida")).Cuerpo.GetProperty("datos").EnumerateArray().Single().GetProperty("estado").GetString();
        Assert.Equal("vencida", estado);
        var aceptar = await AceptarAsync(c, invitada.Codigo);
        Assert.Equal("portal.invitacion.no_valida", CodigoDeError(aceptar));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_acceso_portal WHERE correo = 'equivocado@ficticia.invalid'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT804_5_cancelar_dos_veces_204_y_una_sola_bitacora()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var invitada = await InvitarAsync(dueno, "equivocado@ficticia.invalid");
        Assert.Equal(HttpStatusCode.NoContent, (await dueno.Navegador.EnviarAsync("DELETE", "/invitaciones/" + invitada.Id)).Estado);
        Assert.Equal(HttpStatusCode.NoContent, (await dueno.Navegador.EnviarAsync("DELETE", "/invitaciones/" + invitada.Id)).Estado);
        Assert.Equal(1L, await BitacorasAsync(c, invitada.Id));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT804_6_cancelar_una_usada_409_invitacion_usada()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var invitada = await InvitarAsync(dueno, "socia@ficticia.invalid");
        Assert.Equal(HttpStatusCode.Created, (await AceptarAsync(c, invitada.Codigo)).Estado);
        var r = await dueno.Navegador.EnviarAsync("DELETE", "/invitaciones/" + invitada.Id);
        Assert.Equal(HttpStatusCode.Conflict, r.Estado);
        Assert.Equal("portal.invitacion.usada", CodigoDeError(r));
        Assert.Equal(0L, await BitacorasAsync(c, invitada.Id));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_invitacion WHERE id = UUID_TO_BIN('{invitada.Id}') AND usada_en IS NOT NULL AND vence_en > '{Hora(c.Reloj.Ahora)}'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT804_7_DELETE_sin_segundo_factor_reciente_responde_portal_sesion_confirmar()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var invitada = await InvitarAsync(dueno, "equivocado@ficticia.invalid");
        c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var r = await dueno.Navegador.EnviarAsync("DELETE", "/invitaciones/" + invitada.Id);
        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
        Assert.Equal("portal.sesion.confirmar", CodigoDeError(r));
        Assert.Equal(0L, await BitacorasAsync(c, invitada.Id));
        Assert.Equal(HttpStatusCode.OK, (await dueno.Navegador.EnviarAsync("GET", "/invitaciones")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT804_8_aceptar_y_cancelar_a_la_vez_dejan_o_usada_o_cancelada_nunca_las_dos()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        for (var i = 0; i < 6; i++)
        {
            var invitada = await InvitarAsync(dueno, $"carrera{i}@ficticia.invalid");
            var aceptar = AceptarAsync(c, invitada.Codigo);
            var cancelar = dueno.Navegador.EnviarAsync("DELETE", "/invitaciones/" + invitada.Id);
            _ = await Task.WhenAll(aceptar, cancelar);
            var (estadoAceptar, _, _) = await aceptar;
            var (estadoCancelar, cuerpoCancelar, _) = await cancelar;
            var usada = (long)(await c.EscalarAsync($"SELECT COUNT(*) FROM core_invitacion WHERE id = UUID_TO_BIN('{invitada.Id}') AND usada_en IS NOT NULL"))!;
            if (estadoAceptar == HttpStatusCode.Created)
            {
                Assert.Equal(HttpStatusCode.Conflict, estadoCancelar);
                Assert.Equal("portal.invitacion.usada", cuerpoCancelar.GetProperty("codigo").GetString());
                Assert.Equal(1L, usada);
                Assert.Equal(0L, await BitacorasAsync(c, invitada.Id));
            }
            else
            {
                Assert.Equal(HttpStatusCode.NoContent, estadoCancelar);
                Assert.Equal(HttpStatusCode.NotFound, estadoAceptar);
                Assert.Equal(0L, usada);
                Assert.Equal(1L, await BitacorasAsync(c, invitada.Id));
                Assert.Equal(0L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_acceso_portal WHERE correo = 'carrera{i}@ficticia.invalid'"));
            }
        }
    }

    /// <summary>
    /// IT-917: otra conexión retiene la fila con <c>FOR UPDATE</c>, se lanza el DELETE, se espera (sin dormir a ciegas) a que la base lo muestre en <c>LOCK WAIT</c> y se
    /// corre <paramref name="mientrasEspera"/> sobre la conexión que retiene; al confirmar, el DELETE sigue y ve el estado ya confirmado.
    /// </summary>
    private static async Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)> BorrarConFilaRetenidaAsync(
        EscenarioCentral c, Cuenta quien, Guid id, Func<MySqlConnection, MySqlTransaction, Task> mientrasEspera)
    {
        await using var retiene = new MySqlConnection(c.Cadena);
        await retiene.OpenAsync();
        await using var transaccion = await retiene.BeginTransactionAsync();
        await using (var bloqueo = new MySqlCommand($"SELECT id FROM core_invitacion WHERE id = UUID_TO_BIN('{id}') FOR UPDATE", retiene, transaccion))
        {
            Assert.NotNull(await bloqueo.ExecuteScalarAsync());
        }

        var borrar = Task.Run(() => quien.Navegador.EnviarAsync("DELETE", "/invitaciones/" + id));
        var deadline = DateTime.UtcNow.AddSeconds(30);
        var esperando = false;
        while (DateTime.UtcNow < deadline && !esperando)
        {
            // innodb_trx no muestra la espera de las conexiones de la aplicación: se mira la lista de procesos (consulta de la fila retenida que lleva un segundo o más).
            esperando = Convert.ToInt64(
                await c.EscalarAsync(
                    "SELECT COUNT(*) FROM information_schema.processlist p WHERE p.db = DATABASE() AND p.id <> CONNECTION_ID() AND p.command = 'Query' AND p.time >= 1 "
                    + "AND p.info LIKE '%core_invitacion%FOR UPDATE%'"),
                CultureInfo.InvariantCulture) > 0;
            if (!esperando && borrar.IsCompleted)
            {
                break;
            }

            if (!esperando)
            {
                await Task.Yield();
            }
        }

        var llegoAEsperar = esperando;
        await mientrasEspera(retiene, transaccion);
        await transaccion.CommitAsync();
        var respuesta = await borrar;
        Assert.True(llegoAEsperar, $"IT-917: el DELETE debía esperar el bloqueo de la fila (FOR UPDATE) y no esperó: {(int)respuesta.Estado} {respuesta.Cuerpo}.");
        return respuesta;
    }

    [Fact(Timeout = 300_000)]
    public async Task IT917_1_el_DELETE_espera_la_fila_retenida_y_al_soltarla_ve_la_aceptacion_ya_confirmada_409_sin_bitacora()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var invitada = await InvitarAsync(dueno, "carrera@ficticia.invalid");
        var r = await BorrarConFilaRetenidaAsync(c, dueno, invitada.Id, async (conexion, transaccion) =>
        {
            await using var aceptar = new MySqlCommand(
                $"UPDATE core_invitacion SET usada_en = '{Hora(c.Reloj.Ahora)}', version = version + 1 WHERE id = UUID_TO_BIN('{invitada.Id}')", conexion, transaccion);
            Assert.Equal(1, await aceptar.ExecuteNonQueryAsync());
        });
        Assert.Equal(HttpStatusCode.Conflict, r.Estado);
        Assert.Equal("portal.invitacion.usada", CodigoDeError(r));
        Assert.Equal(0L, await BitacorasAsync(c, invitada.Id));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_invitacion WHERE id = UUID_TO_BIN('{invitada.Id}') AND usada_en IS NOT NULL AND version = 2"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT917_2_el_DELETE_que_espera_una_cancelacion_ya_confirmada_responde_204_sin_segunda_bitacora()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var invitada = await InvitarAsync(dueno, "carrera@ficticia.invalid");
        var r = await BorrarConFilaRetenidaAsync(c, dueno, invitada.Id, async (conexion, transaccion) =>
        {
            await using var cancelar = new MySqlCommand(
                $"UPDATE core_invitacion SET vence_en = '{Hora(c.Reloj.Ahora)}', version = version + 1 WHERE id = UUID_TO_BIN('{invitada.Id}')", conexion, transaccion);
            Assert.Equal(1, await cancelar.ExecuteNonQueryAsync());
        });
        Assert.Equal(HttpStatusCode.NoContent, r.Estado);
        Assert.Equal(0L, await BitacorasAsync(c, invitada.Id));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_invitacion WHERE id = UUID_TO_BIN('{invitada.Id}') AND version = 2"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT917_3_si_el_UPDATE_no_cambia_ninguna_fila_no_hay_bitacora_ni_cambio_y_responde_el_estado_real()
    {
        await using var c = await CentralAsync();
        var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var invitada = await InvitarAsync(dueno, "vencio.esperando@ficticia.invalid");
        var antes = await c.EscalarAsync($"SELECT vence_en FROM core_invitacion WHERE id = UUID_TO_BIN('{invitada.Id}')");

        // La invitación vence mientras el DELETE espera la fila: el reloj pasa de su vencimiento y el UPDATE (con la hora de ese momento) no encuentra la fila pendiente.
        var r = await BorrarConFilaRetenidaAsync(c, dueno, invitada.Id, (_, _) =>
        {
            c.Reloj.Avanzar(TimeSpan.FromDays(400));
            return Task.CompletedTask;
        });
        Assert.Equal(HttpStatusCode.NoContent, r.Estado);
        Assert.Equal(0L, await BitacorasAsync(c, invitada.Id));
        Assert.Equal(antes, await c.EscalarAsync($"SELECT vence_en FROM core_invitacion WHERE id = UUID_TO_BIN('{invitada.Id}')"));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM core_invitacion WHERE id = UUID_TO_BIN('{invitada.Id}') AND version = 1"));
    }
}

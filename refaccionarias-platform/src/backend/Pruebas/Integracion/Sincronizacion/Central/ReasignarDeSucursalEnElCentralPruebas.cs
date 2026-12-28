using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-858 parte 2 (SPEC-SYN-001 §6.6; ADR-018 punto 12; DEC-338): <c>POST /pcs/{id}/reasignar-sucursal</c> en el central. Suspendida, con huella y origen al
/// corriente: 202 con <c>moverPc</c> al origen y autorización registrada (quién, destino, motivo, hora); cada condición que falta, su código y ninguna orden;
/// lo ajeno, 404 <c>core.no_existe</c>; sin el permiso, 403. El destino recibe <c>recibirPc</c> (id nuevo, misma huella) solo cuando el origen contesta
/// <c>ejecutada</c>. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ReasignarDeSucursalEnElCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Motivo = "Se muda al mostrador de la sucursal dos";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid SucursalDeOtraEmpresa = Guid.Parse("00000000-0000-7000-8000-0000008580e9");
    private static readonly Guid S3 = Guid.Parse("00000000-0000-7000-8000-0000008580e3");

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc1, PcDePrueba pc2, NavegadorDePortal dueno, string huella) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc1 { get; } = pc1;

        public PcDePrueba Pc2 { get; } = pc2;

        public NavegadorDePortal Dueno { get; } = dueno;

        public string Huella { get; } = huella;

        public EscenarioCentral C => E.Central;

        public async ValueTask DisposeAsync()
        {
            Pc1.Dispose();
            Pc2.Dispose();
            await E.DisposeAsync();
        }
    }

    private static string Bin(object id) => $"UUID_TO_BIN('{id}')";

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    /// <summary>
    /// S1 enlazada con PC1 y PC2 en la copia del central; en la copia, PC1 suspendida con huella y PC2 activa con huella. S2 (misma empresa) con enlace activo y
    /// una sucursal de otra empresa con enlace activo. S1 al corriente. La cuenta del dueño de la organización.
    /// </summary>
    private async Task<Montaje> MontarAsync(Action<IServiceCollection>? serviciosCentral = null)
    {
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" }, EscenarioCaja.Ajustes,
            serviciosCentral: serviciosCentral);
        var token = await e.Sucursal.AdministradorAsync();
        var pc1 = await e.Sucursal.NuevaPcActivaAsync(token, "equipo-858a");
        var pc2 = await e.Sucursal.NuevaPcActivaAsync(token, "equipo-858b");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        var huella = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _ = await e.Central.EjecutarSqlAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{huella}'), estado = 'suspendida' WHERE id = {Bin(pc1.Id)}");
        _ = await e.Central.EjecutarSqlAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}') WHERE id = {Bin(pc2.Id)}");
        _ = await e.Central.EjecutarSqlAsync(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(SucursalDeOtraEmpresa)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, 'X9', 'Sucursal Ajena', UTC_TIMESTAMP(3))");
        _ = await e.Central.EjecutarSqlAsync(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(S3)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'X3', 'Sucursal Tres', UTC_TIMESTAMP(3))");
        foreach (var (sucursal, empresa) in new[] { (S2, EscenarioDeSesion.EmpresaId), (S3, EscenarioDeSesion.EmpresaId), (SucursalDeOtraEmpresa, EscenarioDeSesion.OtraEmpresaId) })
        {
            _ = await e.Central.EjecutarSqlAsync(
                "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, clave_publica, huella_clave, creado_en, actualizado_en) VALUES "
                + $"({Bin(Guid.CreateVersion7())}, {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(empresa)}, {Bin(sucursal)}, 'activo', 'nueva', 'clave-ficticia', "
                + $"UNHEX('{Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}'), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        }

        await AlCorrienteAsync(e.Central, pendientes: 0);
        return new Montaje(e, pc1, pc2, await CuentaAsync(e.Central, "dueno.858@ficticia.invalid"), huella);
    }

    private static Task AlCorrienteAsync(EscenarioCentral c, int pendientes) =>
        c.EjecutarSqlAsync(
            "INSERT INTO syn_estado_sucursal (sucursal_id, empresa_id, pendientes, secuencia_actual, actualizado_en) "
            + $"VALUES ({Bin(S1)}, {Bin(EscenarioDeSesion.EmpresaId)}, {pendientes}, 0, UTC_TIMESTAMP(3)) "
            + $"ON DUPLICATE KEY UPDATE pendientes = {pendientes}, secuencia_actual = aplicado_hasta");

    private static async Task<NavegadorDePortal> CuentaAsync(EscenarioCentral c, string correo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    /// <summary>Persona de la empresa con un rol de empresa y solo los permisos dados, ya con sesión y segundo factor.</summary>
    private static Task<NavegadorDePortal> PersonaConPermisosAsync(EscenarioCentral c, string correo, params string[] permisos) =>
        PersonaConAlcanceAsync(c, correo, "empresa", EscenarioDeSesion.EmpresaId, permisos);

    private static async Task<NavegadorDePortal> PersonaConAlcanceAsync(EscenarioCentral c, string correo, string tipoAlcance, Guid alcanceId, params string[] permisos)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
        _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, '{tipoAlcance}', {Bin(alcanceId)}, UTC_TIMESTAMP(3))");
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    private static Task<long> OrdenesAsync(Montaje m, string tipo) => m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE tipo = '{tipo}' AND estado = 'pendiente'");

    private static Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)> ReasignarAsync(
        NavegadorDePortal n, Guid pc, object? destino, string? motivo = Motivo) =>
        n.EnviarAsync("POST", $"/pcs/{pc}/reasignar-sucursal", new { sucursalDestinoId = destino, motivo });

    private static async Task ResultadoAsync(Montaje m, Guid ordenId, string estado, string? detalle)
    {
        await using var alcance = m.C.Servicios.CreateAsyncScope();
        var identidad = new IdentidadDelEnlace(m.E.EnlaceId, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, S1, 1);
        var r = await alcance.ServiceProvider.GetRequiredService<RecibirResultadoDeOrden>().EjecutarAsync(identidad, ordenId, new ResultadoDeOrden(estado, detalle), CancellationToken.None);
        Assert.Null(r.Rechazo);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT858_5_suspendida_con_huella_y_al_corriente_emite_moverPc_con_autorizacion_y_el_destino_recibe_la_PC_solo_al_confirmar_el_origen()
    {
        await using var m = await MontarAsync();

        var r = await ReasignarAsync(m.Dueno, m.Pc1.Id, S2);

        Assert.True(r.Estado == HttpStatusCode.Accepted, $"{(int)r.Estado} {r.Cuerpo}");
        Assert.Equal("moverPc", r.Cuerpo.GetProperty("tipo").GetString());
        var orden = Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!);
        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(orden)} AND tipo = 'moverPc' AND sucursal_id = {Bin(S1)} AND estado = 'pendiente' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.sucursalDestinoId')) = '{S2}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = '{m.Pc1.Id}'"));

        // Autorización registrada (BR-CORE-004): quién, origen, destino, motivo y hora, en la misma transacción.
        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'reasignar_sucursal' AND entidad_id = {Bin(m.Pc1.Id)} AND usuario_id IS NOT NULL "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.motivo')) = '{Motivo}' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.sucursalDestinoId')) = '{S2}' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.ordenId')) = '{orden}'"));

        // Idempotencia: la misma petición devuelve la misma orden, sin otra bitácora.
        var otra = await ReasignarAsync(m.Dueno, m.Pc1.Id, S2);
        Assert.Equal(HttpStatusCode.Accepted, otra.Estado);
        Assert.Equal(orden.ToString(), otra.Cuerpo.GetProperty("id").GetString());
        Assert.Equal(1, await OrdenesAsync(m, "moverPc"));
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'reasignar_sucursal'"));

        // El destino no recibe nada antes de que el origen confirme.
        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'recibirPc'"));

        await ResultadoAsync(m, orden, "ejecutada", "software");

        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_orden WHERE tipo = 'recibirPc' AND sucursal_id = {Bin(S2)} AND estado = 'pendiente' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) <> '{m.Pc1.Id}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.resumen')) = '{m.Huella}' "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.proteccion')) = 'software' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.nombre')) = 'equipo-858a' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.reasignadaDesde.dispositivoId')) = '{m.Pc1.Id}'"));
        Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Pc1.Id)} AND estado = 'revocada'"));
        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'reasignar_sucursal_confirmada' AND entidad_id = {Bin(m.Pc1.Id)} "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.sucursalOrigenId')) = '{S1}' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.motivo')) = '{Motivo}'"));

        // El portal no ve la huella en el cuerpo de la orden del destino.
        var ordenes = await m.Dueno.EnviarAsync("GET", "/ordenes");
        Assert.DoesNotContain(m.Huella, ordenes.Cuerpo.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT858_6_el_origen_rechaza_moverPc_y_el_destino_no_recibe_nada()
    {
        await using var m = await MontarAsync();
        var r = await ReasignarAsync(m.Dueno, m.Pc1.Id, S2);
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);

        await ResultadoAsync(m, Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!), "rechazada", "syn.pc.reasignacion.turno_abierto");

        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'recibirPc'"));
        Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Pc1.Id)} AND estado = 'suspendida'"));
        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion IN ('reasignar_sucursal_confirmada', 'reasignar_sucursal_detenida')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT858_7_cada_condicion_que_falta_responde_su_codigo_sin_orden_lo_ajeno_404_uniforme_y_sin_permiso_403()
    {
        await using var m = await MontarAsync();

        async Task NoEmiteAsync(Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)> peticion, HttpStatusCode estado, string codigo)
        {
            var r = await peticion;
            Assert.True(r.Estado == estado && Codigo(r) == codigo, $"{(int)r.Estado} {r.Cuerpo}");
            Assert.Equal(0, await OrdenesAsync(m, "moverPc"));
        }

        // No suspendida.
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc2.Id, S2), HttpStatusCode.Conflict, "syn.dispositivo.transicion_invalida");

        // Suspendida sin huella (método anterior).
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET huella = NULL, estado = 'suspendida' WHERE id = {Bin(m.Pc2.Id)}");
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc2.Id, S2), HttpStatusCode.Conflict, "syn.dispositivo.transicion_invalida");

        // Origen sin estar al corriente: envíos pendientes, secuencia sin aplicar o cambios del central sin confirmar.
        await AlCorrienteAsync(m.C, pendientes: 3);
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc1.Id, S2), HttpStatusCode.Conflict, "syn.pc.reasignacion.sucursal_no_al_corriente");
        await AlCorrienteAsync(m.C, pendientes: 0);
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET secuencia_actual = aplicado_hasta + 1 WHERE sucursal_id = {Bin(S1)}");
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc1.Id, S2), HttpStatusCode.Conflict, "syn.pc.reasignacion.sucursal_no_al_corriente");
        await AlCorrienteAsync(m.C, pendientes: 0);
        _ = await m.C.EjecutarSqlAsync($"INSERT INTO syn_cambio_contador (sucursal_id, ultimo) VALUES ({Bin(S1)}, 7) ON DUPLICATE KEY UPDATE ultimo = 7");
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc1.Id, S2), HttpStatusCode.Conflict, "syn.pc.reasignacion.sucursal_no_al_corriente");
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET cambios_confirmados_hasta = 7 WHERE sucursal_id = {Bin(S1)}");

        // Motivo obligatorio y destino distinto del origen.
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc1.Id, S2, motivo: "   "), HttpStatusCode.UnprocessableEntity, "syn.datos_invalidos");
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc1.Id, S1), HttpStatusCode.UnprocessableEntity, "syn.datos_invalidos");

        // Lo ajeno (BR-CORE-001, BR-CORE-002): destino de otra empresa, sucursal que no existe y PC que no existe, el mismo 404.
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc1.Id, SucursalDeOtraEmpresa), HttpStatusCode.NotFound, "core.no_existe");
        await NoEmiteAsync(ReasignarAsync(m.Dueno, m.Pc1.Id, Guid.Parse("00000000-0000-7000-8000-0000008580ff")), HttpStatusCode.NotFound, "core.no_existe");
        await NoEmiteAsync(ReasignarAsync(m.Dueno, Guid.Parse("00000000-0000-7000-8000-0000008580fe"), S2), HttpStatusCode.NotFound, "core.no_existe");

        // Sin syn.dispositivo.administrar (BR-CORE-003): 403, sin orden.
        var sin = await PersonaConPermisosAsync(m.C, "consultor.858@ficticia.invalid", "syn.estado.consultar");
        await NoEmiteAsync(ReasignarAsync(sin, m.Pc1.Id, S2), HttpStatusCode.Forbidden, "core.permiso.denegado");

        // Control positivo: con todo en orden, se emite.
        var r = await ReasignarAsync(m.Dueno, m.Pc1.Id, S2);
        Assert.True(r.Estado == HttpStatusCode.Accepted, $"{(int)r.Estado} {r.Cuerpo}");
        Assert.Equal(1, await OrdenesAsync(m, "moverPc"));
    }

    /// <summary>La petición del portal con <c>Idempotency-Key</c> (el navegador de prueba no la manda): misma cookie y marca, vía el <see cref="TestServer"/>.</summary>
    private static async Task<(HttpStatusCode Estado, JsonElement Cuerpo)> ConClaveAsync(Montaje m, Guid pc, Guid destino, string clave)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { sucursalDestinoId = destino, motivo = Motivo });
        var servidor = (TestServer)m.C.Servicios.GetRequiredService<IServer>();
        var contexto = await servidor.SendAsync(c =>
        {
            c.Request.Method = "POST";
            c.Request.Scheme = "https";
            c.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            c.Request.Path = $"/api/v1/portal/pcs/{pc}/reasignar-sucursal";
            c.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.10");
            c.Request.Headers.UserAgent = "NavegadorFicticio/1.0";
            c.Request.Headers.Cookie = "__Host-portal=" + m.Dueno.Cookie;
            c.Request.Headers["X-Marca-Portal"] = m.Dueno.Marca;
            c.Request.Headers["Idempotency-Key"] = clave;
            c.Request.ContentType = "application/json";
            c.Request.ContentLength = bytes.Length;
            c.Request.Body = new MemoryStream(bytes);
        });
        using var lector = new StreamReader(contexto.Response.Body);
        var texto = await lector.ReadToEndAsync();
        return ((HttpStatusCode)contexto.Response.StatusCode, texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default);
    }

    /// <summary>Cuenta y suma de cada tabla del central salvo <c>core_idempotencia</c>: una respuesta 404 no deja nada escrito (BR-CORE-001, BR-CORE-002).</summary>
    private static async Task<Dictionary<string, long>> FotoAsync(EscenarioCentral c)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnector.MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlConnector.MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlConnector.MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlConnector.MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    private static void SinCambios(Dictionary<string, long> antes, Dictionary<string, long> despues, string caso)
    {
        var distintas = antes.Where(p => !despues.TryGetValue(p.Key, out var v) || v != p.Value).Select(p => p.Key).ToList();
        Assert.True(distintas.Count == 0, $"{caso}: el 404 escribió en {string.Join(", ", distintas)}");
    }

    [Fact(Timeout = 300_000)]
    public async Task IT858_8_antes_de_emitir_comprueba_nombre_en_el_destino_tipo_PC_y_lugar_en_la_licencia_y_si_falla_no_emite_nada()
    {
        var licencia = new LicenciaDePrueba();
        await using var m = await MontarAsync();

        async Task NoEmiteAsync(HttpStatusCode estado, string codigo)
        {
            if (licencia.Llena)
            {
                // El central registra ILicencias después de los servicios de la prueba: el caso de uso, con la licencia de prueba.
                await using var alcance = m.C.Servicios.CreateAsyncScope();
                var p = alcance.ServiceProvider;
                var directo = await new ReasignarPcDeSucursal(
                    p.GetRequiredService<Plataforma.Compartido.Datos.IConexionOperacion>(), p.GetRequiredService<EmitirOrden>(), p.GetRequiredService<Plataforma.Compartido.IReloj>(),
                    p.GetRequiredService<NombresDePc>(), new LicenciasDePrueba(licencia)).EjecutarAsync(EscenarioCentral.Sesion, S1, m.Pc1.Id, S2, Motivo, null, CancellationToken.None);
                Assert.True(!directo.EsCorrecto && directo.Error!.Codigo == codigo, directo.EsCorrecto ? "emitió" : directo.Error!.Codigo);
            }
            else
            {
                var r = await ReasignarAsync(m.Dueno, m.Pc1.Id, S2);
                Assert.True(r.Estado == estado && Codigo(r) == codigo, $"{(int)r.Estado} {r.Cuerpo}");
            }

            Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo IN ('moverPc', 'recibirPc')"));
            Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion LIKE 'reasignar_sucursal%'"));
            Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Pc1.Id)} AND estado = 'suspendida'"));
        }

        // Nombre ya usado en el destino por una PC no revocada (la copia del central).
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET sucursal_id = {Bin(S2)}, nombre = 'equipo-858a' WHERE id = {Bin(m.Pc2.Id)}");
        await NoEmiteAsync(HttpStatusCode.UnprocessableEntity, "syn.dispositivo.nombre_repetido");

        // Revocada, deja libre el nombre; un teléfono no es una PC.
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(m.Pc2.Id)}");
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET tipo = 'movil' WHERE id = {Bin(m.Pc1.Id)}");
        await NoEmiteAsync(HttpStatusCode.UnprocessableEntity, "syn.dispositivo.tipo_no_valido");
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET tipo = 'caja' WHERE id = {Bin(m.Pc1.Id)}");

        // Sin lugar en la licencia del destino (se pide para la sucursal destino, no para el origen).
        licencia.Llena = true;
        await NoEmiteAsync(HttpStatusCode.UnprocessableEntity, "core.licencia.tope_alcanzado");
        Assert.Contains(licencia.Lugares, l => l.SucursalId == S2 && l.EmpresaId == EscenarioDeSesion.EmpresaId);
        Assert.DoesNotContain(licencia.Lugares, l => l.SucursalId == S1);

        // Control positivo.
        licencia.Llena = false;
        var ok = await ReasignarAsync(m.Dueno, m.Pc1.Id, S2);
        Assert.True(ok.Estado == HttpStatusCode.Accepted, $"{(int)ok.Estado} {ok.Cuerpo}");
    }

    [Fact(Timeout = 300_000)]
    public async Task IT858_9_ejecutada_tardia_sobre_moverPc_vencida_la_deja_detenida_sin_recibirPc_y_responde_igual_al_repetirse()
    {
        await using var m = await MontarAsync();
        var r = await ReasignarAsync(m.Dueno, m.Pc1.Id, S2);
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var orden = Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!);
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_orden SET estado = 'vencida', resuelta_en = UTC_TIMESTAMP(3) WHERE id = {Bin(orden)}");

        // Sin 409: ResultadoAsync exige que no haya rechazo. Dos veces: la segunda no deja otra bitácora.
        await ResultadoAsync(m, orden, "ejecutada", "software");
        await ResultadoAsync(m, orden, "ejecutada", "software");

        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'recibirPc'"));
        Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(orden)} AND estado = 'ejecutada' AND detalle = 'detenida: resultado tardío'"));
        Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(m.Pc1.Id)} AND estado = 'revocada'"));
        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'reasignar_sucursal_detenida' AND entidad_id = {Bin(m.Pc1.Id)} "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.motivo')) = 'resultado tardío'"));
        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'reasignar_sucursal_confirmada'"));

        // Otro resultado distinto sobre la orden detenida sigue siendo 409.
        await using var alcance = m.C.Servicios.CreateAsyncScope();
        var identidad = new IdentidadDelEnlace(m.E.EnlaceId, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, S1, 1);
        var otro = await alcance.ServiceProvider.GetRequiredService<RecibirResultadoDeOrden>().EjecutarAsync(identidad, orden, new ResultadoDeOrden("rechazada", "x"), CancellationToken.None);
        Assert.NotNull(otro.Rechazo);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT858_10_lo_de_otra_empresa_y_lo_de_otra_sucursal_responden_404_sin_escribir_nada()
    {
        await using var m = await MontarAsync();

        async Task NoExisteAsync(NavegadorDePortal n, Guid pc, Guid destino, string caso)
        {
            var antes = await FotoAsync(m.C);
            var r = await ReasignarAsync(n, pc, destino);
            Assert.True(r.Estado == HttpStatusCode.NotFound && Codigo(r) == "core.no_existe", $"{caso}: {(int)r.Estado} {r.Cuerpo}");
            SinCambios(antes, await FotoAsync(m.C), caso);
        }

        // Otra empresa: el destino es de otra empresa; la PC es de otra empresa.
        await NoExisteAsync(m.Dueno, m.Pc1.Id, SucursalDeOtraEmpresa, "destino de otra empresa");
        _ = await m.C.EjecutarSqlAsync(
            $"UPDATE syn_dispositivo SET empresa_id = {Bin(EscenarioDeSesion.OtraEmpresaId)}, sucursal_id = {Bin(SucursalDeOtraEmpresa)}, estado = 'suspendida' WHERE id = {Bin(m.Pc2.Id)}");
        await NoExisteAsync(m.Dueno, m.Pc2.Id, S2, "PC de otra empresa");

        // Otra sucursal (BR-CORE-002): la sucursal de la PC sale de la copia, no del cliente; un destino de la empresa cuyo enlace está revocado no existe.
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_sucursal_enlace SET estado = 'revocado' WHERE sucursal_id = {Bin(S3)}");
        await NoExisteAsync(m.Dueno, m.Pc1.Id, S3, "destino con el enlace revocado");

        // Quien solo administra S1 (alcance de sucursal): el permiso es de empresa (DEC-099), 403 y sin escribir nada.
        var deS1 = await PersonaConAlcanceAsync(m.C, "s1.858@ficticia.invalid", "sucursal", S1, "syn.dispositivo.administrar");
        var antes = await FotoAsync(m.C);
        var r = await ReasignarAsync(deS1, m.Pc1.Id, S2);
        Assert.True(r.Estado == HttpStatusCode.Forbidden, $"alcance de sucursal: {(int)r.Estado} {r.Cuerpo}");
        SinCambios(antes, await FotoAsync(m.C), "alcance de sucursal");
    }

    [Fact(Timeout = 300_000)]
    public async Task IT858_11_la_misma_Idempotency_Key_devuelve_la_misma_orden_aun_resuelta_y_otra_clave_la_pendiente()
    {
        await using var m = await MontarAsync();
        var clave = Guid.CreateVersion7().ToString();

        var r = await ConClaveAsync(m, m.Pc1.Id, S2, clave);
        Assert.True(r.Estado == HttpStatusCode.Accepted, $"{(int)r.Estado} {r.Cuerpo}");
        var orden = r.Cuerpo.GetProperty("id").GetString();

        // Otra clave con la orden pendiente del mismo destino: la pendiente, como sin clave.
        var otra = await ConClaveAsync(m, m.Pc1.Id, S2, Guid.CreateVersion7().ToString());
        Assert.Equal(orden, otra.Cuerpo.GetProperty("id").GetString());

        // Resuelta (la PC ya está revocada en la copia): la misma clave devuelve la misma orden con su estado; sin clave, la regla.
        await ResultadoAsync(m, Guid.Parse(orden!), "ejecutada", "software");
        var repetida = await ConClaveAsync(m, m.Pc1.Id, S2, clave);
        Assert.True(repetida.Estado == HttpStatusCode.Accepted, $"{(int)repetida.Estado} {repetida.Cuerpo}");
        Assert.Equal(orden, repetida.Cuerpo.GetProperty("id").GetString());
        Assert.Equal("ejecutada", repetida.Cuerpo.GetProperty("estado").GetString());
        var sinClave = await ReasignarAsync(m.Dueno, m.Pc1.Id, S2);
        Assert.Equal("syn.dispositivo.transicion_invalida", Codigo(sinClave));
        var nueva = await ConClaveAsync(m, m.Pc1.Id, S2, Guid.CreateVersion7().ToString());
        Assert.True(nueva.Estado == HttpStatusCode.Conflict, $"Otra clave no devuelve la orden resuelta: {(int)nueva.Estado} {nueva.Cuerpo}");
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'moverPc'"));
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'reasignar_sucursal'"));

        // La misma clave con otro destino, o una clave que no es UUID: 422.
        var otroDestino = await ConClaveAsync(m, m.Pc1.Id, S3, clave);
        Assert.True(otroDestino.Estado == HttpStatusCode.UnprocessableEntity && otroDestino.Cuerpo.GetProperty("codigo").GetString() == "syn.datos_invalidos", $"{(int)otroDestino.Estado} {otroDestino.Cuerpo}");
        var malformada = await ConClaveAsync(m, m.Pc1.Id, S2, "no-es-uuid");
        Assert.True(malformada.Estado == HttpStatusCode.UnprocessableEntity, $"{(int)malformada.Estado} {malformada.Cuerpo}");
    }

    [Fact(Timeout = 300_000)]
    public async Task IT858_12_dos_peticiones_a_la_vez_dejan_una_sola_orden_efectiva()
    {
        await using var m = await MontarAsync();

        var a = Task.Run(() => ReasignarAsync(m.Dueno, m.Pc1.Id, S2));
        var b = Task.Run(() => ReasignarAsync(m.Dueno, m.Pc1.Id, S2));
        var respuestas = await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(120));

        Assert.All(respuestas, x => Assert.True(x.Estado == HttpStatusCode.Accepted, $"{(int)x.Estado} {x.Cuerpo}"));
        Assert.Equal(respuestas[0].Cuerpo.GetProperty("id").GetString(), respuestas[1].Cuerpo.GetProperty("id").GetString());
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'moverPc'"));
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'reasignar_sucursal'"));
    }
}

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-692 (SPEC-SYN-002 §10, SPEC-SYN-003 §6): <c>POST /pcs/{id}/renombrar</c> de punta a punta (portal → latido → sucursal → evento → copia).
/// Cubre las mutaciones 1 a 6 de la ficha. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class RenombrarPcDesdeElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid Solicitante = Guid.Parse("00000000-0000-7000-8000-0000006920c1");

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc, PcDePrueba otra, NavegadorDePortal portal, string token) : IAsyncDisposable
    {
        public string Token { get; } = token;

        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc { get; } = pc;

        public PcDePrueba Otra { get; } = otra;

        public NavegadorDePortal A { get; } = portal;

        public EscenarioCentral C => E.Central;

        public async ValueTask DisposeAsync()
        {
            Pc.Dispose();
            Otra.Dispose();
            await E.DisposeAsync();
        }
    }

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private async Task<Montaje> MontarAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-692");
        var otra = await e.Sucursal.NuevaPcActivaAsync(token, "caja-692-b");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        return new Montaje(e, pc, otra, await PortalAsync(e.Central, "dueno.692@ficticia.invalid"), token);
    }

    private static async Task<NavegadorDePortal> PortalAsync(EscenarioCentral c, string correo)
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

    /// <summary>Persona de la empresa con un rol de empresa y solo los permisos dados (sin administrar la organización), ya con sesión y segundo factor (IT-712).</summary>
    private static async Task<NavegadorDePortal> PersonaConPermisosAsync(EscenarioCentral c, string correo, params string[] permisos)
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
        Assert.Equal((long)permisos.Length, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = {Bin(rol)}"));
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'empresa', {Bin(EscenarioDeSesion.EmpresaId)}, UTC_TIMESTAMP(3))");
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    private static Task<long> BitacorasDeOrdenAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden'");

    /// <summary>Latido (entrega), ejecución e informe en la sucursal, envío del evento de la PC y aplicación en el central.</summary>
    private static async Task SincronizarAsync(Montaje m)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.LatidoAsync());
        _ = await m.E.EnAlcanceAsync(p => p.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);
    }

    private static async Task<string> NombreEnCentralAsync(Montaje m, PcDePrueba pc) => (string)(await m.C.EscalarAsync($"SELECT nombre FROM syn_dispositivo WHERE id = {Bin(pc.Id)}"))!;

    private static Task<string> NombreEnSucursalAsync(Montaje m, PcDePrueba pc) => m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT nombre FROM syn_dispositivo WHERE id = {Bin(pc.Id)}");

    private static Task<long> EventosDePcAsync(Montaje m, PcDePrueba pc) => m.E.EnSucursalAsync(
        $"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'syn.pc.actualizada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.id')) = '{pc.Id}'");

    private static Task<long> OrdenesAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden");

    private static string Manana(Montaje m) =>
        $"'{(m.C.Reloj.Ahora > m.E.Sucursal.Reloj.Ahora ? m.C.Reloj.Ahora : m.E.Sucursal.Reloj.Ahora).AddDays(1).UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'";

    private static string OrdenSql(Guid id, string tipo, string cuerpo, string venceEn, DateTimeOffset creadoEn) =>
        "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
        + $"VALUES ({Bin(id)}, {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(S1)}, '{tipo}', {cuerpo}, {Bin(Solicitante)}, {venceEn}, "
        + $"'pendiente', '{creadoEn.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}')";

    [Fact(Timeout = 300_000)]
    public async Task IT692_1_renombrar_llega_a_la_sucursal_y_la_copia_del_central_con_el_nombre_nuevo_sin_segundo_factor()
    {
        await using var m = await MontarAsync();

        // Mutación 6: sin repetir el segundo factor (la sesión ya pasó los 10 minutos) igual se acepta.
        m.C.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var r = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "  Mostrador 692  " });
        Assert.True(r.Estado == HttpStatusCode.Accepted, $"{(int)r.Estado} {r.Cuerpo}");

        // Contrato del 202 (L4, literales propios).
        Assert.Equal(new[] { "estado", "id", "sucursalId", "tipo", "venceEn" }, r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("renombrarPc", "pendiente", S1.ToString()), (r.Cuerpo.GetProperty("tipo").GetString(), r.Cuerpo.GetProperty("estado").GetString(), r.Cuerpo.GetProperty("sucursalId").GetString()));

        await SincronizarAsync(m);

        // Mutación 4: si la sucursal no publica el evento, la copia conserva el nombre viejo.
        Assert.Equal("Mostrador 692", await NombreEnSucursalAsync(m, m.Pc));
        Assert.Equal("Mostrador 692", await NombreEnCentralAsync(m, m.Pc));
        Assert.Equal("ejecutada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!))}"));

        // Mismo nombre: ejecutada sin evento nuevo.
        var eventos = await EventosDePcAsync(m, m.Pc);
        var igual = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "Mostrador 692" });
        Assert.Equal(HttpStatusCode.Accepted, igual.Estado);
        await SincronizarAsync(m);
        Assert.Equal("ejecutada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(Guid.Parse(igual.Cuerpo.GetProperty("id").GetString()!))}"));
        Assert.Equal(eventos, await EventosDePcAsync(m, m.Pc));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT692_2_dos_renombres_sin_entregar_dejan_uno_y_el_primero_queda_cancelada()
    {
        await using var m = await MontarAsync();

        var primera = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "Primero" });
        m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        var segunda = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "Segundo" });
        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted), (primera.Estado, segunda.Estado));

        // Mutación 3: reutilizar en lugar de cancelar devolvería la misma orden o dejaría dos pendientes.
        var idPrimera = Guid.Parse(primera.Cuerpo.GetProperty("id").GetString()!);
        var idSegunda = Guid.Parse(segunda.Cuerpo.GetProperty("id").GetString()!);
        Assert.NotEqual(idPrimera, idSegunda);
        Assert.Equal("cancelada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(idPrimera)}"));
        Assert.Equal("pendiente", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(idSegunda)}"));
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'renombrarPc' AND estado = 'pendiente'"));
        Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'cancelar' AND entidad_id = {Bin(idPrimera)}"));

        await SincronizarAsync(m);
        Assert.Equal("Segundo", await NombreEnCentralAsync(m, m.Pc));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT692_3_revocada_409_nombres_en_uso_422_y_datos_invalidos_422_sin_filas()
    {
        await using var m = await MontarAsync();
        var a = m.A;
        var ordenes = await OrdenesAsync(m);

        // Mutación 5: el nombre de una revocada no cuenta como repetido.
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(m.Otra.Id)}");
        var libre = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "caja-692-b" });
        Assert.True(libre.Estado == HttpStatusCode.Accepted, $"{(int)libre.Estado} {libre.Cuerpo}");
        Assert.Equal(ordenes + 1, await OrdenesAsync(m));

        // Mutación 1: renombrar una revocada es 409.
        var revocada = await a.EnviarAsync("POST", $"/pcs/{m.Otra.Id}/renombrar", new { nombre = "Nuevo nombre" });
        Assert.Equal((HttpStatusCode.Conflict, "syn.dispositivo.transicion_invalida"), (revocada.Estado, Codigo(revocada)));

        // Nombre de otra PC no revocada (cuenta la copia): 422.
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'activa' WHERE id = {Bin(m.Otra.Id)}");
        var repetido = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "caja-692-b" });
        Assert.Equal((HttpStatusCode)422, repetido.Estado);
        Assert.Equal("syn.dispositivo.nombre_repetido", Codigo(repetido));

        // Mutación 2: el nombre de una altaPc pendiente cuenta, y también el de un renombrarPc pendiente de otra PC.
        var alta = Guid.Parse("00000000-0000-7000-8000-000000692001");
        _ = await m.C.EjecutarSqlAsync(OrdenSql(alta, "altaPc", "JSON_OBJECT('dispositivoId', '00000000-0000-7000-8000-000000692101', 'nombre', 'Pendiente de alta', 'tipo', 'caja')", Manana(m), m.C.Reloj.Ahora));
        var contraAlta = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "pendiente DE alta" });
        Assert.Equal(((HttpStatusCode)422, "syn.dispositivo.nombre_repetido"), (contraAlta.Estado, Codigo(contraAlta)));
        Assert.Equal(HttpStatusCode.Accepted, (await a.EnviarAsync("POST", $"/pcs/{m.Otra.Id}/renombrar", new { nombre = "Reservado por renombre" })).Estado);
        var contraRenombre = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "Reservado por renombre" });
        Assert.Equal(((HttpStatusCode)422, "syn.dispositivo.nombre_repetido"), (contraRenombre.Estado, Codigo(contraRenombre)));

        // Vacío, solo espacios, de más de 100 o sin el campo: syn.datos_invalidos con detalle[campo=nombre].
        foreach (var cuerpo in new object[] { new { nombre = "" }, new { nombre = "   " }, new { nombre = new string('x', 101) }, new { otro = 1 } })
        {
            var r = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", cuerpo);
            Assert.Equal(((HttpStatusCode)422, "syn.datos_invalidos"), (r.Estado, Codigo(r)));
            Assert.Equal("nombre", r.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString());
        }

        // Inexistente: 404.
        var ajena = await a.EnviarAsync("POST", $"/pcs/{Guid.Parse("00000000-0000-7000-8000-000000692999")}/renombrar", new { nombre = "Algo" });
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (ajena.Estado, Codigo(ajena)));

        // Solo las dos aceptadas (la libre y la reservada) y la altaPc sembrada: nada de lo rechazado dejó fila.
        Assert.Equal(ordenes + 3, await OrdenesAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT692_4_la_sucursal_rechaza_un_nombre_repetido_y_una_revocada_y_registrar_publica_la_pc_pendiente()
    {
        await using var m = await MontarAsync();

        // Registrar una PC pendiente publica syn.pc.actualizada (hoy no llegaba al portal).
        var registrada = await m.E.Sucursal.RegistrarAsync(m.Token, "caja-692-pendiente");
        Assert.Equal(HttpStatusCode.Created, registrada.Estado);
        var id = registrada.Propiedad("id")!;
        Assert.Equal(1, await m.E.EnSucursalAsync(
            $"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'syn.pc.actualizada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.id')) = '{id}' "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.estado')) = 'pendiente'"));
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.VueltaAsync());
        _ = await m.C.AplicarAsync(S1);
        Assert.Equal("pendiente", await m.C.EscalarAsync($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(Guid.Parse(id))}"));

        // La previa del central no basta: la sucursal tiene la última palabra (copia vieja, nombre ya tomado allá).
        var repetida = Guid.Parse("00000000-0000-7000-8000-000000692002");
        var revocada = Guid.Parse("00000000-0000-7000-8000-000000692003");
        _ = await m.C.EjecutarSqlAsync(OrdenSql(repetida, "renombrarPc", $"JSON_OBJECT('dispositivoId', '{m.Pc.Id}', 'nombre', 'caja-692-pendiente')", Manana(m), m.C.Reloj.Ahora.AddSeconds(-2)));
        _ = await m.C.EjecutarSqlAsync(OrdenSql(revocada, "renombrarPc", $"JSON_OBJECT('dispositivoId', '{m.Otra.Id}', 'nombre', 'Otro')", Manana(m), m.C.Reloj.Ahora.AddSeconds(-1)));
        await m.E.Sucursal.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'revocada' WHERE id = {Bin(m.Otra.Id)}");
        var eventos = await EventosDePcAsync(m, m.Pc) + await EventosDePcAsync(m, m.Otra);
        await SincronizarAsync(m);
        Assert.Equal(
            [("rechazada", "syn.dispositivo.nombre_repetido"), ("rechazada", "syn.dispositivo.transicion_invalida")],
            [(await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_orden_recibida WHERE id = {Bin(repetida)}"),
                await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(repetida)}")),
             (await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_orden_recibida WHERE id = {Bin(revocada)}"),
                await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(revocada)}"))]);
        Assert.Equal("caja-692", await NombreEnSucursalAsync(m, m.Pc));
        Assert.Equal(eventos, await EventosDePcAsync(m, m.Pc) + await EventosDePcAsync(m, m.Otra));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT712_1a_BR_CORE_003_sin_syn_dispositivo_administrar_403_y_sin_orden_ni_bitacora()
    {
        await using var m = await MontarAsync();
        var consultor = await PersonaConPermisosAsync(m.C, "consultor.712@ficticia.invalid", "syn.estado.consultar");
        var ordenes = await OrdenesAsync(m);
        var bitacoras = await BitacorasDeOrdenAsync(m);

        var r = await consultor.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "caja-712" });

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, Codigo(r)));
        Assert.Equal((ordenes, bitacoras), (await OrdenesAsync(m), await BitacorasDeOrdenAsync(m)));
        Assert.Equal(0, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden"));
        Assert.Equal(0, bitacoras);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT712_1b_enlace_suspendido_409_syn_enlace_suspendido_sin_orden_y_al_restaurarlo_se_acepta()
    {
        await using var m = await MontarAsync();
        var bitacoras = await BitacorasDeOrdenAsync(m);
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_sucursal_enlace SET estado = 'suspendido' WHERE sucursal_id = {Bin(S1)} AND estado = 'activo'");

        var r = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "caja-712" });

        Assert.Equal((HttpStatusCode.Conflict, "syn.enlace.suspendido"), (r.Estado, Codigo(r)));
        Assert.Equal(0, await OrdenesAsync(m));
        Assert.Equal(bitacoras, await BitacorasDeOrdenAsync(m));

        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_sucursal_enlace SET estado = 'activo' WHERE sucursal_id = {Bin(S1)} AND estado = 'suspendido'");
        Assert.Equal(HttpStatusCode.Accepted, (await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/renombrar", new { nombre = "caja-712" })).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT712_1c_tope_de_cuerpo_de_1_KB_en_el_metadato_de_la_ruta()
    {
        await using var m = await MontarAsync();

        // El servidor de pruebas no aplica el tope (D1): se lee del metadato de la ruta.
        var topes = m.C.Servicios.GetServices<EndpointDataSource>().SelectMany(f => f.Endpoints).OfType<RouteEndpoint>()
            .Where(r => r.RoutePattern.RawText?.EndsWith("/pcs/{id:guid}/renombrar", StringComparison.Ordinal) == true)
            .Select(r => r.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize)
            .ToList();
        Assert.Equal<long?>([1024], topes);

        // El 413 real lo da Kestrel y el servidor de pruebas no lo reproduce: un cuerpo de 1,100 espacios daría 202 aquí (D1 de la ficha).
    }
}

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-695 (enmienda de administración de PCs, «Historial de accesos»; SPEC-SYN-001 §7, SPEC-SYN-003 §6): rechazos de una PC suspendida o revocada
/// agregados por hora, <c>syn.pc.rechazada</c> v1 en el central y <c>GET /pcs/{id}/historial</c>. Literales propios del contrato (L4); datos ficticios.
/// </summary>
public sealed class HistorialDePcPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid E1 = EscenarioDeSesion.EmpresaId;

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Fecha(DateTimeOffset f) => $"'{f.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'";

    private static Task<long> EventosDeRechazoAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'syn.pc.rechazada'");

    private static Task<int> PublicarAsync(EscenarioDeSesion e) =>
        e.EnOperacionAsync(s => s.GetRequiredService<PublicarRechazosDePc>().EjecutarAsync(CancellationToken.None));

    private static async Task SuspenderAsync(EscenarioDeSesion e, string token, Guid pc, string accion = "suspender")
    {
        var r = await e.EnviarAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(pc.ToString()) + "/" + accion, token, new { }, EscenarioDeSesion.LaDeDesarrollo);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{accion}: {(int)r.Estado} {r.Texto}");
    }

    /// <summary>Lleva el reloj de la sucursal al minuto 1 de la hora siguiente: todo lo que sigue cae en una hora limpia.</summary>
    private static DateTimeOffset AlInicioDeLaHoraSiguiente(RelojAjustable reloj)
    {
        var u = reloj.Ahora.UtcDateTime;
        reloj.Ahora = new DateTimeOffset(u.Year, u.Month, u.Day, u.Hour, 1, 0, TimeSpan.Zero).AddHours(1);
        return reloj.Ahora;
    }

    [Fact(Timeout = 300_000)]
    public async Task IT695_1_cien_desafios_en_una_hora_son_un_evento_con_cuantas_100_la_hora_en_curso_no_sale_y_no_cuentan_como_intento()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.AdministradorAsync();
        using var suspendida = await e.NuevaPcActivaAsync(token, "caja-695-a");
        using var activa = await e.NuevaPcActivaAsync(token, "caja-695-b");
        await SuspenderAsync(e, token, suspendida.Id);
        var hora = AlInicioDeLaHoraSiguiente(e.Reloj);

        for (var i = 0; i < 100; i++)
        {
            var r = await e.DesafioAsync(suspendida.Id.ToString());
            Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{(int)r.Estado} {r.Texto}");
            e.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        }

        // Mutación 2: los rechazos no cuentan como intento del origen (en TestServer todas comparten origen) ni dejan desafíos.
        Assert.Equal(HttpStatusCode.OK, (await e.DesafioAsync(activa.Id.ToString())).Estado);
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM syn_desafio WHERE pc_id = {Bin(suspendida.Id)}"));

        // Mutación 3: la hora en curso no sale.
        Assert.Equal(0, await PublicarAsync(e));
        Assert.Equal(0, await EventosDeRechazoAsync(e));

        // Dos en la hora siguiente; al publicar en ella solo sale la primera hora, y una sola vez (mutación 1: no por intento).
        e.Reloj.Ahora = hora.AddHours(1);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.DesafioAsync(suspendida.Id.ToString())).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Forbidden, (await e.DesafioAsync(suspendida.Id.ToString())).Estado);
        Assert.Equal(1, await PublicarAsync(e));
        Assert.Equal(0, await PublicarAsync(e));
        Assert.Equal(1, await EventosDeRechazoAsync(e));
        var cuerpo = JsonElement.Parse(await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'syn.pc.rechazada'"));
        Assert.Equal(new[] { "cuantas", "dispositivoId", "motivo", "primera", "ultima" }, cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(100, cuerpo.GetProperty("cuantas").GetInt32());
        Assert.Equal(suspendida.Id, cuerpo.GetProperty("dispositivoId").GetGuid());
        Assert.Equal("suspendida", cuerpo.GetProperty("motivo").GetString());
        Assert.Equal(hora, cuerpo.GetProperty("primera").GetDateTimeOffset());
        Assert.Equal(hora.AddSeconds(99 * 30), cuerpo.GetProperty("ultima").GetDateTimeOffset());

        // Dos horas, dos eventos: la segunda sale al cerrarse.
        e.Reloj.Ahora = hora.AddHours(2);
        Assert.Equal(1, await PublicarAsync(e));
        Assert.Equal(2, await EventosDeRechazoAsync(e));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>(
            "SELECT CAST(JSON_EXTRACT(cuerpo, '$.cuantas') AS SIGNED) FROM syn_bandeja_salida WHERE tipo = 'syn.pc.rechazada' ORDER BY secuencia DESC LIMIT 1"));

        // Una revocada suma con su motivo.
        await SuspenderAsync(e, await e.AdministradorAsync("admin-695-b"), suspendida.Id, "revocar");
        Assert.Equal(HttpStatusCode.Forbidden, (await e.DesafioAsync(suspendida.Id.ToString())).Estado);
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>(
            $"SELECT COUNT(*) FROM syn_pc_rechazo WHERE dispositivo_id = {Bin(suspendida.Id)} AND motivo = 'revocada' AND cuantas = 1 AND publicado_en IS NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT695_2_el_central_guarda_el_evento_una_vez_con_la_empresa_del_sobre_y_rechaza_la_pc_de_otra_sucursal()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        using var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-695-c");
        await SuspenderAsync(e.Sucursal, token, pc.Id);
        AlInicioDeLaHoraSiguiente(e.Sucursal.Reloj);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await e.Sucursal.DesafioAsync(pc.Id.ToString())).Estado);
        }

        e.Sucursal.Reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(1, await PublicarAsync(e.Sucursal));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_pc_rechazo_recibido WHERE dispositivo_id = {Bin(pc.Id)} AND empresa_id = {Bin(E1)} AND sucursal_id = {Bin(S1)} "
            + "AND motivo = 'suspendida' AND cuantas = 3"));

        // Repetido (aun con otro cuerpo): una fila y sin cambios (mutación 4). Otra sucursal en el sobre: a revisión. PC que no llegó: espera.
        var id = Guid.Parse("00000000-0000-7000-8000-000000695e01");
        var hora = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
        SobreDeEvento Sobre(Guid evento, Guid sucursal, Guid dispositivo, int cuantas) => new(
            evento, "syn.pc.rechazada", 1, EscenarioDeSesion.OrganizacionId, E1, sucursal, null, null, Guid.NewGuid(), 1, 1, hora,
            $"{{\"dispositivoId\":\"{dispositivo}\",\"motivo\":\"suspendida\",\"primera\":\"2026-11-30T08:05:00Z\",\"ultima\":\"2026-11-30T08:55:00Z\",\"cuantas\":{cuantas}}}");
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarDirectoAsync(e.Central, Sobre(id, S1, pc.Id, 5))).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarDirectoAsync(e.Central, Sobre(id, S1, pc.Id, 7))).Tipo);
        Assert.Equal(5, await e.EnCentralAsync($"SELECT SUM(cuantas) FROM syn_pc_rechazo_recibido WHERE id = {Bin(id)}"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_pc_rechazo_recibido WHERE id = {Bin(id)}"));

        var otra = await AplicarDirectoAsync(e.Central, Sobre(Guid.Parse("00000000-0000-7000-8000-000000695e02"), EscenarioDeSesion.OtraSucursalId, pc.Id, 1));
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, otra.Tipo);
        Assert.Equal(new ReferenciaDeEvento("syn.pc", pc.Id), otra.Referencia);
        var falta = await AplicarDirectoAsync(e.Central, Sobre(Guid.Parse("00000000-0000-7000-8000-000000695e03"), S1, Guid.Parse("00000000-0000-7000-8000-000000695f99"), 1));
        Assert.Equal(TipoDeAplicacion.Falta, falta.Tipo);
        Assert.Equal(0, await e.EnCentralAsync(
            "SELECT COUNT(*) FROM syn_pc_rechazo_recibido WHERE id IN (UUID_TO_BIN('00000000-0000-7000-8000-000000695e02'), UUID_TO_BIN('00000000-0000-7000-8000-000000695e03'))"));
    }

    private static async Task<ResultadoDeAplicacion> AplicarDirectoAsync(EscenarioCentral c, SobreDeEvento sobre)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var aplicador = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().OfType<AplicadorDeRechazosDePc>().Single();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
        return (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await aplicador.AplicarAsync(sobre, ct)), CancellationToken.None)).Valor;
    }

    // ---- historial ----

    private static readonly Guid Pc = Guid.Parse("00000000-0000-7000-8000-000000695c01");
    private static readonly Guid Usuario = Guid.Parse("00000000-0000-7000-8000-000000695d01");
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private sealed record Esperado(string Id, DateTimeOffset Ocurrio, string Clase);

    private static async Task<NavegadorDePortal> DuenoAsync(EscenarioCentral c)
    {
        const string correo = "dueno.695@ficticia.invalid";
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

    private static string Id(int n) => $"00000000-0000-7000-8000-000000695{n:x3}";

    /// <summary>Siembra en el central la PC, accesos, rechazos y órdenes; tres de cada fuente con la MISMA fecha (T0). Devuelve lo esperado, ya ordenado.</summary>
    private static async Task<List<Esperado>> SembrarAsync(EscenarioCentral c)
    {
        var sql = new List<string>
        {
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en, version) "
            + $"VALUES ({Bin(Pc)}, {Bin(E1)}, {Bin(S1)}, 'caja-695-h', 'caja', 'revocada', NULL, {Fecha(T0.AddDays(-1))}, {Fecha(T0.AddDays(-1))}, 2)",
        };
        var esperados = new List<Esperado>();
        var n = 0x100;
        foreach (var minutos in new[] { 0, 0, 0, -5, 7 })
        {
            var cuando = T0.AddMinutes(minutos);
            var acceso = Id(n++);
            var rechazo = Id(n++);
            var orden = Id(n++);
            sql.Add("INSERT INTO core_acceso_de_sucursal (id, empresa_id, sucursal_id, dispositivo_id, sesion_id, usuario_id, resultado, motivo, ocurrio, recibido_en) "
                + $"VALUES (UUID_TO_BIN('{acceso}'), {Bin(E1)}, {Bin(S1)}, {Bin(Pc)}, UUID_TO_BIN(UUID()), {Bin(Usuario)}, 'rechazada', 'credenciales', {Fecha(cuando)}, {Fecha(cuando)})");
            sql.Add("INSERT INTO syn_pc_rechazo_recibido (id, empresa_id, sucursal_id, dispositivo_id, motivo, primera, ultima, cuantas, recibido_en) "
                + $"VALUES (UUID_TO_BIN('{rechazo}'), {Bin(E1)}, {Bin(S1)}, {Bin(Pc)}, 'suspendida', {Fecha(cuando)}, {Fecha(cuando.AddMinutes(40))}, 7, {Fecha(cuando)})");
            sql.Add("INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, detalle, creado_en) "
                + $"VALUES (UUID_TO_BIN('{orden}'), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(E1)}, {Bin(S1)}, 'suspenderPc', JSON_OBJECT('dispositivoId', '{Pc}'), "
                + $"{Bin(Usuario)}, {Fecha(T0.AddDays(3))}, 'rechazada', 'ya_suspendida', {Fecha(cuando)})");
            esperados.Add(new(acceso, cuando, "sesion"));
            esperados.Add(new(rechazo, cuando, "rechazo"));
            esperados.Add(new(orden, cuando, "orden"));
        }

        // Ruido que no debe salir: otra empresa con la misma sucursal y PC (mutación 8), otra PC, y una orden de otra PC.
        var otraPc = Guid.Parse("00000000-0000-7000-8000-000000695c02");
        sql.Add("INSERT INTO core_acceso_de_sucursal (id, empresa_id, sucursal_id, dispositivo_id, sesion_id, usuario_id, resultado, motivo, ocurrio, recibido_en) "
            + $"VALUES (UUID_TO_BIN('{Id(0x900)}'), {Bin(EscenarioDeSesion.OtraEmpresaId)}, {Bin(S1)}, {Bin(Pc)}, UUID_TO_BIN(UUID()), NULL, 'iniciada', NULL, {Fecha(T0)}, {Fecha(T0)}), "
            + $"(UUID_TO_BIN('{Id(0x901)}'), {Bin(E1)}, {Bin(S1)}, {Bin(otraPc)}, UUID_TO_BIN(UUID()), NULL, 'iniciada', NULL, {Fecha(T0)}, {Fecha(T0)})");
        sql.Add("INSERT INTO syn_pc_rechazo_recibido (id, empresa_id, sucursal_id, dispositivo_id, motivo, primera, ultima, cuantas, recibido_en) "
            + $"VALUES (UUID_TO_BIN('{Id(0x902)}'), {Bin(EscenarioDeSesion.OtraEmpresaId)}, {Bin(S1)}, {Bin(Pc)}, 'revocada', {Fecha(T0)}, {Fecha(T0)}, 1, {Fecha(T0)})");
        sql.Add("INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{Id(0x903)}'), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, {Bin(S1)}, 'suspenderPc', "
            + $"JSON_OBJECT('dispositivoId', '{Pc}'), {Bin(Usuario)}, {Fecha(T0.AddDays(3))}, 'pendiente', {Fecha(T0)}), "
            + $"(UUID_TO_BIN('{Id(0x904)}'), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(E1)}, {Bin(S1)}, 'suspenderPc', "
            + $"JSON_OBJECT('dispositivoId', '{otraPc}'), {Bin(Usuario)}, {Fecha(T0.AddDays(3))}, 'pendiente', {Fecha(T0)})");
        foreach (var s in sql)
        {
            _ = await c.EjecutarSqlAsync(s);
        }

        // Orden total propio (L4): fecha descendente y, con la misma fecha, el texto del id descendente (en este formato es el orden de BINARY(16)).
        return [.. esperados.OrderByDescending(x => x.Ocurrio).ThenByDescending(x => x.Id, StringComparer.Ordinal)];
    }

    private static async Task<List<JsonElement>> RecorrerAsync(NavegadorDePortal n, int tamano)
    {
        var todos = new List<JsonElement>();
        string? siguiente = null;
        for (var vuelta = 0; vuelta < 100; vuelta++)
        {
            var ruta = $"/pcs/{Pc}/historial?tamano={tamano}" + (siguiente is null ? string.Empty : "&antesDe=" + Uri.EscapeDataString(siguiente));
            var r = await n.EnviarAsync("GET", ruta);
            Assert.True(r.Estado == HttpStatusCode.OK, $"{(int)r.Estado} {r.Cuerpo}");
            var elementos = r.Cuerpo.GetProperty("elementos").EnumerateArray().ToList();
            Assert.True(elementos.Count <= tamano);
            todos.AddRange(elementos);
            var s = r.Cuerpo.GetProperty("siguiente");
            if (s.ValueKind == JsonValueKind.Null)
            {
                return todos;
            }

            siguiente = s.GetString();
        }

        throw new InvalidOperationException("El cursor no termina.");
    }

    [Fact(Timeout = 300_000)]
    public async Task IT695_3_el_historial_mezcla_las_tres_fuentes_con_cursor_sin_huecos_ni_repetidos_con_fechas_iguales()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var esperados = await SembrarAsync(c);
        var n = await DuenoAsync(c);

        // Mutación 5 y 8: con páginas de 1, 2 y 4 sale exactamente lo esperado, en orden, sin el ruido de otra empresa ni de otra PC.
        foreach (var tamano in new[] { 1, 2, 4, 200 })
        {
            var vistos = await RecorrerAsync(n, tamano);
            Assert.Equal(esperados.Select(x => x.Id), vistos.Select(v => v.GetProperty("id").GetString()));
            Assert.Equal(esperados.Select(x => x.Clase), vistos.Select(v => v.GetProperty("clase").GetString()));
        }

        // Contrato (literales propios) y cada clase con sus campos; no-store (mutación 6).
        var r = await n.EnviarAsync("GET", $"/pcs/{Pc}/historial");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal("no-store", r.Encabezados.Valor("Cache-Control"));
        Assert.Equal(new[] { "elementos", "siguiente" }, r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(JsonValueKind.Null, r.Cuerpo.GetProperty("siguiente").ValueKind);
        var elementos = r.Cuerpo.GetProperty("elementos").EnumerateArray().ToList();
        Assert.Equal(esperados.Count, elementos.Count);
        foreach (var el in elementos)
        {
            Assert.Equal(
                new[] { "clase", "cuantas", "hasta", "id", "motivo", "ocurrio", "resultado", "tipoDeOrden", "usuarioId" },
                el.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        }

        var primero = elementos[0]; // T0 + 7 min, la orden (su id es el mayor de ese instante).
        Assert.Equal("orden", primero.GetProperty("clase").GetString());
        Assert.Equal("rechazada", primero.GetProperty("resultado").GetString());
        Assert.Equal("ya_suspendida", primero.GetProperty("motivo").GetString());
        Assert.Equal("suspenderPc", primero.GetProperty("tipoDeOrden").GetString());
        Assert.Equal(Usuario, primero.GetProperty("usuarioId").GetGuid());
        Assert.Equal(T0.AddMinutes(7), primero.GetProperty("ocurrio").GetDateTimeOffset());
        var rechazo = elementos[1];
        Assert.Equal("rechazo", rechazo.GetProperty("clase").GetString());
        Assert.Equal("rechazada", rechazo.GetProperty("resultado").GetString());
        Assert.Equal("suspendida", rechazo.GetProperty("motivo").GetString());
        Assert.Equal(7, rechazo.GetProperty("cuantas").GetInt32());
        Assert.Equal(T0.AddMinutes(47), rechazo.GetProperty("hasta").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, rechazo.GetProperty("usuarioId").ValueKind);
        var sesion = elementos[2];
        Assert.Equal("sesion", sesion.GetProperty("clase").GetString());
        Assert.Equal("rechazada", sesion.GetProperty("resultado").GetString());
        Assert.Equal("credenciales", sesion.GetProperty("motivo").GetString());
        Assert.Equal(Usuario, sesion.GetProperty("usuarioId").GetGuid());
        Assert.Equal(JsonValueKind.Null, sesion.GetProperty("tipoDeOrden").ValueKind);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT695_4_tamano_y_cursor_invalidos_dan_422_y_la_pc_de_otra_organizacion_o_inexistente_404()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        _ = await SembrarAsync(c);
        var n = await DuenoAsync(c);

        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("GET", $"/pcs/{Pc}/historial?tamano=200")).Estado);
        foreach (var consulta in new[] { "tamano=201", "tamano=0", "tamano=-1", "tamano=abc", "antesDe=%25%25", "antesDe=bm8tZXMtdW4tY3Vyc29y" })
        {
            var r = await n.EnviarAsync("GET", $"/pcs/{Pc}/historial?{consulta}");
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{consulta}: {(int)r.Estado} {r.Cuerpo}");
            Assert.Equal("syn.datos_invalidos", r.Cuerpo.GetProperty("codigo").GetString());
        }

        // Otra organización: su PC responde igual que una que no existe.
        var organizacion = Guid.Parse("00000000-0000-7000-8000-000000695a01");
        var empresa = Guid.Parse("00000000-0000-7000-8000-000000695a02");
        var sucursal = Guid.Parse("00000000-0000-7000-8000-000000695a03");
        var ajena = Guid.Parse("00000000-0000-7000-8000-000000695a04");
        foreach (var s in new[]
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Bin(organizacion)}, 'Organización Ajena Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Bin(empresa)}, {Bin(organizacion)}, 'Empresa Ajena', 'EMPX', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(sucursal)}, {Bin(empresa)}, 'SX', 'Sucursal Ajena', UTC_TIMESTAMP(3))",
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en, version) "
            + $"VALUES ({Bin(ajena)}, {Bin(empresa)}, {Bin(sucursal)}, 'caja-ajena', 'caja', 'revocada', NULL, {Fecha(T0)}, {Fecha(T0)}, 1)",
        })
        {
            _ = await c.EjecutarSqlAsync(s);
        }

        foreach (var id in new[] { ajena, Guid.Parse("00000000-0000-7000-8000-000000695a05") })
        {
            var r = await n.EnviarAsync("GET", $"/pcs/{id}/historial");
            Assert.Equal(HttpStatusCode.NotFound, r.Estado);
            Assert.Equal("core.no_existe", r.Cuerpo.GetProperty("codigo").GetString());
        }
    }

    [Fact]
    public void IT695_5_el_cursor_es_opaco_y_compara_los_ids_como_binary16()
    {
        var cuando = new DateTimeOffset(2026, 11, 30, 10, 0, 0, 123, TimeSpan.Zero);
        var id = Guid.Parse(Id(0x123));
        var cursor = CursorDeHistorialDePc.Escribir(cuando, id);
        Assert.DoesNotContain(id.ToString(), cursor, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new CursorDeAccesos(cuando, id), CursorDeHistorialDePc.Leer(cursor));
        Assert.Null(CursorDeHistorialDePc.Leer("no es base64!"));
        Assert.True(CursorDeHistorialDePc.CompararIds(Guid.Parse("01000000-0000-0000-0000-000000000000"), Guid.Parse("00ffffff-ffff-ffff-ffff-ffffffffffff")) > 0);
    }

    // ---- IT-737 ----

    private static async Task<(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto)> PersonaSinAdministrarAsync(EscenarioCentral c, string correo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
        _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        return (new NavegadorDePortal(servidor), usuario, secreto);
    }

    private static async Task AsignarPermisoAsync(EscenarioCentral c, Guid usuario, string permiso)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(E1)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        var filas = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = '{permiso}'");
        Assert.Equal(1, filas);
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'empresa', {Bin(E1)}, UTC_TIMESTAMP(3))");
    }

    [Fact(Timeout = 300_000)]
    public async Task IT737_1_la_persona_de_la_misma_empresa_sin_syn_dispositivo_administrar_recibe_403_y_ninguna_fila_del_historial()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var esperados = await SembrarAsync(c);
        Assert.NotEmpty(esperados);
        const string correo = "sin.permiso.737@ficticia.invalid";
        var persona = await PersonaSinAdministrarAsync(c, correo);
        await AsignarPermisoAsync(c, persona.UsuarioId, "syn.estado.consultar");
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = persona.Navegador;
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(persona.Secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);

        // Punto alcanzado: la sesión es válida (un permiso que sí tiene responde 200) y la PC existe para quien administra.
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("GET", "/sucursales/estado")).Estado);
        var dueno = await DuenoAsync(c);
        Assert.Equal(HttpStatusCode.OK, (await dueno.EnviarAsync("GET", $"/pcs/{Pc}/historial")).Estado);

        var r = await n.EnviarAsync("GET", $"/pcs/{Pc}/historial");
        Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{(int)r.Estado} {r.Cuerpo}");
        Assert.Equal("core.permiso.denegado", r.Cuerpo.GetProperty("codigo").GetString());
        Assert.False(r.Cuerpo.TryGetProperty("elementos", out _));
        Assert.DoesNotContain("ya_suspendida", r.Cuerpo.GetRawText(), StringComparison.Ordinal);
    }
}

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-693 (enmienda de PCs del portal, Alta y fila C; SPEC-SYN-001 §5 y §7, SPEC-SYN-002 §10, SPEC-SYN-003 §6 y §8.3): alta de PC con código desde el
/// portal y «otro código». Central y sucursal en dos bases; la PC nace en la sucursal por la orden <c>altaPc</c> y llega a la copia por su evento.
/// Cubre las mutaciones 1 a 9 de la ficha. Contrato con literales propios (L4); datos ficticios.
/// </summary>
public sealed class AltaDePcDesdeElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Montaje(SucursalEnlazada e, LicenciaDePrueba licencia, NavegadorDePortal a, byte[] secreto, ProveedorRegistroCapturado registroCentral)
        : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public LicenciaDePrueba Licencia { get; } = licencia;

        public NavegadorDePortal A { get; } = a;

        public byte[] Secreto { get; } = secreto;

        public ProveedorRegistroCapturado RegistroCentral { get; } = registroCentral;

        public EscenarioCentral C => E.Central;

        public ValueTask DisposeAsync() => E.DisposeAsync();
    }

    private sealed record Respuesta(HttpStatusCode Estado, JsonElement Cuerpo, string Texto, string? CacheControl)
    {
        public string Prop(string nombre) => Cuerpo.GetProperty(nombre).GetString()!;
    }

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Hex(string codigo) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(codigo)));

    private async Task<Montaje> MontarAsync()
    {
        var licencia = new LicenciaDePrueba();
        var registro = new ProveedorRegistroCapturado();
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" },
            serviciosCentral: s => s.AddSingleton<ILoggerProvider>(registro),
            serviciosSucursal: s => s.AddScoped<ILicencias>(_ => new LicenciasDePrueba(licencia)));
        var (a, secreto) = await CuentaAsync(e.Central, "dueno.693@ficticia.invalid");
        return new Montaje(e, licencia, a, secreto, registro);
    }

    private static async Task<(NavegadorDePortal, byte[])> CuentaAsync(EscenarioCentral c, string correo)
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
        return (n, secreto);
    }

    /// <summary>POST del portal con la cookie y la marca del navegador y, si se da, <c>Idempotency-Key</c> (el navegador común no la manda).</summary>
    private static async Task<Respuesta> PostAsync(Montaje m, string ruta, object cuerpo, string? clave)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(cuerpo, Json);
        var servidor = (TestServer)m.C.Servicios.GetRequiredService<IServer>();
        var contexto = await servidor.SendAsync(c =>
        {
            c.Request.Method = "POST";
            c.Request.Scheme = "https";
            c.Request.Host = new Microsoft.AspNetCore.Http.HostString("central.prueba.invalid");
            c.Request.Path = "/api/v1/portal" + ruta;
            c.Connection.RemoteIpAddress = IPAddress.Parse(m.A.Origen);
            c.Request.Headers.UserAgent = "NavegadorFicticio/1.0";
            c.Request.Headers.Cookie = "__Host-portal=" + m.A.Cookie;
            c.Request.Headers["X-Marca-Portal"] = m.A.Marca;
            if (clave is not null)
            {
                c.Request.Headers["Idempotency-Key"] = clave;
            }

            c.Request.ContentType = "application/json";
            c.Request.ContentLength = bytes.Length;
            c.Request.Body = new MemoryStream(bytes);
        });
        using var lector = new StreamReader(contexto.Response.Body);
        var texto = await lector.ReadToEndAsync();
        var json = texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default;
        return new Respuesta((HttpStatusCode)contexto.Response.StatusCode, json, texto, contexto.Response.Headers.CacheControl.ToString());
    }

    private static Task<Respuesta> AltaAsync(Montaje m, string nombre, string? clave = "", string tipo = "caja") =>
        PostAsync(m, $"/sucursales/{S1}/pcs", new { nombre, tipo }, clave == string.Empty ? Guid.NewGuid().ToString() : clave);

    private static Task<Respuesta> OtroCodigoAsync(Montaje m, Guid pcId) => PostAsync(m, $"/pcs/{pcId}/codigo", new { }, null);

    /// <summary>Latido (entrega), ejecución e informe en la sucursal, envío del evento de la PC y aplicación en el central.</summary>
    private static async Task SincronizarAsync(Montaje m)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.LatidoAsync());
        _ = await m.E.EnAlcanceAsync(p => p.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);
    }

    private static Task<RespuestaHttp> ActivarAsync(Montaje m, string codigo)
    {
        var pc = new PcDePrueba(Guid.NewGuid(), EscenarioSincronizacion.NuevaClave());
        return m.E.Sucursal.ActivarAsync(codigo, pc);
    }

    private static Task<long> FilasAsync(Montaje m) =>
        m.E.EnCentralAsync("SELECT (SELECT COUNT(*) FROM syn_orden) * 1000 + (SELECT COUNT(*) FROM syn_alta_de_pc_clave) * 10 + (SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden')");

    private static string Rastro(string texto) =>
        $"LOCATE('{texto}', CONCAT_WS('|', CAST(valores_anteriores AS CHAR), CAST(valores_nuevos AS CHAR))) > 0";

    [Fact(Timeout = 300_000)]
    public async Task IT693_1_punta_a_punta_alta_latido_sucursal_y_activar_con_el_codigo_mostrado_sin_dejar_rastro_del_codigo()
    {
        await using var m = await MontarAsync();
        var emitidaEn = m.C.Reloj.Ahora;
        var r = await AltaAsync(m, "caja-693");
        Assert.True(r.Estado == HttpStatusCode.Accepted, r.Texto);

        // Contrato (literales propios, L4) y mutación 8: no-store.
        Assert.Equal(new[] { "codigo", "dispositivoId", "orden", "venceEn" }, r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "estado", "id", "sucursalId", "tipo", "venceEn" }, r.Cuerpo.GetProperty("orden").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("altaPc", "pendiente"), (r.Cuerpo.GetProperty("orden").GetProperty("tipo").GetString(), r.Cuerpo.GetProperty("orden").GetProperty("estado").GetString()));
        Assert.Contains("no-store", r.CacheControl, StringComparison.Ordinal);
        var codigo = r.Prop("codigo");
        Assert.Matches("^[0-9]{8}$", codigo);
        var pcId = Guid.Parse(r.Prop("dispositivoId"));
        var ordenId = Guid.Parse(r.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);

        // Mutación 3: orden y código vencen a la vez, a los 15 minutos.
        var venceEn = r.Cuerpo.GetProperty("venceEn").GetDateTimeOffset();
        Assert.Equal(emitidaEn.AddMinutes(15), venceEn);
        Assert.Equal(venceEn, r.Cuerpo.GetProperty("orden").GetProperty("venceEn").GetDateTimeOffset());

        // Mutación 2: la orden lleva solo el resumen (hex SHA-256), nunca el código.
        var cuerpo = JsonElement.Parse((string)(await m.C.EscalarAsync($"SELECT CAST(cuerpo AS CHAR) FROM syn_orden WHERE id = {Bin(ordenId)}"))!);
        Assert.Equal(new[] { "dispositivoId", "nombre", "resumen", "tipo", "venceEn" }, cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(Hex(codigo), cuerpo.GetProperty("resumen").GetString());
        Assert.Equal(venceEn, cuerpo.GetProperty("venceEn").GetDateTimeOffset());
        Assert.DoesNotContain(codigo, cuerpo.GetRawText(), StringComparison.Ordinal);

        // GET /ordenes: ni código ni resumen.
        var lista = await m.A.EnviarAsync("GET", $"/ordenes?sucursalId={S1}");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.DoesNotContain(codigo, lista.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Hex(codigo), lista.Cuerpo.ToString(), StringComparison.Ordinal);

        await SincronizarAsync(m);

        // Mutación 6: la PC nace en la sucursal con el id que dio el central, pendiente, con el vencimiento de la orden (hora del central).
        Assert.Equal("ejecutada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(ordenId)}"));
        Assert.Equal("pendiente", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pcId)} AND nombre = 'caja-693'"));
        Assert.Equal(1, await m.E.EnSucursalAsync(
            $"SELECT COUNT(*) FROM syn_codigo_activacion WHERE pc_id = {Bin(pcId)} AND resumen = UNHEX('{Hex(codigo)}') AND vence_en = '{venceEn.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'"));
        Assert.Equal("pendiente", await m.C.EscalarAsync($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pcId)}"));

        // Mutación 5: preguntó a la licencia por el lugar del enlace.
        Assert.Equal(new LugarDelAlta(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, S1), Assert.Single(m.Licencia.Lugares));

        var activada = await ActivarAsync(m, codigo);
        Assert.True(activada.Estado == HttpStatusCode.Created, activada.Texto);
        Assert.Equal(pcId.ToString(), activada.Propiedad("dispositivoId"));

        // Sin rastro: ni el código ni el resumen en bitácoras, órdenes ni registros de los dos lados.
        foreach (var texto in new[] { codigo, Hex(codigo) })
        {
            Assert.Equal(0, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM core_bitacora WHERE {Rastro(texto)}"));
            Assert.Equal(0, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE {Rastro(texto)}"));
            Assert.Equal(0, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE LOCATE('{texto}', CAST(cuerpo AS CHAR)) > 0"));
            Assert.Equal(0, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_orden_recibida WHERE LOCATE('{texto}', CAST(cuerpo AS CHAR)) > 0"));
            foreach (var linea in m.RegistroCentral.Lineas.Concat(m.E.Sucursal.Registro.Lineas))
            {
                var todo = linea.Mensaje + string.Join('|', linea.Propiedades.Values) + linea.Excepcion;
                Assert.DoesNotContain(texto, todo, StringComparison.OrdinalIgnoreCase);
            }
        }

        var base64 = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(codigo)));
        Assert.Equal(0, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE {Rastro(base64)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT693_2_clave_repetida_da_409_sin_codigo_y_una_sola_gana_aunque_lleguen_a_la_vez()
    {
        await using var m = await MontarAsync();
        var clave = Guid.NewGuid().ToString();
        var primera = await AltaAsync(m, "caja-693-a", clave);
        Assert.True(primera.Estado == HttpStatusCode.Accepted, primera.Texto);
        var filas = await FilasAsync(m);

        // Mutación 1: la respuesta no se guarda; el 409 trae el dispositivoId y nunca el código.
        var repetida = await AltaAsync(m, "caja-693-a", clave);
        Assert.True(repetida.Estado == HttpStatusCode.Conflict, repetida.Texto);
        Assert.Equal("syn.pc.alta_repetida", repetida.Prop("codigo"));
        Assert.Equal(primera.Prop("dispositivoId"), repetida.Prop("dispositivoId"));
        Assert.DoesNotContain(primera.Prop("codigo"), repetida.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Hex(primera.Prop("codigo")), repetida.Texto, StringComparison.Ordinal);
        Assert.Equal(filas, await FilasAsync(m));

        // A la vez con otra clave: una sola gana.
        var otra = Guid.NewGuid().ToString();
        var juntas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AltaAsync(m, "caja-693-b", otra)));
        Assert.Single(juntas, j => j.Estado == HttpStatusCode.Accepted);
        Assert.All(juntas.Where(j => j.Estado != HttpStatusCode.Accepted), j => Assert.Equal("syn.pc.alta_repetida", j.Prop("codigo")));
        Assert.Equal(1, await m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.nombre')) = 'caja-693-b'"));

        // D2: sin clave o con una que no es UUID, 422 syn.datos_invalidos y nada se escribe.
        filas = await FilasAsync(m);
        foreach (var mala in new[] { null, "no-es-uuid" })
        {
            var sinClave = await AltaAsync(m, "caja-693-c", mala);
            Assert.True(sinClave.Estado == HttpStatusCode.UnprocessableEntity, sinClave.Texto);
            Assert.Equal("syn.datos_invalidos", sinClave.Prop("codigo"));
        }

        // Rechazos previos: la clave no queda apuntada (se puede repetir con datos buenos).
        var clave3 = Guid.NewGuid().ToString();
        foreach (var (nombre, tipo, esperado) in new[]
        {
            ("", "caja", "syn.datos_invalidos"),
            ("caja-693-c", "tipo-inexistente", "syn.dispositivo.tipo_no_valido"),
            ("caja-693-a", "caja", "syn.dispositivo.nombre_repetido"),
        })
        {
            var rechazo = await AltaAsync(m, nombre, clave3, tipo);
            Assert.True(rechazo.Estado == HttpStatusCode.UnprocessableEntity, $"{nombre}/{tipo}: {rechazo.Texto}");
            Assert.Equal(esperado, rechazo.Prop("codigo"));
        }

        Assert.Equal(filas, await FilasAsync(m));
        Assert.Equal(HttpStatusCode.Accepted, (await AltaAsync(m, "caja-693-c", clave3)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT693_3_otro_codigo_anula_el_anterior_entregado_o_no_y_solo_el_ultimo_activa()
    {
        await using var m = await MontarAsync();

        // Por crear (no entregada): el central cancela la anterior.
        var r = await AltaAsync(m, "caja-693");
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var pcId = Guid.Parse(r.Prop("dispositivoId"));
        var primera = Guid.Parse(r.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);
        var codigo1 = r.Prop("codigo");
        m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        var otro = await OtroCodigoAsync(m, pcId);
        Assert.True(otro.Estado == HttpStatusCode.Accepted, otro.Texto);
        Assert.Contains("no-store", otro.CacheControl, StringComparison.Ordinal);
        Assert.Equal(pcId.ToString(), otro.Prop("dispositivoId"));
        var codigo2 = otro.Prop("codigo");
        Assert.NotEqual(codigo1, codigo2);
        Assert.Equal("cancelada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(primera)}"));

        // Entregada: la sucursal anula el código vigente al ejecutar la nueva (mutación 9).
        await SincronizarAsync(m);
        Assert.Equal("pendiente", await m.C.EscalarAsync($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pcId)}"));
        m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        var tercero = await OtroCodigoAsync(m, pcId);
        Assert.True(tercero.Estado == HttpStatusCode.Accepted, tercero.Texto);
        var codigo3 = tercero.Prop("codigo");
        await SincronizarAsync(m);
        Assert.Equal(1, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(pcId)}"));

        foreach (var viejo in new[] { codigo1, codigo2 })
        {
            var rechazada = await ActivarAsync(m, viejo);
            Assert.True(rechazada.Estado == HttpStatusCode.UnprocessableEntity, rechazada.Texto);
        }

        var activada = await ActivarAsync(m, codigo3);
        Assert.True(activada.Estado == HttpStatusCode.Created, activada.Texto);
        await SincronizarAsync(m);

        // Suspendida (IT-852: una activa o revocada sí se autoriza de nuevo): no hay otro código (409); una PC que no existe ni está por crear, 404.
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'suspendida' WHERE id = {Bin(pcId)}");
        var activa = await OtroCodigoAsync(m, pcId);
        Assert.Equal((HttpStatusCode.Conflict, "syn.dispositivo.transicion_invalida"), (activa.Estado, activa.Prop("codigo")));
        var ajena = await OtroCodigoAsync(m, Guid.NewGuid());
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (ajena.Estado, ajena.Prop("codigo")));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT693_4_tope_lleno_rechaza_el_alta_en_la_sucursal_y_no_crea_la_pc()
    {
        await using var m = await MontarAsync();
        m.Licencia.Llena = true;
        var r = await AltaAsync(m, "caja-693");
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var ordenId = Guid.Parse(r.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);
        await SincronizarAsync(m);
        Assert.Equal(("rechazada", "core.licencia.tope_alcanzado"), (
            await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_orden_recibida WHERE id = {Bin(ordenId)}"),
            await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(ordenId)}")));
        Assert.Equal("rechazada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(ordenId)}"));
        Assert.Equal(0, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(Guid.Parse(r.Prop("dispositivoId")))}"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ActivarAsync(m, r.Prop("codigo"))).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT693_5_el_codigo_vence_con_la_orden_y_no_con_la_hora_de_llegada()
    {
        await using var m = await MontarAsync();
        var r = await AltaAsync(m, "caja-693");
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var venceEn = r.Cuerpo.GetProperty("venceEn").GetDateTimeOffset();

        // Llega a los 10 minutos (sigue vigente) y se activa pasado venceEn: con la hora de llegada + 15 aún valdría (mutación 4).
        m.E.Sucursal.Reloj.Ahora = venceEn.AddMinutes(-5);
        await SincronizarAsync(m);
        Assert.Equal("pendiente", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(Guid.Parse(r.Prop("dispositivoId")))}"));
        m.E.Sucursal.Reloj.Ahora = venceEn.AddSeconds(1);
        var tarde = await ActivarAsync(m, r.Prop("codigo"));
        Assert.True(tarde.Estado == HttpStatusCode.UnprocessableEntity, tarde.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT693_6_sin_repetir_el_segundo_factor_403_y_ninguna_fila()
    {
        await using var m = await MontarAsync();
        var r = await AltaAsync(m, "caja-693");
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var pcId = Guid.Parse(r.Prop("dispositivoId"));
        var filas = await FilasAsync(m);

        // Mutación 7: alta y otro código crean una credencial (SPEC-SYN-003 §8.3).
        m.C.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        foreach (var sinFactor in new[] { await AltaAsync(m, "caja-693-z"), await OtroCodigoAsync(m, pcId) })
        {
            Assert.True(sinFactor.Estado == HttpStatusCode.Forbidden, sinFactor.Texto);
            Assert.Equal("portal.sesion.confirmar", sinFactor.Prop("codigo"));
        }

        Assert.Equal(filas, await FilasAsync(m));
        Assert.Equal(HttpStatusCode.OK, (await m.A.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(m.Secreto, Totp.PasoDe(m.C.Reloj.Ahora)) })).Estado);
        Assert.Equal(HttpStatusCode.Accepted, (await AltaAsync(m, "caja-693-z")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT712_2a_BR_SYN_otro_codigo_sobre_una_pc_ya_activa_en_la_sucursal_se_ejecuta_guarda_el_codigo_nuevo_sin_usar_y_deja_la_pc_activa()
    {
        await using var m = await MontarAsync();
        var r = await AltaAsync(m, "caja-712");
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var pcId = Guid.Parse(r.Prop("dispositivoId"));
        await SincronizarAsync(m);

        // La PC se activa en la sucursal con su código, pero el central aún no aplica el evento: la copia dice «pendiente».
        var activada = await ActivarAsync(m, r.Prop("codigo"));
        Assert.True(activada.Estado == HttpStatusCode.Created, activada.Texto);
        Assert.Equal("pendiente", await m.C.EscalarAsync($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pcId)}"));
        m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        var otro = await OtroCodigoAsync(m, pcId);
        Assert.True(otro.Estado == HttpStatusCode.Accepted, otro.Texto);
        var ordenId = Guid.Parse(otro.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);

        await SincronizarAsync(m);

        // IT-852 (DEC-314 decisión 2): «otro código» sobre una PC activa ya no se rechaza; se ejecuta y la PC sigue activa con su id y su nombre.
        Assert.Equal("ejecutada", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_orden_recibida WHERE id = {Bin(ordenId)}"));
        Assert.True(string.IsNullOrEmpty(await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(ordenId)}")));
        Assert.Equal("activa", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(pcId)}"));
        Assert.Equal("caja-712", await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT nombre FROM syn_dispositivo WHERE id = {Bin(pcId)}"));
        Assert.Equal(1, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(pcId)}"));
        Assert.Equal(1, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_codigo_activacion WHERE resumen = UNHEX('{Hex(otro.Prop("codigo"))}')"));
        Assert.Equal(1, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_codigo_activacion WHERE resumen = UNHEX('{Hex(otro.Prop("codigo"))}') AND usado_en IS NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT712_2b_BR_SYN_codigo_repetido_una_orden_con_el_resumen_de_otra_ya_ejecutada_se_rechaza_y_no_crea_la_pc()
    {
        await using var m = await MontarAsync();
        var r = await AltaAsync(m, "caja-712");
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var anterior = Guid.Parse(r.Cuerpo.GetProperty("orden").GetProperty("id").GetString()!);
        await SincronizarAsync(m);
        Assert.Equal("ejecutada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(anterior)}"));

        // Otra altaPc con el mismo resumen y otro dispositivo (y otro nombre, para que solo falle por el código). Al ejecutarse, la orden pierde su resumen: se repone.
        var repetida = Guid.Parse("00000000-0000-7000-8000-000000712001");
        var otraPc = Guid.Parse("00000000-0000-7000-8000-000000712101");
        m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        _ = await m.C.EjecutarSqlAsync(
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
            + $"SELECT {Bin(repetida)}, organizacion_id, empresa_id, sucursal_id, tipo, JSON_SET(cuerpo, '$.dispositivoId', '{otraPc}', '$.nombre', 'caja-712-repetida', '$.resumen', '{Hex(r.Prop("codigo"))}'), "
            + $"solicitada_por, vence_en, 'pendiente', '{m.C.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}' FROM syn_orden WHERE id = {Bin(anterior)}");

        await SincronizarAsync(m);

        Assert.Equal(("rechazada", "syn.dispositivo.codigo_repetido"), (
            await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_orden_recibida WHERE id = {Bin(repetida)}"),
            await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(repetida)}")));
        Assert.Equal(0, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(otraPc)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT825_3_alta_sobre_sucursal_inexistente_o_sin_enlace_activo_no_se_lee_como_alta_repetida_y_no_deja_filas()
    {
        await using var m = await MontarAsync();
        var filas = await FilasAsync(m);

        // Sucursal que no existe: 404 de «no existe», nunca syn.pc.alta_repetida, sin clave ni orden ni bitácora.
        var ajena = await PostAsync(m, $"/sucursales/{Guid.Parse("00000000-0000-7000-8000-000000825001")}/pcs", new { nombre = "caja-825", tipo = "caja" }, Guid.NewGuid().ToString());
        Assert.True(ajena.Estado == HttpStatusCode.NotFound, ajena.Texto);
        Assert.Equal("core.no_existe", ajena.Prop("codigo"));
        Assert.Equal(filas, await FilasAsync(m));

        // Enlace por enlazar: 409 syn.enlace.no_activo, también sin filas.
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_sucursal_enlace SET estado = 'porEnlazar' WHERE sucursal_id = {Bin(S1)} AND estado = 'activo'");
        var sinEnlace = await AltaAsync(m, "caja-825");
        Assert.True(sinEnlace.Estado == HttpStatusCode.Conflict, sinEnlace.Texto);
        Assert.Equal("syn.enlace.no_activo", sinEnlace.Prop("codigo"));
        Assert.Equal(filas, await FilasAsync(m));
    }
}

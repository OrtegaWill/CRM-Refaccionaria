using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-745 (SPEC-SYN-003 §6 y §8; pendientes de IT-712 1c e IT-737): los topes de cuerpo de las rutas del portal contra Kestrel real en el bucle local.
/// TestServer no aplica <c>RequestSizeLimit</c>; aquí el cuerpo mayor al tope se rechaza sin efecto y el justo en el tope no se rechaza por tamaño.
/// El cliente entra con contraseña y segundo factor por HTTP, con la cookie <c>__Host-portal</c> y la marca enviadas a mano y el proxy de confianza
/// <c>127.0.0.1</c> con <c>X-Forwarded-Proto: https</c>. Datos ficticios.
/// </summary>
public sealed class TopesDeCuerpoConKestrelPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Correo = "dueno.745@ficticia.invalid";
    private const string Ahora = "UTC_TIMESTAMP(3)";
    private const string Mxn = "00000000-0000-7000-8000-000000d10001";
    private const int TopeDeVersiones = 8192;
    private const int TopeDeRenombrar = 1024;
    private static readonly Guid Unidad = Guid.Parse("00000000-0000-7000-8000-000000745001");
    private static readonly Guid Lista = Guid.Parse("00000000-0000-7000-8000-000000745002");
    private static readonly Guid C1 = Guid.Parse("00000000-0000-7000-8000-000000745011");
    private static readonly Guid P1 = Guid.Parse("00000000-0000-7000-8000-000000745021");
    private static readonly Guid Pc = Guid.Parse("00000000-0000-7000-8000-000000745031");

    private sealed class Montaje(EscenarioCentral central, string archivo, HttpClient http) : IAsyncDisposable
    {
        public EscenarioCentral C { get; } = central;

        public HttpClient Http { get; } = http;

        public string? Cookie { get; set; }

        public string? Marca { get; set; }

        public async Task<(int Estado, string Texto)> EnviarAsync(HttpMethod metodo, string ruta, string? cuerpo)
        {
            using var peticion = new HttpRequestMessage(metodo, "/api/v1/portal" + ruta);
            peticion.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");
            peticion.Headers.TryAddWithoutValidation("X-Forwarded-For", "198.51.100.10");
            peticion.Headers.UserAgent.ParseAdd("NavegadorFicticio/1.0");
            if (Cookie is not null)
            {
                peticion.Headers.TryAddWithoutValidation("Cookie", "__Host-portal=" + Cookie);
            }

            if (Marca is not null)
            {
                peticion.Headers.TryAddWithoutValidation("X-Marca-Portal", Marca);
            }

            if (cuerpo is not null)
            {
                peticion.Content = new StringContent(cuerpo, Encoding.UTF8, "application/json");
            }

            using var respuesta = await Http.SendAsync(peticion);
            var texto = await respuesta.Content.ReadAsStringAsync();
            if (respuesta.Headers.TryGetValues("Set-Cookie", out var galletas) && galletas.FirstOrDefault(g => g.StartsWith("__Host-portal=", StringComparison.Ordinal)) is { } galleta)
            {
                var valor = galleta["__Host-portal=".Length..].Split(';')[0];
                Cookie = valor.Length == 0 ? null : valor;
            }

            if (respuesta.StatusCode == HttpStatusCode.OK && texto.StartsWith('{') && JsonElement.Parse(texto).TryGetProperty("marca", out var marca))
            {
                Marca = marca.GetString();
            }

            return ((int)respuesta.StatusCode, texto);
        }

        public async ValueTask DisposeAsync()
        {
            Http.Dispose();
            await C.DisposeAsync();
            File.Delete(archivo);
        }
    }

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Json(object o) => JsonSerializer.Serialize(o);

    private static Task<long> ContarAsync(Montaje m, string sql) => m.C.EscalarAsync(sql).ContinueWith(t => Convert.ToInt64(t.Result, System.Globalization.CultureInfo.InvariantCulture), TaskScheduler.Default);

    private async Task<Montaje> MontarAsync()
    {
        using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var archivo = Path.Combine(Path.GetTempPath(), "it745-" + Guid.NewGuid().ToString("N") + ".pem");
        await File.WriteAllTextAsync(archivo, clave.ExportPkcs8PrivateKeyPem());
        var c = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            ajustes: new Dictionary<string, string?>
            {
                ["Plataforma:Portal:IteracionesContrasena"] = "1000",
                ["Plataforma:Sincronizacion:Versiones:ArchivoDeClaveDeFirma"] = archivo,
            },
            servicios: s => s.AddSingleton<Plataforma.Core.Contratos.ISeccionDeVersion>(new SeccionCambianteDePrueba()),
            conKestrel: true);
        var m = new Montaje(c, archivo, new HttpClient(new SocketsHttpHandler { UseCookies = false }) { BaseAddress = c.DireccionKestrel });
        string[] sentencias =
        [
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Bin(Unidad)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'PZA', 'Pieza ficticia', 1, {Ahora})",
            $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, incluye_impuesto, activa, creado_en) VALUES ({Bin(Lista)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'GEN', 'Lista ficticia', UUID_TO_BIN('{Mxn}'), 1, 1, {Ahora})",
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES "
            + $"({Bin(C1)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'producto', 'FIC-745-1', 'Pieza ficticia', {Bin(Unidad)}, 1, 'activo', {Ahora})",
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) VALUES "
            + $"({Bin(P1)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(C1)}, {Bin(Lista)}, 120.40, '2026-11-01 06:00:00.000', 'activo', {Ahora})",
            "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, clave_publica, huella_clave, enlazado_en, creado_en, actualizado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(EscenarioDeSesion.SucursalId)}, 'activo', 'adoptar', 'clave-ficticia', UNHEX(SHA2(UUID(), 256)), {Ahora}, {Ahora}, {Ahora})",
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en) "
            + $"VALUES ({Bin(Pc)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(EscenarioDeSesion.SucursalId)}, 'caja-745', 'caja', 'activa', 'clave-ficticia', {Ahora}, {Ahora})",
        ];
        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(Correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var aceptada = await m.EnviarAsync(HttpMethod.Post, "/invitaciones/aceptar", Json(new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena }));
        Assert.Equal(201, aceptada.Estado);
        var secreto = Base32.Decodificar(JsonElement.Parse(aceptada.Texto).GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var sesion = await m.EnviarAsync(HttpMethod.Post, "/sesiones", Json(new { correo = Correo, contrasena = Contrasena }));
        Assert.True(sesion.Estado == 200, $"{sesion.Estado}: {sesion.Texto}");
        var factor = await m.EnviarAsync(HttpMethod.Post, "/sesiones/segundo-factor", Json(new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) }));
        Assert.True(factor.Estado == 200, $"{factor.Estado}: {factor.Texto}");
        return m;
    }

    private static string Publicar() => $"/versiones?empresaId={EscenarioDeSesion.EmpresaId}";

    private static async Task<string> HuellaAsync(Montaje m)
    {
        var r = await m.EnviarAsync(HttpMethod.Get, $"/versiones/borrador/diferencias?ambito=empresa&empresaId={EscenarioDeSesion.EmpresaId}", null);
        Assert.Equal(200, r.Estado);
        return JsonElement.Parse(r.Texto).GetProperty("huellaDelBorrador").GetString()!;
    }

    /// <summary>JSON válido, con espacios al final hasta medir exactamente <paramref name="total"/> bytes: la nota y el nombre tienen su propio máximo de reglas.</summary>
    private static string Valido(string json, int total) => json + new string(' ', total - Encoding.UTF8.GetByteCount(json));

    private static string CuerpoDePublicar(string huella, int total)
    {
        var sinRelleno = Encoding.UTF8.GetByteCount(Json(new { ambito = "empresa", huellaDelBorrador = huella, nota = string.Empty }));
        return Json(new { ambito = "empresa", huellaDelBorrador = huella, nota = new string('x', total - sinRelleno) });
    }

    private static string CuerpoDeNota(int total)
    {
        var sinRelleno = Encoding.UTF8.GetByteCount(Json(new { nota = string.Empty }));
        return Json(new { nota = new string('x', total - sinRelleno) });
    }

    private static string CuerpoDeNombre(int total)
    {
        var sinRelleno = Encoding.UTF8.GetByteCount(Json(new { nombre = string.Empty }));
        return Json(new { nombre = new string('x', total - sinRelleno) });
    }

    /// <summary>Rechazo por tamaño: 4xx (413) o conexión cerrada por el servidor; nunca 2xx ni 5xx. Devuelve el estado (0 si cerró la conexión).</summary>
    private static async Task<int> RechazadoAsync(Montaje m, HttpMethod metodo, string ruta, string cuerpo)
    {
        Assert.True(Encoding.UTF8.GetByteCount(cuerpo) > 0);
        try
        {
            var r = await m.EnviarAsync(metodo, ruta, cuerpo);
            Assert.InRange(r.Estado, 400, 499);
            return r.Estado;
        }
        catch (HttpRequestException)
        {
            return 0;
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT745_1_publicar_con_8_KB_mas_1_se_rechaza_y_no_crea_version()
    {
        await using var m = await MontarAsync();
        var huella = await HuellaAsync(m);
        var bitacora = await ContarAsync(m, "SELECT COUNT(*) FROM core_bitacora");

        var estado = await RechazadoAsync(m, HttpMethod.Post, Publicar(), CuerpoDePublicar(huella, TopeDeVersiones + 1));

        Assert.Equal(400, estado); // Observado (D1): RespuestasApi traduce el BadHttpRequestException de Kestrel a 400.
        Assert.Equal(0L, await ContarAsync(m, "SELECT COUNT(*) FROM syn_version_publicada"));
        Assert.Equal(bitacora, await ContarAsync(m, "SELECT COUNT(*) FROM core_bitacora"));
        var lista = await m.EnviarAsync(HttpMethod.Get, $"/versiones?ambito=empresa&empresaId={EscenarioDeSesion.EmpresaId}", null);
        Assert.Equal(0, JsonElement.Parse(lista.Texto).GetProperty("datos").GetArrayLength());
    }

    [Fact(Timeout = 300_000)]
    public async Task IT745_2_restaurar_con_8_KB_mas_1_se_rechaza_y_la_version_vigente_no_cambia()
    {
        await using var m = await MontarAsync();
        var publicada = await m.EnviarAsync(HttpMethod.Post, Publicar(), CuerpoDePublicar(await HuellaAsync(m), 300));
        Assert.True(publicada.Estado == 201, $"{publicada.Estado}: {publicada.Texto}");
        var ruta = $"/versiones/1/restaurar?ambito=empresa&empresaId={EscenarioDeSesion.EmpresaId}";

        var estado = await RechazadoAsync(m, HttpMethod.Post, ruta, CuerpoDeNota(TopeDeVersiones + 1));

        Assert.Equal(400, estado); // Observado (D1): RespuestasApi traduce el BadHttpRequestException de Kestrel a 400.
        Assert.Equal(1L, await ContarAsync(m, "SELECT COUNT(*) FROM syn_version_publicada"));
        Assert.Equal(1L, await ContarAsync(m, "SELECT COALESCE(MAX(ultimo), 0) FROM syn_version_contador"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT745_3_renombrar_con_1_KB_mas_1_se_rechaza_sin_cambiar_nombre_ni_ordenes()
    {
        await using var m = await MontarAsync();
        var ruta = $"/pcs/{Pc}/renombrar";

        var estado = await RechazadoAsync(m, HttpMethod.Post, ruta, CuerpoDeNombre(TopeDeRenombrar + 1));

        Assert.Equal(400, estado); // Observado (D1): RespuestasApi traduce el BadHttpRequestException de Kestrel a 400.
        Assert.Equal("caja-745", (string)(await m.C.EscalarAsync($"SELECT nombre FROM syn_dispositivo WHERE id = {Bin(Pc)}"))!);
        Assert.Equal(0L, await ContarAsync(m, "SELECT COUNT(*) FROM syn_orden"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT745_4_con_el_cuerpo_justo_en_el_tope_las_rutas_responden_desde_el_manejador_y_no_con_el_rechazo_por_tamano()
    {
        await using var m = await MontarAsync();
        var huella = await HuellaAsync(m);

        // 201: solo el manejador publica; el rechazo por tamaño daría 400 (IT745_1). Restaurar la 1 cuando ya es la vigente responde 200 sin versión nueva: también solo sale del manejador.
        var publicar = await m.EnviarAsync(HttpMethod.Post, Publicar(), Valido(Json(new { ambito = "empresa", huellaDelBorrador = huella, nota = "Justo en el tope" }), TopeDeVersiones));
        Assert.True(publicar.Estado == 201, $"{publicar.Estado}: {publicar.Texto}");
        var restaurar = await m.EnviarAsync(HttpMethod.Post, $"/versiones/1/restaurar?ambito=empresa&empresaId={EscenarioDeSesion.EmpresaId}", Valido(Json(new { nota = "Justo en el tope" }), TopeDeVersiones));
        Assert.True(restaurar.Estado == 200, $"{restaurar.Estado}: {restaurar.Texto}");
        Assert.Equal(1L, await ContarAsync(m, "SELECT COUNT(*) FROM syn_version_publicada"));
        var renombrar = await m.EnviarAsync(HttpMethod.Post, $"/pcs/{Pc}/renombrar", Valido(Json(new { nombre = "caja-745-nueva" }), TopeDeRenombrar));
        Assert.True(renombrar.Estado == 202, $"{renombrar.Estado}: {renombrar.Texto}");
        Assert.Equal(1L, await ContarAsync(m, "SELECT COUNT(*) FROM syn_orden"));
    }
}

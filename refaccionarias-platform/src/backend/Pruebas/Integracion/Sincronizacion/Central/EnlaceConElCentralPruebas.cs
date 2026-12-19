using System.Buffers.Text;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>IT-406 (SYN-01): central simulado y enlace de la sucursal. Criterios 1, 3 a 10 y 12. Literales propios (L4); datos ficticios.</summary>
public sealed class EnlaceConElCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string AltaNoValida = "syn.enlace.alta_no_valida";
    private const string NoValido = "syn.enlace.no_valido";
    private static readonly Guid S1 = Guid.Parse("00000000-0000-7000-8000-00000000f003");
    private static readonly Guid S2 = Guid.Parse("00000000-0000-7000-8000-00000000f004");

    private Task<EscenarioCentral> CentralAsync() => EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static string SinCorrelacion(string texto)
    {
        var cuerpo = JsonElement.Parse(texto);
        return string.Join("|", cuerpo.EnumerateObject().Where(p => p.Name != "correlacion").Select(p => p.Name + "=" + p.Value.GetRawText()));
    }

    private static async Task<(Guid EnlaceId, ServidorDePrueba Servidor)> EnlazadoAsync(EscenarioCentral c, Guid sucursalId)
    {
        var codigo = await c.CodigoAsync(sucursalId);
        var servidor = new ServidorDePrueba();
        var alta = await c.AltaConIdentidadAsync(
            codigo.Codigo, servidor.ClavePublica, new { organizacionId = EscenarioDeSesion.OrganizacionId, empresaId = EscenarioDeSesion.EmpresaId, sucursalId }); // identidad de la sucursal del código (DEC-293)
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        return (Guid.Parse(alta.Cuerpo.GetProperty("enlaceId").GetString()!), servidor);
    }

    private static async Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> AccederAsync(EscenarioCentral c, Guid enlaceId, ServidorDePrueba firmante)
    {
        var desafio = await c.DesafioAsync(enlaceId);
        return await c.AccesoAsync(enlaceId, desafio, firmante.Firmar(desafio));
    }

    [Fact]
    public async Task IT406_1_el_central_migra_lo_mismo_que_la_sucursal_responde_la_salud_y_no_tiene_rutas_de_operacion()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        const string esquema = "SELECT GROUP_CONCAT(CONCAT(table_name, '.', column_name) ORDER BY table_name, column_name SEPARATOR ',') FROM information_schema.columns WHERE table_schema = DATABASE()";
        var delCentral = (string)(await c.EscalarAsync("SET SESSION group_concat_max_len = 4194304; " + esquema))!;
        var deLaSucursal = (string)(await sucursal.ConsultarEscalarAsync<string>("SET SESSION group_concat_max_len = 4194304; " + esquema))!;
        Assert.Contains("syn_sucursal_enlace.huella_clave", delCentral, StringComparison.Ordinal);
        Assert.Equal(deLaSucursal, delCentral);

        using var salud = await c.Cliente.GetAsync("/api/v1/salud");
        Assert.Equal(HttpStatusCode.OK, salud.StatusCode);
        Assert.Contains("\"modo\":\"central\"", await salud.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync("/api/v1/syn/dispositivos", new { nombre = "pc", tipo = "caja" })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync("/api/v1/syn/activacion", new { codigo = "12345678" })).Estado);
    }

    [Fact]
    public async Task IT406_3_alta_feliz_con_codigo_adoptar_deja_el_enlace_activo_con_la_clave_publica()
    {
        await using var c = await CentralAsync();
        var codigo = await c.CodigoAsync(S1, "adoptar");
        using var servidor = new ServidorDePrueba();

        var alta = await c.AltaAsync(codigo.Codigo, servidor.ClavePublica);

        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.Equal(codigo.EnlaceId.ToString(), alta.Cuerpo.GetProperty("enlaceId").GetString());
        Assert.Equal("00000000-0000-7000-8000-00000000f001", alta.Cuerpo.GetProperty("organizacionId").GetString());
        Assert.Equal("00000000-0000-7000-8000-00000000f002", alta.Cuerpo.GetProperty("empresaId").GetString());
        Assert.Equal("00000000-0000-7000-8000-00000000f003", alta.Cuerpo.GetProperty("sucursalId").GetString());
        Assert.Equal("adoptar", alta.Cuerpo.GetProperty("modo").GetString());
        Assert.Equal(1, alta.Cuerpo.GetProperty("epoca").GetInt32());
        Assert.Equal("activo", await c.EscalarAsync($"SELECT estado FROM syn_sucursal_enlace WHERE id = UUID_TO_BIN('{codigo.EnlaceId}')"));
        Assert.Contains(servidor.X, (string)(await c.EscalarAsync($"SELECT clave_publica FROM syn_sucursal_enlace WHERE id = UUID_TO_BIN('{codigo.EnlaceId}')"))!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IT406_4_codigo_usado_vencido_inexistente_mal_formado_o_clave_no_p256_dan_el_mismo_422()
    {
        await using var c = await CentralAsync();
        var usado = await c.CodigoAsync(S1);
        using var servidor = new ServidorDePrueba();
        Assert.Equal(HttpStatusCode.Created, (await c.AltaAsync(usado.Codigo, servidor.ClavePublica)).Estado);
        var porVencer = await c.CodigoAsync(S1); // cambio de equipo sobre S1: solo lo invalida el vencimiento
        var otro = await c.CodigoAsync(S2);
        var usadoOtraVez = await c.AltaAsync(usado.Codigo, servidor.ClavePublica); // aún vigente: solo lo rechaza el «un solo uso»
        var noP256 = await c.AltaAsync(otro.Codigo, new { kty = "EC", crv = "P-384", x = servidor.X, y = servidor.Y }); // código vigente
        c.Reloj.Avanzar(TimeSpan.FromMinutes(16));

        var respuestas = new[]
        {
            usadoOtraVez,
            await c.AltaAsync(porVencer.Codigo, servidor.ClavePublica),
            await c.AltaAsync(usado.Codigo == "40404040" ? "40404041" : "40404040", servidor.ClavePublica),
            await c.AltaAsync("12ab", servidor.ClavePublica),
            noP256,
        };

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado));
        Assert.All(respuestas, r => Assert.Equal(AltaNoValida, r.Cuerpo.GetProperty("codigo").GetString()));
        Assert.Single(respuestas.Select(r => SinCorrelacion(r.Texto)).Distinct());
    }

    [Fact]
    public async Task IT406_5_tras_cinco_fallos_del_mismo_origen_ni_el_codigo_correcto_sirve_hasta_15_minutos_despues()
    {
        await using var c = await CentralAsync();
        using var servidor = new ServidorDePrueba();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.AltaAsync($"7070707{i}", servidor.ClavePublica)).Estado);
        }

        c.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var correcto = await c.CodigoAsync(S1);
        var sexto = await c.AltaAsync(correcto.Codigo, servidor.ClavePublica);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sexto.Estado);
        Assert.Equal(AltaNoValida, sexto.Cuerpo.GetProperty("codigo").GetString());

        c.Reloj.Avanzar(TimeSpan.FromMinutes(14));
        Assert.Equal(HttpStatusCode.Created, (await c.AltaAsync(correcto.Codigo, servidor.ClavePublica)).Estado);
    }

    [Fact]
    public async Task IT406_5_cinco_fallos_con_el_mismo_codigo_desde_origenes_distintos_bloquean_el_codigo_aun_con_clave_valida()
    {
        await using var c = await CentralAsync();
        using var servidor = new ServidorDePrueba();
        var codigo = await c.CodigoAsync(S1);
        var noP256 = new { kty = "EC", crv = "P-384", x = servidor.X, y = servidor.Y };
        for (var i = 1; i <= 5; i++)
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await c.AltaDesdeAsync($"198.51.100.{i}", codigo.Codigo, noP256)).Estado);
        }

        // Sexto intento desde un origen nuevo, con el código vigente y una clave válida: lo frena el límite por código, con el 422 uniforme.
        var sexto = await c.AltaDesdeAsync("198.51.100.6", codigo.Codigo, servidor.ClavePublica);
        var inexistente = await c.AltaDesdeAsync("198.51.100.7", "40404040", servidor.ClavePublica);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sexto.Estado);
        Assert.Equal(AltaNoValida, sexto.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(SinCorrelacion(inexistente.Texto), SinCorrelacion(sexto.Texto));
        Assert.Equal("porEnlazar", await c.EscalarAsync("SELECT estado FROM syn_sucursal_enlace"));

        // A los 15 minutos el código ya venció con la espera (vida y espera son de 15 minutos): uno nuevo de la misma sucursal entra.
        c.Reloj.Avanzar(TimeSpan.FromMinutes(15));
        var nuevo = await c.CodigoAsync(S1);
        Assert.Equal(HttpStatusCode.Created, (await c.AltaDesdeAsync("198.51.100.6", nuevo.Codigo, servidor.ClavePublica)).Estado);
    }

    /// <summary>
    /// Espera a que <paramref name="cuantas"/> sesiones de la base del central estén detenidas: en un candado con nombre (GET_LOCK) o en una
    /// consulta que lleva un segundo o más (la fila retenida). <c>innodb_trx</c> no muestra la espera de las transacciones de la aplicación.
    /// El resultado no depende de la espera: mientras la fila esté retenida ninguna alta puede terminar.
    /// </summary>
    private static async Task EsperarDetenidasAsync(string cadena, int cuantas)
    {
        await using var observador = new MySqlConnection(cadena);
        await observador.OpenAsync();
        await using var consulta = new MySqlCommand(
            "SELECT COUNT(*) FROM information_schema.processlist p WHERE p.db = DATABASE() AND p.id <> CONNECTION_ID() "
            + "AND (p.state = 'User lock' OR (p.command = 'Query' AND p.time >= 1))",
            observador);
        var limite = DateTime.UtcNow.AddSeconds(8); // menos que la espera de GET_LOCK del candado (10 s)
        while (Convert.ToInt32(await consulta.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) < cuantas)
        {
            if (DateTime.UtcNow > limite)
            {
                // Falla limpia en vez de colgarse (DEC-103): deja ver en qué estaba cada sesión de la base.
                await using var estado = new MySqlCommand(
                    "SELECT GROUP_CONCAT(CONCAT(p.id, ':', IFNULL(p.state, ''), ':', IFNULL(t.trx_state, ''), ':', LEFT(IFNULL(p.info, ''), 60)) SEPARATOR ' | ') FROM information_schema.processlist p LEFT JOIN information_schema.innodb_trx t ON t.trx_mysql_thread_id = p.id WHERE p.db = DATABASE()",
                    observador);
                Assert.Fail($"No se detuvieron {cuantas} sesiones: {await estado.ExecuteScalarAsync()}");
            }

            await Task.Delay(20);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task IT406_6_dos_altas_simultaneas_con_el_mismo_codigo_una_gana_y_la_otra_recibe_422()
    {
        await using var c = await CentralAsync();
        var codigo = await c.CodigoAsync(S1);
        using var a = new ServidorDePrueba();
        using var b = new ServidorDePrueba();

        // Candado sostenido: la prueba retiene la fila del código; las dos altas salen juntas (barrera) y quedan detenidas en la base
        // (en la fila o en el candado por origen) antes de que se suelte. Sin la serialización y el «un solo uso», las dos ganan siempre.
        await using var retenedor = new MySqlConnection(c.Cadena);
        await retenedor.OpenAsync();
        await using var retencion = await retenedor.BeginTransactionAsync();
        await using (var fila = new MySqlCommand("SELECT id FROM syn_codigo_enlace WHERE usado_en IS NULL FOR UPDATE", retenedor, retencion))
        {
            Assert.NotNull(await fila.ExecuteScalarAsync());
        }

        var barrera = new Barrier(2);
        Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> Lanzar(ServidorDePrueba s) => Task.Run(async () =>
        {
            barrera.SignalAndWait(TimeSpan.FromSeconds(30));
            return await c.AltaAsync(codigo.Codigo, s.ClavePublica);
        });

        var altas = new[] { Lanzar(a), Lanzar(b) };
        await EsperarDetenidasAsync(c.Cadena, 2);
        await retencion.RollbackAsync();
        var resultados = await Task.WhenAll(altas);

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity], resultados.Select(r => r.Estado).Order());
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_sucursal_enlace"));
        Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_codigo_enlace WHERE usado_en IS NOT NULL"));
        var ganador = resultados[0].Estado == HttpStatusCode.Created ? a : b;
        Assert.Contains(ganador.X, (string)(await c.EscalarAsync("SELECT clave_publica FROM syn_sucursal_enlace"))!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IT406_7_desafio_de_un_solo_uso_firma_valida_da_token_y_ningun_secreto_queda_en_claro()
    {
        await using var c = await CentralAsync();
        var codigo = await c.CodigoAsync(S1);
        using var servidor = new ServidorDePrueba();
        using var intruso = new ServidorDePrueba();
        Assert.Equal(HttpStatusCode.Created, (await c.AltaAsync(codigo.Codigo, servidor.ClavePublica)).Estado);

        var desafio = await c.DesafioAsync(codigo.EnlaceId);
        Assert.Equal(32, Base64Url.DecodeFromChars(desafio).Length);
        var firma = servidor.Firmar(desafio);
        var acceso = await c.AccesoAsync(codigo.EnlaceId, desafio, firma);
        Assert.Equal(HttpStatusCode.OK, acceso.Estado);
        var token = acceso.Cuerpo.GetProperty("token").GetString()!;
        Assert.Equal(32, Base64Url.DecodeFromChars(token).Length);

        var repetido = await c.AccesoAsync(codigo.EnlaceId, desafio, firma);
        Assert.Equal((HttpStatusCode.Forbidden, NoValido), (repetido.Estado, repetido.Cuerpo.GetProperty("codigo").GetString()));
        var otraClave = await AccederAsync(c, codigo.EnlaceId, intruso);
        Assert.Equal((HttpStatusCode.Forbidden, NoValido), (otraClave.Estado, otraClave.Cuerpo.GetProperty("codigo").GetString()));
        var porVencer = await c.DesafioAsync(codigo.EnlaceId);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(61));
        Assert.Equal(HttpStatusCode.Forbidden, (await c.AccesoAsync(codigo.EnlaceId, porVencer, servidor.Firmar(porVencer))).Estado);

        Assert.NotNull((await c.VerificarTokenAsync(token)).Valor);
        Assert.Empty(await EscenarioCentral.TablasQueContienenAsync(c.Cadena, token));
        Assert.Empty(await EscenarioCentral.TablasQueContienenAsync(c.Cadena, codigo.Codigo));
        Assert.Empty(await EscenarioCentral.TablasQueContienenAsync(c.Cadena, desafio));

        // Tampoco sus 32 bytes en crudo: lo guardado es el SHA-256 del texto y nada más.
        var crudo = Convert.ToHexString(Base64Url.DecodeFromChars(token));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM syn_token_enlace WHERE resumen = UNHEX(SHA2('{token}', 256))"));
        Assert.Equal(0L, await c.EscalarAsync($"SELECT COUNT(*) FROM syn_token_enlace WHERE resumen = UNHEX('{crudo}') OR INSTR(HEX(resumen), '{crudo}') > 0"));
    }

    [Fact]
    public async Task IT406_8_suspendido_y_revocado_niegan_el_acceso_reactivar_lo_devuelve_y_todo_queda_en_bitacora()
    {
        await using var c = await CentralAsync();
        var (enlace, servidor) = await EnlazadoAsync(c, S1);
        using var _ = servidor;

        var antes = await c.DesafioAsync(enlace);
        Assert.True((await c.CambiarAsync("suspender", enlace)).EsCorrecto);
        var suspendido = await c.AccesoAsync(enlace, antes, servidor.Firmar(antes));
        Assert.Equal((HttpStatusCode.Forbidden, "syn.enlace.suspendido"), (suspendido.Estado, suspendido.Cuerpo.GetProperty("codigo").GetString()));

        Assert.True((await c.CambiarAsync("reactivar", enlace)).EsCorrecto);
        Assert.Equal(HttpStatusCode.OK, (await AccederAsync(c, enlace, servidor)).Estado);

        var previo = await c.DesafioAsync(enlace);
        Assert.True((await c.CambiarAsync("revocar", enlace)).EsCorrecto);
        var revocado = await c.AccesoAsync(enlace, previo, servidor.Firmar(previo));
        Assert.Equal((HttpStatusCode.Forbidden, "syn.enlace.revocado"), (revocado.Estado, revocado.Cuerpo.GetProperty("codigo").GetString()));
        var reactivarRevocado = await c.CambiarAsync("reactivar", enlace);
        Assert.Equal("syn.enlace.transicion_invalida", reactivarRevocado.Error!.Codigo);

        Assert.Equal(
            "reactivar,revocar,suspender",
            await c.EscalarAsync($"SELECT GROUP_CONCAT(accion ORDER BY accion SEPARATOR ',') FROM core_bitacora WHERE entidad = 'enlace' AND entidad_id = UUID_TO_BIN('{enlace}') AND usuario_id = UUID_TO_BIN('{EscenarioCentral.AdministradorId}') AND accion <> 'codigo'"));
    }

    [Fact]
    public async Task IT406_9_cambio_de_equipo_la_clave_anterior_ya_no_obtiene_token_y_la_nueva_si()
    {
        await using var c = await CentralAsync();
        var (enlace, viejo) = await EnlazadoAsync(c, S1);
        using var _ = viejo;
        var tokenViejo = (await AccederAsync(c, enlace, viejo)).Cuerpo.GetProperty("token").GetString()!;

        var codigo = await c.CodigoAsync(S1);
        Assert.Equal(enlace, codigo.EnlaceId);
        using var nuevo = new ServidorDePrueba();
        Assert.Equal(HttpStatusCode.Created, (await c.AltaAsync(codigo.Codigo, nuevo.ClavePublica)).Estado);

        Assert.Equal(HttpStatusCode.Forbidden, (await AccederAsync(c, enlace, viejo)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await AccederAsync(c, enlace, nuevo)).Estado);
        Assert.Null((await c.VerificarTokenAsync(tokenViejo)).Valor);
    }

    [Fact]
    public async Task IT406_10_la_identidad_del_token_sale_del_enlace_y_la_clave_de_otro_no_sirve()
    {
        await using var c = await CentralAsync();
        var (enlaceA, a) = await EnlazadoAsync(c, S1);
        var (_, b) = await EnlazadoAsync(c, S2);
        using var ca = a;
        using var cb = b;

        Assert.Equal(HttpStatusCode.Forbidden, (await AccederAsync(c, enlaceA, b)).Estado);

        var desafio = await c.DesafioAsync(enlaceA);
        var acceso = await c.AccesoAsync(enlaceA, desafio, a.Firmar(desafio), new { enlaceId = enlaceA, desafio, firma = a.Firmar(desafio), sucursalId = S2, empresaId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.OK, acceso.Estado);
        Assert.Equal(S1.ToString(), acceso.Cuerpo.GetProperty("sucursalId").GetString());
        var identidad = (await c.VerificarTokenAsync(acceso.Cuerpo.GetProperty("token").GetString()!)).Valor!;
        Assert.Equal((enlaceA, S1, EscenarioDeSesion.EmpresaId), (identidad.EnlaceId, identidad.SucursalId, identidad.EmpresaId));
    }

    [Fact]
    public async Task IT406_12_enlazar_central_deja_el_enlace_y_repetirlo_se_rechaza_sin_cambiar_nada()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var carpeta = Directory.CreateTempSubdirectory("it406-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            Action<WebApplicationBuilder> entorno = constructor =>
            {
                constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Plataforma:BaseDatos:CadenaConexion"] = sucursal.Cadena,
                    ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                    ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                    ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = archivo,
                });
                c.ServiciosDeSucursal()(constructor.Services);
                constructor.Services.AddSingleton<IReloj>(c.Reloj);
            };
            var codigo = await c.CodigoAsync(S1);
            using var salida = new StringWriter();
            using var errores = new StringWriter();

            await File.WriteAllTextAsync(archivo + ".tmp", "resto de un intento anterior"); // con el modo de siempre (644 por la máscara)
            var primero = await ComandosDelServidor.EjecutarAsync(["enlazar-central", "--url", EscenarioCentral.Url, "--codigo", codigo.Codigo], salida, errores, entorno);

            Assert.True(primero == 0, errores.ToString());
            Assert.True(File.Exists(archivo));
            Assert.False(File.Exists(archivo + ".tmp"));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(archivo)); // 600
            }

            Assert.Contains("-----BEGIN PRIVATE KEY-----", await File.ReadAllTextAsync(archivo), StringComparison.Ordinal);
            var huellaCentral = Convert.ToHexString((byte[])(await c.EscalarAsync("SELECT huella_clave FROM syn_sucursal_enlace"))!);
            Assert.Equal(huellaCentral, await sucursal.ConsultarEscalarAsync<string>("SELECT HEX(huella_clave) FROM syn_enlace"));
            Assert.Equal(codigo.EnlaceId.ToString(), await sucursal.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM syn_enlace"));

            var otro = await c.CodigoAsync(S1);
            var llamadas = c.Red.Llamadas;
            var segundo = await ComandosDelServidor.EjecutarAsync(["enlazar-central", "--url", EscenarioCentral.Url, "--codigo", otro.Codigo], salida, errores, entorno);

            Assert.NotEqual(0, segundo);
            Assert.Contains("syn.enlace.ya_enlazada", errores.ToString(), StringComparison.Ordinal);
            Assert.Equal(llamadas, c.Red.Llamadas);
            Assert.Equal(1L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
            Assert.Equal(huellaCentral, Convert.ToHexString((byte[])(await c.EscalarAsync("SELECT huella_clave FROM syn_sucursal_enlace"))!));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task IT406_12_si_otro_enlace_gana_mientras_responde_el_central_la_clave_del_vigente_no_se_sustituye()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var carpeta = Directory.CreateTempSubdirectory("it406-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            Action<WebApplicationBuilder> entorno = constructor =>
            {
                constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Plataforma:BaseDatos:CadenaConexion"] = sucursal.Cadena,
                    ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                    ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                    ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = archivo,
                });
                c.ServiciosDeSucursal()(constructor.Services);
                constructor.Services.AddSingleton<IReloj>(c.Reloj);
            };
            var codigo = await c.CodigoAsync(S1);
            var puerta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            c.Red.Retraso = puerta;
            using var salida = new StringWriter();
            using var errores = new StringWriter();

            // La primera comprobación pasa (no hay enlace); mientras el central responde, otro enlace queda vigente con su clave.
            var enlazar = ComandosDelServidor.EjecutarAsync(["enlazar-central", "--url", EscenarioCentral.Url, "--codigo", codigo.Codigo], salida, errores, entorno);
            while (c.Red.Llamadas == 0)
            {
                Assert.False(enlazar.IsCompleted, errores.ToString());
                await Task.Delay(20);
            }

            const string ClaveVigente = "clave del enlace vigente (ficticia)";
            await File.WriteAllTextAsync(archivo, ClaveVigente);
            await sucursal.EjecutarAsync(
                "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, creado_en, actualizado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), 'https://otro.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
                + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'adoptar', UNHEX(SHA2('otra', 256)), 1, 'enlazado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
            puerta.SetResult();

            Assert.NotEqual(0, await enlazar);
            Assert.Contains("syn.enlace.ya_enlazada", errores.ToString(), StringComparison.Ordinal);
            Assert.Equal(ClaveVigente, await File.ReadAllTextAsync(archivo));
            Assert.Equal(1L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
        }
        finally
        {
            c.Red.Retraso = null;
            carpeta.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task IT406_red_cortada_al_enlazar_no_deja_nada_en_la_sucursal()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: c.ServiciosDeSucursal()));
        var codigo = await c.CodigoAsync(S1);
        c.Red.Cortada = true;

        await using var alcance = sucursal.Servicios.CreateAsyncScope();
        var resultado = await alcance.ServiceProvider.GetRequiredService<EnlazarSucursal>().EjecutarAsync(EscenarioCentral.Url, codigo.Codigo, CancellationToken.None);

        Assert.Equal("syn.enlace.central_no_disponible", resultado.Error!.Codigo);
        Assert.Equal(0L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
        Assert.Equal("porEnlazar", await c.EscalarAsync("SELECT estado FROM syn_sucursal_enlace"));
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-854 (SPEC-SYN-001 §5, §7 y §9, fase 2; ADR-018; DEC-314; CA-314-09): <c>POST /syn/activacion/movil</c> y su única descarga, contra Kestrel
/// real, y el guion <c>syn/0029</c> con su reversa. Los certificados los emite el servidor al correr; literales propios (L4); datos ficticios.
/// </summary>
public sealed class ActivacionDeMovilPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/syn/activacion/movil";

    /// <summary>pbeWithSHAAnd3-KeyTripleDES-CBC (1.2.840.113549.1.12.1.3), en DER.</summary>
    private static readonly byte[] Oid3Des = [0x06, 0x0A, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x0C, 0x01, 0x03];

    private static Task<RespuestaHttp> ActivarAsync(MontajeConCertificadoDeCliente m, object cuerpo) => m.EnviarAsync(HttpMethod.Post, Ruta, null, null, null, cuerpo);

    private static async Task<(HttpStatusCode Estado, byte[] Bytes, string? Tipo, string? Nombre, string? Cache)> DescargarAsync(MontajeConCertificadoDeCliente m, string ruta)
    {
        using var cliente = m.Cliente(null);
        using var r = await cliente.GetAsync(ruta);
        return (r.StatusCode, await r.Content.ReadAsByteArrayAsync(), r.Content.Headers.ContentType?.MediaType, r.Content.Headers.ContentDisposition?.FileName, r.Headers.CacheControl?.ToString());
    }

    /// <summary>Activa desde la dirección de loopback dada: el servidor ve ese origen (<c>RemoteIpAddress</c>).</summary>
    private static async Task<(HttpStatusCode Estado, string Texto)> ActivarDesdeAsync(MontajeConCertificadoDeCliente m, string origen, object cuerpo)
    {
        using var manejador = new SocketsHttpHandler { UseCookies = false };

        // El certificado del servidor es el efímero del montaje; la conexión no sale del equipo.
        manejador.SslOptions.RemoteCertificateValidationCallback = (_, recibido, _, _) => recibido is not null && recibido.Subject == "CN=127.0.0.1";
        manejador.ConnectCallback = async (contexto, cancelacion) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            try
            {
                socket.Bind(new IPEndPoint(IPAddress.Parse(origen), 0));
                await socket.ConnectAsync(contexto.DnsEndPoint, cancelacion);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        };
        using var cliente = new HttpClient(manejador) { BaseAddress = m.Direccion, Timeout = TimeSpan.FromSeconds(60) };
        using var respuesta = await cliente.PostAsJsonAsync(Ruta, cuerpo);
        return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
    }

    private static void AssertRechazoUniforme((HttpStatusCode Estado, string Texto) r)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{(int)r.Estado}: {r.Texto}");
        Assert.Contains("\"syn.activacion.no_valida\"", r.Texto, StringComparison.Ordinal);
    }

    /// <summary>El equipo sigue pendiente y su código, sin usar.</summary>
    private static async Task AssertSinUsarAsync(EscenarioDeSesion e, string id)
    {
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{ActivacionDeEquipoPruebas.DePc(id)} AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NULL"));
    }

    private static void AssertNoExiste((HttpStatusCode Estado, byte[] Bytes, string? Tipo, string? Nombre, string? Cache) r)
    {
        Assert.Equal(HttpStatusCode.NotFound, r.Estado);
        Assert.Contains("\"core.no_existe\"", Encoding.UTF8.GetString(r.Bytes), StringComparison.Ordinal);
    }

    private static void AssertRechazoUniforme(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{r.Numero}: {r.Texto}");
        Assert.Equal("syn.activacion.no_valida", r.Codigo);
    }

    private static X509Certificate2 Abrir(byte[] p12, string contrasena) => X509CertificateLoader.LoadPkcs12(p12, contrasena, X509KeyStorageFlags.Exportable);

    /// <summary>Un móvil autorizado con su archivo ya descargado y abierto con la contraseña de la respuesta.</summary>
    private static async Task<(string Id, X509Certificate2 Certificado)> AutorizarAsync(MontajeConCertificadoDeCliente m, string codigo)
    {
        var r = await ActivarAsync(m, new { codigo, plataforma = "android" });
        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        var archivo = await DescargarAsync(m, r.Propiedad("descarga")!);
        Assert.Equal(HttpStatusCode.OK, archivo.Estado);
        return (r.Propiedad("dispositivoId")!, Abrir(archivo.Bytes, r.Propiedad("contrasena")!));
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_09_android_descarga_un_p12_3DES_una_sola_vez_y_la_segunda_da_404()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, await e.AdministradorAsync(), "Teléfono 1", "movil");

        var r = await ActivarAsync(m, new { codigo, plataforma = "android", huella = new string('A', 64) });

        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        Assert.Equal(id, r.Propiedad("dispositivoId"));
        var contrasena = r.Propiedad("contrasena")!;
        Assert.True(contrasena.Length >= 12, $"la contraseña tiene {contrasena.Length} caracteres; el mínimo es 12");
        Assert.Matches("^[A-HJ-NP-Za-km-np-z2-9]+$", contrasena);
        var descarga = r.Propiedad("descarga")!;
        Assert.Matches("^/api/v1/syn/activacion/movil/[0-9A-F]{64}$", descarga);

        var primera = await DescargarAsync(m, descarga);
        var segunda = await DescargarAsync(m, descarga);

        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        Assert.Equal("application/x-pkcs12", primera.Tipo);
        Assert.Equal("equipo.p12", primera.Nombre);
        Assert.Equal("no-store", primera.Cache);
        Assert.True(primera.Bytes.AsSpan().IndexOf(Oid3Des) >= 0, "el .p12 no usa 3DES");
        AssertNoExiste(segunda);
        AssertNoExiste(await DescargarAsync(m, $"{Ruta}/{new string('0', 64)}"));

        using var certificado = Abrir(primera.Bytes, contrasena);
        Assert.True(certificado.HasPrivateKey);
        Assert.Equal(2048, certificado.GetRSAPublicKey()!.KeySize);
        Assert.Equal(9999, certificado.NotAfter.ToUniversalTime().Year);
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo",
            $"{ActivacionDeEquipoPruebas.DePc(id)} AND estado = 'activa' AND proteccion = 'archivo' AND sistema = 'Android' AND HEX(huella) = '{ActivacionDeEquipoPruebas.Hex(certificado)}'"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NOT NULL"));
        Assert.Equal(1L, await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND accion = 'activar' AND entidad_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1L, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'syn.pc.actualizada' AND cuerpo ->> '$.id' = '{id}' AND cuerpo ->> '$.estado' = 'activa'"));

        // El código ya se usó: no autoriza otro teléfono.
        AssertRechazoUniforme(await ActivarAsync(m, new { codigo, plataforma = "android" }));
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_09_de_varias_descargas_a_la_vez_solo_una_recibe_el_archivo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (_, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, await e.AdministradorAsync(), "Teléfono 1", "movil");
        var descarga = (await ActivarAsync(m, new { codigo, plataforma = "android" })).Propiedad("descarga")!;

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => DescargarAsync(m, descarga))));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.Equal(5, respuestas.Count(r => r.Estado == HttpStatusCode.NotFound));
    }

    [Fact(Timeout = 240_000)]
    public async Task CA_314_09_la_descarga_vale_antes_de_5_minutos_y_a_los_5_minutos_da_404()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (_, codigoA) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Teléfono 1", "movil");
        var (_, codigoB) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Teléfono 2", "movil");
        var aTiempo = (await ActivarAsync(m, new { codigo = codigoA, plataforma = "android" })).Propiedad("descarga")!;
        var tarde = (await ActivarAsync(m, new { codigo = codigoB, plataforma = "android" })).Propiedad("descarga")!;

        e.Reloj.Avanzar(TimeSpan.FromSeconds(290));
        Assert.Equal(HttpStatusCode.OK, (await DescargarAsync(m, aTiempo)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(11));
        AssertNoExiste(await DescargarAsync(m, tarde));
    }

    [Fact(Timeout = 240_000)]
    public async Task El_perfil_de_iOS_lleva_el_p12_sin_su_contrasena_y_abre_con_la_de_la_respuesta()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, await e.AdministradorAsync(), "Tableta 1", "tableta");
        var r = await ActivarAsync(m, new { codigo, plataforma = "ios" });
        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        var contrasena = r.Propiedad("contrasena")!;

        var perfil = await DescargarAsync(m, r.Propiedad("descarga")!);

        Assert.Equal("application/x-apple-aspen-config", perfil.Tipo);
        Assert.Equal("equipo.mobileconfig", perfil.Nombre);
        var texto = Encoding.UTF8.GetString(perfil.Bytes);
        Assert.StartsWith("<?xml", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(contrasena, texto, StringComparison.Ordinal);
        using var lector = System.Xml.XmlReader.Create(new StringReader(texto), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore });
        var documento = XDocument.Load(lector);
        Assert.Contains(documento.Descendants("string"), s => s.Value == "com.apple.security.pkcs12");
        Assert.Contains(documento.Descendants("string"), s => s.Value == $"plataforma.equipo.{id}");
        var p12 = Convert.FromBase64String(documento.Descendants("data").Single().Value);
        Assert.True(p12.AsSpan().IndexOf(Oid3Des) >= 0, "el .p12 no usa 3DES");
        using var certificado = Abrir(p12, contrasena);
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo",
            $"{ActivacionDeEquipoPruebas.DePc(id)} AND estado = 'activa' AND sistema = 'iOS' AND HEX(huella) = '{ActivacionDeEquipoPruebas.Hex(certificado)}'"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("movil")]
    [InlineData("tableta")]
    public async Task La_huella_del_p12_entregado_entra_por_TLS_y_el_tipo_con_asterisco_pasa_el_canal(string tipo)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, await e.AdministradorAsync(), "Equipo 1", tipo);
        var (autorizado, certificado) = await AutorizarAsync(m, codigo);
        using (certificado)
        {
            Assert.Equal(id, autorizado);
            var equipo = await ActivacionDeEquipoPruebas.EquipoAsync(m, certificado);
            Assert.True(equipo.Cuerpo.GetProperty("autorizado").GetBoolean(), equipo.Texto);
            Assert.Equal(id, equipo.Propiedad("dispositivoId"));
            Assert.Equal(tipo, equipo.Propiedad("tipo"));

            await e.CrearUsuarioConRolAsync("vendedora", [PermisosDeInventarios.ExistenciaConsultar]);
            var sesion = await m.EnviarAsync(
                HttpMethod.Post, "/api/v1/core/sesiones", certificado, null, null, new { nombreAcceso = "vendedora", contrasena = EscenarioDeSesion.Contrasena });
            Assert.True(sesion.Estado == HttpStatusCode.OK, $"{sesion.Numero}: {sesion.Texto}");
            var acceso = sesion.Cuerpo.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;

            var conCertificado = await m.EnviarAsync(HttpMethod.Get, "/api/v1/inv/almacenes", certificado, acceso);
            Assert.True(conCertificado.Estado == HttpStatusCode.OK, $"{conCertificado.Numero}: {conCertificado.Texto}");
            Assert.Equal(HttpStatusCode.Forbidden, (await m.EnviarAsync(HttpMethod.Get, "/api/v1/inv/almacenes", null, acceso)).Estado);
        }
    }

    [Theory(Timeout = 240_000)]
    [InlineData("android")]
    [InlineData("ios")]
    public async Task El_archivo_y_su_contrasena_no_quedan_en_el_registro_ni_en_la_base(string plataforma)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        using var registro = new ProveedorRegistroCapturado();
        m.Servicios.GetRequiredService<ILoggerFactory>().AddProvider(registro);
        var (_, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, await e.AdministradorAsync(), "Teléfono 1", "movil");

        var r = await ActivarAsync(m, new { codigo, plataforma });
        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        var contrasena = r.Propiedad("contrasena")!;
        var archivo = await DescargarAsync(m, r.Propiedad("descarga")!);
        Assert.Equal(HttpStatusCode.OK, archivo.Estado);

        // El .p12 en las dos formas de texto en que se podría escribir; en iOS, el que va dentro del perfil.
        var p12 = plataforma == "ios"
            ? Convert.FromBase64String(Regex.Match(Encoding.UTF8.GetString(archivo.Bytes), "<data>([^<]+)</data>").Groups[1].Value)
            : archivo.Bytes;
        string[] secretos = [contrasena, Convert.ToBase64String(p12)[..60], Convert.ToHexString(p12)[..60], codigo];

        Assert.NotEmpty(registro.Lineas);
        foreach (var linea in registro.Lineas)
        {
            var todo = string.Join("\n", [linea.Mensaje, .. linea.Propiedades.Values.Select(v => v is byte[] b ? Convert.ToHexString(b) : v?.ToString() ?? ""), linea.Excepcion?.ToString() ?? ""]);
            Assert.All(secretos, s => Assert.DoesNotContain(s, todo, StringComparison.OrdinalIgnoreCase));
        }

        // Toda columna de texto, JSON o binaria de CORE y SYN, en cualquier fila.
        var columnas = await Leer(e.Cadena,
            "SELECT CONCAT(table_name, '|', column_name) FROM information_schema.columns WHERE table_schema = DATABASE() AND (table_name LIKE 'syn\\_%' OR table_name LIKE 'core\\_%') "
            + "AND data_type IN ('char','varchar','text','mediumtext','longtext','json','blob','mediumblob','longblob','varbinary') ORDER BY 1");
        Assert.NotEmpty(columnas);
        var binario = $"0x{Convert.ToHexString(p12.AsSpan(0, 40))}";
        foreach (var partes in columnas.Select(c => c.Split('|')))
        {
            var valor = $"CAST(`{partes[1]}` AS BINARY)";
            var condicion = string.Join(" OR ", secretos.Take(3).Select(s => $"LOCATE(CAST('{s}' AS BINARY), {valor}) > 0").Append($"LOCATE({binario}, {valor}) > 0"));
            Assert.True(0L == await e.ContarAsync(partes[0], condicion), $"{partes[0]}.{partes[1]} guarda el archivo o su contraseña");
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task Codigo_de_una_PC_plataforma_desconocida_suspendido_o_codigo_malo_dan_el_mismo_422_y_no_gastan_el_codigo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (idCaja, deCaja) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Teléfono 1", "movil");

        AssertRechazoUniforme(await ActivarAsync(m, new { codigo = deCaja, plataforma = "android" }));
        AssertRechazoUniforme(await ActivarAsync(m, new { codigo, plataforma = "Android" }));
        AssertRechazoUniforme(await ActivarAsync(m, new { codigo }));
        AssertRechazoUniforme(await ActivarAsync(m, new { codigo = "123", plataforma = "android" }));

        Assert.Equal(4L, await e.ContarAsync("syn_intento_activacion"));
        Assert.Equal(2L, await e.ContarAsync("syn_dispositivo", $"id IN (UUID_TO_BIN('{idCaja}'), UUID_TO_BIN('{id}')) AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(2L, await e.ContarAsync("syn_codigo_activacion", "usado_en IS NULL"));
        Assert.Equal(HttpStatusCode.Created, (await ActivarAsync(m, new { codigo, plataforma = "android" })).Estado);

        var malFormada = await ActivarAsync(m, "no es un objeto");
        Assert.Equal(HttpStatusCode.BadRequest, malFormada.Estado);
        Assert.Equal("syn.peticion_mal_formada", malFormada.Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task Limites_el_sexto_fallo_en_15_minutos_se_rechaza_aunque_el_codigo_sea_bueno()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, await e.AdministradorAsync(), "Teléfono 1", "movil");
        var mal = codigo == "00000000" ? "11111111" : "00000000";
        for (var i = 0; i < 5; i++)
        {
            AssertRechazoUniforme(await ActivarAsync(m, new { codigo = mal, plataforma = "ios" }));
        }

        AssertRechazoUniforme(await ActivarAsync(m, new { codigo, plataforma = "ios" }));
        await AssertSinUsarAsync(e, id);
    }

    [Fact(Timeout = 240_000)]
    public async Task Limites_cinco_fallos_del_mismo_codigo_desde_origenes_distintos_lo_ponen_en_espera_sin_gastarlo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Teléfono 1", "movil");
        var (_, otro) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Teléfono 2", "movil");

        // Un solo fallo por origen: ninguno llega a su límite; el que llega a cinco es el código.
        for (var i = 11; i <= 15; i++)
        {
            AssertRechazoUniforme(await ActivarDesdeAsync(m, $"127.0.0.{i}", new { codigo, plataforma = "otra" }));
        }

        Assert.Equal(5L, await e.ContarAsync("syn_intento_activacion"));
        Assert.Equal(5L, await e.ConsultarEscalarAsync<long>("SELECT COUNT(DISTINCT origen) FROM syn_intento_activacion"));

        AssertRechazoUniforme(await ActivarDesdeAsync(m, "127.0.0.16", new { codigo, plataforma = "ios" }));
        await AssertSinUsarAsync(e, id);

        // Desde ese mismo origen, el código de otro equipo sí sirve: la espera es del código.
        var conOtro = await ActivarDesdeAsync(m, "127.0.0.16", new { codigo = otro, plataforma = "ios" });
        Assert.True(conOtro.Estado == HttpStatusCode.Created, $"{(int)conOtro.Estado}: {conOtro.Texto}");
    }

    [Fact(Timeout = 240_000)]
    public async Task Limites_los_fallos_de_la_ruta_de_PC_y_de_la_de_movil_se_suman_para_el_mismo_origen()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (idMovil, deMovil) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Teléfono 1", "movil");
        var (idCaja, deCaja) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        using var certificado = MontajeConCertificadoDeCliente.NuevoCertificado();

        // Códigos sin forma: cuentan solo para el origen. Tres por una ruta y dos por la otra; ninguna llega sola a cinco.
        for (var i = 0; i < 3; i++)
        {
            AssertRechazoUniforme(await ActivacionDeEquipoPruebas.ActivarAsync(m, certificado, ActivacionDeEquipoPruebas.Cuerpo("123")));
        }

        for (var i = 0; i < 2; i++)
        {
            AssertRechazoUniforme(await ActivarAsync(m, new { codigo = "123", plataforma = "ios" }));
        }

        AssertRechazoUniforme(await ActivarAsync(m, new { codigo = deMovil, plataforma = "ios" }));
        AssertRechazoUniforme(await ActivacionDeEquipoPruebas.ActivarAsync(m, certificado, ActivacionDeEquipoPruebas.Cuerpo(deCaja)));
        await AssertSinUsarAsync(e, idMovil);
        await AssertSinUsarAsync(e, idCaja);
    }

    [Fact(Timeout = 240_000)]
    public async Task Autorizar_de_nuevo_conserva_el_id_y_el_certificado_anterior_deja_de_entrar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Teléfono 1", "movil");
        var (_, anterior) = await AutorizarAsync(m, codigo);
        var otro = (await e.GenerarCodigoAsync(admin, id)).Propiedad("codigo")!;
        var (mismo, nuevo) = await AutorizarAsync(m, otro);
        using (anterior)
        using (nuevo)
        {
            Assert.Equal(id, mismo);
            Assert.Equal("no-reconocida", (await ActivacionDeEquipoPruebas.EquipoAsync(m, anterior)).Propiedad("motivo"));
            Assert.Equal(id, (await ActivacionDeEquipoPruebas.EquipoAsync(m, nuevo)).Propiedad("dispositivoId"));
        }
    }

    [Theory]
    [InlineData("caja", false)]
    [InlineData("mostrador", false)]
    [InlineData("almacen", false)]
    [InlineData("administracion", false)]
    [InlineData("taller", false)]
    [InlineData("movil", true)]
    [InlineData("tableta", true)]
    public void La_proteccion_archivo_solo_se_admite_en_un_movil_o_tableta_y_nunca_en_una_PC(string tipo, bool admitida)
    {
        var ahora = DateTimeOffset.UnixEpoch;
        var origen = new OrigenDelCambio(null, null);
        var equipo = Dispositivo.Registrar(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "Equipo 1", tipo, ahora, origen).Valor;

        var r = equipo.AutorizarConHuella(HuellaDeEquipo.Crear(new byte[32])!, ProteccionDeLlave.Archivo, new DescripcionDePc(null, null, null), ahora, origen);

        Assert.Equal(admitida, r.EsCorrecto);
        Assert.Equal(admitida ? EstadoDePc.Activa : EstadoDePc.Pendiente, equipo.Estado);
        Assert.Equal(admitida ? ProteccionDeLlave.Archivo : null, equipo.Proteccion);
        Assert.Equal(admitida, equipo.UsaHuella);
        if (!admitida)
        {
            Assert.Equal("syn.datos_invalidos", r.Error!.Codigo);
        }
    }

    // ---- syn/0029 y su reversa ----

    private static readonly ModuloDeclaracion[] Modulos = [DeclaracionCore.Declaracion, DeclaracionSincronizacion.Declaracion];

    private const string TiposNuevos = "SELECT t.codigo, IFNULL(m.modulo, '-') FROM syn_tipo_dispositivo t LEFT JOIN syn_tipo_dispositivo_modulo m ON m.tipo_id = t.id WHERE t.codigo IN ('movil', 'tableta') ORDER BY 1";

    private static async Task<List<string>> Leer(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    /// <summary>Corre el guion de reversa como el cliente mysql, con su <c>DELIMITER</c>; por omisión, el de syn/0029.</summary>
    private static async Task ReversaAsync(string cadena, string migracion = "0029_tipos_movil_y_tableta")
    {
        var guion = Path.Combine(RaizDelRepositorio.Raiz(), "database", "reversas", "syn", migracion + ".reversa.sql");
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        var delimitador = ";";
        var sentencia = new StringBuilder();
        foreach (var linea in await File.ReadAllLinesAsync(guion))
        {
            var recortada = linea.Trim();
            if (recortada.StartsWith("DELIMITER ", StringComparison.Ordinal))
            {
                delimitador = recortada["DELIMITER ".Length..].Trim();
            }
            else if (recortada.Length > 0 && !recortada.StartsWith("--", StringComparison.Ordinal))
            {
                _ = sentencia.AppendLine(linea);
                if (recortada.EndsWith(delimitador, StringComparison.Ordinal))
                {
                    _ = await new MySqlCommand(sentencia.ToString().TrimEnd()[..^delimitador.Length], conexion).ExecuteNonQueryAsync();
                    _ = sentencia.Clear();
                }
            }
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task La_reversa_de_syn_0029_se_niega_con_un_movil_sin_revocar_conserva_el_revocado_y_se_puede_repetir()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var registrada = await e.RegistrarAsync(await e.AdministradorAsync(), "Teléfono 1", "movil");
        Assert.Equal(HttpStatusCode.Created, registrada.Estado);
        Assert.Equal(["movil|*", "tableta|*"], await Leer(e.Cadena, TiposNuevos));

        // Volver a una versión sin 0029 empieza por revertir las posteriores, en orden inverso: syn/0031 (IT-1324) y syn/0030 (IT-861b).
        await ReversaAsync(e.Cadena, "0031_salto_de_folios");
        await ReversaAsync(e.Cadena, "0030_proteccion_enclave");
        Assert.Equal(["0"], await Leer(e.Cadena, "SELECT COUNT(*) FROM syn_migracion WHERE orden = 30"));

        var negada = await Assert.ThrowsAsync<MySqlException>(() => ReversaAsync(e.Cadena));
        Assert.Contains("Reversa de syn/0029 negada", negada.Message, StringComparison.Ordinal);
        Assert.Equal(["movil|*", "tableta|*"], await Leer(e.Cadena, TiposNuevos));
        Assert.Equal(["1"], await Leer(e.Cadena, "SELECT COUNT(*) FROM syn_migracion WHERE orden = 29"));

        // Revocado, la reversa corre: el equipo queda como estaba y su tipo sin módulos; tableta, que nadie usa, se quita.
        await e.EjecutarAsync("UPDATE syn_dispositivo SET estado = 'revocada' WHERE tipo = 'movil'");
        await ReversaAsync(e.Cadena);
        Assert.Equal(["movil|-"], await Leer(e.Cadena, TiposNuevos));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", "tipo = 'movil' AND estado = 'revocada' AND nombre = 'Teléfono 1'"));
        // Solo la fila de 0029 sale; 0028 sigue y las posteriores (syn/0030, IT-861b) no dependen de esta reversa.
        Assert.Equal(["0|1"], await Leer(e.Cadena, "SELECT CONCAT(SUM(orden = 29), '|', SUM(orden = 28)) FROM syn_migracion"));

        // Repetida no falla ni cambia nada, y la versión nueva vuelve a aplicar 0029 sobre lo que quedó.
        await ReversaAsync(e.Cadena);
        Assert.Equal(["movil|-"], await Leer(e.Cadena, TiposNuevos));
        Assert.Equal(["syn:0029", "syn:0030", "syn:0031"], await new EjecutorMigraciones(e.Cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos));
        Assert.Equal(["movil|*", "tableta|*"], await Leer(e.Cadena, TiposNuevos));
    }

    [Fact(Timeout = 240_000)]
    public async Task La_reversa_de_syn_0029_termina_si_un_corte_dejo_los_tipos_borrados_y_la_fila_de_control_no()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(Modulos);
        var antes = await Leer(cadena, "SELECT codigo FROM syn_tipo_dispositivo WHERE codigo NOT IN ('movil', 'tableta') ORDER BY 1");
        await using (var conexion = new MySqlConnection(cadena))
        {
            await conexion.OpenAsync();
            _ = await new MySqlCommand("DELETE m FROM syn_tipo_dispositivo_modulo m JOIN syn_tipo_dispositivo t ON t.id = m.tipo_id WHERE t.codigo IN ('movil', 'tableta')", conexion).ExecuteNonQueryAsync();
            _ = await new MySqlCommand("DELETE FROM syn_tipo_dispositivo WHERE codigo = 'movil'", conexion).ExecuteNonQueryAsync();
        }

        await ReversaAsync(cadena);

        Assert.Empty(await Leer(cadena, TiposNuevos));
        Assert.Equal(antes, await Leer(cadena, "SELECT codigo FROM syn_tipo_dispositivo ORDER BY 1"));
        // Solo la fila de 0029 sale; 0028 sigue y las posteriores (syn/0030, IT-861b) no dependen de esta reversa.
        Assert.Equal(["0|1"], await Leer(cadena, "SELECT CONCAT(SUM(orden = 29), '|', SUM(orden = 28)) FROM syn_migracion"));
        Assert.Equal(["0"], await Leer(cadena, "SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema = DATABASE() AND routine_name = 'syn_reversa_0029_temporal'"));
    }
}

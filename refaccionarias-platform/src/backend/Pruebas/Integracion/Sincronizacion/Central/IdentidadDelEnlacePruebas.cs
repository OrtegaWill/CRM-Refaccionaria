using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Infraestructura;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-727a (SPEC-SYN-002 §7.1, enmienda E-1, DEC-293): el alta compara la identidad de la sucursal con la del enlace y se niega, sin efectos, si no
/// coincide. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class IdentidadDelEnlacePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string NoCoincide = "syn.enlace.identidad_no_coincide";
    private const string AltaNoValida = "syn.enlace.alta_no_valida";
    private static readonly Guid S1 = Guid.Parse("00000000-0000-7000-8000-00000000f003");
    private static readonly Guid OtraOrganizacion = Guid.Parse("00000000-0000-7000-8000-00000000a0a1");
    private static readonly Guid OtraEmpresa = Guid.Parse("00000000-0000-7000-8000-00000000a0a2");
    private static readonly Guid OtraSucursal = Guid.Parse("00000000-0000-7000-8000-00000000a0a3");

    private static readonly object Igual = new
    {
        organizacionId = "00000000-0000-7000-8000-00000000f001",
        empresaId = "00000000-0000-7000-8000-00000000f002",
        sucursalId = "00000000-0000-7000-8000-00000000f003",
    };

    private Task<EscenarioCentral> CentralAsync() => EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Action<WebApplicationBuilder> Entorno(EscenarioCentral c, EscenarioDeSesion sucursal, string archivo, HttpMessageHandler? manejador = null) => constructor =>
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
        if (manejador is not null)
        {
            constructor.Services.AddSingleton<IManejadorDelCentral>(new ManejadorDePrueba(manejador));
        }
    };

    private static async Task<(int Salida, string Errores)> EnlazarAsync(EscenarioCentral c, EscenarioDeSesion sucursal, string archivo, string codigo, HttpMessageHandler? manejador = null)
    {
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        var resultado = await ComandosDelServidor.EjecutarAsync(["enlazar-central", "--url", EscenarioCentral.Url, "--codigo", codigo], salida, errores, Entorno(c, sucursal, archivo, manejador));
        return (resultado, errores.ToString());
    }

    /// <summary>Corre el comando con una sucursal cuya identidad local cambia en lo dado y comprueba que no quedó ningún efecto salvo la bitácora y el intento del central.</summary>
    private async Task RechazaSinEfectosAsync(Guid? organizacion, Guid? empresa, Guid? sucursalId, string modo = "adoptar")
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.ConIdentidadLocalAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto), organizacion, empresa, sucursalId);
        var carpeta = Directory.CreateTempSubdirectory("it727a-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            var codigo = await c.CodigoAsync(S1, modo);
            var bandejaAntes = await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida");

            var (salida, errores) = await EnlazarAsync(c, sucursal, archivo, codigo.Codigo);

            Assert.Equal(3L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_sucursal")); // las hermanas siguen ahí
            Assert.NotEqual(0, salida);
            Assert.Contains(NoCoincide, errores, StringComparison.Ordinal);
            Assert.DoesNotContain("00000000-0000-7000", errores, StringComparison.Ordinal); // no imprime identificadores completos
            Assert.Equal(0L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
            Assert.Equal(0L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace'"));
            Assert.False(File.Exists(archivo));
            Assert.False(File.Exists(archivo + ".tmp"));
            Assert.Equal(bandejaAntes, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida"));
            Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_codigo_enlace WHERE usado_en IS NOT NULL"));
            Assert.Equal("porEnlazar", await c.EscalarAsync("SELECT estado FROM syn_sucursal_enlace"));
            Assert.Null(await c.EscalarAsync("SELECT clave_publica FROM syn_sucursal_enlace"));
            Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'alta_identidad_distinta'"));
            Assert.Equal(1L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_intento_enlace"));
            Assert.Equal(
                (EscenarioDeSesion.SucursalId.ToString(), (sucursalId ?? EscenarioDeSesion.SucursalId).ToString()),
                ((string)(await c.EscalarAsync("SELECT JSON_UNQUOTE(JSON_EXTRACT(valores_anteriores, '$.sucursalId')) FROM core_bitacora WHERE accion = 'alta_identidad_distinta'"))!,
                    (string)(await c.EscalarAsync("SELECT JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.sucursalId')) FROM core_bitacora WHERE accion = 'alta_identidad_distinta'"))!));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact(Timeout = 240_000)]
    public Task IT727a_I1_adoptar_con_organizacion_empresa_y_sucursal_distintas_se_rechaza_sin_efectos() =>
        RechazaSinEfectosAsync(OtraOrganizacion, OtraEmpresa, OtraSucursal);

    [Fact(Timeout = 240_000)]
    public Task IT727a_I2_solo_la_organizacion_distinta_se_rechaza() => RechazaSinEfectosAsync(OtraOrganizacion, null, null);

    [Fact(Timeout = 240_000)]
    public Task IT727a_I2_solo_la_empresa_distinta_se_rechaza() => RechazaSinEfectosAsync(null, OtraEmpresa, null);

    [Fact(Timeout = 240_000)]
    public Task IT727a_I2_solo_la_sucursal_distinta_se_rechaza() => RechazaSinEfectosAsync(null, null, OtraSucursal);

    [Fact(Timeout = 240_000)]
    public Task IT727a_I3_nueva_sobre_una_sucursal_con_otra_identidad_se_rechaza() =>
        RechazaSinEfectosAsync(OtraOrganizacion, OtraEmpresa, OtraSucursal, "nueva");

    [Fact(Timeout = 240_000)]
    public async Task IT727a_I3_nueva_con_identidad_nula_o_igual_funciona_y_con_otra_se_rechaza()
    {
        await using var c = await CentralAsync();
        using var servidor = new ServidorDePrueba();
        var primero = await c.CodigoAsync(S1, "adoptar");
        Assert.Equal(HttpStatusCode.Created, (await c.AltaConIdentidadAsync(primero.Codigo, servidor.ClavePublica, Igual)).Estado);

        // Cambio de equipo de un enlace activo con código «nueva»: identidad igual, nula, y otra.
        var igual = await c.AltaConIdentidadAsync((await c.CodigoAsync(S1, "nueva")).Codigo, servidor.ClavePublica, Igual);
        var nula = await c.AltaConIdentidadAsync((await c.CodigoAsync(S1, "nueva")).Codigo, servidor.ClavePublica, null);
        var otra = await c.AltaConIdentidadAsync(
            (await c.CodigoAsync(S1, "nueva")).Codigo, servidor.ClavePublica,
            new { organizacionId = OtraOrganizacion, empresaId = OtraEmpresa, sucursalId = OtraSucursal });

        Assert.Equal(HttpStatusCode.Created, igual.Estado);
        Assert.Equal(HttpStatusCode.Created, nula.Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, otra.Estado);
        Assert.Equal(NoCoincide, otra.Cuerpo.GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_I4_con_identidades_iguales_el_alta_funciona_como_antes()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var carpeta = Directory.CreateTempSubdirectory("it727a-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            var codigo = await c.CodigoAsync(S1, "adoptar");

            var (salida, errores) = await EnlazarAsync(c, sucursal, archivo, codigo.Codigo);

            Assert.True(salida == 0, errores);
            Assert.Equal(3L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_sucursal")); // con hermanas presentes (DEC-293)
            Assert.True(File.Exists(archivo));
            Assert.Equal(1L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
            Assert.Equal("activo", await c.EscalarAsync("SELECT estado FROM syn_sucursal_enlace"));
            Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alta_identidad_distinta'"));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_B1_con_hermanas_y_sin_clave_falla_cerrado_con_un_mensaje_claro_y_sin_efectos()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto); // 3 sucursales y sin sucursal_local
        var carpeta = Directory.CreateTempSubdirectory("it727a-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            var codigo = await c.CodigoAsync(S1, "adoptar");

            var (salida, errores) = await EnlazarAsync(c, sucursal, archivo, codigo.Codigo);

            Assert.NotEqual(0, salida);
            Assert.Contains("core.identidad.no_es_unica", errores, StringComparison.Ordinal);
            Assert.Contains("no sabe cuál es la suya", errores, StringComparison.Ordinal);
            Assert.Equal(0L, c.Red.Llamadas); // ni siquiera llamó al central
            Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_codigo_enlace WHERE usado_en IS NOT NULL"));
            Assert.Equal(0L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
            Assert.False(File.Exists(archivo));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_B1_primera_configuracion_fija_la_sucursal_local_y_repetirla_con_otra_sucursal_no_la_cambia()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        string[] datos =
        [
            "--organizacion", "Organización Ficticia", "--empresa", "Empresa Ficticia SA", "--rfc", "EFI010101AAA", "--sucursal-codigo", "S1", "--sucursal-nombre", "Sucursal Uno",
            "--zona", "America/Mexico_City", "--admin-nombre-acceso", "admin", "--admin-nombre", "Administradora Ficticia",
        ];
        Action<WebApplicationBuilder> entorno = constructor =>
        {
            constructor.Environment.EnvironmentName = "Production";
            constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                ["Plataforma:Sesion:IteracionesContrasena"] = "1000",
            });
        };
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        Assert.True(await ComandosDelServidor.EjecutarAsync(["migrar"], salida, errores, entorno) == 0, errores.ToString());
        Assert.True(await ComandosDelServidor.EjecutarAsync(["primera-configuracion", .. datos], salida, errores, entorno) == 0, errores.ToString());

        var propia = await ConsultarAsync(cadena, "SELECT BIN_TO_UUID(id) FROM core_sucursal WHERE codigo = 'S1'");
        Assert.Equal(propia, await ConsultarAsync(cadena, "SELECT valor FROM core_instalacion_marca WHERE clave = 'sucursal_local'"));

        // Una hermana con otro código no cambia la clave.
        var otros = datos.ToArray();
        otros[Array.IndexOf(otros, "S1")] = "S2";
        _ = await ComandosDelServidor.EjecutarAsync(["primera-configuracion", .. otros], salida, errores, entorno);
        Assert.Equal(propia, await ConsultarAsync(cadena, "SELECT valor FROM core_instalacion_marca WHERE clave = 'sucursal_local'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_B1_una_sucursal_nueva_sin_organizacion_fija_la_suya_tras_el_alta()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.SinOrganizacionAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var carpeta = Directory.CreateTempSubdirectory("it727a-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            var codigo = await c.CodigoAsync(S1, "nueva");

            var (salida, errores) = await EnlazarAsync(c, sucursal, archivo, codigo.Codigo);

            Assert.True(salida == 0, errores);
            Assert.Equal(S1.ToString(), await sucursal.ConsultarEscalarAsync<string>("SELECT valor FROM core_instalacion_marca WHERE clave = 'sucursal_local'"));
            Assert.Equal(1L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_B2_con_otra_sucursal_ya_fijada_y_sin_su_fila_el_central_rechaza_sin_consumir_el_codigo()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.SinOrganizacionAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        _ = await EscenarioCentral.ConSucursalLocalAsync(sucursal, OtraSucursal); // su sucursal es otra, y aún no llegó su fila (identidad nula)
        var carpeta = Directory.CreateTempSubdirectory("it727a-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            var codigo = await c.CodigoAsync(S1, "nueva");

            var (salida, errores) = await EnlazarAsync(c, sucursal, archivo, codigo.Codigo);

            Assert.NotEqual(0, salida);
            Assert.Contains(NoCoincide, errores, StringComparison.Ordinal);
            Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_codigo_enlace WHERE usado_en IS NOT NULL"));
            Assert.Equal("porEnlazar", await c.EscalarAsync("SELECT estado FROM syn_sucursal_enlace"));
            Assert.Null(await c.EscalarAsync("SELECT clave_publica FROM syn_sucursal_enlace"));
            Assert.Equal(OtraSucursal.ToString(), await sucursal.ConsultarEscalarAsync<string>("SELECT valor FROM core_instalacion_marca WHERE clave = 'sucursal_local'"));
            Assert.Equal(0L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
            Assert.False(File.Exists(archivo));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_B2_con_su_sucursal_fijada_y_sin_su_fila_un_codigo_nueva_de_la_misma_enlaza_y_adoptar_no()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.SinOrganizacionAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        _ = await EscenarioCentral.ConSucursalLocalAsync(sucursal, S1);
        var carpeta = Directory.CreateTempSubdirectory("it727a-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            var adoptar = await c.CodigoAsync(S1, "adoptar");
            var rechazado = await EnlazarAsync(c, sucursal, archivo, adoptar.Codigo); // la identidad parcial no basta para adoptar
            Assert.NotEqual(0, rechazado.Salida);
            Assert.Contains(NoCoincide, rechazado.Errores, StringComparison.Ordinal);
            Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_codigo_enlace WHERE usado_en IS NOT NULL"));

            var nueva = await c.CodigoAsync(S1, "nueva");
            var (salida, errores) = await EnlazarAsync(c, sucursal, archivo, nueva.Codigo);

            Assert.True(salida == 0, errores);
            Assert.Equal(1L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
            Assert.True(File.Exists(archivo));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    private static async Task<string> ConsultarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnector.MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlConnector.MySqlCommand(sql, conexion);
        return Convert.ToString(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_I5_sin_el_campo_y_con_adoptar_se_rechaza_y_con_codigo_invalido_sigue_el_422_uniforme()
    {
        await using var c = await CentralAsync();
        using var servidor = new ServidorDePrueba();
        var codigo = await c.CodigoAsync(S1, "adoptar");

        var sinCampo = await c.AltaConIdentidadAsync(codigo.Codigo, servidor.ClavePublica, null, conCampo: false);
        var conNulo = await c.AltaConIdentidadAsync(codigo.Codigo, servidor.ClavePublica, null);
        var invalido = await c.AltaConIdentidadAsync("40404040", servidor.ClavePublica, null, conCampo: false);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinCampo.Estado);
        Assert.Equal(NoCoincide, sinCampo.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, conNulo.Estado);
        Assert.Equal(NoCoincide, conNulo.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(AltaNoValida, invalido.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_codigo_enlace WHERE usado_en IS NOT NULL"));
        Assert.Equal("porEnlazar", await c.EscalarAsync("SELECT estado FROM syn_sucursal_enlace"));
        Assert.Null(await c.EscalarAsync("SELECT clave_publica FROM syn_sucursal_enlace"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_I6_cinco_intentos_con_otra_identidad_bloquean_el_sexto_con_el_422_uniforme()
    {
        await using var c = await CentralAsync();
        using var servidor = new ServidorDePrueba();
        var codigo = await c.CodigoAsync(S1, "adoptar");
        var otra = new { organizacionId = OtraOrganizacion, empresaId = OtraEmpresa, sucursalId = OtraSucursal };

        for (var i = 0; i < 5; i++)
        {
            var intento = await c.AltaConIdentidadAsync(codigo.Codigo, servidor.ClavePublica, otra);
            Assert.Equal(NoCoincide, intento.Cuerpo.GetProperty("codigo").GetString());
        }

        var sexto = await c.AltaConIdentidadAsync(codigo.Codigo, servidor.ClavePublica, Igual);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sexto.Estado);
        Assert.Equal(AltaNoValida, sexto.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM syn_codigo_enlace WHERE usado_en IS NOT NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT727a_I7_un_central_que_responde_con_otra_identidad_no_deja_enlace_ni_llave()
    {
        await using var c = await CentralAsync();
        using var sucursal = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto));
        var carpeta = Directory.CreateTempSubdirectory("it727a-clave-");
        try
        {
            var archivo = Path.Combine(carpeta.FullName, "enlace.key");
            var codigo = await c.CodigoAsync(S1, "adoptar");
            var central = new CentralFalso(c.Red, OtraSucursal);

            var (salida, errores) = await EnlazarAsync(c, sucursal, archivo, codigo.Codigo, central);

            Assert.NotEqual(0, salida);
            Assert.Contains(NoCoincide, errores, StringComparison.Ordinal);
            Assert.Equal(0L, await sucursal.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace"));
            Assert.False(File.Exists(archivo));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    /// <summary>Un central falso: contesta 201 al alta con otra sucursal (nunca llega al central real).</summary>
    private sealed class CentralFalso(HttpMessageHandler siguiente, Guid sucursal) : DelegatingHandler(siguiente)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            request.RequestUri!.AbsolutePath.EndsWith("/alta", StringComparison.Ordinal)
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = new StringContent(
                        $"{{\"enlaceId\":\"{Guid.NewGuid()}\",\"organizacionId\":\"00000000-0000-7000-8000-00000000f001\",\"empresaId\":\"00000000-0000-7000-8000-00000000f002\","
                        + $"\"sucursalId\":\"{sucursal}\",\"modo\":\"adoptar\",\"epoca\":1}}",
                        Encoding.UTF8, "application/json"),
                })
                : base.SendAsync(request, cancellationToken);
    }
}

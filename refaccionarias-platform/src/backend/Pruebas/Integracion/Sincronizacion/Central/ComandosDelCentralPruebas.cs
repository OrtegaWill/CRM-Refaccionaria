using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using Plataforma.Anfitrion.Central;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-713 (SPEC-INS-002 §3 y §4.1; CA-7 del servidor): comandos <c>migrar</c> y <c>crear-operador --organizacion-nombre</c> del central, con las dos
/// cuentas de la base, y el modo «solo verificar». Datos ficticios; las llaves del portal se generan al correr.
/// </summary>
public sealed class ComandosDelCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Correo = "operadora@ficticia.invalid";
    private const string NombreDeOrganizacion = "Proveedor de prueba";

    private static readonly Dictionary<string, string?> Llaves = new()
    {
        ["Plataforma:Portal:LlaveDeSecretos"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["Plataforma:Portal:ClaveAdicional"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
    };

    private static Action<WebApplicationBuilder> Configurar(string principal, string? migrar = null, string? ejecutar = null) => b =>
    {
        b.Configuration["Plataforma:BaseDatos:CadenaConexion"] = principal;
        b.Configuration["Plataforma:BaseDatos:CadenaConexionMigrar"] = migrar;
        b.Configuration["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto;
        b.Configuration["Plataforma:Migraciones:EjecutarAlArrancar"] = ejecutar;
        foreach (var (clave, valor) in Llaves)
        {
            b.Configuration[clave] = valor;
        }
    };

    private async Task<(string Admin, MySqlDesechable.CuentasDeBase Cuentas)> BaseConCuentasAsync()
    {
        var admin = await MySql.CrearBaseVaciaAsync();
        return (admin, MySql.CuentasDe(admin) ?? throw new InvalidOperationException("Sin dos cuentas (PLATAFORMA_PRUEBAS_UNA_CUENTA): esta prueba no aplica."));
    }

    private static async Task<long> NumeroAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<long> TablasAsync(string admin) =>
        await NumeroAsync(admin, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()");

    /// <summary>Total de filas de todas las tablas de control <c>*_migracion</c>.</summary>
    private static async Task<long> FilasDeControlAsync(string admin)
    {
        await using var conexion = new MySqlConnection(admin);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var comando = new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE '%\\_migracion'", conexion))
        await using (var lector = await comando.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        long total = 0;
        foreach (var tabla in tablas)
        {
            await using var cuenta = new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion);
            total += Convert.ToInt64(await cuenta.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        }

        return total;
    }

    private static async Task<MySqlErrorCode?> CodigoAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(new MySqlConnectionStringBuilder(cadena) { Pooling = false }.ConnectionString);
        await conexion.OpenAsync();
        try
        {
            await using var comando = new MySqlCommand(sql, conexion);
            _ = await comando.ExecuteNonQueryAsync();
            return null;
        }
        catch (MySqlException ex)
        {
            return ex.ErrorCode;
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_1_migrar_con_dos_cuentas_deja_las_tablas_y_la_segunda_corrida_no_agrega_filas()
    {
        var (admin, cuentas) = await BaseConCuentasAsync();
        using var salida = new StringWriter();
        using var errores = new StringWriter();

        Assert.Equal(ComandosDelCentral.Correcto, await ComandosDelCentral.EjecutarAsync(["migrar"], salida, errores, Configurar(cuentas.Operar, cuentas.Migrar)));

        Assert.Contains("Migraciones al día.", salida.ToString(), StringComparison.Ordinal);
        Assert.Equal(1L, await NumeroAsync(admin, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'syn_estado_sucursal'"));
        Assert.Equal(1L, await NumeroAsync(admin, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'core_bitacora'"));
        var antes = await FilasDeControlAsync(admin);
        Assert.True(antes > 0);

        Assert.Equal(ComandosDelCentral.Correcto, await ComandosDelCentral.EjecutarAsync(["migrar"], salida, errores, Configurar(cuentas.Operar, cuentas.Migrar)));
        Assert.Equal(antes, await FilasDeControlAsync(admin));
        Assert.Equal(string.Empty, errores.ToString());
    }

    [Theory(Timeout = 300_000)]
    [InlineData("CREATE TABLE prueba_ajena (id INT)")]
    [InlineData("ALTER TABLE core_bitacora ADD COLUMN ajena INT NULL")]
    [InlineData("DROP TABLE syn_estado_sucursal")]
    [InlineData("UPDATE core_bitacora SET id = id WHERE 1 = 0")]
    [InlineData("DELETE FROM core_bitacora WHERE 1 = 0")]
    public async Task IT713_2_CA7_la_cuenta_de_la_aplicacion_no_tiene_privilegios_de_esquema_ni_de_edicion_de_la_bitacora(string sql)
    {
        var (_, cuentas) = await BaseConCuentasAsync();
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        Assert.Equal(ComandosDelCentral.Correcto, await ComandosDelCentral.EjecutarAsync(["migrar"], salida, errores, Configurar(cuentas.Operar, cuentas.Migrar)));

        var codigo = await CodigoAsync(cuentas.Operar, sql);

        Assert.NotNull(codigo);
        Assert.Contains(codigo, new MySqlErrorCode?[] { MySqlErrorCode.TableAccessDenied, MySqlErrorCode.DatabaseAccessDenied });
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM syn_estado_sucursal"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM core_migracion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_3_solo_verificar_no_migra_ni_crea_tablas()
    {
        var (admin, cuentas) = await BaseConCuentasAsync();
        using var salida = new StringWriter();
        using var errores = new StringWriter();

        // Base vacía: el modo «solo verificar» falla y no deja ninguna tabla; crear-operador sale con 1.
        var constructor = WebApplication.CreateBuilder();
        Configurar(cuentas.Operar, null, "false")(constructor);
        await using (var vacia = AnfitrionCentral.Construir(constructor))
        {
            var migraciones = vacia.Services.GetServices<IHostedService>().OfType<MigracionesDelCentral>().Single();
            _ = await Assert.ThrowsAnyAsync<Exception>(() => migraciones.StartAsync(CancellationToken.None));
        }

        Assert.Equal(0L, await TablasAsync(admin));
        Assert.Equal(
            ComandosDelCentral.Fallido,
            await ComandosDelCentral.EjecutarAsync(["crear-operador", "--correo", Correo, "--organizacion", Guid.CreateVersion7().ToString()], salida, errores, Configurar(cuentas.Operar, null, "false")));
        Assert.Equal(0L, await TablasAsync(admin));

        // Base migrada: con la cuenta de la aplicación termina bien.
        Assert.Equal(ComandosDelCentral.Correcto, await ComandosDelCentral.EjecutarAsync(["migrar"], salida, errores, Configurar(cuentas.Operar, cuentas.Migrar)));
        var tablas = await TablasAsync(admin);
        var configurada = WebApplication.CreateBuilder();
        Configurar(cuentas.Operar, null, "false")(configurada);
        await using var migrada = AnfitrionCentral.Construir(configurada);
        await migrada.Services.GetServices<IHostedService>().OfType<MigracionesDelCentral>().Single().StartAsync(CancellationToken.None);
        Assert.Equal(tablas, await TablasAsync(admin));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_3_crear_operador_con_solo_verificar_no_migra_aunque_la_cuenta_pudiera()
    {
        // Con una cuenta que sí podría crear tablas (la del administrador de la base desechable), «solo verificar» tampoco migra: sale con 1 y no deja tablas.
        var admin = await MySql.CrearBaseVaciaAsync();
        using var salida = new StringWriter();
        using var errores = new StringWriter();

        Assert.Equal(
            ComandosDelCentral.Fallido,
            await ComandosDelCentral.EjecutarAsync(["crear-operador", "--correo", Correo, "--organizacion", Guid.CreateVersion7().ToString()], salida, errores, Configurar(admin, null, "false")));

        Assert.Equal(0L, await TablasAsync(admin));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_4_migrar_con_una_opcion_sale_con_2_y_con_la_clave_equivocada_sale_con_1_sin_mostrarla()
    {
        var (_, cuentas) = await BaseConCuentasAsync();
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await ComandosDelCentral.EjecutarAsync(["migrar", "--algo", "x"], salida, errores, Configurar(cuentas.Operar, cuentas.Migrar)));

        var equivocada = "clave-equivocada-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        var migrar = new MySqlConnectionStringBuilder(cuentas.Migrar) { Password = equivocada }.ConnectionString;
        using var erroresDeClave = new StringWriter();
        Assert.Equal(ComandosDelCentral.Fallido, await ComandosDelCentral.EjecutarAsync(["migrar"], salida, erroresDeClave, Configurar(cuentas.Operar, migrar)));

        var texto = erroresDeClave.ToString() + salida;
        Assert.NotEqual(string.Empty, erroresDeClave.ToString());
        Assert.DoesNotContain(equivocada, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(new MySqlConnectionStringBuilder(cuentas.Migrar).Password, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(new MySqlConnectionStringBuilder(cuentas.Operar).Password, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Password=", texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void IT713_5_la_lista_de_declaraciones_del_central_es_la_de_la_sucursal_en_el_mismo_orden()
    {
        Assert.Equal(CuentasDeBaseDeDatos.Declaraciones.Select(d => d.Modulo), MigracionesDelCentral.Tablas.Select(d => d.Modulo));
        Assert.Equal(14, MigracionesDelCentral.Tablas.Count);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_6_organizacion_nombre_crea_una_organizacion_y_un_nombre_repetido_sale_con_1()
    {
        var admin = await MySql.CrearBaseVaciaAsync();
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        var argumentos = new[] { "crear-operador", "--correo", Correo, "--organizacion-nombre", NombreDeOrganizacion };

        Assert.Equal(ComandosDelCentral.Correcto, await ComandosDelCentral.EjecutarAsync(argumentos, salida, errores, Configurar(admin)));

        var lineas = salida.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1, lineas.Count(l => l.StartsWith("Organización creada: ", StringComparison.Ordinal)));
        var invitaciones = lineas.Where(l => l.StartsWith("Invitación", StringComparison.Ordinal)).ToList();
        Assert.Single(invitaciones);
        var codigo = invitaciones[0].Split(": ")[1].Trim();
        Assert.Equal(1L, await NumeroAsync(admin, $"SELECT COUNT(*) FROM core_organizacion WHERE nombre = '{NombreDeOrganizacion}'"));
        Assert.Equal(1L, await NumeroAsync(admin, "SELECT COUNT(*) FROM core_invitacion"));
        Assert.Empty(await EscenarioCentral.TablasQueContienenAsync(admin, codigo));

        using var errores2 = new StringWriter();
        Assert.Equal(ComandosDelCentral.Fallido, await ComandosDelCentral.EjecutarAsync(argumentos, new StringWriter(), errores2, Configurar(admin)));
        Assert.Contains("--organizacion <id>", errores2.ToString(), StringComparison.Ordinal);
        Assert.Equal(1L, await NumeroAsync(admin, $"SELECT COUNT(*) FROM core_organizacion WHERE nombre = '{NombreDeOrganizacion}'"));
        Assert.Equal(1L, await NumeroAsync(admin, "SELECT COUNT(*) FROM core_invitacion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT713_6_organizacion_y_organizacion_nombre_juntas_o_ninguna_salen_con_2()
    {
        var admin = await MySql.CrearBaseVaciaAsync();
        var id = Guid.CreateVersion7().ToString();
        foreach (var argumentos in new[]
        {
            new[] { "crear-operador", "--correo", Correo, "--organizacion", id, "--organizacion-nombre", NombreDeOrganizacion },
            ["crear-operador", "--correo", Correo],
        })
        {
            using var errores = new StringWriter();
            Assert.Equal(ComandosDelCentral.UsoIncorrecto, await ComandosDelCentral.EjecutarAsync(argumentos, new StringWriter(), errores, Configurar(admin)));
        }

        Assert.Equal(0L, await TablasAsync(admin));
    }

    private const string CadenaMalEscrita = "Server=127.0.0.1;Uid=u784;Pwd=clave-ficticia-784;OpcionInexistente=1";

    /// <summary>
    /// IT-784 (SPEC-INS-002 §3, H-1 a H-3): ninguna excepción sale de un comando sin pasar por el filtro. Una cadena mal escrita hace que MySqlConnector lance <c>ArgumentException</c>
    /// antes de conectar: sale con 1, sin lanzar, y sin usuario, contraseña, servidor ni pila.
    /// </summary>
    [Theory(Timeout = 300_000)]
    [InlineData("migrar")]
    [InlineData("crear-operador")]
    [InlineData("registrar-respaldo")]
    public async Task IT784_1_una_cadena_mal_escrita_sale_con_1_sin_la_contrasena_ni_la_pila(string comando)
    {
        var instantanea = Path.Combine(Path.GetTempPath(), "it784-" + Guid.NewGuid().ToString("N") + ".tsv");
        await File.WriteAllTextAsync(instantanea, string.Empty);
        try
        {
            string[] argumentos = comando switch
            {
                "migrar" => ["migrar"],
                "crear-operador" => ["crear-operador", "--correo", "a@ejemplo.test", "--organizacion-nombre", "Prueba784"],
                _ => ["registrar-respaldo", "--resultado", "correcto", "--instantanea", instantanea],
            };
            using var salida = new StringWriter();
            using var errores = new StringWriter();

            var codigo = await ComandosDelCentral.EjecutarAsync(argumentos, salida, errores, Configurar(CadenaMalEscrita));

            Assert.Equal(ComandosDelCentral.Fallido, codigo);
            var texto = errores.ToString() + salida;
            Assert.NotEqual(string.Empty, errores.ToString());
            foreach (var prohibido in new[] { "clave-ficticia-784", "u784", "127.0.0.1", "   at ", "Exception:" })
            {
                Assert.DoesNotContain(prohibido, texto, StringComparison.Ordinal);
            }
        }
        finally
        {
            File.Delete(instantanea);
        }
    }

    [Theory]
    [InlineData("Server=h")]
    [InlineData("server=h")]
    [InlineData("Host=h")]
    [InlineData("Data Source=h")]
    [InlineData("Uid=u")]
    [InlineData("User Id=u")]
    [InlineData("User=u")]
    [InlineData("Username=u")]
    [InlineData("Database=d")]
    [InlineData("Port=3306")]
    [InlineData("Pwd=x")]
    [InlineData("Password=x")]
    public void IT784_2_el_filtro_reconoce_cada_forma_de_escribir_la_cadena(string forma)
    {
        Assert.Equal(
            "revise la configuración de la base.",
            ComandosDelCentral.MensajeSeguro(new InvalidOperationException("No se pudo abrir con " + forma + " en la cadena.")));
    }

    [Fact]
    public void IT784_2_un_mensaje_sin_la_cadena_pasa_y_una_excepcion_de_otro_tipo_solo_da_su_nombre()
    {
        Assert.Equal("La migración 0003 cambió.", ComandosDelCentral.MensajeSeguro(new InvalidOperationException("La migración 0003 cambió.")));
        var otra = ComandosDelCentral.MensajeSeguro(new ArgumentException("clave-ficticia-784"));
        Assert.Equal("ArgumentException (detalle omitido).", otra);
        Assert.DoesNotContain("clave-ficticia-784", otra, StringComparison.Ordinal);
    }

    /// <summary>D2: la cancelación no es una falla del comando. Con el token ya cancelado, la lectura de la instantánea lanza antes de construir nada.</summary>
    [Fact(Timeout = 300_000)]
    public async Task IT784_4_la_cancelacion_se_propaga_y_no_se_vuelve_un_codigo_de_salida()
    {
        var instantanea = Path.Combine(Path.GetTempPath(), "it784-" + Guid.NewGuid().ToString("N") + ".tsv");
        await File.WriteAllTextAsync(instantanea, string.Empty);
        try
        {
            using var cancelacion = new CancellationTokenSource();
            await cancelacion.CancelAsync();
            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ComandosDelCentral.EjecutarAsync(
                ["registrar-respaldo", "--resultado", "correcto", "--instantanea", instantanea], new StringWriter(), new StringWriter(), Configurar(CadenaMalEscrita), cancelacion.Token));
        }
        finally
        {
            File.Delete(instantanea);
        }
    }

    [Theory]
    [InlineData("UserID=u799")]
    [InlineData("User ID = u799")]
    [InlineData("Initial Catalog=b799")]
    [InlineData("Address=10.0.0.1")]
    [InlineData("Network Address = 10.0.0.1")]
    [InlineData("Addr=x")]
    [InlineData("Server = 10.0.0.1")]
    [InlineData("Pwd =clave-ficticia-799")]
    [InlineData("PASSWORD = clave-ficticia-799")]
    [InlineData("uid  =  u799")]
    public void IT799_1_el_filtro_reconoce_los_sinonimos_y_los_espacios_alrededor_del_igual(string forma)
    {
        Assert.Equal(
            "revise la configuración de la base.",
            ComandosDelCentral.MensajeSeguro(new InvalidOperationException("No se pudo abrir con " + forma + " en la cadena.")));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_727c_13_la_ficha_crea_la_organizacion_y_la_invitacion_juntas_o_ninguna()
    {
        var admin = await MySql.CrearBaseVaciaAsync();
        var organizacion = Guid.Parse("00000000-0000-7000-8000-0000007270d1");
        var ficha = new FichaDeAdopcion(
            new(organizacion, "Organización Ficticia de Ficha"), new(Guid.CreateVersion7(), "Razón Ficticia Reservada", "FIC030303CCC", "MXN", "UTC", true),
            new(Guid.CreateVersion7(), "MTZ", "Matriz Ficticia", null)).Escribir();
        var salida = new StringWriter();
        var errores = new StringWriter();
        Task<int> InvitarAsync(string texto, string correo, params string[] demas) => ComandosDelCentral.EjecutarAsync(
            ["invitar-administrador", "--correo", correo, "--ficha", "-", .. demas], new StringReader(texto), salida, errores, Configurar(admin));

        // La invitación falla después de crear la organización: no queda nada (una sola transacción).
        Assert.Equal(ComandosDelCentral.Fallido, await InvitarAsync(ficha, "correo-sin-arroba"));
        Assert.Equal(0L, await NumeroAsync(admin, "SELECT COUNT(*) FROM core_organizacion"));

        // AC-04: la ficha alterada se rechaza sin escribir nada.
        Assert.Equal(ComandosDelCentral.Fallido, await InvitarAsync(ficha.Replace("\"MTZ\"", "\"MTY\"", StringComparison.Ordinal), Correo));
        Assert.Contains("core.datos_invalidos", errores.ToString(), StringComparison.Ordinal);
        Assert.Equal(0L, await NumeroAsync(admin, "SELECT COUNT(*) FROM core_organizacion"));
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await InvitarAsync(ficha, Correo, "--nombre", "Otra Ficticia"));
        Assert.Equal(ComandosDelCentral.UsoIncorrecto, await InvitarAsync(ficha, Correo, "--organizacion", organizacion.ToString()));

        Assert.Equal(ComandosDelCentral.Correcto, await InvitarAsync(ficha, Correo));
        Assert.Contains("Organización creada: " + organizacion, salida.ToString(), StringComparison.Ordinal);
        Assert.Equal(1L, await NumeroAsync(admin, $"SELECT COUNT(*) FROM core_organizacion WHERE id = UUID_TO_BIN('{organizacion}') AND nombre = 'Organización Ficticia de Ficha'"));
        Assert.Equal(1L, await NumeroAsync(admin, $"SELECT COUNT(*) FROM core_invitacion WHERE organizacion_id = UUID_TO_BIN('{organizacion}') AND tipo = 'organizacion'"));

        // Repetirlo solo invita, y lo avisa: la ficha no prueba su origen.
        Assert.DoesNotContain("ya existía", salida.ToString(), StringComparison.Ordinal);
        Assert.Equal(ComandosDelCentral.Correcto, await InvitarAsync(ficha, Correo));
        Assert.Contains("AVISO: la organización " + organizacion + " ya existía", salida.ToString(), StringComparison.Ordinal);
        Assert.Equal(1L, await NumeroAsync(admin, "SELECT COUNT(*) FROM core_organizacion"));
        Assert.Equal(2L, await NumeroAsync(admin, "SELECT COUNT(*) FROM core_invitacion"));

        // Otra organización con el mismo nombre y otro identificador: se niega y remite a reinstalar.
        var otra = new FichaDeAdopcion(
            new(Guid.CreateVersion7(), "Organización Ficticia de Ficha"), new(Guid.CreateVersion7(), "Razón Ficticia Reservada", "FIC030303CCC", "MXN", "UTC", true),
            new(Guid.CreateVersion7(), "MTZ", "Matriz Ficticia", null)).Escribir();
        Assert.Equal(ComandosDelCentral.Fallido, await InvitarAsync(otra, Correo));
        Assert.Contains("Reinstale el central", errores.ToString(), StringComparison.Ordinal);
        Assert.Equal(1L, await NumeroAsync(admin, "SELECT COUNT(*) FROM core_organizacion"));
        Assert.Equal(2L, await NumeroAsync(admin, "SELECT COUNT(*) FROM core_invitacion"));

        // Nada de la ficha sale por la consola.
        Assert.DoesNotContain("Razón Ficticia Reservada", salida.ToString() + errores, StringComparison.Ordinal);
        Assert.DoesNotContain("FIC030303CCC", salida.ToString() + errores, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("La migración 0003 cambió.")]
    [InlineData("a = b")]
    public void IT799_2_un_mensaje_sin_formas_de_la_cadena_pasa_intacto(string mensaje)
    {
        Assert.Equal(mensaje, ComandosDelCentral.MensajeSeguro(new InvalidOperationException(mensaje)));
    }

    [Fact]
    public void IT799_3_las_demas_excepciones_siguen_dando_solo_el_tipo()
    {
        Assert.Equal("ArgumentException (detalle omitido).", ComandosDelCentral.MensajeSeguro(new ArgumentException("UserID=u799")));
    }
}

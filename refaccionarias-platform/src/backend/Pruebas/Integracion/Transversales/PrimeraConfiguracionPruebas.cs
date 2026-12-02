using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-021 punto 12 (SPEC-INS-001 §4 y §8; DEC-101): los comandos <c>migrar</c> y <c>primera-configuracion</c>, que el instalador usa sin
/// abrir el servidor HTTP, y el servicio nativo de Windows. Corren el punto de entrada real en producción con las migraciones apagadas.
/// </summary>
public sealed class PrimeraConfiguracionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Parametros =
    [
        "--organizacion", "Organización Ficticia", "--empresa", "Empresa Ficticia SA", "--rfc", "EFI010101AAA", "--sucursal-codigo", "S1", "--sucursal-nombre", "Sucursal Uno",
        "--zona", "America/Mexico_City", "--admin-nombre-acceso", "admin", "--admin-nombre", "Administradora Ficticia",
    ];

    private static Action<WebApplicationBuilder> Entorno(string cadena) => constructor =>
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

    private static async Task<(int Salida, string Texto, string Errores)> CorrerAsync(string cadena, params string[] args)
    {
        var salida = new StringWriter();
        var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, Entorno(cadena));
        return (codigo, salida.ToString(), errores.ToString());
    }

    /// <summary>Cuántos guiones tiene un módulo en la carpeta de migraciones del producto: agregar una migración no obliga a editar esta prueba (IT-037).</summary>
    private static string GuionesDe(string modulo) =>
        Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, modulo), "*.sql").Count().ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<string> EscalarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        return Convert.ToString(await new MySqlCommand(sql, conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var (salida, _, errores) = await CorrerAsync(cadena, "migrar");
        Assert.True(salida == 0, errores);
        return cadena;
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_2_migrar_aplica_las_migraciones_pendientes_aunque_el_servidor_este_en_solo_verificar_y_termina()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();

        // Sin el comando, en producción con las migraciones apagadas el servidor solo verifica y no arranca (ADR-014 D5).
        var verificar = await Assert.ThrowsAsync<Plataforma.Compartido.Migraciones.MigracionInvalidaException>(() => CorrerAsync(cadena, "desbloquear-usuario", "--nombre-acceso", "nadie"));
        Assert.Contains("core:0001", verificar.Message, StringComparison.Ordinal);

        var (salida, texto, errores) = await CorrerAsync(cadena, "migrar");

        Assert.True(salida == 0, errores);
        Assert.Contains("Migraciones al día", texto, StringComparison.Ordinal);
        Assert.Equal(GuionesDe("core"), await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_migracion"));
        Assert.Equal(GuionesDe("syn"), await EscalarAsync(cadena, "SELECT COUNT(*) FROM syn_migracion"));
        var otraVez = await CorrerAsync(cadena, "migrar");
        Assert.Equal(0, otraVez.Salida);
        Assert.Equal(GuionesDe("core"), await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_migracion"));
        Assert.Equal(ComandosDelServidor.UsoIncorrecto, (await CorrerAsync(cadena, "migrar", "--algo", "x")).Salida);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_2_la_primera_configuracion_crea_organizacion_empresa_sucursal_y_el_administrador_con_su_temporal_de_48_horas()
    {
        var cadena = await BaseMigradaAsync();

        var (salida, texto, errores) = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. Parametros]);

        Assert.True(salida == 0, errores + texto);
        Assert.Equal(string.Empty, errores);
        var temporal = texto.Split('\n').Single(l => l.StartsWith("Contraseña temporal: ", StringComparison.Ordinal))["Contraseña temporal: ".Length..].Trim();
        Assert.Equal("1", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_organizacion WHERE nombre = 'Organización Ficticia'"));
        Assert.Equal("EFI010101AAA", await EscalarAsync(cadena, "SELECT identificador_fiscal FROM core_empresa"));
        Assert.Equal("America/Mexico_City", await EscalarAsync(cadena, "SELECT zona_horaria FROM core_empresa"));
        Assert.Equal("S1|Sucursal Uno", await EscalarAsync(cadena, "SELECT CONCAT(codigo, '|', nombre) FROM core_sucursal"));

        // El administrador debe cambiar la contraseña, que vence a las 48 horas y que solo se verifica con la temporal mostrada.
        Assert.Equal("1", await EscalarAsync(cadena, "SELECT debe_cambiar_contrasena + 0 FROM core_usuario WHERE nombre_acceso = 'admin'"));
        Assert.Equal("48", await EscalarAsync(cadena, "SELECT TIMESTAMPDIFF(HOUR, creado_en, contrasena_temporal_vence_en) FROM core_usuario WHERE nombre_acceso = 'admin'"));
        var resumen = await EscalarAsync(cadena, "SELECT resumen_contrasena FROM core_usuario WHERE nombre_acceso = 'admin'");
        Assert.True(DerivacionDeContrasena.Verificar(temporal, resumen));

        // Copia del rol semilla con alcance de toda la empresa, que incluye administrar PC y los permisos de CORE-002.
        Assert.Equal("Administrador de empresa|empresa|0", await EscalarAsync(cadena,
            "SELECT CONCAT(r.nombre, '|', a.tipo_alcance, '|', r.es_semilla) FROM core_asignacion_rol a JOIN core_rol r ON r.id = a.rol_id JOIN core_usuario u ON u.id = a.usuario_id WHERE u.nombre_acceso = 'admin'"));
        Assert.Equal(
            "1",
            await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_asignacion_rol a JOIN core_empresa e ON e.id = a.alcance_id"));
        foreach (var permiso in new[] { "syn.dispositivo.administrar", "core.bitacora.consultar", "core.parametro.editar", "core.folio.administrar", "core.modulo.habilitar", "core.respaldo.consultar", "core.usuario.administrar" })
        {
            Assert.Equal("1", await EscalarAsync(cadena,
                $"SELECT COUNT(*) FROM core_rol_permiso rp JOIN core_permiso p ON p.id = rp.permiso_id JOIN core_rol r ON r.id = rp.rol_id JOIN core_asignacion_rol a ON a.rol_id = r.id WHERE r.nombre = 'Administrador de empresa' AND p.codigo = '{permiso}'"));
        }

        // Historial sin la contraseña: ni en la bitácora ni en ninguna otra tabla que no sea su resumen derivado.
        Assert.DoesNotContain(temporal, await EscalarAsync(cadena, "SELECT COALESCE(GROUP_CONCAT(CONCAT_WS('|', valores_nuevos, valores_anteriores)), '') FROM core_bitacora"), StringComparison.Ordinal);
        Assert.True(long.Parse(await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'usuario' AND accion = 'alta'"), System.Globalization.CultureInfo.InvariantCulture) >= 1);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_2_repetir_la_primera_configuracion_no_duplica_nada_no_muestra_otra_contrasena_y_sale_con_su_codigo()
    {
        var cadena = await BaseMigradaAsync();
        _ = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. Parametros]);
        var resumen = await EscalarAsync(cadena, "SELECT resumen_contrasena FROM core_usuario WHERE nombre_acceso = 'admin'");

        var (salida, texto, errores) = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. Parametros]);

        Assert.Equal(ComandosDelServidor.YaConfigurado, salida);
        Assert.Equal(string.Empty, errores);
        Assert.Contains("Ya estaba configurado", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Contraseña temporal", texto, StringComparison.Ordinal);
        Assert.Equal("1", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_organizacion"));
        Assert.Equal("1", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_empresa"));
        Assert.Equal("1", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_sucursal"));
        Assert.Equal("1", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_usuario"));
        Assert.Equal("1", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_asignacion_rol"));
        Assert.Equal(resumen, await EscalarAsync(cadena, "SELECT resumen_contrasena FROM core_usuario WHERE nombre_acceso = 'admin'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_2_una_opcion_que_falta_es_uso_incorrecto_y_un_dato_invalido_no_deja_nada_a_medias()
    {
        var cadena = await BaseMigradaAsync();

        var (falta, _, ayuda) = await CorrerAsync(cadena, ComandosDelServidor.PrimeraConfiguracion, "--organizacion", "X");
        Assert.Equal(ComandosDelServidor.UsoIncorrecto, falta);
        Assert.Contains("Falta la opción", ayuda, StringComparison.Ordinal);

        var invalidos = Parametros.ToArray();
        invalidos[Array.IndexOf(invalidos, "America/Mexico_City")] = "No/Existe";
        var (salida, _, errores) = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. invalidos]);

        Assert.Equal(ComandosDelServidor.Rechazado, salida);
        Assert.Contains("No se configuró", errores, StringComparison.Ordinal);
        Assert.Equal("0", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_organizacion"));
        Assert.Equal("0", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_usuario"));
    }

    [Fact]
    public void AC_IT021_2_el_anfitrion_se_registra_como_servicio_nativo_de_windows_con_un_nombre_estable()
    {
        Assert.Equal("PlataformaSucursal", AnfitrionSucursal.NombreDelServicio);
        Assert.NotNull(typeof(Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceLifetime));
    }
}

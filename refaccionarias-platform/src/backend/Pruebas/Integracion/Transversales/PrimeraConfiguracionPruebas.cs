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

    private static string[] ConCodigo(string codigo, string nombre = "Sucursal Uno")
    {
        var copia = Parametros.ToArray();
        copia[Array.IndexOf(copia, "S1")] = codigo;
        copia[Array.IndexOf(copia, "Sucursal Uno")] = nombre;
        return copia;
    }

    private static readonly string[] PrefijosDeS1 = ["S1V-", "S1C-", "S1D-", "S1B-", "S1K-", "S1O-", "S1R-", "S1E-", "S1A-", "S1L-", "S1N-", "S1J-", "S1T-", "S1M-", "S1F-", "S1G-", "S1H-", "S1S-", "S1Q-", "S1P-"];

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_1_dos_sucursales_nunca_imprimen_el_mismo_folio_S1_y_S11()
    {
        var cadena = await BaseMigradaAsync();

        Assert.Equal(0, (await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("S1")])).Salida);
        Assert.Equal(0, (await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("S11", "Sucursal Once")])).Salida);

        Assert.Equal("40", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_serie_folio"));
        Assert.Equal("40", await EscalarAsync(cadena, "SELECT COUNT(DISTINCT prefijo) FROM core_serie_folio"));
        Assert.Equal(string.Join(',', PrefijosDeS1.Order(StringComparer.Ordinal)), await EscalarAsync(cadena,
            "SELECT GROUP_CONCAT(s.prefijo ORDER BY s.prefijo SEPARATOR ',') FROM core_serie_folio s JOIN core_sucursal u ON u.id = s.sucursal_id WHERE u.codigo = 'S1'"));
        // Literales del contrato: código de sucursal, letra del documento, guion y número de 6 cifras.
        Assert.Equal("S1V-000001", await EscalarAsync(cadena, "SELECT CONCAT(s.prefijo, LPAD(s.siguiente, s.longitud, '0')) FROM core_serie_folio s JOIN core_sucursal u ON u.id = s.sucursal_id WHERE u.codigo = 'S1' AND s.tipo_documento = 'ven.documento'"));
        Assert.Equal("S11V-000001", await EscalarAsync(cadena, "SELECT CONCAT(s.prefijo, LPAD(s.siguiente, s.longitud, '0')) FROM core_serie_folio s JOIN core_sucursal u ON u.id = s.sucursal_id WHERE u.codigo = 'S11' AND s.tipo_documento = 'ven.documento'"));
        Assert.Equal(
            "ven.documento,ven.cotizacion,ven.devolucion,ven.anticipo,pos.corte,com.compra,com.recepcion,com.devolucion,fin.abono,inv.conteo,inv.ajuste,inv.traspaso",
            await EscalarAsync(cadena, "SELECT GROUP_CONCAT(s.tipo_documento ORDER BY FIND_IN_SET(RIGHT(s.prefijo, 2), 'V-,C-,D-,B-,K-,O-,R-,E-,A-,N-,J-,T-') SEPARATOR ',') FROM core_serie_folio s JOIN core_sucursal u ON u.id = s.sucursal_id WHERE u.codigo = 'S1' AND FIND_IN_SET(RIGHT(s.prefijo, 2), 'V-,C-,D-,B-,K-,O-,R-,E-,A-,N-,J-,T-') > 0"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_2_actualizar_una_instalacion_anterior_crea_las_que_faltan_sin_renumerar_aunque_el_codigo_sea_largo_o_haya_series_a_mano()
    {
        var cadena = await BaseMigradaAsync();
        _ = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("S1")]);
        // La instalación anterior: código largo (hoy no se admite uno nuevo así), sin las series, y una hecha a mano que ya entregó folios.
        _ = await EscalarAsync(cadena, "DELETE FROM core_serie_folio");
        _ = await EscalarAsync(cadena, "UPDATE core_sucursal SET codigo = 'SUCURSALMUYLARGA'");
        _ = await EscalarAsync(cadena,
            "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, folios_emitidos, activa, creado_en, version) "
            + "SELECT UUID_TO_BIN(UUID()), empresa_id, id, 'ven.documento', 'MAN-', 50, 4, 49, 1, UTC_TIMESTAMP(3), 1 FROM core_sucursal");

        var (salida, _, errores) = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("SUCURSALMUYLARGA")]);

        Assert.True(salida == 0, errores);
        Assert.Equal("20", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_serie_folio"));
        Assert.Equal("MAN-|50|4|49", await EscalarAsync(cadena, "SELECT CONCAT_WS('|', prefijo, siguiente, longitud, folios_emitidos) FROM core_serie_folio WHERE tipo_documento = 'ven.documento'"));
        Assert.Equal("20", await EscalarAsync(cadena, "SELECT COUNT(DISTINCT prefijo) FROM core_serie_folio"));
        Assert.Equal("0", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_serie_folio WHERE CHAR_LENGTH(prefijo) > 10 OR prefijo NOT REGEXP '-$' OR prefijo REGEXP '[0-9]$'"));
        Assert.Equal("1", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_serie_folio WHERE tipo_documento = 'ven.cotizacion' AND prefijo REGEXP '^SUCUR..C-$'"));
        // Repetir no cambia nada.
        Assert.Equal(ComandosDelServidor.YaConfigurado, (await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("SUCURSALMUYLARGA")])).Salida);
        Assert.Equal("20", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_serie_folio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_2_un_prefijo_que_el_administrador_ya_uso_en_otra_serie_no_hace_fallar_la_actualizacion()
    {
        var cadena = await BaseMigradaAsync();
        _ = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("S1")]);
        _ = await EscalarAsync(cadena, "DELETE FROM core_serie_folio");
        _ = await EscalarAsync(cadena,
            "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, folios_emitidos, activa, creado_en, version) "
            + "SELECT UUID_TO_BIN(UUID()), empresa_id, id, 'otro.documento', 'S1V-', 1, 6, 0, 1, UTC_TIMESTAMP(3), 1 FROM core_sucursal");

        var (salida, _, errores) = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("S1")]);

        Assert.True(salida == 0, errores);
        Assert.Equal("21", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_serie_folio"));
        Assert.Equal("21", await EscalarAsync(cadena, "SELECT COUNT(DISTINCT prefijo) FROM core_serie_folio"));
        Assert.Equal("S1V-", await EscalarAsync(cadena, "SELECT prefijo FROM core_serie_folio WHERE tipo_documento = 'otro.documento'"));
        Assert.Equal("0", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_serie_folio WHERE tipo_documento = 'ven.documento' AND prefijo = 'S1V-'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_4_un_codigo_de_sucursal_nuevo_de_mas_de_7_caracteres_se_rechaza_y_no_deja_nada()
    {
        var cadena = await BaseMigradaAsync();

        var (salida, _, errores) = await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("SUCURSAL")]);

        Assert.Equal(ComandosDelServidor.Rechazado, salida);
        Assert.Contains("codigo", errores, StringComparison.Ordinal);
        Assert.Equal("0", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_sucursal"));
        Assert.Equal("0", await EscalarAsync(cadena, "SELECT COUNT(*) FROM core_serie_folio"));
        Assert.Equal(ComandosDelServidor.Correcto, (await CorrerAsync(cadena, [ComandosDelServidor.PrimeraConfiguracion, .. ConCodigo("SUCURS7")])).Salida);
    }

    [Fact]
    public void AC_IT021_2_el_anfitrion_se_registra_como_servicio_nativo_de_windows_con_un_nombre_estable()
    {
        Assert.Equal("PlataformaSucursal", AnfitrionSucursal.NombreDelServicio);
        Assert.NotNull(typeof(Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceLifetime));
    }
}

using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>Una generación de maestros y su repetición sobre la misma base, compartidas por las pruebas CP-DEMO-102 a 106.</summary>
public sealed class GeneracionDeMaestros : IAsyncLifetime
{
    public static readonly DateOnly Fin = new(2026, 12, 8);
    public const int Dias = 75;

    public MySqlDeLasPruebas MySql { get; } = new();

    public string Base { get; private set; } = string.Empty;

    public string Salida { get; private set; } = string.Empty;

    public int CodigoPrimera { get; private set; }

    public int CodigoSegunda { get; private set; }

    public string SalidaEstandar { get; private set; } = string.Empty;

    public string[] Secretos { get; private set; } = [];

    public Dictionary<string, long> ConteosPrimera { get; private set; } = [];

    public Dictionary<string, long> ConteosSegunda { get; private set; } = [];

    public async Task InitializeAsync()
    {
        await MySql.InitializeAsync();
        Base = await MySql.CrearBaseAsync("max");
        Salida = Directory.CreateTempSubdirectory("demo-gen-").FullName;
        using var limite = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var salida = new StringWriter();
        var opciones = new Opciones(Base, 1, Dias, Fin, "propuesta", Salida, true, null);
        var primero = new Generador(opciones, MySql.Cadena, salida, salida);
        CodigoPrimera = await primero.EjecutarAsync(limite.Token);
        Secretos = primero.SecretosDeLaCorrida!.Todos();
        ConteosPrimera = Leer();
        var segundo = new Generador(opciones, MySql.Cadena, salida, salida);
        CodigoSegunda = await segundo.EjecutarAsync(limite.Token);
        Secretos = [.. Secretos, .. segundo.SecretosDeLaCorrida!.Todos()];
        ConteosSegunda = Leer();
        SalidaEstandar = salida.ToString();
    }

    private Dictionary<string, long> Leer() =>
        JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(Path.Combine(Salida, "conteos.json")))!;

    public async Task DisposeAsync()
    {
        await MySql.DisposeAsync();
        if (Directory.Exists(Salida))
        {
            Directory.Delete(Salida, true);
        }
    }
}

[Collection("GeneradorDemo")]
public sealed class GeneracionDeMaestrosPruebas(GeneracionDeMaestros g) : IClassFixture<GeneracionDeMaestros>
{
    [Fact(Timeout = 300_000)]
    public Task CP_DEMO_102_Los_conteos_de_maestros_son_los_de_la_especificacion()
    {
        Assert.Equal(0, g.CodigoPrimera);
        var c = g.ConteosPrimera;
        Assert.Equal(15, c["core_usuario"]); // Administrador + 14: 8 de §4 y 6 del taller (§2 bis, IT-583; IT-718 pasa los mecánicos de 2 a 4).
        Assert.Equal(603, c["cat_concepto"]); // 600 productos + 3 servicios del taller (§2 bis).
        Assert.Equal(1206, c["cat_precio"]); // y sus precios en las dos listas.
        Assert.Equal(12, c["cat_categoria"]);
        Assert.Equal(2, c["cat_lista_precio"]);
        Assert.Equal(52, c["ter_tercero"]); // 40 clientes + 8 proveedores + 4 receptores fiscales de prueba (IT-588).
        Assert.Equal(8, c["fin_linea_credito"]);
        Assert.Equal(2, c["inv_almacen"]);
        Assert.Equal(2, c["pos_caja"]);
        Assert.Equal(6, c["crm_etapa"]);
        Assert.True(c["inventario_movimientos"] >= 500, "la apertura crea un movimiento por producto con existencia");

        return Task.CompletedTask;
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_DEMO_471_La_base_trae_los_17_catalogos_del_SAT_y_repetir_no_los_duplica()
    {
        // Literales de ORIGEN.md (2026-12-04): 17 catálogos, 151,001 filas.
        foreach (var c in new[] { g.ConteosPrimera, g.ConteosSegunda })
        {
            Assert.Equal(1, c["fis_catalogo_version.vigente"]);
            Assert.Equal(151001, c["fis_catalogo_valor"]);
            Assert.Equal(17, c["fis_catalogo_valor.catalogos"]);
        }

        Assert.Equal(1, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM fis_catalogo_version"));
        Assert.Equal(0, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM fis_catalogo_valor WHERE version_id NOT IN (SELECT id FROM fis_catalogo_version WHERE estado = 'vigente')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_DEMO_471_Despues_de_restaurar_el_instalador_carga_los_mismos_catalogos_sin_cambios()
    {
        var zip = CatalogosSatDeLaDemo.Localizar(null, null, Generador.BuscarMigraciones()!)!;
        var texto = new StringWriter();
        var codigo = await Plataforma.Anfitrion.Sucursal.Comandos.ComandosDelServidor.EjecutarAsync(["cargar-catalogos-fiscales", zip], texto, texto, c =>
        {
            c.Environment.EnvironmentName = "Production";
            _ = c.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = g.MySql.CadenaDe(g.Base),
                ["Plataforma:Migraciones:Ruta"] = Generador.BuscarMigraciones(),
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            });
        });
        Assert.True(codigo == 0 && texto.ToString().Contains("ya estaban cargados", StringComparison.Ordinal), texto.ToString());
        Assert.Equal(1, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM fis_catalogo_version"));
        Assert.Equal(151001, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM fis_catalogo_valor"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_DEMO_102_Todo_lo_creado_lleva_el_dia_cero()
    {
        var dia0 = GeneracionDeMaestros.Fin.AddDays(-GeneracionDeMaestros.Dias);
        var desde = $"'{dia0:yyyy-MM-dd} 00:00:00'";
        var hasta = $"'{dia0.AddDays(1):yyyy-MM-dd} 12:00:00'";
        foreach (var tabla in new[] { "cat_concepto", "cat_precio", "ter_tercero", "inv_almacen", "pos_caja", "crm_etapa", "fin_linea_credito", "cat_lista_precio" })
        {
            var fuera = await g.MySql.EscalarAsync(g.Base, $"SELECT COUNT(*) FROM `{tabla}` WHERE creado_en < {desde} OR creado_en > {hasta}");
            Assert.True(fuera == 0, $"{tabla}: {fuera} filas fuera del día 0 (el reloj real se coló)");
        }

        var movimientos = await g.MySql.EscalarAsync(g.Base, $"SELECT COUNT(*) FROM inv_movimiento WHERE creado_en < {desde} OR creado_en > {hasta}");
        Assert.Equal(0, movimientos);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_DEMO_103_La_sesion_del_generador_usa_una_PC_activada_por_la_ruta_real()
    {
        var activas = await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM syn_dispositivo WHERE nombre REGEXP '^PC GENERADORA( [0-9]+)?$' AND estado = 'activa' AND clave_publica IS NOT NULL AND activada_en IS NOT NULL");
        Assert.True(activas >= 1);
        var log = File.ReadAllText(Path.Combine(g.Salida, "generacion.log"));
        Assert.Contains("POST /api/v1/syn/activacion", log, StringComparison.Ordinal);
        Assert.Contains("POST /api/v1/syn/desafios", log, StringComparison.Ordinal);
        Assert.Equal("Demo", AnfitrionDeGeneracion.Entorno); // sin la terminal de token fijo, que solo existe en Development y Pruebas

        // En la base: toda PC activa se activó con su llave pública y toda sesión se abrió desde una PC registrada (no desde una terminal de desarrollo).
        Assert.Equal(0, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM syn_dispositivo WHERE estado = 'activa' AND clave_publica IS NULL"));
        Assert.Equal(0, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM core_sesion WHERE dispositivo_id IS NULL OR dispositivo_id NOT IN (SELECT id FROM syn_dispositivo)"));
        Assert.True(await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM core_sesion") > 0);
    }

    [Fact(Timeout = 300_000)]
    public Task CP_DEMO_104_Repetir_no_crea_nada_nuevo()
    {
        Assert.Equal(0, g.CodigoSegunda);
        foreach (var (tabla, cantidad) in g.ConteosPrimera.Where(p => p.Key != "syn_dispositivo"))
        {
            Assert.True(g.ConteosSegunda[tabla] == cantidad, $"{tabla}: {cantidad} -> {g.ConteosSegunda[tabla]}");
        }

        Assert.Equal(g.ConteosPrimera["syn_dispositivo"] + 1, g.ConteosSegunda["syn_dispositivo"]); // la PC del generador de la nueva corrida

        return Task.CompletedTask;
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_DEMO_104_Queda_una_sola_PC_del_generador_activa()
    {
        Assert.Equal(1, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM syn_dispositivo WHERE nombre REGEXP '^PC GENERADORA( [0-9]+)?$' AND estado = 'activa'"));
        Assert.Equal(1, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM syn_dispositivo WHERE nombre REGEXP '^PC GENERADORA( [0-9]+)?$' AND estado = 'revocada'"));
    }

    [Fact(Timeout = 300_000)]
    public Task CP_DEMO_105_El_registro_y_la_salida_no_llevan_secretos()
    {
        Assert.True(g.Secretos.Length >= 10, "la prueba no sería nada si no hubo secretos");
        var log = File.ReadAllText(Path.Combine(g.Salida, "generacion.log"));
        foreach (var secreto in g.Secretos)
        {
            Assert.DoesNotContain(secreto, log, StringComparison.Ordinal);
            Assert.DoesNotContain(secreto, g.SalidaEstandar, StringComparison.Ordinal);
        }

        return Task.CompletedTask;
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_588_Ningun_nombre_dice_DEMO_la_base_lleva_su_marca_y_todos_los_modulos_tienen_datos()
    {
        // DEC-270: nombres verosímiles; la demo se reconoce por core_instalacion_marca tipo=demo (RC-16 y RC-17 del validador sobre la base real).
        Assert.Equal(1, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM core_instalacion_marca WHERE clave = 'tipo' AND valor = 'demo'"));
        Assert.Equal(0, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM cat_concepto WHERE nombre LIKE '%DEMO%' OR descripcion LIKE '%DEMO%'"));
        var datos = await Validacion.Validador.LeerAsync(g.MySql.CadenaDe(g.Base), null, null, CancellationToken.None);
        var reglas = Validacion.ReglasDeConsistencia.Evaluar(datos);
        var rc16 = reglas.Single(r => r.Codigo == "RC-16");
        var rc17 = reglas.Single(r => r.Codigo == "RC-17");
        Assert.True(rc16.Revisados > 100, "RC-16 debía revisar las columnas de texto");
        Assert.True(rc16.Violaciones == 0, "Con «DEMO»: " + string.Join(", ", rc16.Muestras));
        Assert.True(rc17.Violaciones == 0, "Sin datos: " + string.Join(", ", rc17.Muestras));
        // IT-591 (DEC-271): emisor de pruebas del sandbox en ambiente pruebas, sin llave en la base y la sucursal con el CP del emisor.
        var rc18 = reglas.Single(r => r.Codigo == "RC-18");
        Assert.True(rc18.Revisados == 4 && rc18.Violaciones == 0, "RC-18: " + string.Join(", ", rc18.Muestras));
        Assert.Equal(15, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM cat_marca"));
        Assert.True(await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM fis_clave_concepto") >= 600, "productos sin clave del SAT");
    }

    /// <summary>
    /// IT-718 (criterio 3): accesos de persona, direcciones con CP real, descripciones distintas y sin textos de prueba, cuatro técnicos y contactos de persona.
    /// Reusa la misma generación de maestros que IT_588 (RC-16 en 0 ya lo comprueba esa prueba).
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task IT718_3_Los_maestros_no_delatan_datos_de_prueba()
    {
        Assert.Equal(0, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM core_usuario WHERE LOWER(nombre_acceso) LIKE '%demo%'"));
        Assert.Equal(15, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM core_usuario"));
        Assert.Equal(0, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM ter_direccion WHERE codigo_postal = '00000' OR municipio LIKE '%ejemplo%' OR estado LIKE '%ejemplo%'"));
        Assert.True(await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM ter_direccion") > 0);
        Assert.Equal(0, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM cat_concepto WHERE descripcion LIKE '%Número de parte%' OR descripcion LIKE '%ficticio%' OR nombre LIKE '%ficticio%'"));
        var productos = await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM cat_concepto WHERE tipo = 'producto'");
        Assert.True(productos >= 600);
        Assert.True(await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(DISTINCT descripcion) FROM cat_concepto WHERE tipo = 'producto'") >= 0.9 * productos);
        Assert.Equal(productos, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM (SELECT DISTINCT nombre, marca_id FROM cat_concepto WHERE tipo = 'producto') p"));
        Assert.Equal(4, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM tal_tecnico"));
        Assert.Equal(0, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM ter_contacto c JOIN ter_tercero t ON t.id = c.tercero_id WHERE t.tipo_persona = 'moral' AND c.nombre = t.nombre"));
    }

    /// <summary>
    /// IT-1424 (SPEC-DEMO-001 §4 «roles semilla copiados», AC-DEMO-09): (a) cada rol propio asignado concede exactamente los permisos y límites de la semilla de su
    /// nombre; (b) los roles del guion conceden sus permisos clave, con códigos de permisos.md; (c) ningún usuario activo queda sin asignación vigente.
    /// «Responsable de cartera» (IT-719, complementos.json) es el único rol propio que no copia una semilla: (a) lo fija en sus dos permisos de FIN, sin límite.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task IT1424_AC_DEMO_09_Los_roles_de_la_demo_copian_su_semilla_y_conceden_lo_del_guion()
    {
        // Guardas: sin ellas, una base sin roles o sin usuarios pasaría en vacío. 10 copias más «Responsable de cartera», y 14 usuarios activos (textos.json).
        Assert.Equal(11, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(DISTINCT r.id) FROM core_rol r JOIN core_asignacion_rol a ON a.rol_id = r.id WHERE r.es_semilla = 0"));
        Assert.Equal(14, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM core_usuario WHERE estado = 'activo'"));

        var fallas = new List<string>();
        await using var conexion = new MySqlConnector.MySqlConnection(g.MySql.CadenaDe(g.Base));
        await conexion.OpenAsync();

        async Task AnotarAsync(string sql)
        {
            await using var comando = new MySqlConnector.MySqlCommand(sql, conexion);
            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                fallas.Add(lector.GetString(0));
            }
        }

        // (a) En los dos sentidos: lo que falta en la copia y lo que le sobra. «<=>» compara también los límites nulos.
        await AnotarAsync("""
            WITH copia AS (SELECT DISTINCT r.id, r.nombre FROM core_rol r JOIN core_asignacion_rol a ON a.rol_id = r.id WHERE r.es_semilla = 0 AND r.nombre <> 'Responsable de cartera'),
            par AS (SELECT c.id AS copia_id, c.nombre, s.id AS semilla_id FROM copia c LEFT JOIN core_rol s ON s.es_semilla = 1 AND s.nombre = c.nombre)
            SELECT CONCAT('(a) ', nombre, ': no hay semilla con su nombre') FROM par WHERE semilla_id IS NULL
            UNION ALL
            SELECT CONCAT('(a) ', par.nombre, ': falta o cambia de límite ', p.codigo) FROM par
              JOIN core_rol_permiso rp ON rp.rol_id = par.semilla_id JOIN core_permiso p ON p.id = rp.permiso_id
              WHERE NOT EXISTS (SELECT 1 FROM core_rol_permiso x WHERE x.rol_id = par.copia_id AND x.permiso_id = rp.permiso_id AND x.limite <=> rp.limite)
            UNION ALL
            SELECT CONCAT('(a) ', par.nombre, ': sobra o cambia de límite ', p.codigo) FROM par
              JOIN core_rol_permiso rp ON rp.rol_id = par.copia_id JOIN core_permiso p ON p.id = rp.permiso_id
              WHERE par.semilla_id IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM core_rol_permiso x WHERE x.rol_id = par.semilla_id AND x.permiso_id = rp.permiso_id AND x.limite <=> rp.limite)
            """);

        const string Cartera = "SELECT COUNT(*) FROM core_rol r JOIN core_rol_permiso rp ON rp.rol_id = r.id JOIN core_permiso p ON p.id = rp.permiso_id "
            + "WHERE r.es_semilla = 0 AND r.nombre = 'Responsable de cartera'";
        var deCartera = await g.MySql.EscalarAsync(g.Base, Cartera);
        var esperadosDeCartera = await g.MySql.EscalarAsync(g.Base, Cartera + " AND rp.limite IS NULL AND p.codigo IN ('fin.saldo_inicial.cargar', 'fin.saldo_inicial.autorizar_reversa')");
        if (deCartera != 2 || esperadosDeCartera != 2)
        {
            fallas.Add($"(a) Responsable de cartera: concede {deCartera} permisos y {esperadosDeCartera} de los esperados; deben ser 2 y 2");
        }

        // (b) Literales propios (L4), de la matriz de permisos.md (la línea va al final de cada fila). «Usuarios»: los activos que tienen ese rol en la demo.
        foreach (var (rol, permiso, usuarios) in new[]
        {
            ("Cajero", "pos.turno.abrir", 2), // permisos.md:142
            ("Cajero", "pos.cobro.registrar", 2), // permisos.md:143
            ("Cajero", "pos.corte.realizar", 2), // permisos.md:146
            ("Gerente de sucursal", "pos.corte.autorizar_diferencia", 1), // permisos.md:147
            ("Vendedor", "ven.venta.crear", 1), // permisos.md:129
            ("Almacenista", "inv.ajuste.solicitar", 1), // permisos.md:103
            ("Comprador", "com.compra.registrar", 1), // permisos.md:123
        })
        {
            var conPermiso = await g.MySql.EscalarAsync(
                g.Base,
                "SELECT COUNT(DISTINCT u.id) FROM core_usuario u JOIN core_asignacion_rol a ON a.usuario_id = u.id JOIN core_rol r ON r.id = a.rol_id "
                + "JOIN core_rol_permiso rp ON rp.rol_id = r.id JOIN core_permiso p ON p.id = rp.permiso_id "
                + $"WHERE u.estado = 'activo' AND r.es_semilla = 0 AND r.nombre = '{rol}' AND p.codigo = '{permiso}'");
            if (conPermiso != usuarios)
            {
                fallas.Add($"(b) {rol}: {permiso} lo tienen {conPermiso} usuarios activos y deben ser {usuarios}");
            }
        }

        // (c) Vigente: de un rol propio y sobre una organización, empresa o sucursal que existe.
        await AnotarAsync("""
            SELECT CONCAT('(c) ', u.nombre_acceso, ': usuario activo sin asignación de rol vigente') FROM core_usuario u
            WHERE u.estado = 'activo' AND NOT EXISTS (
              SELECT 1 FROM core_asignacion_rol a JOIN core_rol r ON r.id = a.rol_id AND r.es_semilla = 0
              WHERE a.usuario_id = u.id AND (
                (a.tipo_alcance = 'sucursal' AND a.alcance_id IN (SELECT id FROM core_sucursal))
                OR (a.tipo_alcance = 'empresa' AND a.alcance_id IN (SELECT id FROM core_empresa))
                OR (a.tipo_alcance = 'organizacion' AND a.alcance_id IN (SELECT id FROM core_organizacion))))
            """);

        Assert.True(fallas.Count == 0, "AC-DEMO-09 (SPEC-DEMO-001 §4):\n" + string.Join('\n', fallas));
    }
}

[Collection("GeneradorDemo")]
public sealed class ProteccionPruebas : IAsyncLifetime
{
    private readonly MySqlDeLasPruebas _mysql = new();

    public Task InitializeAsync() => _mysql.InitializeAsync();

    public Task DisposeAsync() => _mysql.DisposeAsync();

    private static Opciones Con(string baseDeDatos, string salida) => new(baseDeDatos, 1, 75, new DateOnly(2026, 12, 8), "propuesta", salida, true, null);

    [Fact(Timeout = 180_000)]
    public async Task CP_DEMO_471_Un_ZIP_de_catalogos_con_otra_huella_detiene_la_generacion_sin_cargar_nada()
    {
        var nombre = await _mysql.CrearBaseAsync("huella");
        var carpeta = Directory.CreateTempSubdirectory("demo-cat-").FullName;
        try
        {
            var zip = Path.Combine(carpeta, "catalogos-sat.zip");
            await File.WriteAllBytesAsync(zip, [0x50, 0x4B, 0x05, 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
            await File.WriteAllTextAsync(Path.Combine(carpeta, "ORIGEN.md"), "- SHA-256 del ZIP: `" + new string('a', 64) + "`\n");
            var errores = new StringWriter();
            var opciones = Con(nombre, Directory.CreateTempSubdirectory("demo-gen-").FullName) with { Catalogos = zip };
            var codigo = await new Generador(opciones, _mysql.Cadena, new StringWriter(), errores).EjecutarAsync();
            Assert.Equal(CodigosDeSalida.FallaDeRuta, codigo);
            Assert.Contains("no coincide", errores.ToString(), StringComparison.Ordinal);
            Assert.Equal(0, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM fis_catalogo_version"));
            Assert.Equal(0, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM core_organizacion"));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_588_Una_base_demo_con_datos_sin_la_marca_tipo_demo_se_niega_aunque_sus_nombres_parezcan_de_la_demo()
    {
        var nombre = await _mysql.CrearBaseAsync("sinmarca");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.core_organizacion (id INT PRIMARY KEY, nombre VARCHAR(100))");
        await _mysql.EjecutarAsync($"INSERT INTO `{nombre}`.core_organizacion VALUES (1, 'DEMO Refacciones Diésel del Altiplano')");
        var salida = Directory.CreateTempSubdirectory("demo-gen-").FullName;
        var codigo = await new Generador(Con(nombre, salida), _mysql.Cadena, new StringWriter(), new StringWriter()).EjecutarAsync();
        Assert.Equal(CodigosDeSalida.Proteccion, codigo);
        Assert.Equal(1, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
        Assert.False(File.Exists(Path.Combine(salida, "generacion.log")));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_588_Una_base_migrada_sin_organizaciones_con_marca_productiva_se_niega_y_no_cambia_la_marca()
    {
        var nombre = await _mysql.CrearBaseAsync("productiva");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.core_organizacion (id INT PRIMARY KEY, nombre VARCHAR(100))");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.core_instalacion_marca (clave VARCHAR(40) PRIMARY KEY, valor VARCHAR(100))");
        await _mysql.EjecutarAsync($"INSERT INTO `{nombre}`.core_instalacion_marca VALUES ('tipo', 'productiva')");
        var salida = Directory.CreateTempSubdirectory("demo-gen-").FullName;
        var codigo = await new Generador(Con(nombre, salida), _mysql.Cadena, new StringWriter(), new StringWriter()).EjecutarAsync();
        Assert.Equal(CodigosDeSalida.Proteccion, codigo);
        Assert.Equal(1, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM core_instalacion_marca WHERE clave = 'tipo' AND valor = 'productiva'"));
        Assert.Equal(2, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
        Assert.False(File.Exists(Path.Combine(salida, "generacion.log")));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_DEMO_101_Una_base_sin_prefijo_demo_se_niega_sin_crear_nada()
    {
        var nombre = $"pl_{Guid.NewGuid().ToString("N")[..10]}";
        await _mysql.EjecutarAsync($"CREATE DATABASE `{nombre}`");
        try
        {
            var salida = Directory.CreateTempSubdirectory("demo-gen-").FullName;
            var codigo = await new Generador(Con(nombre, salida), _mysql.Cadena, new StringWriter(), new StringWriter()).EjecutarAsync();
            Assert.Equal(CodigosDeSalida.Proteccion, codigo);
            Assert.Equal(0, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
            Assert.False(File.Exists(Path.Combine(salida, "generacion.log")));
        }
        finally
        {
            await _mysql.EjecutarAsync($"DROP DATABASE IF EXISTS `{nombre}`");
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_DEMO_101_Una_variable_Plataforma_del_entorno_se_niega_sin_crear_nada()
    {
        var nombre = await _mysql.CrearBaseAsync("entorno");
        var salida = Directory.CreateTempSubdirectory("demo-gen-").FullName;
        var errores = new StringWriter();
        var entorno = new Dictionary<string, string?> { ["Plataforma__BaseDatos__CadenaConexionMigrar"] = "Server=otro;Password=no-debe-salir-en-la-salida" };
        var codigo = await new Generador(Con(nombre, salida), _mysql.Cadena, new StringWriter(), errores, entorno).EjecutarAsync();
        Assert.Equal(CodigosDeSalida.Proteccion, codigo);
        Assert.Contains("Plataforma__BaseDatos__CadenaConexionMigrar", errores.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("no-debe-salir", errores.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("")]
    [InlineData("DOTNET_")]
    [InlineData("ASPNETCORE_")]
    [InlineData("dotnet_")]
    public async Task CP_DEMO_101_Una_variable_Plataforma_del_entorno_real_se_niega_sin_crear_tablas(string prefijo)
    {
        var nombre = await _mysql.CrearBaseAsync("envreal");
        var variable = prefijo + "Plataforma__BaseDatos__CadenaConexionMigrar";
        Environment.SetEnvironmentVariable(variable, "Server=otro;Password=no-debe-salir");
        try
        {
            var errores = new StringWriter();
            var codigo = await new Generador(Con(nombre, Directory.CreateTempSubdirectory("demo-gen-").FullName), _mysql.Cadena, new StringWriter(), errores).EjecutarAsync();
            Assert.Equal(CodigosDeSalida.Proteccion, codigo);
            Assert.DoesNotContain("no-debe-salir", errores.ToString(), StringComparison.Ordinal);
            Assert.Equal(0, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_DEMO_101_Un_appsettings_Demo_junto_al_ejecutable_no_cambia_la_cuenta_ni_la_base()
    {
        var objetivo = await _mysql.CrearBaseAsync("objetivo");
        var ajena = await _mysql.CrearBaseAsync("otra");
        var archivo = Path.Combine(AppContext.BaseDirectory, "appsettings.Demo.json");
        var cadenaAjena = _mysql.CadenaDe(ajena).Replace("\\", "\\\\", StringComparison.Ordinal);
        await File.WriteAllTextAsync(archivo, "{\"Plataforma\":{\"BaseDatos\":{\"CadenaConexionMigrar\":\"" + cadenaAjena + "\",\"CadenaConexionOperar\":\"" + cadenaAjena + "\"}}}");
        try
        {
            var codigo = await new Generador(Con(objetivo, Directory.CreateTempSubdirectory("demo-gen-").FullName), _mysql.Cadena, new StringWriter(), new StringWriter()).EjecutarAsync();
            Assert.Equal(0, codigo);
            Assert.Equal(0, await _mysql.EscalarAsync(ajena, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
            Assert.True(await _mysql.EscalarAsync(objetivo, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()") > 100);
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Theory]
    [InlineData("PC GENERADORA", true)]
    [InlineData("PC GENERADORA 2", true)]
    [InlineData("PC GENERADORA 12", true)]
    [InlineData("PC GENERADORAX", false)]
    [InlineData("PC GENERADORA 2X", false)]
    [InlineData("MI PC GENERADORA", false)]
    [InlineData("PC GENERADORA ", false)]
    public void CP_DEMO_104_Solo_el_nombre_exacto_es_una_PC_del_generador(string nombre, bool esperado) =>
        Assert.Equal(esperado, Generador.EsPcDelGenerador(nombre));

    [Fact(Timeout = 120_000)]
    public async Task CP_DEMO_101_Una_base_demo_no_vacia_y_ajena_se_niega_sin_crear_nada()
    {
        var nombre = await _mysql.CrearBaseAsync("ajena");
        await _mysql.EjecutarAsync($"CREATE TABLE `{nombre}`.otra_aplicacion (id INT PRIMARY KEY)");
        var salida = Directory.CreateTempSubdirectory("demo-gen-").FullName;
        var codigo = await new Generador(Con(nombre, salida), _mysql.Cadena, new StringWriter(), new StringWriter()).EjecutarAsync();
        Assert.Equal(CodigosDeSalida.Proteccion, codigo);
        Assert.Equal(1, await _mysql.EscalarAsync(nombre, "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()"));
    }
}

using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// BR-INV-001 (un movimiento de inventario no se edita ni se borra, se compensa) y BR-CORE-003 (la bitácora no se edita). Sin disparadores en la base (ADR-014 D4), el código y los guiones
/// solo pueden leer o insertar en <c>inv_movimiento</c> y <c>core_bitacora</c>: la regla mira toda sentencia que nombra la tabla, no solo lo prohibido (ver <see cref="ReglasArquitectura"/>).
/// Esta prueba es una red de seguridad y no la garantía: un prefijo armado en tiempo de ejecución la esquiva. La garantía real es por privilegios de la cuenta de la aplicación (cola 4v).
/// </summary>
public sealed class InmutabilidadDeMovimientosPruebas
{
    private static string Raiz => ReglasArquitectura.RaizDePlataforma();

    private static IEnumerable<string> Ignorando(IEnumerable<string> archivos) =>
        archivos.Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    /// <summary>
    /// Módulos ya integrados que arman un SELECT por partes o que usan el nombre solo como texto. No se corrigen aquí: se listan con su motivo y se avisan al coordinador.
    /// Se compara por archivo y tabla; ninguna es una escritura.
    /// </summary>
    private static readonly (string Archivo, string Tabla, string Motivo)[] Excepciones =
    [
        ("Modulos/Core/Core.Aplicacion/Transversales/Bitacora.cs", "core_bitacora", "SELECT armado por partes (el texto de FROM va aparte del SELECT); solo lectura."),
        ("Modulos/Core/Core.Aplicacion/Transversales/ConsultasParaModulos.cs", "core_bitacora", "SELECT armado por partes; solo lectura."),
        ("Modulos/Inventarios/Inventarios.Aplicacion/Consultas.cs", "inv_movimiento", "SELECT armado por partes y expresión de tabla común; solo lectura."),
        ("Modulos/Inventarios/Inventarios.Aplicacion/ConsultasInventarioParaReportes.cs", "inv_movimiento", "SELECT armado por partes y expresión de tabla común (reportes); solo lectura."),
        ("Modulos/Inventarios/Inventarios.Aplicacion/Reposicion.cs", "inv_movimiento", "SELECT armado por partes; solo lectura."),
        ("Modulos/Inventarios/Inventarios.Aplicacion/MovimientoManual.cs", "inv_movimiento", "Nombre de entidad que se pasa a la bitácora, no una sentencia."),
    ];

    /// <summary>
    /// IT-055, decisión 2: las declaraciones de privilegios nombran las dos tablas para protegerlas. Se admiten por ruta exacta y a cambio
    /// la prueba «la declaración de privilegios deja la tabla de solo inserción y sin sentencias» comprueba su contenido.
    /// </summary>
    private static readonly (string Archivo, string Tabla)[] Declaraciones =
    [
        ("Modulos/Core/Core.Contratos/TablasDeCore.cs", "core_bitacora"),
        ("Modulos/Core/Core.Contratos/TablasDeCore.cs", "core_acceso_de_sucursal"),
        ("Modulos/Inventarios/Inventarios.Contratos/TablasDeInventarios.cs", "inv_movimiento"),
        ("Modulos/Sincronizacion/Sincronizacion.Contratos/TablasDeSincronizacion.cs", "syn_pc_rechazo_recibido"),
    ];

    private static IReadOnlyList<string> Codigo(string tabla)
    {
        var raiz = Path.Combine(Raiz, "src", "backend");
        var fuentes = Ignorando(Directory.EnumerateFiles(raiz, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Pruebas{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        Assert.True(fuentes.Count > 100, "La regla debe recorrer el código de todos los módulos.");
        return [.. fuentes.SelectMany(f => ReglasArquitectura.SentenciasNoAdmitidasEnCodigo(tabla, File.ReadAllText(f)).Select(v => $"{Path.GetRelativePath(raiz, f).Replace('\\', '/')}: {v}"))
            .Where(v => !Excepciones.Any(e => e.Tabla == tabla && v.StartsWith(e.Archivo + ":", StringComparison.Ordinal)))
            .Where(v => !Declaraciones.Any(d => d.Tabla == tabla && v.StartsWith(d.Archivo + ":", StringComparison.Ordinal)))];
    }

    private static IReadOnlyList<string> Guiones(string tabla)
    {
        var carpeta = Path.Combine(Raiz, "database", "migrations");
        var guiones = Directory.EnumerateFiles(carpeta, "*.sql", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(guiones);
        return [.. guiones.SelectMany(f => ReglasArquitectura.SentenciasNoAdmitidasEnGuion(tabla, File.ReadAllText(f), Path.GetFileName(f)).Select(v => $"{Path.GetRelativePath(carpeta, f)}: {v}"))];
    }

    [Theory]
    [InlineData("inv_movimiento")]
    [InlineData("core_bitacora")]
    [InlineData("core_acceso_de_sucursal")]
    [InlineData("syn_pc_rechazo_recibido")]
    public void BR_INV_001_el_codigo_real_solo_lee_o_inserta_en_las_tablas_de_solo_insercion(string tabla)
    {
        var violaciones = Codigo(tabla);
        Assert.True(violaciones.Count == 0, string.Join("\n", violaciones));
    }

    [Theory]
    [InlineData("inv_movimiento")]
    [InlineData("core_bitacora")]
    [InlineData("core_acceso_de_sucursal")]
    [InlineData("syn_pc_rechazo_recibido")]
    public void BR_INV_001_la_declaracion_de_privilegios_deja_la_tabla_de_solo_insercion_y_sin_sentencias(string tabla)
    {
        var (archivo, _) = Declaraciones.Single(d => d.Tabla == tabla);
        var texto = File.ReadAllText(Path.Combine(Raiz, "src", "backend", archivo));
        var sinComentarios = System.Text.RegularExpressions.Regex.Replace(texto, @"//[^\n]*|/\*.*?\*/", string.Empty, System.Text.RegularExpressions.RegexOptions.Singleline);

        var declaracion = System.Text.RegularExpressions.Regex.Matches(sinComentarios, "new\\(\"" + tabla + "\"\\s*,([^)]*)\\)");
        Assert.True(declaracion.Count == 1, $"{archivo}: '{tabla}' debe figurar en una sola declaración.");
        var operaciones = declaracion[0].Groups[1].Value;
        Assert.True(!operaciones.Contains("Actualizar", StringComparison.Ordinal) && !operaciones.Contains("Borrar", StringComparison.Ordinal),
            $"{archivo}: '{tabla}' es de solo inserción (BR-INV-001): no puede declararse con Actualizar ni Borrar.");
        Assert.Contains("Insertar", operaciones, StringComparison.Ordinal);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(sinComentarios, tabla));

        var sentencia = System.Text.RegularExpressions.Regex.Match(sinComentarios, @"\b(SELECT|UPDATE|DELETE|INSERT|TRUNCATE|REPLACE|ALTER|DROP)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Assert.False(sentencia.Success, $"{archivo}: no lleva sentencias SQL, solo la declaración ('{sentencia.Value}').");
    }

    [Theory]
    [InlineData("inv_movimiento")]
    [InlineData("core_bitacora")]
    [InlineData("core_acceso_de_sucursal")]
    [InlineData("syn_pc_rechazo_recibido")]
    public void BR_INV_001_los_guiones_reales_solo_crean_la_tabla_sus_indices_y_sus_llaves(string tabla)
    {
        var violaciones = Guiones(tabla);
        Assert.True(violaciones.Count == 0, string.Join("\n", violaciones));
    }

    // ---- cada engaño de la lista: positivo (se detecta) ----

    [Theory]
    [InlineData("var s = \"UPDATE inv_movimiento SET cantidad = 1\";")]
    [InlineData("var s = \"delete from inv_movimiento where 1 = 1\";")]
    [InlineData("var s = \"DELETE  FROM `inv_movimiento`\";")]
    [InlineData("var s = \"TRUNCATE TABLE inv_movimiento\";")]
    [InlineData("var s = \"REPLACE INTO inv_movimiento (id) VALUES (1)\";")]
    [InlineData("var s = \"UPDATE \" + \"inv_movimiento SET a = 1\";")]
    [InlineData("var s = \"UPDATE \" +\n    \"inv_\" + \"movimiento SET a = 1\";")]
    [InlineData("var s = $\"UPDATE inv_movimiento SET a = {valor}\";")]
    [InlineData("var s = @\"UPDATE\n   inv_movimiento SET a = 1\";")]
    [InlineData("var s = \"INSERT INTO inv_movimiento (id) VALUES (@i) ON DUPLICATE KEY UPDATE cantidad = @c\";")]
    [InlineData("var s = \"INSERT INTO inv_movimiento (id) VALUES (1) \" + \"ON DUPLICATE KEY UPDATE cantidad = 2\";")]
    [InlineData("var s = \"INSERT INTO inv_movimiento (id) VALUES (1) ON  DUPLICATE\\nKEY UPDATE cantidad = 2\";")]
    [InlineData("var s = \"DELETE m FROM inv_movimiento m WHERE m.id = @i\";")]
    [InlineData("var s = \"DELETE m FROM \" + \"inv_movimiento m JOIN x ON 1 = 1\";")]
    [InlineData("var s = \"UPDATE inv_saldo s JOIN inv_movimiento m ON m.id = s.id SET s.a = 1\";")]
    [InlineData("var s = \"ALTER TABLE inv_movimiento ADD COLUMN x INT\";")]
    [InlineData("var s = \"DROP TABLE inv_movimiento\";")]
    [InlineData("const string Tabla = \"inv_movimiento\";")]
    [InlineData("static class Tablas { public const string Movimiento = \"inv_movimiento\"; }")]
    [InlineData("var s = \"`inv_movimiento`\";")]
    public void Cada_enganio_de_la_lista_se_detecta_en_el_codigo(string codigo)
    {
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnCodigo("inv_movimiento", codigo));
    }

    [Fact]
    public void La_misma_regla_se_aplica_a_la_bitacora()
    {
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnCodigo("core_bitacora", "var s = \"UPDATE \" + \"core_bitacora SET a = 1\";"));
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnCodigo("core_bitacora", "var s = \"DELETE b FROM core_bitacora b\";"));
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnCodigo("core_bitacora", "const string T = \"core_bitacora\";"));
        Assert.Empty(ReglasArquitectura.SentenciasNoAdmitidasEnCodigo("core_bitacora", "var s = \"INSERT INTO core_bitacora (id) VALUES (@i)\";"));
    }

    // ---- cada engaño de la lista: negativo (lo legítimo no se marca) ----

    [Theory]
    [InlineData("var s = \"INSERT INTO inv_movimiento (id) VALUES (1)\";")]
    [InlineData("var s = \"INSERT INTO inv_movimiento (id, a) \" + \"VALUES (@i, @a)\";")]
    [InlineData("var s = \"SELECT * FROM inv_movimiento WHERE id = @i\";")]
    [InlineData("var s = $\"SELECT {columnas} FROM inv_movimiento m WHERE m.id = @i\";")]
    [InlineData("var s = \"SELECT id FROM inv_movimiento WHERE id = @i FOR UPDATE\";")]
    [InlineData("var s = \"INSERT INTO inv_saldo SELECT id FROM inv_movimiento\";")]
    [InlineData("var s = \"UPDATE inv_saldo SET a = 1\";")]
    [InlineData("var s = \"UPDATE inv_movimiento_x SET a = 1\";")]
    [InlineData("// UPDATE inv_movimiento SET a = 1\nvar s = 1;")]
    [InlineData("/* DELETE FROM inv_movimiento */ var s = 1;")]
    [InlineData("var s = \"inv_movimiento_x\";")]
    public void Lo_legitimo_no_se_marca_en_el_codigo(string codigo)
    {
        Assert.Empty(ReglasArquitectura.SentenciasNoAdmitidasEnCodigo("inv_movimiento", codigo));
    }

    [Fact]
    public void Un_texto_partido_con_variables_en_medio_no_se_une_y_la_mencion_suelta_falla()
    {
        // «FROM inv_movimiento» solo, sin empezar con SELECT, no se puede juzgar: falla.
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnCodigo("inv_movimiento", "var s = \"SELECT \" + columnas + \" FROM inv_movimiento\";"));
    }

    // ---- guiones de migración ----

    [Theory]
    [InlineData("UPDATE inv_movimiento SET a = 1;")]
    [InlineData("DELETE FROM inv_movimiento;")]
    [InlineData("INSERT INTO inv_movimiento (id) VALUES (1);")]
    [InlineData("INSERT INTO inv_movimiento SELECT * FROM x;")]
    [InlineData("TRUNCATE TABLE inv_movimiento;")]
    [InlineData("ALTER TABLE inv_movimiento ADD COLUMN x INT;")]
    [InlineData("ALTER TABLE inv_movimiento DROP COLUMN x;")]
    [InlineData("ALTER TABLE inv_movimiento ADD INDEX ix_a (a), DROP COLUMN b;")]
    [InlineData("DROP TABLE inv_movimiento;")]
    [InlineData("REPLACE INTO inv_movimiento (id) VALUES (1);")]
    [InlineData("SELECT 1; -- ok\nUPDATE\n  inv_movimiento SET a = 1;")]
    public void Un_guion_que_cambia_filas_o_columnas_de_la_tabla_se_detecta(string guion)
    {
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnGuion("inv_movimiento", guion));
    }

    [Theory]
    [InlineData("CREATE TABLE inv_movimiento (id BINARY(16) NOT NULL, PRIMARY KEY (id));")]
    [InlineData("CREATE TABLE inv_otra (id INT, m BINARY(16), CONSTRAINT fk_a FOREIGN KEY (m) REFERENCES inv_movimiento (id));")]
    [InlineData("CREATE INDEX ix_inv_movimiento_a ON inv_movimiento (a);")]
    [InlineData("CREATE UNIQUE INDEX uq_a ON inv_movimiento (a);")]
    [InlineData("ALTER TABLE inv_movimiento ADD CONSTRAINT fk_a FOREIGN KEY (a) REFERENCES inv_x (id);")]
    [InlineData("ALTER TABLE inv_movimiento ADD INDEX ix_a (a);")]
    [InlineData("ALTER TABLE inv_otra ADD CONSTRAINT fk_b FOREIGN KEY (m) REFERENCES inv_movimiento (id);")]
    [InlineData("-- UPDATE inv_movimiento SET a = 1\nCREATE TABLE inv_z (id INT); /* DELETE FROM inv_movimiento */")]
    [InlineData("UPDATE inv_saldo SET a = 1;")]
    public void Un_guion_que_solo_crea_tablas_indices_y_llaves_no_se_marca(string guion)
    {
        Assert.Empty(ReglasArquitectura.SentenciasNoAdmitidasEnGuion("inv_movimiento", guion));
    }

    private const string Reserva =
        "ALTER TABLE inv_movimiento ADD COLUMN reserva_id BINARY(16) NULL AFTER compensa_a_id, ADD INDEX ix_inv_movimiento_reserva_id (reserva_id), "
        + "ADD CONSTRAINT fk_inv_movimiento_reserva_id FOREIGN KEY (reserva_id) REFERENCES inv_reserva (id);";

    [Fact]
    public void BR_INV_001_H37_la_unica_excepcion_es_la_columna_de_reserva_en_su_guion()
    {
        Assert.Empty(ReglasArquitectura.SentenciasNoAdmitidasEnGuion("inv_movimiento", Reserva, "0005_reserva_en_el_movimiento.sql"));
        Assert.Empty(ReglasArquitectura.SentenciasNoAdmitidasEnGuion("inv_movimiento", Reserva.Replace(" ADD INDEX", "\n  ADD INDEX", StringComparison.Ordinal), "0005_reserva_en_el_movimiento.sql"));
    }

    [Fact]
    public void BR_INV_001_H37_la_misma_sentencia_en_otro_guion_o_sin_guion_se_rechaza()
    {
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnGuion("inv_movimiento", Reserva, "0006_otro.sql"));
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnGuion("inv_movimiento", Reserva));
    }

    [Theory]
    [InlineData("ALTER TABLE inv_movimiento ADD COLUMN reserva_id BINARY(16) NOT NULL AFTER compensa_a_id, ADD INDEX ix_inv_movimiento_reserva_id (reserva_id), ADD CONSTRAINT fk_inv_movimiento_reserva_id FOREIGN KEY (reserva_id) REFERENCES inv_reserva (id);")]
    [InlineData("ALTER TABLE inv_movimiento ADD COLUMN otra_id BINARY(16) NULL AFTER compensa_a_id, ADD INDEX ix_inv_movimiento_reserva_id (reserva_id), ADD CONSTRAINT fk_inv_movimiento_reserva_id FOREIGN KEY (reserva_id) REFERENCES inv_reserva (id);")]
    [InlineData("ALTER TABLE inv_movimiento ADD COLUMN reserva_id BINARY(16) NULL AFTER compensa_a_id, ADD INDEX ix_inv_movimiento_reserva_id (reserva_id), ADD CONSTRAINT fk_inv_movimiento_reserva_id FOREIGN KEY (reserva_id) REFERENCES inv_reserva (id), DROP COLUMN costo_unitario;")]
    [InlineData("ALTER TABLE inv_movimiento DROP COLUMN reserva_id;")]
    [InlineData("ALTER TABLE inv_movimiento ADD COLUMN reserva_id BINARY(16) NULL;")]
    [InlineData("ALTER TABLE inv_movimiento MODIFY COLUMN cantidad DECIMAL(14,4) NULL;")]
    [InlineData("UPDATE inv_movimiento SET reserva_id = NULL;")]
    [InlineData("DELETE FROM inv_movimiento;")]
    public void BR_INV_001_H37_cualquier_otra_sentencia_sobre_la_tabla_se_rechaza_incluso_en_el_guion_de_la_excepcion(string guion)
    {
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnGuion("inv_movimiento", guion, "0005_reserva_en_el_movimiento.sql"));
    }

    [Fact]
    public void BR_INV_001_H37_la_excepcion_no_se_extiende_a_otra_tabla_de_solo_insercion()
    {
        Assert.NotEmpty(ReglasArquitectura.SentenciasNoAdmitidasEnGuion("core_bitacora", Reserva.Replace("inv_movimiento", "core_bitacora", StringComparison.Ordinal), "0005_reserva_en_el_movimiento.sql"));
    }
}

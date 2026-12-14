using System.Text.RegularExpressions;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Datos;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// IT-055 (modelo-fisico.md §6, BR-INV-001, BR-CORE-003): cada módulo declara sus tablas y lo que la cuenta de operar puede hacer en ellas. La declaración debe
/// coincidir con las tablas de <c>database/migrations</c> (ni falta ni sobra) y con el SQL del código (nada que el código use sin declarar, nada declarado de más).
/// </summary>
public sealed partial class DeclaracionDeTablasPruebas : IDisposable
{
    private readonly string _raizTemporal = Directory.CreateTempSubdirectory("tablas-").FullName;

    public void Dispose() => Directory.Delete(_raizTemporal, recursive: true);

    private static string RaizBackend => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend");

    private static string Migraciones => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "database", "migrations");

    [GeneratedRegex(@"CREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?`?([a-z]{2,4}_[a-z0-9_]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CreaTabla();

    [GeneratedRegex(@"\b(INSERT\s+(?:IGNORE\s+)?INTO|UPDATE|DELETE\s+FROM)\s+`?([a-z]{2,4}_[a-z0-9_]+)", RegexOptions.IgnoreCase)]
    private static partial Regex Sentencia();

    private static IEnumerable<string> CodigoFuente() =>
        new[] { "Modulos", "Compartido", "Anfitrion.Sucursal" }
            .SelectMany(c => Directory.EnumerateFiles(Path.Combine(RaizBackend, c), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    /// <summary>Lo que el SQL escrito a mano en el código hace con cada tabla (un INSERT … ON DUPLICATE KEY UPDATE también actualiza).</summary>
    private static Dictionary<string, OperacionesDeTabla> UsoEnElCodigo()
    {
        var uso = new Dictionary<string, OperacionesDeTabla>(StringComparer.Ordinal);
        foreach (var archivo in CodigoFuente())
        {
            var texto = File.ReadAllText(archivo);
            foreach (Match m in Sentencia().Matches(texto))
            {
                var verbo = m.Groups[1].Value.TrimStart()[0] is 'I' or 'i' ? OperacionesDeTabla.Insertar : m.Groups[1].Value.TrimStart()[0] is 'U' or 'u' ? OperacionesDeTabla.Actualizar : OperacionesDeTabla.Borrar;
                var tabla = m.Groups[2].Value;
                uso[tabla] = uso.GetValueOrDefault(tabla) | verbo;
                if (verbo == OperacionesDeTabla.Insertar)
                {
                    var resto = texto.Substring(m.Index, Math.Min(900, texto.Length - m.Index));
                    var siguiente = resto.IndexOf("INSERT", 6, StringComparison.OrdinalIgnoreCase);
                    var tramo = siguiente < 0 ? resto : resto[..siguiente];
                    if (tramo.Contains("ON DUPLICATE KEY UPDATE", StringComparison.OrdinalIgnoreCase))
                    {
                        uso[tabla] |= OperacionesDeTabla.Actualizar;
                    }
                }
            }
        }

        return uso;
    }

    /// <summary>Todos los problemas de las declaraciones frente a las migraciones y al código; vacío si cumple.</summary>
    internal static List<string> Evaluar(IReadOnlyList<DeclaracionDeTablas> declaraciones, string raizMigraciones, IReadOnlyDictionary<string, OperacionesDeTabla> uso)
    {
        var problemas = new List<string>();
        var declaradas = declaraciones.SelectMany(d => d.Tablas.Select(t => (Modulo: d.Modulo, Tabla: t))).ToList();

        var enMigraciones = Directory.EnumerateFiles(raizMigraciones, "*.sql", SearchOption.AllDirectories)
            .SelectMany(f => CreaTabla().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value.ToLowerInvariant()))
            .ToHashSet(StringComparer.Ordinal);
        var nombres = declaradas.Select(d => d.Tabla.Nombre).ToList();

        problemas.AddRange(enMigraciones.Except(nombres).OrderBy(t => t, StringComparer.Ordinal).Select(t => $"Falta declarar la tabla '{t}' (la crea una migración)."));
        problemas.AddRange(nombres.Except(enMigraciones).OrderBy(t => t, StringComparer.Ordinal).Select(t => $"Sobra la tabla declarada '{t}': ninguna migración la crea."));
        problemas.AddRange(nombres.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => $"La tabla '{g.Key}' está declarada más de una vez."));
        problemas.AddRange(declaradas.Where(d => !d.Tabla.Nombre.StartsWith(d.Modulo + "_", StringComparison.Ordinal)).Select(d => $"La tabla '{d.Tabla.Nombre}' no es del módulo '{d.Modulo}'."));

        foreach (var (_, tabla) in declaradas)
        {
            var usada = uso.GetValueOrDefault(tabla.Nombre);
            var declarada = tabla.Operaciones & ~OperacionesDeTabla.Leer;
            var sinDeclarar = usada & ~declarada;
            if (sinDeclarar != OperacionesDeTabla.Ninguna)
            {
                problemas.Add($"El código hace {sinDeclarar} en '{tabla.Nombre}' y la declaración no lo concede.");
            }

            var deMas = declarada & ~usada;
            if (!tabla.NoContrastable && deMas != OperacionesDeTabla.Ninguna)
            {
                problemas.Add($"La declaración concede {deMas} en '{tabla.Nombre}' y ningún SQL del código lo usa.");
            }
        }

        return problemas;
    }

    [Fact]
    public void AC_IT055_2_las_declaraciones_de_los_modulos_coinciden_con_las_migraciones_y_con_el_SQL_del_codigo()
    {
        var problemas = Evaluar(CuentasDeBaseDeDatos.Declaraciones, Migraciones, UsoEnElCodigo());

        Assert.True(problemas.Count == 0, string.Join(Environment.NewLine, problemas));
    }

    [Fact]
    public void AC_IT055_2_cada_modulo_del_producto_tiene_su_declaracion()
    {
        var codigos = ModulosDeSucursal.DelProducto.Select(m => m.Declaracion.Codigo).OrderBy(c => c, StringComparer.Ordinal);
        var declarados = CuentasDeBaseDeDatos.Declaraciones.Select(d => d.Modulo).OrderBy(c => c, StringComparer.Ordinal);

        Assert.Equal(codigos, declarados);
    }

    // Literales propios (L4): las tablas que nunca se editan ni se borran, según modelo-fisico.md §6 y BR-INV-001.
    [Theory]
    [InlineData("core_bitacora")]
    [InlineData("inv_movimiento")]
    [InlineData("tal_orden_evento")]
    [InlineData("fis_bitacora")]
    public void AC_IT055_1_las_tablas_de_solo_insercion_no_conceden_actualizar_ni_borrar(string tabla)
    {
        var declarada = CuentasDeBaseDeDatos.Declaraciones.SelectMany(d => d.Tablas).FirstOrDefault(t => t.Nombre == tabla);

        // tal_orden_evento nace con tal/0001 (IT-388): la declaración real la vigila con este literal.
        Assert.True(declarada is null || (declarada.Operaciones & (OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar)) == 0, $"'{tabla}' es de solo inserción.");
    }

    /// <summary>
    /// IT-411 (DEC-243, decisión A): la sincronización (V1) marca el envío, así que la cuenta de operar tiene UPDATE de tabla en <c>syn_bandeja_salida</c>
    /// (la declaración no da privilegios por columna). Esta regla lo estrecha en el código: solo <c>estado</c> y <c>enviado_en</c> se actualizan (el
    /// cuerpo, la secuencia, el tipo y la identidad del evento son inmutables), ningún INSERT la actualiza por llave repetida y todo DELETE es la
    /// purga de enviados con secuencia ≤ <c>purgable_hasta</c>. Literales propios (L4).
    /// </summary>
    [Fact]
    public void AC_IT055_1_syn_bandeja_salida_solo_actualiza_el_estado_de_envio_y_solo_purga_lo_enviado_hasta_purgable()
    {
        var declarada = CuentasDeBaseDeDatos.Declaraciones.SelectMany(d => d.Tablas).Single(t => t.Nombre == "syn_bandeja_salida");
        var problemas = CodigoFuente().SelectMany(a => UsosIndebidosDeLaBandejaDeSalida(File.ReadAllText(a), Path.GetFileName(a)).Select(p => $"{Path.GetFileName(a)}: {p}")).ToList();

        Assert.Equal(OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar, declarada.Operaciones);
        Assert.True(problemas.Count == 0, string.Join(Environment.NewLine, problemas));
    }

    // Casos que la regla debe rechazar (veredicto del revisor, ciclo 1): cada sentencia va como literal de C#, igual que en el código.
    [Theory]
    [InlineData("UPDATE IGNORE syn_bandeja_salida SET estado = 'enviado', enviado_en = @ahora, cuerpo = cuerpo WHERE sucursal_id = @s AND secuencia <= @r")]
    [InlineData("UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = @ahora, cuerpo = cuerpo WHERE sucursal_id = @s")]
    [InlineData("UPDATE syn_bandeja_salida SET cuerpo = @c WHERE secuencia = 1")]
    [InlineData("UPDATE syn_bandeja_salida SET estado = 'enviado', secuencia = secuencia + 1 WHERE id = @i")]
    [InlineData("UPDATE `syn_bandeja_salida` b SET b.estado = 'pendiente' WHERE b.id = @i")]
    [InlineData("UPDATE syn_bandeja_salida AS b SET estado = 'pendiente' WHERE id = @i")]
    [InlineData("UPDATE LOW_PRIORITY syn_bandeja_salida SET estado = 'enviado' WHERE id = @i")]
    [InlineData("UPDATE IGNORE syn_bandeja_salida SET estado = 'enviado' WHERE id = @i")]
    [InlineData("UPDATE syn_bandeja_salida /*!IGNORE*/ SET estado = 'enviado' WHERE id = @i")]
    [InlineData("UPDATE syn_bandeja_salida b JOIN syn_enlace e ON e.id = @e SET b.cuerpo = '{}' WHERE b.id = @i")]
    [InlineData("UPDATE syn_enlace e, syn_bandeja_salida b SET b.cuerpo = '{}' WHERE b.id = @i")]
    [InlineData("UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = @ahora")]
    [InlineData("update `SYN_BANDEJA_SALIDA` set CUERPO = @c where id = @i")]
    [InlineData("UPDATE syn_bandeja_salida SET estado = 'enviado' /* solo estado */, cuerpo = cuerpo WHERE id = @i")]
    [InlineData("UPDATE syn_bandeja_salida SET estado = 'enviado' WHERE id = @i; UPDATE syn_bandeja_salida SET cuerpo = @c WHERE id = @i")]
    [InlineData("REPLACE INTO syn_bandeja_salida (id, cuerpo) VALUES (@i, @c)")]
    [InlineData("INSERT INTO syn_bandeja_salida (id) VALUES (@i) ON DUPLICATE KEY UPDATE tipo = 'x'")]
    [InlineData("TRUNCATE TABLE syn_bandeja_salida")]
    [InlineData("ALTER TABLE syn_bandeja_salida ADD COLUMN x INT")]
    [InlineData("DROP TABLE syn_bandeja_salida")]
    [InlineData("DELETE b FROM syn_bandeja_salida b WHERE b.estado = 'enviado' AND b.secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0)")]
    [InlineData("DELETE IGNORE FROM syn_bandeja_salida WHERE estado = 'enviado' AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0)")]
    [InlineData("DELETE QUICK FROM syn_bandeja_salida WHERE estado = 'enviado' AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0)")]
    [InlineData("DELETE LOW_PRIORITY FROM syn_bandeja_salida WHERE estado = 'enviado' AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0)")]
    [InlineData("DELETE FROM syn_bandeja_salida WHERE estado = 'enviado' OR secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0)")]
    [InlineData("DELETE FROM syn_bandeja_salida WHERE estado = 'enviado' AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0) OR 1 = 1")]
    [InlineData("DELETE FROM syn_bandeja_salida WHERE estado = 'enviado' AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0) || 1")]
    [InlineData("DELETE FROM syn_bandeja_salida WHERE estado = 'enviado' AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0) XOR 1")]
    [InlineData("DELETE FROM syn_bandeja_salida WHERE estado = 'enviado' AND secuencia < 99")]
    [InlineData("DELETE FROM syn_bandeja_salida WHERE enviado_en < @corte AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 0)")]
    [InlineData("DELETE FROM syn_bandeja_salida WHERE estado = 'enviado' AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace), 99)")]
    [InlineData("DELETE FROM syn_bandeja_salida")]
    public void BR_IT411_la_regla_de_la_bandeja_de_salida_rechaza_cada_sentencia_fuera_de_la_lista_blanca(string sentencia)
    {
        Assert.NotEmpty(UsosIndebidosDeLaBandejaDeSalida("_ = await sql.EjecutarAsync(\"" + sentencia + "\", ct);"));
    }

    // DEC-272: la renumeración de la época nueva, tal como está en EpocaNueva.cs.
    private const string Renumeracion =
        "UPDATE syn_bandeja_salida b JOIN (SELECT id, ROW_NUMBER() OVER (ORDER BY epoca, secuencia) AS n FROM syn_bandeja_salida "
        + "WHERE sucursal_id = @s AND estado = 'pendiente' AND epoca < @nueva) r ON r.id = b.id SET b.epoca = @nueva, b.secuencia = r.n";

    [Fact]
    public void DEC_272_la_renumeracion_de_la_epoca_nueva_se_admite_exacta_y_solo_en_EpocaNueva_cs()
    {
        Assert.Empty(UsosIndebidosDeLaBandejaDeSalida("_ = await sql.EjecutarAsync(\"" + Renumeracion + "\", ct);", "EpocaNueva.cs"));
    }

    // Lo que la excepción sigue rechazando: otro archivo, sin el filtro de pendientes o de época anterior, otras columnas, sin la unión y dos sentencias.
    [Theory]
    [InlineData("BandejaDeSalida.cs", Renumeracion)]
    [InlineData("EpocaNueva.cs", "UPDATE syn_bandeja_salida b JOIN (SELECT id, ROW_NUMBER() OVER (ORDER BY epoca, secuencia) AS n FROM syn_bandeja_salida "
        + "WHERE sucursal_id = @s AND epoca < @nueva) r ON r.id = b.id SET b.epoca = @nueva, b.secuencia = r.n")]
    [InlineData("EpocaNueva.cs", "UPDATE syn_bandeja_salida b JOIN (SELECT id, ROW_NUMBER() OVER (ORDER BY epoca, secuencia) AS n FROM syn_bandeja_salida "
        + "WHERE sucursal_id = @s AND estado = 'pendiente') r ON r.id = b.id SET b.epoca = @nueva, b.secuencia = r.n")]
    [InlineData("EpocaNueva.cs", "UPDATE syn_bandeja_salida b JOIN (SELECT id, ROW_NUMBER() OVER (ORDER BY epoca, secuencia) AS n FROM syn_bandeja_salida "
        + "WHERE sucursal_id = @s AND estado = 'pendiente' OR 1 = 1 AND epoca < @nueva) r ON r.id = b.id SET b.epoca = @nueva, b.secuencia = r.n")]
    [InlineData("EpocaNueva.cs", "UPDATE syn_bandeja_salida b JOIN (SELECT id, ROW_NUMBER() OVER (ORDER BY epoca, secuencia) AS n FROM syn_bandeja_salida "
        + "WHERE sucursal_id = @s AND estado = 'pendiente' AND epoca < @nueva) r ON r.id = b.id SET b.epoca = @nueva, b.secuencia = r.n, b.cuerpo = '{}'")]
    [InlineData("EpocaNueva.cs", "UPDATE syn_bandeja_salida b JOIN (SELECT id, ROW_NUMBER() OVER (ORDER BY epoca, secuencia) AS n FROM syn_bandeja_salida "
        + "WHERE sucursal_id = @s AND estado = 'pendiente' AND epoca < @nueva) r ON r.id = b.id SET b.epoca = @nueva, b.secuencia = r.n, b.estado = 'enviado'")]
    [InlineData("EpocaNueva.cs", "UPDATE syn_bandeja_salida SET epoca = @nueva, secuencia = secuencia - 1 WHERE estado = 'pendiente'")]
    [InlineData("EpocaNueva.cs", "UPDATE syn_bandeja_salida SET tipo = 'x' WHERE estado = 'pendiente'")]
    [InlineData("EpocaNueva.cs", Renumeracion + "; UPDATE syn_bandeja_salida SET cuerpo = @c WHERE id = @i")]
    public void DEC_272_la_excepcion_de_la_epoca_nueva_no_admite_nada_mas(string archivo, string sentencia)
    {
        Assert.NotEmpty(UsosIndebidosDeLaBandejaDeSalida("_ = await sql.EjecutarAsync(\"" + sentencia + "\", ct);", archivo));
    }

    // Formas de esconder la sentencia en el código C#: concatenación, interpolación, nombre en una constante y ON DUPLICATE agregado aparte.
    [Theory]
    [InlineData("var s = \"UPDATE syn_bandeja_salida SET estado = 'enviado', \"\n    + \"cuerpo = cuerpo WHERE id = @i\";")]
    [InlineData("var s = \"UPDATE syn_\" + \"bandeja_salida SET cuerpo = @c WHERE id = @i\";")]
    [InlineData("var s = $\"UPDATE syn_bandeja_salida SET {columna} = @v WHERE id = @i\";")]
    [InlineData("var s = @\"UPDATE syn_bandeja_salida\n SET estado = 'enviado', cuerpo = @c\n WHERE id = @i\";")]
    [InlineData("var s = \"\"\"\n    UPDATE syn_bandeja_salida SET cuerpo = @c WHERE id = @i\n    \"\"\";")]
    [InlineData("const string Tabla = \"syn_bandeja_salida\"; var s = \"UPDATE \" + Tabla + \" SET cuerpo = @c WHERE id = @i\";")]
    [InlineData("t.Append(\"INSERT INTO syn_bandeja_salida (id, cuerpo) VALUES (@i, @c)\"); t.Append(\" ON DUPLICATE KEY UPDATE cuerpo = VALUES(cuerpo)\");")]
    public void BR_IT411_la_regla_de_la_bandeja_de_salida_no_se_burla_desde_el_codigo(string codigo)
    {
        Assert.NotEmpty(UsosIndebidosDeLaBandejaDeSalida(codigo));
    }

    [Fact]
    public void BR_IT411_la_regla_de_la_bandeja_de_salida_acepta_el_marcado_de_envio_y_la_purga()
    {
        // Las dos formas legítimas, como están en EnvioAlCentral.cs y BandejaDeSalida.cs, más lecturas, la inserción, la declaración y comentarios.
        const string Codigo = """
            // UPDATE syn_bandeja_salida SET cuerpo = @c: un comentario no es SQL.
            new("syn_bandeja_salida", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
            var c = '"';
            _ = await sql.EjecutarAsync(
                "UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = @ahora WHERE sucursal_id = @s AND epoca = @ep AND secuencia <= @r AND estado = 'pendiente'",
                ct);
            _ = await sql.EjecutarAsync("DELETE FROM syn_bandeja_salida WHERE estado = 'enviado' AND enviado_en < @corte "
                + "AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace WHERE vigente = 1), 0) LIMIT " + Lote, ct, ("@corte", corte));
            var n = await sql.ContarAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE sucursal_id = @s AND estado = 'pendiente'", ct);
            var t = new StringBuilder("INSERT INTO syn_bandeja_salida (id, empresa_id, secuencia, cuerpo, estado) VALUES ");
            """;

        Assert.Empty(UsosIndebidosDeLaBandejaDeSalida(Codigo));
    }

    // Formas exactas permitidas (texto normalizado: mayúsculas, sin comentarios ni acentos graves, espacios compactos).
    [GeneratedRegex(@"^UPDATE SYN_BANDEJA_SALIDA SET (?:ESTADO|ENVIADO_EN)=(?:'[A-Z_]*'|@\w+|NULL|UTC_TIMESTAMP\(\d?\))(?:,(?:ESTADO|ENVIADO_EN)=(?:'[A-Z_]*'|@\w+|NULL|UTC_TIMESTAMP\(\d?\)))* WHERE \S.*$")]
    private static partial Regex MarcadoDeEnvio();

    [GeneratedRegex(@"^DELETE FROM SYN_BANDEJA_SALIDA WHERE (?<condicion>\S.*?)(?: LIMIT(?: ?(?:\d+|@\w+))?)?$")]
    private static partial Regex PurgaDeEnviados();

    [GeneratedRegex(@"^SECUENCIA<=COALESCE\(\(SELECT PURGABLE_HASTA FROM SYN_ENLACE(?: WHERE VIGENTE=1)?\),0\)$")]
    private static partial Regex HastaPurgable();

    [GeneratedRegex(@"\b(?:UPDATE|DELETE|REPLACE|TRUNCATE|ALTER|DROP|RENAME|LOAD|DUPLICATE)\b")]
    private static partial Regex VerboQueCambia();

    [GeneratedRegex(@"\b(?:OR|XOR)\b|\|\|")]
    private static partial Regex Disyuncion();

    [GeneratedRegex(@"/\*(?!!).*?\*/", RegexOptions.Singleline)]
    private static partial Regex ComentarioSql();

    [GeneratedRegex(@"(?m)(?:--\s|#).*$")]
    private static partial Regex ComentarioDeLineaSql();

    [GeneratedRegex(@"\s*([=,<>;])\s*")]
    private static partial Regex EspacioJuntoASigno();

    [GeneratedRegex(@"(\()\s+|\s+(\))")]
    private static partial Regex EspacioDentroDeParentesis();

    [GeneratedRegex(@"\{+[^{}]*\}+")]
    private static partial Regex HuecoDeInterpolacion();

    [GeneratedRegex(@"^\s*,\s*OperacionesDeTabla\.")]
    private static partial Regex SigueDeclaracion();

    private const string Tabla = "SYN_BANDEJA_SALIDA";

    /// <summary>
    /// IT-411 (DEC-243, decisión A), lista blanca estricta: toda sentencia del código que nombra <c>syn_bandeja_salida</c> y cambia algo (UPDATE, DELETE,
    /// REPLACE, ON DUPLICATE, TRUNCATE, ALTER…) debe ser exactamente el marcado de envío (UPDATE de una sola tabla, sin modificadores, SET solo de
    /// <c>estado</c> y <c>enviado_en</c>, con WHERE) o la purga (DELETE de una sola tabla, sin modificadores, con <c>estado = 'enviado'</c> y
    /// <c>secuencia ≤ purgable_hasta</c> unidas por AND, sin OR). El nombre de la tabla no puede ir suelto en una constante.
    /// </summary>
    private static List<string> UsosIndebidosDeLaBandejaDeSalida(string codigo, string archivo = "")
    {
        var problemas = new List<string>();
        var literales = LiteralesDeCadena(codigo);
        var normalizados = literales.Select(l => (l.Fin, Sql: NormalizarSql(l.Texto))).ToList();
        var nombraLaTabla = normalizados.Any(l => l.Sql.Contains(Tabla, StringComparison.Ordinal));
        foreach (var (fin, sql) in normalizados)
        {
            if (sql == Tabla)
            {
                if (!SigueDeclaracion().IsMatch(codigo[fin..]))
                {
                    problemas.Add("El nombre syn_bandeja_salida va suelto en el código: el SQL que la toca se escribe completo en un literal.");
                }

                continue;
            }

            if (nombraLaTabla && sql.Contains("DUPLICATE", StringComparison.Ordinal))
            {
                problemas.Add($"ON DUPLICATE KEY en un archivo que escribe syn_bandeja_salida: un evento escrito no se reescribe. «{sql}»");
            }

            if (!sql.Contains(Tabla, StringComparison.Ordinal) || !VerboQueCambia().IsMatch(sql))
            {
                continue;
            }

            if (sql.Contains(';', StringComparison.Ordinal) || !(MarcadoDeEnvio().IsMatch(sql) || EsLaPurga(sql) || EsLaRenumeracionDeEpocaNueva(sql, archivo)))
            {
                problemas.Add($"Sentencia sobre syn_bandeja_salida fuera de la lista blanca (solo el marcado de estado y enviado_en, y la purga de enviados hasta purgable_hasta): «{sql}»");
            }
        }

        return problemas;
    }

    /// <summary>
    /// DEC-272 (IT-618, SPEC-SYN-002 §8.9): la única excepción a la secuencia inmutable. Al abrir una época nueva, los eventos <c>pendiente</c> de una época
    /// anterior pasan a la nueva renumerados desde 1: solo esta sentencia, exacta (texto normalizado), solo en <c>EpocaNueva.cs</c> y solo <c>epoca</c> y
    /// <c>secuencia</c>. Literal propio (L4).
    /// </summary>
    private const string RenumeracionDeEpocaNueva =
        "UPDATE SYN_BANDEJA_SALIDA B JOIN (SELECT ID,ROW_NUMBER() OVER (ORDER BY EPOCA,SECUENCIA) AS N FROM SYN_BANDEJA_SALIDA "
        + "WHERE SUCURSAL_ID=@S AND ESTADO='PENDIENTE' AND EPOCA<@NUEVA) R ON R.ID=B.ID SET B.EPOCA=@NUEVA,B.SECUENCIA=R.N";

    private static bool EsLaRenumeracionDeEpocaNueva(string sql, string archivo) =>
        archivo == "EpocaNueva.cs" && sql == RenumeracionDeEpocaNueva;

    private static bool EsLaPurga(string sql)
    {
        var m = PurgaDeEnviados().Match(sql);
        if (!m.Success)
        {
            return false;
        }

        // Condiciones de primer nivel (fuera de paréntesis): ninguna disyunción y, entre las unidas por AND, las dos obligatorias.
        var condicion = m.Groups["condicion"].Value;
        var primerNivel = new System.Text.StringBuilder();
        var partes = new List<string>();
        var actual = new System.Text.StringBuilder();
        var profundidad = 0;
        for (var i = 0; i < condicion.Length; i++)
        {
            var c = condicion[i];
            profundidad += c == '(' ? 1 : 0;
            _ = primerNivel.Append(profundidad == 0 ? c : ' ');
            profundidad -= c == ')' ? 1 : 0;
            if (profundidad == 0 && string.CompareOrdinal(condicion, i, " AND ", 0, 5) == 0)
            {
                partes.Add(actual.ToString());
                _ = actual.Clear();
                i += 4;
                _ = primerNivel.Append("    ");
                continue;
            }

            _ = actual.Append(c);
        }

        partes.Add(actual.ToString());
        return profundidad == 0
            && !Disyuncion().IsMatch(primerNivel.ToString())
            && partes.Contains("ESTADO='ENVIADO'", StringComparer.Ordinal)
            && partes.Any(p => HastaPurgable().IsMatch(p));
    }

    private static string NormalizarSql(string sql)
    {
        // Los comentarios ejecutables de MySQL (/*! … */) sí corren: se conserva su contenido.
        var s = ComentarioSql().Replace(sql, " ");
        s = s.Replace("/*!", " ", StringComparison.Ordinal).Replace("*/", " ", StringComparison.Ordinal);
        s = ComentarioDeLineaSql().Replace(s, " ");
        s = string.Join(' ', s.Replace("`", string.Empty, StringComparison.Ordinal).ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return EspacioDentroDeParentesis().Replace(EspacioJuntoASigno().Replace(s, "$1"), "$1$2").Trim().TrimEnd(';');
    }

    /// <summary>
    /// Literales de cadena del código C# fuera de comentarios (regulares, literales @, interpolados y crudos); los huecos de interpolación quedan como
    /// <c>@HUECO</c> y los literales contiguos unidos con <c>+</c> se juntan en uno.
    /// </summary>
    private static List<(string Texto, int Fin)> LiteralesDeCadena(string codigo)
    {
        var literales = new List<(string Texto, int Fin)>();
        var i = 0;
        while (i < codigo.Length)
        {
            var c = codigo[i];
            var siguiente = i + 1 < codigo.Length ? codigo[i + 1] : '\0';
            if (c == '/' && siguiente == '/')
            {
                var fin = codigo.IndexOf('\n', i);
                i = fin < 0 ? codigo.Length : fin;
            }
            else if (c == '/' && siguiente == '*')
            {
                var fin = codigo.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = fin < 0 ? codigo.Length : fin + 2;
            }
            else if (c == '\'')
            {
                var fin = codigo.IndexOf('\'', i + (siguiente == '\\' ? 3 : 2));
                i = fin < 0 ? codigo.Length : fin + 1;
            }
            else if (c is '"' or '$' or '@' && EmpiezaCadena(codigo, i))
            {
                var inicio = i;
                var (texto, fin) = LeerCadena(codigo, i);
                if (literales.Count > 0 && codigo[literales[^1].Fin..inicio].Trim() == "+")
                {
                    literales[^1] = (literales[^1].Texto + texto, fin);
                }
                else
                {
                    literales.Add((texto, fin));
                }

                i = fin;
            }
            else
            {
                i++;
            }
        }

        return literales;
    }

    private static bool EmpiezaCadena(string codigo, int i)
    {
        var j = i;
        while (j < codigo.Length && codigo[j] is '$' or '@')
        {
            j++;
        }

        return j < codigo.Length && codigo[j] == '"' && (j == i || i == 0 || !char.IsLetterOrDigit(codigo[i - 1]));
    }

    private static (string Texto, int Fin) LeerCadena(string codigo, int i)
    {
        var interpolada = false;
        var literal = false;
        while (codigo[i] is '$' or '@')
        {
            interpolada |= codigo[i] == '$';
            literal |= codigo[i] == '@';
            i++;
        }

        var comillas = 0;
        while (i + comillas < codigo.Length && codigo[i + comillas] == '"')
        {
            comillas++;
        }

        var texto = new System.Text.StringBuilder();
        if (comillas >= 3)
        {
            // Literal crudo: termina con la misma cantidad de comillas; los huecos {…} se reemplazan si es interpolado.
            var cierre = new string('"', comillas);
            var fin = codigo.IndexOf(cierre, i + comillas, StringComparison.Ordinal);
            var contenido = codigo[(i + comillas)..(fin < 0 ? codigo.Length : fin)];
            return (interpolada ? HuecoDeInterpolacion().Replace(contenido, "@HUECO") : contenido, fin < 0 ? codigo.Length : fin + comillas);
        }

        i++;
        while (i < codigo.Length)
        {
            var c = codigo[i];
            if (c == '"' && literal && i + 1 < codigo.Length && codigo[i + 1] == '"')
            {
                _ = texto.Append('"');
                i += 2;
            }
            else if (c == '"')
            {
                return (texto.ToString(), i + 1);
            }
            else if (c == '\\' && !literal && i + 1 < codigo.Length)
            {
                _ = texto.Append(codigo[i + 1] is 'n' or 'r' or 't' ? ' ' : codigo[i + 1]);
                i += 2;
            }
            else if (interpolada && c == '{' && i + 1 < codigo.Length && codigo[i + 1] == '{')
            {
                _ = texto.Append('{');
                i += 2;
            }
            else if (interpolada && c == '{')
            {
                var profundidad = 1;
                i++;
                while (i < codigo.Length && profundidad > 0)
                {
                    profundidad += codigo[i] == '{' ? 1 : codigo[i] == '}' ? -1 : 0;
                    i++;
                }

                _ = texto.Append("@HUECO");
            }
            else
            {
                _ = texto.Append(c);
                i++;
            }
        }

        return (texto.ToString(), i);
    }

    [Fact]
    public void BR_IT055_una_tabla_nueva_sin_declarar_hace_fallar_la_regla()
    {
        var carpeta = Path.Combine(_raizTemporal, "inv");
        Directory.CreateDirectory(carpeta);
        File.WriteAllText(Path.Combine(carpeta, "0001_x.sql"), "CREATE TABLE inv_cosa_nueva (id INT) ENGINE=InnoDB;");
        File.WriteAllText(Path.Combine(carpeta, "0002_y.sql"), "CREATE TABLE inv_movimiento (id INT) ENGINE=InnoDB;");
        var declaraciones = new[] { new DeclaracionDeTablas("inv", [new("inv_movimiento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), new("inv_fantasma", OperacionesDeTabla.Leer)]) };

        var problemas = Evaluar(declaraciones, _raizTemporal, new Dictionary<string, OperacionesDeTabla> { ["inv_movimiento"] = OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar });

        Assert.Contains(problemas, p => p.Contains("Falta declarar la tabla 'inv_cosa_nueva'", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("Sobra la tabla declarada 'inv_fantasma'", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("Borrar en 'inv_movimiento'", StringComparison.Ordinal));
    }
}

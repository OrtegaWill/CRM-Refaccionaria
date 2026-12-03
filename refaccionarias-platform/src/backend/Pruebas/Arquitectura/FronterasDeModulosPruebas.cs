using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// Fronteras entre módulos (IT-037, revisión ciclo 1): los ProjectReference contra la tabla de módulos y el SQL contra los prefijos de tabla. Corren sobre el código
/// real (deben cumplir, salvo las excepciones explícitas) y sobre carpetas armadas con la mutación del revisor (deben fallar).
/// </summary>
public sealed class FronterasDeModulosPruebas : IDisposable
{
    /// <summary>Módulos ya integrados que incumplen (g) o (h). No se corrigen aquí: se listan con su motivo y se avisan al coordinador.</summary>
    private static readonly ExcepcionDeFrontera[] ExcepcionesDeReferencias = [];

    private static readonly ExcepcionDeFrontera[] ExcepcionesDeForaneas =
    [
        new("cat/0001_conceptos_clasificaciones_precios.sql", "cat_lista_precio -> core_moneda", "Módulo ya integrado: llave a la moneda de CORE (catálogo de CORE, dependencia obligatoria) que modelo-logico.md §8 no lista; pendiente de que el coordinador la agregue a §8 (aviso)."),
        new("ter/0001_terceros_contactos_unidades.sql", "ter_condicion_proveedor -> core_moneda", "Módulo ya integrado: llave a la moneda de CORE que modelo-logico.md §8 no lista; pendiente de §8 (aviso)."),
        new("inv/0002_conteos_ajustes_traspasos.sql", "inv_ajuste -> core_motivo", "Módulo ya integrado: llave al catálogo de motivos de CORE que modelo-logico.md §8 no lista; pendiente de §8 (aviso)."),
        new("fis/0001_configuracion_fiscal.sql", "fis_receptor -> ter_tercero", "SPEC-FIS-001 §6.1 punto 5 pide la llave a ter_tercero (FIS alcanza a TER por VEN); modelo-logico.md §8 no la lista todavía; pendiente de §8 (aviso, IT-064)."),
        new("fis/0002_comprobantes_cola_bitacora.sql", "fis_comprobante_documento -> ven_devolucion", "SPEC-FIS-001 §6.1 punto 5 pide la llave a ven_devolucion (nota de crédito, BR-FIS-003); modelo-logico.md §8 solo lista ven_documento; pendiente de §8 (aviso, IT-072)."),
    ];

    private static readonly ExcepcionDeFrontera[] ExcepcionesDeSql =
    [
        new("Core/Core.Aplicacion/Transversales/Respaldo.cs", "fin_en", "Falso positivo: es la columna fin_en de core_tarea_ejecucion (fin de la ejecución), no una tabla de FIN."),
        new("Sincronizacion/Sincronizacion.Infraestructura/Mapeo/Mapeos.cs", "core_empresa", "SYN mapea entidades de referencia a las tablas de CORE para sus llaves foráneas (solo mapeo del modelo, sin lectura); aceptado por el diseño de IT-018."),
        new("Sincronizacion/Sincronizacion.Infraestructura/Mapeo/Mapeos.cs", "core_sucursal", "Mapeo de referencia para llave foránea de SYN hacia CORE (CORE es dependencia obligatoria de SYN)."),
        new("Sincronizacion/Sincronizacion.Infraestructura/Mapeo/Mapeos.cs", "core_usuario", "Mapeo de referencia para llave foránea de SYN hacia CORE (CORE es dependencia obligatoria de SYN)."),
    ];

    private readonly string _raiz = Directory.CreateTempSubdirectory("fronteras-").FullName;

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    private static string Real => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend", "Modulos");

    private void Escribir(string relativo, string contenido)
    {
        var ruta = Path.Combine(_raiz, relativo);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(ruta, contenido);
    }

    private static string Proyecto(params string[] referencias) =>
        "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>" + string.Concat(referencias.Select(r => $"<ProjectReference Include=\"{r}\" />")) + "</ItemGroup></Project>";

    /// <summary>SPEC-FIS-001 §6.1 punto 8, candado 1 (IT-072): el simulador de Fiscal no sigue <c>Plataforma.&lt;Modulo&gt;.&lt;Capa&gt;</c>; es la única capa extra admitida y sus referencias se revisan aparte.</summary>
    private const string SimuladorFiscal = "Fiscal/Fiscal.Simulador/Plataforma.Fiscal.Simulador.csproj";

    [Fact]
    public void AC_IT037_g_los_proyectos_reales_solo_referencian_contratos_permitidos_por_la_tabla()
    {
        var resultado = ReglasArquitectura.ReferenciasDeProyecto(Real, ExcepcionesDeReferencias);
        var violaciones = resultado.Violaciones.Where(v => !v.StartsWith(SimuladorFiscal + ": el nombre del proyecto", StringComparison.Ordinal)).ToList();

        Assert.True(violaciones.Count == 0, string.Join("; ", violaciones));
        Assert.All(ExcepcionesDeReferencias, e => Assert.False(string.IsNullOrWhiteSpace(e.Motivo)));
    }

    [Fact]
    public void CP_FIS_candado1_el_simulador_solo_referencia_proyectos_de_fiscal_y_lo_compartido()
    {
        var referencias = System.Xml.Linq.XDocument.Load(Path.Combine(Real, SimuladorFiscal)).Descendants("ProjectReference")
            .Select(e => Path.GetFileName(((string?)e.Attribute("Include"))!.Replace('\\', '/')))
            .ToList();

        Assert.NotEmpty(referencias);
        Assert.All(referencias, r => Assert.True(r.StartsWith("Plataforma.Fiscal.", StringComparison.Ordinal) || r == "Plataforma.Compartido.csproj", r));
    }

    [Fact]
    public void AC_IT037_g_mutacion_ventas_con_un_ProjectReference_a_caja_hace_fallar_la_regla()
    {
        Escribir("Ventas/Ventas.Aplicacion/Plataforma.Ventas.Aplicacion.csproj", Proyecto("../../Caja/Caja.Contratos/Plataforma.Caja.Contratos.csproj"));

        var resultado = ReglasArquitectura.ReferenciasDeProyecto(_raiz);

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("Ventas no puede depender de Caja", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_g_una_referencia_a_una_capa_interna_de_otro_modulo_hace_fallar_la_regla_aunque_el_grafo_la_permita()
    {
        Escribir("Ventas/Ventas.Aplicacion/Plataforma.Ventas.Aplicacion.csproj", Proyecto("../../Terceros/Terceros.Aplicacion/Plataforma.Terceros.Aplicacion.csproj"));

        var resultado = ReglasArquitectura.ReferenciasDeProyecto(_raiz);

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("solo se referencia Contratos", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT037_g_control_ventas_con_los_contratos_de_sus_dependencias_y_opcionales_cumple_y_una_excepcion_explicita_se_respeta()
    {
        Escribir(
            "Ventas/Ventas.Aplicacion/Plataforma.Ventas.Aplicacion.csproj",
            Proyecto("../Ventas.Contratos/Plataforma.Ventas.Contratos.csproj", "../../Terceros/Terceros.Contratos/Plataforma.Terceros.Contratos.csproj", "../../Inventarios/Inventarios.Contratos/Plataforma.Inventarios.Contratos.csproj", "../../Finanzas/Finanzas.Contratos/Plataforma.Finanzas.Contratos.csproj"));
        Assert.True(ReglasArquitectura.ReferenciasDeProyecto(_raiz).Cumple);

        Escribir("Ventas/Ventas.Api/Plataforma.Ventas.Api.csproj", Proyecto("../../Caja/Caja.Contratos/Plataforma.Caja.Contratos.csproj"));
        Assert.False(ReglasArquitectura.ReferenciasDeProyecto(_raiz).Cumple);
        Assert.True(ReglasArquitectura.ReferenciasDeProyecto(_raiz, [new("Ventas/Ventas.Api/Plataforma.Ventas.Api.csproj", "referencia a Plataforma.Caja.Contratos.csproj", "motivo de prueba")]).Cumple);
    }

    [Fact]
    public void AC_IT037_h_el_sql_real_de_cada_modulo_no_nombra_tablas_de_otro_modulo()
    {
        var resultado = ReglasArquitectura.SqlSinTablasAjenas(Real, ExcepcionesDeSql);

        Assert.True(resultado.Cumple, resultado.ToString());
        Assert.All(ExcepcionesDeSql, e => Assert.False(string.IsNullOrWhiteSpace(e.Motivo)));
    }

    [Fact]
    public void AC_IT037_h_mutacion_ventas_con_sql_contra_pos_turno_hace_fallar_la_regla()
    {
        Escribir("Ventas/Ventas.Aplicacion/Lectura.cs", "class A { const string S = \"SELECT id FROM pos_turno WHERE empresa_id = @e\"; }");

        var resultado = ReglasArquitectura.SqlSinTablasAjenas(_raiz);

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("pos_turno", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("\"SELECT id FROM \" + \"pos_turno\"")]
    [InlineData("\"SELECT id FROM pos_\" + nombre")]
    [InlineData("$\"SELECT id FROM {x} JOIN \" + $\"pos_turno t ON t.id = {y}\"")]
    [InlineData("$\"SELECT id FROM pos_turno WHERE id = {id}\"")]
    [InlineData("@\"SELECT id\n FROM \" +\n @\"pos_turno\"")]
    [InlineData("\"SELECT id FROM plataforma.pos_turno\"")]
    [InlineData("\"SELECT id FROM `plataforma`.`pos_turno`\"")]
    [InlineData("\"SELECT ID FROM POS_TURNO\"")]
    [InlineData("string.Concat(\"SELECT id FROM \", \"pos_turno\")")]
    [InlineData("string.Concat(\"SELECT id FROM po\", \"s_turno\")")]
    public void AC_IT037_h_tambien_se_detecta_con_cadenas_partidas_o_interpoladas(string expresion)
    {
        Escribir("Ventas/Ventas.Aplicacion/Lectura.cs", $"class A {{ string S => {expresion}; }}");

        Assert.False(ReglasArquitectura.SqlSinTablasAjenas(_raiz).Cumple);
    }

    [Fact]
    public void AC_IT037_h_control_el_modulo_puede_nombrar_sus_propias_tablas_y_una_excepcion_explicita_se_respeta()
    {
        Escribir("Ventas/Ventas.Aplicacion/Lectura.cs", "class A { const string S = \"SELECT id FROM ven_documento\"; const string C = \"core.permiso.denegado ven.venta.crear\"; }");
        Assert.True(ReglasArquitectura.SqlSinTablasAjenas(_raiz).Cumple);

        Escribir("Ventas/Ventas.Aplicacion/Otra.cs", "class B { const string S = \"SELECT id FROM core_sucursal\"; }");
        Assert.False(ReglasArquitectura.SqlSinTablasAjenas(_raiz).Cumple);
        Assert.True(ReglasArquitectura.SqlSinTablasAjenas(_raiz, [new("Ventas/Ventas.Aplicacion/Otra.cs", "core_sucursal", "motivo de prueba")]).Cumple);
    }

    [Fact]
    public void AC_IT037_h_un_codigo_de_permiso_o_de_evento_de_otro_modulo_no_cuenta_como_tabla_pero_un_punto_en_el_sql_no_lo_esconde()
    {
        Escribir("Ventas/Ventas.Aplicacion/Codigos.cs", "class A { const string P = \"pos.corte.autorizar_diferencia\"; const string E = \"pos.turno.abierto\"; const string F = \"fin.credito.autorizar_excedente\"; }");
        Assert.True(ReglasArquitectura.SqlSinTablasAjenas(_raiz).Cumple);

        Escribir("Ventas/Ventas.Aplicacion/Sql.cs", "class B { const string S = \"SELECT id FROM plataforma.pos_turno\"; }");
        Assert.False(ReglasArquitectura.SqlSinTablasAjenas(_raiz).Cumple);
    }

    // ---- (i) reflexión por cadena ----

    [Fact]
    public void AC_IT037_i_el_codigo_real_no_carga_por_cadena_tipos_de_otro_modulo()
    {
        Assert.True(ReglasArquitectura.ReflexionPorCadena(Real).Cumple);
    }

    [Theory]
    [InlineData("Type.GetType(\"Plataforma.Caja.Aplicacion.CobrarVenta, Plataforma.Caja.Aplicacion\")")]
    [InlineData("Assembly.Load(\"Plataforma.Caja.Api\")")]
    [InlineData("Type.GetType(\"Plataforma.Caja.Contratos.IAlgo, Plataforma.Caja.Contratos\")")]
    [InlineData("Type.GetType(\"Plataforma.Terceros.Aplicacion.Cosa, Plataforma.Terceros.Aplicacion\")")]
    [InlineData("Type.GetType(\"Plataforma.Automotriz.\" + \"Contratos.ICompatibilidad\")")]
    public void AC_IT037_i_mutacion_ventas_que_carga_por_cadena_pos_o_una_capa_interna_hace_fallar_la_regla(string expresion)
    {
        Escribir("Ventas/Ventas.Aplicacion/Reflexion.cs", $"class A {{ object? S => {expresion}; }}");

        Assert.False(ReglasArquitectura.ReflexionPorCadena(_raiz).Cumple);
    }

    [Theory]
    [InlineData("Type.GetType(\"Plataforma.Terceros.Contratos.ITerceros, Plataforma.Terceros.Contratos\")")]
    [InlineData("Type.GetType(\"Plataforma.Ventas.Aplicacion.Cosa, Plataforma.Ventas.Aplicacion\")")]
    [InlineData("Type.GetType(\"System.String\")")]
    public void AC_IT037_i_control_lo_propio_los_contratos_permitidos_y_lo_que_no_es_de_la_plataforma_no_se_marcan(string expresion)
    {
        Escribir("Ventas/Ventas.Aplicacion/Reflexion.cs", $"class A {{ object? S => {expresion}; }}");

        Assert.True(ReglasArquitectura.ReflexionPorCadena(_raiz).Cumple);
    }

    [Fact]
    public void AC_IT037_i_un_texto_con_el_espacio_de_otro_modulo_sin_usar_reflexion_no_se_marca()
    {
        Escribir("Ventas/Ventas.Aplicacion/Texto.cs", "class A { const string S = \"Plataforma.Caja.Aplicacion\"; }");

        Assert.True(ReglasArquitectura.ReflexionPorCadena(_raiz).Cumple);
    }

    // ---- (j) llaves foráneas entre módulos (modelo-logico.md §8) ----

    private static string Migraciones => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "database", "migrations");

    [Fact]
    public void AC_IT037_j_las_llaves_foraneas_reales_entre_modulos_son_las_de_modelo_logico_salvo_las_excepciones_explicitas()
    {
        var resultado = ReglasArquitectura.ForaneasEntreModulos(Migraciones, ExcepcionesDeForaneas);

        Assert.True(resultado.Cumple, resultado.ToString());
        Assert.All(ExcepcionesDeForaneas, e => Assert.False(string.IsNullOrWhiteSpace(e.Motivo)));
    }

    [Theory]
    [InlineData("CREATE TABLE ven_documento (id BINARY(16), t BINARY(16), CONSTRAINT fk_a FOREIGN KEY (t) REFERENCES pos_turno (id));")]
    [InlineData("CREATE TABLE inv_x (id BINARY(16), t BINARY(16), CONSTRAINT fk_a FOREIGN KEY (t) REFERENCES ven_documento (id));")]
    [InlineData("ALTER TABLE ven_documento ADD CONSTRAINT fk_b FOREIGN KEY (t) REFERENCES pos_turno (id);")]
    [InlineData("CREATE TABLE fin_documento_cobrar (id BINARY(16), v BINARY(16), CONSTRAINT fk_c FOREIGN KEY (v) REFERENCES ven_documento (id));")]
    [InlineData("CREATE TABLE inv_movimiento (id BINARY(16), d BINARY(16), CONSTRAINT fk_d FOREIGN KEY (d) REFERENCES tal_orden (id));")]
    [InlineData("CREATE TABLE ter_unidad (id BINARY(16), m BINARY(16), CONSTRAINT fk_e FOREIGN KEY (m) REFERENCES core_moneda (id));")]
    public void AC_IT037_j_una_llave_foranea_que_modelo_logico_no_admite_hace_fallar_la_regla(string guion)
    {
        Escribir("migrations/ven/0001_x.sql", guion);

        Assert.False(ReglasArquitectura.ForaneasEntreModulos(Path.Combine(_raiz, "migrations")).Cumple);
    }

    [Theory]
    [InlineData("CREATE TABLE ven_documento (id BINARY(16), e BINARY(16), CONSTRAINT fk_a FOREIGN KEY (e) REFERENCES core_empresa (id));")]
    [InlineData("CREATE TABLE ven_documento (id BINARY(16), t BINARY(16), CONSTRAINT fk_a FOREIGN KEY (t) REFERENCES ter_tercero (id));")]
    [InlineData("CREATE TABLE inv_x (id BINARY(16), c BINARY(16), CONSTRAINT fk_a FOREIGN KEY (c) REFERENCES cat_concepto (id));")]
    [InlineData("CREATE TABLE tal_orden (id BINARY(16), u BINARY(16), CONSTRAINT fk_a FOREIGN KEY (u) REFERENCES ter_unidad (id));")]
    [InlineData("CREATE TABLE fis_comprobante_documento (id BINARY(16), v BINARY(16), CONSTRAINT fk_a FOREIGN KEY (v) REFERENCES ven_documento (id));")]
    [InlineData("CREATE TABLE ven_documento_linea (id BINARY(16), d BINARY(16), CONSTRAINT fk_a FOREIGN KEY (d) REFERENCES ven_documento (id));")]
    [InlineData("-- FOREIGN KEY REFERENCES pos_turno\nCREATE TABLE ven_x (id INT);")]
    public void AC_IT037_j_control_las_llaves_de_modelo_logico_y_las_del_mismo_modulo_no_se_marcan(string guion)
    {
        Escribir("migrations/ven/0001_x.sql", guion);

        Assert.True(ReglasArquitectura.ForaneasEntreModulos(Path.Combine(_raiz, "migrations")).Cumple);
    }
}

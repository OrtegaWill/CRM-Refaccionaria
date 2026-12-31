using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// IT-1020 (acta IT-1006, filas AUT 4 y 5; SPEC-AUT-001 §5.1; BR-CORE-001, BR-AUT-001): la ficha de un concepto real de otra empresa responde 404 <c>core.no_existe</c> sin ningún dato ajeno;
/// la ficha y la lista de partes de una configuración propia no mezclan vínculos, números alternos ni conceptos que pertenecen a otra empresa; y la configuración de otra empresa da 404.
/// Los datos ajenos son filas REALES de otra empresa, sembradas por SQL sin desactivar llaves foráneas, y algunas apuntan a conceptos y partes propios: sin el filtro de empresa de cada consulta
/// la respuesta traería esos literales ajenos con 200. AUT no tiene sucursal: no hay variante de sucursal. Todo dato es inventado.
/// </summary>
public sealed class LecturasDeOtraEmpresaEnPartesYFichaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly Guid Propia = EscenarioDeSesion.EmpresaId;

    private static readonly Guid Otra = EscenarioDeSesion.OtraEmpresaId;

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    /// <summary>Filas y CHECKSUM TABLE de todas las tablas base salvo <c>core_idempotencia</c> (registro de la petición, no efecto).</summary>
    private static async Task<string> ChecksumAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia' ORDER BY table_name", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        Assert.Contains("aut_vinculo_concepto", tablas);
        var partes = new List<string>();
        foreach (var tabla in tablas)
        {
            var filas = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            partes.Add($"{tabla}:{filas}:{(suma.IsDBNull(1) ? 0 : suma.GetInt64(1))}");
        }

        return string.Join('|', partes);
    }

    private static Task VinculoAsync(EscenarioDeSesion e, Guid empresa, Guid concepto, Guid parte, string opcion) =>
        e.EjecutarAsync(
            "INSERT INTO aut_vinculo_concepto (id, empresa_id, concepto_id, parte_referencia_id, tipo_opcion, activo, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {B(empresa)}, {B(concepto)}, {B(parte)}, '{opcion}', 1, UTC_TIMESTAMP(3))");

    private static Task AlternoAsync(EscenarioDeSesion e, Guid empresa, Guid concepto, string numero, string normalizado) =>
        e.EjecutarAsync(
            "INSERT INTO aut_numero_alterno (id, empresa_id, concepto_id, numero, numero_normalizado, activo, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {B(empresa)}, {B(concepto)}, '{numero}', '{normalizado}', 1, UTC_TIMESTAMP(3))");

    /// <summary>Un concepto REAL de la otra empresa, con su propia unidad de medida de esa empresa.</summary>
    private static async Task<Guid> ConceptoAjenoAsync(EscenarioDeSesion e, string codigo)
    {
        Guid unidad = Guid.NewGuid(), id = Guid.NewGuid();
        await e.EjecutarAsync(
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({B(unidad)}, {B(Otra)}, 'U{codigo[^4..]}', 'Unidad ajena', 1, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES ({B(id)}, {B(Otra)}, 'producto', '{codigo}', 'Concepto ajeno {codigo}', {B(unidad)}, 1, 'activo', UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task<Guid> ConceptoPropioAsync(EscenarioDeSesion e, string admin, string unidad, string codigo) =>
        Guid.Parse(await e.ConceptoOkAsync(admin, unidad, codigo));

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_la_ficha_de_un_concepto_real_de_otra_empresa_da_404_y_la_propia_no_mezcla_filas_ajenas()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        var tipo = await e.TipoParteAsync("TIPO-PRUEBA", "tipo", false, empresa: Propia);
        var parte = await e.ParteAsync("PRB-0001", "PRB0001", tipo, Propia);
        var parteAjena = await e.ParteAsync("AJN-FICHA-1020", "AJNFICHA1020", tipo, Otra);
        var cfgAjena = await e.ConfiguracionAsync(
            await e.ModeloAsync(await e.MarcaAsync("MARCA-AJENA", "Marca ajena 1020", Otra), "M-9", "Modelo ajeno 1020", Otra), 2020, "Motor ajeno 1020", Otra);
        var cfg = await e.ConfiguracionAsync(await e.ModeloAsync(await e.MarcaAsync("MARCA-PRUEBA", "Marca de prueba", Propia), "M-1", "Modelo de prueba", Propia), 2020, "Motor de prueba A", Propia);

        var c0 = await ConceptoPropioAsync(e, admin, unidad, "CON-FICHA");
        var c2 = await ConceptoPropioAsync(e, admin, unidad, "CON-HERMANO");
        var c3 = await ConceptoPropioAsync(e, admin, unidad, "CON-CRUZADO");
        var c4 = await ConceptoPropioAsync(e, admin, unidad, "CON-V2-CRUZADO");
        var parte2 = await e.ParteAsync("PRB-0002", "PRB0002", tipo, Propia);
        await VinculoAsync(e, Propia, c0, parte, "original");
        await VinculoAsync(e, Propia, c2, parte, "equivalente");
        await AlternoAsync(e, Propia, c0, "ALT-PROPIO-1", "ALTPROPIO1");
        // Filas de la otra empresa que cuelgan de conceptos propios: sin el filtro de empresa saldrían en la ficha propia.
        await VinculoAsync(e, Otra, c0, parteAjena, "original");
        await VinculoAsync(e, Otra, c3, parteAjena, "original");
        await AlternoAsync(e, Otra, c0, "ALT-AJENO-1020", "ALTAJENO1020");
        // Vínculos de la otra empresa hacia una parte PROPIA: un concepto propio sin vínculo propio (alternativa falsa, FichaDeParte :113) y el hermano con otro tipo de opción (:132).
        await VinculoAsync(e, Otra, c4, parte, "original");
        await VinculoAsync(e, Otra, c2, parteAjena, "original");
        // Compatibilidad (:207): la parte 1 aplica sin revisar al vehículo; la parte 2, revisada, solo se vincula a c0 por la otra empresa.
        _ = await e.AplicacionDirectaAsync(parte, cfg, tipo, Propia);
        var revisada = await e.AplicacionDirectaAsync(parte2, cfg, tipo, Propia);
        await e.EjecutarAsync($"UPDATE aut_aplicacion SET revisada = 1, revisada_por = (SELECT id FROM core_usuario LIMIT 1), revisada_en = UTC_TIMESTAMP(3) WHERE id = {B(revisada)}");
        await VinculoAsync(e, Otra, c0, parte2, "original");

        // El concepto REAL de la otra empresa, con sus vínculos, alterno y aplicación reales.
        var ajeno = await ConceptoAjenoAsync(e, "CON-AJENO-1020");
        await VinculoAsync(e, Otra, ajeno, parteAjena, "original");
        await VinculoAsync(e, Otra, ajeno, parte, "original");
        await AlternoAsync(e, Otra, ajeno, "ALT-AJENO-9020", "ALTAJENO9020");
        _ = await e.AplicacionDirectaAsync(parteAjena, cfgAjena, tipo, Otra);
        string[] ajenos = ["CON-AJENO-1020", "AJN-FICHA-1020", "ALT-AJENO-1020", "ALT-AJENO-9020", "Motor ajeno 1020", "Marca ajena 1020", "Modelo ajeno 1020", "CON-CRUZADO", "CON-V2-CRUZADO", "PRB-0002", "Concepto ajeno"];

        // Control propio: 200 exacto con sus números, partes y su única alternativa.
        var control = await e.ObtenerAsync($"/api/v1/aut/partes/{c0}/ficha?configuracionId={cfg}", admin);
        control.Es(HttpStatusCode.OK);
        Assert.Equal("verificar", control.Cuerpo.GetProperty("compatibilidad").GetProperty("estado").GetString());
        Assert.Equal(1, control.Cuerpo.GetProperty("aplicaciones").GetProperty("total").GetInt32());
        var hermano = Assert.Single(control.Cuerpo.GetProperty("alternativas").EnumerateArray());
        Assert.Equal("mismaParte", hermano.GetProperty("relacion").GetString());
        Assert.Equal(["PRB-0001"], control.Cuerpo.GetProperty("partes").EnumerateArray().Select(p => p.GetProperty("numero").GetString()!));
        Assert.Equal(["ALT-PROPIO-1"], control.Cuerpo.GetProperty("numerosAlternos").EnumerateArray().Select(p => p.GetProperty("numero").GetString()!));
        Assert.Equal(["CON-HERMANO"], control.Cuerpo.GetProperty("alternativas").EnumerateArray().Select(p => p.GetProperty("codigo").GetString()!));
        Assert.Equal("equivalente", hermano.GetProperty("tipoOpcion").GetString());
        foreach (var dato in ajenos)
        {
            Assert.DoesNotContain(dato, control.Texto, StringComparison.Ordinal);
        }

        var antes = await ChecksumAsync(e);

        var ficha = await e.ObtenerAsync($"/api/v1/aut/partes/{ajeno}/ficha", admin);
        var fichaConCfgAjena = await e.ObtenerAsync($"/api/v1/aut/partes/{c0}/ficha?configuracionId={cfgAjena}", admin);
        var fichaAjenaConCfgPropia = await e.ObtenerAsync($"/api/v1/aut/partes/{ajeno}/ficha?configuracionId={cfg}", admin);

        ficha.Es(HttpStatusCode.NotFound, "core.no_existe");
        fichaConCfgAjena.Es(HttpStatusCode.NotFound, "core.no_existe");
        fichaAjenaConCfgPropia.Es(HttpStatusCode.NotFound, "core.no_existe");
        foreach (var r in new[] { ficha, fichaConCfgAjena, fichaAjenaConCfgPropia })
        {
            foreach (var dato in ajenos)
            {
                Assert.DoesNotContain(dato, r.Texto, StringComparison.Ordinal);
            }
        }

        Assert.Equal(antes, await ChecksumAsync(e));
        // Control posterior: la ficha propia sigue igual.
        var despues = await e.ObtenerAsync($"/api/v1/aut/partes/{c0}/ficha?configuracionId={cfg}", admin);
        despues.Es(HttpStatusCode.OK);
        Assert.Equal(control.Cuerpo.GetProperty("partes").GetRawText(), despues.Cuerpo.GetProperty("partes").GetRawText());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_las_partes_de_una_configuracion_propia_no_mezclan_vinculos_ajenos_y_la_configuracion_ajena_da_404()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        var tipo = await e.TipoParteAsync("TIPO-PRUEBA", "tipo", false, empresa: Propia);
        var parte = await e.ParteAsync("PRB-0001", "PRB0001", tipo, Propia);
        var cfg = await e.ConfiguracionAsync(await e.ModeloAsync(await e.MarcaAsync("MARCA-PRUEBA", "Marca de prueba", Propia), "M-1", "Modelo de prueba", Propia), 2020, "Motor de prueba A", Propia);
        var cfgAjena = await e.ConfiguracionAsync(
            await e.ModeloAsync(await e.MarcaAsync("MARCA-AJENA", "Marca ajena 1020", Otra), "M-9", "Modelo ajeno 1020", Otra), 2020, "Motor ajeno 1020", Otra);
        _ = await e.AplicacionDirectaAsync(parte, cfg, tipo, Propia);

        var propio = await ConceptoPropioAsync(e, admin, unidad, "CON-LISTA");
        var cruzado = await ConceptoPropioAsync(e, admin, unidad, "CON-VINCULO-AJENO");
        await VinculoAsync(e, Propia, propio, parte, "original");
        // Un vínculo de la otra empresa hacia la misma parte, con un concepto propio, y otro con un concepto REAL de la otra empresa.
        await VinculoAsync(e, Otra, cruzado, parte, "original");
        var ajeno = await ConceptoAjenoAsync(e, "CON-AJENO-1020");
        await VinculoAsync(e, Otra, ajeno, parte, "original");
        var parteAjena = await e.ParteAsync("AJN-LISTA-1020", "AJNLISTA1020", tipo, Otra);
        await VinculoAsync(e, Otra, ajeno, parteAjena, "original");
        _ = await e.AplicacionDirectaAsync(parteAjena, cfgAjena, tipo, Otra);
        string[] ajenos = ["CON-AJENO-1020", "CON-VINCULO-AJENO", "AJN-LISTA-1020", "Motor ajeno 1020", "Concepto ajeno"];

        var control = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{cfg}/partes", admin);
        control.Es(HttpStatusCode.OK);
        Assert.Equal(["CON-LISTA"], control.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("codigo").GetString()!));
        Assert.Equal(1, control.Cuerpo.GetProperty("total").GetInt32());
        var antes = await ChecksumAsync(e);

        var lista = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{cfg}/partes", admin);
        var deOtra = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{cfgAjena}/partes", admin);

        lista.Es(HttpStatusCode.OK);
        Assert.Equal(["CON-LISTA"], lista.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("codigo").GetString()!));
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        deOtra.Es(HttpStatusCode.NotFound, "core.no_existe");
        foreach (var r in new[] { lista, deOtra })
        {
            foreach (var dato in ajenos)
            {
                Assert.DoesNotContain(dato, r.Texto, StringComparison.Ordinal);
            }
        }

        Assert.Equal(antes, await ChecksumAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_la_busqueda_con_vehiculo_no_toma_tipo_ni_compatibilidad_de_vinculos_ajenos()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        var tipo = await e.TipoParteAsync("TIPO-PRUEBA", "tipo", false, empresa: Propia);
        var p1 = await e.ParteAsync("PRB-0001", "PRB0001", tipo, Propia);
        var p2 = await e.ParteAsync("PRB-0002", "PRB0002", tipo, Propia);
        var cfg = await e.ConfiguracionAsync(await e.ModeloAsync(await e.MarcaAsync("MARCA-PRUEBA", "Marca de prueba", Propia), "M-1", "Modelo de prueba", Propia), 2020, "Motor de prueba A", Propia);
        var concepto = await ConceptoPropioAsync(e, admin, unidad, "CON-BUSCADO");
        await VinculoAsync(e, Propia, concepto, p1, "generica");
        // Solo la parte 2 aplica al vehículo, y el concepto está vinculado a ella únicamente por la otra empresa.
        await VinculoAsync(e, Otra, concepto, p2, "original");
        var aplicacion = await e.AplicacionDirectaAsync(p2, cfg, tipo, Propia);
        await e.EjecutarAsync($"UPDATE aut_aplicacion SET revisada = 1, revisada_por = (SELECT id FROM core_usuario LIMIT 1), revisada_en = UTC_TIMESTAMP(3) WHERE id = {B(aplicacion)}");
        var antes = await ChecksumAsync(e);

        var r = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=CON-BUSCADO&configuracionId={cfg}", admin);

        r.Es(HttpStatusCode.OK);
        var dato = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal("CON-BUSCADO", dato.GetProperty("codigo").GetString());
        Assert.Equal("generica", dato.GetProperty("tipoOpcion").GetString());
        Assert.Equal("sinAplicacion", dato.GetProperty("compatibilidad").GetString());
        Assert.Equal(antes, await ChecksumAsync(e));
    }
}

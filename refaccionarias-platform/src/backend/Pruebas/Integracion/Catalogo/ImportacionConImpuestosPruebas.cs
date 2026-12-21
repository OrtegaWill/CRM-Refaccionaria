using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-752, DEC-296 punto 4 (SPEC-CAT-001 §5.1, FR-CAT-008, FR-CAT-013): la importación asigna impuestos con la columna opcional «impuesto» (claves del catálogo de la empresa
/// separadas por «|») o con el impuesto por omisión configurable <c>cat.importacion.impuestos_por_omision</c>. Literales propios (L4): el encabezado, el código del
/// parámetro y los nombres JSON de los contadores están escritos aquí. Las claves y tasas (PRB-A 12.5, PRB-B 3.25) son de prueba y no representan política fiscal.
/// </summary>
public sealed class ImportacionConImpuestosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Parametro = "/api/v1/core/parametros/cat.importacion.impuestos_por_omision";

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private sealed class Escena(EscenarioDeSesion e, string admin, string unidad) : IDisposable
    {
        public EscenarioDeSesion E { get; } = e;

        public string Admin { get; } = admin;

        public string Unidad { get; } = unidad;

        public Dictionary<string, string> Impuestos { get; } = [];

        public int? VersionDelParametro { get; private set; }

        public void Dispose() => E.Dispose();

        public async Task<string> ImpuestoAsync(string clave, decimal tasa)
        {
            var r = await E.PublicarAsync("/api/v1/cat/impuestos", Admin, new { clave, nombre = "Impuesto " + clave, tasa });
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            Impuestos[clave] = r.Propiedad("id")!;
            return Impuestos[clave];
        }

        public async Task DesactivarImpuestoAsync(string id)
        {
            var r = await E.ReemplazarAsync($"/api/v1/cat/impuestos/{id}", Admin, new { activo = false, version = 1 });
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        }

        /// <summary>Un impuesto activo con esa clave pero de otra empresa: nunca debe poder citarse.</summary>
        public Task ImpuestoDeOtraEmpresaAsync(string clave) =>
            E.EjecutarAsync(
                "INSERT INTO cat_impuesto (id, empresa_id, clave, nombre, tasa, activo, creado_en) "
                + $"VALUES (UUID_TO_BIN('{Guid.CreateVersion7()}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), '{clave}', 'Ajeno', 1, 1, UTC_TIMESTAMP(3))");

        /// <summary>El parámetro de la empresa; nulo lo quita.</summary>
        public async Task FijarAsync(string? valor)
        {
            var r = await E.ReemplazarAsync(Parametro, Admin, new { nivel = "empresa", valor, version = VersionDelParametro });
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            VersionDelParametro = r.Cuerpo.GetProperty("valores").EnumerateArray()
                .Where(x => x.GetProperty("nivel").GetString() == "empresa").Select(x => (int?)x.GetProperty("version").GetInt32()).FirstOrDefault();
        }

        public async Task<RespuestaHttp> ImportarAsync(string csv, bool simular, string? huella = null)
        {
            using var contenido = new MultipartFormDataContent
            {
                { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "archivo", "plantilla.csv" },
                { new StringContent(simular ? "true" : "false"), "simular" },
            };
            if (huella is not null)
            {
                contenido.Add(new StringContent(huella), "huella");
            }

            using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cat/importaciones") { Content = contenido };
            peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Admin);
            var respuesta = await E.Cliente.SendAsync(peticion);
            var texto = await respuesta.Content.ReadAsStringAsync();
            return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
        }

        /// <summary>Simula y aplica con la huella, como hace la pantalla. Devuelve la aplicación.</summary>
        public async Task<RespuestaHttp> AplicarAsync(string csv)
        {
            var simulada = await ImportarAsync(csv, simular: true);
            Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);
            return await ImportarAsync(csv, simular: false, huella: simulada.Propiedad("huella"));
        }

        /// <summary>Las claves de impuesto del concepto, ordenadas y separadas por «|»; vacío si no tiene.</summary>
        public Task<string> ClavesAsync(string codigo) =>
            E.ConsultarEscalarAsync<string>(
                "SELECT COALESCE(GROUP_CONCAT(i.clave ORDER BY i.clave SEPARATOR '|'), '') FROM cat_concepto c "
                + "LEFT JOIN cat_concepto_impuesto ci ON ci.concepto_id = c.id LEFT JOIN cat_impuesto i ON i.id = ci.impuesto_id "
                + $"WHERE c.codigo = '{codigo}'");

        public Task<int> VersionAsync(string codigo) => E.ConsultarEscalarAsync<int>($"SELECT version FROM cat_concepto WHERE codigo = '{codigo}'");

        public Task<string> IdDelConceptoAsync(string codigo) => E.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(id)) FROM cat_concepto WHERE codigo = '{codigo}'");
    }

    private async Task<Escena> EscenaAsync(IReadOnlyDictionary<string, string?>? ajustes = null)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes ?? Ajustes);
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, "core.parametro.editar"]);
        return new Escena(e, admin, await e.UnidadAsync(admin, "PZA"));
    }

    private async Task<Escena> EscenaConImpuestosAsync(IReadOnlyDictionary<string, string?>? ajustes = null)
    {
        var s = await EscenaAsync(ajustes);
        _ = await s.ImpuestoAsync("PRB-A", 12.5m);
        _ = await s.ImpuestoAsync("PRB-B", 3.25m);
        return s;
    }

    private static int Entero(RespuestaHttp r, string propiedad) => r.Cuerpo.GetProperty(propiedad).GetInt32();

    private static List<(int Fila, string? Columna, string Codigo, string Mensaje)> Errores(RespuestaHttp r) =>
        [.. r.Cuerpo.GetProperty("errores").EnumerateArray().Select(x => (x.GetProperty("fila").GetInt32(), x.GetProperty("columna").GetString(), x.GetProperty("codigo").GetString()!, x.GetProperty("mensaje").GetString()!))];

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_1_conceptos_nuevos_con_dos_claves_reciben_los_dos_impuestos_y_se_cuentan()
    {
        using var s = await EscenaConImpuestosAsync();
        var csv = "codigo,nombre,tipo,unidad,impuesto\nN-1,Uno,producto,PZA,PRB-A|PRB-B\nN-2,Dos,producto,PZA, PRB-B | PRB-A \n";

        var aplicada = await s.AplicarAsync(csv);

        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal("PRB-A|PRB-B", await s.ClavesAsync("N-1"));
        Assert.Equal("PRB-A|PRB-B", await s.ClavesAsync("N-2"));
        Assert.Equal((2, 0, 0), (Entero(aplicada, "impuestosAsignados"), Entero(aplicada, "impuestosPorOmision"), Entero(aplicada, "conceptosNuevosSinImpuesto")));
        var concepto = await s.E.ObtenerAsync("/api/v1/cat/conceptos/" + await s.IdDelConceptoAsync("N-1"), s.Admin);
        Assert.Equal(2, concepto.Cuerpo.GetProperty("impuestoIds").GetArrayLength());
        var consultada = await s.E.ObtenerAsync("/api/v1/cat/importaciones/" + aplicada.Propiedad("id"), s.Admin);
        Assert.Equal((2, 0, 0), (Entero(consultada, "impuestosAsignados"), Entero(consultada, "impuestosPorOmision"), Entero(consultada, "conceptosNuevosSinImpuesto")));
        var lista = await s.E.ObtenerAsync("/api/v1/cat/importaciones", s.Admin);
        Assert.Equal(2, lista.Cuerpo.GetProperty("datos")[0].GetProperty("impuestosAsignados").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_2_el_archivo_sin_la_columna_deja_los_impuestos_intactos_y_la_plantilla_trae_doce_columnas()
    {
        using var s = await EscenaConImpuestosAsync();
        var existente = await s.E.ConceptoAsync(s.Admin, s.Unidad, "E-1", extra: new { impuestoIds = new[] { s.Impuestos["PRB-A"] } });
        Assert.True(existente.Estado == HttpStatusCode.Created, existente.Texto);

        var aplicada = await s.AplicarAsync("codigo,nombre\nE-1,Nombre nuevo\n");

        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal("PRB-A", await s.ClavesAsync("E-1"));
        Assert.Equal("Nombre nuevo", await s.E.ConsultarEscalarAsync<string>("SELECT nombre FROM cat_concepto WHERE codigo = 'E-1'"));
        Assert.Equal((0, 0, 0), (Entero(aplicada, "impuestosAsignados"), Entero(aplicada, "impuestosPorOmision"), Entero(aplicada, "conceptosNuevosSinImpuesto")));

        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/v1/cat/importaciones/plantilla");
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + s.Admin);
        var plantilla = await (await s.E.Cliente.SendAsync(peticion)).Content.ReadAsByteArrayAsync();
        Assert.Equal("codigo,nombre,tipo,unidad,categoria,marca,descripcion,costo_referencia,codigo_barras,lista,precio,impuesto\r\n", Encoding.UTF8.GetString(plantilla[3..]));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_3_clave_inexistente_inactiva_o_de_otra_empresa_es_error_de_la_fila_y_no_se_aplica_nada()
    {
        using var s = await EscenaConImpuestosAsync();
        await s.DesactivarImpuestoAsync(await s.ImpuestoAsync("PRB-I", 1m));
        await s.ImpuestoDeOtraEmpresaAsync("PRB-X");
        var csv = "codigo,nombre,tipo,unidad,impuesto\nN-1,Uno,producto,PZA,NOEXISTE\nN-2,Dos,producto,PZA,PRB-I\nN-3,Tres,producto,PZA,PRB-X\nN-4,Cuatro,producto,PZA,PRB-A\n";

        var simulada = await s.ImportarAsync(csv, simular: true);

        Assert.Equal(3, Entero(simulada, "filasConError"));
        Assert.Equal(
            [(2, "impuesto", "cat.concepto.referencia_no_valida"), (3, "impuesto", "cat.concepto.referencia_no_valida"), (4, "impuesto", "cat.concepto.referencia_no_valida")],
            Errores(simulada).Select(x => (x.Fila, x.Columna, x.Codigo)));
        Assert.Contains("NOEXISTE", Errores(simulada)[0].Mensaje, StringComparison.Ordinal);
        Assert.Equal((0, 0, 0), (Entero(simulada, "impuestosAsignados"), Entero(simulada, "impuestosPorOmision"), Entero(simulada, "conceptosNuevosSinImpuesto")));
        var real = await s.ImportarAsync(csv, simular: false, huella: simulada.Propiedad("huella"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "cat.importacion.con_errores"), (real.Estado, real.Codigo));
        Assert.Equal(0, await s.E.ContarAsync("cat_concepto"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_4_la_clave_se_compara_exacta_en_mayusculas_y_minusculas()
    {
        using var s = await EscenaConImpuestosAsync();

        var simulada = await s.ImportarAsync("codigo,nombre,tipo,unidad,impuesto\nN-1,Uno,producto,PZA,prb-a\n", simular: true);

        Assert.Equal([(2, "impuesto", "cat.concepto.referencia_no_valida")], Errores(simulada).Select(x => (x.Fila, x.Columna, x.Codigo)));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_5_segmento_vacio_clave_repetida_guion_con_claves_o_mas_de_500_caracteres_es_datos_invalidos()
    {
        using var s = await EscenaConImpuestosAsync();
        var larga = new string('A', 501);
        var csv = "codigo,nombre,tipo,unidad,impuesto\nN-1,Uno,producto,PZA,PRB-A||PRB-B\nN-2,Dos,producto,PZA,PRB-A|PRB-A\nN-3,Tres,producto,PZA,-|PRB-A\nN-4,Cuatro,producto,PZA," + larga + "\nN-5,Cinco,producto,PZA,|PRB-A\n";

        var simulada = await s.ImportarAsync(csv, simular: true);

        Assert.Equal(5, Entero(simulada, "filasConError"));
        Assert.All(Errores(simulada), x => Assert.Equal(("impuesto", "core.datos_invalidos"), (x.Columna, x.Codigo)));
        Assert.Equal([2, 3, 4, 5, 6], Errores(simulada).Select(x => x.Fila));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_6_el_guion_quita_los_impuestos_del_existente_y_crea_el_nuevo_sin_impuestos()
    {
        using var s = await EscenaConImpuestosAsync();
        Assert.Equal(HttpStatusCode.Created, (await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nE-1,Uno,producto,PZA,PRB-A|PRB-B\n")).Estado);
        Assert.Equal("PRB-A|PRB-B", await s.ClavesAsync("E-1"));

        var aplicada = await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nE-1,,,,-\nN-1,Nuevo,producto,PZA,-\n");

        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal(string.Empty, await s.ClavesAsync("E-1"));
        Assert.Equal(string.Empty, await s.ClavesAsync("N-1"));
        Assert.Equal((1, 0, 1), (Entero(aplicada, "impuestosAsignados"), Entero(aplicada, "impuestosPorOmision"), Entero(aplicada, "conceptosNuevosSinImpuesto")));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_7_celda_vacia_no_cambia_al_existente_y_en_un_nuevo_es_error_solo_con_el_parametro_vacio()
    {
        using var s = await EscenaConImpuestosAsync();
        Assert.Equal(HttpStatusCode.Created, (await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nE-1,Uno,producto,PZA,PRB-A\n")).Estado);

        var vacia = await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nE-1,Uno cambiado,producto,PZA,\n");
        Assert.True(vacia.Estado == HttpStatusCode.Created, vacia.Texto);
        Assert.Equal("PRB-A", await s.ClavesAsync("E-1"));

        var conNuevo = await s.ImportarAsync("codigo,nombre,tipo,unidad,impuesto\nE-1,Uno,producto,PZA,\nN-1,Nuevo,producto,PZA,\n", simular: true);
        Assert.Equal([(3, "impuesto", "core.datos_invalidos")], Errores(conNuevo).Select(x => (x.Fila, x.Columna, x.Codigo)));
        Assert.Contains("«-»", Errores(conNuevo)[0].Mensaje, StringComparison.Ordinal);

        // Sin la columna, el nuevo nace sin impuestos como hoy.
        var sinColumna = await s.AplicarAsync("codigo,nombre,tipo,unidad\nN-2,Nuevo sin columna,producto,PZA\n");
        Assert.True(sinColumna.Estado == HttpStatusCode.Created, sinColumna.Texto);
        Assert.Equal(string.Empty, await s.ClavesAsync("N-2"));
        Assert.Equal(1, Entero(sinColumna, "conceptosNuevosSinImpuesto"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_8_reimportar_el_mismo_archivo_no_escribe_version_bitacora_ni_evento()
    {
        using var s = await EscenaConImpuestosAsync();
        var csv = "codigo,nombre,tipo,unidad,impuesto\nR-1,Uno,producto,PZA,PRB-A|PRB-B\nR-2,Dos,producto,PZA,PRB-B\n";
        Assert.Equal(HttpStatusCode.Created, (await s.AplicarAsync(csv)).Estado);
        var versiones = (await s.VersionAsync("R-1"), await s.VersionAsync("R-2"));
        var bitacora = await s.E.ContarAsync("core_bitacora", "entidad = 'cat_concepto'");
        var eventos = await s.E.ContarAsync("syn_bandeja_salida");
        var filasDeImpuesto = await s.E.VolcarAsync("cat_concepto_impuesto");

        var otraVez = await s.AplicarAsync(csv);

        Assert.True(otraVez.Estado == HttpStatusCode.Created, otraVez.Texto);
        Assert.Equal((0, 2), (Entero(otraVez, "conceptosCreados"), Entero(otraVez, "conceptosActualizados")));
        Assert.Equal(0, Entero(otraVez, "impuestosAsignados"));
        Assert.Equal(versiones, (await s.VersionAsync("R-1"), await s.VersionAsync("R-2")));
        Assert.Equal(bitacora, await s.E.ContarAsync("core_bitacora", "entidad = 'cat_concepto'"));
        Assert.Equal(eventos, await s.E.ContarAsync("syn_bandeja_salida"));
        Assert.Equal(filasDeImpuesto, await s.E.VolcarAsync("cat_concepto_impuesto"));

        // El mismo conjunto en otro orden tampoco cuenta; un conjunto distinto sí, y solo en esa fila.
        var cambiada = await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nR-1,Uno,producto,PZA,PRB-B|PRB-A\nR-2,Dos,producto,PZA,PRB-A\n");
        Assert.Equal(1, Entero(cambiada, "impuestosAsignados"));
        Assert.Equal(versiones.Item1, await s.VersionAsync("R-1"));
        Assert.Equal(versiones.Item2 + 1, await s.VersionAsync("R-2"));
        Assert.Equal("PRB-A", await s.ClavesAsync("R-2"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_9_el_precio_bajo_costo_se_juzga_con_los_impuestos_de_la_fila()
    {
        using var s = await EscenaConImpuestosAsync();
        var lista = await s.E.PublicarAsync("/api/v1/cat/listas-precio", s.Admin, new { clave = "INC", nombre = "Lista con impuesto", impuestoIncluido = true });
        Assert.True(lista.Estado == HttpStatusCode.Created, lista.Texto);

        // 110.00 con PRB-A (12.5) son 97.78 sin impuesto: bajo el costo de 100.
        var conImpuesto = await s.ImportarAsync("codigo,nombre,tipo,unidad,costo_referencia,lista,precio,impuesto\nP-1,Uno,producto,PZA,100.0000,INC,110.00,PRB-A\n", simular: true);
        Assert.Equal([(2, "precio", "cat.precio.requiere_autorizacion")], Errores(conImpuesto).Select(x => (x.Fila, x.Columna, x.Codigo)));

        var sinColumna = await s.ImportarAsync("codigo,nombre,tipo,unidad,costo_referencia,lista,precio\nP-1,Uno,producto,PZA,100.0000,INC,110.00\n", simular: true);
        Assert.Equal(0, Entero(sinColumna, "filasConError"));
        var conGuion = await s.ImportarAsync("codigo,nombre,tipo,unidad,costo_referencia,lista,precio,impuesto\nP-1,Uno,producto,PZA,100.0000,INC,110.00,-\n", simular: true);
        Assert.Equal(0, Entero(conGuion, "filasConError"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_10_una_celda_con_impuestos_exige_simulacion_y_sin_valores_no()
    {
        using var s = await EscenaConImpuestosAsync();

        var sinHuella = await s.ImportarAsync("codigo,nombre,tipo,unidad,impuesto\nS-1,Uno,producto,PZA,PRB-A\n", simular: false);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "cat.importacion.simulacion_requerida"), (sinHuella.Estado, sinHuella.Codigo));
        Assert.Equal(0, await s.E.ContarAsync("cat_concepto"));

        var sinValores = await s.ImportarAsync("codigo,nombre,tipo,unidad\nS-2,Dos,producto,PZA\n", simular: false);
        Assert.True(sinValores.Estado == HttpStatusCode.Created, sinValores.Texto);
        var guion = await s.ImportarAsync("codigo,nombre,tipo,unidad,impuesto\nS-3,Tres,producto,PZA,-\n", simular: false);
        Assert.Equal("cat.importacion.simulacion_requerida", guion.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT752_11_en_segundo_plano_asigna_igual_con_el_parametro_y_guarda_los_contadores()
    {
        using var s = await EscenaConImpuestosAsync(new Dictionary<string, string?>
        {
            ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
            ["Plataforma:Catalogo:FilasInmediatas"] = "2",
            ["Plataforma:Catalogo:SegundosEntreImportaciones"] = "1",
        });
        await s.FijarAsync("PRB-B");
        var csv = "codigo,nombre,tipo,unidad,impuesto\nB-1,Uno,producto,PZA,PRB-A\nB-2,Dos,producto,PZA,PRB-A|PRB-B\nB-3,Tres,producto,PZA,\nB-4,Cuatro,producto,PZA,-\n";
        var simulada = await s.ImportarAsync(csv, simular: true);
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);

        var cola = await s.ImportarAsync(csv, simular: false, huella: simulada.Propiedad("huella"));

        Assert.Equal(HttpStatusCode.Accepted, cola.Estado);
        string? estado = "procesando";
        RespuestaHttp consulta = cola;
        for (var i = 0; i < 120 && estado is "procesando"; i++)
        {
            await Task.Delay(1000);
            consulta = await s.E.ObtenerAsync("/api/v1/cat/importaciones/" + cola.Propiedad("id"), s.Admin);
            estado = consulta.Propiedad("estado");
        }

        Assert.Equal("aplicada", estado);
        Assert.Equal(["PRB-A", "PRB-A|PRB-B", "PRB-B", string.Empty], [await s.ClavesAsync("B-1"), await s.ClavesAsync("B-2"), await s.ClavesAsync("B-3"), await s.ClavesAsync("B-4")]);
        Assert.Equal((3, 1, 1), (Entero(consulta, "impuestosAsignados"), Entero(consulta, "impuestosPorOmision"), Entero(consulta, "conceptosNuevosSinImpuesto")));
        Assert.Equal((3, 1, 1), (Entero(simulada, "impuestosAsignados"), Entero(simulada, "impuestosPorOmision"), Entero(simulada, "conceptosNuevosSinImpuesto")));
    }

    [Fact(Timeout = 540_000)]
    public async Task AC_IT752_12_volumen_cinco_mil_filas_con_dos_impuestos_se_simulan_y_aplican_dentro_del_tiempo()
    {
        using var s = await EscenaConImpuestosAsync();
        const int Filas = 5000;
        var con = "codigo,nombre,tipo,unidad,impuesto\n" + string.Concat(Enumerable.Range(1, Filas).Select(i => $"V-{i},Concepto {i},producto,PZA,PRB-A|PRB-B\n"));
        var sin = "codigo,nombre,tipo,unidad\n" + string.Concat(Enumerable.Range(1, Filas).Select(i => $"W-{i},Concepto {i},producto,PZA\n"));

        var reloj = Stopwatch.StartNew();
        var conColumna = await s.AplicarAsync(con);
        var msCon = reloj.ElapsedMilliseconds;
        reloj.Restart();
        var sinColumna = await s.AplicarAsync(sin);
        var msSin = reloj.ElapsedMilliseconds;

        Assert.True(conColumna.Estado == HttpStatusCode.Created, conColumna.Texto);
        Assert.True(sinColumna.Estado == HttpStatusCode.Created, sinColumna.Texto);
        Assert.Equal(Filas, Entero(conColumna, "impuestosAsignados"));
        Assert.Equal(Filas * 2, await s.E.ContarAsync("cat_concepto_impuesto"));
        // El tiempo de cada archivo queda en la salida de la prueba para el reporte.
        Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"IT-752 volumen: con columna {msCon} ms, sin columna {msSin} ms"));
        Assert.True(msCon < 240_000, $"con columna: {msCon} ms (sin columna {msSin} ms)");
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_13_el_parametro_se_aplica_a_los_nuevos_con_celda_vacia_o_sin_columna_y_no_a_los_existentes()
    {
        using var s = await EscenaConImpuestosAsync();
        Assert.Equal(HttpStatusCode.Created, (await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nE-1,Existente,producto,PZA,PRB-B\n")).Estado);
        await s.FijarAsync("PRB-A");

        var conColumna = await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nN-1,Uno,producto,PZA,\nN-2,Dos,producto,PZA,\nE-1,Existente,producto,PZA,\n");
        Assert.True(conColumna.Estado == HttpStatusCode.Created, conColumna.Texto);
        var sinColumna = await s.AplicarAsync("codigo,nombre,tipo,unidad\nN-3,Tres,producto,PZA\nE-1,Existente,producto,PZA\n");
        Assert.True(sinColumna.Estado == HttpStatusCode.Created, sinColumna.Texto);

        Assert.Equal(["PRB-A", "PRB-A", "PRB-A", "PRB-B"], [await s.ClavesAsync("N-1"), await s.ClavesAsync("N-2"), await s.ClavesAsync("N-3"), await s.ClavesAsync("E-1")]);
        Assert.Equal((2, 2, 0), (Entero(conColumna, "impuestosAsignados"), Entero(conColumna, "impuestosPorOmision"), Entero(conColumna, "conceptosNuevosSinImpuesto")));
        Assert.Equal((1, 1, 0), (Entero(sinColumna, "impuestosAsignados"), Entero(sinColumna, "impuestosPorOmision"), Entero(sinColumna, "conceptosNuevosSinImpuesto")));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_14_con_el_parametro_el_guion_deja_sin_impuestos_y_la_celda_con_claves_reemplaza_al_parametro()
    {
        using var s = await EscenaConImpuestosAsync();
        await s.FijarAsync("PRB-A");

        var aplicada = await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nN-1,Uno,producto,PZA,-\nN-2,Dos,producto,PZA,PRB-B\nN-3,Tres,producto,PZA,\n");

        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal([string.Empty, "PRB-B", "PRB-A"], [await s.ClavesAsync("N-1"), await s.ClavesAsync("N-2"), await s.ClavesAsync("N-3")]);
        Assert.Equal((2, 1, 1), (Entero(aplicada, "impuestosAsignados"), Entero(aplicada, "impuestosPorOmision"), Entero(aplicada, "conceptosNuevosSinImpuesto")));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("NOEXISTE", "cat.concepto.referencia_no_valida")]
    [InlineData("PRB-I", "cat.concepto.referencia_no_valida")]
    [InlineData("PRB-X", "cat.concepto.referencia_no_valida")]
    [InlineData("PRB-A||PRB-B", "core.datos_invalidos")]
    [InlineData("-", "core.datos_invalidos")]
    public async Task AC_IT752_15_un_parametro_con_clave_inexistente_inactiva_ajena_o_mal_formado_es_error_solo_en_las_filas_nuevas_que_lo_necesitan(string valor, string codigo)
    {
        using var s = await EscenaConImpuestosAsync();
        Assert.Equal(HttpStatusCode.Created, (await s.AplicarAsync("codigo,nombre,tipo,unidad,impuesto\nE-1,Existente,producto,PZA,PRB-B\n")).Estado);
        await s.DesactivarImpuestoAsync(await s.ImpuestoAsync("PRB-I", 1m));
        await s.ImpuestoDeOtraEmpresaAsync("PRB-X");
        await s.FijarAsync(valor);

        var simulada = await s.ImportarAsync("codigo,nombre,tipo,unidad,impuesto\nE-1,Existente,producto,PZA,\nN-1,Con celda,producto,PZA,PRB-A\nN-2,Sin celda,producto,PZA,\nN-3,Sin impuestos,producto,PZA,-\n", simular: true);

        var errores = Errores(simulada);
        Assert.Single(errores);
        Assert.Equal((4, "impuesto", codigo), (errores[0].Fila, errores[0].Columna, errores[0].Codigo));
        Assert.Contains("omisión", errores[0].Mensaje, StringComparison.Ordinal);
        if (codigo == "cat.concepto.referencia_no_valida")
        {
            Assert.Contains(valor, errores[0].Mensaje, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_16_si_el_parametro_cambia_entre_simular_y_aplicar_la_simulacion_esta_obsoleta()
    {
        using var s = await EscenaConImpuestosAsync();
        await s.FijarAsync("PRB-A");
        var csv = "codigo,nombre,tipo,unidad,impuesto\nN-1,Uno,producto,PZA,\n";
        var simulada = await s.ImportarAsync(csv, simular: true);
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);

        await s.FijarAsync("PRB-B");
        var real = await s.ImportarAsync(csv, simular: false, huella: simulada.Propiedad("huella"));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "cat.importacion.simulacion_obsoleta"), (real.Estado, real.Codigo));
        Assert.Equal(0, await s.E.ContarAsync("cat_concepto"));
        var nueva = await s.ImportarAsync(csv, simular: true);
        Assert.NotEqual(simulada.Propiedad("huella"), nueva.Propiedad("huella"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_17_sin_precios_y_sin_columna_el_parametro_que_se_aplica_a_un_nuevo_exige_simulacion_y_vacio_no()
    {
        using var s = await EscenaConImpuestosAsync();

        var vacio = await s.ImportarAsync("codigo,nombre,tipo,unidad\nN-1,Uno,producto,PZA\n", simular: false);
        Assert.True(vacio.Estado == HttpStatusCode.Created, vacio.Texto);

        await s.FijarAsync("PRB-A");
        var csv = "codigo,nombre,tipo,unidad\nN-2,Dos,producto,PZA\n";
        var sinHuella = await s.ImportarAsync(csv, simular: false);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "cat.importacion.simulacion_requerida"), (sinHuella.Estado, sinHuella.Codigo));
        Assert.Equal(1, await s.E.ContarAsync("cat_concepto"));

        // Un archivo de solo existentes no recibe nada del parámetro: no exige simulación.
        var soloExistentes = await s.ImportarAsync("codigo,nombre\nN-1,Uno cambiado\n", simular: false);
        Assert.True(soloExistentes.Estado == HttpStatusCode.Created, soloExistentes.Texto);
        Assert.Equal(HttpStatusCode.Created, (await s.AplicarAsync(csv)).Estado);
        Assert.Equal("PRB-A", await s.ClavesAsync("N-2"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT752_18_el_precio_bajo_costo_se_juzga_con_las_tasas_del_parametro_en_un_nuevo_sin_celda()
    {
        using var s = await EscenaConImpuestosAsync();
        var lista = await s.E.PublicarAsync("/api/v1/cat/listas-precio", s.Admin, new { clave = "INC", nombre = "Lista con impuesto", impuestoIncluido = true });
        Assert.True(lista.Estado == HttpStatusCode.Created, lista.Texto);
        var csv = "codigo,nombre,tipo,unidad,costo_referencia,lista,precio\nP-1,Uno,producto,PZA,100.0000,INC,110.00\n";
        Assert.Equal(0, Entero(await s.ImportarAsync(csv, simular: true), "filasConError"));

        await s.FijarAsync("PRB-A");
        var conParametro = await s.ImportarAsync(csv, simular: true);

        Assert.Equal([(2, "precio", "cat.precio.requiere_autorizacion")], Errores(conParametro).Select(x => (x.Fila, x.Columna, x.Codigo)));
    }
}

using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>SPEC-AUT-001 §5.1 «Navegación por vehículo» y «Vehículo de la unidad» (IT-048, parte 1): BR-AUT-002, FR-AUT-009, FR-AUT-011, aislamiento y contrato de la pantalla.</summary>
public sealed class NavegacionYUnidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task FR_AUT_009_la_navegacion_ofrece_lo_de_la_empresa_y_la_plataforma_nunca_lo_de_otra_empresa_y_solo_configuraciones_que_existen()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var lector = await e.AdminAutAsync("lector", EscenarioAutomotriz.ConsultarNavegacion);
        var propia = await e.MarcaAsync("MARCA-PROPIA", "Marca propia de prueba", EscenarioDeSesion.EmpresaId);
        _ = await e.MarcaAsync("MARCA-GLOBAL", "Marca global de prueba", null);
        var ajena = await e.MarcaAsync("MARCA-AJENA", "Marca ajena de prueba", EscenarioDeSesion.OtraEmpresaId);
        var modelo = await e.ModeloAsync(propia, "M-1", "Modelo de prueba", EscenarioDeSesion.EmpresaId);
        var modeloAjeno = await e.ModeloAsync(ajena, "M-2", "Modelo ajeno de prueba", EscenarioDeSesion.OtraEmpresaId);
        var cfg2020 = await e.ConfiguracionAsync(modelo, 2020, "Motor de prueba A", EscenarioDeSesion.EmpresaId);
        _ = await e.ConfiguracionAsync(modelo, 2021, null, EscenarioDeSesion.EmpresaId);
        _ = await e.ConfiguracionAsync(modelo, 2020, "Motor del norte", EscenarioDeSesion.EmpresaId, region: "XX");

        var marcas = await e.ObtenerAsync("/api/v1/aut/vehiculos/marcas", lector);
        var modelos = await e.ObtenerAsync($"/api/v1/aut/vehiculos/modelos?marcaId={propia}", lector);
        var cfgs = await e.ObtenerAsync($"/api/v1/aut/vehiculos/configuraciones?modeloId={modelo}", lector);
        var delAnio = await e.ObtenerAsync($"/api/v1/aut/vehiculos/configuraciones?modeloId={modelo}&anio=2020", lector);

        Assert.Equal(["Marca global de prueba", "Marca propia de prueba"], marcas.Cuerpo.GetProperty("datos").EnumerateArray().Select(m => m.GetProperty("nombre").GetString()));
        Assert.Equal(["clave", "id", "nombre", "origen"], marcas.Cuerpo.GetProperty("datos")[0].Claves());
        Assert.Equal(["plataforma", "empresa"], marcas.Cuerpo.GetProperty("datos").EnumerateArray().Select(m => m.GetProperty("origen").GetString()));
        Assert.DoesNotContain(ajena.ToString(), marcas.Texto, StringComparison.Ordinal);
        Assert.Equal(["id", "marcaId", "nombre", "origen"], modelos.Cuerpo.GetProperty("datos")[0].Claves());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/aut/vehiculos/modelos?marcaId={ajena}", lector)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/aut/vehiculos/configuraciones?modeloId={modeloAjeno}", lector)).Estado);
        (await e.ObtenerAsync("/api/v1/aut/vehiculos/modelos", lector)).Es(HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
        Assert.Equal(["anio", "id", "modeloId", "motor", "origen", "region"], cfgs.Cuerpo.GetProperty("datos")[0].Claves());
        Assert.Equal(2, cfgs.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(cfg2020.ToString(), delAnio.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());
        Assert.Equal(1, delAnio.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/aut/vehiculos/marcas", await e.AdminAutAsync("sin", "aut.compatibilidad.revisar"))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/aut/vehiculos/marcas", admin)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_AUT_009_tipos_de_parte_con_vehiculo_solo_los_que_tienen_aplicacion_efectiva_y_sus_ancestros_y_las_partes_se_buscan_normalizadas()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var marca = await e.MarcaAsync("MARCA-PRUEBA", "Marca de prueba", EscenarioDeSesion.EmpresaId);
        var modelo = await e.ModeloAsync(marca, "M-1", "Modelo de prueba", EscenarioDeSesion.EmpresaId);
        var cfg = await e.ConfiguracionAsync(modelo, 2020, "Motor de prueba A", EscenarioDeSesion.EmpresaId);
        var categoria = await e.TipoParteAsync("CAT-1", "categoria", false, empresa: EscenarioDeSesion.EmpresaId);
        var grupo = await e.TipoParteAsync("GRP-1", "grupo", false, categoria, EscenarioDeSesion.EmpresaId);
        var conAplicacion = await e.TipoParteAsync("TIPO-A", "tipo", true, grupo, EscenarioDeSesion.EmpresaId);
        var sinAplicacion = await e.TipoParteAsync("TIPO-B", "tipo", true, grupo, EscenarioDeSesion.EmpresaId);
        var retirado = await e.TipoParteAsync("TIPO-C", "tipo", true, null, EscenarioDeSesion.EmpresaId);
        var parte = await e.ParteAsync("PRB-0001", "PRB0001", conAplicacion, EscenarioDeSesion.EmpresaId);
        var parteRetirada = await e.ParteAsync("PRB-0002", "PRB0002", retirado, EscenarioDeSesion.EmpresaId);
        _ = await e.AplicacionDirectaAsync(parte, cfg, conAplicacion, EscenarioDeSesion.EmpresaId);
        _ = await e.AplicacionDirectaAsync(parteRetirada, cfg, retirado, EscenarioDeSesion.EmpresaId, estado: "retirada");

        var todos = await e.ObtenerAsync("/api/v1/aut/tipos-parte", admin);
        var delVehiculo = await e.ObtenerAsync($"/api/v1/aut/tipos-parte?configuracionId={cfg}", admin);
        var hijos = await e.ObtenerAsync($"/api/v1/aut/tipos-parte?configuracionId={cfg}&padreId={grupo}", admin);
        var partes = await e.ObtenerAsync("/api/v1/aut/partes-referencia?q=prb%20000", admin);
        var exacta = await e.ObtenerAsync("/api/v1/aut/partes-referencia?q=PRB-0001", admin);

        Assert.Equal(5, todos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["clave", "dependeDeMotor", "id", "nivel", "nombre", "padreId"], todos.Cuerpo.GetProperty("datos")[0].Claves());
        Assert.Equal(["CAT-1", "GRP-1", "TIPO-A"], delVehiculo.Cuerpo.GetProperty("datos").EnumerateArray().Select(t => t.GetProperty("clave").GetString()).OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(["TIPO-A"], hijos.Cuerpo.GetProperty("datos").EnumerateArray().Select(t => t.GetProperty("clave").GetString()));
        Assert.Equal(2, partes.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["descripcion", "id", "marcaParte", "numero", "numeroNormalizado", "origen", "tipoParteId"], partes.Cuerpo.GetProperty("datos")[0].Claves());
        Assert.Equal(1, exacta.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/aut/tipos-parte?configuracionId={Guid.NewGuid()}", admin)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_155_los_permisos_de_las_dependencias_se_evaluan_en_cada_peticion_sin_el_permiso_403_y_con_el_200()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var cliente = await e.TerceroOkAsync(admin, "Cliente de prueba");
        var (_, unidad) = await e.TipoYUnidadAsync(admin, cliente, "UNI-1");
        var sinCat = await e.AdminAutAsync("sincat", "aut.compatibilidad.revisar", "ter.unidad.administrar");
        var conCat = await e.AdminAutAsync("concat", "cat.producto.consultar");
        var sinTer = await e.AdminAutAsync("sinter", "aut.compatibilidad.revisar", "cat.producto.consultar");
        var conTer = await e.AdminAutAsync("conter", "ter.unidad.administrar");

        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/aut/vehiculos/marcas", sinCat)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/aut/vehiculos/marcas", conCat)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/aut/unidades/{unidad}/vehiculo", sinTer)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/aut/unidades/{unidad}/vehiculo", conTer)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_AUT_011_el_vehiculo_de_la_unidad_se_crea_se_actualiza_normaliza_serie_y_placa_y_avisa_si_la_serie_no_es_estandar()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var cliente = await e.TerceroOkAsync(admin, "Cliente de prueba");
        var (_, unidad) = await e.TipoYUnidadAsync(admin, cliente, "UNI-1");
        var (_, otraUnidad) = await e.TipoYUnidadAsync(admin, cliente, "UNI-2");
        var marca = await e.MarcaAsync("MARCA-PRUEBA", "Marca de prueba", EscenarioDeSesion.EmpresaId);
        var modelo = await e.ModeloAsync(marca, "M-1", "Modelo de prueba", EscenarioDeSesion.EmpresaId);
        var cfg = await e.ConfiguracionAsync(modelo, 2020, "Motor de prueba A", EscenarioDeSesion.EmpresaId);
        var cfgAjena = await e.ConfiguracionAsync(await e.ModeloAsync(await e.MarcaAsync("MARCA-AJENA", "Marca ajena de prueba", EscenarioDeSesion.OtraEmpresaId), "M-9", "Modelo ajeno", EscenarioDeSesion.OtraEmpresaId), 2020, "Motor ajeno", EscenarioDeSesion.OtraEmpresaId);

        var vacio = await e.ObtenerAsync($"/api/v1/aut/unidades/{unidad}/vehiculo", admin);
        var creado = await e.ReemplazarAsync($"/api/v1/aut/unidades/{unidad}/vehiculo", admin, new { configuracionId = cfg, numeroSerie = " abc 123 ", placa = "xy 1-2" });
        var repetida = await e.ReemplazarAsync($"/api/v1/aut/unidades/{otraUnidad}/vehiculo", admin, new { numeroSerie = "ABC123" });
        var sinVersion = await e.ReemplazarAsync($"/api/v1/aut/unidades/{unidad}/vehiculo", admin, new { placa = "OTRA" });
        var configMala = await e.ReemplazarAsync($"/api/v1/aut/unidades/{unidad}/vehiculo", admin, new { configuracionId = cfgAjena, version = 1 });
        var actualizado = await e.ReemplazarAsync($"/api/v1/aut/unidades/{unidad}/vehiculo", admin, new { placa = (string?)null, numeroSerie = "12345678901234567", version = 1 });
        var ajena = await e.ObtenerAsync($"/api/v1/aut/unidades/{Guid.NewGuid()}/vehiculo", admin);

        vacio.Es(HttpStatusCode.OK);
        Assert.Equal(["configuracion", "configuracionId", "numeroSerie", "placa", "unidadId", "version"], vacio.Cuerpo.Claves());
        Assert.Equal(0, vacio.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, vacio.Cuerpo.GetProperty("configuracionId").ValueKind);
        creado.Es(HttpStatusCode.Created);
        Assert.Equal("ABC123", creado.Propiedad("numeroSerie"));
        Assert.Equal("XY1-2", creado.Propiedad("placa"));
        Assert.Equal("aut.unidad.serie_no_estandar", creado.Cuerpo.GetProperty("advertencias")[0].GetProperty("codigo").GetString());
        Assert.Equal(["anio", "marca", "modelo", "motor", "region"], creado.Cuerpo.GetProperty("configuracion").Claves());
        repetida.Es(HttpStatusCode.UnprocessableEntity, "aut.unidad.numero_serie_repetido");
        Assert.Equal(unidad, repetida.Cuerpo.GetProperty("existente").GetProperty("unidadId").GetString());
        sinVersion.Es(HttpStatusCode.Conflict, "core.version_obsoleta");
        configMala.Es(HttpStatusCode.UnprocessableEntity, "aut.unidad.configuracion_no_valida");
        actualizado.Es(HttpStatusCode.OK);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, actualizado.Cuerpo.GetProperty("placa").ValueKind);
        Assert.Equal(cfg.ToString(), actualizado.Propiedad("configuracionId"));
        Assert.False(actualizado.Cuerpo.TryGetProperty("advertencias", out _));
        Assert.Equal(2, actualizado.Cuerpo.GetProperty("version").GetInt32());
        ajena.Es(HttpStatusCode.NotFound, "core.no_existe");
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.unidad_vehiculo.actualizado' AND cuerpo LIKE '%12345678901234567%'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'aut_unidad_vehiculo' AND accion = 'alta'"));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(HttpMethod.Delete, $"/api/v1/aut/unidades/{unidad}/vehiculo", admin)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_AUT_53_una_unidad_sin_placa_ni_serie_se_da_de_alta_con_su_identificador_interno_y_el_segundo_PUT_la_actualiza_sin_crear_otra()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var cliente = await e.TerceroOkAsync(admin, "Cliente de prueba");
        var (_, sinNada) = await e.TipoYUnidadAsync(admin, cliente, "UNI-A");
        var (_, otraSinNada) = await e.TipoYUnidadAsync(admin, cliente, "UNI-B");
        var (_, soloPlaca) = await e.TipoYUnidadAsync(admin, cliente, "UNI-C");
        var (_, soloSerie) = await e.TipoYUnidadAsync(admin, cliente, "UNI-D");
        string Ruta(string unidad) => $"/api/v1/aut/unidades/{unidad}/vehiculo";

        // Sin placa ni serie: 201, el identificador interno es la unidad misma y no hay advertencia de serie.
        var alta = await e.ReemplazarAsync(Ruta(sinNada), admin, new { });
        alta.Es(HttpStatusCode.Created);
        Assert.Equal(sinNada.ToString(), alta.Propiedad("unidadId"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, alta.Cuerpo.GetProperty("numeroSerie").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, alta.Cuerpo.GetProperty("placa").ValueKind);
        Assert.Equal(1, alta.Cuerpo.GetProperty("version").GetInt32());
        Assert.False(alta.Cuerpo.TryGetProperty("advertencias", out _));
        Assert.Equal(1, await e.ContarAsync("aut_unidad_vehiculo", $"id = UUID_TO_BIN('{sinNada}') AND numero_serie IS NULL AND placa IS NULL"));

        // Dos unidades sin serie conviven: la serie vacía no cuenta como repetida.
        var otra = await e.ReemplazarAsync(Ruta(otraSinNada), admin, new { });
        otra.Es(HttpStatusCode.Created);
        Assert.Equal(otraSinNada.ToString(), otra.Propiedad("unidadId"));

        // Solo placa y solo serie también se admiten.
        var placa = await e.ReemplazarAsync(Ruta(soloPlaca), admin, new { placa = "ab 12" });
        placa.Es(HttpStatusCode.Created);
        Assert.Equal("AB12", placa.Propiedad("placa"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, placa.Cuerpo.GetProperty("numeroSerie").ValueKind);
        var serie = await e.ReemplazarAsync(Ruta(soloSerie), admin, new { numeroSerie = "sr-0001" });
        serie.Es(HttpStatusCode.Created);
        Assert.Equal("SR-0001", serie.Propiedad("numeroSerie"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, serie.Cuerpo.GetProperty("placa").ValueKind);

        // El segundo PUT con la versión vigente actualiza la misma fila (200, versión 2); no crea otra.
        var actualizado = await e.ReemplazarAsync(Ruta(sinNada), admin, new { placa = "xy 99", version = 1 });
        actualizado.Es(HttpStatusCode.OK);
        Assert.Equal(sinNada.ToString(), actualizado.Propiedad("unidadId"));
        Assert.Equal("XY99", actualizado.Propiedad("placa"));
        Assert.Equal(2, actualizado.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(4, await e.ContarAsync("aut_unidad_vehiculo"));
        Assert.Equal(1, await e.ContarAsync("aut_unidad_vehiculo", $"id = UUID_TO_BIN('{sinNada}') AND placa = 'XY99'"));

        // Repetir el alta sobre una unidad que ya tiene vehículo no la duplica: 409.
        var repetida = await e.ReemplazarAsync(Ruta(sinNada), admin, new { });
        repetida.Es(HttpStatusCode.Conflict, "core.version_obsoleta");
        Assert.Equal(4, await e.ContarAsync("aut_unidad_vehiculo"));
    }
}

using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// IT-1010 (acta IT-1006, filas AUT 7 a 10; SPEC-AUT-001 §5.1; BR-CORE-001): editar un vínculo, un número alterno o el vehículo de una unidad de otra empresa, o leer el
/// vehículo de una unidad real de otra empresa, responde 404 <c>core.no_existe</c> sin escribir (ni fila, ni bitácora, ni evento). Todo dato es inventado.
/// </summary>
public sealed class RecursosDeOtraEmpresaEnReferenciasYVehiculoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static async Task<string> FilaAsync(EscenarioDeSesion e, string tabla, Guid id) =>
        await e.VolcarAsync($"(SELECT * FROM {tabla} WHERE id = {B(id)}) fila");

    private static async Task<(long Bitacora, long Eventos)> RastrosAsync(EscenarioDeSesion e) =>
        (await e.ContarAsync("core_bitacora"), await e.ContarAsync("syn_bandeja_salida"));

    /// <summary>Una fila creada por la API se pasa a otra empresa por SQL: queda como recurso ajeno con su concepto y su parte.</summary>
    private static Task PasarAOtraEmpresaAsync(EscenarioDeSesion e, string tabla, string id) =>
        e.EjecutarAsync($"UPDATE {tabla} SET empresa_id = {B(EscenarioDeSesion.OtraEmpresaId)} WHERE id = UUID_TO_BIN('{id}')");

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_editar_un_vinculo_de_otra_empresa_responde_404_sin_escribir_y_un_parte_ajeno_en_el_cuerpo_no_cambia_el_propio()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        var tipo = await e.TipoParteAsync("TIPO-PRUEBA", "tipo", true, empresa: EscenarioDeSesion.EmpresaId);
        var parte = await e.ParteAsync("PRB-0001", "PRB0001", tipo, EscenarioDeSesion.EmpresaId);
        var parteAjena = await e.ParteAsync("AJN-1", "AJN1", tipo, EscenarioDeSesion.OtraEmpresaId);
        var propio = await e.PublicarAsync("/api/v1/aut/vinculos", admin, new { conceptoId = await e.ConceptoOkAsync(admin, unidad, "CON-P"), parteReferenciaId = parte, tipoOpcion = "original" });
        var ajeno = await e.PublicarAsync("/api/v1/aut/vinculos", admin, new { conceptoId = await e.ConceptoOkAsync(admin, unidad, "CON-A"), parteReferenciaId = parte, tipoOpcion = "original" });
        propio.Es(HttpStatusCode.Created);
        ajeno.Es(HttpStatusCode.Created);
        await PasarAOtraEmpresaAsync(e, "aut_vinculo_concepto", ajeno.Propiedad("id")!);
        var idAjeno = Guid.Parse(ajeno.Propiedad("id")!);
        var idPropio = Guid.Parse(propio.Propiedad("id")!);

        var control = await e.ReemplazarAsync($"/api/v1/aut/vinculos/{idPropio}", admin, new { tipoOpcion = "equivalente", version = 1 });
        control.Es(HttpStatusCode.OK);
        var antes = await FilaAsync(e, "aut_vinculo_concepto", idAjeno);
        var rastros = await RastrosAsync(e);
        var r = await e.ReemplazarAsync($"/api/v1/aut/vinculos/{idAjeno}", admin, new { activo = false, tipoOpcion = "generica", version = 1 });

        r.Es(HttpStatusCode.NotFound, "core.no_existe");
        Assert.Equal(antes, await FilaAsync(e, "aut_vinculo_concepto", idAjeno));
        Assert.Equal(rastros, await RastrosAsync(e));

        var parteAntes = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(parte_referencia_id) FROM aut_vinculo_concepto WHERE id = {B(idPropio)}");
        var conParteAjena = await e.ReemplazarAsync($"/api/v1/aut/vinculos/{idPropio}", admin, new { parteReferenciaId = parteAjena, tipoOpcion = "generica", version = 2 });
        Assert.Equal(parteAntes, await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(parte_referencia_id) FROM aut_vinculo_concepto WHERE id = {B(idPropio)}"));
        Assert.NotEqual(parteAjena.ToString(), parteAntes);
        // CambioDeVinculo no tiene parteReferenciaId: el campo se ignora, por eso responde 200 y la parte guardada no cambia.
        conParteAjena.Es(HttpStatusCode.OK);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_editar_un_numero_alterno_de_otra_empresa_responde_404_sin_escribir()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "CON-1");
        var propio = await e.PublicarAsync("/api/v1/aut/numeros-alternos", admin, new { conceptoId = concepto, numero = "ALT-1" });
        var ajeno = await e.PublicarAsync("/api/v1/aut/numeros-alternos", admin, new { conceptoId = concepto, numero = "ALT-2" });
        propio.Es(HttpStatusCode.Created);
        ajeno.Es(HttpStatusCode.Created);
        await PasarAOtraEmpresaAsync(e, "aut_numero_alterno", ajeno.Propiedad("id")!);
        var idAjeno = Guid.Parse(ajeno.Propiedad("id")!);

        (await e.ReemplazarAsync($"/api/v1/aut/numeros-alternos/{propio.Propiedad("id")}", admin, new { numero = "ALT-1B", version = 1 })).Es(HttpStatusCode.OK);
        var antes = await FilaAsync(e, "aut_numero_alterno", idAjeno);
        var rastros = await RastrosAsync(e);
        var r = await e.ReemplazarAsync($"/api/v1/aut/numeros-alternos/{idAjeno}", admin, new { numero = "TOMADO-9", activo = false, version = 1 });

        r.Es(HttpStatusCode.NotFound, "core.no_existe");
        Assert.Equal(antes, await FilaAsync(e, "aut_numero_alterno", idAjeno));
        Assert.Equal(rastros, await RastrosAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_leer_o_editar_el_vehiculo_de_una_unidad_real_de_otra_empresa_responde_404_sin_datos_ni_escritura()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var cliente = await e.TerceroOkAsync(admin, "Cliente de prueba");
        var (_, propia) = await e.TipoYUnidadAsync(admin, cliente, "UNI-1");
        var marca = await e.MarcaAsync("MARCA-PRUEBA", "Marca de prueba", EscenarioDeSesion.EmpresaId);
        var modelo = await e.ModeloAsync(marca, "M-1", "Modelo de prueba", EscenarioDeSesion.EmpresaId);
        var cfg = await e.ConfiguracionAsync(modelo, 2020, "Motor de prueba A", EscenarioDeSesion.EmpresaId);
        var cfgAjena = await e.ConfiguracionAsync(
            await e.ModeloAsync(await e.MarcaAsync("MARCA-AJENA", "Marca ajena de prueba", EscenarioDeSesion.OtraEmpresaId), "M-9", "Modelo ajeno", EscenarioDeSesion.OtraEmpresaId), 2020, "Motor ajeno", EscenarioDeSesion.OtraEmpresaId);
        Guid tipoB = Guid.NewGuid(), unidadB = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tipo_unidad (id, empresa_id, clave, nombre, medida_uso, creado_en) VALUES "
            + $"({B(tipoB)}, {B(EscenarioDeSesion.OtraEmpresaId)}, 'T1010B', 'Tipo ficticio de la otra empresa', 'kilometros', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, creado_en, version) VALUES "
            + $"({B(unidadB)}, {B(EscenarioDeSesion.OtraEmpresaId)}, {B(tipoB)}, 'UNIDAD-AJENA-1010', 'Descripción ajena 1010', 'kilometros', 10.5000, UTC_TIMESTAMP(3), 1)");
        await e.EjecutarAsync(
            "INSERT INTO aut_unidad_vehiculo (id, empresa_id, configuracion_id, numero_serie, placa, creado_en, version) VALUES "
            + $"({B(unidadB)}, {B(EscenarioDeSesion.OtraEmpresaId)}, {B(cfgAjena)}, 'SERIEAJENA1010', 'PLACAAJ1010', UTC_TIMESTAMP(3), 1)");

        (await e.ReemplazarAsync($"/api/v1/aut/unidades/{propia}/vehiculo", admin, new { configuracionId = cfg, numeroSerie = "PROPIA1010", placa = "PRP1010" })).Es(HttpStatusCode.Created);
        (await e.ObtenerAsync($"/api/v1/aut/unidades/{propia}/vehiculo", admin)).Es(HttpStatusCode.OK);
        var antes = await FilaAsync(e, "aut_unidad_vehiculo", unidadB);
        var rastros = await RastrosAsync(e);

        var lectura = await e.ObtenerAsync($"/api/v1/aut/unidades/{unidadB}/vehiculo", admin);
        var edicion = await e.ReemplazarAsync($"/api/v1/aut/unidades/{unidadB}/vehiculo", admin, new { placa = "HURTADA1", numeroSerie = "SERIEHURTADA", version = 1 });
        var creacion = await e.ReemplazarAsync($"/api/v1/aut/unidades/{unidadB}/vehiculo", admin, new { configuracionId = cfg, placa = "NUEVA1" });

        lectura.Es(HttpStatusCode.NotFound, "core.no_existe");
        edicion.Es(HttpStatusCode.NotFound, "core.no_existe");
        creacion.Es(HttpStatusCode.NotFound, "core.no_existe");
        foreach (var dato in new[] { "SERIEAJENA1010", "PLACAAJ1010", "Motor ajeno", "UNIDAD-AJENA-1010" })
        {
            Assert.DoesNotContain(dato, lectura.Texto, StringComparison.Ordinal);
        }

        Assert.Equal(antes, await FilaAsync(e, "aut_unidad_vehiculo", unidadB));
        Assert.Equal(1, await e.ContarAsync("aut_unidad_vehiculo", $"id = {B(unidadB)}"));
        Assert.Equal(rastros, await RastrosAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_una_configuracion_de_otra_empresa_en_el_cuerpo_de_un_vehiculo_propio_da_422_sin_escribir()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var cliente = await e.TerceroOkAsync(admin, "Cliente de prueba");
        var (_, propia) = await e.TipoYUnidadAsync(admin, cliente, "UNI-1");
        var cfgAjena = await e.ConfiguracionAsync(
            await e.ModeloAsync(await e.MarcaAsync("MARCA-AJENA", "Marca ajena de prueba", EscenarioDeSesion.OtraEmpresaId), "M-9", "Modelo ajeno", EscenarioDeSesion.OtraEmpresaId), 2020, "Motor ajeno", EscenarioDeSesion.OtraEmpresaId);
        (await e.ReemplazarAsync($"/api/v1/aut/unidades/{propia}/vehiculo", admin, new { numeroSerie = "PROPIA1010" })).Es(HttpStatusCode.Created);
        var antes = await FilaAsync(e, "aut_unidad_vehiculo", Guid.Parse(propia));
        var rastros = await RastrosAsync(e);

        var r = await e.ReemplazarAsync($"/api/v1/aut/unidades/{propia}/vehiculo", admin, new { configuracionId = cfgAjena, version = 1 });

        r.Es(HttpStatusCode.UnprocessableEntity, "aut.unidad.configuracion_no_valida");
        Assert.Equal(antes, await FilaAsync(e, "aut_unidad_vehiculo", Guid.Parse(propia)));
        Assert.Equal(rastros, await RastrosAsync(e));
    }
}

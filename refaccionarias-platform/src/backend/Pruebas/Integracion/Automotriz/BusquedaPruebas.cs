using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// SPEC-AUT-001 §5.1 «Búsqueda de mostrador», «Partes por vehículo» y «Ficha de parte» (IT-048, parte 3a): AC-AUT-01, BR-AUT-001 a 004, DEC-127, aislamiento y permisos.
/// Datos inventados (Marca de prueba, PRB-0001). Las claves de las respuestas se escriben a mano, con literales propios, contra los tipos de la pantalla.
/// </summary>
public sealed class BusquedaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;

    private sealed record Escena(EscenarioDeSesion E, string Admin, string Unidad, Guid Configuracion, Guid ConfiguracionSinMotor, Guid Tipo, Guid TipoMotor);

    private static string[] Ord(params string[] c) => [.. c.OrderBy(x => x, StringComparer.Ordinal)];

    private static async Task<Escena> EscenaAsync(EscenarioDeSesion e)
    {
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        var marca = await e.MarcaAsync("mprb", "Marca de prueba", Empresa);
        var modelo = await e.ModeloAsync(marca, "mod1", "Modelo de prueba", Empresa);
        var cfg = await e.ConfiguracionAsync(modelo, 2020, "Motor de prueba 1", Empresa);
        var sinMotor = await e.ConfiguracionAsync(modelo, 2020, null, Empresa);
        var tipo = await e.TipoParteAsync("tprb", "tipo", false);
        var tipoMotor = await e.TipoParteAsync("tmot", "tipo", true);
        return new Escena(e, admin, unidad, cfg, sinMotor, tipo, tipoMotor);
    }

    private static async Task<(string Concepto, Guid Parte)> PiezaAsync(Escena s, string codigo, string numero, string normalizado, string opcion, string nombre = "Concepto de prueba")
    {
        var concepto = (await s.E.ConceptoAsync(s.Admin, s.Unidad, codigo, nombre: nombre)).Propiedad("id")!;
        var parte = await s.E.ParteAsync(numero, normalizado, s.Tipo);
        (await s.E.PublicarAsync("/api/v1/aut/vinculos", s.Admin, new { conceptoId = concepto, parteReferenciaId = parte, tipoOpcion = opcion })).Es(HttpStatusCode.Created);
        return (concepto, parte);
    }

    private static string[] Codigos(JsonElement r) => [.. r.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("codigo").GetString()!)];

    private static JsonElement Dato(JsonElement r, string codigo) => r.GetProperty("datos").EnumerateArray().First(d => d.GetProperty("codigo").GetString() == codigo);

    [Fact(Timeout = 180_000)]
    public async Task AC_AUT_01_y_BR_AUT_003_el_numero_se_busca_igual_escrito_de_cualquier_forma_y_la_respuesta_trae_sus_claves()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var (concepto, _) = await PiezaAsync(s, "PRB-C1", "DDNC-9911", "DDNC9911", "original");
        _ = await PiezaAsync(s, "PRB-C2", "OTRO-1", "OTRO1", "original");
        (await e.PublicarAsync("/api/v1/aut/numeros-alternos", s.Admin, new { conceptoId = concepto, numero = "alt 5-5" })).Es(HttpStatusCode.Created);

        var a = await e.ObtenerAsync("/api/v1/aut/busqueda?q=DDNC-9911", s.Admin);
        var b = await e.ObtenerAsync("/api/v1/aut/busqueda?q=ddnc%209911", s.Admin);
        var c = await e.ObtenerAsync("/api/v1/aut/busqueda?q=DDNC9911", s.Admin);
        var alterno = await e.ObtenerAsync("/api/v1/aut/busqueda?q=ALT55", s.Admin);

        a.Es(HttpStatusCode.OK);
        Assert.Equal(["PRB-C1"], Codigos(a.Cuerpo));
        Assert.Equal(Codigos(a.Cuerpo), Codigos(b.Cuerpo));
        Assert.Equal(Codigos(a.Cuerpo), Codigos(c.Cuerpo));
        Assert.Equal(["PRB-C1"], Codigos(alterno.Cuerpo));
        Assert.Equal("parteReferencia", Dato(a.Cuerpo, "PRB-C1").GetProperty("coincidencia").GetString());
        Assert.Equal("numeroAlterno", Dato(alterno.Cuerpo, "PRB-C1").GetProperty("coincidencia").GetString());
        Assert.Equal(["avisos", "datos", "pagina", "sugerencias", "tamano", "total"], a.Cuerpo.Claves());
        Assert.Equal(Ord("compatibilidad", "conceptoId", "coincidencia", "codigo", "estado", "nombre", "tipoOpcion"), Dato(a.Cuerpo, "PRB-C1").Claves());
        Assert.Equal("sinVehiculo", Dato(a.Cuerpo, "PRB-C1").GetProperty("compatibilidad").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_AUT_004_la_equivalencia_va_en_los_dos_sentidos_y_la_sustitucion_solo_ofrece_al_sustituto_buscando_la_vieja()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        _ = await PiezaAsync(s, "PRB-VIEJA", "PRB-0010", "PRB0010", "original");
        _ = await PiezaAsync(s, "PRB-NUEVA", "PRB-0011", "PRB0011", "original");
        _ = await PiezaAsync(s, "PRB-EQ-A", "PRB-0020", "PRB0020", "original");
        _ = await PiezaAsync(s, "PRB-EQ-B", "PRB-0021", "PRB0021", "equivalente");
        (await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", s.Admin, new { numeroOrigen = "PRB-0010", numeroDestino = "PRB-0011", tipo = "sustitucion", fuente = "Fuente de prueba" })).Es(HttpStatusCode.Created);
        (await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", s.Admin, new { numeroOrigen = "PRB-0020", numeroDestino = "PRB-0021", tipo = "equivalente", fuente = "Fuente de prueba" })).Es(HttpStatusCode.Created);

        var buscandoLaVieja = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB0010", s.Admin);
        var buscandoLaNueva = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB0011", s.Admin);
        var equivalenteA = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB0020", s.Admin);
        var equivalenteB = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB0021", s.Admin);

        // De una pieza reemplazada se ofrecen las dos, la vieja primero y con aviso (DEC-127 punto 8).
        Assert.Equal(["PRB-VIEJA", "PRB-NUEVA"], Codigos(buscandoLaVieja.Cuerpo));
        Assert.Equal("PRB-NUEVA", Dato(buscandoLaVieja.Cuerpo, "PRB-VIEJA").GetProperty("sustituto").GetProperty("codigo").GetString());
        Assert.Equal("sustituyeA", Dato(buscandoLaVieja.Cuerpo, "PRB-NUEVA").GetProperty("via").GetProperty("relacion").GetString());
        Assert.Equal("PRB-0011", Dato(buscandoLaVieja.Cuerpo, "PRB-NUEVA").GetProperty("via").GetProperty("numero").GetString());
        // Buscando la nueva se encuentra la vieja como referencia, pero nunca se ofrece como sustituto de nadie (BR-AUT-004).
        Assert.Equal(["PRB-NUEVA", "PRB-VIEJA"], Codigos(buscandoLaNueva.Cuerpo));
        Assert.Equal("sustituidoPor", Dato(buscandoLaNueva.Cuerpo, "PRB-VIEJA").GetProperty("via").GetProperty("relacion").GetString());
        Assert.False(Dato(buscandoLaNueva.Cuerpo, "PRB-VIEJA").TryGetProperty("sustituto", out _));
        Assert.False(Dato(buscandoLaNueva.Cuerpo, "PRB-NUEVA").TryGetProperty("sustituto", out _));
        // La equivalencia se encuentra en los dos sentidos.
        Assert.Equal(["PRB-EQ-A", "PRB-EQ-B"], Codigos(equivalenteA.Cuerpo));
        Assert.Equal(["PRB-EQ-B", "PRB-EQ-A"], Codigos(equivalenteB.Cuerpo));
        Assert.Equal("equivalente", Dato(equivalenteB.Cuerpo, "PRB-EQ-A").GetProperty("via").GetProperty("relacion").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_AUT_001_la_compatibilidad_sale_solo_de_la_tabla_de_aplicaciones_y_nunca_de_la_descripcion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var (_, parteRevisada) = await PiezaAsync(s, "PRB-APLICA", "PRB-0001", "PRB0001", "original");
        var (_, parteSinRevisar) = await PiezaAsync(s, "PRB-VERIF", "PRB-0002", "PRB0002", "equivalente");
        // Su nombre y su descripción dicen que es compatible, pero no tiene aplicación a la configuración.
        _ = await PiezaAsync(s, "PRB-TEXTO", "PRB-0003", "PRB0003", "generica", nombre: "Balata de prueba compatible con Modelo de prueba 2020");
        var revisada = await e.AplicacionDirectaAsync(parteRevisada, s.Configuracion, s.Tipo, Empresa);
        _ = await e.AplicacionDirectaAsync(parteSinRevisar, s.Configuracion, s.Tipo, Empresa, posicion: "trasera");
        await e.EjecutarAsync($"UPDATE aut_aplicacion SET revisada = 1, revisada_por = (SELECT id FROM core_usuario LIMIT 1), revisada_en = UTC_TIMESTAMP(3) WHERE id = UUID_TO_BIN('{revisada}')");

        var partes = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.Configuracion}/partes", s.Admin);
        var buscando = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=Modelo%20de%20prueba%202020&configuracionId={s.Configuracion}", s.Admin);
        var porNumero = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=PRB-0003&configuracionId={s.Configuracion}", s.Admin);

        partes.Es(HttpStatusCode.OK);
        Assert.Equal(["PRB-APLICA", "PRB-VERIF"], Codigos(partes.Cuerpo));
        Assert.Equal("aplica", Dato(partes.Cuerpo, "PRB-APLICA").GetProperty("compatibilidad").GetString());
        Assert.Equal("verificar", Dato(partes.Cuerpo, "PRB-VERIF").GetProperty("compatibilidad").GetString());
        Assert.Equal(Ord("compatibilidad", "aplicaciones", "codigo", "conceptoId", "estado", "nombre", "tipoOpcion"), Dato(partes.Cuerpo, "PRB-APLICA").Claves());
        Assert.Equal(["fuente", "id", "lado", "posicion", "revisada"], Dato(partes.Cuerpo, "PRB-APLICA").GetProperty("aplicaciones")[0].Claves());
        // Con q, la parte sin aplicación sigue apareciendo, marcada, y no se presenta como compatible.
        Assert.Equal("sinAplicacion", Dato(buscando.Cuerpo, "PRB-TEXTO").GetProperty("compatibilidad").GetString());
        Assert.Equal("sinAplicacion", Dato(porNumero.Cuerpo, "PRB-TEXTO").GetProperty("compatibilidad").GetString());
        Assert.False(Dato(porNumero.Cuerpo, "PRB-TEXTO").TryGetProperty("aplicacion", out _));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_AUT_002_un_tipo_que_depende_del_motor_sin_motor_es_422_con_los_motores_y_sin_tipo_se_avisa()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var concepto = (await e.ConceptoAsync(s.Admin, s.Unidad, "PRB-MOT")).Propiedad("id");
        var parteMotor = await e.ParteAsync("PRB-0100", "PRB0100", s.TipoMotor);
        (await e.PublicarAsync("/api/v1/aut/vinculos", s.Admin, new { conceptoId = concepto, parteReferenciaId = parteMotor, tipoOpcion = "original" })).Es(HttpStatusCode.Created);
        _ = await PiezaAsync(s, "PRB-LIBRE", "PRB-0101", "PRB0101", "original");
        _ = await e.AplicacionDirectaAsync(parteMotor, s.Configuracion, s.TipoMotor, Empresa);
        var libre = (await e.ParteAsync("PRB-0102", "PRB0102", s.Tipo));
        _ = await e.AplicacionDirectaAsync(libre, s.ConfiguracionSinMotor, s.Tipo, Empresa);
        var sinMotorPieza = (await e.ConceptoAsync(s.Admin, s.Unidad, "PRB-SINMOTOR")).Propiedad("id");
        (await e.PublicarAsync("/api/v1/aut/vinculos", s.Admin, new { conceptoId = sinMotorPieza, parteReferenciaId = libre, tipoOpcion = "original" })).Es(HttpStatusCode.Created);
        var parteMotor2 = await e.ParteAsync("PRB-0103", "PRB0103", s.TipoMotor);
        // Una aplicación de un tipo con motor a la configuración sin motor llegó por una carga: no se ofrece sin motor.
        await e.EjecutarAsync(
            "INSERT INTO aut_aplicacion (id, empresa_id, parte_referencia_id, configuracion_id, tipo_parte_id, posicion, lado, fuente, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{parteMotor2}'), UUID_TO_BIN('{s.ConfiguracionSinMotor}'), UUID_TO_BIN('{s.TipoMotor}'), 'delantera', 'ambos', 'Fuente de prueba', 'vigente', UTC_TIMESTAMP(3))");

        var conMotor = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.Configuracion}/partes?tipoParteId={s.TipoMotor}", s.Admin);
        var sinMotor = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.ConfiguracionSinMotor}/partes?tipoParteId={s.TipoMotor}", s.Admin);
        var sinTipo = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.ConfiguracionSinMotor}/partes", s.Admin);
        var tipoInvalido = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.Configuracion}/partes?tipoParteId={Guid.NewGuid()}", s.Admin);
        var inexistente = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{Guid.NewGuid()}/partes", s.Admin);

        conMotor.Es(HttpStatusCode.OK);
        Assert.Equal(["PRB-MOT"], Codigos(conMotor.Cuerpo));
        sinMotor.Es(HttpStatusCode.UnprocessableEntity, "aut.configuracion.motor_requerido");
        Assert.Equal(s.Configuracion.ToString(), sinMotor.Cuerpo.GetProperty("motores")[0].GetProperty("configuracionId").GetString());
        Assert.Equal("Motor de prueba 1", sinMotor.Cuerpo.GetProperty("motores")[0].GetProperty("motor").GetString());
        sinTipo.Es(HttpStatusCode.OK);
        Assert.Equal(["PRB-SINMOTOR"], Codigos(sinTipo.Cuerpo));
        Assert.Equal("aut.motor_requerido", sinTipo.Cuerpo.GetProperty("avisos")[0].GetProperty("codigo").GetString());
        Assert.Equal(s.TipoMotor.ToString(), sinTipo.Cuerpo.GetProperty("avisos")[0].GetProperty("tipoParteIds")[0].GetString());
        tipoInvalido.Es(HttpStatusCode.UnprocessableEntity, "aut.tipo_parte.no_valido");
        inexistente.Es(HttpStatusCode.NotFound, "core.no_existe");
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_127_a_igual_coincidencia_van_primero_el_original_despues_el_equivalente_y_la_generica()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var generica = await PiezaAsync(s, "PRB-A-GEN", "PRB-0200", "PRB0200", "generica");
        _ = await PiezaAsync(s, "PRB-B-EQ", "PRB-0201", "PRB0201", "equivalente");
        _ = await PiezaAsync(s, "PRB-C-ORI", "PRB-0202", "PRB0202", "original");
        foreach (var p in new[] { generica.Parte })
        {
            _ = await e.AplicacionDirectaAsync(p, s.Configuracion, s.Tipo, Empresa);
        }

        var partes = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.Configuracion}/partes", s.Admin);
        var texto = await e.ObtenerAsync("/api/v1/aut/busqueda?q=Concepto%20de%20prueba", s.Admin);

        Assert.Equal(["PRB-A-GEN"], Codigos(partes.Cuerpo));
        Assert.Equal(["PRB-C-ORI", "PRB-B-EQ", "PRB-A-GEN"], Codigos(texto.Cuerpo));
        Assert.Equal("texto", Dato(texto.Cuerpo, "PRB-C-ORI").GetProperty("coincidencia").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_AUT_07_sin_permiso_de_precio_o_sin_lista_no_hay_precio_ni_existencia_y_la_busqueda_responde()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var (concepto, _) = await PiezaAsync(s, "PRB-PRECIO", "PRB-0300", "PRB0300", "original");
        var lista = await e.ListaAsync(s.Admin);
        (await e.PrecioAsync(s.Admin, concepto, lista, 123.45m)).Es(HttpStatusCode.Created);
        var vendedor = await e.AdminAutAsync("vendedor", "cat.producto.consultar");

        var conPermiso = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=PRB0300&listaPrecioId={lista}", s.Admin);
        var sinLista = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB0300", s.Admin);
        var sinPermiso = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=PRB0300&listaPrecioId={lista}", vendedor);
        var fichaSinPermiso = await e.ObtenerAsync($"/api/v1/aut/partes/{concepto}/ficha?listaPrecioId={lista}", vendedor);
        var fichaConPermiso = await e.ObtenerAsync($"/api/v1/aut/partes/{concepto}/ficha?listaPrecioId={lista}", s.Admin);
        var listaInexistente = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=PRB0300&listaPrecioId={Guid.NewGuid()}", s.Admin);

        Assert.Equal(123.45m, Dato(conPermiso.Cuerpo, "PRB-PRECIO").GetProperty("precio").GetDecimal());
        Assert.False(Dato(sinLista.Cuerpo, "PRB-PRECIO").TryGetProperty("precio", out _));
        sinPermiso.Es(HttpStatusCode.OK);
        Assert.Equal(["PRB-PRECIO"], Codigos(sinPermiso.Cuerpo));
        Assert.False(Dato(sinPermiso.Cuerpo, "PRB-PRECIO").TryGetProperty("precio", out _));
        Assert.False(Dato(sinPermiso.Cuerpo, "PRB-PRECIO").TryGetProperty("existencia", out _));
        Assert.False(fichaSinPermiso.Cuerpo.TryGetProperty("precio", out _));
        Assert.Equal(123.45m, fichaConPermiso.Cuerpo.GetProperty("precio").GetDecimal());
        listaInexistente.Es(HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
    }

    [Fact(Timeout = 180_000)]
    public async Task Sin_criterio_es_422_sin_resultados_sugiere_y_la_busqueda_amplia_usa_el_prefijo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        _ = await PiezaAsync(s, "PRB-AMPLIA", "PRB-4000-X", "PRB4000X", "original");

        var sinCriterio = await e.ObtenerAsync("/api/v1/aut/busqueda", s.Admin);
        var vacia = await e.ObtenerAsync("/api/v1/aut/busqueda?q=ZZZ9999", s.Admin);
        var prefijo = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB40", s.Admin);
        var ampliaCorta = await e.ObtenerAsync("/api/v1/aut/busqueda?q=400&amplia=true", s.Admin);
        var amplia = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB400&amplia=true", s.Admin);
        var sinPermiso = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB4000X", await e.AdminAutAsync("sin", "aut.catalogo.importar"));

        sinCriterio.Es(HttpStatusCode.UnprocessableEntity, "aut.busqueda.sin_criterio");
        Assert.Empty(Codigos(vacia.Cuerpo));
        Assert.Equal(["navegarPorVehiculo", "busquedaAmplia"], vacia.Cuerpo.GetProperty("sugerencias").EnumerateArray().Select(x => x.GetProperty("tipo").GetString()!));
        Assert.Empty(Codigos(prefijo.Cuerpo));
        Assert.Empty(Codigos(ampliaCorta.Cuerpo));
        Assert.Equal(["PRB-AMPLIA"], Codigos(amplia.Cuerpo));
        sinPermiso.Es(HttpStatusCode.Forbidden);
    }

    [Fact(Timeout = 180_000)]
    public async Task La_ficha_trae_partes_alternos_aplicaciones_alternativas_y_sustituto_vigente_con_la_direccion_de_BR_AUT_004()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var (vieja, parteVieja) = await PiezaAsync(s, "PRB-VIEJA", "PRB-0010", "PRB0010", "original");
        var (nueva, _) = await PiezaAsync(s, "PRB-NUEVA", "PRB-0011", "PRB0011", "original");
        var (equivalente, _) = await PiezaAsync(s, "PRB-EQ", "PRB-0012", "PRB0012", "equivalente");
        (await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", s.Admin, new { numeroOrigen = "PRB-0010", numeroDestino = "PRB-0011", tipo = "sustitucion", fuente = "Fuente de prueba" })).Es(HttpStatusCode.Created);
        (await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", s.Admin, new { numeroOrigen = "PRB-0012", numeroDestino = "PRB-0010", tipo = "equivalente", fuente = "Fuente de prueba" })).Es(HttpStatusCode.Created);
        (await e.PublicarAsync("/api/v1/aut/numeros-alternos", s.Admin, new { conceptoId = vieja, numero = "ALT-1" })).Es(HttpStatusCode.Created);
        _ = await e.AplicacionDirectaAsync(parteVieja, s.Configuracion, s.Tipo, Empresa);

        var ficha = await e.ObtenerAsync($"/api/v1/aut/partes/{vieja}/ficha?configuracionId={s.Configuracion}", s.Admin);
        var fichaNueva = await e.ObtenerAsync($"/api/v1/aut/partes/{nueva}/ficha", s.Admin);
        var sinVinculo = (await e.ConceptoAsync(s.Admin, s.Unidad, "PRB-SOLO")).Propiedad("id");
        var fichaSola = await e.ObtenerAsync($"/api/v1/aut/partes/{sinVinculo}/ficha", s.Admin);
        var inexistente = await e.ObtenerAsync($"/api/v1/aut/partes/{Guid.NewGuid()}/ficha", s.Admin);
        var configInexistente = await e.ObtenerAsync($"/api/v1/aut/partes/{vieja}/ficha?configuracionId={Guid.NewGuid()}", s.Admin);

        ficha.Es(HttpStatusCode.OK);
        Assert.Equal(["accion", "alternativas", "aplicaciones", "compatibilidad", "concepto", "numerosAlternos", "partes", "sustitutoVigente"], ficha.Cuerpo.Claves());
        Assert.Equal(["codigo", "estado", "id", "nombre"], ficha.Cuerpo.GetProperty("concepto").Claves());
        Assert.Equal(["descripcion", "numero", "parteReferenciaId", "tipoOpcion", "tipoParte"], ficha.Cuerpo.GetProperty("partes")[0].Claves());
        Assert.Equal("ALT-1", ficha.Cuerpo.GetProperty("numerosAlternos")[0].GetProperty("numero").GetString());
        Assert.Equal(1, ficha.Cuerpo.GetProperty("aplicaciones").GetProperty("total").GetInt32());
        var aplicacion = ficha.Cuerpo.GetProperty("aplicaciones").GetProperty("datos")[0];
        Assert.Equal(["configuracion", "fuente", "id", "lado", "nota", "posicion", "revisada"], aplicacion.Claves());
        Assert.Equal(["anio", "marca", "modelo", "motor", "region"], aplicacion.GetProperty("configuracion").Claves());
        Assert.Equal("verificar", ficha.Cuerpo.GetProperty("compatibilidad").GetProperty("estado").GetString());
        Assert.Equal("PRB-NUEVA", ficha.Cuerpo.GetProperty("sustitutoVigente").GetProperty("codigo").GetString());
        var alternativas = ficha.Cuerpo.GetProperty("alternativas").EnumerateArray().ToDictionary(a => a.GetProperty("codigo").GetString()!, a => a.GetProperty("relacion").GetString()!);
        Assert.Equal("sustituye", alternativas["PRB-NUEVA"]);
        Assert.Equal("equivalente", alternativas["PRB-EQ"]);
        Assert.Equal(["codigo", "conceptoId", "nombre", "relacion", "tipoOpcion"], ficha.Cuerpo.GetProperty("alternativas")[0].Claves());
        Assert.Equal("cotizar", ficha.Cuerpo.GetProperty("accion").GetString());
        // La nueva no ofrece a la vieja como sustituto: la sustitución solo va en un sentido.
        Assert.DoesNotContain(fichaNueva.Cuerpo.GetProperty("alternativas").EnumerateArray(), a => a.GetProperty("relacion").GetString() == "sustituye");
        Assert.False(fichaNueva.Cuerpo.TryGetProperty("sustitutoVigente", out _));
        Assert.Equal(0, fichaSola.Cuerpo.GetProperty("aplicaciones").GetProperty("total").GetInt32());
        Assert.Empty(fichaSola.Cuerpo.GetProperty("partes").EnumerateArray());
        inexistente.Es(HttpStatusCode.NotFound, "core.no_existe");
        configInexistente.Es(HttpStatusCode.NotFound, "core.no_existe");
        Assert.NotEqual(Guid.Empty, Guid.Parse(equivalente));
    }

    [Fact(Timeout = 180_000)]
    public async Task La_busqueda_general_de_CAT_encuentra_por_numero_alterno_y_nombra_la_fuente_sin_que_CAT_conozca_a_AUT()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var (concepto, _) = await PiezaAsync(s, "PRB-GEN", "PRB-0500", "PRB0500", "original");
        (await e.PublicarAsync("/api/v1/aut/numeros-alternos", s.Admin, new { conceptoId = concepto, numero = "ALT 77" })).Es(HttpStatusCode.Created);

        var porAlterno = await e.ObtenerAsync("/api/v1/cat/conceptos?q=alt-77", s.Admin);
        var porParte = await e.ObtenerAsync("/api/v1/cat/conceptos?q=prb%200500", s.Admin);

        porAlterno.Es(HttpStatusCode.OK);
        Assert.Equal("PRB-GEN", porAlterno.Cuerpo.GetProperty("datos")[0].GetProperty("codigo").GetString());
        Assert.Equal("numeroAlterno", porAlterno.Cuerpo.GetProperty("datos")[0].GetProperty("coincidencia").GetString());
        Assert.Equal("parteReferencia", porParte.Cuerpo.GetProperty("datos")[0].GetProperty("coincidencia").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_AUT_002_con_texto_y_vehiculo_sin_motor_se_avisa_que_falta_el_motor()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var concepto = (await e.ConceptoAsync(s.Admin, s.Unidad, "PRB-MOT")).Propiedad("id");
        var parte = await e.ParteAsync("PRB-0600", "PRB0600", s.TipoMotor);
        (await e.PublicarAsync("/api/v1/aut/vinculos", s.Admin, new { conceptoId = concepto, parteReferenciaId = parte, tipoOpcion = "original" })).Es(HttpStatusCode.Created);
        // Solo aplica a la configuración con motor.
        _ = await e.AplicacionDirectaAsync(parte, s.Configuracion, s.TipoMotor, Empresa);

        var sinMotor = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=PRB0600&configuracionId={s.ConfiguracionSinMotor}", s.Admin);
        var porVehiculo = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.ConfiguracionSinMotor}/partes", s.Admin);
        var conMotor = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=PRB0600&configuracionId={s.Configuracion}", s.Admin);
        var sinVehiculo = await e.ObtenerAsync("/api/v1/aut/busqueda?q=PRB0600", s.Admin);

        sinMotor.Es(HttpStatusCode.OK);
        Assert.Equal("sinAplicacion", Dato(sinMotor.Cuerpo, "PRB-MOT").GetProperty("compatibilidad").GetString());
        foreach (var r in new[] { sinMotor, porVehiculo })
        {
            var aviso = Assert.Single(r.Cuerpo.GetProperty("avisos").EnumerateArray());
            Assert.Equal("aut.motor_requerido", aviso.GetProperty("codigo").GetString());
            Assert.Equal(s.TipoMotor.ToString(), Assert.Single(aviso.GetProperty("tipoParteIds").EnumerateArray()).GetString());
        }

        Assert.Empty(conMotor.Cuerpo.GetProperty("avisos").EnumerateArray());
        Assert.Empty(sinVehiculo.Cuerpo.GetProperty("avisos").EnumerateArray());
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_127_un_concepto_inactivo_no_se_ofrece_como_sustituto_ni_en_la_busqueda_ni_en_la_ficha()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        // Sustitución por referencia cruzada (A → B) y por el estado del concepto en CAT (C → D); B y D quedan inactivos.
        var (a, _) = await PiezaAsync(s, "PRB-A", "PRB-0700", "PRB0700", "original");
        var (b, _) = await PiezaAsync(s, "PRB-B", "PRB-0701", "PRB0701", "original");
        var (c, _) = await PiezaAsync(s, "PRB-C", "PRB-0710", "PRB0710", "original");
        var (d, _) = await PiezaAsync(s, "PRB-D", "PRB-0711", "PRB0711", "original");
        (await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", s.Admin, new { numeroOrigen = "PRB-0700", numeroDestino = "PRB-0701", tipo = "sustitucion", fuente = "Fuente de prueba" })).Es(HttpStatusCode.Created);
        (await e.ReemplazarAsync($"/api/v1/cat/conceptos/{c}", s.Admin, new { estado = "sustituido", sustitutoId = d, version = 1 })).Es(HttpStatusCode.OK);
        (await e.PublicarAsync($"/api/v1/cat/conceptos/{b}/desactivar", s.Admin, new { motivo = "Concepto de prueba retirado", version = 1 })).Es(HttpStatusCode.OK);
        (await e.PublicarAsync($"/api/v1/cat/conceptos/{d}/desactivar", s.Admin, new { motivo = "Concepto de prueba retirado", version = 1 })).Es(HttpStatusCode.OK);

        foreach (var (id, codigo, numero) in new[] { (a, "PRB-A", "PRB0700"), (c, "PRB-C", "PRB0710") })
        {
            var busqueda = await e.ObtenerAsync($"/api/v1/aut/busqueda?q={numero}", s.Admin);
            var ficha = await e.ObtenerAsync($"/api/v1/aut/partes/{id}/ficha", s.Admin);

            Assert.Equal([codigo], Codigos(busqueda.Cuerpo));
            Assert.False(Dato(busqueda.Cuerpo, codigo).TryGetProperty("sustituto", out _), busqueda.Texto);
            ficha.Es(HttpStatusCode.OK);
            Assert.False(ficha.Cuerpo.TryGetProperty("sustitutoVigente", out _), ficha.Texto);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_AUT_003_con_regla_de_ceros_la_ficha_halla_las_referencias_escritas_con_los_ceros()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        await e.EjecutarAsync($"INSERT INTO aut_regla_normalizacion (id, empresa_id, marca_parte, tipo_regla, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{Empresa}'), 'Marca ceros', 'quitarCerosIzquierda', UTC_TIMESTAMP(3))");
        var concepto = (await e.ConceptoAsync(s.Admin, s.Unidad, "PRB-CEROS")).Propiedad("id");
        var parte = await e.ParteAsync("00123", "123", s.Tipo, marca: "Marca ceros");
        (await e.PublicarAsync("/api/v1/aut/vinculos", s.Admin, new { conceptoId = concepto, parteReferenciaId = parte, tipoOpcion = "original" })).Es(HttpStatusCode.Created);
        _ = await PiezaAsync(s, "PRB-ALTERNATIVA", "PRB-0800", "PRB0800", "equivalente");
        (await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", s.Admin, new { numeroOrigen = "00123", numeroDestino = "PRB-0800", tipo = "sustitucion", fuente = "Fuente de prueba" })).Es(HttpStatusCode.Created);

        var ficha = await e.ObtenerAsync($"/api/v1/aut/partes/{concepto}/ficha", s.Admin);

        ficha.Es(HttpStatusCode.OK);
        Assert.Equal("PRB-ALTERNATIVA", Assert.Single(ficha.Cuerpo.GetProperty("alternativas").EnumerateArray()).GetProperty("codigo").GetString());
        Assert.Equal("PRB-ALTERNATIVA", ficha.Cuerpo.GetProperty("sustitutoVigente").GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task H4_SPEC_AUT_001_5_1_por_texto_se_busca_en_nombre_y_descripcion_con_las_palabras_en_cualquier_orden()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var descrito = (await s.E.ConceptoAsync(s.Admin, s.Unidad, "TXT-1", nombre: "Pieza ficticia alfa")).Propiedad("id")!;
        _ = await s.E.ConceptoAsync(s.Admin, s.Unidad, "TXT-2", nombre: "Soporte inventado trasero");
        (await s.E.ReemplazarAsync($"/api/v1/cat/conceptos/{descrito}", s.Admin, new { descripcion = "Para ensayo con palabra zarzamora", version = 1 })).Es(HttpStatusCode.OK);

        var porDescripcion = await e.ObtenerAsync("/api/v1/aut/busqueda?q=zarzamora", s.Admin);
        var otroOrden = await e.ObtenerAsync("/api/v1/aut/busqueda?q=trasero%20soporte", s.Admin);
        var porCodigoParcial = await e.ObtenerAsync("/api/v1/aut/busqueda?q=XT-2", s.Admin);

        Assert.Equal(["TXT-1"], Codigos(porDescripcion.Cuerpo));
        Assert.Equal("texto", Dato(porDescripcion.Cuerpo, "TXT-1").GetProperty("coincidencia").GetString());
        Assert.Equal(["TXT-2"], Codigos(otroOrden.Cuerpo));
        Assert.Equal(["TXT-2"], Codigos(porCodigoParcial.Cuerpo));
    }
}

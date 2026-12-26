using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Sincronizacion;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Ventas.Aplicacion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-527 (SPEC-SYN-002 §5, §7.2 y §8.5; BR-CORE-001, BR-VEN-004, BR-VEN-007): la sección de VEN de la versión de ámbito «empresa», con las reglas de descuento.
/// Un central (base A) exporta y una sucursal (base B) valida y activa; con el enlace vigente, la sucursal ya no las escribe. Literales propios (L4), decimales
/// distintivos (L42), el reloj del escenario (L25) y datos 100 % ficticios.
/// </summary>
public sealed class SincronizacionDeDescuentosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string E1 = EscenarioDeSesion.EmpresaId.ToString();
    private static readonly string E2 = EscenarioDeSesion.OtraEmpresaId.ToString();
    private const string R1 = "00000000-0000-7000-8000-000052700001";
    private const string R2 = "00000000-0000-7000-8000-000052700002";
    private const string R3 = "00000000-0000-7000-8000-000052700003";
    private const string RAjena = "00000000-0000-7000-8000-000052700009";
    private const string Concepto = "00000000-0000-7000-8000-000052710001";
    private const string Categoria = "00000000-0000-7000-8000-000052720001";

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static string Fila(string id, string empresa, string tipo, string nombre, string concepto, string categoria, string minima, string porcentaje, string desde, string hasta, int activa) =>
        $"({Id(id)}, {Id(empresa)}, '{tipo}', '{nombre}', {concepto}, {categoria}, {minima}, {porcentaje}, '{desde}', {hasta}, {activa}, '2026-01-01 00:00:00.000')";

    /// <summary>
    /// El concepto real que las reglas de producto referencian con llave (NFR-INT-04). Solo este insert evita las llaves propias de <c>cat_concepto</c> (unidad de
    /// medida y sucursal de alta), como ya lo hacen otras pruebas de main (<c>TipoConceptoPruebas</c>, <c>SincronizacionDePrecioDeSucursalPruebas</c>); la llave
    /// <c>ven_regla_descuento.concepto_id</c> sí se comprueba.
    /// </summary>
    private static Task ConceptoAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync($"SET foreign_key_checks = 0; INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, creado_en, alta_sucursal_id) VALUES ({Id(Concepto)}, {Id(E1)}, 'producto', 'ZZ826', 'Concepto ficticio', UUID_TO_BIN(UUID()), 1, NOW(3), UUID_TO_BIN(UUID())); SET foreign_key_checks = 1");

    /// <summary>Las reglas del central: una de volumen, una de producto, una de categoría cerrada e inactiva, y una de otra empresa.</summary>
    private static string ReglasDelCentral() =>
        "INSERT INTO ven_regla_descuento (id, empresa_id, tipo, nombre, concepto_id, categoria_id, cantidad_minima, porcentaje, vigente_desde, vigente_hasta, activa, creado_en) VALUES "
        + string.Join(", ",
            Fila(R2, E1, "producto", "Producto «ficticio»", Id(Concepto), "NULL", "NULL", "12.6875", "2026-11-01 06:00:00.000", "NULL", 1),
            Fila(R1, E1, "volumen", "Por caja ficticia", "NULL", "NULL", "3.0625", "7.3125", "2026-10-15 06:00:00.125", "NULL", 1),
            Fila(R3, E1, "categoria", "Categoría ficticia", "NULL", Id(Categoria), "NULL", "4.4375", "2026-01-01 06:00:00.000", "'2026-06-30 05:59:59.999'", 0),
            Fila(RAjena, E2, "promocion", "Solo-de-la-otra", "NULL", "NULL", "NULL", "41.9375", "2026-01-01 06:00:00.000", "NULL", 1));

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Task<T> SeccionAsync<T>(EscenarioDeSesion e, Func<SeccionDeVersionDeDescuentos, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeDescuentos>().Single()));

    private static Task<BloqueDeVersion> ExportarAsync(EscenarioDeSesion e) => SeccionAsync(e, x => x.ExportarAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));

    private static Task<IReadOnlyList<string>> ValidarAsync(EscenarioDeSesion e, BloqueDeVersion b) => SeccionAsync(e, x => x.ValidarAsync(b, CancellationToken.None));

    private static Task ActivarAsync(EscenarioDeSesion e, BloqueDeVersion bloque) =>
        e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var seccion = s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeDescuentos>().Single();
            _ = await operacion.EjecutarAsync(async ct =>
            {
                await seccion.ActivarAsync(bloque, ct);
                return Resultado.Correcto();
            }, CancellationToken.None);
            return 0;
        });

    private static BloqueDeVersion Cambiado(BloqueDeVersion b, Action<JsonObject> cambio)
    {
        var raiz = JsonNode.Parse(b.Contenido)!.AsObject();
        cambio(raiz);
        return new BloqueDeVersion(b.Ambito, raiz.ToJsonString());
    }

    private static JsonObject Regla(JsonObject raiz, string id) => raiz["reglasDescuento"]!.AsArray().Select(n => n!.AsObject()).Single(r => (string?)r["id"] == id);

    [Fact(Timeout = 180_000)]
    public async Task AC_SYN_VEN_01_el_central_exporta_las_reglas_de_su_empresa_en_forma_canonica()
    {
        using var a = await EscenarioAsync();
        await ConceptoAsync(a);
        await a.EjecutarAsync(ReglasDelCentral());

        var bloque = await ExportarAsync(a);

        Assert.Equal("empresa", bloque.Ambito);
        Assert.Equal(bloque.Contenido, (await ExportarAsync(a)).Contenido);
        Assert.Equal(
            "{\"formato\":1,\"seccion\":\"ven\",\"empresaId\":\"" + E1 + "\",\"reglasDescuento\":["
            + "{\"id\":\"" + R1 + "\",\"empresaId\":\"" + E1 + "\",\"tipo\":\"volumen\",\"nombre\":\"Por caja ficticia\",\"conceptoId\":null,\"categoriaId\":null,"
            + "\"cantidadMinima\":3.0625,\"porcentaje\":7.3125,\"vigenteDesde\":\"2026-10-15T06:00:00.125\",\"vigenteHasta\":null,\"activa\":true},"
            + "{\"id\":\"" + R2 + "\",\"empresaId\":\"" + E1 + "\",\"tipo\":\"producto\",\"nombre\":\"Producto «ficticio»\",\"conceptoId\":\"" + Concepto + "\",\"categoriaId\":null,"
            + "\"cantidadMinima\":null,\"porcentaje\":12.6875,\"vigenteDesde\":\"2026-11-01T06:00:00.000\",\"vigenteHasta\":null,\"activa\":true},"
            + "{\"id\":\"" + R3 + "\",\"empresaId\":\"" + E1 + "\",\"tipo\":\"categoria\",\"nombre\":\"Categoría ficticia\",\"conceptoId\":null,\"categoriaId\":\"" + Categoria + "\","
            + "\"cantidadMinima\":null,\"porcentaje\":4.4375,\"vigenteDesde\":\"2026-01-01T06:00:00.000\",\"vigenteHasta\":\"2026-06-30T05:59:59.999\",\"activa\":false}]}",
            bloque.Contenido);
        Assert.DoesNotContain(RAjena, bloque.Contenido, StringComparison.Ordinal);
        Assert.DoesNotContain("41.9375", bloque.Contenido, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_VEN_02_la_sucursal_activa_solo_lo_distinto_y_repetir_no_cambia_nada()
    {
        using var a = await EscenarioAsync();
        using var b = await EscenarioAsync();
        await ConceptoAsync(b);
        await ConceptoAsync(a);
        await a.EjecutarAsync(ReglasDelCentral());
        var bloque = await ExportarAsync(a);

        Assert.Empty(await ValidarAsync(b, bloque));
        await ActivarAsync(b, bloque);
        Assert.Equal(bloque.Contenido, (await ExportarAsync(b)).Contenido);
        Assert.Equal(3, await b.ContarAsync("ven_regla_descuento", "version = 1"));

        // Repetir el mismo bloque no toca nada (§8.5 punto 3, idempotencia).
        await ActivarAsync(b, bloque);
        Assert.Equal(3, await b.ContarAsync("ven_regla_descuento", "version = 1 AND actualizado_en IS NULL"));

        // El central cambia una regla: solo esa sube de versión, con la hora del reloj de la sucursal.
        await a.EjecutarAsync($"UPDATE ven_regla_descuento SET porcentaje = 9.8125, activa = 0 WHERE id = {Id(R1)}");
        var segundo = await ExportarAsync(a);
        Assert.Empty(await ValidarAsync(b, segundo));
        await ActivarAsync(b, segundo);
        Assert.Equal(segundo.Contenido, (await ExportarAsync(b)).Contenido);
        var hora = b.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(1, await b.ContarAsync("ven_regla_descuento", $"id = {Id(R1)} AND version = 2 AND porcentaje = 9.8125 AND activa = 0 AND actualizado_en = '{hora}'"));
        Assert.Equal(2, await b.ContarAsync("ven_regla_descuento", "version = 1"));

        // Una regla que la sucursal tenía y el central ya no trae no se borra (se desactivan, SPEC-VEN-001 §6.1).
        var sinR3 = Cambiado(segundo, r => r["reglasDescuento"]!.AsArray().Remove(Regla(r, R3)));
        await ActivarAsync(b, sinR3);
        Assert.Equal(1, await b.ContarAsync("ven_regla_descuento", $"id = {Id(R3)}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_la_validacion_rechaza_otra_empresa_y_lo_que_la_tabla_no_admite_y_activar_no_escribe()
    {
        using var a = await EscenarioAsync();
        using var b = await EscenarioAsync();
        await ConceptoAsync(a);
        await a.EjecutarAsync(ReglasDelCentral());
        var bloque = await ExportarAsync(a);

        var ajena = Cambiado(bloque, r => Regla(r, R1)["empresaId"] = E2);
        Assert.Contains($"ven.version.otra_empresa: {R1}", await ValidarAsync(b, ajena));

        // Un id que en la sucursal es de otra empresa no se toca aunque el bloque lo traiga con la empresa propia.
        await ConceptoAsync(b);
        await b.EjecutarAsync(ReglasDelCentral().Replace(Id(R1), Id("00000000-0000-7000-8000-0000527000aa"), StringComparison.Ordinal)
            .Replace(Id(R2), Id("00000000-0000-7000-8000-0000527000bb"), StringComparison.Ordinal).Replace(Id(R3), Id("00000000-0000-7000-8000-0000527000cc"), StringComparison.Ordinal));
        var conAjena = Cambiado(bloque, r => r["reglasDescuento"]!.AsArray().Add(JsonNode.Parse(Regla(r, R1).ToJsonString().Replace(R1, RAjena, StringComparison.Ordinal))));
        Assert.Contains($"ven.version.otra_empresa: {RAjena}", await ValidarAsync(b, conAjena));

        var repetida = Cambiado(bloque, r => r["reglasDescuento"]!.AsArray().Add(JsonNode.Parse(Regla(r, R2).ToJsonString())));
        Assert.Contains($"ven.version.id_repetido: {R2}", await ValidarAsync(b, repetida));

        (string Campo, Action<JsonObject> Cambio)[] malas =
        [
            ("tipo", r => Regla(r, R1)["tipo"] = "cliente"),
            ("nombre", r => Regla(r, R1)["nombre"] = "   "),
            ("porcentaje", r => Regla(r, R1)["porcentaje"] = 0m),
            ("porcentaje", r => Regla(r, R1)["porcentaje"] = 100.00005m),
            ("porcentaje", r => Regla(r, R1)["porcentaje"] = 7.31255m),
            ("vigenteHasta", r => Regla(r, R1)["vigenteHasta"] = "2026-10-15T06:00:00.124"),
            ("cantidadMinima", r => Regla(r, R2)["cantidadMinima"] = 2.5625m),
            ("cantidadMinima", r => Regla(r, R1)["cantidadMinima"] = null),
            ("alcance", r => Regla(r, R2)["categoriaId"] = Categoria),
            ("alcance", r => Regla(r, R3)["categoriaId"] = null),
        ];
        foreach (var (campo, cambio) in malas)
        {
            var motivos = await ValidarAsync(b, Cambiado(bloque, cambio));
            Assert.True(motivos.Any(m => m.StartsWith("ven.version.regla_no_valida:", StringComparison.Ordinal) && m.EndsWith(" " + campo, StringComparison.Ordinal)), campo + ": " + string.Join(" | ", motivos));
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => ActivarAsync(b, Cambiado(bloque, cambio)));
            Assert.StartsWith("ven.version.", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(["ven.version.formato_no_soportado"], await ValidarAsync(b, Cambiado(bloque, r => r["formato"] = 2)));
        Assert.StartsWith("ven.version.formato_invalido", (await ValidarAsync(b, Cambiado(bloque, r => r.Remove("reglasDescuento"))))[0], StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ActivarAsync(b, ajena));

        // Nada de lo rechazado se escribió: solo están las cuatro que se sembraron en la sucursal.
        Assert.Equal(0, await b.ContarAsync("ven_regla_descuento", $"id IN ({Id(R1)}, {Id(R2)}, {Id(R3)})"));
        Assert.Equal(4, await b.ContarAsync("ven_regla_descuento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_004_BR_VEN_007_la_version_solo_cambia_las_ventas_nuevas_y_el_descuento_no_se_suma()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "VER-1", 200m, existencia: 20m);
        var alta = await e.PublicarAsync("/api/v1/ven/reglas-descuento", t.Admin, new { tipo = "producto", nombre = "Del producto", conceptoId = producto, porcentaje = 12m, vigenteDesde = "2026-11-01T00:00:00Z" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var regla = alta.Propiedad("id")!;
        var venta = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)], 176m);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);

        // Llega del central una versión: la regla sube a 15.375 % y nace una promoción de 9.8125 % para el mismo producto.
        var promocion = "00000000-0000-7000-8000-000052730001";
        var bloque = Cambiado(await ExportarAsync(e), r =>
        {
            Regla(r, regla)["porcentaje"] = JsonValue.Create(15.375m);
            var nueva = JsonNode.Parse(Regla(r, regla).ToJsonString())!.AsObject();
            nueva["id"] = promocion;
            nueva["tipo"] = "promocion";
            nueva["nombre"] = "Promoción del central";
            nueva["porcentaje"] = JsonValue.Create(9.8125m);
            r["reglasDescuento"]!.AsArray().Add(nueva);
        });
        Assert.Empty(await ValidarAsync(e, bloque));
        await ActivarAsync(e, bloque);

        // Lo vendido conserva su copia (BR-VEN-007)…
        var vendida = await e.ObtenerAsync($"/api/v1/ven/documentos/{venta.Propiedad("id")}", t.Admin);
        Assert.Equal(176m, vendida.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal(12m, vendida.Cuerpo.GetProperty("lineas")[0].GetProperty("descuento").GetProperty("porcentaje").GetDecimal());

        // …y la venta nueva toma la regla nueva: un solo descuento, el mayor, sin sumar la promoción (BR-VEN-004).
        var linea = (await e.CalcularAsync(t.Admin, [new(producto, 1m)])).Cuerpo.GetProperty("lineas")[0];
        Assert.Equal(("producto", 15.375m, 169.25m), (
            linea.GetProperty("descuento").GetProperty("tipo").GetString(), linea.GetProperty("descuento").GetProperty("porcentaje").GetDecimal(), linea.GetProperty("importe").GetDecimal()));
        Assert.Contains(linea.GetProperty("descuentos").EnumerateArray(), d => d.GetProperty("tipo").GetString() == "promocion" && !d.GetProperty("aplicado").GetBoolean());
    }

    [Fact(Timeout = 240_000)]
    public async Task SYN_002_5_con_el_central_activo_las_reglas_no_se_escriben_en_la_sucursal_y_se_leen()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin-527", "cat.precio.administrar");
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var cuerpo = new { tipo = "volumen", nombre = "Antes del enlace", cantidadMinima = 6.0625m, porcentaje = 5.1875m, vigenteDesde = "2026-11-01T00:00:00Z" };
        var antes = await e.PublicarAsync("/api/v1/ven/reglas-descuento", admin, cuerpo);
        Assert.True(antes.Estado == HttpStatusCode.Created, antes.Texto);
        var id = antes.Propiedad("id")!;

        await e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{E1}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'nueva', UNHEX(SHA2('prueba-527', 256)), 1, 'enlazado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        var bitacora = await e.ContarAsync("core_bitacora");

        var alta = await e.PublicarAsync("/api/v1/ven/reglas-descuento", admin, cuerpo with { nombre = "Después del enlace" });
        var cambio = await e.ReemplazarAsync($"/api/v1/ven/reglas-descuento/{id}", admin, new { porcentaje = 6.4375m, version = 1 });
        foreach (var r in new[] { alta, cambio })
        {
            Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == "syn.dato.lo_administra_el_central", r.Texto);
        }

        var sinPermiso = await e.ReemplazarAsync($"/api/v1/ven/reglas-descuento/{id}", sinPermisos, new { porcentaje = 6.4375m, version = 1 });
        Assert.True(sinPermiso.Estado == HttpStatusCode.Forbidden, sinPermiso.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento"));
        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento", "porcentaje = 5.1875 AND version = 1"));
        Assert.Equal(bitacora, await e.ContarAsync("core_bitacora"));
        var lectura = await e.ObtenerAsync($"/api/v1/ven/reglas-descuento/{id}", admin);
        Assert.True(lectura.Estado == HttpStatusCode.OK, lectura.Texto);

        // La versión sí la escribe: es el camino del central.
        var bloque = Cambiado(await ExportarAsync(e), r => Regla(r, id)["porcentaje"] = JsonValue.Create(6.4375m));
        await ActivarAsync(e, bloque);
        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento", "porcentaje = 6.4375 AND version = 2"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_5_el_409_de_escritura_cerrada_no_queda_bajo_la_clave_y_sin_enlace_el_reenvio_se_ejecuta()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin-527k", [.. EscenarioCatalogo.TodosLosPermisos.Append("cat.precio.administrar").Distinct()]);
        var cuerpo = new { tipo = "volumen", nombre = "Con clave", cantidadMinima = 8.0625m, porcentaje = 3.6875m, vigenteDesde = "2026-11-01T00:00:00Z" };
        var id = (await e.PublicarAsync("/api/v1/ven/reglas-descuento", admin, cuerpo)).Propiedad("id")!;
        Task<long> GuardadasAsync(string clave) => e.ContarAsync("core_idempotencia", $"clave = '{clave}'");

        // Otro 4xx sí queda guardado bajo la clave, como antes.
        var mala = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/ven/reglas-descuento", admin, cuerpo with { porcentaje = 0m }, "clave-527-mala");
        Assert.True(mala.Estado == HttpStatusCode.UnprocessableEntity, mala.Texto);
        Assert.Equal(1, await GuardadasAsync("clave-527-mala"));

        await e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{E1}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'nueva', UNHEX(SHA2('prueba-527k', 256)), 1, 'enlazado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        (HttpMethod Metodo, string Ruta, object Cuerpo, string Clave, HttpStatusCode Despues)[] envios =
        [
            (HttpMethod.Post, "/api/v1/ven/reglas-descuento", cuerpo with { nombre = "Alta con clave" }, "clave-527-alta", HttpStatusCode.Created),
            (HttpMethod.Put, $"/api/v1/ven/reglas-descuento/{id}", new { porcentaje = 4.8125m, version = 1 }, "clave-527-cambio", HttpStatusCode.OK),
            (HttpMethod.Post, "/api/v1/cat/categorias", new { clave = "K527", nombre = "Categoría con clave" }, "clave-527-cat", HttpStatusCode.Created),
        ];
        foreach (var (metodo, ruta, c, clave, _) in envios)
        {
            var r = await e.ConClaveAsync(metodo, ruta, admin, c, clave);
            Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == "syn.dato.lo_administra_el_central", ruta + ": " + r.Texto);
            Assert.Equal(0, await GuardadasAsync(clave));
        }

        // Sin enlace, el mismo reenvío con la misma clave se ejecuta.
        await e.EjecutarAsync("DELETE FROM syn_enlace");
        foreach (var (metodo, ruta, c, clave, despues) in envios)
        {
            var r = await e.ConClaveAsync(metodo, ruta, admin, c, clave);
            Assert.True(r.Estado == despues, ruta + ": " + r.Texto);
            Assert.Equal(1, await GuardadasAsync(clave));
        }

        Assert.Equal(1, await e.ContarAsync("ven_regla_descuento", "porcentaje = 4.8125 AND version = 2"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_VEN_06_cada_seccion_ignora_el_bloque_de_la_otra_y_el_central_la_registra_despues_de_cat()
    {
        using var a = await EscenarioAsync();
        await ConceptoAsync(a);
        await a.EjecutarAsync(ReglasDelCentral());
        var deVen = await ExportarAsync(a);
        var deCat = await a.EnOperacionAsync(s => s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single().ExportarAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));

        Assert.Empty(await ValidarAsync(a, deCat));
        Assert.Empty(await a.EnOperacionAsync(s => s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCore>().Single().ValidarAsync(deVen, CancellationToken.None)));
        Assert.Empty(await a.EnOperacionAsync(s => s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single().ValidarAsync(deVen, CancellationToken.None)));

        // En la sucursal y en el central, VEN va después de CORE y CAT (una regla nunca llega antes que su producto).
        string[] orden = ["SeccionDeVersionDeCore", "SeccionDeVersionDeCatalogo", "SeccionDeVersionDeDescuentos"];
        Assert.Equal(orden, await a.EnOperacionAsync(s => Task.FromResult(s.GetServices<ISeccionDeVersion>().Select(x => x.GetType().Name).ToArray())));
        await using var central = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var alcance = central.Servicios.CreateAsyncScope();
        Assert.Equal(orden, alcance.ServiceProvider.GetServices<ISeccionDeVersion>().Select(x => x.GetType().Name).ToArray());
    }
}

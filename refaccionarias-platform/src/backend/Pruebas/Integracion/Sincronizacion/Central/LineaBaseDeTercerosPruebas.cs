using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Terceros.Aplicacion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-657 (SPEC-SYN-002 §7.2, §8.6 pasos 3 a 5 y §8.10; BR-CORE-001): línea base y totales de TER. La sucursal (base B) exporta y el central (base A) carga. TER es de la empresa:
/// viaja todo lo de la empresa E1 y nada de E2. Literales propios (L4); datos 100 % ficticios.
/// </summary>
public sealed class LineaBaseDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string O1 = "00000000-0000-7000-8000-000657000001";
    private const string E1 = "00000000-0000-7000-8000-000657000002";
    private const string E2 = "00000000-0000-7000-8000-000657000003";
    private const string S1 = "00000000-0000-7000-8000-000657000004";
    private const string U1 = "00000000-0000-7000-8000-000657000005";
    private const string S2 = "00000000-0000-7000-8000-000657000006";
    private const string C = "'2026-03-10 18:00:00.000'";

    private static readonly ContextoDeCarga Contexto = new(Guid.Parse(O1), Guid.Parse(E1), Guid.Parse(S1));

    private static readonly string[] Tablas =
    [
        "ter_clasificacion", "ter_tercero", "ter_tercero_rol", "ter_contacto", "ter_direccion", "ter_condicion_cliente", "ter_condicion_proveedor", "ter_tipo_unidad", "ter_unidad",
        "ter_unidad_propietario",
    ];

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static string G(int n) => $"00000000-0000-7000-8000-000657{n:x6}";

    private static string N(int n) => Id(G(n));

    private static List<string> Nucleo() =>
    [
        $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia TER', 1, {C})",
        "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
            + $"({Id(E1)}, {Id(O1)}, 'Empresa Ficticia TER', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {C}), ({Id(E2)}, {Id(O1)}, 'Otra Ficticia TER', 'BBB010101BBB', 'MXN', 'America/Mexico_City', 1, 1, {C})",
        $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(S1)}, {Id(E1)}, 'LT1', 'Sucursal ficticia TER', {C}), ({Id(S2)}, {Id(E1)}, 'LT2', 'Otra sucursal ficticia TER', {C})",
        $"INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) VALUES ({Id(U1)}, {Id(O1)}, 'ficticio.ter', 'Persona Ficticia', 'x', {C})",
    ];

    private static string Tercero(int n, string empresa, string nombre, string? fiscal, int? clasificacion) =>
        "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, identificador_fiscal, identificador_fiscal_clave, clasificacion_id, nombre_busqueda, creado_en, creado_por, version) VALUES "
        + $"({N(n)}, {Id(empresa)}, 'moral', '{nombre}', {(fiscal is null ? "NULL" : $"'{fiscal}'")}, {(fiscal is null ? "NULL" : $"'{fiscal}'")}, "
        + $"{(clasificacion is null ? "NULL" : N(clasificacion.Value))}, LOWER('{nombre}'), {C}, {Id(U1)}, 3)";

    /// <summary>Una fila o más de cada tabla de TER en E1 y algo de E2, que no debe viajar.</summary>
    private static List<string> TercerosDeLaEmpresa() =>
    [
        $"INSERT INTO ter_clasificacion (id, empresa_id, clave, nombre, creado_en, creado_por, version) VALUES ({N(0x101)}, {Id(E1)}, 'C657', 'Mayoreo ficticio', {C}, {Id(U1)}, 2), "
            + $"({N(0x102)}, {Id(E2)}, 'C657', 'De la otra', {C}, {Id(U1)}, 1)",
        Tercero(0x201, E1, "Transportes Ficticios", "TFI010101AB7", 0x101),
        Tercero(0x202, E1, "Beto Ficticio", null, null),
        Tercero(0x2ff, E2, "Tercero de la otra", null, 0x102),
        "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) VALUES "
            + $"({N(0x301)}, {Id(E1)}, {N(0x201)}, 'cliente', {C}, {C}), ({N(0x302)}, {Id(E1)}, {N(0x201)}, 'proveedor', {C}, {C}), ({N(0x303)}, {Id(E1)}, {N(0x202)}, 'cliente', {C}, {C}), "
            + $"({N(0x3ff)}, {Id(E2)}, {N(0x2ff)}, 'cliente', {C}, {C})",
        "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, correo, es_principal, consentimiento_comunicaciones, consentimiento_en, creado_en, version) VALUES "
            + $"({N(0x401)}, {Id(E1)}, {N(0x201)}, 'Contacto «ficticio»', '555-000-6571', 'c657@ejemplo.invalid', 1, 1, {C}, {C}, 2), "
            + $"({N(0x402)}, {Id(E1)}, {N(0x201)}, 'Otro contacto', NULL, NULL, 0, 0, NULL, {C}, 1)",
        "INSERT INTO ter_direccion (id, empresa_id, tercero_id, tipo, calle, codigo_postal, municipio, activo, creado_en) VALUES "
            + $"({N(0x501)}, {Id(E1)}, {N(0x201)}, 'fiscal', 'Calle Ficticia 1', '68000', 'Oaxaca', 1, {C})",
        "INSERT INTO ter_condicion_cliente (id, empresa_id, tercero_id, descuento_porcentaje, descuento_desde, descuento_hasta, descuento_tope, vendedor_id, exige_unidad, creado_en) VALUES "
            + $"({N(0x601)}, {Id(E1)}, {N(0x201)}, 5.2500, {C}, '2026-04-10 18:00:00.000', 15.0000, {Id(U1)}, 1, {C})",
        $"INSERT INTO ter_condicion_proveedor (id, empresa_id, tercero_id, condiciones_pago, plazo_entrega_dias, creado_en) VALUES ({N(0x701)}, {Id(E1)}, {N(0x201)}, '30 días', 7, {C})",
        $"INSERT INTO ter_tipo_unidad (id, empresa_id, clave, nombre, medida_uso, creado_en) VALUES ({N(0x801)}, {Id(E1)}, 'T657', 'Tipo ficticio', 'kilometros', {C})",
        "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, creado_en, version) VALUES "
            + $"({N(0x901)}, {Id(E1)}, {N(0x801)}, 'U-657', 'Unidad ficticia', 'kilometros', 12345.6789, {C}, 2)",
        "INSERT INTO ter_unidad_propietario (id, empresa_id, unidad_id, tercero_id, desde, hasta, motivo, creado_en) VALUES "
            + $"({N(0xa01)}, {Id(E1)}, {N(0x901)}, {N(0x201)}, {C}, '2026-03-11 18:00:00.000', 'Venta ficticia', {C}), ({N(0xa02)}, {Id(E1)}, {N(0x901)}, {N(0x202)}, '2026-03-11 18:00:00.000', NULL, NULL, {C})",
    ];

    private static async Task SqlAsync(EscenarioCore e, IEnumerable<string> sentencias)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var sql in sentencias)
        {
            _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        }
    }

    private async Task<EscenarioCore> BaseAsync(params IEnumerable<string>[] datos)
    {
        var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await SqlAsync(e, [.. Nucleo(), .. datos.SelectMany(d => d)]);
        return e;
    }

    private static Task<T> ConExportadorAsync<T>(EscenarioCore e, Func<IExportadorDeLineaBase, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeTerceros>().Single()));

    private static Task<List<BloqueDeLineaBase>> ExportarAsync(EscenarioCore e) =>
        ConExportadorAsync(e, async x =>
        {
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(Guid.Parse(E1), Guid.Parse(S1), CancellationToken.None))
            {
                bloques.Add(b);
            }

            return bloques;
        });

    private static Task<TotalesDeModulo> TotalesAsync(EscenarioCore e, DateOnly desde, DateOnly hasta) =>
        ConExportadorAsync(e, x => x.TotalesAsync(Guid.Parse(S1), desde, hasta, CancellationToken.None));

    /// <summary>Carga los bloques en UNA transacción, como el cierre de la línea base: si un bloque lanza, no queda nada.</summary>
    private static Task CargarAsync(EscenarioCore e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeTerceros>().Single();
            _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    foreach (var b in bloques)
                    {
                        await exportador.CargarAsync(b, contexto, ct);
                    }

                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return 0;
        });

    private static string TablaDe(BloqueDeLineaBase b) => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString()!;

    /// <summary>Todo lo de E1, fila por fila y con todas las columnas.</summary>
    private static async Task<List<string>> FotoAsync(EscenarioCore e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} WHERE empresa_id = {Id(E1)} ORDER BY id", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(tabla + "|" + string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }
        }

        return filas;
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_8_6_TER_01_la_linea_base_viaja_en_orden_de_carga_se_carga_igual_y_repetir_no_cambia_nada()
    {
        // 501 contactos: dos bloques.
        var muchos = "SET SESSION cte_max_recursion_depth = 5000; INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, creado_en) "
            + "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 499) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0006579', LPAD(HEX(i), 5, '0'))), {Id(E1)}, {N(0x202)}, CONCAT('Contacto ', i), {C} FROM n";
        using var sucursal = await BaseAsync(TercerosDeLaEmpresa(), [muchos]);
        using var central = await BaseAsync();

        var bloques = await ExportarAsync(sucursal);

        Assert.Equal(Enumerable.Range(1, bloques.Count), bloques.Select(b => b.Numero));
        Assert.All(bloques, b => Assert.Equal("ter", b.Modulo));
        Assert.Equal(Tablas, bloques.Select(TablaDe).Distinct());
        Assert.Equal([500, 1], bloques.Where(b => TablaDe(b) == "ter_contacto").Select(b => JsonElement.Parse(b.Contenido).GetProperty("filas").GetArrayLength()));

        // Nada de E2.
        Assert.All(new[] { 0x102, 0x2ff, 0x3ff }.Select(G).Append(E2), id => Assert.All(bloques, b => Assert.DoesNotContain(id, b.Contenido, StringComparison.Ordinal)));

        // Ninguna columna se queda atrás: cada bloque trae exactamente las columnas no generadas de su tabla.
        foreach (var bloque in bloques)
        {
            var enviadas = JsonElement.Parse(bloque.Contenido).GetProperty("filas")[0].EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal);
            var delEsquema = await sucursal.ConsultarEscalarAsync<string>(
                $"SELECT GROUP_CONCAT(column_name ORDER BY BINARY column_name SEPARATOR ',') FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{TablaDe(bloque)}' AND extra NOT LIKE '%GENERATED%'");
            Assert.Equal(delEsquema, string.Join(',', enviadas));
        }

        await CargarAsync(central, bloques, Contexto);

        var foto = await FotoAsync(sucursal);
        Assert.Equal(foto, await FotoAsync(central));
        var totales = await TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal(totales.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales);
        Assert.Equal(
            [1m, 2m, 3m, 501m, 1m, 1m, 1m, 1m, 1m, 2m],
            Tablas.Select(t => totales.Totales["filas." + t]));
        Assert.Equal(0, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE empresa_id = {Id(E2)}"));

        // Cargar dos veces no cambia nada.
        await CargarAsync(central, bloques, Contexto);
        Assert.Equal(foto, await FotoAsync(central));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_8_6_TER_02_lo_que_el_central_ya_tiene_por_los_eventos_no_se_duplica_ni_se_pisa()
    {
        using var sucursal = await BaseAsync(TercerosDeLaEmpresa());
        using var central = await BaseAsync();
        var bloques = await ExportarAsync(sucursal);
        await CargarAsync(central, bloques.Where(b => TablaDe(b) is "ter_clasificacion" or "ter_tercero"), Contexto);

        // El aplicador ya avanzó el tercero y dio id propio a su rol de cliente.
        await SqlAsync(central, [
            $"UPDATE ter_tercero SET nombre = 'Nombre posterior', version = 9 WHERE id = {N(0x201)}",
            $"INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) VALUES ({N(0x3c1)}, {Id(E1)}, {N(0x201)}, 'cliente', {C}, {C})",
        ]);

        await CargarAsync(central, bloques, Contexto);

        Assert.Equal("Nombre posterior", await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM ter_tercero WHERE id = {N(0x201)}"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero_rol WHERE tercero_id = {N(0x201)} AND rol = 'cliente'"));
        Assert.Equal(3L, await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM ter_tercero_rol"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT_834_BR_TER_001_el_rfc_repetido_entra_a_la_linea_base_con_marca_sin_rechazar_el_bloque_ni_unir()
    {
        using var sucursal = await BaseAsync(TercerosDeLaEmpresa());
        using var central = await BaseAsync();
        var bloques = await ExportarAsync(sucursal);

        // El central ya tiene a otro tercero (otro id) con el mismo RFC que Transportes Ficticios.
        await SqlAsync(central, [Tercero(0x9ff, E1, "Ya en el central", "TFI010101AB7", null)]);
        var rechazo = await Record.ExceptionAsync(() => CargarAsync(central, bloques, Contexto));
        Assert.True(rechazo is null, $"La línea base no debe rechazar el bloque por el RFC repetido: {rechazo?.Message}");

        Assert.Equal(2L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE empresa_id = {Id(E1)} AND identificador_fiscal_clave = 'TFI010101AB7'"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE id = {N(0x201)} AND posible_duplicado = 1 AND clave_fiscal_unica IS NULL AND estado = 'activo'"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE id = {N(0x9ff)} AND posible_duplicado = 0 AND estado = 'activo'"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE id = {N(0x202)}"));

        // Repetir la carga no cambia nada, y un archivo de una sucursal anterior a ter/0005 (sin la columna) también se acepta.
        var foto = await FotoAsync(central);
        await CargarAsync(central, bloques, Contexto);
        Assert.Equal(foto, await FotoAsync(central));
        using var otro = await BaseAsync();
        await SqlAsync(otro, [Tercero(0x9ff, E1, "Ya en el central", "TFI010101AB7", null)]);
        var viejo = bloques.Select(b => TablaDe(b) == "ter_tercero" ? b with { Contenido = b.Contenido.Replace("\"posible_duplicado\":0,", string.Empty, StringComparison.Ordinal) } : b).ToList();
        Assert.DoesNotContain("posible_duplicado", viejo.Single(b => TablaDe(b) == "ter_tercero").Contenido, StringComparison.Ordinal);
        await CargarAsync(otro, viejo, Contexto);
        Assert.Equal(1L, await otro.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE id = {N(0x201)} AND posible_duplicado = 1"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_un_bloque_de_otra_empresa_un_id_ajeno_o_hijos_sin_padre_se_rechazan_completos()
    {
        using var sucursal = await BaseAsync(TercerosDeLaEmpresa());
        using var central = await BaseAsync();
        var bloques = await ExportarAsync(sucursal);
        var clasificaciones = bloques.Single(b => TablaDe(b) == "ter_clasificacion");
        var terceros = bloques.Single(b => TablaDe(b) == "ter_tercero");
        var roles = bloques.Single(b => TablaDe(b) == "ter_tercero_rol");

        async Task RechazaAsync(IEnumerable<BloqueDeLineaBase> carga, ContextoDeCarga contexto, string motivo)
        {
            var antes = await FotoAsync(central);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, carga, contexto));
            Assert.StartsWith("ter.linea_base.rechazada", error.Message, StringComparison.Ordinal);
            Assert.Contains(motivo, error.Message, StringComparison.Ordinal);
            Assert.Equal(antes, await FotoAsync(central));
        }

        // Los roles no entran antes que su tercero, ni el tercero antes que su clasificación.
        await RechazaAsync([clasificaciones, roles, terceros], Contexto, "no se ha cargado");
        await RechazaAsync([terceros], Contexto, "no se ha cargado");

        // Mutación 1: el bloque es de E1 y quien lo sube es de E2; o trae una sola fila de E2.
        await RechazaAsync([clasificaciones], Contexto with { EmpresaId = Guid.Parse(E2) }, "otra empresa");
        var mezclado = terceros.Contenido.Replace($"\"id\":\"{G(0x202)}\",\"empresa_id\":\"{E1}\"", $"\"id\":\"{G(0x202)}\",\"empresa_id\":\"{E2}\"", StringComparison.Ordinal);
        Assert.NotEqual(terceros.Contenido, mezclado);
        await RechazaAsync([clasificaciones, terceros with { Contenido = mezclado }], Contexto, "otra empresa");

        // En el central el identificador de la clasificación ya es de E2; y el tercero que cuelga de ella tampoco entra.
        await SqlAsync(central, [$"INSERT INTO ter_clasificacion (id, empresa_id, clave, nombre, creado_en) VALUES ({N(0x101)}, {Id(E2)}, 'K9', 'Ajena', {C})"]);
        await RechazaAsync([clasificaciones], Contexto, "un identificador ya es de otra empresa");
        await RechazaAsync([terceros], Contexto, "apunta a una fila de otra empresa");

        // Un formato o una tabla desconocidos (las importaciones no viajan) no escriben nada.
        var desconocida = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(
            central, [clasificaciones with { Contenido = clasificaciones.Contenido.Replace("\"ter_clasificacion\"", "\"ter_importacion\"", StringComparison.Ordinal) }], Contexto));
        Assert.Equal("ter.linea_base.formato_no_soportado", desconocida.Message);
    }

    /// <summary>Carga y pide los totales en el mismo alcance, como el central al cerrar la línea base.</summary>
    private static Task<TotalesDeModulo> CargarYContarAsync(EscenarioCore e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeTerceros>().Single();
            TotalesDeModulo? totales = null;
            _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    foreach (var b in bloques)
                    {
                        await exportador.CargarAsync(b, contexto, ct);
                    }

                    totales = await exportador.TotalesAsync(contexto.SucursalId, DateOnly.MinValue, DateOnly.MaxValue, ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return totales!;
        });

    private static string Publico(int n) =>
        "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, es_publico_general, nombre_busqueda, creado_en) VALUES "
        + $"({N(n)}, {Id(E1)}, 'fisica', 'Público en general', 1, 'publico en general', {C})";

    [Fact(Timeout = 240_000)]
    public async Task DEC_265_dos_sucursales_de_la_empresa_por_linea_base_conservan_su_publico_y_su_clasificacion_con_su_id()
    {
        // Sucursal A: lo de siempre más su público. Sucursal B (S2, la misma empresa): su público y una clasificación con la misma clave C657, con un tercero que la usa.
        using var a = await BaseAsync(TercerosDeLaEmpresa(), [Publico(0x2a1)]);
        using var b = await BaseAsync([
            Publico(0xb02),
            $"INSERT INTO ter_clasificacion (id, empresa_id, clave, nombre, creado_en) VALUES ({N(0xb01)}, {Id(E1)}, 'C657', 'La de B', {C})",
            Tercero(0xb03, E1, "Tercero de B", null, 0xb01),
            $"INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) VALUES ({N(0xb04)}, {Id(E1)}, {N(0xb02)}, 'cliente', {C}, {C})",
        ]);
        using var central = await BaseAsync();
        var desdeB = await ExportarAsync(b);
        var contextoB = Contexto with { SucursalId = Guid.Parse(S2) };

        var totalesA = await CargarYContarAsync(central, await ExportarAsync(a), Contexto);
        var totalesB = await CargarYContarAsync(central, desdeB, contextoB);

        // Los totales de cada una cuadran aunque el central ya guarde lo de la otra.
        Assert.Equal((await TotalesAsync(a, DateOnly.MinValue, DateOnly.MaxValue)).Totales, totalesA.Totales);
        Assert.Equal((await TotalesAsync(b, DateOnly.MinValue, DateOnly.MaxValue)).Totales, totalesB.Totales);

        var sufijo = "C657~" + G(0xb01).Replace("-", string.Empty, StringComparison.Ordinal)[^12..];
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE id = {N(0x2a1)} AND es_publico_general = 1"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE id = {N(0xb02)} AND es_publico_general = 0"));
        Assert.Equal("C657", await central.ConsultarEscalarAsync<string>($"SELECT clave FROM ter_clasificacion WHERE id = {N(0x101)}"));
        Assert.Equal(sufijo, await central.ConsultarEscalarAsync<string>($"SELECT clave FROM ter_clasificacion WHERE id = {N(0xb01)}"));
        Assert.Equal(1L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero WHERE id = {N(0xb03)} AND clasificacion_id = {N(0xb01)}"));

        // Repetir la de B no cambia nada.
        var foto = await FotoAsync(central);
        Assert.Equal(totalesB.Totales, (await CargarYContarAsync(central, desdeB, contextoB)).Totales);
        Assert.Equal(foto, await FotoAsync(central));
    }

    [Fact(Timeout = 240_000)]
    public async Task SYN_002_8_10_los_totales_son_registros_por_tabla_y_detectan_un_tercero_que_falta()
    {
        using var sucursal = await BaseAsync(TercerosDeLaEmpresa());
        Assert.Empty((await TotalesAsync(sucursal, new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 10))).Totales);
        var todo = await TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue);
        Assert.Equal("ter", todo.Modulo);
        Assert.Equal(Tablas.Select(t => "filas." + t).Order(StringComparer.Ordinal), todo.Totales.Keys.Order(StringComparer.Ordinal));

        using var central = await BaseAsync();
        await CargarAsync(central, await ExportarAsync(sucursal), Contexto);
        Assert.Empty(ComparadorDeTotales.Comparar("ter", todo.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales));
        await SqlAsync(central, [$"DELETE FROM ter_direccion WHERE id = {N(0x501)}"]);
        Assert.Contains(ComparadorDeTotales.Comparar("ter", todo.Totales, (await TotalesAsync(central, DateOnly.MinValue, DateOnly.MaxValue)).Totales), d => d.Total == "filas.ter_direccion");
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_6_un_tercero_anterior_al_enlace_llega_por_la_linea_base_y_sus_cambios_posteriores_por_los_eventos()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var s = e.Sucursal;

        // La sucursal operaba antes del enlace: se aparta mientras se dan de alta los datos.
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var admin = await s.UsuarioAsync("adminter");
        var ana = await s.TerceroOkAsync(admin, "Ana Ficticia 657", "AFI010101AB7", ["cliente"]);
        var (_, unidad) = await s.TipoYUnidadAsync(admin, ana, "U-6571");
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = UUID_TO_BIN('{e.EnlaceId}')");

        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);

        // Mutación 3: el tercero y la unidad anteriores al enlace ya están en el central.
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM ter_tercero WHERE id = UUID_TO_BIN('{ana}')"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM ter_unidad WHERE id = UUID_TO_BIN('{unidad}')"));

        // Después del enlace: un contacto nuevo de Ana y un tercero nuevo llegan por los eventos, sobre lo que trajo la línea base.
        var contacto = await s.PublicarAsync($"/api/v1/ter/terceros/{ana}/contactos", admin, new { nombre = "Contacto posterior", telefono = "5550006573" });
        Assert.True(contacto.Estado == HttpStatusCode.Created, contacto.Texto);
        _ = await s.TerceroOkAsync(admin, "Beto Ficticio 657", roles: ["cliente"]);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE tipo LIKE 'ter.%' AND estado <> 'aplicado'"));
        foreach (var consulta in new[]
        {
            "SELECT COUNT(*) FROM ter_tercero WHERE es_publico_general = 0", "SELECT COUNT(*) FROM ter_contacto", "SELECT COUNT(*) FROM ter_unidad_propietario",
            $"SELECT version FROM ter_tercero WHERE id = UUID_TO_BIN('{ana}')", "SELECT COUNT(*) FROM ter_tercero_rol",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }
    }
}

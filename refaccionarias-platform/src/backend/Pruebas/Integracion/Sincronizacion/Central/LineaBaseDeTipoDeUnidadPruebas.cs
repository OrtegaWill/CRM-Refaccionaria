using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Aplicacion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-682 (SPEC-SYN-002 §7.2, §8.6 y §8.10; BR-CORE-001; DEC-265): la línea base de TER y su tabla <c>ter_tipo_unidad</c>, que no tenía prueba propia. La sucursal (base B) exporta y el central
/// (base A) carga. Literales propios (L4); datos 100 % ficticios.
/// </summary>
public sealed class LineaBaseDeTipoDeUnidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string O1 = "00000000-0000-7000-8000-000682000001";
    private const string E1 = "00000000-0000-7000-8000-000682000002";
    private const string E2 = "00000000-0000-7000-8000-000682000003";
    private const string S1 = "00000000-0000-7000-8000-000682000004";
    private const string C = "'2026-03-10 18:00:00.000'";

    private static readonly ContextoDeCarga Contexto = new(Guid.Parse(O1), Guid.Parse(E1), Guid.Parse(S1));

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static string G(int n) => $"00000000-0000-7000-8000-000682{n:x6}";

    private static string N(int n) => Id(G(n));

    private static List<string> Nucleo() =>
    [
        $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia 682', 1, {C})",
        "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
            + $"({Id(E1)}, {Id(O1)}, 'Empresa Ficticia 682', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {C}), ({Id(E2)}, {Id(O1)}, 'Otra Ficticia 682', 'BBB010101BBB', 'MXN', 'America/Mexico_City', 1, 1, {C})",
        $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Id(S1)}, {Id(E1)}, 'LU1', 'Sucursal ficticia 682', {C})",
    ];

    private static string Tipo(int n, string empresa, string clave, string nombre, string medida = "kilometros") =>
        $"INSERT INTO ter_tipo_unidad (id, empresa_id, clave, nombre, medida_uso, creado_en) VALUES ({N(n)}, {Id(empresa)}, '{clave}', '{nombre}', '{medida}', {C})";

    /// <summary>En la sucursal: dos tipos de E1 (0x801 y 0x802), una unidad del primero y un tipo de E2 que no debe viajar.</summary>
    private static List<string> TiposDeLaSucursal() =>
    [
        Tipo(0x801, E1, "T682A", "Tipo A ficticio"),
        Tipo(0x802, E1, "T682B", "Tipo B ficticio", "horas"),
        Tipo(0x8ff, E2, "T682X", "Tipo de la otra"),
        "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, creado_en, version) VALUES "
            + $"({N(0x901)}, {Id(E1)}, {N(0x801)}, 'U-682', 'Unidad ficticia', 'kilometros', 10.5000, {C}, 1)",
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

    private static Task<T> ConExportadorAsync<T>(EscenarioCore e, Func<ExportadorDeLineaBaseDeTerceros, Task<T>> trabajo) =>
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

    private static string TablaDe(BloqueDeLineaBase b) => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString()!;

    /// <summary>Carga los bloques en UNA transacción y pide los totales en el mismo alcance, como el central al cerrar la línea base.</summary>
    private static Task<TotalesDeModulo> CargarYContarAsync(EscenarioCore e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga? contextoPropio = null) =>
        e.EnOperacionAsync(async s =>
        {
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeTerceros>().Single();
            TotalesDeModulo? totales = null;
            _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    foreach (var b in bloques)
                    {
                        await exportador.CargarAsync(b, contextoPropio ?? Contexto, ct);
                    }

                    totales = await exportador.TotalesAsync(Contexto.SucursalId, DateOnly.MinValue, DateOnly.MaxValue, ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return totales!;
        });

    /// <summary>Todo lo de tipos y unidades, de cualquier empresa, fila por fila y con todas las columnas.</summary>
    private static async Task<List<string>> FotoAsync(EscenarioCore e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in new[] { "ter_tipo_unidad", "ter_unidad" })
        {
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} ORDER BY id", conexion).ExecuteReaderAsync();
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
    public async Task AC_SYN_8_6_TER_03_los_tipos_de_unidad_que_faltan_se_insertan_los_que_ya_estan_no_se_pisan_y_repetir_no_cambia_nada()
    {
        using var sucursal = await BaseAsync(TiposDeLaSucursal());
        using var central = await BaseAsync();
        var bloques = await ExportarAsync(sucursal);
        var tipos = bloques.Where(b => TablaDe(b) == "ter_tipo_unidad").ToList();
        Assert.Single(tipos);
        Assert.DoesNotContain(G(0x8ff), tipos[0].Contenido, StringComparison.Ordinal);

        // El central ya tiene el 0x801 (por los eventos) con otro nombre: no se sobrescribe.
        await SqlAsync(central, [Tipo(0x801, E1, "T682A", "Nombre del central")]);

        var totales = await CargarYContarAsync(central, tipos);

        Assert.Equal("Nombre del central", await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM ter_tipo_unidad WHERE id = {N(0x801)}"));
        Assert.Equal("horas", await central.ConsultarEscalarAsync<string>($"SELECT medida_uso FROM ter_tipo_unidad WHERE id = {N(0x802)}"));
        Assert.Equal("Tipo B ficticio", await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM ter_tipo_unidad WHERE id = {N(0x802)}"));
        Assert.Equal(2L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tipo_unidad WHERE empresa_id = {Id(E1)}"));
        Assert.Equal(0L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tipo_unidad WHERE empresa_id = {Id(E2)}"));

        // Lo insertado más lo que ya estaba: el total que la línea base reporta es 2, igual que el de la sucursal.
        Assert.Equal(2m, totales.Totales["filas.ter_tipo_unidad"]);
        var enSucursal = await ConExportadorAsync(sucursal, x => x.TotalesAsync(Guid.Parse(S1), DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None));
        Assert.Equal(2m, enSucursal.Totales["filas.ter_tipo_unidad"]);

        // Repetir el bloque no cambia nada.
        var foto = await FotoAsync(central);
        Assert.Equal(2m, (await CargarYContarAsync(central, tipos)).Totales["filas.ter_tipo_unidad"]);
        Assert.Equal(foto, await FotoAsync(central));
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_265_un_tipo_con_otro_id_y_la_misma_clave_conserva_su_id_y_la_clave_lleva_sufijo()
    {
        using var sucursal = await BaseAsync(TiposDeLaSucursal());
        using var central = await BaseAsync();
        var tipos = (await ExportarAsync(sucursal)).Where(b => TablaDe(b) == "ter_tipo_unidad").ToList();
        await SqlAsync(central, [Tipo(0x8c1, E1, "T682A", "Otro con la misma clave")]);

        _ = await CargarYContarAsync(central, tipos);

        Assert.Equal("T682A", await central.ConsultarEscalarAsync<string>($"SELECT clave FROM ter_tipo_unidad WHERE id = {N(0x8c1)}"));
        Assert.Equal("T682A~" + G(0x801).Replace("-", string.Empty, StringComparison.Ordinal)[^12..], await central.ConsultarEscalarAsync<string>($"SELECT clave FROM ter_tipo_unidad WHERE id = {N(0x801)}"));
        Assert.Equal(3L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tipo_unidad WHERE empresa_id = {Id(E1)}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_un_tipo_de_unidad_de_otra_empresa_rechaza_el_bloque_completo_sin_filas_a_medias()
    {
        using var sucursal = await BaseAsync(TiposDeLaSucursal());
        using var central = await BaseAsync();
        var tipos = (await ExportarAsync(sucursal)).Single(b => TablaDe(b) == "ter_tipo_unidad");

        async Task RechazaAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, string motivo)
        {
            var antes = await FotoAsync(central);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarYContarAsync(central, [bloque], contexto));
            Assert.StartsWith("ter.linea_base.rechazada", error.Message, StringComparison.Ordinal);
            Assert.Contains(motivo, error.Message, StringComparison.Ordinal);
            Assert.Equal(antes, await FotoAsync(central));
            Assert.Equal(0L, await central.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tipo_unidad WHERE id = {N(0x801)}"));
        }

        // Una sola fila (la segunda) trae la empresa E2: no entra ni la primera.
        var mezclado = tipos.Contenido.Replace($"\"id\":\"{G(0x802)}\",\"empresa_id\":\"{E1}\"", $"\"id\":\"{G(0x802)}\",\"empresa_id\":\"{E2}\"", StringComparison.Ordinal);
        Assert.NotEqual(tipos.Contenido, mezclado);
        await RechazaAsync(tipos with { Contenido = mezclado }, Contexto, "otra empresa");

        // El bloque es de E1 y quien lo sube es de E2.
        await RechazaAsync(tipos, Contexto with { EmpresaId = Guid.Parse(E2) }, "otra empresa");

        // En el central el id de la segunda fila ya es de E2: la primera, que sí era insertable, tampoco queda.
        await SqlAsync(central, [Tipo(0x802, E2, "K9", "Ajeno")]);
        await RechazaAsync(tipos, Contexto, "un identificador ya es de otra empresa");
    }

    [Fact(Timeout = 240_000)]
    public async Task SYN_002_8_6_una_unidad_cuyo_tipo_no_esta_en_el_bloque_ni_en_el_central_se_rechaza_y_con_el_tipo_antes_entra()
    {
        using var sucursal = await BaseAsync(TiposDeLaSucursal());
        using var central = await BaseAsync();
        var bloques = await ExportarAsync(sucursal);
        var tipos = bloques.Single(b => TablaDe(b) == "ter_tipo_unidad");
        var unidades = bloques.Single(b => TablaDe(b) == "ter_unidad");

        var antes = await FotoAsync(central);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarYContarAsync(central, [unidades]));
        Assert.StartsWith("ter.linea_base.rechazada", error.Message, StringComparison.Ordinal);
        Assert.Contains("no se ha cargado", error.Message, StringComparison.Ordinal);
        Assert.Equal(antes, await FotoAsync(central));

        // El tipo de la unidad existe en el central pero es de otra empresa: tampoco entra.
        await SqlAsync(central, [Tipo(0x801, E2, "K8", "Ajeno")]);
        var ajeno = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarYContarAsync(central, [unidades]));
        Assert.Contains("apunta a una fila de otra empresa", ajeno.Message, StringComparison.Ordinal);
        Assert.Equal(0L, await central.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM ter_unidad"));

        // En el orden de la línea base (tipos y luego unidades) entra.
        using var limpio = await BaseAsync();
        _ = await CargarYContarAsync(limpio, [tipos, unidades]);
        Assert.Equal(1L, await limpio.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_unidad WHERE tipo_unidad_id = {N(0x801)}"));
    }
}

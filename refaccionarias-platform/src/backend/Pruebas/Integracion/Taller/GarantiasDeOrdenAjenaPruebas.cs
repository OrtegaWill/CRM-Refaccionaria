using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1071 (PS-10; SPEC-TAL-004 §6.1 punto 10; BR-CORE-001, BR-CORE-002): GET /tal/garantias no muestra las garantías de una orden de OTRA EMPRESA o de OTRA SUCURSAL. La orden ajena es la que
/// recorre el flujo por HTTP hasta entregarse; la propia es una copia suya en la sesión, que la lista debe seguir mostrando. Se mueve por separado solo la garantía, solo la orden o solo las
/// líneas (cada filtro de la consulta queda solo) y la orden completa. Literales propios (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private const string MovidaLaGarantia = "solo las garantías";
    private const string MovidaLaOrden = "solo la orden";
    private const string MovidasLasLineas = "solo las líneas";
    private const string MovidaEntera = "orden completa";

    private sealed record Sembrado(string Orden, string Folio, string[] Lineas, string[] Garantias);

    [Theory(Timeout = 300_000)]
    [InlineData(true, MovidaLaGarantia)]
    [InlineData(true, MovidaLaOrden)]
    [InlineData(true, MovidasLasLineas)]
    [InlineData(true, MovidaEntera)]
    [InlineData(false, MovidaLaGarantia)]
    [InlineData(false, MovidaLaOrden)]
    [InlineData(false, MovidasLasLineas)]
    [InlineData(false, MovidaEntera)]
    public async Task BR_CORE_001_GarantiasAjenas_la_lista_solo_muestra_las_de_la_sesion(bool deEmpresa, string variante)
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var lector = await e.UsuarioConLimitesAsync("lectorgarantias", ["tal.orden.consultar", "tal.orden.consultar_todas"]);
        var (ajena, propia) = await SembrarGarantiasAsync(c);
        var cliente = c.X.M.Cliente;
        var unidad = c.X.M.Unidad;

        // Cada ruta con el número de garantías por orden: una vencida y una vigente.
        (string Ruta, int PorOrden)[] rutas =
        [
            ("/api/v1/tal/garantias", 2),
            ($"/api/v1/tal/garantias?unidadId={unidad}", 2),
            ($"/api/v1/tal/garantias?clienteId={cliente}", 2),
            ("/api/v1/tal/garantias?activas=true", 1),
            ("/api/v1/tal/garantias?activas=false", 1),
        ];
        string[] datosAjenos = [ajena.Orden, ajena.Folio, .. ajena.Lineas, .. ajena.Garantias, "Dato ajeno IT1071"];

        await MoverGarantiasAsync(e, ajena, propia, deEmpresa, variante, regresar: false);
        await ExigirQuedoAjenaAsync(e, ajena, deEmpresa, variante);
        var foto = await FotoDeTablasAsync(e);
        var fallas = new List<string>();
        foreach (var (ruta, porOrden) in rutas)
        {
            var r = await e.ObtenerAsync(ruta, lector);
            if (r.Estado != HttpStatusCode.OK)
            {
                fallas.Add($"{ruta}: {(int)r.Estado} {r.Texto}");
                continue;
            }

            var ordenes = OrdenesDe(r);
            if (r.Cuerpo.GetProperty("total").GetInt32() != porOrden || ordenes.Length != porOrden || ordenes.Any(o => o != propia.Orden)
                || datosAjenos.Any(d => r.Texto.Contains(d, StringComparison.OrdinalIgnoreCase)))
            {
                fallas.Add($"{ruta}: {r.Texto}");
            }
        }

        Assert.True(fallas.Count == 0, "BR-CORE-001 y 002: garantías con una orden ajena\n" + string.Join("\n", fallas));
        await ExigirNadaEscritoAsync(e, foto);

        // Control: devuelta a su sitio, la lista trae las dos órdenes; la falta anterior solo la explica el filtro.
        await MoverGarantiasAsync(e, ajena, propia, deEmpresa, variante, regresar: true);
        foreach (var (ruta, porOrden) in rutas)
        {
            var control = await e.ObtenerAsync(ruta, lector);
            Assert.True(control.Estado == HttpStatusCode.OK, $"Control {ruta}: {(int)control.Estado} {control.Texto}");
            var ordenes = OrdenesDe(control);
            Assert.Equal((porOrden * 2, porOrden, porOrden), (control.Cuerpo.GetProperty("total").GetInt32(), ordenes.Count(o => o == ajena.Orden), ordenes.Count(o => o == propia.Orden)));
        }
    }

    private static string[] OrdenesDe(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(g => g.GetProperty("ordenId").GetString()!)];

    /// <summary>Entrega la orden con dos garantías (mano de obra vencida, refacción vigente) y la copia como orden propia de control.</summary>
    private static async Task<(Sembrado Ajena, Sembrado Propia)> SembrarGarantiasAsync(Cierre c)
    {
        var e = c.X.E;
        var quien = await EntregadoresAsync(e);
        await e.EjecutarAsync($"UPDATE tal_recepcion SET lectura_uso = 1000 WHERE orden_id = UUID_TO_BIN('{c.X.Orden}')");
        _ = await CerradaAsync(c);
        object[] pedidas = [new { lineaId = c.ManoObra, dias = 30 }, new { lineaId = c.Refaccion, dias = 90, uso = 5000m }];
        var entregaId = EscenarioTaller.NuevoId();
        var pide = await EntregarAsync(c, quien.ConGarantia, 1500m, garantias: pedidas, entregaId: entregaId);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien.Gerente, new { motivo = "Cliente de confianza" })).Estado == HttpStatusCode.OK);
        var entregada = await EntregarAsync(c, quien.ConGarantia, 1500m, garantias: pedidas, autorizacion: solicitud, entregaId: entregaId);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);

        var orden = c.X.Orden;
        await e.EjecutarAsync($"UPDATE tal_orden_linea SET descripcion = 'Dato ajeno IT1071' WHERE orden_id = UUID_TO_BIN('{orden}')");
        await e.EjecutarAsync($"UPDATE tal_garantia SET condiciones = 'Dato ajeno IT1071' WHERE orden_id = UUID_TO_BIN('{orden}')");
        await e.EjecutarAsync($"UPDATE tal_garantia SET vigente_hasta_fecha = '2000-01-01' WHERE orden_linea_id = UUID_TO_BIN('{c.ManoObra}')");

        string[] lineas = [c.ManoObra, c.Refaccion];
        var garantias = new List<string>();
        foreach (var linea in lineas)
        {
            garantias.Add((await TextoAsync(e, $"SELECT BIN_TO_UUID(id) FROM tal_garantia WHERE orden_linea_id = UUID_TO_BIN('{linea}')"))!);
        }

        var ajena = new Sembrado(orden, (await TextoAsync(e, $"SELECT folio FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')"))!, lineas, [.. garantias]);
        var propia = new Sembrado(EscenarioTaller.NuevoId(), "PROPIA-1071", [EscenarioTaller.NuevoId(), EscenarioTaller.NuevoId()], [EscenarioTaller.NuevoId(), EscenarioTaller.NuevoId()]);
        await CopiarFilaAsync(e, "tal_orden", ajena.Orden, new()
        {
            ["id"] = $"UUID_TO_BIN('{propia.Orden}')",
            ["folio_serie"] = "'PR'",
            ["folio_numero"] = "1071",
            ["folio"] = $"'{propia.Folio}'",
        });
        for (var i = 0; i < 2; i++)
        {
            await CopiarFilaAsync(e, "tal_orden_linea", ajena.Lineas[i], new()
            {
                ["id"] = $"UUID_TO_BIN('{propia.Lineas[i]}')",
                ["orden_id"] = $"UUID_TO_BIN('{propia.Orden}')",
                ["descripcion"] = "'Línea propia de control'",
            });
            await CopiarFilaAsync(e, "tal_garantia", ajena.Garantias[i], new()
            {
                ["id"] = $"UUID_TO_BIN('{propia.Garantias[i]}')",
                ["orden_id"] = $"UUID_TO_BIN('{propia.Orden}')",
                ["orden_linea_id"] = $"UUID_TO_BIN('{propia.Lineas[i]}')",
                ["condiciones"] = "'Propia de control'",
            });
        }

        return (ajena, propia);
    }

    private static async Task<string?> TextoAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        return Convert.ToString(await comando.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private static async Task<List<string>> ListaDeTextosAsync(EscenarioDeSesion e, string sql)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        var textos = new List<string>();
        while (await lector.ReadAsync())
        {
            textos.Add(lector.GetString(0));
        }

        return textos;
    }

    /// <summary>Copia una fila (sin columnas generadas) con las columnas indicadas cambiadas; las llaves foráneas siguen activas.</summary>
    private static async Task CopiarFilaAsync(EscenarioDeSesion e, string tabla, string id, Dictionary<string, string> cambios)
    {
        var columnas = await ListaDeTextosAsync(
            e, $"SELECT column_name FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = '{tabla}' AND extra NOT LIKE '%GENERATED ALWAYS%' AND (generation_expression IS NULL OR generation_expression = '') ORDER BY ordinal_position");
        var destino = string.Join(", ", columnas);
        var origen = string.Join(", ", columnas.Select(x => cambios.GetValueOrDefault(x, x)));
        await e.EjecutarAsync($"INSERT INTO {tabla} ({destino}) SELECT {origen} FROM {tabla} WHERE id = UUID_TO_BIN('{id}')");
    }

    /// <summary>Mueve a otra empresa (o sucursal) lo que dice la variante, de la orden ajena; con <paramref name="regresar"/> lo devuelve. La orden propia nunca queda ajena.</summary>
    private static async Task MoverGarantiasAsync(EscenarioDeSesion e, Sembrado ajena, Sembrado propia, bool deEmpresa, string variante, bool regresar)
    {
        var columna = deEmpresa ? "empresa_id" : "sucursal_id";
        var propio = deEmpresa ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.SucursalId;
        var otro = deEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.OtraSucursalId;
        var (desde, hacia) = regresar ? (otro, propio) : (propio, otro);
        var cambio = $"SET {columna} = UUID_TO_BIN('{hacia}') WHERE {columna} = UUID_TO_BIN('{desde}')";
        var deLaOrden = $"orden_id = UUID_TO_BIN('{ajena.Orden}')";
        switch (variante)
        {
            case MovidaLaGarantia:
                await e.EjecutarAsync($"UPDATE tal_garantia {cambio} AND {deLaOrden}");
                return;
            case MovidaLaOrden:
                await e.EjecutarAsync($"UPDATE tal_orden {cambio} AND id = UUID_TO_BIN('{ajena.Orden}')");
                return;
            case MovidasLasLineas:
                await e.EjecutarAsync($"UPDATE tal_orden_linea {cambio} AND {deLaOrden}");
                return;
        }

        var tablas = await ListaDeTextosAsync(
            e, $"SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = '{columna}' AND table_name LIKE 'tal\\_%'");
        foreach (var tabla in tablas)
        {
            await e.EjecutarAsync($"UPDATE {tabla} {cambio}");
        }

        if (!regresar)
        {
            // La copia de control vuelve a la sesión.
            var aqui = $"SET {columna} = UUID_TO_BIN('{propio}')";
            await e.EjecutarAsync($"UPDATE tal_orden {aqui} WHERE id = UUID_TO_BIN('{propia.Orden}')");
            await e.EjecutarAsync($"UPDATE tal_orden_linea {aqui} WHERE orden_id = UUID_TO_BIN('{propia.Orden}')");
            await e.EjecutarAsync($"UPDATE tal_garantia {aqui} WHERE orden_id = UUID_TO_BIN('{propia.Orden}')");
        }
    }

    /// <summary>Lo que dice la variante quedó en la otra empresa (o sucursal) conservando la otra mitad, y lo demás de las tres tablas de la consulta sigue en la sesión.</summary>
    private static async Task ExigirQuedoAjenaAsync(EscenarioDeSesion e, Sembrado ajena, bool deEmpresa, string variante)
    {
        var fuera = $"empresa_id = UUID_TO_BIN('{(deEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.EmpresaId)}') "
            + $"AND sucursal_id = UUID_TO_BIN('{(deEmpresa ? EscenarioDeSesion.SucursalId : EscenarioDeSesion.OtraSucursalId)}')";
        var dentro = $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        (string Tabla, string Donde, long Filas, bool Movida)[] partes =
        [
            ("tal_garantia", $"orden_id = UUID_TO_BIN('{ajena.Orden}')", 2, variante is MovidaLaGarantia or MovidaEntera),
            ("tal_orden", $"id = UUID_TO_BIN('{ajena.Orden}')", 1, variante is MovidaLaOrden or MovidaEntera),
            ("tal_orden_linea", $"orden_id = UUID_TO_BIN('{ajena.Orden}')", 2, variante is MovidasLasLineas or MovidaEntera),
        ];
        foreach (var (tabla, donde, filas, movida) in partes)
        {
            Assert.Equal(filas, await e.ContarAsync(tabla, $"{donde} AND {(movida ? fuera : dentro)}"));
        }
    }

    /// <summary>Filas y CHECKSUM de todas las tablas iguales, salvo el registro de idempotencia (es el de peticiones con clave, no un efecto sobre la orden).</summary>
    private static async Task ExigirNadaEscritoAsync(EscenarioDeSesion e, Dictionary<string, long> antes)
    {
        var despues = await FotoDeTablasAsync(e);
        var cambios = antes.Keys.Union(despues.Keys)
            .Where(t => !t.StartsWith("core_idempotencia", StringComparison.Ordinal) && antes.GetValueOrDefault(t, -1) != despues.GetValueOrDefault(t, -1))
            .Select(t => $"{t}: {antes.GetValueOrDefault(t, -1)} -> {despues.GetValueOrDefault(t, -1)}")
            .ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: leer lo ajeno no puede escribir: " + string.Join("; ", cambios));
    }
}

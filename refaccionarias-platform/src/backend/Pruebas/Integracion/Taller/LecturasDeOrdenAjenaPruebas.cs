using System.Net;
using System.Text.Json.Nodes;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1053 (PS-10; SPEC-TAL-001 §6; BR-CORE-001, BR-CORE-002): las lecturas de TAL con una orden real de OTRA EMPRESA o de OTRA SUCURSAL. Por identificador responden 404 core.no_existe con el mismo
/// cuerpo que una orden inexistente; las listas no la muestran. Se mueve por separado solo la fila de la orden (los hijos quedan en la sesión y delatan un filtro faltante) y la orden completa.
/// Después la orden vuelve a su sitio y el control propio exige datos, para que un 200 vacío no pase. Literales propios (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private sealed record Lectura(string Nombre, Func<string, string> Ruta, Func<RespuestaHttp, bool> TraeDatos);

    private const string SoloLaOrden = "solo la orden";
    private const string OrdenCompleta = "orden completa";
    private const string SoloLasLineas = "solo las líneas";

    private static bool Hay(RespuestaHttp r, string propiedad) => r.Cuerpo.GetProperty(propiedad).GetArrayLength() > 0;

    private static Lectura[] LecturasPorOrden(string linea) =>
    [
        new("GET orden", o => o, r => r.Propiedad("id") is not null),
        new("GET bitácora", o => o + "/bitacora", r => Hay(r, "datos")),
        new("GET recepción", o => o + "/recepcion", r => r.Cuerpo.TryGetProperty("recibidaEn", out _)),
        new("GET recepción PDF", o => o + "/recepcion/pdf", r => r.Texto.StartsWith("%PDF", StringComparison.Ordinal)),
        new("GET asignaciones", o => o + "/asignaciones", r => Hay(r, "datos")),
        new("GET actividades", o => o + "/actividades", r => Hay(r, "elementos")),
        new("GET autorizaciones", o => o + "/autorizaciones", r => Hay(r, "elementos")),
        new("GET hallazgos", o => o + "/hallazgos", r => Hay(r, "elementos")),
        new("GET presupuestos", o => o + "/presupuestos", r => Hay(r, "elementos")),
        new("GET presupuesto 1", o => o + "/presupuestos/1", r => Hay(r, "lineas")),
        new("GET presupuesto 1 PDF", o => o + "/presupuestos/1/pdf", r => r.Texto.StartsWith("%PDF", StringComparison.Ordinal)),
        new("GET líneas", o => o + "/lineas", r => Hay(r, "elementos")),
        new("GET entregas de línea", o => o + $"/lineas/{linea}/entregas", r => Hay(r, "elementos")),
        new("GET calidad", o => o + "/calidad", r => Hay(r, "elementos")),
        new("GET condiciones de cierre", o => o + "/condiciones-cierre", r => Hay(r, "condiciones")),
        new("GET entrega", o => o + "/entrega", r => Hay(r, "documentos")),
        new("GET entrega PDF", o => o + "/entrega/pdf", r => r.Texto.StartsWith("%PDF", StringComparison.Ordinal)),
    ];

    private static Task<string> LectorPlenoAsync(EscenarioDeSesion e) =>
        e.UsuarioConLimitesAsync("lectorpleno", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.importe.consultar", "tal.refaccion.entregar"]);

    /// <summary>Mueve a otra empresa (o sucursal) la fila de la orden, sus líneas o todas las filas tal_* de la sesión; con <paramref name="regresar"/> las devuelve.</summary>
    private static async Task MoverAsync(EscenarioDeSesion e, string orden, bool deEmpresa, string variante, bool regresar)
    {
        var columna = deEmpresa ? "empresa_id" : "sucursal_id";
        var propio = deEmpresa ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.SucursalId;
        var ajeno = deEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.OtraSucursalId;
        var (desde, hacia) = regresar ? (ajeno, propio) : (propio, ajeno);
        var cambio = $"SET {columna} = UUID_TO_BIN('{hacia}') WHERE {columna} = UUID_TO_BIN('{desde}')";
        if (variante == SoloLaOrden)
        {
            await e.EjecutarAsync($"UPDATE tal_orden {cambio} AND id = UUID_TO_BIN('{orden}')");
            return;
        }

        if (variante == SoloLasLineas)
        {
            await e.EjecutarAsync($"UPDATE tal_orden_linea {cambio} AND orden_id = UUID_TO_BIN('{orden}')");
            return;
        }

        var tablas = new List<string>();
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var comando = new MySqlCommand("SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = @c AND table_name LIKE 'tal\\_%'", conexion);
            _ = comando.Parameters.AddWithValue("@c", columna);
            await using var lector = await comando.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        foreach (var tabla in tablas)
        {
            await e.EjecutarAsync($"UPDATE {tabla} {cambio}");
        }
    }

    /// <summary>La fila movida ya no está donde la sesión la puede pedir: está en la otra empresa (o sucursal) y conserva la otra mitad.</summary>
    private static async Task ExigirAjenaAsync(EscenarioDeSesion e, string tabla, string donde, bool deEmpresa)
    {
        var ajena = $"{donde} AND empresa_id = UUID_TO_BIN('{(deEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.EmpresaId)}') "
            + $"AND sucursal_id = UUID_TO_BIN('{(deEmpresa ? EscenarioDeSesion.SucursalId : EscenarioDeSesion.OtraSucursalId)}')";
        Assert.True(await e.ContarAsync(tabla, ajena) > 0, $"{tabla} no quedó ajena");
        Assert.Equal(await e.ContarAsync(tabla, donde), await e.ContarAsync(tabla, ajena));
    }

    /// <summary>Filas y valores (CHECKSUM) de todas las tablas iguales, salvo el registro de idempotencia: ni la lectura rechazada escribe.</summary>
    private static async Task ExigirSinCambiosAsync(EscenarioDeSesion e, Dictionary<string, long> antes)
    {
        var despues = await FotoDeTablasAsync(e);
        var cambios = antes.Keys.Union(despues.Keys)
            .Where(t => !t.StartsWith("core_idempotencia", StringComparison.Ordinal) && antes.GetValueOrDefault(t, -1) != despues.GetValueOrDefault(t, -1))
            .Select(t => $"{t}: {antes.GetValueOrDefault(t, -1)} -> {despues.GetValueOrDefault(t, -1)}")
            .ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: leer lo ajeno no puede escribir: " + string.Join("; ", cambios));
    }

    private static string SinCorrelacion(RespuestaHttp r)
    {
        var cuerpo = JsonNode.Parse(r.Texto)!.AsObject();
        _ = cuerpo.Remove("correlacion");
        return cuerpo.ToJsonString();
    }

    /// <summary>Orden cerrada y entregada, con hallazgo, presupuesto, autorización, actividad, asignación, entrega de refacción y calidad: cada lectura tiene algo que filtrar.</summary>
    private async Task<Cierre> EntregadaConTodoAsync()
    {
        var c = await EnCalidadAsync(antesDeTrabajar: async x =>
        {
            var diagnostico = await x.X.E.UsuarioConLimitesAsync("diagnostico", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.diagnostico.registrar"]);
            var alta = await x.X.E.ConClaveAsync(
                HttpMethod.Post, $"{Orden(x.X)}/hallazgos", diagnostico, new { hallazgoId = EscenarioTaller.NuevoId(), descripcion = "Fuga ficticia", gravedad = "media", clase = "necesario" }, EscenarioTaller.NuevoId());
            Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        });
        var e = c.X.E;
        var quien = await EntregadoresAsync(e);
        _ = await CerradaAsync(c);
        await e.EjecutarAsync($"UPDATE tal_recepcion SET lectura_uso = 1000 WHERE orden_id = UUID_TO_BIN('{c.X.Orden}')");
        var entregaId = EscenarioTaller.NuevoId();
        var pide = await EntregarAsync(c, quien.Asesor, 1500m, entregaId: entregaId);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien.Gerente, new { motivo = "Cliente de confianza" })).Estado == HttpStatusCode.OK);
        var entregada = await EntregarAsync(c, quien.Asesor, 1500m, autorizacion: solicitud, entregaId: entregaId);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        return c;
    }

    [Theory(Timeout = 300_000)]
    [InlineData(true, SoloLaOrden)]
    [InlineData(true, OrdenCompleta)]
    [InlineData(false, SoloLaOrden)]
    [InlineData(false, OrdenCompleta)]
    public async Task BR_CORE_001_LecturasAjenas_por_identificador_responden_como_una_orden_inexistente(bool deEmpresa, string variante)
    {
        var c = await EntregadaConTodoAsync();
        using var e = c.X.E;
        var lector = await LectorPlenoAsync(e);
        var orden = c.X.Orden;
        var propia = $"{EscenarioTaller.Ruta}/{orden}";
        var lecturas = LecturasPorOrden(c.Refaccion);
        var folio = (await e.ObtenerAsync(propia, lector)).Propiedad("folio")!;
        string[] datosDeLaOrden = [orden, folio, "Cliente Ficticio Taller", "ECO-1", c.Refaccion, "Fuga ficticia"];

        await MoverAsync(e, orden, deEmpresa, variante, regresar: false);
        await ExigirAjenaAsync(e, "tal_orden", $"id = UUID_TO_BIN('{orden}')", deEmpresa);
        var foto = await FotoDeTablasAsync(e);
        var fallas = new List<string>();
        foreach (var l in lecturas)
        {
            var ajena = await e.ObtenerAsync(l.Ruta(propia), lector);
            var inexistente = await e.ObtenerAsync(l.Ruta($"{EscenarioTaller.Ruta}/{EscenarioTaller.NuevoId()}"), lector);
            if (ajena.Estado != HttpStatusCode.NotFound || ajena.Codigo != "core.no_existe")
            {
                fallas.Add($"{l.Nombre}: {(int)ajena.Estado} {ajena.Texto[..Math.Min(200, ajena.Texto.Length)]}");
            }
            else if (SinCorrelacion(ajena) != SinCorrelacion(inexistente) || datosDeLaOrden.Any(d => ajena.Texto.Contains(d, StringComparison.OrdinalIgnoreCase)))
            {
                fallas.Add($"{l.Nombre}: el 404 delata la orden: {ajena.Texto}");
            }
        }

        Assert.True(fallas.Count == 0, "BR-CORE-001 y 002: lecturas de una orden ajena\n" + string.Join("\n", fallas));
        await ExigirSinCambiosAsync(e, foto);

        // Control: devuelta a su sitio, cada lectura responde 200 con datos; el 404 solo lo explica el filtro.
        await MoverAsync(e, orden, deEmpresa, variante, regresar: true);
        foreach (var l in lecturas)
        {
            var control = await e.ObtenerAsync(l.Ruta(propia), lector);
            Assert.True(control.Estado == HttpStatusCode.OK && l.TraeDatos(control), $"Control {l.Nombre}: {(int)control.Estado} {control.Texto}");
        }
    }

    [Theory(Timeout = 300_000)]
    [InlineData(true, SoloLaOrden)]
    [InlineData(true, SoloLasLineas)]
    [InlineData(true, OrdenCompleta)]
    [InlineData(false, SoloLaOrden)]
    [InlineData(false, SoloLasLineas)]
    [InlineData(false, OrdenCompleta)]
    public async Task BR_CORE_001_LecturasAjenas_las_listas_no_muestran_la_orden_ni_sus_partes(bool deEmpresa, string variante)
    {
        var c = await EnCalidadAsync(cantidadR: 2m, entregar: 1m, devolver: 0m, trabajar: false);
        using var e = c.X.E;
        var lector = await LectorPlenoAsync(e);
        var orden = c.X.Orden;
        var folio = (await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{orden}", lector)).Propiedad("folio")!;
        string[] datosDeLaOrden = [orden, folio, "Cliente Ficticio Taller", "ECO-1", c.Refaccion, "TAL-CIE-R"];

        // Con solo las líneas ajenas la orden sigue siendo propia: solo el surtido pendiente (que lista partes) debe quedar vacío.
        var rutas = new List<string> { "/api/v1/tal/surtido-pendiente", $"/api/v1/tal/surtido-pendiente?ordenId={orden}" };
        if (variante != SoloLasLineas)
        {
            rutas.AddRange([EscenarioTaller.Ruta, $"{EscenarioTaller.Ruta}?q={folio}", "/api/v1/tal/tablero"]);
        }

        static bool Muestra(RespuestaHttp r, string orden) => r.Texto.Contains(orden, StringComparison.OrdinalIgnoreCase);

        await MoverAsync(e, orden, deEmpresa, variante, regresar: false);
        await (variante == SoloLasLineas
            ? ExigirAjenaAsync(e, "tal_orden_linea", $"orden_id = UUID_TO_BIN('{orden}')", deEmpresa)
            : ExigirAjenaAsync(e, "tal_orden", $"id = UUID_TO_BIN('{orden}')", deEmpresa));
        var foto = await FotoDeTablasAsync(e);
        var fallas = new List<string>();
        foreach (var ruta in rutas)
        {
            var r = await e.ObtenerAsync(ruta, lector);
            var vacia = r.Estado == HttpStatusCode.OK
                && (r.Cuerpo.TryGetProperty("columnas", out var columnas)
                    ? columnas.EnumerateArray().All(col => col.GetProperty("total").GetInt32() == 0 && col.GetProperty("tarjetas").GetArrayLength() == 0)
                    : r.Cuerpo.GetProperty("total").GetInt32() == 0 && r.Cuerpo.GetProperty("datos").GetArrayLength() == 0);
            if (!vacia || datosDeLaOrden.Any(d => r.Texto.Contains(d, StringComparison.OrdinalIgnoreCase)))
            {
                fallas.Add($"{ruta}: {(int)r.Estado} {r.Texto}");
            }
        }

        Assert.True(fallas.Count == 0, "BR-CORE-001 y 002: listas con una orden ajena\n" + string.Join("\n", fallas));
        await ExigirSinCambiosAsync(e, foto);

        await MoverAsync(e, orden, deEmpresa, variante, regresar: true);
        foreach (var ruta in rutas)
        {
            var control = await e.ObtenerAsync(ruta, lector);
            Assert.True(control.Estado == HttpStatusCode.OK && Muestra(control, orden), $"Control {ruta}: {(int)control.Estado} {control.Texto}");
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_LecturasAjenas_la_linea_de_otra_orden_no_se_lee_con_la_orden_propia()
    {
        var c = await EnCalidadAsync(cantidadR: 2m, entregar: 1m, devolver: 0m, trabajar: false);
        using var e = c.X.E;
        var lector = await LectorPlenoAsync(e);
        var (_, unidad) = await c.X.M.OtraUnidadAsync("ECO-OTRA");
        var otra = (await c.X.M.AbiertaAsync(EscenarioTaller.Apertura(c.X.M.Cliente, unidad))).Propiedad("id")!;

        var cruzada = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{otra}/lineas/{c.Refaccion}/entregas", lector);
        Assert.True(cruzada.Estado == HttpStatusCode.NotFound, $"La línea de otra orden debe responder 404, no {(int)cruzada.Estado} {cruzada.Texto}");
        Assert.Equal("core.no_existe", cruzada.Codigo);

        var control = await e.ObtenerAsync($"{EscenarioTaller.Ruta}/{c.X.Orden}/lineas/{c.Refaccion}/entregas", lector);
        Assert.True(control.Estado == HttpStatusCode.OK && Hay(control, "elementos"), control.Texto);
    }
}

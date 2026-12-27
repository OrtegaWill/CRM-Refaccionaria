using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1007 (acta IT-1006, filas TAL 16, 19, 31, 34, 35 y 37; SPEC-TAL-001 §6; BR-CORE-001, BR-CORE-002): las seis rutas que mueven dinero, crédito, autorización o consumo responden 404 core.no_existe
/// y sin efecto cuando la orden es de otra sucursal. Cada una se prueba primero con la orden ajena (estado limpio, así que un 2xx sería un defecto real), luego la orden vuelve a su sucursal y su
/// control propio demuestra que la llamada era válida. Sin efecto: el conteo de filas de todas las tablas y el estado y la versión de la orden no cambian. Literales propios (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    private static async Task<List<string>> TablasConSucursalDeTallerAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = 'sucursal_id' AND table_name LIKE 'tal\\_%'", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            tablas.Add(lector.GetString(0));
        }

        return tablas;
    }

    private static async Task MoverTallerAsync(EscenarioDeSesion e, Guid sucursal)
    {
        foreach (var tabla in await TablasConSucursalDeTallerAsync(e))
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{sucursal}')");
        }
    }

    private static Task<string> EstadoYVersionAsync(EscenarioDeSesion e, string orden) =>
        e.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '/', version) FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    private static Task<int> VersionEnBaseAsync(EscenarioDeSesion e, string orden) => e.ConsultarEscalarAsync<int>($"SELECT version FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    /// <summary>La orden pasa a la otra sucursal, se hace la llamada y se exige 404 core.no_existe sin cambio alguno; la orden vuelve a su sucursal.</summary>
    private static async Task ExigirNoExisteSinEfectoAsync(EscenarioDeSesion e, string orden, Func<Task<RespuestaHttp>> llamada)
    {
        var fotoAntes = await FotoDeTablasAsync(e);
        var estadoAntes = await EstadoYVersionAsync(e, orden);
        await MoverTallerAsync(e, EscenarioDeSesion.OtraSucursalId);
        var r = await llamada();
        await MoverTallerAsync(e, EscenarioDeSesion.SucursalId);
        Assert.True(r.Estado == HttpStatusCode.NotFound, "BR-CORE-001: la orden ajena debe responder 404, no " + r.Estado + " " + r.Texto);
        Assert.Equal("core.no_existe", r.Codigo);
        var fotoDespues = await FotoDeTablasAsync(e);
        // core_idempotencia guarda la respuesta de toda escritura con clave (también el 404): es el registro de la petición, no un efecto sobre la orden.
        var cambios = fotoAntes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la orden ajena no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(estadoAntes, await EstadoYVersionAsync(e, orden));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_19_cobro_complementario_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        _ = await CerradaAsync(c);
        object[] lineas = [new { lineaId = c.Refaccion, cantidad = 3m }];
        var version = await VersionEnBaseAsync(e, c.X.Orden);

        await ExigirNoExisteSinEfectoAsync(e, c.X.Orden, () => ComplementarioAsync(c, lineas, 750m, version: version));

        // Control: la misma llamada con la orden propia llega a la regla (más que lo cobrable), no al 404.
        var control = await ComplementarioAsync(c, lineas, 750m, version: version);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.cobro_complementario.excede"), (control.Estado, control.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_35_entregar_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var quien = await EntregadoresAsync(e);
        _ = await CerradaAsync(c);
        await e.EjecutarAsync($"UPDATE tal_recepcion SET lectura_uso = 1000 WHERE orden_id = UUID_TO_BIN('{c.X.Orden}')");
        var version = await VersionEnBaseAsync(e, c.X.Orden);

        await ExigirNoExisteSinEfectoAsync(e, c.X.Orden, () => EntregarAsync(c, quien.Asesor, 1500m, version: version));

        // Control: con la orden propia y saldo pendiente la entrega pide autorización (428); aún no entrega nada.
        var control = await EntregarAsync(c, quien.Asesor, 1500m, version: version);
        Assert.True(control.Estado == HttpStatusCode.PreconditionRequired, control.Texto);
        Assert.Equal("tal.entrega.sin_pago.autorizar", control.Propiedad("accion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_34_pasar_a_credito_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var quien = await EntregadoresAsync(e);
        _ = await e.LineaOkAsync(await e.UsuarioConLimitesAsync("adminfin", ["fin.credito.administrar"]), c.X.M.Cliente, 5000m, 30);
        var documento = await CerradaAsync(c);
        var version = await VersionEnBaseAsync(e, c.X.Orden);

        // Con la línea de crédito disponible: si la lectura de la orden dejara pasar, el paso a crédito se haría (200).
        await ExigirNoExisteSinEfectoAsync(e, c.X.Orden, () => PasarACreditoAsync(c, quien.Asesor, version));

        // Control: con la orden propia pasa todo el saldo a crédito (200) y deja el documento y la cuenta por cobrar.
        var control = await PasarACreditoAsync(c, quien.Asesor, version);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal((documento, 750m), (control.Propiedad("documentoId"), control.Cuerpo.GetProperty("importeACredito").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND a_credito = 1"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"documento_venta_id = UUID_TO_BIN('{documento}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_37_reingresos_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        _ = await CerradaAsync(c);
        await DevueltaEnVentasAsync(c, 1m);
        var original = await EntregaOriginalAsync(c);
        var version = await VersionEnBaseAsync(e, c.X.Orden);

        await ExigirNoExisteSinEfectoAsync(e, c.X.Orden, () => ReingresarAsync(c, c.X.Jefe, version: version, original: original));

        // Control: con la orden propia y la devolución en VEN, el reingreso entra (201).
        var control = await ReingresarAsync(c, c.X.Jefe, version: version, original: original);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_16_clasificar_consumo_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync(devolver: 0m, trabajar: false);
        using var e = c.X.E;
        var version = await VersionEnBaseAsync(e, c.X.Orden);
        Task<RespuestaHttp> Clasificar() =>
            e.ConClaveAsync(
                HttpMethod.Post, $"{Orden(c.X)}/clasificar-consumo", c.X.Jefe,
                new { consumos = new[] { new { lineaId = c.Refaccion, cantidad = 1m, clasificacion = "cargoInterno", motivo = "Se abrió y no puede volver" } }, autorizacionId = (string?)null, version },
                EscenarioTaller.NuevoId());

        await ExigirNoExisteSinEfectoAsync(e, c.X.Orden, Clasificar);

        // Control: con la orden propia pide la autorización del gerente (428); no clasifica nada todavía.
        var control = await Clasificar();
        Assert.True(control.Estado == HttpStatusCode.PreconditionRequired, control.Texto);
        Assert.Equal("tal.consumo_no_cobrado.autorizar", control.Propiedad("accion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_fila_31_registrar_autorizacion_con_orden_de_otra_sucursal_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync(trabajar: false, devolver: 0m);
        using var e = c.X.E;
        var x = c.X;

        // Otra orden de la misma unidad no cabe (una abierta por unidad): se usa una unidad nueva con su presupuesto enviado y sin decidir.
        var (_, unidad) = await x.M.OtraUnidadAsync("ECO-AJENA");
        var orden = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad))).Propiedad("id")!;
        await Actividades.AceptarAsync(x, orden);
        var concepto = await e.ProductoAsync(x.T, "TAL-AJE-MO", 321.45m, tipo: "servicio");
        var o = Actividades.Orden(x, orden);
        var crear = await e.ConClaveAsync(
            HttpMethod.Post, $"{o}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await Actividades.VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var presupuesto = crear.Cuerpo.GetProperty("version").GetInt32();
        var linea = await e.ConClaveAsync(
            HttpMethod.Post, $"{o}/lineas", x.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo = "manoObra", conceptoId = concepto, cantidad = 1m, version = await Actividades.VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(linea.Estado == HttpStatusCode.Created, linea.Texto);
        var borrador = await e.ObtenerAsync($"{o}/presupuestos/{presupuesto}", x.Jefe);
        var enviado = await e.ConClaveAsync(
            HttpMethod.Post, $"{o}/presupuestos/{presupuesto}/enviar", x.Jefe,
            new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await Actividades.VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] lineas = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var huella = enviado.Propiedad("huella")!;
        var version = await VersionEnBaseAsync(e, orden);
        Task<RespuestaHttp> Decidir() =>
            e.ConClaveAsync(
                HttpMethod.Post, $"{o}/autorizaciones", x.Jefe,
                new
                {
                    autorizacionId = EscenarioTaller.NuevoId(),
                    presupuestoVersion = presupuesto,
                    presupuestoHuella = huella,
                    resultado = "total",
                    lineasAutorizadas = lineas,
                    lineasRechazadas = Array.Empty<string>(),
                    autorizo = "Chofer Ficticio",
                    medio = "telefono",
                    observaciones = "Por llamada",
                    version,
                },
                EscenarioTaller.NuevoId());

        await ExigirNoExisteSinEfectoAsync(e, orden, Decidir);

        // Control: con la orden propia la autorización se registra (201).
        var control = await Decidir();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
    }
}

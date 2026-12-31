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
/// IT-1011 (acta IT-1006, PS-10; SPEC-TAL-001 §6; BR-CORE-001, BR-CORE-002): las seis rutas que mueven dinero, crédito, autorización o consumo responden 404 core.no_existe y sin efecto cuando la
/// orden es de OTRA EMPRESA y de la MISMA sucursal que la sesión. La orden real (todas sus tablas tal_* y los documentos de VEN) cambia de empresa y conserva su sucursal: así el filtro de sucursal
/// no la esconde y solo el filtro por empresa de <c>ConsultarOrdenes.CargarAsync</c> la rechaza (lo que IT-1007, que mueve de sucursal, no demuestra). Después la orden vuelve a su empresa y el control propio
/// demuestra que la llamada era válida. Sin efecto: filas y valores (CHECKSUM) de todas las tablas, salvo el registro de idempotencia, y estado y versión de la orden. Literales propios (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private static async Task<List<string>> TablasConEmpresaAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = 'empresa_id' AND (table_name LIKE 'tal\\_%' OR table_name LIKE 'ven\\_%' OR table_name LIKE 'pos\\_%')", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            tablas.Add(lector.GetString(0));
        }

        return tablas;
    }

    /// <summary>Pasa de empresa lo que pertenece a <paramref name="desde"/> (orden y documentos), sin tocar la sucursal.</summary>
    private static async Task CambiarDeEmpresaAsync(EscenarioDeSesion e, Guid desde, Guid hacia)
    {
        foreach (var tabla in await TablasConEmpresaAsync(e))
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{hacia}') WHERE empresa_id = UUID_TO_BIN('{desde}')");
        }
    }

    private static async Task<int> VersionDeOrdenAsync(EscenarioDeSesion e, string orden) =>
        await e.ConsultarEscalarAsync<int>($"SELECT version FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    private static Task<string> EstadoYVersionDeOrdenAsync(EscenarioDeSesion e, string orden) =>
        e.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '/', version) FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    /// <summary>La orden pasa a otra empresa (misma sucursal), se hace la llamada y se exige 404 core.no_existe sin cambio alguno; la orden vuelve a su empresa.</summary>
    private static async Task ExigirOtraEmpresaNoExisteSinEfectoAsync(EscenarioDeSesion e, string orden, Func<Task<RespuestaHttp>> llamada)
    {
        var fotoAntes = await FotoDeTablasAsync(e);
        var estadoAntes = await EstadoYVersionDeOrdenAsync(e, orden);
        await CambiarDeEmpresaAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraEmpresaId);
        // Es de verdad ajena: la orden ya no está en la empresa de la sesión y sí en la otra, con la sucursal de la sesión.
        Assert.Equal(0, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{orden}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        RespuestaHttp r;
        try
        {
            r = await llamada();
        }
        finally
        {
            await CambiarDeEmpresaAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.EmpresaId);
        }

        Assert.True(r.Estado == HttpStatusCode.NotFound, "BR-CORE-001: la orden de otra empresa debe responder 404, no " + r.Estado + " " + r.Texto);
        Assert.Equal("core.no_existe", r.Codigo);
        var fotoDespues = await FotoDeTablasAsync(e);
        // core_idempotencia guarda la respuesta de toda escritura con clave (también el 404): es el registro de la petición, no un efecto sobre la orden.
        var cambios = fotoAntes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la orden de otra empresa no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(estadoAntes, await EstadoYVersionDeOrdenAsync(e, orden));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenDeOtraEmpresaEnRutasDeDinero_fila_19_cobro_complementario_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        _ = await CerradaAsync(c);
        object[] lineas = [new { lineaId = c.Refaccion, cantidad = 3m }];
        var version = await VersionDeOrdenAsync(e, c.X.Orden);

        await ExigirOtraEmpresaNoExisteSinEfectoAsync(e, c.X.Orden, () => ComplementarioAsync(c, lineas, 750m, version: version));

        // Control: la misma llamada con la orden propia llega a la regla (más que lo cobrable), no al 404.
        var control = await ComplementarioAsync(c, lineas, 750m, version: version);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.cobro_complementario.excede"), (control.Estado, control.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenDeOtraEmpresaEnRutasDeDinero_fila_35_entregar_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var quien = await EntregadoresAsync(e);
        _ = await CerradaAsync(c);
        await e.EjecutarAsync($"UPDATE tal_recepcion SET lectura_uso = 1000 WHERE orden_id = UUID_TO_BIN('{c.X.Orden}')");
        var version = await VersionDeOrdenAsync(e, c.X.Orden);

        await ExigirOtraEmpresaNoExisteSinEfectoAsync(e, c.X.Orden, () => EntregarAsync(c, quien.Asesor, 1500m, version: version));

        // Control: con la orden propia y saldo pendiente la entrega pide autorización (428); aún no entrega nada.
        var control = await EntregarAsync(c, quien.Asesor, 1500m, version: version);
        Assert.True(control.Estado == HttpStatusCode.PreconditionRequired, control.Texto);
        Assert.Equal("tal.entrega.sin_pago.autorizar", control.Propiedad("accion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenDeOtraEmpresaEnRutasDeDinero_fila_34_pasar_a_credito_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var quien = await EntregadoresAsync(e);
        _ = await e.LineaOkAsync(await e.UsuarioConLimitesAsync("adminfin", ["fin.credito.administrar"]), c.X.M.Cliente, 5000m, 30);
        var documento = await CerradaAsync(c);
        var version = await VersionDeOrdenAsync(e, c.X.Orden);

        // Con la línea de crédito dada de alta, el control posterior pasa a crédito (200). Con la orden ajena sin el filtro por empresa esta fila da 422 tal.credito.sin_documento (los documentos de VEN también cambiaron de empresa), no 200.
        await ExigirOtraEmpresaNoExisteSinEfectoAsync(e, c.X.Orden, () => PasarACreditoAsync(c, quien.Asesor, version));

        // Control: con la orden propia pasa todo el saldo a crédito (200) y deja el documento y la cuenta por cobrar.
        var control = await PasarACreditoAsync(c, quien.Asesor, version);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal((documento, 750m), (control.Propiedad("documentoId"), control.Cuerpo.GetProperty("importeACredito").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND a_credito = 1"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"documento_venta_id = UUID_TO_BIN('{documento}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenDeOtraEmpresaEnRutasDeDinero_fila_37_reingresos_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        _ = await CerradaAsync(c);
        await DevueltaEnVentasAsync(c, 1m);
        var original = await EntregaOriginalAsync(c);
        var version = await VersionDeOrdenAsync(e, c.X.Orden);

        await ExigirOtraEmpresaNoExisteSinEfectoAsync(e, c.X.Orden, () => ReingresarAsync(c, c.X.Jefe, version: version, original: original));

        // Control: con la orden propia y la devolución en VEN, el reingreso entra (201).
        var control = await ReingresarAsync(c, c.X.Jefe, version: version, original: original);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenDeOtraEmpresaEnRutasDeDinero_fila_16_clasificar_consumo_con_orden_de_otra_empresa_responde_404_sin_efecto()
    {
        var c = await EnCalidadAsync(devolver: 0m, trabajar: false);
        using var e = c.X.E;
        var version = await VersionDeOrdenAsync(e, c.X.Orden);
        Task<RespuestaHttp> Clasificar() =>
            e.ConClaveAsync(
                HttpMethod.Post, $"{Orden(c.X)}/clasificar-consumo", c.X.Jefe,
                new { consumos = new[] { new { lineaId = c.Refaccion, cantidad = 1m, clasificacion = "cargoInterno", motivo = "Se abrió y no puede volver" } }, autorizacionId = (string?)null, version },
                EscenarioTaller.NuevoId());

        await ExigirOtraEmpresaNoExisteSinEfectoAsync(e, c.X.Orden, Clasificar);

        // Control: con la orden propia pide la autorización del gerente (428); no clasifica nada todavía.
        var control = await Clasificar();
        Assert.True(control.Estado == HttpStatusCode.PreconditionRequired, control.Texto);
        Assert.Equal("tal.consumo_no_cobrado.autorizar", control.Propiedad("accion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_OrdenDeOtraEmpresaEnRutasDeDinero_fila_31_registrar_autorizacion_con_orden_de_otra_empresa_responde_404_sin_efecto()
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
        var version = await VersionDeOrdenAsync(e, orden);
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

        await ExigirOtraEmpresaNoExisteSinEfectoAsync(e, orden, Decidir);

        // Control: con la orden propia la autorización se registra (201).
        var control = await Decidir();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
    }
}

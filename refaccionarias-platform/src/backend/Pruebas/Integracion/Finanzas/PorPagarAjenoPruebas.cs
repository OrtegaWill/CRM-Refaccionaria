using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// Aislamiento de las cuentas por pagar (documentos, programación, estado de cuenta, pagos a proveedor y su reversa) con recurso real de OTRA SUCURSAL (misma empresa) y
/// de OTRA EMPRESA (misma sucursal), por separado (BR-CORE-001, BR-CORE-002, BR-CORE-004; SPEC-FIN-002; IT-1095). El proveedor es el mismo y propio en las dos partes, para
/// que solo el filtro de empresa o sucursal deje fuera lo ajeno. Ninguna de estas rutas filtra por persona. Datos ficticios.
/// </summary>
public sealed class PorPagarAjenoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string PorPagarRuta = "/api/v1/fin/por-pagar";
    private const string PagosRuta = "/api/v1/fin/pagos-proveedor";

    private sealed record Juego(Guid Documento, string Pago, Guid Favor, int VersionDeDocumento, int VersionDePago);

    private sealed record Mundo(EscenarioDeSesion E, string Admin, string Proveedor, string Motivo, Juego Propio, Juego Ajeno, Guid Autorizacion);

    private static string B(object id) => $"UUID_TO_BIN('{id}')";

    private static async Task<(string Id, int Version)> PagoAsync(EscenarioDeSesion e, string admin, string proveedor, string forma, Guid documento, decimal importe)
    {
        var r = await e.PublicarAsync(PagosRuta, admin, new { pagoId = Guid.CreateVersion7(), proveedorId = proveedor, formaPagoId = forma, importe, aplicaciones = new[] { new { documentoPorPagarId = documento, importe } } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (r.Propiedad("id")!, r.Cuerpo.GetProperty("version").GetInt32());
    }

    private static async Task<Juego> JuegoAsync(EscenarioDeSesion e, string admin, string proveedor, string forma, string folio, decimal importe, decimal pagado, decimal aFavor)
    {
        var documento = await e.DocumentoAsync(admin, proveedor, importe, folio, PorPagarEscenario.Base.AddDays(5));
        var (pago, versionDePago) = await PagoAsync(e, admin, proveedor, forma, documento, pagado);
        var favor = await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), aFavor, CancellationToken.None));
        Assert.True(favor.EsCorrecto, favor.Error?.Codigo);
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM fin_documento_pagar WHERE id = {B(documento)}");
        return new Juego(documento, pago, favor.Valor.SaldoFavorId, version, versionDePago);
    }

    private static object Reversa(Mundo m, int version, Guid autorizacion) => new { operacionId = Guid.CreateVersion7(), motivoId = m.Motivo, version, autorizacionId = autorizacion };

    private async Task<Mundo> CrearAsync()
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var supervisor = await e.UsuarioCxpAsync("supervisor", PermisosDeFinanzas.CxpAutorizarReversa);
        await e.SerieAsync(admin, "fin.pago_proveedor");
        var forma = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "TRF", descripcion = "Transferencia ficticia", tipo = "formaPagoProveedor" });
        Assert.True(forma.Estado == HttpStatusCode.Created, forma.Texto);
        var motivo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "ERR", descripcion = "Pago capturado por error", tipo = "reversaPagoProveedor" });
        Assert.True(motivo.Estado == HttpStatusCode.Created, motivo.Texto);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Compartido");
        var propio = await JuegoAsync(e, admin, proveedor, forma.Propiedad("id")!, "PROPIO-A", 1000m, 111.11m, 13.13m);
        var ajeno = await JuegoAsync(e, admin, proveedor, forma.Propiedad("id")!, "SEPARADO-B", 2417.63m, 417.21m, 77.77m);

        // La reversa del pago que será ajeno queda autorizada por otra persona antes de moverlo: así el filtro es la única causa del rechazo (BR-CORE-004).
        var pide = await e.PublicarAsync($"{PagosRuta}/{ajeno.Pago}/revertir", admin, new { operacionId = Guid.CreateVersion7(), motivoId = motivo.Propiedad("id"), version = ajeno.VersionDePago });
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var autorizacion = Guid.Parse(pide.Propiedad("solicitudId")!);
        await e.AprobarAsync(supervisor, autorizacion);
        return new Mundo(e, admin, proveedor, motivo.Propiedad("id")!, propio, ajeno, autorizacion);
    }

    private static (string Tabla, string Condicion)[] FilasAjenas(Mundo m) =>
    [
        ("fin_documento_pagar", $"id = {B(m.Ajeno.Documento)}"),
        ("fin_pago_proveedor", $"id = {B(m.Ajeno.Pago)}"),
        ("fin_pago_proveedor_aplicacion", $"documento_pagar_id = {B(m.Ajeno.Documento)}"),
        ("fin_saldo_favor_proveedor", $"id = {B(m.Ajeno.Favor)}"),
    ];

    /// <summary>Mueve lo ajeno y comprueba que quedó de verdad allá: sin esto, un 404 o una lista sin el dato no probaría nada.</summary>
    private static async Task MoverAsync(Mundo m, Guid empresa, Guid sucursal)
    {
        foreach (var (tabla, condicion) in FilasAjenas(m))
        {
            await m.E.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE {tabla} SET empresa_id = {B(empresa)}, sucursal_id = {B(sucursal)} WHERE {condicion}; SET foreign_key_checks = 1");
            var total = await m.E.ContarAsync(tabla, condicion);
            var alla = await m.E.ContarAsync(tabla, $"{condicion} AND empresa_id = {B(empresa)} AND sucursal_id = {B(sucursal)}");
            Assert.True(total > 0 && alla == total, $"{tabla}: {alla} de {total} filas quedaron en el destino");
        }
    }

    /// <summary>Filas y suma de verificación de todas las tablas. <c>core_idempotencia</c> se excluye: guarda la clave de cada petición de escritura, también la rechazada.</summary>
    private static async Task<SortedDictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    private static async Task<JsonElement> LeerAsync(Mundo m, string ruta)
    {
        var r = await m.E.ObtenerAsync(ruta, m.Admin);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {r.Numero} {r.Texto}");
        return r.Cuerpo;
    }

    private static decimal Cifra(JsonElement donde, string campo) => donde.GetProperty(campo).GetDecimal();

    private static IEnumerable<Guid> Ids(JsonElement lista, string campo = "id") => lista.EnumerateArray().Select(d => d.GetProperty(campo).GetGuid());

    /// <summary>El cuerpo del error sin los campos propios de cada petición.</summary>
    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join(
            "|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    private static void ExigirNoExiste(string que, RespuestaHttp ajeno, RespuestaHttp inexistente)
    {
        Assert.True(ajeno.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 {que}: {ajeno.Numero} {ajeno.Texto}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
        Assert.Equal("core.no_existe", ajeno.Codigo);
        Assert.Equal(CuerpoEstable(inexistente), CuerpoEstable(ajeno));
    }

    private static async Task ExigirLecturasSinLoAjenoAsync(Mundo m)
    {
        // Lista de documentos por pagar: total y datos.
        var lista = await LeerAsync(m, PorPagarRuta);
        Assert.True(lista.GetProperty("total").GetInt32() == 1, $"BR-CORE-001 total de por pagar: {lista.GetRawText()}");
        Assert.True(Ids(lista.GetProperty("datos")).SequenceEqual([m.Propio.Documento]), $"BR-CORE-001 datos de por pagar: {lista.GetRawText()}");
        Assert.Equal(888.89m, Cifra(lista.GetProperty("datos")[0], "saldo"));
        Assert.DoesNotContain("SEPARADO-B", lista.GetRawText(), StringComparison.Ordinal);

        // Detalle del documento.
        ExigirNoExiste(
            "documento", await m.E.ObtenerAsync($"{PorPagarRuta}/{m.Ajeno.Documento}", m.Admin), await m.E.ObtenerAsync($"{PorPagarRuta}/{Guid.CreateVersion7()}", m.Admin));
        var detalle = await LeerAsync(m, $"{PorPagarRuta}/{m.Propio.Documento}");
        Assert.Equal(1000m, Cifra(detalle, "importe"));
        Assert.Equal(888.89m, Cifra(detalle, "saldo"));

        // Estado de cuenta del proveedor propio: movimientos (cargo y abono), saldo, documentos abiertos y saldo a favor.
        var cuenta = await LeerAsync(m, $"{PorPagarRuta}/estado-cuenta/{m.Proveedor}");
        var movimientos = cuenta.GetProperty("movimientos").EnumerateArray().ToList();
        Assert.True(
            movimientos.Select(x => x.GetProperty("documento").GetProperty("id").GetGuid()).All(id => id == m.Propio.Documento) && movimientos.Count == 2,
            $"BR-CORE-001 movimientos del estado de cuenta: {cuenta.GetRawText()}");
        Assert.Equal([1000m, 0m], movimientos.Select(x => Cifra(x, "cargo")));
        Assert.Equal([0m, 111.11m], movimientos.Select(x => Cifra(x, "abono")));
        Assert.Equal(888.89m, Cifra(cuenta, "saldoFinal"));
        Assert.True(Ids(cuenta.GetProperty("documentosAbiertos")).SequenceEqual([m.Propio.Documento]), $"BR-CORE-001 documentos abiertos: {cuenta.GetRawText()}");
        var aFavor = Cifra(cuenta.GetProperty("saldosFavor"), "saldo");
        Assert.True(aFavor == 13.13m, $"BR-CORE-001 saldo a favor del estado de cuenta: {aFavor}");

        // Lista de pagos: total, datos y saldo del proveedor.
        var pagos = await LeerAsync(m, PagosRuta);
        Assert.True(pagos.GetProperty("total").GetInt32() == 1, $"BR-CORE-001 total de pagos: {pagos.GetRawText()}");
        Assert.True(Ids(pagos.GetProperty("datos")).SequenceEqual([Guid.Parse(m.Propio.Pago)]), $"BR-CORE-001 datos de pagos: {pagos.GetRawText()}");
        Assert.Equal(111.11m, Cifra(pagos.GetProperty("datos")[0], "importe"));

        // Detalle del pago.
        ExigirNoExiste("pago", await m.E.ObtenerAsync($"{PagosRuta}/{m.Ajeno.Pago}", m.Admin), await m.E.ObtenerAsync($"{PagosRuta}/{Guid.CreateVersion7()}", m.Admin));
        var pago = await LeerAsync(m, $"{PagosRuta}/{m.Propio.Pago}");
        Assert.Equal(111.11m, Cifra(pago, "importe"));
        var adeudo = Cifra(pago, "saldoProveedor");
        Assert.True(adeudo == 888.89m, $"BR-CORE-001 saldo del proveedor en el pago: {adeudo}");
    }

    private static async Task ExigirEscriturasSinEfectoAsync(Mundo m)
    {
        var programacion = new { fechaProgramada = "2026-02-01", version = m.Ajeno.VersionDeDocumento };
        var programa = await m.E.ReemplazarAsync($"{PorPagarRuta}/{m.Ajeno.Documento}/programacion", m.Admin, programacion);
        ExigirNoExiste("programación", programa, await m.E.ReemplazarAsync($"{PorPagarRuta}/{Guid.CreateVersion7()}/programacion", m.Admin, programacion));

        var reversa = await m.E.PublicarAsync($"{PagosRuta}/{m.Ajeno.Pago}/revertir", m.Admin, Reversa(m, m.Ajeno.VersionDePago, m.Autorizacion));
        ExigirNoExiste("reversa", reversa, await m.E.PublicarAsync($"{PagosRuta}/{Guid.CreateVersion7()}/revertir", m.Admin, Reversa(m, m.Ajeno.VersionDePago, m.Autorizacion)));
    }

    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task BR_CORE_001_por_pagar_y_pagos_ajenos_no_se_ven_ni_se_tocan(string variante)
    {
        var m = await CrearAsync();
        using var e = m.E;
        var (empresa, sucursal) = variante == "otra_sucursal"
            ? (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId)
            : (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId);
        await MoverAsync(m, empresa, sucursal);
        var antes = await FotoDeTablasAsync(e);

        await ExigirLecturasSinLoAjenoAsync(m);
        Assert.Equal(antes, await FotoDeTablasAsync(e));

        await ExigirEscriturasSinEfectoAsync(m);
        Assert.Equal(antes, await FotoDeTablasAsync(e));

        // Control: el mismo recurso, devuelto, con las mismas peticiones y la misma autorización.
        await MoverAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        Assert.Equal(2, (await LeerAsync(m, PorPagarRuta)).GetProperty("total").GetInt32());
        Assert.Equal(2, (await LeerAsync(m, PagosRuta)).GetProperty("total").GetInt32());
        var cuenta = await LeerAsync(m, $"{PorPagarRuta}/estado-cuenta/{m.Proveedor}");
        Assert.Equal(2889.31m, Cifra(cuenta, "saldoFinal"));
        Assert.Equal(90.90m, Cifra(cuenta.GetProperty("saldosFavor"), "saldo"));
        Assert.Equal(2000.42m, Cifra(await LeerAsync(m, $"{PorPagarRuta}/{m.Ajeno.Documento}"), "saldo"));
        Assert.Equal(417.21m, Cifra(await LeerAsync(m, $"{PagosRuta}/{m.Ajeno.Pago}"), "importe"));

        var programa = await e.ReemplazarAsync($"{PorPagarRuta}/{m.Ajeno.Documento}/programacion", m.Admin, new { fechaProgramada = "2026-02-01", version = m.Ajeno.VersionDeDocumento });
        Assert.True(programa.Estado == HttpStatusCode.OK, programa.Texto);
        Assert.Equal("2026-02-01", programa.Propiedad("fechaProgramada"));

        var reversa = await e.PublicarAsync($"{PagosRuta}/{m.Ajeno.Pago}/revertir", m.Admin, Reversa(m, m.Ajeno.VersionDePago, m.Autorizacion));
        Assert.True(reversa.Estado == HttpStatusCode.OK, reversa.Texto);
        Assert.Equal("revertido", reversa.Propiedad("estado"));
        Assert.Equal(2417.63m, Cifra(await LeerAsync(m, $"{PorPagarRuta}/{m.Ajeno.Documento}"), "saldo"));
    }
}

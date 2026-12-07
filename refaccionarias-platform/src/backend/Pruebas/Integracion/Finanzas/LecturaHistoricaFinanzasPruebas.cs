using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// Lecturas históricas de FIN con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-260; DEC-224, H-23 A; IT-362).
/// Las 7 rutas «Sí» y las 3 consultas de saldos iniciales responden con su permiso y no sin él, sin mostrar lo de otra empresa (el crédito es de la empresa: no se acota por sucursal);
/// todo lo demás de FIN sigue en 403 <c>core.modulo.deshabilitado</c>. Rutas y códigos con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaFinanzasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>La lista aprobada de FIN (DEC-212, más los <c>GET /saldos-iniciales*</c> de DEC-224, H-23 A): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/fin/abonos",
        "/api/v1/fin/abonos/{id:guid}",
        "/api/v1/fin/creditos/{terceroId:guid}",
        "/api/v1/fin/por-cobrar",
        "/api/v1/fin/por-cobrar/estado-cuenta/{terceroId:guid}",
        "/api/v1/fin/por-cobrar/{id:guid}",
        "/api/v1/fin/saldos-favor",
        "/api/v1/fin/saldos-iniciales",
        "/api/v1/fin/saldos-iniciales/plantilla",
        "/api/v1/fin/saldos-iniciales/{id:guid}",
    ];

    private sealed record Registros(string Documento, string Abono, string SaldoFavor);

    /// <summary>Una venta a crédito saldada con un abono mayor, que deja un saldo a favor.</summary>
    private static async Task<Registros> RegistrarAsync(EscenarioDeSesion e, string admin, string cliente, int numero, decimal importe)
    {
        var documento = await e.VentaConFolioAsync(admin, cliente, importe, numero);
        var abono = await e.AbonarAsync(admin, cliente, importe + 41.37m, excedente: ExcedenteDeAbono.SaldoFavor);
        Assert.True(abono.EsCorrecto, abono.Error?.Codigo);
        var leido = await e.ObtenerAsync($"/api/v1/fin/abonos/{abono.Valor.Id}", admin);
        Assert.True(leido.Estado == HttpStatusCode.OK, leido.Texto);
        return new Registros(documento.DocumentoPorCobrarId.ToString(), abono.Valor.Id.ToString(), leido.Cuerpo.GetProperty("saldoFavor").GetProperty("id").GetString()!);
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_FIN_apagado_las_siete_lecturas_responden_con_su_permiso_sin_el_no_y_sin_datos_de_otra_empresa()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var lector = await e.UsuarioFinAsync("lector", PermisosDeFinanzas.CreditoAdministrar, PermisosDeFinanzas.AbonoRegistrar);
        var sinPermisos = await e.UsuarioFinAsync("nadie", PermisosDeCore.ParametroEditar);
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente Histórico Ficticio"), 10_000m, 30);
        var clienteAjeno = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente de Otra Empresa Ficticio"), 10_000m, 30);
        var propios = await RegistrarAsync(e, admin, cliente, 1, 300m);

        // De otra empresa: unos registros que conservan el mismo cliente (la consulta por cliente no debe traerlos) y un cliente entero con su línea.
        var ajenos = await RegistrarAsync(e, admin, cliente, 2, 217.19m);
        var destino = $"SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')";
        await e.EjecutarAsync(
            $"SET foreign_key_checks = 0; UPDATE fin_documento_cobrar {destino} WHERE id = UUID_TO_BIN('{ajenos.Documento}'); UPDATE fin_abono_aplicacion {destino} WHERE documento_cobrar_id = UUID_TO_BIN('{ajenos.Documento}'); "
            + $"UPDATE fin_abono {destino} WHERE id = UUID_TO_BIN('{ajenos.Abono}'); UPDATE fin_saldo_favor {destino} WHERE id = UUID_TO_BIN('{ajenos.SaldoFavor}'); "
            + $"UPDATE ter_tercero {destino} WHERE id = UUID_TO_BIN('{clienteAjeno}'); UPDATE fin_linea_credito {destino} WHERE tercero_id = UUID_TO_BIN('{clienteAjeno}'); SET foreign_key_checks = 1");

        // Apagado de verdad (H4): FIN no se deshabilita con saldos abiertos.
        await e.EjecutarAsync("UPDATE fin_documento_cobrar SET saldo = 0, estado = 'saldado'; UPDATE fin_saldo_favor SET saldo = 0");
        await ModulosApagados.DeshabilitarAsync(e, "fin");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'fin' AND habilitado = 0"));

        foreach (var ruta in new[]
        {
            "/api/v1/fin/por-cobrar", $"/api/v1/fin/por-cobrar/estado-cuenta/{cliente}", $"/api/v1/fin/por-cobrar/{propios.Documento}", "/api/v1/fin/abonos",
            $"/api/v1/fin/abonos/{propios.Abono}", $"/api/v1/fin/saldos-favor?terceroId={cliente}", $"/api/v1/fin/creditos/{cliente}",
        })
        {
            var leida = await e.ObtenerAsync(ruta, lector);
            Assert.True(leida.Estado == HttpStatusCode.OK, $"{ruta}: {leida.Numero} {leida.Texto}");

            var negada = await e.ObtenerAsync(ruta, sinPermisos);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }

        foreach (var (lista, propio, ajeno) in new[]
        {
            ("/api/v1/fin/por-cobrar", propios.Documento, ajenos.Documento),
            ($"/api/v1/fin/por-cobrar/estado-cuenta/{cliente}", propios.Documento, ajenos.Documento),
            ("/api/v1/fin/abonos", propios.Abono, ajenos.Abono),
            ($"/api/v1/fin/saldos-favor?terceroId={cliente}", propios.SaldoFavor, ajenos.SaldoFavor),
        })
        {
            var texto = (await e.ObtenerAsync(lista, lector)).Texto;
            Assert.True(texto.Contains(propio, StringComparison.Ordinal), $"{lista}: {texto}");
            Assert.DoesNotContain(ajeno, texto, StringComparison.Ordinal);
        }

        foreach (var ruta in new[]
        {
            $"/api/v1/fin/por-cobrar/{ajenos.Documento}", $"/api/v1/fin/abonos/{ajenos.Abono}", $"/api/v1/fin/por-cobrar/estado-cuenta/{clienteAjeno}", $"/api/v1/fin/creditos/{clienteAjeno}",
        })
        {
            var ajena = await e.ObtenerAsync(ruta, lector);
            Assert.True(ajena.Estado == HttpStatusCode.NotFound, $"{ruta}: {ajena.Numero} {ajena.Texto}");
        }

        // Todo lo demás de FIN sigue negado: el cambio de línea (comparte permiso con su lectura, H1), la carga y las dos reversas de saldos iniciales (4) y, desde IT-394 (SPEC-FIN-002),
        // las tres rutas de por pagar (GET lista, GET detalle y PUT programación) y, desde IT-401 (SPEC-FIN-002), las cuatro de pagos a proveedores (POST pago, GET lista, GET detalle y POST reversa) y, desde IT-407 (SPEC-FIN-002), las cinco del saldo a favor de proveedor y el estado de cuenta (GET lista, GET detalle, POST aplicar, POST reversa de la aplicación y GET estado de cuenta). Las lecturas de por pagar no están en la lista aprobada por DEC-212: la lista no crece sin decisión de negocio.
        Assert.Equal(16, await ModulosApagados.ExigirRutasNegadasAsync(e, admin, "fin"));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_224_H_23_con_FIN_apagado_las_consultas_de_saldos_iniciales_responden_solo_con_su_permiso_y_sin_datos_de_otra_empresa()
    {
        const string Ruta = "/api/v1/fin/saldos-iniciales";
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin", [.. EscenarioFinanzas.Todos, "fin.saldo_inicial.cargar"]);
        var cartera = await e.UsuarioFinAsync("cartera", "fin.saldo_inicial.cargar");
        var lector = await e.UsuarioFinAsync("lector", PermisosDeFinanzas.CreditoAdministrar, PermisosDeFinanzas.AbonoRegistrar);
        var cliente = await e.ClienteAsync(admin, "Cliente de Saldo Inicial Ficticio");
        await e.EjecutarAsync($"UPDATE ter_tercero SET clave_externa = 'CL-H' WHERE id = UUID_TO_BIN('{cliente}')");
        var propia = await CargarAsync(e, admin, "HIS-1", "2417.63", "55.55");
        var ajena = await CargarAsync(e, admin, "HIS-2", "1308.29", "41.37");
        await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE fin_saldo_inicial_carga SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{ajena}'); "
            + $"UPDATE fin_saldo_inicial_partida SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE carga_id = UUID_TO_BIN('{ajena}'); SET foreign_key_checks = 1");

        await e.EjecutarAsync("UPDATE fin_documento_cobrar SET saldo = 0, estado = 'saldado'; UPDATE fin_saldo_favor SET saldo = 0");
        await ModulosApagados.DeshabilitarAsync(e, "fin");

        foreach (var ruta in new[] { Ruta + "/plantilla", Ruta, $"{Ruta}/{propia}" })
        {
            var leida = await e.ObtenerAsync(ruta, cartera);
            Assert.True(leida.Estado == HttpStatusCode.OK, $"{ruta}: {leida.Numero} {leida.Texto}");

            var negada = await e.ObtenerAsync(ruta, lector);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }

        // Cada simulación deja su propio registro: la lista se acota a las aplicadas, una propia y la otra de la otra empresa.
        var lista = await e.ObtenerAsync(Ruta + "?estado=aplicada", cartera);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Contains(propia, lista.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(ajena, lista.Texto, StringComparison.Ordinal);
        Assert.Equal(2, (await e.ObtenerAsync($"{Ruta}/{propia}", cartera)).Cuerpo.GetProperty("partidas").GetArrayLength());
        var deOtra = await e.ObtenerAsync($"{Ruta}/{ajena}", cartera);
        Assert.True(deOtra.Estado == HttpStatusCode.NotFound, $"{deOtra.Numero} {deOtra.Texto}");
    }

    /// <summary>Simula y aplica un archivo de un cargo y un saldo a favor del cliente <c>CL-H</c>; devuelve el identificador de la carga.</summary>
    private static async Task<string> CargarAsync(EscenarioDeSesion e, string token, string referencia, string porCobrar, string aFavor)
    {
        var archivo = Encoding.UTF8.GetBytes(
            $"cliente,tipo,referencia,fecha_documento,vence,saldo,observaciones\r\nCL-H,cargo,{referencia},2026-09-01,2026-10-01,{porCobrar},\r\nCL-H,favor,{referencia},,,{aFavor},\r\n");

        async Task<JsonElement> EnviarAsync(HttpStatusCode esperado, params (string Campo, string Valor)[] campos)
        {
            using var contenido = new MultipartFormDataContent { { new ByteArrayContent(archivo), "archivo", "saldos.csv" }, { new StringContent("2026-11-30"), "fechaCorte" } };
            foreach (var (campo, valor) in campos)
            {
                contenido.Add(new StringContent(valor), campo);
            }

            using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/fin/saldos-iniciales") { Content = contenido };
            peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
            peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            using var respuesta = await e.Cliente.SendAsync(peticion);
            var texto = await respuesta.Content.ReadAsStringAsync();
            Assert.True(respuesta.StatusCode == esperado, texto);
            return JsonElement.Parse(texto);
        }

        var huella = (await EnviarAsync(HttpStatusCode.OK, ("simular", "true"))).GetProperty("huella").GetString()!;
        var aplicada = await EnviarAsync(HttpStatusCode.Created, ("simular", "false"), ("huella", huella), ("totalPorCobrarEsperado", porCobrar), ("totalAFavorEsperado", aFavor));
        return aplicada.GetProperty("id").GetString()!;
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_DEC_224_las_rutas_marcadas_de_FIN_son_exactamente_las_diez_aprobadas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/fin/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-001 §14 (DEC-207; IT-231): saldos iniciales de cartera, criterios CA-SI-1 a CA-SI-4 y casos de §14.8. Literales propios (L4). Datos ficticios; hoy es 2026-11-30.</summary>
public sealed class SaldosInicialesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/fin/saldos-iniciales";
    private const string Corte = "2026-11-30";
    private const string Encabezado = "cliente,tipo,referencia,fecha_documento,vence,saldo,observaciones";

    private static readonly string[] Permisos = [.. EscenarioFinanzas.Todos, "fin.saldo_inicial.cargar", "fin.saldo_inicial.autorizar_reversa"];

    private sealed record Base(EscenarioDeSesion E, string Admin, string Jefe, string C1, string C2, string C3) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    /// <summary>Tres clientes con clave externa; el primero con línea de 100000, el segundo con línea de 100 y el tercero sin línea.</summary>
    private async Task<Base> BaseAsync()
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin", Permisos);
        var jefe = await e.UsuarioFinAsync("jefe", Permisos);
        await e.SerieDeAbonosAsync(admin);
        var c1 = await ClienteConClaveAsync(e, admin, "Cliente Uno", "CL-1");
        var c2 = await ClienteConClaveAsync(e, admin, "Cliente Dos", "CL-2");
        var c3 = await ClienteConClaveAsync(e, admin, "Cliente Tres", "CL-3");
        _ = await e.LineaOkAsync(admin, c1, 100_000m, 30);
        _ = await e.LineaOkAsync(admin, c2, 100m, 30);
        return new Base(e, admin, jefe, c1, c2, c3);
    }

    private static async Task<string> ClienteConClaveAsync(EscenarioDeSesion e, string token, string nombre, string clave)
    {
        var id = await e.ClienteAsync(token, nombre);
        await e.EjecutarAsync($"UPDATE ter_tercero SET clave_externa = '{clave}' WHERE id = UUID_TO_BIN('{id}')");
        return id;
    }

    private static byte[] Csv(params string[] renglones) => Encoding.UTF8.GetBytes(Encabezado + "\r\n" + string.Join("\r\n", renglones) + "\r\n");

    /// <summary>Un archivo correcto: por cobrar 2417.63 + 300.07 + 80.00 = 2797.70; a favor 55.55.</summary>
    private static byte[] Correcto() => Csv(
        "CL-1,cargo,ANT-1,2026-09-01,2026-10-01,2417.63,",
        "cl-2,cargo,ANT-2,2026-11-20,2026-12-20,300.07,nota",
        "CL-3,cargo,ANT-3,2026-11-25,2026-12-25,80.00,",
        "CL-1,favor,ANT-1,,,55.55,");

    private static async Task<RespuestaHttp> EnviarAsync(
        EscenarioDeSesion e, string token, byte[] bytes, bool simular, string? huella = null, string? porCobrar = null, string? aFavor = null, string corte = Corte, string? clave = null,
        IReadOnlyDictionary<string, string>? mas = null, string? terminal = null)
    {
        using var contenido = new MultipartFormDataContent();
        contenido.Add(new ByteArrayContent(bytes), "archivo", "saldos.csv");
        var campos = new Dictionary<string, string?> { ["simular"] = simular ? "true" : "false", ["fechaCorte"] = corte, ["huella"] = huella, ["totalPorCobrarEsperado"] = porCobrar, ["totalAFavorEsperado"] = aFavor };
        foreach (var (k, v) in mas ?? new Dictionary<string, string>())
        {
            campos[k] = v;
        }

        foreach (var (k, v) in campos.Where(c => c.Value is not null))
        {
            contenido.Add(new StringContent(v!), k);
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", terminal ?? EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", clave ?? Guid.NewGuid().ToString("N"));
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.StartsWith('{') ? JsonElement.Parse(texto) : null, respuesta);
    }

    private static async Task<string> HuellaAsync(EscenarioDeSesion e, string token, byte[] bytes)
    {
        var r = await EnviarAsync(e, token, bytes, true);
        Assert.True(r.Estado == HttpStatusCode.OK && r.Cuerpo.GetProperty("filasConError").GetInt32() == 0, r.Texto);
        return r.Propiedad("huella")!;
    }

    private static async Task<RespuestaHttp> AplicarOkAsync(EscenarioDeSesion e, string token, byte[] bytes, string porCobrar, string aFavor)
    {
        var r = await EnviarAsync(e, token, bytes, false, await HuellaAsync(e, token, bytes), porCobrar, aFavor);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r;
    }

    private static async Task<(long Documentos, long Favores, long Partidas, long Bitacora, long Eventos)> HuellasDeEscrituraAsync(EscenarioDeSesion e) =>
        (await e.ContarAsync("fin_documento_cobrar"), await e.ContarAsync("fin_saldo_favor"), await e.ContarAsync("fin_saldo_inicial_partida"),
            await e.ContarAsync("core_bitacora", "entidad LIKE 'fin%saldo%' OR entidad = 'fin_documento_cobrar'"),
            await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'fin.documento%' OR tipo LIKE 'fin.saldo%' OR tipo LIKE 'fin.aplicacion%'"));

    private static List<(int Fila, string Codigo)> Filas(JsonElement cuerpo, string lista) =>
        [.. cuerpo.GetProperty(lista).EnumerateArray().Select(x => (x.GetProperty("fila").GetInt32(), x.GetProperty("codigo").GetString()!))];

    private static decimal Importe(RespuestaHttp r, string nombre) => r.Cuerpo.GetProperty(nombre).GetDecimal();

    private static async Task SinDiferenciasAsync(EscenarioDeSesion e)
    {
        var r = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().VerificarSaldosAsync(CancellationToken.None));
        Assert.All(r, x => Assert.Equal(0, x.Diferencias));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    private static async Task<string> MotivoAsync(EscenarioDeSesion e, string token, string tipo = "reversaSaldoInicial", string clave = "RSI")
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave, descripcion = "Motivo de prueba", tipo });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    /// <summary>La reversa completa: pide (428), otro administrador aprueba y se reenvía. Si se niega antes de pedir autorización, devuelve la negativa.</summary>
    private static async Task<RespuestaHttp> RevertirAsync(Base b, string ruta, string motivo, int version, Guid? operacion = null)
    {
        var op = operacion ?? Guid.CreateVersion7();
        var pide = await b.E.PublicarAsync($"{Ruta}/{ruta}/revertir", b.Admin, new { operacionId = op, motivoId = motivo, version });
        if (pide.Estado != HttpStatusCode.PreconditionRequired)
        {
            return pide;
        }

        var solicitud = pide.Propiedad("solicitudId")!;
        await b.E.AprobarAsync(b.Jefe, Guid.Parse(solicitud));
        return await b.E.PublicarAsync($"{Ruta}/{ruta}/revertir", b.Admin, new { operacionId = op, motivoId = motivo, version, autorizacionId = solicitud });
    }

    private static string PartidaDe(RespuestaHttp carga, string tipo, string referencia) => carga.Cuerpo.GetProperty("partidas").EnumerateArray()
        .Single(p => p.GetProperty("tipo").GetString() == tipo && p.GetProperty("referencia").GetString() == referencia && !p.GetProperty("revertida").GetBoolean()).GetProperty("id").GetString()!;

    private static Task<string> DocumentoAsync(EscenarioDeSesion e, string referencia) =>
        e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM fin_documento_cobrar WHERE folio = '{referencia}' AND estado <> 'cancelado'");

    [Fact(Timeout = 180_000)]
    public async Task CA_SI_1_simular_reporta_totales_y_advertencias_sin_escribir()
    {
        using var b = await BaseAsync();
        var plantilla = await b.E.Cliente.SendAsync(Pedido(HttpMethod.Get, Ruta + "/plantilla", b.Admin));
        var bytes = await plantilla.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3).Select(x => (int)x));
        Assert.Equal(Encabezado + "\r\n", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
        var antes = await HuellasDeEscrituraAsync(b.E);

        var r = await EnviarAsync(b.E, b.Admin, Correcto(), true);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("simulada", r.Propiedad("estado"));
        Assert.Equal(2797.70m, Importe(r, "importePorCobrar"));
        Assert.Equal(55.55m, Importe(r, "importeAFavor"));
        Assert.Equal(3, r.Cuerpo.GetProperty("partidasCargo").GetInt32());
        Assert.Equal(3, r.Cuerpo.GetProperty("clientes").GetInt32());
        Assert.Equal(64, r.Propiedad("huella")!.Length);
        var avisos = Filas(r.Cuerpo, "advertencias");
        Assert.Contains((2, "vencido"), avisos);
        Assert.Contains((3, "excede_limite"), avisos);
        Assert.Contains((4, "sin_linea"), avisos);
        var dos = r.Cuerpo.GetProperty("resumenPorCliente").EnumerateArray().Single(x => x.GetProperty("clave").GetString() == "cl-2");
        Assert.True(dos.GetProperty("excedido").GetBoolean());
        Assert.Equal(100m, dos.GetProperty("limite").GetDecimal());
        Assert.Empty(r.Cuerpo.GetProperty("partidas").EnumerateArray());
        Assert.Equal(antes, await HuellasDeEscrituraAsync(b.E));
        Assert.Equal(1, await b.E.ContarAsync("fin_saldo_inicial_carga", "estado = 'simulada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_SI_2_sin_simulacion_o_con_totales_distintos_no_se_escribe_nada_y_al_centavo_se_aplica()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var huella = await HuellaAsync(e, b.Admin, Correcto());
        var antes = await HuellasDeEscrituraAsync(e);
        var otro = Csv("CL-1,cargo,OTRA,2026-09-01,2026-10-01,1.00,");

        async Task Rechaza(string codigo, Task<RespuestaHttp> peticion)
        {
            var r = await peticion;
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Codigo == codigo, r.Texto);
        }

        await Rechaza("fin.saldo_inicial.simulacion_requerida", EnviarAsync(e, b.Admin, Correcto(), false, null, "2797.70", "55.55"));
        await Rechaza("fin.saldo_inicial.simulacion_obsoleta", EnviarAsync(e, b.Admin, otro, false, huella, "1.00", "0"));
        await Rechaza("fin.saldo_inicial.simulacion_obsoleta", EnviarAsync(e, b.Admin, otro, false, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(otro)), "1.00", "0"));
        await Rechaza("fin.saldo_inicial.simulacion_obsoleta", EnviarAsync(e, b.Admin, Correcto(), false, huella, "2797.70", "55.55", corte: "2026-11-29"));
        await Rechaza("fin.saldo_inicial.totales_requeridos", EnviarAsync(e, b.Admin, Correcto(), false, huella, "2797.70"));
        await Rechaza("fin.saldo_inicial.fecha_corte_no_valida", EnviarAsync(e, b.Admin, Correcto(), true, corte: "2026-12-01"));
        var distinto = await EnviarAsync(e, b.Admin, Correcto(), false, huella, "2797.71", "55.55");
        Assert.True(distinto.Codigo == "fin.saldo_inicial.totales_no_cuadran", distinto.Texto);
        Assert.Equal(2797.70m, distinto.Cuerpo.GetProperty("calculado").GetProperty("porCobrar").GetDecimal());
        Assert.Equal(3, distinto.Cuerpo.GetProperty("calculado").GetProperty("partidasCargo").GetInt32());
        Assert.Equal(2797.71m, distinto.Cuerpo.GetProperty("esperado").GetProperty("porCobrar").GetDecimal());
        Assert.False(distinto.Cuerpo.GetProperty("esperado").TryGetProperty("partidasCargo", out _));
        await Rechaza("fin.saldo_inicial.totales_no_cuadran", EnviarAsync(e, b.Admin, Correcto(), false, huella, "2797.70", "55.54"));
        await Rechaza("fin.saldo_inicial.totales_no_cuadran", EnviarAsync(e, b.Admin, Correcto(), false, huella, "2797.70", "55.55", mas: new Dictionary<string, string> { ["partidasFavorEsperadas"] = "2" }));
        Assert.Equal(antes, await HuellasDeEscrituraAsync(e));
        Assert.Equal(0, await e.ContarAsync("fin_saldo_inicial_carga", "estado <> 'simulada'"));

        var clave = Guid.NewGuid().ToString("N");
        var r = await EnviarAsync(e, b.Admin, Correcto(), false, huella, "2797.70", "55.55", clave: clave);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("aplicada", r.Propiedad("estado"));
        Assert.Equal(["revertir"], r.Cuerpo.GetProperty("acciones").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(3, await e.ContarAsync("fin_documento_cobrar", "origen_tipo = 'fin.saldo_inicial' AND documento_venta_id IS NULL AND folio_serie IS NULL"));
        // R3: fecha y vencimiento del archivo; el plazo de la línea (30) no interviene.
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", "folio = 'ANT-1' AND fecha_documento = '2026-09-01' AND vence = '2026-10-01' AND importe = 2417.63 AND saldo = 2417.63"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor", "origen_tipo = 'fin.saldo_inicial' AND saldo = 55.55"));
        Assert.Equal(4, await e.ContarAsync("fin_saldo_inicial_partida", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')"));
        Assert.Equal(2797.70m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(d.saldo) FROM fin_saldo_inicial_partida p JOIN fin_documento_cobrar d ON d.id = p.documento_cobrar_id"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.documento_cobrar.registrado' AND version_tipo = 2"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_favor.movido'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_inicial.aplicado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin.saldo_inicial_carga' AND accion = 'aplicar'"));

        var repetida = await EnviarAsync(e, b.Admin, Correcto(), false, huella, "2797.70", "55.55", clave: clave);
        Assert.Equal((r.Estado, r.Texto), (repetida.Estado, repetida.Texto));
        var otroCuerpo = await EnviarAsync(e, b.Admin, Correcto(), false, huella, "1.00", "55.55", clave: clave);
        Assert.True(otroCuerpo.Estado == HttpStatusCode.UnprocessableEntity, otroCuerpo.Texto);
        Assert.Equal(3, await e.ContarAsync("fin_documento_cobrar"));

        var porCobrar = await e.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={b.C1}", b.Admin);
        var doc = porCobrar.Cuerpo.GetProperty("datos")[0];
        Assert.Equal(("saldoInicial", "ANT-1"), (doc.GetProperty("origen").GetString(), doc.GetProperty("referenciaAnterior").GetString()));
        Assert.Equal(JsonValueKind.Null, doc.GetProperty("documentoVentaId").ValueKind);
        Assert.Equal(r.Propiedad("id"), doc.GetProperty("cargaId").GetString());
        var cuenta = await e.ObtenerAsync($"/api/v1/fin/por-cobrar/estado-cuenta/{b.C1}", b.Admin);
        var cargo = cuenta.Cuerpo.GetProperty("movimientos")[0];
        Assert.Equal(("saldoInicial", "ANT-1"), (cargo.GetProperty("origen").GetString(), cargo.GetProperty("documento").GetProperty("folio").GetString()));
        var favores = await e.ObtenerAsync($"/api/v1/fin/saldos-favor?terceroId={b.C1}", b.Admin);
        var favor = favores.Cuerpo.GetProperty("datos")[0];
        Assert.Equal(("fin.saldo_inicial", "ANT-1"), (favor.GetProperty("origen").GetProperty("tipo").GetString(), favor.GetProperty("referenciaAnterior").GetString()));
        var lista = await e.ObtenerAsync(Ruta + "?estado=aplicada", b.Admin);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.False(lista.Cuerpo.GetProperty("datos")[0].TryGetProperty("partidas", out _));
        var segunda = await e.ObtenerAsync($"{Ruta}/{r.Propiedad("id")}?pagina=2&tamano=3", b.Admin);
        Assert.Equal(1, segunda.Cuerpo.GetProperty("partidas").GetArrayLength());
        await SinDiferenciasAsync(e);
    }

    private static HttpRequestMessage Pedido(HttpMethod metodo, string ruta, string token)
    {
        var p = new HttpRequestMessage(metodo, ruta);
        p.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        p.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return p;
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_SI_4_una_partida_viva_no_se_carga_dos_veces_y_aplicar_con_errores_deja_la_carga_fallida()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var huella = await HuellaAsync(e, b.Admin, Correcto());
        _ = await AplicarOkAsync(e, b.Admin, Correcto(), "2797.70", "55.55");
        var antes = await HuellasDeEscrituraAsync(e);

        var otra = await EnviarAsync(e, b.Admin, Correcto(), false, huella, "2797.70", "55.55");

        Assert.True(otra.Codigo == "fin.saldo_inicial.con_errores", otra.Texto);
        Assert.Equal([2, 3, 4, 5], otra.Cuerpo.GetProperty("errores").EnumerateArray().Where(x => x.GetProperty("codigo").GetString() == "fin.saldo_inicial.ya_cargado").Select(x => x.GetProperty("fila").GetInt32()));
        var fallida = await e.ObtenerAsync($"{Ruta}/{otra.Propiedad("cargaId")}", b.Admin);
        Assert.Equal("fallida", fallida.Propiedad("estado"));
        Assert.Equal(4, fallida.Cuerpo.GetProperty("errores").GetArrayLength());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin.saldo_inicial_carga' AND accion = 'fallida'"));
        var despues = await HuellasDeEscrituraAsync(e);
        Assert.Equal(antes with { Bitacora = antes.Bitacora + 1 }, despues);

        var repetidas = await EnviarAsync(e, b.Admin, Csv("CL-1,cargo,N-1,2026-09-01,2026-10-01,1.00,", "cl-1,cargo,N-1,2026-09-01,2026-10-01,2.00,", "CL-1,favor,N-1,,,3.00,"), true);
        Assert.Equal([(3, "fin.saldo_inicial.referencia_repetida")], Filas(repetidas.Cuerpo, "errores"));
        var conError = await EnviarAsync(e, b.Admin, Csv("CL-1,cargo,N-1,2026-09-01,2026-10-01,1.00,", "cl-1,cargo,N-1,2026-09-01,2026-10-01,2.00,"), false, repetidas.Propiedad("huella"), "3.00", "0");
        Assert.True(conError.Codigo == "fin.saldo_inicial.simulacion_obsoleta", conError.Texto);
    }

    [Fact(Timeout = 180_000)]
    public async Task R7_una_fila_con_error_entre_mil_correctas_no_escribe_nada()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var renglones = Enumerable.Range(1, 1000).Select(i => $"CL-1,cargo,M-{i},2026-09-01,2026-10-01,1.00,").Append("CL-3,cargo,MALA,2026-09-01,2026-10-01,1.00,").ToArray();
        var huella = await HuellaAsync(e, b.Admin, Csv(renglones));
        // Entre la simulación y la aplicación el tercero deja de ser cliente: una sola fila queda con error.
        await e.EjecutarAsync($"DELETE FROM ter_tercero_rol WHERE tercero_id = UUID_TO_BIN('{b.C3}') AND rol = 'cliente'");

        var r = await EnviarAsync(e, b.Admin, Csv(renglones), false, huella, "1001.00", "0");

        Assert.True(r.Codigo == "fin.saldo_inicial.con_errores", r.Texto);
        Assert.Equal([(1002, "fin.credito.cliente_no_valido")], Filas(r.Cuerpo, "errores"));
        Assert.Equal(0, await e.ContarAsync("fin_documento_cobrar"));
        Assert.Equal(0, await e.ContarAsync("fin_saldo_inicial_partida"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_inicial_carga", "estado = 'fallida' AND filas_con_error = 1 AND total_filas = 1001"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CA_SI_3_el_saldo_inicial_se_comporta_como_cartera()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var venta = await e.VentaConFolioAsync(b.Admin, b.C1, 500m, 1, fecha: e.Reloj.Ahora);
        var carga = await AplicarOkAsync(e, b.Admin, Correcto(), "2797.70", "55.55");
        Assert.Contains((2, "cliente_con_movimientos"), Filas(carga.Cuerpo, "advertencias"));

        var (_, vencida) = await e.ConAutorizacionAsync(b.Admin, s => s.GetRequiredService<Plataforma.Finanzas.Contratos.ICredito>()
            .ValidarYCrearDocumentoAsync(Guid.Parse(b.C1), Guid.CreateVersion7(), 10m, e.Reloj.Ahora, null, CancellationToken.None));
        Assert.Equal("fin.credito.autorizar_excedente", vencida!.Accion);
        var (_, excedido) = await e.ConAutorizacionAsync(b.Admin, s => s.GetRequiredService<Plataforma.Finanzas.Contratos.ICredito>()
            .ValidarYCrearDocumentoAsync(Guid.Parse(b.C2), Guid.CreateVersion7(), 10m, e.Reloj.Ahora, null, CancellationToken.None));
        Assert.Equal("fin.credito.autorizar_excedente", excedido!.Accion);
        var sinLinea = await e.VenderACreditoAsync(b.Admin, b.C3, 10m, fecha: e.Reloj.Ahora);
        Assert.Equal("fin.credito.sin_linea", sinLinea.Error!.Codigo);
        var linea = await e.ObtenerAsync($"/api/v1/fin/creditos/{b.C2}", b.Admin);
        Assert.Equal(100m, linea.Cuerpo.GetProperty("limite").GetDecimal());
        Assert.Equal(0m, linea.Cuerpo.GetProperty("disponible").GetDecimal());

        var abono = await e.AbonarAsync(b.Admin, b.C1, 100m);
        Assert.True(abono.EsCorrecto, abono.Error?.Mensaje);
        Assert.Equal("ANT-1", Assert.Single(abono.Valor.Aplicaciones).Folio);
        Assert.Equal(500m, await e.SaldoAsync(venta.DocumentoPorCobrarId));
        Assert.True((await e.AbonarAsync(b.Admin, b.C3, 5m)).EsCorrecto);

        async Task<int> Avisar() => (await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().AvisarClientesVencidosAsync(CancellationToken.None))).Avisados;
        Assert.Equal(1, await Avisar());
        Assert.Equal(0, await Avisar());
        await SinDiferenciasAsync(e);
    }

    [Fact(Timeout = 180_000)]
    public async Task R5_R12_errores_por_fila_permisos_aislamiento_y_sin_edicion()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var publico = await e.ClienteAsync(b.Admin, "Sin rol");
        await e.EjecutarAsync($"UPDATE ter_tercero SET clave_externa = 'SR' WHERE id = UUID_TO_BIN('{publico}')");
        await e.EjecutarAsync($"DELETE FROM ter_tercero_rol WHERE tercero_id = UUID_TO_BIN('{publico}')");
        await e.EjecutarAsync($"UPDATE ter_tercero SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{b.C3}')");

        var r = await EnviarAsync(e, b.Admin, Csv(
            "NADIE,cargo,A,2026-09-01,2026-10-01,1.00,", "CL-3,cargo,B,2026-09-01,2026-10-01,1.00,", "SR,cargo,C,2026-09-01,2026-10-01,1.00,", "CL-1,cargo,D,2026-12-01,2026-12-31,1.00,",
            "CL-1,cargo,E,2026-09-02,2026-09-01,1.00,", "CL-1,favor,F,2026-09-01,,1.00,", "CL-1,abono,G,,,1.00,", "CL-1,cargo,H,01/09/2026,2026-10-01,1.001,", ",favor,I,,,0,"), true);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var errores = Filas(r.Cuerpo, "errores");
        Assert.Contains((2, "fin.saldo_inicial.cliente_no_encontrado"), errores);
        Assert.Contains((3, "fin.saldo_inicial.cliente_no_encontrado"), errores);
        Assert.Contains((4, "fin.credito.cliente_no_valido"), errores);
        Assert.Contains((5, "fin.saldo_inicial.fecha_posterior_al_corte"), errores);
        Assert.Contains((6, "fin.saldo_inicial.vence_anterior"), errores);
        Assert.Equal([2, 3, 4, 5, 6, 7, 8, 9, 10], errores.Select(x => x.Fila).Distinct().Order());
        Assert.Contains((10, "core.datos_invalidos"), errores);

        var columna = Encoding.UTF8.GetBytes(Encabezado + ",empresa_id\r\nCL-1,favor,Z,,,1.00,,x\r\n");
        Assert.Equal("fin.saldo_inicial.archivo_no_valido", (await EnviarAsync(e, b.Admin, columna, true)).Codigo);
        Assert.Equal("fin.saldo_inicial.archivo_no_valido", (await EnviarAsync(e, b.Admin, [0x50, 0x4B, 0x03, 0x04, 1], true)).Codigo);
        var muchas = Csv([.. Enumerable.Range(1, 5001).Select(i => $"CL-1,favor,X{i},,,1.00,")]);
        Assert.Equal("fin.saldo_inicial.archivo_demasiado_grande", (await EnviarAsync(e, b.Admin, muchas, true)).Codigo);
        var ajena = await EnviarAsync(e, b.Admin, Csv("CL-1,favor,Z,,,1.00,"), true,
            mas: new Dictionary<string, string> { ["empresaId"] = EscenarioDeSesion.OtraEmpresaId.ToString(), ["sucursalId"] = EscenarioDeSesion.SucursalDeOtraEmpresaId.ToString() });
        Assert.True(ajena.Estado == HttpStatusCode.OK, ajena.Texto);
        Assert.Equal(0, await e.ContarAsync("fin_saldo_inicial_carga", $"empresa_id <> UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') OR sucursal_id <> UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));

        var sinPermiso = await e.UsuarioFinAsync("credito", "fin.credito.administrar", "fin.saldo_inicial.autorizar_reversa");
        var id = ajena.Propiedad("id")!;
        var cuerpo = new { operacionId = Guid.CreateVersion7(), motivoId = Guid.CreateVersion7(), version = 1 };
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(e, sinPermiso, Correcto(), true)).Estado);
        foreach (var ruta in new[] { Ruta + "/plantilla", Ruta, $"{Ruta}/{id}" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(ruta, sinPermiso)).Estado);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"{Ruta}/{id}/revertir", sinPermiso, cuerpo)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"{Ruta}/partidas/{id}/revertir", sinPermiso, cuerpo)).Estado);
        foreach (var metodo in new[] { HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
        {
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.Cliente.SendAsync(Pedido(metodo, $"{Ruta}/{id}", b.Admin))).StatusCode);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task R9_la_reversa_pide_autorizacion_solo_toca_lo_intacto_y_libera_la_referencia()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var carga = await AplicarOkAsync(e, b.Admin, Correcto(), "2797.70", "55.55");
        var id = carga.Propiedad("id")!;
        var motivo = await MotivoAsync(e, b.Admin);
        var deAbono = await MotivoAsync(e, b.Admin, "reversaAbono", "REV");
        var ant2 = PartidaDe(carga, "cargo", "ANT-2");

        var abono = await e.AbonarAsync(b.Admin, b.C1, 100m);
        Assert.True(abono.EsCorrecto, abono.Error?.Mensaje);
        var tocada = await RevertirAsync(b, id, motivo, 1);
        Assert.True(tocada.Codigo == "fin.saldo_inicial.con_aplicaciones", tocada.Texto);
        var pendiente = Assert.Single(tocada.Cuerpo.GetProperty("pendientes").EnumerateArray());
        Assert.Equal(("fin.abono", abono.Valor.Folio, 100m, PartidaDe(carga, "cargo", "ANT-1")),
            (pendiente.GetProperty("origen").GetProperty("tipo").GetString(), pendiente.GetProperty("folio").GetString(), pendiente.GetProperty("importe").GetDecimal(), pendiente.GetProperty("partidaId").GetString()));
        Assert.Empty((await e.ObtenerAsync($"{Ruta}/{id}", b.Admin)).Cuerpo.GetProperty("acciones").EnumerateArray());
        Assert.Equal(0, await e.ContarAsync("core_autorizacion", "accion = 'fin.saldo_inicial.autorizar_reversa'"));
        var motivoDeReversa = await MotivoAsync(e, b.Admin, "reversaAbono", "REV2");
        Assert.True((await e.ReversaAutorizadaAsync(b.Admin, b.Jefe, abono.Valor.Id, motivoDeReversa)).EsCorrecto);

        Assert.Equal("core.datos_invalidos", (await RevertirAsync(b, id, deAbono, 1)).Codigo);
        var vieja = await RevertirAsync(b, id, motivo, 7);
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));

        var operacion = Guid.CreateVersion7();
        var partida = await RevertirAsync(b, "partidas/" + ant2, motivo, 1, operacion);
        Assert.True(partida.Estado == HttpStatusCode.OK, partida.Texto);
        Assert.Equal("aplicada", partida.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", "folio = 'ANT-2' AND estado = 'cancelado' AND saldo = 0"));
        var repetida = await e.PublicarAsync($"{Ruta}/partidas/{ant2}/revertir", b.Admin, new { operacionId = operacion, motivoId = motivo, version = 1 });
        Assert.Equal((HttpStatusCode.Conflict, "fin.saldo_inicial.operacion_repetida"), (repetida.Estado, repetida.Codigo));
        Assert.Equal(id, repetida.Cuerpo.GetProperty("carga").GetProperty("id").GetString());
        var otraVez = await RevertirAsync(b, "partidas/" + ant2, motivo, 2);
        Assert.Equal((HttpStatusCode.Conflict, "fin.saldo_inicial.transicion_invalida"), (otraVez.Estado, otraVez.Codigo));

        // CA-SI-4: la referencia revertida se puede cargar de nuevo.
        var recarga = await AplicarOkAsync(e, b.Admin, Csv("CL-2,cargo,ANT-2,2026-11-20,2026-12-20,310.07,"), "310.07", "0");
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", "folio = 'ANT-2' AND estado = 'abierto' AND saldo = 310.07"));

        var version = (await e.ObtenerAsync($"{Ruta}/{id}", b.Admin)).Cuerpo.GetProperty("version").GetInt32();
        var toda = await RevertirAsync(b, id, motivo, version);
        Assert.True(toda.Estado == HttpStatusCode.OK, toda.Texto);
        Assert.Equal("revertida", toda.Propiedad("estado"));
        Assert.Equal(motivo, toda.Cuerpo.GetProperty("reversa").GetProperty("motivoId").GetString());
        Assert.True(toda.Cuerpo.GetProperty("reversa").TryGetProperty("autorizadoPor", out _), toda.Texto);
        Assert.Equal(0, await e.ContarAsync("fin_saldo_inicial_partida", $"carga_id = UUID_TO_BIN('{id}') AND revertida = 0"));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor WHERE origen_tipo = 'fin.saldo_inicial'"));
        Assert.Equal(310.07m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_inicial.revertido'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin.saldo_inicial_carga' AND accion = 'revertir' AND autorizacion_id IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin.saldo_inicial_partida' AND accion = 'revertir' AND autorizacion_id IS NOT NULL"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'fin_saldo_favor'"));
        Assert.Equal("aplicada", recarga.Propiedad("estado"));
        await SinDiferenciasAsync(e);
    }

    [Fact(Timeout = 180_000)]
    public async Task R9_BR_FIN_004_repetir_la_reversa_de_una_carga_sin_partidas_vivas_se_reconoce_y_su_operacion_no_sirve_en_otra_carga()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var carga = await AplicarOkAsync(e, b.Admin, Csv("CL-1,cargo,ANT-1,2026-09-01,2026-10-01,2417.63,", "CL-1,favor,F-1,,,55.55,"), "2417.63", "55.55");
        var otra = await AplicarOkAsync(e, b.Admin, Csv("CL-2,cargo,ANT-2,2026-11-20,2026-12-20,300.07,"), "300.07", "0");
        var id = carga.Propiedad("id")!;
        var motivo = await MotivoAsync(e, b.Admin);
        foreach (var partida in new[] { PartidaDe(carga, "cargo", "ANT-1"), PartidaDe(carga, "favor", "F-1") })
        {
            var una = await RevertirAsync(b, "partidas/" + partida, motivo, 1);
            Assert.True(una.Estado == HttpStatusCode.OK, una.Texto);
        }

        var operacion = Guid.CreateVersion7();
        var version = (await e.ObtenerAsync($"{Ruta}/{id}", b.Admin)).Cuerpo.GetProperty("version").GetInt32();
        var toda = await RevertirAsync(b, id, motivo, version, operacion);
        Assert.True(toda.Estado == HttpStatusCode.OK, toda.Texto);
        Assert.Equal("revertida", toda.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_inicial_carga", $"id = UUID_TO_BIN('{id}') AND reversa_operacion_id = UUID_TO_BIN('{operacion}')"));
        var eventos = await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_inicial.revertido'");

        // La misma operación con otra clave (regla dura 11): en la misma carga y en una partida de otra carga. Trae el registro y no escribe nada.
        foreach (var (ruta, suVersion) in new[] { (id, version), ("partidas/" + PartidaDe(otra, "cargo", "ANT-2"), 1), (otra.Propiedad("id")!, 1) })
        {
            var repetida = await e.PublicarAsync($"{Ruta}/{ruta}/revertir", b.Admin, new { operacionId = operacion, motivoId = motivo, version = suVersion });
            Assert.True(repetida.Codigo == "fin.saldo_inicial.operacion_repetida", repetida.Texto);
            Assert.Equal(HttpStatusCode.Conflict, repetida.Estado);
            Assert.Equal(id, repetida.Cuerpo.GetProperty("carga").GetProperty("id").GetString());
        }

        Assert.Equal(eventos, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_inicial.revertido'"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_inicial_partida", "revertida = 0"));
    }

    [Theory(Timeout = 180_000)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task R13_BR_FIN_004_dos_reversas_simultaneas_de_cargas_distintas_con_la_misma_operacion_solo_dejan_una(bool primeraEsPartida, bool segundaEsPartida)
    {
        using var b = await BaseAsync();
        var e = b.E;
        var primera = await AplicarOkAsync(e, b.Admin, Csv("CL-1,cargo,ANT-1,2026-09-01,2026-10-01,2417.63,"), "2417.63", "0");
        var segunda = await AplicarOkAsync(e, b.Admin, Csv("CL-2,cargo,ANT-2,2026-11-20,2026-12-20,300.07,"), "300.07", "0");
        var motivo = await MotivoAsync(e, b.Admin);
        var operacion = Guid.CreateVersion7();

        // Cada reversa pide y obtiene su propia autorización antes de la carrera.
        var envios = new List<(string Url, string Solicitud, string Carga)>();
        foreach (var (carga, referencia, esPartida) in new[] { (primera, "ANT-1", primeraEsPartida), (segunda, "ANT-2", segundaEsPartida) })
        {
            var ruta = esPartida ? "partidas/" + PartidaDe(carga, "cargo", referencia) : carga.Propiedad("id")!;
            var pide = await e.PublicarAsync($"{Ruta}/{ruta}/revertir", b.Admin, new { operacionId = operacion, motivoId = motivo, version = 1 });
            Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
            var solicitud = pide.Propiedad("solicitudId")!;
            await e.AprobarAsync(b.Jefe, Guid.Parse(solicitud));
            envios.Add(($"{Ruta}/{ruta}/revertir", solicitud, carga.Propiedad("id")!));
        }

        // Se retienen los dos documentos: ambas reversas pasan la consulta de operación repetida sin verse y esperan aquí; al soltar, corren a la vez.
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        await using (var orden = new MySqlCommand("SELECT id FROM fin_documento_cobrar FOR UPDATE", conexion, transaccion))
        {
            _ = await orden.ExecuteNonQueryAsync();
        }

        var tareas = envios.Select(x => e.PublicarAsync(x.Url, b.Admin, new { operacionId = operacion, motivoId = motivo, version = 1, autorizacionId = x.Solicitud })).ToArray();
        var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");
        var esperando = 0L;
        for (var i = 0; i < 300 && esperando < 2 && !tareas.Any(t => t.IsCompleted); i++)
        {
            await Task.Delay(100);
            esperando = await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'");
        }

        await transaccion.CommitAsync();
        var respuestas = await Task.WhenAll(tareas);
        Assert.True(esperando == 2, "Las dos reversas no llegaron a esperar a la vez.");
        var textos = string.Join(" | ", respuestas.Select(r => r.Texto));
        var ganadora = Array.FindIndex(respuestas, r => r.Estado == HttpStatusCode.OK);
        Assert.True(respuestas.Count(r => r.Estado == HttpStatusCode.OK) == 1, textos);
        var repetida = respuestas[1 - ganadora];
        Assert.True(repetida.Estado == HttpStatusCode.Conflict && repetida.Codigo == "fin.saldo_inicial.operacion_repetida", textos);
        Assert.Equal(envios[ganadora].Carga, repetida.Cuerpo.GetProperty("carga").GetProperty("id").GetString());

        // La perdedora se revierte entera: su partida sigue viva, sin evento y con la autorización disponible.
        Assert.Equal(1, await e.ContarAsync("fin_saldo_inicial_partida", $"carga_id = UUID_TO_BIN('{envios[1 - ganadora].Carga}') AND revertida = 0"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_inicial_partida", "revertida = 0"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_inicial.revertido'"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{envios[1 - ganadora].Solicitud}') AND usada_en IS NULL"));
        await SinDiferenciasAsync(e);
    }

    [Fact(Timeout = 180_000)]
    public async Task R9_el_428_de_la_reversa_liga_la_autorizacion_a_la_accion_al_documento_y_al_importe_vigente()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var carga = await AplicarOkAsync(e, b.Admin, Correcto(), "2797.70", "55.55");
        var id = carga.Propiedad("id")!;
        var motivo = await MotivoAsync(e, b.Admin);
        var ant1 = PartidaDe(carga, "cargo", "ANT-1");

        async Task PideAsync(string ruta, string documentoTipo, string documentoId, decimal importe)
        {
            var pide = await e.PublicarAsync($"{Ruta}/{ruta}/revertir", b.Admin, new { operacionId = Guid.CreateVersion7(), motivoId = motivo, version = 1 });
            Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
            Assert.Equal(("requiere-autorizacion", "fin.saldo_inicial.autorizar_reversa"), (pide.Tipo, pide.Propiedad("accion")));
            Assert.Equal((importe, "importe", 0m), (pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal(), pide.Propiedad("unidad"), pide.Cuerpo.GetProperty("limiteUsuario").GetDecimal()));
            Assert.True(pide.Cuerpo.GetProperty("motivoRequerido").GetBoolean(), pide.Texto);

            // El 428 no repite el documento: se lee en la solicitud que quedó guardada, que es a lo que queda ligada la autorización.
            var solicitud = await e.ObtenerAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}", b.Jefe);
            Assert.True(solicitud.Estado == HttpStatusCode.OK, solicitud.Texto);
            Assert.Equal(("fin.saldo_inicial.autorizar_reversa", documentoTipo, documentoId, importe),
                (solicitud.Propiedad("accion"), solicitud.Propiedad("documentoTipo"), solicitud.Propiedad("documentoId"), solicitud.Cuerpo.GetProperty("valorSolicitado").GetDecimal()));
        }

        // La carga entera: lo que se cancela por cobrar (2797.70) más el saldo a favor que se retira (55.55). Una sola partida: solo lo suyo.
        await PideAsync(id, "fin.saldo_inicial_carga", id, 2853.25m);
        await PideAsync("partidas/" + ant1, "fin.saldo_inicial_partida", ant1, 2417.63m);
    }

    [Fact(Timeout = 180_000)]
    public async Task R9_R12_un_saldo_a_favor_usado_no_se_revierte_y_lo_de_otra_empresa_no_existe()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var segunda = await e.UsuarioEnLaSegundaSucursalAsync("otra-sucursal", Permisos);
        var bytes = Csv("CL-1,favor,F-1,,,55.55,");
        var huella = (await EnviarAsync(e, segunda, bytes, true, terminal: SegundaSucursal.Terminal)).Propiedad("huella");
        var carga = await EnviarAsync(e, segunda, bytes, false, huella, "0", "55.55", terminal: SegundaSucursal.Terminal);
        Assert.True(carga.Estado == HttpStatusCode.Created, carga.Texto);
        var id = carga.Propiedad("id")!;
        var deLaSegunda = $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')";
        Assert.Equal(1, await e.ContarAsync("fin_saldo_inicial_carga", "estado = 'aplicada' AND " + deLaSegunda));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_inicial_partida", deLaSegunda));
        var motivo = await MotivoAsync(e, b.Admin);
        var uso = await e.ComoAsync(b.Admin, s => s.GetRequiredService<Plataforma.Finanzas.Contratos.ISaldosFavor>()
            .AplicarAsync(Guid.Parse(b.C1), new Plataforma.Finanzas.Contratos.OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 5.55m, CancellationToken.None));
        Assert.True(uso.EsCorrecto, uso.Error?.Mensaje);

        var usada = await RevertirAsync(b, id, motivo, 1);
        Assert.True(usada.Codigo == "fin.saldo_inicial.con_aplicaciones", usada.Texto);
        Assert.Equal("ven.documento", usada.Cuerpo.GetProperty("pendientes")[0].GetProperty("origen").GetProperty("tipo").GetString());

        var partida = PartidaDe(carga, "favor", "F-1");
        await e.EjecutarAsync($"UPDATE fin_saldo_inicial_partida SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')");
        await e.EjecutarAsync($"UPDATE fin_saldo_inicial_carga SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{id}", b.Admin)).Estado);
        Assert.Equal(0, (await e.ObtenerAsync(Ruta, b.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await RevertirAsync(b, id, motivo, 1)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await RevertirAsync(b, "partidas/" + partida, motivo, 1)).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task R13_ventas_abonos_y_dos_aplicaciones_simultaneas_se_serializan_por_el_candado()
    {
        using var b = await BaseAsync();
        var e = b.E;
        _ = await e.VentaConFolioAsync(b.Admin, b.C1, 500m, 1, fecha: e.Reloj.Ahora);
        var bytes = Csv([.. Enumerable.Range(1, 60).SelectMany(i => new[] { $"CL-1,cargo,P-{i},2026-11-01,2026-12-30,1.00,", $"CL-2,favor,P-{i},,,1.00," })]);
        var huella = await HuellaAsync(e, b.Admin, bytes);

        var cargas = Enumerable.Range(0, 2).Select(_ => EnviarAsync(e, b.Admin, bytes, false, huella, "60.00", "60.00")).ToList();
        var ventas = Enumerable.Range(0, 3).Select(_ => e.VenderACreditoAsync(b.Admin, b.C1, 10m, fecha: e.Reloj.Ahora)).ToList();
        var abonos = Enumerable.Range(0, 3).Select(_ => e.AbonarAsync(b.Admin, b.C1, 7m)).ToList();
        var resultados = await Task.WhenAll(cargas);
        Assert.All(await Task.WhenAll(ventas), v => Assert.True(v.EsCorrecto, v.Error?.Mensaje));
        Assert.All(await Task.WhenAll(abonos), a => Assert.True(a.EsCorrecto, a.Error?.Mensaje));

        Assert.Equal([201, 422], resultados.Select(r => r.Numero).Order());
        Assert.Equal("fin.saldo_inicial.con_errores", resultados.Single(r => r.Numero == 422).Codigo);
        Assert.Equal(60, await e.ContarAsync("fin_documento_cobrar", "origen_tipo = 'fin.saldo_inicial'"));
        Assert.Equal(500m + 60m + 30m - 21m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar"));
        await SinDiferenciasAsync(e);
    }

    /// <summary>El cuerpo de §5.1 lleva un solo <c>terceroId</c>: en la carga y en su reversa sale un evento por cliente, con todas sus filas, y cada fila viaja en uno solo (R15).</summary>
    [Fact(Timeout = 180_000)]
    public async Task R15_los_eventos_de_saldo_a_favor_y_de_cancelacion_van_uno_por_cliente()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var carga = await AplicarOkAsync(e, b.Admin, Csv(
            "CL-1,favor,F-1,,,1.01,", "CL-1,favor,F-2,,,2.02,", "CL-2,favor,F-3,,,3.03,",
            "CL-1,cargo,C-1,2026-09-01,2026-10-01,4.04,", "CL-1,cargo,C-2,2026-09-01,2026-10-01,5.05,", "CL-2,cargo,C-3,2026-09-01,2026-10-01,6.06,"), "15.15", "6.06");

        Task<long> Eventos(string tipo, string cliente, string lista, int filas) => e.ContarAsync(
            "syn_bandeja_salida", $"tipo = '{tipo}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.terceroId')) = '{cliente}' AND JSON_LENGTH(cuerpo, '$.{lista}') = {filas}");

        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_favor.movido'"));
        Assert.Equal(1, await Eventos("fin.saldo_favor.movido", b.C1, "saldos", 2));
        Assert.Equal(1, await Eventos("fin.saldo_favor.movido", b.C2, "saldos", 1));

        var r = await RevertirAsync(b, carga.Propiedad("id")!, await MotivoAsync(e, b.Admin), 1);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(4, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_favor.movido'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.aplicacion.registrada'"));
        Assert.Equal(1, await Eventos("fin.aplicacion.registrada", b.C1, "aplicaciones", 2));
        Assert.Equal(1, await Eventos("fin.aplicacion.registrada", b.C2, "aplicaciones", 1));
        await SinDiferenciasAsync(e);
    }

    /// <summary>Caso 20: cinco mil filas en la misma petición. El tope de la prueba es holgado; el tiempo medido se anota en la ficha.</summary>
    [Fact(Timeout = 300_000)]
    public async Task P_SI_2_cinco_mil_filas_se_aplican_en_una_peticion()
    {
        using var b = await BaseAsync();
        var e = b.E;
        var bytes = Csv([.. Enumerable.Range(1, 5000).Select(i => string.Create(CultureInfo.InvariantCulture, $"CL-{(i % 2) + 1},cargo,V-{i},2026-09-01,2026-10-01,1.01,"))]);
        var huella = await HuellaAsync(e, b.Admin, bytes);
        var reloj = Stopwatch.StartNew();

        var r = await EnviarAsync(e, b.Admin, bytes, false, huella, "5050.00", "0");

        reloj.Stop();
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Console.WriteLine($"IT-231 caso 20: 5000 filas aplicadas en {reloj.ElapsedMilliseconds} ms");
        if (Environment.GetEnvironmentVariable("IT231_MEDICION") is { Length: > 0 } salida)
        {
            await File.WriteAllTextAsync(salida, reloj.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture));
        }

        Assert.Equal(5000, await e.ContarAsync("fin_saldo_inicial_partida"));
    }
}

using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Reportes.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-089, SPEC-REP-001 §6.1 punto 4: los reportes que preguntan permisos o autorizadores se generan por el procesador, que no tiene sesión, y el archivo dice lo mismo que la pantalla de quien lo
/// pidió, nunca más. Sobre el conjunto de caja, cartera e inventario, con <c>rep.filas_en_linea</c> en 0 para que todo se encole.
/// </summary>
public sealed partial class ConjuntoCompletoDeCajaCarteraEInventarioPruebas
{
    private const string VariableDeRevision = "Reportes__Exportacion__SegundosEntreRevisiones";

    [Fact(Timeout = 600_000)]
    public async Task IT_089_negativos_cortes_cobros_y_ventas_por_caja_y_forma_de_pago_se_generan_en_segundo_plano_igual_que_en_pantalla()
    {
        await ConProcesadorAManoAsync(async w =>
        {
            (string Reporte, bool PorPeriodo, string Extra, string Token)[] casos =
            [
                ("negativos", false, string.Empty, w.Gerente), ("cortes", true, string.Empty, w.Gerente), ("cobros", true, string.Empty, w.Gerente), ("cobros", true, "&agrupar=cajero", w.Auditor),
                ("ventas", true, "&agrupar=caja", w.Gerente), ("ventas", true, "&agrupar=formaPago", w.Auditor),
            ];
            var pedidos = new List<(string Reporte, string Extra, string Token, Guid Id, JsonElement Json)>();
            foreach (var (reporte, porPeriodo, extra, token) in casos)
            {
                var json = await PantallaAsync(w, reporte, porPeriodo, extra, token);
                pedidos.Add((reporte, extra, token, await PedirEnSegundoPlanoAsync(w, reporte, porPeriodo, extra, token), json));
                await ProcesarTodoAsync(w);
            }

            var sinArchivo = new List<string>();
            foreach (var p in pedidos)
            {
                var estado = await w.E.ObtenerAsync($"/api/v1/rep/exportaciones/{p.Id}", p.Token);
                if (estado.Cuerpo.GetProperty("estado").GetString() != "lista")
                {
                    sinArchivo.Add(p.Reporte + p.Extra);
                }
            }

            Assert.True(sinArchivo.Count == 0, "Fallaron en segundo plano: " + string.Join(", ", sinArchivo));
            var conAutorizador = 0;
            foreach (var (reporte, _, token, id, json) in pedidos)
            {
                await AssertArchivoIgualAsync(w, reporte, token, id, json);
                conAutorizador += json.GetProperty("datos").EnumerateArray().Count(f => f.TryGetProperty("autorizador", out var a) && a.ValueKind != JsonValueKind.Null);
            }

            Assert.True(conAutorizador > 0, "Ningún caso mostró un autorizador: la prueba no comprobaría las resoluciones.");

            // El contrato sin sesión solo resuelve dentro de la empresa y la sucursal que recibe (BR-CORE-001).
            var autorizacion = Guid.Parse(await w.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_autorizacion WHERE resuelta_en IS NOT NULL ORDER BY id LIMIT 1"));
            async Task<int> ResueltasAsync(Guid empresa, Guid sucursal) =>
                (await w.E.EnOperacionAsync(s => s.GetRequiredService<IResolucionesParaReportes>().ResolucionesAsync(empresa, sucursal, [autorizacion], CancellationToken.None))).Count;
            Assert.Equal(1, await ResueltasAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId));
            Assert.Equal(0, await ResueltasAsync(Guid.CreateVersion7(), EscenarioDeSesion.SucursalId));
            Assert.Equal(0, await ResueltasAsync(EscenarioDeSesion.EmpresaId, Guid.CreateVersion7()));
        });
    }

    [Fact(Timeout = 600_000)]
    public async Task IT_089_en_segundo_plano_un_permiso_perdido_ya_no_cuenta_y_uno_ganado_despues_de_pedir_no_amplia()
    {
        await ConProcesadorAManoAsync(async w =>
        {
            const string Autorizar = "pos.corte.autorizar_diferencia";
            var aCiegas = await PantallaAsync(w, "cobros", true, string.Empty, w.Gerente);
            var completo = await PantallaAsync(w, "cobros", true, string.Empty, w.Auditor);
            Assert.NotEqual(aCiegas.GetProperty("totales").GetRawText(), completo.GetProperty("totales").GetRawText());

            // Quien pidió a ciegas gana el permiso antes de que se genere: el archivo sigue a ciegas.
            var gerente = await PedirEnSegundoPlanoAsync(w, "cobros", true, string.Empty, w.Gerente);
            await w.E.EjecutarAsync(Conceder("repgerente", Autorizar));
            await ProcesarTodoAsync(w);
            await AssertArchivoIgualAsync(w, "cobros", w.Gerente, gerente, aCiegas);

            // Quien pidió con el permiso y lo pierde antes de que se genere: sale a ciegas, y el desglose por forma de pago (con un turno abierto) falla sin archivo.
            var cobros = await PedirEnSegundoPlanoAsync(w, "cobros", true, string.Empty, w.Auditor);
            var formas = await PedirEnSegundoPlanoAsync(w, "ventas", true, "&agrupar=formaPago", w.Auditor);
            await w.E.EjecutarAsync(Revocar089("repauditor", Autorizar));
            await ProcesarTodoAsync(w);
            await AssertArchivoIgualAsync(w, "cobros", w.Auditor, cobros, aCiegas);
            await AssertFallidaAsync(w, w.Auditor, formas, "rep.ventas.turnos_abiertos");

            // El desglose por forma de pago exige además el permiso de caja: si se pierde antes de generar, falla.
            await w.E.EjecutarAsync(Conceder("repauditor", Autorizar));
            var sinCaja = await PedirEnSegundoPlanoAsync(w, "ventas", true, "&agrupar=formaPago", w.Auditor);
            await w.E.EjecutarAsync(Revocar089("repauditor", "rep.caja.consultar"));
            await ProcesarTodoAsync(w);
            await AssertFallidaAsync(w, w.Auditor, sinCaja, "core.permiso.denegado");
        });
    }

    private async Task ConProcesadorAManoAsync(Func<Mundo, Task> prueba)
    {
        var anterior = Environment.GetEnvironmentVariable(VariableDeRevision);
        Environment.SetEnvironmentVariable(VariableDeRevision, "3600");   // el servicio de fondo no interfiere: se procesa a mano, con su mismo caso de uso
        try
        {
            var w = await MundoAsync();
            using var escenario = w.E;
            await w.E.EjecutarAsync("UPDATE core_parametro_definicion SET minimo = 0 WHERE codigo = 'rep.filas_en_linea'");
            await w.E.ParametroAsync(w.M.T.Admin, "rep.filas_en_linea", "empresa", 0);
            await prueba(w);
        }
        finally
        {
            Environment.SetEnvironmentVariable(VariableDeRevision, anterior);
        }
    }

    private static async Task<JsonElement> PantallaAsync(Mundo w, string reporte, bool porPeriodo, string extra, string token)
    {
        var r = porPeriodo ? await w.VerAsync(reporte, token, extra + "&tamano=200") : await w.VerAhoraAsync(reporte, token, extra + "&tamano=200");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.NotEmpty(r.Cuerpo.GetProperty("datos").EnumerateArray());
        return r.Cuerpo.Clone();
    }

    private static async Task<Guid> PedirEnSegundoPlanoAsync(Mundo w, string reporte, bool porPeriodo, string extra, string token)
    {
        var consulta = (porPeriodo ? $"desde={w.Hoy}&hasta={w.Hoy}&" : string.Empty) + "formato=xlsx" + extra;
        var r = await w.E.ObtenerAsync($"/api/v1/rep/{reporte}?{consulta}", token);
        Assert.True(r.Estado == HttpStatusCode.Accepted, r.Texto);
        return Guid.Parse(r.Cuerpo.GetProperty("exportacionId").GetString()!);
    }

    private static async Task ProcesarTodoAsync(Mundo w)
    {
        for (var i = 0; i < 20; i++)
        {
            if (!await w.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None)))
            {
                return;
            }
        }

        Assert.Fail("La cola de exportaciones no se vació.");
    }

    private static async Task AssertArchivoIgualAsync(Mundo w, string reporte, string token, Guid id, JsonElement json)
    {
        var estado = await w.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}", token);
        Assert.True(estado.Cuerpo.GetProperty("estado").GetString() == "lista", $"{reporte}: {estado.Texto}");
        var r = await w.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var lista = await w.E.ObtenerAsync("/api/v1/rep", token);
        var totales = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("reporte").GetString() == reporte).GetProperty("totales").EnumerateArray()
            .ToDictionary(t => t.GetProperty("clave").GetString()!, t => (t.GetProperty("titulo").GetString()!, t.GetProperty("tipo").GetString()!));
        var bytes = await r.Original.Content.ReadAsByteArrayAsync();
        if (json.GetProperty("agrupar").ValueKind == JsonValueKind.String && json.GetProperty("agrupar").GetString() == "formaPago" && reporte == "ventas")
        {
            // Este archivo escribe el total sin columna «ventaNeta» como texto y con su clave de título (también en línea; pendiente anotado en la ficha): se comparan las filas.
            var hoja = ArchivosDeReporte.Hojas(bytes)[0];
            var filas = json.GetProperty("datos").EnumerateArray().Select(f => (f.GetProperty("formaPago").GetString(), D(f, "cobradoNeto"))).ToList();
            var enHoja = Enumerable.Range(0, filas.Count).Select(i => hoja.Fila(ArchivosDeReporte.PrimeraFilaDeDatos + (uint)i)).Select(f => ((string?)f[0].Valor, decimal.Parse(f[1].Valor!, NumberStyles.Float, CultureInfo.InvariantCulture))).ToList();
            Assert.Equal(filas, enHoja);
            return;
        }

        ArchivosDeReporte.AssertHojaIgualAlJson(bytes, json, totales, reporte);
    }

    private static async Task AssertFallidaAsync(Mundo w, string token, Guid id, string codigo)
    {
        var estado = await w.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}", token);
        Assert.True(estado.Cuerpo.GetProperty("estado").GetString() == "fallida", estado.Texto);
        Assert.Equal(codigo, estado.Cuerpo.GetProperty("error").GetProperty("codigo").GetString());
        Assert.Equal(0, await w.E.ContarAsync("rep_exportacion", string.Create(CultureInfo.InvariantCulture, $"id = UUID_TO_BIN('{id}') AND archivo_id IS NOT NULL")));
    }

    private static string RolDe(string nombreAcceso) =>
        $"SELECT a.rol_id FROM core_asignacion_rol a JOIN core_usuario u ON u.id = a.usuario_id WHERE u.nombre_acceso = '{nombreAcceso}'";

    private static string Revocar089(string nombreAcceso, string permiso) =>
        $"DELETE FROM core_rol_permiso WHERE rol_id IN ({RolDe(nombreAcceso)}) AND permiso_id = (SELECT id FROM core_permiso WHERE codigo = '{permiso}')";

    /// <summary>Concede el permiso, sin límite, al rol de la persona.</summary>
    private static string Conceder(string nombreAcceso, string permiso) =>
        "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) "
        + $"SELECT UUID_TO_BIN(UUID()), ({RolDe(nombreAcceso)} LIMIT 1), p.id, NULL, UTC_TIMESTAMP(3) FROM core_permiso p WHERE p.codigo = '{permiso}'";
}

using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Aplicacion.Sincronizacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Crm;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-783 (SPEC-SYN-002 §7.2, §8.6 y §8.10; BR-CORE-001 y 002): línea base y totales de conciliación de CRM. Como en <c>LineaBaseDeTallerPruebas</c>, la misma base hace de sucursal y de
/// central: se exporta, se vacían las tablas de CRM (terceros, usuarios y empresas ya están) y se carga. La segunda sucursal de la empresa carga la misma historia con otros
/// identificadores (sus etapas y su segmento chocan con el nombre de la empresa). La última prueba usa el anfitrión central real. Tablas y nombres de totales, literales propios (L4).
/// Datos ficticios.
/// </summary>
public sealed class LineaBaseDeCrmPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Resumen = "Resumen confidencial ficticio 783";

    /// <summary>Hijas primero (el orden en que se vacían).</summary>
    private static readonly string[] Tablas =
    [
        "crm_oportunidad_historial", "crm_interaccion", "crm_tarea", "crm_prospecto_dato", "crm_oportunidad", "crm_etapa", "crm_segmento",
    ];

    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;

    private static ContextoDeCarga Contexto(Guid sucursal, Guid? empresa = null) => new(EscenarioDeSesion.OrganizacionId, empresa ?? EscenarioDeSesion.EmpresaId, sucursal);

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement.Clone();

    private static string TablaDe(BloqueDeLineaBase b) => JsonElement.Parse(b.Contenido).GetProperty("tabla").GetString()!;

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in Tablas)
        {
            var filas = new List<string>();
            await using var lector = await new MySqlCommand($"SELECT * FROM {tabla} ORDER BY 1", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }

            foto[tabla] = filas;
        }

        return foto;
    }

    private static void AssertIguales(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> real)
    {
        foreach (var (nombre, filas) in esperada)
        {
            Assert.True(filas.SequenceEqual(real[nombre]), $"{nombre}:\nesperado\n{string.Join('\n', filas)}\nreal\n{string.Join('\n', real[nombre])}");
        }
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static ExportadorDeLineaBaseDeCrm Exportador(IServiceProvider s) => s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeCrm>().Single();

    /// <summary>La sucursal: exporta y, con el mismo exportador (como <c>TomarLineaBase</c>), da los totales del historial.</summary>
    private static Task<(List<BloqueDeLineaBase> Bloques, TotalesDeModulo Totales)> ExportarAsync(EscenarioDeSesion e, Guid sucursal) =>
        e.EnOperacionAsync(async s =>
        {
            var x = Exportador(s);
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(EscenarioDeSesion.EmpresaId, sucursal, CancellationToken.None))
            {
                bloques.Add(b);
            }

            return (bloques, await x.TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None));
        });

    /// <summary>El central: carga los bloques en UNA transacción (si uno lanza, no queda nada) y, con el mismo exportador, da los totales; o el rechazo.</summary>
    private static Task<(TotalesDeModulo? Totales, string? Rechazo)> IntentarAsync(EscenarioDeSesion e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto) =>
        e.EnOperacionAsync(async s =>
        {
            var x = Exportador(s);
            TotalesDeModulo? totales = null;
            string? rechazo = null;
            _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    try
                    {
                        foreach (var b in bloques)
                        {
                            await x.CargarAsync(b, contexto, ct);
                        }
                    }
                    catch (InvalidOperationException ex)
                    {
                        rechazo = ex.Message;
                        return Resultado.Fallo(new ErrorRegla("prueba.rechazada", ex.Message));
                    }

                    totales = await x.TotalesAsync(contexto.SucursalId, DateOnly.MinValue, DateOnly.MaxValue, ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None);
            return (totales, rechazo);
        });

    private static async Task<TotalesDeModulo> CargarAsync(EscenarioDeSesion e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto)
    {
        var (totales, rechazo) = await IntentarAsync(e, bloques, contexto);
        Assert.True(rechazo is null, rechazo);
        return totales!;
    }

    private static async Task RechazadoAsync(EscenarioDeSesion e, IEnumerable<BloqueDeLineaBase> bloques, ContextoDeCarga contexto, string motivo)
    {
        var (_, rechazo) = await IntentarAsync(e, bloques, contexto);
        Assert.NotNull(rechazo);
        Assert.Contains(motivo, rechazo, StringComparison.Ordinal);
        Assert.DoesNotContain(Resumen, rechazo, StringComparison.Ordinal);
        Assert.DoesNotContain("confidencial", rechazo, StringComparison.Ordinal);
    }

    private static Task<TotalesDeModulo> TotalesAsync(EscenarioDeSesion e, Guid sucursal, DateOnly desde, DateOnly hasta) =>
        e.EnOperacionAsync(s => Exportador(s).TotalesAsync(sucursal, desde, hasta, CancellationToken.None));

    private static List<string> Diferencias(TotalesDeModulo sucursal, TotalesDeModulo central) =>
        [.. ComparadorDeTotales.Comparar("crm", sucursal.Totales, central.Totales).Select(d => d.Total)];

    /// <summary>Los bloques de la segunda sucursal: la misma historia con otros identificadores y la sucursal cambiada. Sin el prospecto: su llave es el tercero, que no se registra dos veces.</summary>
    private static List<BloqueDeLineaBase> EnLaOtraSucursal(IEnumerable<BloqueDeLineaBase> bloques)
    {
        var mapa = new Dictionary<string, string>(StringComparer.Ordinal);
        var lista = bloques.Where(b => TablaDe(b) != "crm_prospecto_dato").ToList();
        foreach (var bloque in lista)
        {
            foreach (var fila in JsonElement.Parse(bloque.Contenido).GetProperty("filas").EnumerateArray())
            {
                if (fila.TryGetProperty("id", out var v) && v.ValueKind == JsonValueKind.String && !mapa.ContainsKey(v.GetString()!))
                {
                    mapa[v.GetString()!] = Guid.CreateVersion7().ToString();
                }
            }
        }

        return
        [
            .. lista.Select(b => b with
            {
                Contenido = mapa.Aggregate(b.Contenido, (texto, par) => texto.Replace(par.Key, par.Value, StringComparison.Ordinal))
                    .Replace(S1.ToString(), S2.ToString(), StringComparison.Ordinal),
            }),
        ];
    }

    private sealed record Operado(EscenarioDeSesion E, string Tarea, string Oportunidad) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    /// <summary>
    /// Una interacción; una tarea creada, corregida y cerrada; una oportunidad creada, corregida, avanzada y ganada; otra perdida; un prospecto registrado, corregido y convertido; y un
    /// segmento guardado y corregido. Las cuatro etapas (Contacto, Propuesta, Ganada, Perdida) son de la empresa.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes);
        var ana = await e.UsuarioAsync("ana783", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioOportunidades.Administrar);
        var configurador = await e.ConfiguradorAsync("configurador783");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Ficticio 783");
        var etapas = await e.EtapasAsync(configurador);

        Ok(await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = Resumen }), HttpStatusCode.Created);

        var tarea = await e.TareaOkAsync(ana, cliente, "Asunto confidencial ficticio 783", 1);
        Ok(await e.ReemplazarAsync($"/api/v1/crm/tareas/{tarea}", ana.Token, new { asunto = "Asunto corregido ficticio 783", fechaCompromiso = e.Dia(1), version = 1 }));
        Ok(await e.PublicarAsync($"/api/v1/crm/tareas/{tarea}/cerrar", ana.Token, new { resultado = "Resultado confidencial ficticio 783", version = 2 }));

        var oportunidad = await e.OportunidadOkAsync(ana, cliente, "Flotilla ficticia 783");
        Ok(await e.ReemplazarAsync(EscenarioOportunidades.Ruta(oportunidad), ana.Token, new { titulo = "Flotilla ficticia corregida 783", version = 1 }));
        Ok(await e.PublicarAsync(EscenarioOportunidades.Ruta(oportunidad, "avanzar"), ana.Token, new { etapaId = etapas.Propuesta, version = 2 }));
        Ok(await e.PublicarAsync(EscenarioOportunidades.Ruta(oportunidad, "ganar"), ana.Token, new { version = 3 }));
        var perdida = await e.OportunidadOkAsync(ana, cliente, "Otra flotilla ficticia 783");
        Ok(await e.PublicarAsync(EscenarioOportunidades.Ruta(perdida, "perder"), ana.Token, new { motivoId = await e.MotivoAsync(), version = 1 }));

        var prospecto = await e.ProspectoOkAsync(ana, "Prospecto Ficticio 783", "5550000783");
        Ok(await e.ReemplazarAsync(EscenarioProspectos.Ruta(prospecto), ana.Token, new { interes = "Discos ficticios", version = 1 }));
        Ok(await e.PublicarAsync(EscenarioProspectos.Ruta(prospecto, "convertir"), ana.Token, new { }));

        var segmento = await e.PublicarAsync("/api/v1/crm/segmentos", ana.Token, new { nombre = "Segmento ficticio 783", criterios = Json("{\"version\":1,\"roles\":[\"cliente\"]}") });
        Ok(segmento, HttpStatusCode.Created);
        Ok(await e.ReemplazarAsync($"/api/v1/crm/segmentos/{segmento.Propiedad("id")}", ana.Token, new { nombre = "Segmento ficticio corregido 783", version = 1 }));
        return new Operado(e, tarea, oportunidad);
    }

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_CRM_01_dos_sucursales_de_la_empresa_cargan_igual_y_repetir_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        Assert.All(Tablas, t => Assert.NotEmpty(foto[t]));
        var (bloques, _) = await ExportarAsync(e, S1);
        Assert.Equal(Tablas.Order(StringComparer.Ordinal), bloques.Select(TablaDe).Distinct().Order(StringComparer.Ordinal));
        Assert.All(bloques, b => Assert.Equal("crm", b.Modulo));

        // La primera sucursal: todo entra, sin recalcular, y cargar otra vez no cambia nada (ni duplica la interacción ni el historial).
        await VaciarAsync(e);
        _ = await CargarAsync(e, bloques, Contexto(S1));
        AssertIguales(foto, await FotoAsync(e));
        _ = await CargarAsync(e, bloques, Contexto(S1));
        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("crm_interaccion"));
        Assert.Equal(2, await e.ContarAsync("crm_oportunidad_historial", $"oportunidad_id = {Gu(o.Oportunidad)}"));
        Assert.Equal(1, await e.ContarAsync("crm_tarea", $"id = {Gu(o.Tarea)} AND estado = 'cerrada' AND version = 3"));

        // La segunda sucursal, con las mismas etapas y el mismo segmento por nombre: entran con el sufijo de su identificador (D3) y es estable.
        var otras = EnLaOtraSucursal(bloques);
        _ = await CargarAsync(e, otras, Contexto(S2));
        Assert.Equal(2, await e.ContarAsync("crm_interaccion"));
        Assert.Equal(2, await e.ContarAsync("crm_tarea"));
        Assert.Equal(4, await e.ContarAsync("crm_oportunidad"));
        Assert.Equal(2, await e.ContarAsync("crm_oportunidad", $"sucursal_id = {Gu(S2)}"));
        Assert.Equal((8L, 4L), (await e.ContarAsync("crm_etapa"), await e.ContarAsync("crm_etapa", "nombre LIKE '%~%'")));
        Assert.Equal((2L, 1L), (await e.ContarAsync("crm_segmento"), await e.ContarAsync("crm_segmento", "nombre LIKE '%~%'")));
        Assert.Equal(1, await e.ContarAsync("crm_etapa", "nombre = 'Contacto'"));
        Assert.Equal(6, await e.ContarAsync("crm_oportunidad_historial"));
        var conOtras = await FotoAsync(e);
        _ = await CargarAsync(e, otras, Contexto(S2));
        _ = await CargarAsync(e, bloques, Contexto(S1));
        AssertIguales(conOtras, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_CRM_02_un_bloque_de_otra_empresa_o_sucursal_o_sin_su_etapa_se_rechaza_completo()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var (bloques, _) = await ExportarAsync(e, S1);
        await VaciarAsync(e);

        // Con la sucursal o la empresa de otra sesión, nada entra (ni las etapas de los primeros bloques).
        await RechazadoAsync(e, bloques, Contexto(S2), "trae una fila de otra empresa o sucursal");
        await RechazadoAsync(e, bloques, Contexto(S1, EscenarioDeSesion.OtraEmpresaId), "trae una fila de otra empresa o sucursal");
        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        // Sin su etapa o su oportunidad: la oportunidad antes que sus etapas, y el historial antes que su oportunidad.
        await RechazadoAsync(e, [bloques.First(b => TablaDe(b) == "crm_oportunidad")], Contexto(S1), "no se ha cargado");
        await RechazadoAsync(e, bloques.Where(b => TablaDe(b) is "crm_etapa" or "crm_oportunidad_historial"), Contexto(S1), "no se ha cargado");
        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        // Un módulo o un formato que no es de CRM.
        var etapa = bloques.First(b => TablaDe(b) == "crm_etapa");
        await RechazadoAsync(e, [etapa with { Modulo = "tal" }], Contexto(S1), "el bloque no es de crm");
        await RechazadoAsync(e, [etapa with { Contenido = etapa.Contenido.Replace("\"formato\":1", "\"formato\":2", StringComparison.Ordinal) }], Contexto(S1), "formato_no_soportado");
        Assert.Equal(0, await e.ContarAsync("crm_etapa"));

        _ = await CargarAsync(e, bloques, Contexto(S1));
        var foto = await FotoAsync(e);

        // La segunda sucursal con un identificador que ya es de la primera (la interacción y el prospecto): se rechaza y no toca nada.
        foreach (var tabla in new[] { "crm_interaccion", "crm_prospecto_dato" })
        {
            var bloque = bloques.First(b => TablaDe(b) == tabla);
            await RechazadoAsync(
                e, [bloque with { Contenido = bloque.Contenido.Replace(S1.ToString(), S2.ToString(), StringComparison.Ordinal) }], Contexto(S2), "ya es de otra empresa o sucursal");
        }

        // Una oportunidad nueva de la segunda sucursal que cita una etapa que no es de la empresa: no entra.
        var oportunidad = bloques.First(b => TablaDe(b) == "crm_oportunidad");
        var fila = JsonElement.Parse(oportunidad.Contenido).GetProperty("filas")[0];
        var ajena = oportunidad.Contenido
            .Replace(fila.GetProperty("id").GetString()!, Guid.CreateVersion7().ToString(), StringComparison.Ordinal)
            .Replace(fila.GetProperty("etapa_id").GetString()!, Guid.CreateVersion7().ToString(), StringComparison.Ordinal)
            .Replace(S1.ToString(), S2.ToString(), StringComparison.Ordinal);
        await RechazadoAsync(e, [oportunidad with { Contenido = ajena }], Contexto(S2), "no se ha cargado");
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_10_CRM_03_la_conciliacion_detecta_una_oportunidad_o_una_tarea_que_falta()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var (bloques, enLaSucursal) = await ExportarAsync(e, S1);
        var dia = DateOnly.FromDateTime(await e.ConsultarEscalarAsync<DateTime>($"SELECT MIN(creado_en) FROM crm_oportunidad WHERE sucursal_id = {Gu(S1)}"));
        var delDia = await TotalesAsync(e, S1, dia, dia);
        Assert.Equal(2m, delDia.Totales["oportunidades"]);
        Assert.Equal(1m, delDia.Totales["oportunidades.ganada"]);
        Assert.Equal(1m, delDia.Totales["oportunidades.perdida"]);
        Assert.DoesNotContain(delDia.Totales.Keys, k => k.StartsWith("filas.", StringComparison.Ordinal));
        Assert.Equal((1m, 1m), (enLaSucursal.Totales.GetValueOrDefault("tareas.cerrada"), enLaSucursal.Totales.GetValueOrDefault("interacciones")));
        Assert.Equal(7, enLaSucursal.Totales.Keys.Count(k => k.StartsWith("filas.", StringComparison.Ordinal)));
        await VaciarAsync(e);
        Assert.Empty(Diferencias(enLaSucursal, await CargarAsync(e, bloques, Contexto(S1))));

        // Con otro exportador, las filas de la empresa no son «de esta línea base» (se cuentan al cargar): se comparan las de la sucursal.
        static bool DeLaEmpresa(string d) => d is "filas.crm_etapa" or "filas.crm_segmento";

        // Falta la tarea.
        await e.EjecutarAsync($"DELETE FROM crm_tarea WHERE sucursal_id = {Gu(S1)}");
        Assert.Equal(
            ["filas.crm_tarea", "tareas", "tareas.cerrada"],
            Diferencias(enLaSucursal, await TotalesAsync(e, S1, DateOnly.MinValue, DateOnly.MaxValue)).Where(d => !DeLaEmpresa(d)).Order(StringComparer.Ordinal));

        // Falta una oportunidad.
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + $"DELETE FROM crm_oportunidad_historial WHERE oportunidad_id = {Gu(o.Oportunidad)}; DELETE FROM crm_oportunidad WHERE id = {Gu(o.Oportunidad)}; SET FOREIGN_KEY_CHECKS = 1;");
        var sinOportunidad = Diferencias(delDia, await TotalesAsync(e, S1, dia, dia));
        Assert.Equal(["oportunidades", "oportunidades.ganada"], sinOportunidad.Where(d => d.StartsWith("oportunidades", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Con el anfitrión central real: una oportunidad y una tarea creadas ANTES del enlace viajan en la línea base; después, la oportunidad avanza y la tarea se cierra, y el central
    /// aplica los eventos sin dejarlos en <c>Falta</c> ni en revisión (antes de IT-783 quedaban esperando a su registro).
    /// </summary>
    [Fact(Timeout = 400_000)]
    public async Task AC_SYN_8_6_CRM_04_la_oportunidad_anterior_al_enlace_viaja_y_su_avance_posterior_se_aplica()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, sucursal: new Dictionary<string, string?>(EscenarioCrm.Ajustes));
        var s = e.Sucursal;

        // Antes del enlace (con el enlace vigente CAT y TER no dejan escribir; se aparta mientras tanto).
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var ana = await s.UsuarioAsync("ana783", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioOportunidades.Administrar);
        var configurador = await s.ConfiguradorAsync("configurador783");
        var cliente = await s.NuevoTerceroAsync(ana, "Cliente Ficticio 783");
        var etapas = await s.EtapasAsync(configurador);
        var oportunidad = await s.OportunidadOkAsync(ana, cliente, "Flotilla ficticia 783");
        var tarea = await s.TareaOkAsync(ana, cliente, "Asunto confidencial ficticio 783", 1);
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = UUID_TO_BIN('{e.EnlaceId}')");
        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM crm_oportunidad WHERE id = {Gu(oportunidad)}"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM crm_tarea WHERE id = {Gu(tarea)}"));

        // Después del enlace: la oportunidad avanza y la tarea se cierra.
        Ok(await s.PublicarAsync(EscenarioOportunidades.Ruta(oportunidad, "avanzar"), ana.Token, new { etapaId = etapas.Propuesta, version = 1 }));
        Ok(await s.PublicarAsync($"/api/v1/crm/tareas/{tarea}/cerrar", ana.Token, new { resultado = "Resultado confidencial ficticio 783", version = 1 }));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado <> 'aplicado'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_revision WHERE estado <> 'cerrada'"));
        Assert.Equal(0, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_revision WHERE detalle LIKE '%{Resumen}%'"));
        foreach (var consulta in new[]
        {
            "SELECT COUNT(*) FROM crm_oportunidad", "SELECT COUNT(*) FROM crm_oportunidad_historial", "SELECT COUNT(*) FROM crm_tarea", "SELECT COUNT(*) FROM crm_etapa",
            "SELECT COALESCE(SUM(version), 0) FROM crm_oportunidad", "SELECT COALESCE(SUM(version), 0) FROM crm_tarea",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }

        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM crm_oportunidad_historial WHERE oportunidad_id = {Gu(oportunidad)} AND version_resultante = 2"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM crm_tarea WHERE id = {Gu(tarea)} AND estado = 'cerrada'"));
    }
}

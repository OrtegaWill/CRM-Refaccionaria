using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Crm;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-753 (SPEC-SYN-002 §7.3 y §8.3; SPEC-CRM-001 §7; SPEC-CRM-002 §6; BR-CORE-001): el central aplica los eventos <c>crm.*</c>. Hace de central la misma base, vaciadas las tablas de CRM:
/// terceros, usuarios y empresas ya están. La segunda sucursal repite la historia de la primera con otros identificadores (sus etapas y su segmento chocan con el nombre de la empresa).
/// La última prueba usa el anfitrión central real con una sucursal enlazada. Nombres de eventos y de tablas, literales propios (L4). Datos ficticios.
/// </summary>
public sealed class AplicacionDeCrmPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Resumen = "Resumen confidencial ficticio 753";

    private static readonly string[] Tablas =
    [
        "crm_oportunidad_historial", "crm_interaccion", "crm_tarea", "crm_prospecto_dato", "crm_oportunidad", "crm_etapa", "crm_segmento",
    ];

    private static readonly string[] TiposDeCrm =
    [
        "crm.interaccion.registrada", "crm.tarea.creada", "crm.tarea.actualizada", "crm.tarea.cerrada", "crm.tarea.vencida", "crm.oportunidad.creada", "crm.oportunidad.actualizada",
        "crm.oportunidad.avanzada", "crm.oportunidad.ganada", "crm.oportunidad.perdida", "crm.prospecto.registrado", "crm.prospecto.actualizado", "crm.prospecto.convertido",
        "crm.segmento.guardado",
    ];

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

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'crm.%' "
            + "ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
                await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9)));
        }

        return sobres;
    }

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private static Task<IReadOnlyList<ReferenciaDeEvento>> ClavesAsync(EscenarioDeSesion e, SobreDeEvento sobre) =>
        e.EnOperacionAsync(s => Task.FromResult(s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).Claves(sobre)));

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement.Clone();

    /// <summary>
    /// La misma historia hecha en la segunda sucursal: cada fila con otro identificador, la sucursal cambiada. Usuarios y cliente son los mismos (de la empresa). Sin el prospecto: su
    /// llave es el tercero, que la segunda sucursal no registraría otra vez.
    /// </summary>
    private static List<SobreDeEvento> EnLaOtraSucursal(IEnumerable<SobreDeEvento> sobres)
    {
        var mapa = new Dictionary<string, string>(StringComparer.Ordinal);
        var lista = sobres.Where(s => !s.Tipo.StartsWith("crm.prospecto.", StringComparison.Ordinal)).ToList();
        foreach (var sobre in lista)
        {
            foreach (var (_, filas) in JsonNode.Parse(sobre.Datos)!["filas"]!.AsObject())
            {
                foreach (var fila in filas!.AsArray())
                {
                    if (fila!["id"]?.GetValue<string>() is { } valor && !mapa.ContainsKey(valor))
                    {
                        mapa[valor] = Guid.CreateVersion7().ToString();
                    }
                }
            }
        }

        return
        [
            .. lista.Select(s => s with
            {
                Id = Guid.NewGuid(),
                SucursalId = EscenarioDeSesion.OtraSucursalId,
                Datos = mapa.Aggregate(s.Datos, (texto, par) => texto.Replace(par.Key, par.Value, StringComparison.Ordinal))
                    .Replace(EscenarioDeSesion.SucursalId.ToString(), EscenarioDeSesion.OtraSucursalId.ToString(), StringComparison.Ordinal),
            }),
        ];
    }

    private sealed record Operado(EscenarioDeSesion E, UsuarioCrm Ana, string Cliente, EtapasDePrueba Etapas, string Tarea, string Oportunidad, string Perdida, string Prospecto, string Segmento)
        : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    /// <summary>
    /// Una interacción; una tarea creada, avisada como vencida (la versión no sube), corregida y cerrada; una oportunidad creada, corregida, avanzada y ganada; otra perdida; un prospecto
    /// registrado, corregido y convertido; y un segmento guardado y corregido. Las etapas (Contacto, Propuesta, Ganada, Perdida) no tienen evento propio.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes);
        var ana = await e.UsuarioAsync("ana753", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioOportunidades.Administrar);
        var configurador = await e.ConfiguradorAsync("configurador753");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Ficticio 753");
        var etapas = await e.EtapasAsync(configurador);

        Ok(await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = Resumen }), HttpStatusCode.Created);

        var tarea = await e.TareaOkAsync(ana, cliente, "Asunto confidencial ficticio 753", 1);
        e.Reloj.Avanzar(TimeSpan.FromDays(2));
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));
        Ok(await e.ReemplazarAsync($"/api/v1/crm/tareas/{tarea}", ana.Token, new { asunto = "Asunto corregido ficticio 753", fechaCompromiso = e.Dia(1), version = 1 }));
        Ok(await e.PublicarAsync($"/api/v1/crm/tareas/{tarea}/cerrar", ana.Token, new { resultado = "Resultado confidencial ficticio 753", version = 2 }));

        var oportunidad = await e.OportunidadOkAsync(ana, cliente, "Flotilla ficticia 753");
        Ok(await e.ReemplazarAsync(EscenarioOportunidades.Ruta(oportunidad), ana.Token, new { titulo = "Flotilla ficticia corregida 753", version = 1 }));
        Ok(await e.PublicarAsync(EscenarioOportunidades.Ruta(oportunidad, "avanzar"), ana.Token, new { etapaId = etapas.Propuesta, version = 2 }));
        Ok(await e.PublicarAsync(EscenarioOportunidades.Ruta(oportunidad, "ganar"), ana.Token, new { version = 3 }));
        var perdida = await e.OportunidadOkAsync(ana, cliente, "Otra flotilla ficticia 753");
        Ok(await e.PublicarAsync(EscenarioOportunidades.Ruta(perdida, "perder"), ana.Token, new { motivoId = await e.MotivoAsync(), version = 1 }));

        var prospecto = await e.ProspectoOkAsync(ana, "Prospecto Ficticio 753", "5550000753");
        Ok(await e.ReemplazarAsync(EscenarioProspectos.Ruta(prospecto), ana.Token, new { interes = "Discos ficticios", version = 1 }));
        Ok(await e.PublicarAsync(EscenarioProspectos.Ruta(prospecto, "convertir"), ana.Token, new { }));

        var segmento = await e.PublicarAsync("/api/v1/crm/segmentos", ana.Token, new { nombre = "Segmento ficticio 753", criterios = Json("{\"version\":1,\"roles\":[\"cliente\"]}") });
        Ok(segmento, HttpStatusCode.Created);
        Ok(await e.ReemplazarAsync($"/api/v1/crm/segmentos/{segmento.Propiedad("id")}", ana.Token, new { nombre = "Segmento ficticio corregido 753", version = 1 }));
        return new Operado(e, ana, cliente, etapas, tarea, oportunidad, perdida, prospecto, segmento.Propiedad("id")!);
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_central_copia_crm_de_dos_sucursales_y_aplicar_dos_veces_o_al_reves_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e);
        Assert.Empty(TiposDeCrm.Except(sobres.Select(s => s.Tipo)));
        Assert.All(sobres, s => Assert.NotNull(JsonNode.Parse(s.Datos)!["filas"]));
        Assert.All(Tablas, t => Assert.NotEmpty(foto[t]));

        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        // Todo aplicado, sin recalcular: la tarea cerrada con su aviso de vencida, la oportunidad ganada con su historial y las cuatro etapas.
        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("crm_tarea", $"id = {Gu(o.Tarea)} AND estado = 'cerrada' AND version = 3"));
        Assert.Equal(1, await e.ContarAsync("crm_oportunidad", $"id = {Gu(o.Oportunidad)} AND estado = 'ganada' AND version = 4"));
        Assert.Equal(2, await e.ContarAsync("crm_oportunidad_historial", $"oportunidad_id = {Gu(o.Oportunidad)}"));
        Assert.Equal(4, await e.ContarAsync("crm_etapa"));

        // Todo otra vez, y en orden inverso (las fotos viejas llegan después): no duplica la interacción ni el historial, ni regresa un estado.
        foreach (var sobre in sobres.Concat(Enumerable.Reverse(sobres)))
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("crm_interaccion"));

        // La segunda sucursal, con las mismas etapas y el mismo segmento por nombre: todo entra, con el sufijo de su identificador en el nombre repetido (D2), y es estable.
        var otras = EnLaOtraSucursal(sobres);
        foreach (var sobre in otras)
        {
            await AplicadoAsync(e, sobre);
        }

        Assert.Equal(2, await e.ContarAsync("crm_interaccion"));
        Assert.Equal(2, await e.ContarAsync("crm_tarea"));
        Assert.Equal(4, await e.ContarAsync("crm_oportunidad"));
        Assert.Equal(2, await e.ContarAsync("crm_oportunidad", $"sucursal_id = {Gu(EscenarioDeSesion.OtraSucursalId)}"));
        Assert.Equal((8L, 4L), (await e.ContarAsync("crm_etapa"), await e.ContarAsync("crm_etapa", "nombre LIKE '%~%'")));
        Assert.Equal((2L, 1L), (await e.ContarAsync("crm_segmento"), await e.ContarAsync("crm_segmento", "nombre LIKE '%~%'")));
        Assert.Equal(1, await e.ContarAsync("crm_etapa", $"id = {Gu(o.Etapas.Contacto)} AND nombre = 'Contacto'"));
        Assert.Equal(6, await e.ContarAsync("crm_oportunidad_historial")); // por sucursal: avanzar y ganar la primera, perder la segunda
        var conOtras = await FotoAsync(e);
        foreach (var sobre in otras.Concat(sobres).Concat(Enumerable.Reverse(otras)))
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(conOtras, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_lo_que_no_ha_llegado_espera_otra_empresa_u_otra_sucursal_no_se_toca_y_sin_filas_solo_comprueba()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        var creada = sobres.First(s => s.Tipo == "crm.oportunidad.creada");
        var avanzada = sobres.First(s => s.Tipo == "crm.oportunidad.avanzada");
        var tareaCreada = sobres.First(s => s.Tipo == "crm.tarea.creada");
        await VaciarAsync(e);

        // La etapa que cita la oportunidad no viene ni está: espera y no deja nada escrito.
        var r = await AplicarAsync(e, Con(creada, c => c["filas"]!.AsObject().Remove("crm_etapa")));
        Assert.Equal((TipoDeAplicacion.Falta, "crm.etapa"), (r.Tipo, r.Referencia!.Tipo));
        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        // El historial cita una oportunidad que no viene ni está: espera.
        r = await AplicarAsync(e, Con(avanzada, c => c["filas"]!.AsObject().Remove("crm_oportunidad")));
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("crm.oportunidad", Guid.Parse(o.Oportunidad))), (r.Tipo, r.Referencia!));
        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        // Sin filas (publicado antes de IT-753): falta la tarea hasta que llega, y entonces no escribe nada más.
        var sinFilas = Con(tareaCreada, c => c.AsObject().Remove("filas"));
        r = await AplicarAsync(e, sinFilas);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("crm.tarea", Guid.Parse(o.Tarea))), (r.Tipo, r.Referencia!));
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        var foto = await FotoAsync(e);
        await AplicadoAsync(e, sinFilas);
        AssertIguales(foto, await FotoAsync(e));

        // Con otra empresa nada se toca ni se escribe; con el sobre de la otra sucursal, tampoco (el segmento es de la empresa, no de una sucursal).
        foreach (var sobre in sobres)
        {
            var otra = await AplicarAsync(e, sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId });
            Assert.True(otra.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {otra.Tipo} {otra.Detalle}");
            if (sobre.Tipo != "crm.segmento.guardado")
            {
                var deOtra = await AplicarAsync(e, sobre with { SucursalId = EscenarioDeSesion.OtraSucursalId });
                Assert.True(deOtra.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {deOtra.Tipo} {deOtra.Detalle}");
            }
        }

        // Una fila de la segunda sucursal con el identificador de una guardada de la primera: es ajena.
        var robada = await AplicarAsync(e, Con(tareaCreada, c => c["filas"]!["crm_tarea"]![0]!["sucursal_id"] = EscenarioDeSesion.OtraSucursalId.ToString()) with
        {
            SucursalId = EscenarioDeSesion.OtraSucursalId,
        });
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, robada.Tipo);

        // Un cuerpo que no es válido va a revisión sin repetir los textos del cliente.
        var mala = await AplicarAsync(e, tareaCreada with { Datos = "{\"filas\":{\"crm_tarea\":[{\"id\":\"no es un identificador\",\"asunto\":\"" + Resumen + "\"}]}}" });
        Assert.Equal(TipoDeAplicacion.Error, mala.Tipo);
        Assert.DoesNotContain(Resumen, mala.Detalle, StringComparison.Ordinal);
        AssertIguales(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_tarea_vencida_con_la_misma_version_se_copia_y_una_foto_vieja_no_pisa()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        var creada = sobres.First(s => s.Tipo == "crm.tarea.creada");
        var vencida = sobres.First(s => s.Tipo == "crm.tarea.vencida");
        var cerrada = sobres.First(s => s.Tipo == "crm.tarea.cerrada");
        await VaciarAsync(e);

        await AplicadoAsync(e, creada);
        Assert.Equal(1, await e.ContarAsync("crm_tarea", $"id = {Gu(o.Tarea)} AND version = 1 AND vencida_avisada_para IS NULL"));

        // El aviso trae la misma versión: se copia la fecha avisada.
        await AplicadoAsync(e, vencida);
        Assert.Equal(1, await e.ContarAsync("crm_tarea", $"id = {Gu(o.Tarea)} AND version = 1 AND vencida_avisada_para IS NOT NULL AND estado = 'abierta'"));

        // Cerrada (versión 3) y después llegan las fotos viejas: no la regresan.
        await AplicadoAsync(e, cerrada);
        var foto = await FotoAsync(e);
        await AplicadoAsync(e, vencida);
        await AplicadoAsync(e, creada);
        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("crm_tarea", $"id = {Gu(o.Tarea)} AND version = 3 AND estado = 'cerrada'"));
    }

    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_claves_de_crm_sin_el_tercero()
    {
        using var o = await OperarAsync();
        var sobres = await BandejaAsync(o.E);
        var interaccion = await ClavesAsync(o.E, sobres.First(s => s.Tipo == "crm.interaccion.registrada"));
        Assert.Equal("crm.interaccion", Assert.Single(interaccion).Tipo);
        Assert.Equal(new ReferenciaDeEvento("crm.tarea", Guid.Parse(o.Tarea)), Assert.Single(await ClavesAsync(o.E, sobres.First(s => s.Tipo == "crm.tarea.cerrada"))));
        Assert.Equal(new ReferenciaDeEvento("crm.prospecto", Guid.Parse(o.Prospecto)), Assert.Single(await ClavesAsync(o.E, sobres.First(s => s.Tipo == "crm.prospecto.registrado"))));
        Assert.Equal(new ReferenciaDeEvento("crm.segmento", Guid.Parse(o.Segmento)), Assert.Single(await ClavesAsync(o.E, sobres.First(s => s.Tipo == "crm.segmento.guardado"))));

        var avanzada = await ClavesAsync(o.E, sobres.First(s => s.Tipo == "crm.oportunidad.avanzada"));
        Assert.Equal(new ReferenciaDeEvento("crm.oportunidad", Guid.Parse(o.Oportunidad)), avanzada[0]);
        Assert.Contains(new ReferenciaDeEvento("crm.etapa", Guid.Parse(o.Etapas.Contacto)), avanzada);
        Assert.Contains(new ReferenciaDeEvento("crm.etapa", Guid.Parse(o.Etapas.Propuesta)), avanzada);

        // El tercero lo cita CRM pero no lo cambia: ningún evento lo declara.
        foreach (var sobre in sobres)
        {
            Assert.DoesNotContain(await ClavesAsync(o.E, sobre), c => c.Tipo.StartsWith("ter.", StringComparison.Ordinal));
        }

        Assert.Empty(await ClavesAsync(o.E, sobres[0] with { Datos = "no es json" }));
    }

    /// <summary>
    /// Con el anfitrión central real y una sucursal enlazada: la oportunidad avanzada llega con su etapa y su historial, se aplica completa, el central no publica ni escribe bitácora (no
    /// hay eco) y la revisión, si la hubiera, no lleva los textos del cliente. Sin el aplicador de CRM, cada evento iría a revisión.
    /// </summary>
    [Fact(Timeout = 400_000)]
    public async Task SYN_002_8_3_el_anfitrion_central_real_aplica_una_oportunidad_avanzada_sin_eco_ni_textos_en_revision()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, sucursal: new Dictionary<string, string?>(EscenarioCrm.Ajustes));
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();
            Assert.All(TiposDeCrm, t => Assert.Contains(aplicadores, a => a.Tipos.Contains(t, StringComparer.Ordinal)));
        }

        var s = e.Sucursal;

        // Antes del enlace: usuarios y cliente (con el enlace vigente TER no deja escribir; se aparta mientras tanto).
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var ana = await s.UsuarioAsync("ana753", EscenarioCrm.Registrar, EscenarioOportunidades.Administrar);
        var configurador = await s.ConfiguradorAsync("configurador753");
        var cliente = await s.NuevoTerceroAsync(ana, "Cliente Ficticio 753");
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = UUID_TO_BIN('{e.EnlaceId}')");
        var tomada = await e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);
        var subida = await e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));
        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);

        // Después del enlace: una interacción, y una oportunidad creada y avanzada de etapa.
        var etapas = await s.EtapasAsync(configurador);
        Ok(await s.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = Resumen }), HttpStatusCode.Created);
        var oportunidad = await s.OportunidadOkAsync(ana, cliente, "Flotilla ficticia 753");
        Ok(await s.PublicarAsync(EscenarioOportunidades.Ruta(oportunidad, "avanzar"), ana.Token, new { etapaId = etapas.Propuesta, version = 1 }));

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        var salidas = await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_salida");
        var bitacora = await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora");
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado <> 'aplicado'"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_revision WHERE estado <> 'cerrada'"));
        Assert.Equal(0, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_revision WHERE detalle LIKE '%{Resumen}%'"));
        foreach (var consulta in new[]
        {
            "SELECT COUNT(*) FROM crm_oportunidad", "SELECT COUNT(*) FROM crm_oportunidad_historial", "SELECT COUNT(*) FROM crm_interaccion",
            "SELECT COALESCE(SUM(version), 0) FROM crm_oportunidad",
        })
        {
            Assert.Equal(await e.EnSucursalAsync(consulta), await e.EnCentralAsync(consulta));
        }

        // D1: de las cuatro etapas de la sucursal solo llegan las que cita la oportunidad (Contacto y Propuesta).
        Assert.Equal(2, await e.EnCentralAsync("SELECT COUNT(*) FROM crm_etapa"));

        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM crm_oportunidad_historial WHERE oportunidad_id = {Gu(oportunidad)} AND version_resultante = 2"));
        Assert.Equal(salidas, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_salida"));
        Assert.Equal(bitacora, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora"));
    }
}

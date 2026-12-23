using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Crm.EscenarioProspectos;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// IT-794 (SPEC-CRM-002 §4, §6.1, §6.2 y §8; AC-CRM-04, AC-CRM-05, BR-CRM-001, BR-TER-001): prospectos y etapas tocados por dos peticiones a la vez. Las peticiones salen juntas desde una
/// barrera y cada caso se repite <see cref="Vueltas"/> veces para que la carrera ocurra. Se exige el estado final exacto; lo único libre es cuál de las dos gana. Rutas, códigos y estados
/// con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class ProspectosYEtapasConcurrentesPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    private const int Vueltas = 4;
    private const string RutaEtapas = "/api/v1/crm/etapas";
    private const string RutaOportunidades = "/api/v1/crm/oportunidades";

    /// <summary>Suelta las operaciones juntas desde una barrera y espera a todas, con tope: un interbloqueo falla en vez de colgar.</summary>
    private static async Task<T[]> JuntasAsync<T>(params Func<Task<T>>[] operaciones)
    {
        var barrera = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = operaciones.Select(o => Task.Run(async () =>
        {
            await barrera.Task;
            return await o();
        })).ToArray();
        barrera.SetResult();
        return await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(60));
    }

    private const string Reintentable = "core.operacion.reintentable";

    /// <summary>IT-819: MySQL pudo elegir a esta petición como víctima de un bloqueo mutuo (1213/1205) y, agotados los reintentos, responde 409 reintentable (IT-338): no hizo nada.</summary>
    private static bool EsReintentable(RespuestaHttp x) => x.Estado == HttpStatusCode.Conflict && x.Codigo == Reintentable;

    /// <summary>Exige exactamente una respuesta con <paramref name="ganador"/> y otra que sea <paramref name="perdedor"/> con uno de los códigos dados (o el reintentable). Devuelve (ganadora, perdedora).</summary>
    private static (RespuestaHttp Ganadora, RespuestaHttp Perdedora) UnaGanaYOtraPierde(RespuestaHttp[] r, HttpStatusCode ganador, HttpStatusCode perdedor, string codigoDeRegla)
    {
        Assert.Equal(2, r.Length);
        var ganadoras = r.Where(x => x.Estado == ganador).ToArray();
        Assert.Single(ganadoras);
        var otra = r.Single(x => !ReferenceEquals(x, ganadoras[0]));
        Assert.True(
            (otra.Estado == perdedor && otra.Codigo == codigoDeRegla) || EsReintentable(otra),
            $"{(int)otra.Estado} {otra.Codigo}: {otra.Texto}");
        return (ganadoras[0], otra);
    }

    private static string Telefono(int vuelta, int serie = 0) => $"55 100{serie}-{vuelta:0000}";

    private static string Clave(int vuelta, int serie = 0) => $"5510 0{serie}{vuelta:0000}".Replace(" ", string.Empty);

    private static Task<long> BitacoraAsync(EscenarioDeSesion e, string entidad, string accion) => e.ContarAsync("core_bitacora", $"entidad = '{entidad}' AND accion = '{accion}'");

    private static Task<int> VersionDeProspectoAsync(EscenarioDeSesion e, string id) => e.ConsultarEscalarAsync<int>($"SELECT version FROM crm_prospecto_dato WHERE tercero_id = UUID_TO_BIN('{id}')");

    [Fact(Timeout = 120_000)]
    public async Task BR_CRM_001_IT794_1_dos_conversiones_a_la_vez_dejan_un_solo_rol_cliente_una_bitacora_y_un_evento()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        for (var v = 1; v <= Vueltas; v++)
        {
            var id = await e.ProspectoOkAsync(ana, $"Prospecto Conversion {v}", Telefono(v));
            var bitacora = await BitacoraAsync(e, "crm_prospecto_dato", "conversion");
            var eventos = await e.EventosAsync("crm.prospecto.convertido");

            var r = await JuntasAsync(() => e.PublicarAsync(Ruta(id, "convertir"), ana.Token, new { }), () => e.PublicarAsync(Ruta(id, "convertir"), ana.Token, new { }));

            // La fila se bloquea (FOR UPDATE): la segunda ya ve el rol y la marca, así que su respuesta es exactamente 422 de regla, no 409 ni 5xx.
            // IT-819: la perdedora puede ser también víctima de un bloqueo mutuo (409 reintentable); el estado final es el mismo.
            _ = UnaGanaYOtraPierde(r, HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity, "crm.prospecto.ya_es_cliente");
            Assert.Equal(1, await e.RolesAsync(id, "cliente"));
            Assert.Equal(1, await e.RolesAsync(id, "prospecto"));
            Assert.Equal(1, await e.ContarAsync("crm_prospecto_dato", $"tercero_id = UUID_TO_BIN('{id}') AND convertido_en IS NOT NULL"));
            Assert.Equal(2, await VersionDeProspectoAsync(e, id));
            Assert.Equal(bitacora + 1, await BitacoraAsync(e, "crm_prospecto_dato", "conversion"));
            Assert.Equal(eventos + 1, await e.EventosAsync("crm.prospecto.convertido"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_04_IT794_2_dos_correcciones_con_la_misma_version_una_gana_y_la_otra_es_409()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        for (var v = 1; v <= Vueltas; v++)
        {
            var id = await e.ProspectoOkAsync(ana, $"Prospecto Correccion {v}", Telefono(v));
            var bitacora = await BitacoraAsync(e, "crm_prospecto_dato", "correccion");
            var eventos = await e.EventosAsync("crm.prospecto.actualizado");

            var r = await JuntasAsync(
                () => e.ReemplazarAsync(Ruta(id), ana.Token, new { origen = "Origen A", version = 1 }),
                () => e.ReemplazarAsync(Ruta(id), ana.Token, new { origen = "Origen B", version = 1 }));

            // IT-819: la perdedora es 409 versión obsoleta o 409 reintentable (bloqueo mutuo); en ambos casos no cambió nada.
            var (ganadora, _) = UnaGanaYOtraPierde(r, HttpStatusCode.OK, HttpStatusCode.Conflict, "core.version_obsoleta");
            Assert.Equal(2, ganadora.Cuerpo.GetProperty("version").GetInt32());
            Assert.Equal(2, await VersionDeProspectoAsync(e, id));
            Assert.Equal(ganadora.Cuerpo.GetProperty("origen").GetString(), (await e.ObtenerAsync(Ruta(id), ana.Token)).Cuerpo.GetProperty("origen").GetString());
            Assert.Equal(bitacora + 1, await BitacoraAsync(e, "crm_prospecto_dato", "correccion"));
            Assert.Equal(eventos + 1, await e.EventosAsync("crm.prospecto.actualizado"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_04_IT794_3_convertir_y_corregir_a_la_vez_no_pierden_ninguno_de_los_dos_efectos_ni_repiten_version()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        for (var v = 1; v <= Vueltas; v++)
        {
            var id = await e.ProspectoOkAsync(ana, $"Prospecto Mixto {v}", Telefono(v));
            var eventosActualizado = await e.EventosAsync("crm.prospecto.actualizado");

            var r = await JuntasAsync(
                () => e.PublicarAsync(Ruta(id, "convertir"), ana.Token, new { }),
                () => e.ReemplazarAsync(Ruta(id), ana.Token, new { origen = "Origen Mixto", version = 1 }));
            var (convertir, corregir) = (r[0], r[1]);

            // Convertir no lleva versión y toma la fila bloqueada: siempre se aplica. Corregir con la versión 1 gana si entró primero y, si entró después, es 409.
            Assert.Equal(HttpStatusCode.OK, convertir.Estado);
            Assert.Contains(corregir.Estado, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
            if (corregir.Estado == HttpStatusCode.Conflict)
            {
                Assert.True(corregir.Codigo == "core.version_obsoleta" || EsReintentable(corregir), $"{corregir.Codigo}: {corregir.Texto}");
            }

            var exitos = r.Count(x => x.Estado == HttpStatusCode.OK);
            Assert.Equal(1 + exitos, await VersionDeProspectoAsync(e, id));
            Assert.Equal(1 + exitos, (await e.ObtenerAsync(Ruta(id), ana.Token)).Cuerpo.GetProperty("version").GetInt32());
            Assert.Equal(1, await e.RolesAsync(id, "cliente"));
            Assert.Equal(1, await e.ContarAsync("crm_prospecto_dato", $"tercero_id = UUID_TO_BIN('{id}') AND convertido_en IS NOT NULL"));
            var origenGuardado = await e.ConsultarEscalarAsync<string>($"SELECT COALESCE(origen, '') FROM crm_prospecto_dato WHERE tercero_id = UUID_TO_BIN('{id}')");
            Assert.Equal(corregir.Estado == HttpStatusCode.OK ? "Origen Mixto" : "Mostrador", origenGuardado);
            Assert.Equal(eventosActualizado + (corregir.Estado == HttpStatusCode.OK ? 1 : 0), await e.EventosAsync("crm.prospecto.actualizado"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_04_IT794_4_la_misma_clave_de_idempotencia_en_dos_altas_simultaneas_crea_un_solo_prospecto()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        _ = await e.ProspectoOkAsync(ana, "Prospecto Previo Ficticio", "55 0999 0000");
        for (var v = 1; v <= Vueltas; v++)
        {
            var cuerpo = new { nombre = $"Prospecto Idempotente {v}", telefono = Telefono(v), origen = "Mostrador", interes = "Balatas" };
            var prospectos = await e.ContarAsync("crm_prospecto_dato");
            var eventos = await e.EventosAsync("crm.prospecto.registrado");
            var clave = $"clave-alta-concurrente-{v}";

            var r = await JuntasAsync(() => e.ConClaveAsync(HttpMethod.Post, Rutas, ana.Token, cuerpo, clave), () => e.ConClaveAsync(HttpMethod.Post, Rutas, ana.Token, cuerpo, clave));

            // Cada respuesta es la alta (201) o la espera «misma clave en proceso» (409); nunca un duplicado ni un 5xx, y al menos una crea.
            foreach (var x in r)
            {
                Assert.True(
                    x.Estado == HttpStatusCode.Created || (x.Estado == HttpStatusCode.Conflict && x.Codigo == "core.idempotencia.en_proceso"),
                    $"{(int)x.Estado}: {x.Texto}");
            }

            Assert.Contains(r, x => x.Estado == HttpStatusCode.Created);
            var creada = r.First(x => x.Estado == HttpStatusCode.Created).Cuerpo.GetProperty("tercero").GetProperty("id").GetString();
            foreach (var x in r.Where(x => x.Estado == HttpStatusCode.Created))
            {
                Assert.Equal(creada, x.Cuerpo.GetProperty("tercero").GetProperty("id").GetString());
            }

            // Repetir con la misma clave ya devuelve lo guardado.
            var repetida = await e.ConClaveAsync(HttpMethod.Post, Rutas, ana.Token, cuerpo, clave);
            Assert.Equal(HttpStatusCode.Created, repetida.Estado);
            Assert.Equal(creada, repetida.Cuerpo.GetProperty("tercero").GetProperty("id").GetString());
            Assert.Equal(1, await e.ContarAsync("ter_contacto", $"telefono_clave = '{Clave(v)}'"));
            Assert.Equal(prospectos + 1, await e.ContarAsync("crm_prospecto_dato"));
            Assert.Equal(eventos + 1, await e.EventosAsync("crm.prospecto.registrado"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_001_IT794_5_dos_altas_del_mismo_telefono_a_la_vez_dejan_un_solo_tercero_y_un_409()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        _ = await e.ProspectoOkAsync(ana, "Prospecto Previo Ficticio", "55 0999 0000");
        for (var v = 1; v <= Vueltas; v++)
        {
            var prospectos = await e.ContarAsync("crm_prospecto_dato");
            var eventos = await e.EventosAsync("crm.prospecto.registrado");

            var r = await JuntasAsync(
                () => e.ProspectoAsync(ana, $"Nombre A {v}", Telefono(v)),
                () => e.ProspectoAsync(ana, $"Nombre B {v}", $"({Telefono(v).Replace(' ', '-')})"));

            // IT-819: la segunda es 409 de duplicado o 409 reintentable (bloqueo mutuo); en ambos casos queda un solo tercero.
            var (alta, repetida) = UnaGanaYOtraPierde(r, HttpStatusCode.Created, HttpStatusCode.Conflict, "crm.prospecto.posible_duplicado");
            var id = alta.Cuerpo.GetProperty("tercero").GetProperty("id").GetString();
            if (!EsReintentable(repetida))
            {
                Assert.Equal(id, repetida.Propiedad("existente"));
            }

            Assert.Equal(1, await e.ContarAsync("ter_contacto", $"telefono_clave = '{Clave(v)}'"));
            Assert.Equal(prospectos + 1, await e.ContarAsync("crm_prospecto_dato"));
            Assert.Equal(eventos + 1, await e.EventosAsync("crm.prospecto.registrado"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_IT794_6_dos_etapas_con_el_mismo_nombre_a_la_vez_dejan_una_sola_y_un_422_en_nombre()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        for (var v = 1; v <= Vueltas; v++)
        {
            var nombre = $"Etapa Repetida {v}";
            var bitacora = await BitacoraAsync(e, "crm_etapa", "alta");

            var r = await JuntasAsync(
                () => e.PublicarAsync(RutaEtapas, config.Token, new { nombre, orden = v, probabilidadBase = 10, tipo = "abierta" }),
                () => e.PublicarAsync(RutaEtapas, config.Token, new { nombre, orden = v + 100, probabilidadBase = 20, tipo = "abierta" }));

            // IT-819: la segunda es 422 de nombre repetido o 409 reintentable (bloqueo mutuo); en ambos casos queda una sola etapa.
            var (_, perdedora) = UnaGanaYOtraPierde(r, HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity, "core.datos_invalidos");
            if (!EsReintentable(perdedora))
            {
                Assert.Contains(perdedora.Cuerpo.GetProperty("detalle").EnumerateArray(), d => d.GetProperty("campo").GetString() == "nombre");
            }

            Assert.Equal(1, await e.ContarAsync("crm_etapa", $"nombre = '{nombre}'"));
            Assert.Equal(bitacora + 1, await BitacoraAsync(e, "crm_etapa", "alta"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_IT794_7_dos_cambios_de_la_misma_etapa_con_la_misma_version_una_gana_y_la_otra_es_409()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        for (var v = 1; v <= Vueltas; v++)
        {
            var id = await e.EtapaAsync(config, $"Etapa Cambio {v}", v, 10, "abierta");
            var bitacora = await BitacoraAsync(e, "crm_etapa", "cambio");

            var r = await JuntasAsync(
                () => e.ReemplazarAsync($"{RutaEtapas}/{id}", config.Token, new { probabilidadBase = 30, version = 1 }),
                () => e.ReemplazarAsync($"{RutaEtapas}/{id}", config.Token, new { probabilidadBase = 40, version = 1 }));

            // IT-819: la perdedora es 409 versión obsoleta o 409 reintentable (bloqueo mutuo); en ambos casos no cambió nada.
            var (ganadora, _) = UnaGanaYOtraPierde(r, HttpStatusCode.OK, HttpStatusCode.Conflict, "core.version_obsoleta");
            Assert.Equal(2, ganadora.Cuerpo.GetProperty("version").GetInt32());
            Assert.Equal(2, await e.ConsultarEscalarAsync<int>($"SELECT version FROM crm_etapa WHERE id = UUID_TO_BIN('{id}')"));
            Assert.Equal(ganadora.Cuerpo.GetProperty("probabilidadBase").GetInt32(), await e.ConsultarEscalarAsync<int>($"SELECT probabilidad_base FROM crm_etapa WHERE id = UUID_TO_BIN('{id}')"));
            Assert.Equal(bitacora + 1, await BitacoraAsync(e, "crm_etapa", "cambio"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_05_IT794_8_desactivar_la_etapa_mientras_se_abre_una_oportunidad_nunca_deja_una_oportunidad_abierta_en_una_etapa_inactiva()
    {
        using var e = await EscenarioAsync();
        var config = await e.ConfiguradorAsync("config");
        var ana = await e.VendedorOpAsync("ana");
        _ = await e.EtapaAsync(config, "Ganada Ficticia", 900, 100, "ganada");
        _ = await e.EtapaAsync(config, "Perdida Ficticia", 901, 0, "perdida");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Concurrente Ficticio");
        for (var v = 1; v <= Vueltas; v++)
        {
            // Cada vuelta usa un par nuevo de etapas con orden menor que el de las anteriores: la oportunidad nace siempre en la primera de este par.
            var primera = await e.EtapaAsync(config, $"Primera {v}", 500 - (v * 10), 10, "abierta");
            var segunda = await e.EtapaAsync(config, $"Segunda {v}", 501 - (v * 10), 50, "abierta");

            var r = await JuntasAsync(
                () => e.ReemplazarAsync($"{RutaEtapas}/{primera}", config.Token, new { activa = false, version = 1 }),
                () => e.OportunidadAsync(ana, cliente, $"Oportunidad {v}"));
            var (desactivar, oportunidad) = (r[0], r[1]);

            if (EsReintentable(oportunidad))
            {
                // IT-819: la víctima del bloqueo mutuo fue la oportunidad (409 reintentable): no se creó y la desactivación se confirmó.
                Assert.Equal(HttpStatusCode.OK, desactivar.Estado);
                Assert.Equal(1, await e.ContarAsync("crm_etapa", $"id = UUID_TO_BIN('{primera}') AND activa = 0 AND version = 2"));
                Assert.Equal(0, await e.ContarAsync("crm_oportunidad", $"titulo = 'Oportunidad {v}'"));
                Assert.Equal(0, await e.ContarAsync("crm_oportunidad o JOIN crm_etapa et ON et.id = o.etapa_id", "o.estado = 'abierta' AND et.activa = 0"));
                continue;
            }

            Assert.Equal(HttpStatusCode.Created, oportunidad.Estado);
            var etapaDeLaOportunidad = oportunidad.Cuerpo.GetProperty("etapa").GetProperty("id").GetString();
            if (desactivar.Estado == HttpStatusCode.UnprocessableEntity)
            {
                // La oportunidad se confirmó primero: la etapa queda activa y en uso.
                Assert.Equal("crm.etapa.en_uso", desactivar.Codigo);
                Assert.Equal(primera, etapaDeLaOportunidad);
                Assert.Equal(1, await e.ContarAsync("crm_etapa", $"id = UUID_TO_BIN('{primera}') AND activa = 1 AND version = 1"));
            }
            else if (desactivar.Estado == HttpStatusCode.Conflict)
            {
                // IT-806: MySQL eligió a la desactivación como víctima del bloqueo mutuo (1213/1205) y se agotaron los reintentos: 409 reintentable (IT-338), no versión obsoleta.
                // La oportunidad se confirmó, la etapa no cambió.
                Assert.Equal("core.operacion.reintentable", desactivar.Codigo);
                Assert.Equal(primera, etapaDeLaOportunidad);
                Assert.Equal(1, await e.ContarAsync("crm_etapa", $"id = UUID_TO_BIN('{primera}') AND activa = 1 AND version = 1"));
            }
            else
            {
                // La desactivación se confirmó primero: la oportunidad nació en la otra etapa abierta.
                Assert.Equal(HttpStatusCode.OK, desactivar.Estado);
                Assert.Equal(segunda, etapaDeLaOportunidad);
                Assert.Equal(1, await e.ContarAsync("crm_etapa", $"id = UUID_TO_BIN('{primera}') AND activa = 0 AND version = 2"));
            }

            Assert.Equal(0, await e.ContarAsync("crm_oportunidad o JOIN crm_etapa et ON et.id = o.etapa_id", "o.estado = 'abierta' AND et.activa = 0"));
            Assert.Equal(1, await e.ContarAsync("crm_oportunidad", $"titulo = 'Oportunidad {v}'"));
        }
    }
}

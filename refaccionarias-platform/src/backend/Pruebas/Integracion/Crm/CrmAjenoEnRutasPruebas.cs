using System.Net;
using System.Text.RegularExpressions;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// IT-1070 (BR-CORE-001, BR-CORE-002; SPEC-CRM-001 §6.1, SPEC-CRM-002 §6): las rutas de CRM que leen o escriben <c>crm_*</c> con un recurso real de OTRA EMPRESA (misma sucursal) y, por
/// separado, de OTRA SUCURSAL (misma empresa). La fila se mueve por SQL con las llaves foráneas activas. Sin efecto: conteo y <c>CHECKSUM TABLE</c> de todas las tablas salvo
/// <c>core_idempotencia</c>, que guarda la respuesta de toda escritura con clave (también el 404): es el registro de la petición, no un efecto. Literales propios (L4); datos ficticios.
/// </summary>
public sealed partial class CrmAjenoEnRutasPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    private const string Api = "/api/v1/crm";

    private static readonly (string Variante, string Columna, Guid Ajeno, Guid Propio)[] Variantes =
    [
        ("otra empresa, misma sucursal", "empresa_id", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.EmpresaId),
        ("otra sucursal, misma empresa", "sucursal_id", EscenarioDeSesion.OtraSucursalId, EscenarioDeSesion.SucursalId),
    ];

    private sealed record Mundo(EscenarioDeSesion E, UsuarioCrm Gerente, UsuarioCrm Vendedor, EtapasDePrueba Etapas, string Cliente, string Motivo);

    private async Task<Mundo> MundoAsync()
    {
        var e = await EscenarioAsync();
        var gerente = await e.UsuarioAsync("gerente", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioOportunidades.Administrar);
        var vendedor = await e.UsuarioAsync("vendedor", EscenarioCrm.Registrar, EscenarioOportunidades.Administrar);
        var etapas = await e.EtapasAsync(await e.ConfiguradorAsync("config"));
        var cliente = await e.NuevoTerceroAsync(gerente, "Cliente Propio Ficticio");
        return new Mundo(e, gerente, vendedor, etapas, cliente, await e.MotivoAsync());
    }

    /// <summary>Mueve la fila y comprueba que quedó realmente con ese dueño (una fila, ese valor).</summary>
    private static async Task MoverAsync(EscenarioDeSesion e, string tabla, string id, string columna, Guid valor, string llave = "id")
    {
        await e.EjecutarAsync($"UPDATE {tabla} SET {columna} = UUID_TO_BIN('{valor}') WHERE {llave} = UUID_TO_BIN('{id}')");
        Assert.Equal(1, await e.ContarAsync(tabla, $"{llave} = UUID_TO_BIN('{id}') AND {columna} = UUID_TO_BIN('{valor}')"));
    }

    /// <summary>Ejecuta la llamada (lectura o escritura) y exige las mismas filas y el mismo <c>CHECKSUM TABLE</c> antes y después.</summary>
    private static async Task<T> SinEfectoAsync<T>(EscenarioDeSesion e, string caso, Func<Task<T>> llamada)
    {
        var antes = await FotoAsync(e);
        var resultado = await llamada();
        var despues = await FotoAsync(e);
        var cambios = antes.Keys.Union(despues.Keys).Where(t => antes.GetValueOrDefault(t) != despues.GetValueOrDefault(t)).ToList();
        Assert.True(cambios.Count == 0, $"{caso}: escribió en {string.Join(", ", cambios)}");
        return resultado;
    }

    private static async Task<SortedDictionary<string, (long Filas, long Suma)>> FotoAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new SortedDictionary<string, (long, long)>(StringComparer.Ordinal);
        foreach (var tabla in tablas.Where(t => t != "core_idempotencia"))
        {
            var filas = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla] = (filas, suma.IsDBNull(1) ? 0 : suma.GetInt64(1));
        }

        return foto;
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12}|00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}|\"(traceId|correlacionId)\":\"[^\"]*\"")]
    private static partial Regex Variable();

    private static string SinIdentificadores(string texto) => Variable().Replace(texto, "#");

    /// <summary>
    /// El recurso pasa a ser ajeno; la llamada responde 404 <c>core.no_existe</c> con el mismo cuerpo que un identificador inexistente y no cambia ninguna tabla. Devuelto a su sitio, la misma
    /// llamada responde 200: el 404 solo lo explica el filtro.
    /// </summary>
    private static async Task ExigirAjenoAsync(
        EscenarioDeSesion e, string caso, string tabla, string llave, string id, (string Variante, string Columna, Guid Ajeno, Guid Propio) v, Func<string, Task<RespuestaHttp>> llamada)
    {
        await MoverAsync(e, tabla, id, v.Columna, v.Ajeno, llave);
        var r = await SinEfectoAsync(e, $"{caso}, {v.Variante}", () => llamada(id));
        var inexistente = await llamada(Guid.CreateVersion7().ToString());
        await MoverAsync(e, tabla, id, v.Columna, v.Propio, llave);

        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-00{(v.Columna == "empresa_id" ? 1 : 2)}: {caso}, {v.Variante}: {r.Numero} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        Assert.Equal(SinIdentificadores(inexistente.Texto), SinIdentificadores(r.Texto));
        var control = await llamada(id);
        Assert.True(control.Estado == HttpStatusCode.OK, $"control propio de {caso}: {control.Numero} {control.Texto}");
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_leer_y_escribir_una_tarea_ajena_es_404_sin_efecto()
    {
        var m = await MundoAsync();
        using var e = m.E;
        var casos = new (string Nombre, Func<string, Task<RespuestaHttp>> Llamada)[]
        {
            ("GET tarea", id => e.ObtenerAsync($"{Api}/tareas/{id}", m.Gerente.Token)),
            ("PUT tarea", id => e.ReemplazarAsync($"{Api}/tareas/{id}", m.Gerente.Token, new { asunto = "Cambiada", version = 1 })),
            ("reasignar tarea", id => e.PublicarAsync($"{Api}/tareas/{id}/reasignar", m.Gerente.Token, new { responsableId = m.Vendedor.Id, version = 1 })),
            ("cerrar tarea", id => e.PublicarAsync($"{Api}/tareas/{id}/cerrar", m.Gerente.Token, new { resultado = "Hecho", version = 1 })),
        };
        foreach (var v in Variantes)
        {
            foreach (var (nombre, llamada) in casos)
            {
                var id = await e.TareaOkAsync(m.Gerente, m.Cliente, "Tarea ficticia", 3);
                await ExigirAjenoAsync(e, nombre, "crm_tarea", "id", id, v, llamada);
            }
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_leer_y_escribir_una_oportunidad_ajena_es_404_sin_efecto()
    {
        var m = await MundoAsync();
        using var e = m.E;
        var casos = new (string Nombre, Func<string, Task<RespuestaHttp>> Llamada)[]
        {
            ("GET oportunidad", id => e.ObtenerAsync($"{Api}/oportunidades/{id}", m.Gerente.Token)),
            ("PUT oportunidad", id => e.ReemplazarAsync($"{Api}/oportunidades/{id}", m.Gerente.Token, new { titulo = "Cambiada", version = 1 })),
            ("avanzar oportunidad", id => e.PublicarAsync($"{Api}/oportunidades/{id}/avanzar", m.Gerente.Token, new { etapaId = m.Etapas.Propuesta, version = 1 })),
            ("ganar oportunidad", id => e.PublicarAsync($"{Api}/oportunidades/{id}/ganar", m.Gerente.Token, new { version = 1 })),
            ("perder oportunidad", id => e.PublicarAsync($"{Api}/oportunidades/{id}/perder", m.Gerente.Token, new { motivoId = m.Motivo, version = 1 })),
        };
        foreach (var v in Variantes)
        {
            foreach (var (nombre, llamada) in casos)
            {
                var id = await e.OportunidadOkAsync(m.Gerente, m.Cliente);
                await ExigirAjenoAsync(e, nombre, "crm_oportunidad", "id", id, v, llamada);
            }
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_leer_y_escribir_un_prospecto_ajeno_es_404_sin_efecto()
    {
        var m = await MundoAsync();
        using var e = m.E;
        var n = 0;
        foreach (var quien in new[] { m.Gerente, m.Vendedor })
        {
            var casos = new (string Nombre, Func<string, Task<RespuestaHttp>> Llamada)[]
            {
                ("GET prospecto", id => e.ObtenerAsync($"{Api}/prospectos/{id}", quien.Token)),
                ("PUT prospecto", id => e.ReemplazarAsync($"{Api}/prospectos/{id}", quien.Token, new { origen = "Cambiado", version = 1 })),
                ("convertir prospecto", id => e.PublicarAsync($"{Api}/prospectos/{id}/convertir", quien.Token, new { })),
            };
            foreach (var v in Variantes)
            {
                foreach (var (nombre, llamada) in casos)
                {
                    n++;
                    var id = await e.ProspectoOkAsync(quien, $"Prospecto Ficticio {n}", $"55 0000 01{n:00}");
                    var caso = nombre + (quien == m.Gerente ? " con consultar_todas" : " sin consultar_todas");
                    await ExigirAjenoAsync(e, caso, "crm_prospecto_dato", "tercero_id", id, v, llamada);
                }
            }
        }
    }

    /// <summary>Un prospecto registrado en otra sucursal solo se ve por una tarea u oportunidad de la sucursal y la empresa de la sesión; una ajena no lo abre.</summary>
    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_una_tarea_u_oportunidad_ajena_no_hace_visible_un_prospecto_de_otra_sucursal()
    {
        var m = await MundoAsync();
        using var e = m.E;
        var n = 0;
        foreach (var quien in new[] { m.Gerente, m.Vendedor })
        {
            foreach (var tabla in new[] { "crm_tarea", "crm_oportunidad" })
            {
                foreach (var v in Variantes)
                {
                    n++;
                    var prospecto = await e.ProspectoOkAsync(m.Gerente, $"Prospecto Lejano Ficticio {n}", $"55 0000 02{n:00}");
                    await MoverAsync(e, "crm_prospecto_dato", prospecto, "sucursal_id", EscenarioDeSesion.OtraSucursalId, "tercero_id");
                    var relacion = tabla == "crm_tarea"
                        ? await e.TareaOkAsync(quien, prospecto, "Tarea del prospecto", 3)
                        : await e.OportunidadOkAsync(quien, prospecto);
                    var ruta = $"{Api}/prospectos/{prospecto}";

                    await MoverAsync(e, tabla, relacion, v.Columna, v.Ajeno);
                    var ajena = await SinEfectoAsync(e, $"GET prospecto, {tabla} {v.Variante}", () => e.ObtenerAsync(ruta, quien.Token));
                    var lista = await SinEfectoAsync(e, $"GET prospectos, {tabla} {v.Variante}", () => e.ObtenerAsync($"{Api}/prospectos", quien.Token));
                    await MoverAsync(e, tabla, relacion, v.Columna, v.Propio);

                    var caso = $"{tabla} {v.Variante}, {(quien == m.Gerente ? "con" : "sin")} consultar_todas";
                    Assert.True(ajena.Estado == HttpStatusCode.NotFound, $"{caso}: {ajena.Numero} {ajena.Texto}");
                    Assert.Equal("core.no_existe", ajena.Codigo);
                    Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
                    Assert.False(lista.Texto.Contains(prospecto, StringComparison.Ordinal), $"{caso}: la lista trae el prospecto");
                    var control = await e.ObtenerAsync(ruta, quien.Token);
                    Assert.True(control.Estado == HttpStatusCode.OK, $"control de {caso}: {control.Numero} {control.Texto}");
                }
            }
        }
    }

    /// <summary>Las interacciones son de la empresa (SPEC-CRM-001 §6.1, «Aislamiento»): no se filtran por sucursal, así que aquí solo hay variante de empresa.</summary>
    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_una_interaccion_de_otra_empresa_no_se_abre_ni_sale_en_la_lista()
    {
        var m = await MundoAsync();
        using var e = m.E;
        var propia = await InteraccionAsync(m, "Nota propia ficticia");
        var lista = $"{Api}/interacciones?terceroId={m.Cliente}";
        var sola = await e.ObtenerAsync(lista, m.Gerente.Token);
        Assert.Equal(1, sola.Cuerpo.GetProperty("total").GetInt32());
        Assert.Contains(propia, sola.Texto, StringComparison.Ordinal);

        var ajena = await InteraccionAsync(m, "Nota ajena ficticia");
        await ExigirAjenoAsync(e, "GET interacción", "crm_interaccion", "id", ajena, Variantes[0], id => e.ObtenerAsync($"{Api}/interacciones/{id}", m.Gerente.Token));

        await MoverAsync(e, "crm_interaccion", ajena, "empresa_id", EscenarioDeSesion.OtraEmpresaId);
        var con = await SinEfectoAsync(e, "GET interacciones", () => e.ObtenerAsync(lista, m.Gerente.Token));
        Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
        Assert.Equal(sola.Texto, con.Texto);
        await MoverAsync(e, "crm_interaccion", ajena, "empresa_id", EscenarioDeSesion.EmpresaId);
        Assert.Equal(2, (await e.ObtenerAsync(lista, m.Gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
    }

    private static async Task<string> InteraccionAsync(Mundo m, string resumen, object? relacionado = null)
    {
        var r = await m.E.PublicarAsync($"{Api}/interacciones", m.Gerente.Token, new { terceroId = m.Cliente, tipo = "nota", resumen, relacionado });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Cuerpo.GetProperty("interaccion").GetProperty("id").GetString()!;
    }

    /// <summary>
    /// Listas y agregados: con las filas ajenas presentes el cuerpo (datos y totales) es idéntico al de antes de que existieran, que solo trae lo propio. Devueltas a su sitio, el cuerpo cambia:
    /// las filas ajenas sí habrían salido.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_las_listas_y_agregados_no_cuentan_tareas_ni_oportunidades_ajenas()
    {
        var m = await MundoAsync();
        using var e = m.E;
        var dia = e.Dia();
        string[] rutas =
        [
            $"{Api}/tareas", $"{Api}/tareas?alcance=equipo", $"{Api}/oportunidades", $"{Api}/pendientes", $"{Api}/embudo", $"{Api}/indicadores?desde={dia}&hasta={dia}",
        ];
        async Task VencerAsync() => await e.EjecutarAsync($"UPDATE crm_tarea SET fecha_compromiso = '{e.Dia(-2)}'");

        var tareaPropia = await e.TareaOkAsync(m.Gerente, m.Cliente, "Tarea propia ficticia");
        var oportunidadPropia = await e.OportunidadOkAsync(m.Gerente, m.Cliente, "Oportunidad propia ficticia");
        await VencerAsync();
        var sola = await TextosAsync(m, rutas);
        foreach (var i in new[] { 0, 1, 2 })
        {
            Assert.Contains(i < 2 ? tareaPropia : oportunidadPropia, sola[i], StringComparison.Ordinal);
            Assert.Contains("\"total\":1", sola[i], StringComparison.Ordinal);
        }

        var tarea = await e.TareaOkAsync(m.Gerente, m.Cliente, "Tarea ajena ficticia");
        var oportunidad = await e.OportunidadOkAsync(m.Gerente, m.Cliente, "Oportunidad ajena ficticia");
        // Otra tarea ajena a cargo de quien no puede atender: la contaría «sin responsable» del equipo (/pendientes).
        var huerfana = await e.TareaOkAsync(m.Gerente, m.Cliente, "Tarea ajena sin responsable ficticia");
        var sinPermiso = await e.ConfiguradorAsync("sinregistro");
        await e.EjecutarAsync($"UPDATE crm_tarea SET responsable_id = UUID_TO_BIN('{sinPermiso.Id}') WHERE id = UUID_TO_BIN('{huerfana}')");
        await VencerAsync();
        foreach (var v in Variantes)
        {
            await MoverAsync(e, "crm_tarea", tarea, v.Columna, v.Ajeno);
            await MoverAsync(e, "crm_tarea", huerfana, v.Columna, v.Ajeno);
            await MoverAsync(e, "crm_oportunidad", oportunidad, v.Columna, v.Ajeno);
            var con = await SinEfectoAsync(e, $"listas y agregados, {v.Variante}", () => TextosAsync(m, rutas));
            for (var i = 0; i < rutas.Length; i++)
            {
                Assert.True(sola[i] == con[i], $"BR-CORE-00{(v.Columna == "empresa_id" ? 1 : 2)}: {rutas[i]} con {v.Variante}: {con[i]}");
            }

            await MoverAsync(e, "crm_tarea", tarea, v.Columna, v.Propio);
            await MoverAsync(e, "crm_tarea", huerfana, v.Columna, v.Propio);
            await MoverAsync(e, "crm_oportunidad", oportunidad, v.Columna, v.Propio);
        }

        var control = await TextosAsync(m, rutas);
        for (var i = 0; i < rutas.Length; i++)
        {
            Assert.True(sola[i] != control[i], $"control de {rutas[i]}: la fila propia agregada debía cambiar la respuesta");
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_la_lista_de_prospectos_no_trae_ni_cuenta_los_ajenos()
    {
        var m = await MundoAsync();
        using var e = m.E;
        var propio = await e.ProspectoOkAsync(m.Vendedor, "Prospecto Propio Ficticio", "55 0000 0301");
        var ajeno = await e.ProspectoOkAsync(m.Vendedor, "Prospecto Ajeno Ficticio", "55 0000 0302");
        foreach (var quien in new[] { m.Gerente, m.Vendedor })
        {
            foreach (var v in Variantes)
            {
                await MoverAsync(e, "crm_prospecto_dato", ajeno, v.Columna, v.Ajeno, "tercero_id");
                var lista = await SinEfectoAsync(e, $"GET prospectos, {v.Variante}", () => e.ObtenerAsync($"{Api}/prospectos", quien.Token));
                await MoverAsync(e, "crm_prospecto_dato", ajeno, v.Columna, v.Propio, "tercero_id");
                Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
                Assert.False(lista.Texto.Contains(ajeno, StringComparison.Ordinal), $"{v.Variante}: {lista.Texto}");
                Assert.Contains(propio, lista.Texto, StringComparison.Ordinal);
                Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
            }

            Assert.Equal(2, (await e.ObtenerAsync($"{Api}/prospectos", quien.Token)).Cuerpo.GetProperty("total").GetInt32());
        }
    }

    /// <summary>La última interacción y la próxima tarea de un documento por seguir propio: las ajenas no se muestran (la interacción es de la empresa; la tarea, de la sucursal).</summary>
    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_002_el_seguimiento_no_muestra_interacciones_ni_tareas_ajenas_de_un_documento_propio()
    {
        using var e = await EscenarioAsync();
        var ventas = await e.ConVentasAsync();
        var gerente = await e.UsuarioAsync("gerente", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioCrm.CotizacionCrear, EscenarioCrm.CotizacionTodas);
        var (cotizacion, _) = await e.CotizarAsync(ventas, gerente.Token);
        var ruta = $"{Api}/seguimiento";
        var sola = await e.ObtenerAsync(ruta, gerente.Token);
        Assert.Contains(cotizacion, sola.Texto, StringComparison.Ordinal);

        var relacionado = new { tipo = "ven.cotizacion", id = cotizacion };
        var r = await e.PublicarAsync($"{Api}/interacciones", gerente.Token, new { terceroId = ventas.Cliente, tipo = "llamada", resumen = "Llamada ficticia", relacionado });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var interaccion = r.Cuerpo.GetProperty("interaccion").GetProperty("id").GetString()!;
        var t = await e.PublicarAsync($"{Api}/tareas", gerente.Token, new { terceroId = ventas.Cliente, asunto = "Tarea relacionada ficticia", fechaCompromiso = e.Dia(2), relacionado });
        Assert.True(t.Estado == HttpStatusCode.Created, t.Texto);
        var tarea = t.Propiedad("id")!;
        var propia = (await e.ObtenerAsync(ruta, gerente.Token)).Texto;
        Assert.Contains(interaccion, propia, StringComparison.Ordinal);
        Assert.Contains(tarea, propia, StringComparison.Ordinal);

        await MoverAsync(e, "crm_interaccion", interaccion, "empresa_id", EscenarioDeSesion.OtraEmpresaId);
        foreach (var v in Variantes)
        {
            await MoverAsync(e, "crm_tarea", tarea, v.Columna, v.Ajeno);
            var con = await SinEfectoAsync(e, $"GET seguimiento, {v.Variante}", () => e.ObtenerAsync(ruta, gerente.Token));
            await MoverAsync(e, "crm_tarea", tarea, v.Columna, v.Propio);
            Assert.True(con.Estado == HttpStatusCode.OK, con.Texto);
            Assert.True(sola.Texto == con.Texto, $"seguimiento con {v.Variante}: {con.Texto}");
        }

        await MoverAsync(e, "crm_interaccion", interaccion, "empresa_id", EscenarioDeSesion.EmpresaId);
        Assert.Equal(propia, (await e.ObtenerAsync(ruta, gerente.Token)).Texto);
    }

    private static async Task<string[]> TextosAsync(Mundo m, string[] rutas)
    {
        var textos = new string[rutas.Length];
        for (var i = 0; i < rutas.Length; i++)
        {
            var r = await m.E.ObtenerAsync(rutas[i], m.Gerente.Token);
            Assert.True(r.Estado == HttpStatusCode.OK, $"{rutas[i]}: {r.Numero} {r.Texto}");
            textos[i] = r.Texto;
        }

        return textos;
    }
}

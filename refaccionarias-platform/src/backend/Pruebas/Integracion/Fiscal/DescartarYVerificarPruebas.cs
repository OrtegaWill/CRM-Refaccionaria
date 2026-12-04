using System.Net;
using MySqlConnector;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 6: <c>POST /comprobantes/{id}/descartar</c> y <c>/verificar</c>, y las <c>acciones</c> del comprobante. Rutas, estados, códigos y permisos escritos aquí (L4).
/// </summary>
public sealed class DescartarYVerificarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Emitir = "fis.factura.emitir";
    private const string Cancelar = "fis.factura.cancelar";
    private const string Consultar = "fis.comprobante.consultar";

    private static string Donde(Guid id) => $"comprobante_id = UUID_TO_BIN('{id}')";

    private static Task<int> VersionAsync(MundoDeTimbrado m, Guid id) =>
        m.E.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");

    private static Task<RespuestaHttp> PedirAsync(MundoDeTimbrado m, Guid id, string accion, string quien, object cuerpo, string? clave = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/fis/comprobantes/{id}/{accion}", quien, cuerpo, clave ?? Guid.NewGuid().ToString());

    private static async Task<RespuestaHttp> DescartarAsync(MundoDeTimbrado m, Guid id, string quien) =>
        await PedirAsync(m, id, "descartar", quien, new { motivo = "Datos equivocados.", version = await VersionAsync(m, id) });

    private static async Task<RespuestaHttp> VerificarAsync(MundoDeTimbrado m, Guid id, string quien) =>
        await PedirAsync(m, id, "verificar", quien, new { version = await VersionAsync(m, id) });

    private static async Task<string[]> AccionesAsync(MundoDeTimbrado m, Guid id, string quien)
    {
        var r = await m.E.ObtenerAsync($"/api/v1/fis/comprobantes/{id}", quien);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()!)];
    }

    private static async Task<Guid> PorConfirmarAsync(MundoDeTimbrado m)
    {
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.CodigoDesconocido);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        return id;
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto6_descartar_un_pendiente_libera_la_venta_con_bitacora_evento_e_idempotencia()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var documento = await m.VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await m.FacturarAsync(documento, id)).Estado);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "descarta", Emitir, Consultar);
        var cuerpo = new { motivo = "Datos equivocados.", version = await VersionAsync(m, id) };

        var r = await PedirAsync(m, id, "descartar", quien, cuerpo, "clave-descartar-1");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("descartado", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Empty(r.Cuerpo.GetProperty("acciones").EnumerateArray());
        Assert.Equal("terminada", await m.ColaAsync(id));
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante_documento", $"{Donde(id)} AND activo = 1"));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'descartar' AND mensaje = 'Datos equivocados.' AND creado_por IS NOT NULL"));
        Assert.Equal(1, await m.E.ContarAsync("core_bitacora", "entidad = 'fis_comprobante' AND accion = 'descartar'"));
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.descartado'"));

        var otra = await PedirAsync(m, id, "descartar", quien, cuerpo, "clave-descartar-1");
        Assert.Equal(HttpStatusCode.OK, otra.Estado);
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.descartado'"));

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Empty(m.Espia.Enviadas);
        Assert.Equal(HttpStatusCode.Created, (await m.FacturarAsync(documento)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto6_descartar_exige_permiso_datos_version_sucursal_y_pendiente_sin_cambiar_nada()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var timbrado = await m.ComprobanteAsync();
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        var incierto = await PorConfirmarAsync(m);
        var id = await m.ComprobanteAsync();
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "descarta", Emitir);
        var sinPermiso = await EscenarioFiscal.UsuarioAsync(m.E, "otro", Cancelar, Consultar);
        var version = await VersionAsync(m, id);

        Assert.Equal(HttpStatusCode.Forbidden, (await DescartarAsync(m, id, sinPermiso)).Estado);
        var sinMotivo = await PedirAsync(m, id, "descartar", quien, new { motivo = " ", version });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinMotivo.Estado, sinMotivo.Codigo));
        var vieja = await PedirAsync(m, id, "descartar", quien, new { motivo = "x", version = version + 1 });
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));
        var noExiste = await PedirAsync(m, Guid.CreateVersion7(), "descartar", quien, new { motivo = "x", version });
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (noExiste.Estado, noExiste.Codigo));

        foreach (var otro in new[] { timbrado, incierto })
        {
            var r = await DescartarAsync(m, otro, quien);
            Assert.Equal((HttpStatusCode.Conflict, "fis.comprobante.ya_enviado"), (r.Estado, r.Codigo));
        }

        // Pendiente que la revisión del arranque está buscando (entrada porConfirmar) y entrada enviando: tampoco.
        foreach (var cola in new[] { "porConfirmar", "enviando" })
        {
            await m.E.EjecutarAsync($"UPDATE fis_cola SET estado = '{cola}' WHERE {Donde(id)}");
            var r = await DescartarAsync(m, id, quien);
            Assert.Equal((HttpStatusCode.Conflict, "fis.comprobante.ya_enviado"), (r.Estado, r.Codigo));
        }

        // De otra sucursal no existe (BR-CORE-001).
        await m.E.EjecutarAsync($"UPDATE fis_cola SET estado = 'pendiente' WHERE {Donde(id)}");
        var ajeno = await EscenarioFiscal.UsuarioAsync(m.E, "ajeno", Emitir);
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET sucursal_id = (SELECT id FROM core_sucursal WHERE id <> UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') LIMIT 1) WHERE id = UUID_TO_BIN('{timbrado}')");
        var deOtra = await PedirAsync(m, timbrado, "descartar", ajeno, new { motivo = "x", version = 1 });
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (deOtra.Estado, deOtra.Codigo));

        Assert.Equal("pendiente", await m.EstadoAsync(id));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento", $"{Donde(id)} AND activo = 1"));
        Assert.Equal(0, await m.E.ContarAsync("fis_bitacora", "operacion = 'descartar'"));
        Assert.Equal(0, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.descartado'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto6_descartar_contra_la_cola_nunca_descarta_lo_que_se_envia()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "descarta", Emitir);

        // La cola ya lo tomó y está enviando.
        var tomado = await m.ComprobanteAsync();
        RespuestaHttp? durante = null;
        m.Espia.Observador = async () =>
        {
            durante = await DescartarAsync(m, tomado, quien);
            return "descartar";
        };
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        m.Espia.Observador = null;
        Assert.Equal((HttpStatusCode.Conflict, "fis.comprobante.ya_enviado"), (durante!.Estado, durante.Codigo));
        Assert.Equal("timbrado", await m.EstadoAsync(tomado));

        // A la vez: gana uno de los dos, completo.
        for (var i = 0; i < 12; i++)
        {
            var id = await m.ComprobanteAsync();
            var version = await VersionAsync(m, id);
            var cola = Task.Run(m.VueltaAsync);
            var descarte = Task.Run(async () =>
            {
                await Task.Delay(i % 4 * 5);
                return await PedirAsync(m, id, "descartar", quien, new { motivo = "Carrera.", version });
            });
            await Task.WhenAll(cola, descarte);
            var r = await descarte;
            var veces = m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id));
            if (r.Estado == HttpStatusCode.OK)
            {
                Assert.Equal(("descartado", 0), (await m.EstadoAsync(id), veces));
                Assert.Equal(0, await m.E.ContarAsync("fis_comprobante_documento", $"{Donde(id)} AND activo = 1"));
            }
            else
            {
                Assert.True(r.Estado == HttpStatusCode.Conflict, r.Texto);
                _ = await m.ProcesarAsync();
                Assert.Equal(("timbrado", 1), (await m.EstadoAsync(id), m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id))));
                Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento", $"{Donde(id)} AND activo = 1"));
            }

            Assert.Equal("terminada", await m.ColaAsync(id));
        }
    }

    [Theory(Timeout = 300_000)]
    [InlineData("descartar", "enviando", HttpStatusCode.Conflict)]
    [InlineData("verificar", "porConfirmar", HttpStatusCode.OK)]
    public async Task Punto8_descartar_y_verificar_toman_el_comprobante_antes_que_la_cola_como_el_anotar(string accion, string cola, HttpStatusCode esperado)
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        await m.E.EjecutarAsync($"UPDATE fis_cola SET estado = '{cola}' WHERE {Donde(id)}");
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "cruza", Emitir, Cancelar);
        var version = await VersionAsync(m, id);

        // Lo que hace el anotar de la cola: primero escribe el comprobante y después su entrada. Aquí se detiene entre las dos.
        await using var conexion = new MySqlConnection(m.E.Cadena);
        await conexion.OpenAsync();
        await using var anotar = await conexion.BeginTransactionAsync();
        async Task EjecutarAsync(string sql)
        {
            await using var comando = new MySqlCommand(sql, conexion, anotar);
            _ = await comando.ExecuteNonQueryAsync();
        }

        await EjecutarAsync($"UPDATE fis_comprobante SET actualizado_en = UTC_TIMESTAMP(3) WHERE id = UUID_TO_BIN('{id}')");
        var peticion = PedirAsync(m, id, accion, quien, new { motivo = "Cruce.", version });
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(peticion.IsCompleted, "La petición debe esperar al comprobante.");

        // Mientras espera no retiene la entrada: si la retuviera, esto sería un bloqueo mutuo y podría perderse la respuesta del proveedor.
        await EjecutarAsync($"SELECT id FROM fis_cola WHERE {Donde(id)} FOR UPDATE NOWAIT");
        await EjecutarAsync($"UPDATE fis_cola SET actualizado_en = UTC_TIMESTAMP(3) WHERE {Donde(id)}");
        await anotar.CommitAsync();

        var r = await peticion;
        Assert.True(r.Estado == esperado, r.Texto);
    }

    [Theory(Timeout = 300_000)]
    [InlineData("espera")]
    [InlineData("detener")]
    [InlineData("corte")]
    public async Task Punto8_la_cola_toma_el_comprobante_antes_que_su_entrada_al_anotar(string rama)
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        await using var conexion = new MySqlConnection(m.E.Cadena);
        await conexion.OpenAsync();
        MySqlTransaction? otro = null;
        var detenido = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task EjecutarAsync(string sql)
        {
            await using var comando = new MySqlCommand(sql, conexion, otro);
            _ = await comando.ExecuteNonQueryAsync();
        }

        // Lo que hacen descartar y verificar: primero el comprobante. Aquí se detienen antes de pedir la entrada.
        async Task<string> RetenerComprobanteAsync()
        {
            otro = await conexion.BeginTransactionAsync();
            await EjecutarAsync($"SELECT id FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}') FOR UPDATE");
            detenido.SetResult();
            return "retenido";
        }

        if (rama == "corte")
        {
            await m.E.EjecutarAsync($"UPDATE fis_cola SET estado = 'enviando', enviado_en = '2000-01-01' WHERE {Donde(id)}");
            _ = await RetenerComprobanteAsync();
        }
        else
        {
            m.Simulador.Programar(MundoDeTimbrado.Referencia(id), rama == "espera" ? GuionDeTimbrado.NoDisponible : GuionDeTimbrado.CuentaSinTimbres);
            m.Espia.Observador = RetenerComprobanteAsync; // Entre la toma, ya confirmada, y el anotar.
        }

        var vuelta = Task.Run(m.ProcesarAsync);
        await detenido.Task.WaitAsync(TimeSpan.FromSeconds(60));
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(vuelta.IsCompleted, "La cola debe esperar al comprobante.");

        // Mientras espera no retiene la entrada: si la retuviera, esto sería un bloqueo mutuo y podría perderse lo que contestó el proveedor.
        await EjecutarAsync($"SELECT id FROM fis_cola WHERE {Donde(id)} FOR UPDATE NOWAIT");
        await otro!.CommitAsync();
        await otro.DisposeAsync();
        _ = await vuelta;

        Assert.Equal(rama == "corte" ? 1 : 0, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'recuperar' AND resultado = 'corte'"));
        if (rama != "corte")
        {
            Assert.Equal("pendiente", await m.ColaAsync(id));
            Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'enviar' AND resultado = '{(rama == "espera" ? "noDisponible" : "cuentaDetenida")}'"));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto6_verificar_consulta_y_toma_el_timbre_del_proveedor_sin_reenviar()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await PorConfirmarAsync(m);
        await m.TimbrarPorFueraAsync(id);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "verifica", Cancelar);
        var cuerpo = new { version = await VersionAsync(m, id) };

        Assert.Equal(HttpStatusCode.Forbidden, (await VerificarAsync(m, id, await EscenarioFiscal.UsuarioAsync(m.E, "emite", Emitir))).Estado);
        var vieja = await PedirAsync(m, id, "verificar", quien, new { version = cuerpo.version + 1 });
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));

        var r = await PedirAsync(m, id, "verificar", quien, cuerpo, "clave-verificar-1");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("timbrado", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("terminada", await m.ColaAsync(id));
        Assert.Single(m.Espia.Enviadas);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'verificar' AND resultado = 'encontrado' AND creado_por IS NOT NULL"));
        Assert.Equal(1, await m.E.ContarAsync("core_bitacora", "entidad = 'fis_comprobante' AND accion = 'verificar'"));
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.timbrado'"));

        Assert.Equal(HttpStatusCode.OK, (await PedirAsync(m, id, "verificar", quien, cuerpo, "clave-verificar-1")).Estado);
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'verificar'"));
        var ya = await VerificarAsync(m, id, quien);
        Assert.Equal((HttpStatusCode.Conflict, "fis.comprobante.transicion_no_valida"), (ya.Estado, ya.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto8_verificar_sin_encontrarlo_nunca_envia_y_con_atencion_solo_vuelve_a_armar_con_prueba()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await PorConfirmarAsync(m);
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET requiere_atencion = 1 WHERE id = UUID_TO_BIN('{id}')");
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "verifica", Cancelar);

        // El proveedor no busca: no cambia nada.
        m.Simulador.ConsultaPorReferencia = false;
        var r = await VerificarAsync(m, id, quien);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(("porConfirmar", "porConfirmar"), (await m.EstadoAsync(id), await m.ColaAsync(id)));
        m.Simulador.ConsultaPorReferencia = true;

        // No existe, con atención y antes de 70 h: no regresa a la cola.
        Assert.Equal(HttpStatusCode.OK, (await VerificarAsync(m, id, quien)).Estado);
        Assert.Equal(("porConfirmar", "porConfirmar"), (await m.EstadoAsync(id), await m.ColaAsync(id)));

        // Pasadas 70 h: la primera búsqueda no basta aunque se repita enseguida; la segunda, 10 minutos después, sí.
        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        quien = await m.E.TokenDeAsync("verifica");
        await m.E.EjecutarAsync($"UPDATE fis_cola SET no_existe_veces = 0, no_existe_desde = NULL WHERE {Donde(id)}");
        Assert.Equal(HttpStatusCode.OK, (await VerificarAsync(m, id, quien)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await VerificarAsync(m, id, quien)).Estado);
        Assert.Equal(("porConfirmar", "porConfirmar"), (await m.EstadoAsync(id), await m.ColaAsync(id)));
        Assert.Single(m.Espia.Enviadas);
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        quien = await m.E.TokenDeAsync("verifica");
        var armado = await VerificarAsync(m, id, quien);
        Assert.True(armado.Estado == HttpStatusCode.OK, armado.Texto);
        Assert.Equal("pendiente", armado.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(2, await m.E.ConsultarEscalarAsync<int>($"SELECT armado_numero FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Single(m.Espia.Enviadas);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("timbrado", await m.EstadoAsync(id));

        // Sin atención y no encontrado: la consulta lo regresa a la cola, que reenvía los mismos bytes; verificar no envía.
        var otro = await PorConfirmarAsync(m);
        var enviadas = m.Espia.Enviadas.Count;
        Assert.Equal(HttpStatusCode.OK, (await VerificarAsync(m, otro, quien)).Estado);
        Assert.Equal(("porConfirmar", "pendiente"), (await m.EstadoAsync(otro), await m.ColaAsync(otro)));
        Assert.Equal(enviadas, m.Espia.Enviadas.Count);
        var descarte = await DescartarAsync(m, otro, await EscenarioFiscal.UsuarioAsync(m.E, "descarta", Emitir));
        Assert.Equal((HttpStatusCode.Conflict, "fis.comprobante.ya_enviado"), (descarte.Estado, descarte.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto6_acciones_segun_los_permisos_de_la_sesion_y_el_estado()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var timbrado = await m.ComprobanteAsync();
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        var incierto = await PorConfirmarAsync(m);
        var pendiente = await m.ComprobanteAsync();
        var consulta = await EscenarioFiscal.UsuarioAsync(m.E, "consulta", Consultar);
        var emite = await EscenarioFiscal.UsuarioAsync(m.E, "emite", Consultar, Emitir);
        var cancela = await EscenarioFiscal.UsuarioAsync(m.E, "cancela", Consultar, Cancelar);

        foreach (var id in new[] { timbrado, incierto, pendiente })
        {
            Assert.Empty(await AccionesAsync(m, id, consulta));
        }

        Assert.Equal(["descartar"], await AccionesAsync(m, pendiente, emite));
        Assert.Empty(await AccionesAsync(m, pendiente, cancela));
        Assert.Equal(["verificar"], await AccionesAsync(m, incierto, cancela));
        Assert.Empty(await AccionesAsync(m, incierto, emite));
        Assert.Equal(["sustituir", "cancelar"], await AccionesAsync(m, timbrado, cancela));
        Assert.Empty(await AccionesAsync(m, timbrado, emite));

        var lista = await m.E.ObtenerAsync("/api/v1/fis/comprobantes?estado=pendiente", emite);
        Assert.Equal("descartar", lista.Cuerpo.GetProperty("datos")[0].GetProperty("acciones")[0].GetString());
    }
}

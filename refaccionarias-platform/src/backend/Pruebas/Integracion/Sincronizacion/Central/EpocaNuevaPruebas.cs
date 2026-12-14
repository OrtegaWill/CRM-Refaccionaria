using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-618 (SPEC-SYN-002 §8.9 puntos 1 y 2; CP-SYN-69): época nueva al restaurar un respaldo. Comando <c>nueva-epoca</c> de la sucursal, adopción de la
/// época en el central por latido o lote, rechazo del servidor viejo y de un salto, y confirmación sin duplicar de un evento ya recibido en otra época.
/// Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EpocaNuevaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Organizacion = "00000000-0000-7000-8000-00000000f001";
    private const string Empresa = "00000000-0000-7000-8000-00000000f002";
    private const string Sucursal = "00000000-0000-7000-8000-00000000f003";
    private const string OtraSucursal = "00000000-0000-7000-8000-00000000f004";
    private static readonly Guid S1 = Guid.Parse(Sucursal);
    private static readonly Guid S2 = Guid.Parse(OtraSucursal);

    private static string Id(int clave) => "00000000-0000-7000-8618-" + clave.ToString("x12", CultureInfo.InvariantCulture);

    private static string Sobre(int clave, long secuencia, int epoca, string sucursal = Sucursal, string datos = "{\"importe\":2417.63}") =>
        "{\"id\":\"" + Id(clave) + "\",\"tipo\":\"pruebab.evento.ficticio\",\"version\":1,\"organizacionId\":\"" + Organizacion + "\",\"empresaId\":\"" + Empresa
        + "\",\"sucursalId\":\"" + sucursal + "\",\"dispositivoId\":null,\"usuarioId\":null,\"operacionId\":null,\"epoca\":" + epoca.ToString(CultureInfo.InvariantCulture)
        + ",\"secuencia\":" + secuencia.ToString(CultureInfo.InvariantCulture) + ",\"ocurrio\":\"2026-11-30T11:00:00.000Z\",\"datos\":" + datos + "}";

    /// <summary>Lote de la época <paramref name="epoca"/> desde <paramref name="desde"/>; cada evento lleva la clave dada (su id), en orden.</summary>
    private static string Lote(int epoca, long desde, int[] claves, string sucursal = Sucursal, string? datos = null) =>
        "{\"epoca\":" + epoca.ToString(CultureInfo.InvariantCulture) + ",\"desde\":" + desde.ToString(CultureInfo.InvariantCulture) + ",\"eventos\":["
        + string.Join(",", claves.Select((k, i) => datos is null ? Sobre(k, desde + i, epoca, sucursal) : Sobre(k, desde + i, epoca, sucursal, datos))) + "]}";

    private static string Latido(int epoca) =>
        "{\"epoca\":" + epoca.ToString(CultureInfo.InvariantCulture)
        + ",\"version\":\"1.0.0\",\"secuenciaActual\":0,\"pendientes\":0,\"versiones\":[],\"reloj\":\"2026-11-30T12:00:00Z\",\"disco\":null,\"respaldo\":null}";

    private static async Task<long> NumeroAsync(EscenarioCentral c, string sql) => Convert.ToInt64(await c.EscalarAsync(sql), CultureInfo.InvariantCulture);

    private static string Epoca(Guid sucursal) => $"SELECT epoca FROM syn_sucursal_enlace WHERE sucursal_id = UUID_TO_BIN('{sucursal}') AND estado <> 'revocado'";

    private static string Recibido(Guid sucursal) => $"SELECT recibido_hasta FROM syn_estado_sucursal WHERE sucursal_id = UUID_TO_BIN('{sucursal}')";

    [Fact(Timeout = 120_000)]
    public async Task IT618_CP_SYN_69_epoca_mas_uno_se_adopta_el_servidor_viejo_y_el_salto_reciben_409_y_la_otra_sucursal_no_cambia()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;
        var (_, tokenOtra, servidorOtra) = await c.EnlaceConTokenAsync(S2);
        using var _servidorOtra = servidorOtra;
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", token, Lote(1, 1, [1, 2, 3]))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", tokenOtra, Lote(1, 1, [101, 102, 103], OtraSucursal))).Estado);
        await using (var alcance = c.Servicios.CreateAsyncScope())
        {
            Assert.True((await alcance.ServiceProvider.GetRequiredService<EmitirOrden>().EjecutarAsync(
                EscenarioCentral.Sesion, S1, "suspenderPc", Guid.Parse("00000000-0000-7000-8618-0000000000aa"), CancellationToken.None)).EsCorrecto);
        }

        // Salto de dos épocas: no se adopta (mutación 2).
        var saltoLatido = await c.ConTokenAsync("latido", token, Latido(3));
        var saltoLote = await c.ConTokenAsync("eventos", token, Lote(3, 1, [9]));
        Assert.Equal((HttpStatusCode.Conflict, "syn.lote.epoca", 1), (saltoLatido.Estado, saltoLatido.Cuerpo.GetProperty("codigo").GetString(), saltoLatido.Cuerpo.GetProperty("epocaVigente").GetInt32()));
        Assert.Equal((HttpStatusCode.Conflict, "syn.lote.epoca", 1), (saltoLote.Estado, saltoLote.Cuerpo.GetProperty("codigo").GetString(), saltoLote.Cuerpo.GetProperty("epocaVigente").GetInt32()));
        Assert.Equal(1, await NumeroAsync(c, Epoca(S1)));

        // Época vigente más uno por el latido: se adopta, lo recibido vuelve a cero y queda bitácora.
        var nueva = await c.ConTokenAsync("latido", token, Latido(2));
        Assert.Equal(HttpStatusCode.OK, nueva.Estado);
        Assert.Equal(0, nueva.Cuerpo.GetProperty("recibidoHasta").GetInt64());
        Assert.Equal(2, await NumeroAsync(c, Epoca(S1)));
        Assert.Equal(0, await NumeroAsync(c, Recibido(S1)));
        Assert.Equal(2, await NumeroAsync(c, $"SELECT epoca FROM syn_estado_sucursal WHERE sucursal_id = UUID_TO_BIN('{Sucursal}')"));
        Assert.Equal(1, await NumeroAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'epoca_nueva' AND JSON_EXTRACT(valores_nuevos, '$.epoca') = 2"));

        // La otra sucursal no cambia (mutación 6).
        Assert.Equal(1, await NumeroAsync(c, Epoca(S2)));
        Assert.Equal(3, await NumeroAsync(c, Recibido(S2)));
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", tokenOtra, Lote(1, 4, [104], OtraSucursal))).Estado);

        // El servidor viejo: 409 en el latido sin órdenes ni cambios, y 409 en los eventos sin guardar nada (mutación 1).
        var filas = await NumeroAsync(c, "SELECT COUNT(*) FROM syn_bandeja_entrada");
        var viejoLatido = await c.ConTokenAsync("latido", token, Latido(1));
        var viejoLote = await c.ConTokenAsync("eventos", token, Lote(1, 4, [4]));
        Assert.Equal((HttpStatusCode.Conflict, "syn.lote.epoca", 2), (viejoLatido.Estado, viejoLatido.Cuerpo.GetProperty("codigo").GetString(), viejoLatido.Cuerpo.GetProperty("epocaVigente").GetInt32()));
        Assert.False(viejoLatido.Cuerpo.TryGetProperty("ordenes", out _), viejoLatido.Texto);
        Assert.False(viejoLatido.Cuerpo.TryGetProperty("hayCambios", out _), viejoLatido.Texto);
        Assert.Equal((HttpStatusCode.Conflict, "syn.lote.epoca", 2), (viejoLote.Estado, viejoLote.Cuerpo.GetProperty("codigo").GetString(), viejoLote.Cuerpo.GetProperty("epocaVigente").GetInt32()));
        Assert.Equal(filas, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_bandeja_entrada"));

        // La época nueva empieza en la secuencia 1.
        var primero = await c.ConTokenAsync("eventos", token, Lote(2, 1, [21, 22]));
        Assert.Equal(HttpStatusCode.OK, primero.Estado);
        Assert.Equal(2, primero.Cuerpo.GetProperty("recibidoHasta").GetInt64());
    }

    [Fact(Timeout = 120_000)]
    public async Task IT618_6_un_evento_ya_recibido_en_otra_epoca_se_confirma_sin_duplicar_y_otro_contenido_con_el_mismo_id_es_secuencia_usada()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", token, Lote(1, 1, [1, 2, 3, 4]))).Estado);

        // El respaldo tenía 3 y 4 pendientes: la sucursal los renumera como 1 y 2 de la época 2 y agrega uno nuevo. El lote adopta la época.
        var lote = Lote(2, 1, [3, 4, 5]);
        var r = await c.ConTokenAsync("eventos", token, lote);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(3, r.Cuerpo.GetProperty("recibidoHasta").GetInt64());
        Assert.Equal(5, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM syn_bandeja_entrada WHERE epoca = 2 AND secuencia = 3 AND id = UUID_TO_BIN('{Id(5)}')"));
        Assert.Equal(1, await NumeroAsync(c, $"SELECT epoca FROM syn_bandeja_entrada WHERE id = UUID_TO_BIN('{Id(3)}')"));

        // La respuesta se perdió: el mismo lote otra vez se confirma igual, sin duplicar ni detener el envío (mutación 4).
        var repetido = await c.ConTokenAsync("eventos", token, lote);
        Assert.Equal(HttpStatusCode.OK, repetido.Estado);
        Assert.Equal(3, repetido.Cuerpo.GetProperty("recibidoHasta").GetInt64());
        Assert.Equal(5, await NumeroAsync(c, "SELECT COUNT(*) FROM syn_bandeja_entrada"));

        // El mismo id con otro contenido no es el mismo evento.
        var otro = await c.ConTokenAsync("eventos", token, Lote(2, 4, [1], datos: "{\"importe\":9999.01}"));
        Assert.Equal(HttpStatusCode.Conflict, otro.Estado);
        Assert.Equal("syn.lote.secuencia_usada", otro.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(1, await NumeroAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alerta_secuencia'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT618_dos_latidos_simultaneos_con_la_epoca_nueva_la_adoptan_una_sola_vez()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("latido", token, Latido(1))).Estado);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.ConTokenAsync("latido", token, Latido(2))));

        Assert.All(respuestas, x => Assert.Equal(HttpStatusCode.OK, x.Estado));
        Assert.Equal(2, await NumeroAsync(c, Epoca(S1)));
        Assert.Equal(1, await NumeroAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE accion = 'epoca_nueva'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT618_CP_SYN_69_restaurar_y_correr_nueva_epoca_renumera_los_pendientes_sube_lo_nuevo_y_el_servidor_viejo_se_detiene()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.EventosAsync(1, 6, porOperacion: 2);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.Equal(6, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        var ids3y4 = await e.Sucursal.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(BIN_TO_UUID(id) ORDER BY secuencia) FROM syn_bandeja_salida WHERE secuencia IN (3, 4)");

        // El respaldo de ayer: 1 y 2 enviados, 3 y 4 pendientes (llegaron al central después del respaldo), 5 y 6 no existían.
        await e.Sucursal.EjecutarAsync(
            "DELETE FROM syn_bandeja_salida WHERE secuencia > 4; UPDATE syn_bandeja_salida SET estado = 'pendiente', enviado_en = NULL WHERE secuencia IN (3, 4); "
            + "UPDATE syn_enlace SET recibido_hasta = 2, aplicado_hasta = 2; UPDATE syn_bandeja_contador SET ultima_secuencia = 4");

        var r = await e.EnAlcanceAsync(p => p.GetRequiredService<AbrirEpocaNueva>().EjecutarAsync(null, CancellationToken.None));

        Assert.Equal(new ResultadoDeEpocaNueva(false, false, 1, 2, 2), r);
        Assert.Equal(2, await e.EnSucursalAsync("SELECT epoca FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(2, await e.EnSucursalAsync("SELECT epoca FROM syn_bandeja_contador"));
        Assert.Equal(2, await e.EnSucursalAsync("SELECT ultima_secuencia FROM syn_bandeja_contador"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT recibido_hasta FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(ids3y4, await e.Sucursal.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(BIN_TO_UUID(id) ORDER BY secuencia) FROM syn_bandeja_salida WHERE epoca = 2 AND secuencia IN (1, 2) AND estado = 'pendiente'"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE epoca = 1 AND estado = 'pendiente'"));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'epoca_nueva'"));

        // Una venta después de restaurar nace en la época nueva (la bandeja toma la del contador; mutación 3).
        await e.EnAlcanceAsync(async p =>
        {
            var operacion = p.GetRequiredService<IConexionOperacion>();
            var eventos = p.GetRequiredService<IEventos>();
            var hecho = await operacion.EjecutarAsync(
                async ct =>
                {
                    _ = await eventos.PublicarAsync(
                        new EventoNuevo(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "pruebab.evento.ficticio", 1, "{\"importe\":2417.63}", DateTimeOffset.UtcNow), ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None);
            Assert.True(hecho.EsCorrecto);
            return 0;
        });
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE epoca = 2 AND secuencia = 3"));

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.Equal(7, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(2, await e.EnCentralAsync("SELECT epoca FROM syn_sucursal_enlace"));
        Assert.Equal(3, await e.EnSucursalAsync("SELECT recibido_hasta FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));

        // El servidor viejo (época 1) se enciende: el envío y el latido se detienen sin entregar nada.
        await e.Sucursal.EjecutarAsync("UPDATE syn_enlace SET epoca = 1, recibido_hasta = 6; UPDATE syn_bandeja_contador SET epoca = 1");
        await e.EventosAsync(7, 1);
        Assert.Equal(VueltaDelEnlace.Detenida, await e.VueltaAsync());
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE envio_detenido = 'epoca'"));
        Assert.Equal(7, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        await e.Sucursal.EjecutarAsync("UPDATE syn_enlace SET envio_detenido = NULL");
        Assert.Equal(VueltaDelEnlace.Detenida, await e.LatidoAsync());
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE envio_detenido = 'epoca'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT618_la_confirmacion_de_un_lote_de_la_epoca_vieja_que_llega_despues_de_nueva_epoca_no_toca_la_epoca_nueva()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.EventosAsync(1, 3, porOperacion: 1);
        var puerta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Red.Retraso = puerta;

        // Barrera: el lote de la época 1 ya está armado y la llamada espera en la red; mientras tanto se restaura y corre nueva-epoca.
        var vuelta = e.VueltaAsync();
        await e.Red.EnLaPuerta.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var r = await e.EnAlcanceAsync(p => p.GetRequiredService<AbrirEpocaNueva>().EjecutarAsync(null, CancellationToken.None));
        Assert.Equal(3, r.Renumerados);
        puerta.SetResult();
        Assert.Equal(VueltaDelEnlace.Enviada, await vuelta);

        // El central confirmó 3 de la época 1: la sucursal no lo anota en la época 2 ni marca nada enviado.
        Assert.Equal(3, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT recibido_hasta FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(3, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE epoca = 2 AND estado = 'pendiente'"));

        // La vuelta siguiente sube la época 2 desde 1: el central la adopta y confirma los ya recibidos sin duplicarlos.
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.Equal(2, await e.EnCentralAsync("SELECT epoca FROM syn_sucursal_enlace"));
        Assert.Equal(3, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"));
        Assert.Equal(3, await e.EnSucursalAsync("SELECT recibido_hasta FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));
    }

    private static Action<WebApplicationBuilder> Entorno(string cadena) => constructor =>
    {
        constructor.Environment.EnvironmentName = "Production";
        constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
        });
    };

    private static async Task<(int Salida, string Texto, string Errores)> CorrerAsync(string cadena, params string[] args)
    {
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, Entorno(cadena));
        return (codigo, salida.ToString(), errores.ToString());
    }

    [Fact(Timeout = 180_000)]
    public async Task IT618_1_comando_nueva_epoca_sin_enlace_no_hace_nada_y_con_enlace_sube_enlace_y_contador_juntos()
    {
        using var s = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var sinEnlace = await CorrerAsync(s.Cadena, "nueva-epoca");
        Assert.True(sinEnlace.Salida == 0, sinEnlace.Errores + sinEnlace.Texto);
        Assert.Contains("Sin enlace", sinEnlace.Texto, StringComparison.Ordinal);
        Assert.Equal(0L, await s.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'epoca_nueva'"));

        await s.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, recibido_hasta, envio_detenido, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN('00000000-0000-7000-8618-0000000000e1'), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'adoptar', UNHEX(SHA2('ficticia', 256)), 1, 9, 'epoca', 'enlazado', "
            + "UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)); "
            + $"INSERT INTO syn_bandeja_contador (sucursal_id, ultima_secuencia, epoca) VALUES (UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 0, 3) AS n "
            + "ON DUPLICATE KEY UPDATE epoca = 3");

        // Enlace en 1 y contador en 3: los dos quedan en la misma, la mayor más uno (mutación 5).
        var subida = await CorrerAsync(s.Cadena, "nueva-epoca");
        Assert.True(subida.Salida == 0, subida.Errores + subida.Texto);
        Assert.Equal(4, await s.ConsultarEscalarAsync<int>("SELECT epoca FROM syn_enlace"));
        Assert.Equal(4, await s.ConsultarEscalarAsync<int>("SELECT epoca FROM syn_bandeja_contador"));
        Assert.Equal(0L, await s.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_enlace WHERE envio_detenido IS NOT NULL OR recibido_hasta <> 0"));

        // --epoca fija la época; si no sube, nada cambia (D3).
        var igual = await CorrerAsync(s.Cadena, "nueva-epoca", "--epoca", "4");
        var malo = await CorrerAsync(s.Cadena, "nueva-epoca", "--epoca", "cuatro");
        var fijada = await CorrerAsync(s.Cadena, "nueva-epoca", "--epoca", "7");
        Assert.Equal(1, igual.Salida);
        Assert.Equal(2, malo.Salida);
        Assert.True(fijada.Salida == 0, fijada.Errores + fijada.Texto);
        Assert.Equal(7, await s.ConsultarEscalarAsync<int>("SELECT epoca FROM syn_enlace"));
        Assert.Equal(7, await s.ConsultarEscalarAsync<int>("SELECT epoca FROM syn_bandeja_contador"));
        Assert.Equal(2L, await s.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'epoca_nueva'"));
    }
}

using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Transversales;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-036, SPEC-SYN-002 §13.1 y DEC-139: los eventos de una operación se escriben al final, justo antes de confirmar, de modo que el contador de la sucursal es siempre el
/// último bloqueo y una venta con piezas no se interbloquea con una de solo servicios.
/// </summary>
public sealed class BandejaAlFinalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string ConPiezas = "/api/v1/pruebab/venta-con-piezas";
    private const string DeServicios = "/api/v1/pruebab/venta-de-servicios";

    private Task<EscenarioDeSesion> EscenarioAsync(IReadOnlyDictionary<string, string?>? ajustes = null) =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes ?? EscenarioInventarios.Ajustes, [new ModuloDeMostradorDePrueba()]);

    private static Task<RespuestaHttp> VentaAsync(EscenarioDeSesion e, string token, string ruta, object cuerpo, string clave) =>
        e.EnviarAsync(HttpMethod.Post, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, [("Idempotency-Key", clave)]);

    private static async Task<(string Admin, string Almacen, string[] Productos)> MostradorAsync(EscenarioDeSesion e, int productos)
    {
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var lista = new List<string>();
        for (var i = 0; i < productos; i++)
        {
            var producto = await e.ProductoAsync(admin, unidad, "MOS-" + i);
            Assert.True((await e.EntradaAsync(admin, producto, almacen, 1000m, 3m)).EsCorrecto);
            lista.Add(producto);
        }

        var serie = await e.PublicarAsync("/api/v1/core/series", admin, new { tipoDocumento = ModuloDeMostradorDePrueba.TipoDeFolio, prefijo = "V-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        return (admin, almacen, [.. lista]);
    }

    /// <summary>Cuenta, con literales propios, las repeticiones de las operaciones del módulo de prueba que publica el medidor de la plataforma.</summary>
    private sealed class CuentaDeReintentos : IDisposable
    {
        private readonly MeterListener _escucha = new();
        private long _total;

        public CuentaDeReintentos()
        {
            _escucha.InstrumentPublished = (instrumento, escucha) =>
            {
                if (instrumento.Meter.Name == "Plataforma.Operaciones" && instrumento.Name == "plataforma.operacion.reintentos")
                {
                    escucha.EnableMeasurementEvents(instrumento);
                }
            };
            _escucha.SetMeasurementEventCallback<long>((_, medida, etiquetas, _) =>
            {
                foreach (var etiqueta in etiquetas)
                {
                    if (etiqueta.Key == "operacion" && etiqueta.Value is string operacion && operacion.Contains("/pruebab/", StringComparison.Ordinal))
                    {
                        _ = Interlocked.Add(ref _total, medida);
                    }
                }
            });
            _escucha.Start();
        }

        public long Total => Interlocked.Read(ref _total);

        public void Dispose() => _escucha.Dispose();
    }

    private static async Task<List<object[]>> FilasAsync(EscenarioDeSesion e, string sql)
    {
        var filas = new List<object[]>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            var fila = new object[lector.FieldCount];
            _ = lector.GetValues(fila);
            filas.Add(fila);
        }

        return filas;
    }

    /// <summary>
    /// La última secuencia ya usada en la sucursal de la sesión: el inicio de sesión publica <c>core.sesion.registrada</c> (IT-690), así que la primera operación de la prueba
    /// no empieza en 1. Las secuencias que la prueba espera se cuentan desde aquí.
    /// </summary>
    private static Task<long> SecuenciaDespuesDelInicioAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<long>($"SELECT COALESCE(MAX(secuencia), 0) FROM syn_bandeja_salida WHERE sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");

    private const string SinEventosDeSesion = "tipo <> 'core.sesion.registrada'";

    /// <summary>La secuencia de cada sucursal va de 1 al valor de su contador, sin huecos ni repetidos.</summary>
    private static async Task AssertSecuenciaSinHuecosAsync(EscenarioDeSesion e)
    {
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM syn_bandeja_contador c WHERE c.ultima_secuencia <> (SELECT COUNT(*) FROM syn_bandeja_salida b WHERE b.sucursal_id = c.sucursal_id) "
            + "OR c.ultima_secuencia <> (SELECT COALESCE(MAX(b.secuencia), 0) FROM syn_bandeja_salida b WHERE b.sucursal_id = c.sucursal_id) "
            + "OR 1 <> (SELECT COALESCE(MIN(b.secuencia), 1) FROM syn_bandeja_salida b WHERE b.sucursal_id = c.sucursal_id)"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida b WHERE NOT EXISTS (SELECT 1 FROM syn_bandeja_contador c WHERE c.sucursal_id = b.sucursal_id)"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_1_ventas_con_piezas_y_de_solo_servicios_a_la_vez_terminan_todas_sin_interbloqueo()
    {
        const int Cajas = 6;
        const int VentasPorCaja = 25;
        using var e = await EscenarioAsync();
        var (admin, almacen, productos) = await MostradorAsync(e, Cajas);
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida");
        using var reintentos = new CuentaDeReintentos();

        // Seis cajas venden piezas (cada una su producto: solo las cruza el contador de la bandeja y el folio) y seis venden solo servicios, todas a la vez.
        var respuestas = (await Task.WhenAll(Enumerable.Range(0, Cajas * 2).Select(caja => Task.Run(async () =>
        {
            var propias = new List<RespuestaHttp>();
            for (var i = 0; i < VentasPorCaja; i++)
            {
                propias.Add(caja < Cajas
                    ? await VentaAsync(e, admin, ConPiezas, new { conceptoId = productos[caja], almacenId = almacen }, $"p-{caja}-{i}")
                    : await VentaAsync(e, admin, DeServicios, new { }, $"s-{caja}-{i}"));
            }

            return propias;
        })))).SelectMany(r => r).ToList();

        var rechazadas = respuestas.Where(r => r.Estado != HttpStatusCode.Created).Select(r => $"{(int)r.Estado} {r.Codigo}").GroupBy(t => t).Select(g => $"{g.Count()} x {g.Key}").ToList();
        Assert.True(rechazadas.Count == 0, "Operaciones que no terminaron: " + string.Join("; ", rechazadas));

        // Terminaron porque ya no se cruzan, no porque el reintento las rescató: ninguna tuvo que repetirse.
        Assert.Equal(0, reintentos.Total);

        const int Ventas = Cajas * 2 * VentasPorCaja;
        Assert.Equal(Enumerable.Range(1, Ventas).Select(n => $"V-{n:D6}"), respuestas.Select(r => r.Propiedad("folio")!).Order());
        Assert.Equal(Ventas, await e.ContarAsync("syn_bandeja_salida", $"tipo = '{ModuloDeMostradorDePrueba.EventoDeVenta}'"));
        Assert.Equal(Cajas * VentasPorCaja, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        var total = await e.ContarAsync("syn_bandeja_salida");
        Assert.Equal(eventosAntes + Ventas + (Cajas * VentasPorCaja), total);
        Assert.Equal(total, await e.ConsultarEscalarAsync<long>("SELECT MAX(secuencia) FROM syn_bandeja_salida"));
        Assert.Equal(total, await e.ConsultarEscalarAsync<long>("SELECT ultima_secuencia FROM syn_bandeja_contador"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_2_el_evento_existe_solo_si_la_operacion_se_confirmo_y_la_secuencia_no_tiene_huecos_con_concurrencia_y_operaciones_revertidas()
    {
        const int Cajas = 4;
        const int VentasPorCaja = 20;
        using var e = await EscenarioAsync();
        var (admin, almacen, productos) = await MostradorAsync(e, Cajas);
        var antes = await e.ContarAsync("syn_bandeja_salida");

        // La mitad de las ventas falla al final, después de mover inventario, tomar folio y publicar: se revierten enteras.
        var respuestas = (await Task.WhenAll(Enumerable.Range(0, Cajas * 2).Select(caja => Task.Run(async () =>
        {
            var propias = new List<(bool Falla, RespuestaHttp Respuesta)>();
            for (var i = 0; i < VentasPorCaja; i++)
            {
                var falla = (i + caja) % 2 == 1;
                propias.Add((falla, caja < Cajas
                    ? await VentaAsync(e, admin, ConPiezas, new { conceptoId = productos[caja], almacenId = almacen, falla }, $"p-{caja}-{i}")
                    : await VentaAsync(e, admin, DeServicios, new { falla }, $"s-{caja}-{i}")));
            }

            return propias;
        })))).SelectMany(r => r).ToList();

        Assert.All(respuestas, r => Assert.Equal(r.Falla ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.Created, r.Respuesta.Estado));
        const int Confirmadas = Cajas * 2 * VentasPorCaja / 2;
        const int ConPiezasConfirmadas = Cajas * VentasPorCaja / 2;

        // Un evento por venta confirmada, con su folio; ninguno de las revertidas, que tampoco consumieron folio ni movieron inventario.
        var folios = respuestas.Where(r => !r.Falla).Select(r => r.Respuesta.Propiedad("folio")!).Order().ToList();
        Assert.Equal(Enumerable.Range(1, Confirmadas).Select(n => $"V-{n:D6}"), folios);
        var publicados = (await FilasAsync(e, $"SELECT JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.folio')) FROM syn_bandeja_salida WHERE tipo = '{ModuloDeMostradorDePrueba.EventoDeVenta}'"))
            .Select(f => (string)f[0]).Order().ToList();
        Assert.Equal(folios, publicados);
        Assert.Equal(ConPiezasConfirmadas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(antes + Confirmadas + ConPiezasConfirmadas, await e.ContarAsync("syn_bandeja_salida"));
        await AssertSecuenciaSinHuecosAsync(e);

        // Cada operación tiene un solo operacion_id, distinto del de las demás, y sus eventos son consecutivos y en el orden en que se publicaron (primero INV).
        var operaciones = await FilasAsync(
            e,
            "SELECT COUNT(*), MAX(secuencia) - MIN(secuencia) + 1, GROUP_CONCAT(tipo ORDER BY secuencia SEPARATOR ',') FROM syn_bandeja_salida "
            + $"WHERE secuencia > {antes} GROUP BY operacion_id");
        Assert.Equal(Confirmadas, operaciones.Count);
        Assert.All(operaciones, o => Assert.Equal(Convert.ToInt64(o[0], System.Globalization.CultureInfo.InvariantCulture), Convert.ToInt64(o[1], System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(ConPiezasConfirmadas, operaciones.Count(o => (string)o[2] == "inv.movimiento.registrado,pruebab.venta.confirmada"));
        Assert.Equal(Confirmadas - ConPiezasConfirmadas, operaciones.Count(o => (string)o[2] == "pruebab.venta.confirmada"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_IT036_2_los_eventos_de_una_operacion_conservan_el_orden_en_que_se_publicaron_y_llevan_el_mismo_operacion_id_en_cada_sucursal()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var inicio = await SecuenciaDespuesDelInicioAsync(e);

        Assert.Equal(HttpStatusCode.Created, (await VentaAsync(e, admin, "/api/v1/pruebab/muchos-eventos", new { cuantos = 120 }, "m-1")).Estado);
        Assert.Equal(HttpStatusCode.Created, (await VentaAsync(e, admin, "/api/v1/pruebab/muchos-eventos", new { cuantos = 7, otraSucursal = true }, "m-2")).Estado);

        var filas = (await FilasAsync(e, $"SELECT BIN_TO_UUID(sucursal_id), secuencia, CAST(JSON_EXTRACT(cuerpo, '$.n') AS SIGNED), BIN_TO_UUID(operacion_id) FROM syn_bandeja_salida WHERE {SinEventosDeSesion} ORDER BY sucursal_id, secuencia"))
            .Select(f => (Sucursal: Guid.Parse((string)f[0]), Secuencia: Convert.ToInt64(f[1], System.Globalization.CultureInfo.InvariantCulture), N: Convert.ToInt32(f[2], System.Globalization.CultureInfo.InvariantCulture), Operacion: (string)f[3]))
            .ToList();
        var propia = filas.Where(f => f.Sucursal == EscenarioDeSesion.SucursalId).ToList();
        var otra = filas.Where(f => f.Sucursal == EscenarioDeSesion.OtraSucursalId).ToList();

        // Primera operación: 120 eventos (más de un lote de inserción), en orden. Segunda: los pares aquí y los impares en la otra sucursal, cada una en su orden.
        Assert.Equal(Enumerable.Range(1, 123).Select(n => inicio + n), propia.Select(f => f.Secuencia));
        Assert.Equal([.. Enumerable.Range(1, 120), 2, 4, 6], propia.Select(f => f.N));
        Assert.Equal([1L, 2L, 3L, 4L], otra.Select(f => f.Secuencia));
        Assert.Equal([1, 3, 5, 7], otra.Select(f => f.N));
        Assert.Single(propia.Take(120).Select(f => f.Operacion).Distinct());
        var segunda = Assert.Single(propia.Skip(120).Concat(otra).Select(f => f.Operacion).Distinct());
        Assert.NotEqual(propia[0].Operacion, segunda);
        await AssertSecuenciaSinHuecosAsync(e);
    }

    private static async Task<MySqlConnection> RetenerAsync(EscenarioDeSesion e, string producto)
    {
        var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand("START TRANSACTION", conexion).ExecuteNonQueryAsync();
        _ = await new MySqlCommand($"SELECT id FROM inv_costo WHERE concepto_id = UUID_TO_BIN('{producto}') FOR UPDATE", conexion).ExecuteScalarAsync();
        return conexion;
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_3_una_operacion_que_se_reintenta_no_repite_movimientos_bitacora_autorizacion_consumida_folio_ni_eventos()
    {
        const string Ruta = "/api/v1/pruebab/operacion-completa";
        using var e = await EscenarioAsync();
        var (admin, almacen, productos) = await MostradorAsync(e, 2);
        var (_, supervisor) = await e.UsuarioConLimitesAsync("supervisor", (ModuloDeMostradorDePrueba.Autorizar, 50m));
        var documento = Guid.NewGuid();
        object Cuerpo(string? autorizacion) => new { documentoId = documento, primerConceptoId = productos[0], segundoConceptoId = productos[1], almacenId = almacen, autorizacionId = autorizacion };

        var pide = await VentaAsync(e, admin, Ruta, Cuerpo(null), "c-pide");
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", supervisor, new { motivo = "Prueba" })).Estado);
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida");
        var bitacoraAntes = await e.ContarAsync("core_bitacora");
        ModuloDeMostradorDePrueba.Intentos.Clear();
        using var reintentos = new CuentaDeReintentos();

        // La operación pide una espera de un segundo solo en su conexión. Otra conexión retiene la segunda pieza: el primer intento ya consumió la
        // autorización, dejó bitácora, sacó la primera pieza y acumuló eventos cuando la base lo revierte por la espera agotada (1205).
        RespuestaHttp terminada;
        {
            var retenida = await RetenerAsync(e, productos[1]);
            try
            {
                var enVuelo = VentaAsync(e, admin, Ruta, Cuerpo(solicitud), "c-venta");
                var limite = DateTime.UtcNow.AddSeconds(60);
                while (ModuloDeMostradorDePrueba.Intentos.GetValueOrDefault(documento) < 2 && DateTime.UtcNow < limite && !enVuelo.IsCompleted)
                {
                    await Task.Delay(50);
                }

                _ = await new MySqlCommand("ROLLBACK", retenida).ExecuteNonQueryAsync();
                terminada = await enVuelo;
            }
            finally
            {
                await retenida.DisposeAsync();
            }
        }

        // Se repitió una vez, entera, y terminó bien.
        Assert.True(terminada.Estado == HttpStatusCode.Created, terminada.Texto);
        Assert.Equal(2, ModuloDeMostradorDePrueba.Intentos[documento]);
        Assert.Equal(1, reintentos.Total);

        // Cada efecto quedó una sola vez.
        Assert.Equal("V-000001", terminada.Propiedad("folio"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{ModuloDeMostradorDePrueba.TipoDeFolio}'"));
        Assert.Equal(2, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(999m, await e.ExistenciaAsync(productos[0], almacen));
        Assert.Equal(999m, await e.ExistenciaAsync(productos[1], almacen));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'pruebab-documento' AND accion = 'vender' AND entidad_id = UUID_TO_BIN('{documento}')"));

        // La bitácora de la venta lleva la autorización que la respalda y ningún renglón quedó con otra: el contexto de auditoría no arrastró nada del intento revertido.
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'pruebab-documento' AND entidad_id = UUID_TO_BIN('{documento}') AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND estado = 'usada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'autorizacion' AND accion = 'usar' AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
        Assert.Equal("usada", (await e.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud}", admin)).Propiedad("estado"));
        var eventos = await FilasAsync(e, $"SELECT tipo, BIN_TO_UUID(operacion_id) FROM syn_bandeja_salida WHERE secuencia > {eventosAntes} ORDER BY secuencia");
        Assert.Equal(["inv.movimiento.registrado", "inv.movimiento.registrado", "pruebab.venta.confirmada"], eventos.Select(f => (string)f[0]));
        _ = Assert.Single(eventos.Select(f => (string)f[1]).Distinct());
        await AssertSecuenciaSinHuecosAsync(e);
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // La misma operación sin contención deja exactamente los mismos renglones de bitácora: el intento revertido no dejó ninguno de más.
        var bitacoraDeLaReintentada = await e.ContarAsync("core_bitacora") - bitacoraAntes;
        var otro = Guid.NewGuid();
        var pideOtra = await VentaAsync(e, admin, Ruta, new { documentoId = otro, primerConceptoId = productos[0], segundoConceptoId = productos[1], almacenId = almacen }, "c-pide-2");
        var otraSolicitud = pideOtra.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{otraSolicitud}/aprobar", supervisor, new { motivo = "Prueba" })).Estado);
        var bitacoraMedia = await e.ContarAsync("core_bitacora");
        var sinContencion = await VentaAsync(e, admin, Ruta, new { documentoId = otro, primerConceptoId = productos[0], segundoConceptoId = productos[1], almacenId = almacen, autorizacionId = otraSolicitud }, "c-venta-2");
        Assert.Equal(HttpStatusCode.Created, sinContencion.Estado);
        Assert.Equal(1, ModuloDeMostradorDePrueba.Intentos[otro] - 1);
        Assert.Equal(await e.ContarAsync("core_bitacora") - bitacoraMedia, bitacoraDeLaReintentada);

        // La clave guarda una sola respuesta, y repetirla la devuelve sin ejecutar nada.
        Assert.Equal(1, await e.ContarAsync("core_idempotencia", "clave = 'c-venta' AND estado_http = 201"));
        var repetida = await VentaAsync(e, admin, Ruta, Cuerpo(solicitud), "c-venta");
        Assert.Equal(HttpStatusCode.Created, repetida.Estado);
        Assert.Equal("V-000001", repetida.Propiedad("folio"));
        Assert.True(repetida.Original.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal(2, ModuloDeMostradorDePrueba.Intentos[documento]);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_3_un_409_reintentable_nunca_queda_guardado_bajo_la_clave_y_un_409_de_negocio_si()
    {
        const string Ruta = "/api/v1/pruebab/conflicto";
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var ocupada = Guid.NewGuid();
        var negocio = Guid.NewGuid();

        // «Reintentable»: el reenvío con la misma clave vuelve a ejecutar la operación; nada quedó guardado.
        var primera = await VentaAsync(e, admin, Ruta, new { documentoId = ocupada, reintentable = true }, "k-ocupada");
        var segunda = await VentaAsync(e, admin, Ruta, new { documentoId = ocupada, reintentable = true }, "k-ocupada");
        Assert.Equal(HttpStatusCode.Conflict, primera.Estado);
        Assert.Equal("pruebab.operacion.reintentable", segunda.Codigo);
        Assert.False(segunda.Original.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal(2, ModuloDeMostradorDePrueba.Intentos[ocupada]);
        Assert.Equal(0, await e.ContarAsync("core_idempotencia", "clave = 'k-ocupada'"));

        // Un conflicto de negocio sí se guarda: el reenvío recibe la misma respuesta sin ejecutar.
        _ = await VentaAsync(e, admin, Ruta, new { documentoId = negocio, reintentable = false }, "k-negocio");
        var repetida = await VentaAsync(e, admin, Ruta, new { documentoId = negocio, reintentable = false }, "k-negocio");
        Assert.Equal(HttpStatusCode.Conflict, repetida.Estado);
        Assert.Equal("pruebab.documento.en_conflicto", repetida.Codigo);
        Assert.True(repetida.Original.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal(1, ModuloDeMostradorDePrueba.Intentos[negocio]);
        Assert.Equal(1, await e.ContarAsync("core_idempotencia", "clave = 'k-negocio' AND estado_http = 409"));
    }

    private sealed class PublicaAlConfirmar(IEventos eventos, EventoNuevo evento) : IParticipanteDeOperacion
    {
        public bool Terminada { get; private set; }

        public async Task AntesDeConfirmarAsync(Guid operacionId, CancellationToken cancelacion) => _ = await eventos.PublicarAsync(evento, cancelacion);

        public void AlTerminar(bool confirmada) => Terminada = true;
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_IT036_4_un_modulo_no_puede_publicar_fuera_de_una_operacion_ni_despues_de_que_la_bandeja_se_escribio()
    {
        using var e = await EscenarioAsync();
        static EventoNuevo Evento(string tipo) => new(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, tipo, 1, "{}", DateTimeOffset.UtcNow);

        // Fuera de una operación: falla y no queda nada, ni siquiera acumulado para la siguiente operación del mismo alcance.
        await e.EnOperacionAsync(async s =>
        {
            var eventos = s.GetRequiredService<IEventos>();
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => eventos.PublicarAsync(Evento("pruebab.fuera.publicado"), CancellationToken.None));
            Assert.True((await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(_ => Task.FromResult(Resultado.Correcto()), CancellationToken.None)).EsCorrecto);
            return 0;
        });
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida"));

        // Después de escribir la bandeja: quien intenta publicar mientras la operación confirma falla, y la operación entera se revierte sin dejar eventos ni huecos.
        await e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var eventos = s.GetRequiredService<IEventos>();
            var tardio = new PublicaAlConfirmar(eventos, Evento("pruebab.tarde.publicado"));
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => operacion.EjecutarAsync(
                async ct =>
                {
                    _ = await eventos.PublicarAsync(Evento("pruebab.a_tiempo.publicado"), ct);
                    operacion.Inscribir(tardio);
                    return Resultado.Correcto();
                },
                CancellationToken.None));
            Assert.Contains("ya se escribió", error.Message, StringComparison.Ordinal);
            Assert.True(tardio.Terminada);
            return 0;
        });
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COALESCE(SUM(ultima_secuencia), 0) FROM syn_bandeja_contador"));

        // Tampoco si nadie había publicado antes: la operación ya está confirmando y no admite más trabajo.
        await e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var tardio = new PublicaAlConfirmar(s.GetRequiredService<IEventos>(), Evento("pruebab.tarde.publicado"));
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => operacion.EjecutarAsync(
                _ =>
                {
                    operacion.Inscribir(tardio);
                    return Task.FromResult(Resultado.Correcto());
                },
                CancellationToken.None));
            Assert.Contains("ya está confirmando", error.Message, StringComparison.Ordinal);

            // El mismo alcance sigue sirviendo: la siguiente operación publica y confirma con normalidad.
            Assert.True((await operacion.EjecutarAsync(
                async ct =>
                {
                    _ = await s.GetRequiredService<IEventos>().PublicarAsync(Evento("pruebab.despues.publicado"), ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None)).EsCorrecto);
            return 0;
        });
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pruebab.despues.publicado' AND secuencia = 1"));
        await AssertSecuenciaSinHuecosAsync(e);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_139_la_purga_borra_solo_lo_enviado_y_nunca_lo_pendiente_por_viejo_que_sea()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        // El inicio de sesión ya publicó sus eventos (IT-690): quedan pendientes, con las secuencias hasta «b», y la purga no debe tocarlos.
        var b = await SecuenciaDespuesDelInicioAsync(e);
        Assert.Equal(HttpStatusCode.Created, (await VentaAsync(e, admin, "/api/v1/pruebab/muchos-eventos", new { cuantos = 4 }, "purga-1")).Estado);

        // b+1: enviado hace mucho. b+2: pendiente y muy viejo. b+3: ocurrió hace mucho pero se envió hoy (los días cuentan desde el envío). b+4: la secuencia más alta, enviada hace mucho.
        await e.EjecutarAsync($"UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = UTC_TIMESTAMP(3) - INTERVAL 100 DAY WHERE secuencia = {b + 1}");
        await e.EjecutarAsync($"UPDATE syn_bandeja_salida SET ocurrio_en = UTC_TIMESTAMP(3) - INTERVAL 400 DAY WHERE secuencia = {b + 2}");
        await e.EjecutarAsync($"UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = UTC_TIMESTAMP(3), ocurrio_en = UTC_TIMESTAMP(3) - INTERVAL 200 DAY WHERE secuencia = {b + 3}");
        await e.EjecutarAsync($"UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = UTC_TIMESTAMP(3) - INTERVAL 100 DAY WHERE secuencia = {b + 4}");
        // IT-411: solo se purga lo que el central ya confirmó (secuencia <= purgable_hasta). Se confirma hasta b+4: el pendiente (b+2) sigue sin borrarse por viejo que sea.
        await e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, purgable_hasta, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'adoptar', UNHEX(SHA2('prueba', 256)), 1, 'enlazado', {b + 4}, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        e.Reloj.Ahora = DateTimeOffset.UtcNow;

        var borrados = await e.EnOperacionAsync(s => s.GetRequiredService<PurgarBandejaDeSalida>().EjecutarAsync(CancellationToken.None));

        Assert.Equal(2, borrados);
        Assert.Equal([b + 2, b + 3], (await FilasAsync(e, $"SELECT secuencia FROM syn_bandeja_salida WHERE {SinEventosDeSesion} ORDER BY secuencia")).Select(f => Convert.ToInt64(f[0], System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(b, await e.ContarAsync("syn_bandeja_salida", $"secuencia <= {b}"));

        // La secuencia no se reinicia ni se calcula con lo que queda: tras purgar la más alta, la siguiente es b+5 y no b+4.
        Assert.Equal(HttpStatusCode.Created, (await VentaAsync(e, admin, "/api/v1/pruebab/muchos-eventos", new { cuantos = 1 }, "purga-2")).Estado);
        Assert.Equal(b + 5, await e.ConsultarEscalarAsync<long>("SELECT MAX(secuencia) FROM syn_bandeja_salida"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"secuencia = {b + 5}"));
    }

    /// <summary>
    /// Criterio 6: mide el tiempo de una operación. No afirma tiempos (dependen de la máquina): escribe las medidas en el archivo que indique la variable
    /// <c>IT036_MEDICION</c> y, sin ella, no corre.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_6_medicion_del_tiempo_de_una_operacion()
    {
        if (Environment.GetEnvironmentVariable("IT036_MEDICION") is not { Length: > 0 } archivo)
        {
            return;
        }

        const int Muestras = 100;
        using var e = await EscenarioAsync();
        var (admin, almacen, productos) = await MostradorAsync(e, 6);
        var lineas = new List<string>();

        async Task MedirAsync(string nombre, Func<int, Task<RespuestaHttp>> venta)
        {
            for (var i = 0; i < 10; i++)
            {
                _ = await venta(-1 - i);
            }

            var tiempos = new List<double>();
            for (var i = 0; i < Muestras; i++)
            {
                var reloj = System.Diagnostics.Stopwatch.StartNew();
                var r = await venta(i);
                reloj.Stop();
                Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
                tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            }

            tiempos.Sort();
            lineas.Add(FormattableString.Invariant($"{nombre}: mediana {tiempos[Muestras / 2]:F1} ms; p95 {tiempos[(Muestras * 95) / 100]:F1} ms; media {tiempos.Average():F1} ms"));
        }

        await MedirAsync("una caja, venta con piezas", i => VentaAsync(e, admin, ConPiezas, new { conceptoId = productos[0], almacenId = almacen }, "mp-" + i));
        await MedirAsync("una caja, venta de servicios", i => VentaAsync(e, admin, DeServicios, new { }, "ms-" + i));

        var total = System.Diagnostics.Stopwatch.StartNew();
        var respuestas = (await Task.WhenAll(Enumerable.Range(0, 12).Select(caja => Task.Run(async () =>
        {
            var propias = new List<RespuestaHttp>();
            for (var i = 0; i < 25; i++)
            {
                propias.Add(caja < 6
                    ? await VentaAsync(e, admin, ConPiezas, new { conceptoId = productos[caja], almacenId = almacen }, $"mc-{caja}-{i}")
                    : await VentaAsync(e, admin, DeServicios, new { }, $"mc-{caja}-{i}"));
            }

            return propias;
        })))).SelectMany(r => r).ToList();
        total.Stop();
        lineas.Add(FormattableString.Invariant(
            $"doce cajas a la vez, 300 ventas: {total.Elapsed.TotalMilliseconds:F0} ms; terminadas {respuestas.Count(r => r.Estado == HttpStatusCode.Created)}; rechazadas {respuestas.Count(r => r.Estado != HttpStatusCode.Created)}"));
        await File.WriteAllLinesAsync(archivo, lineas);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_IT036_5_resolver_una_autorizacion_publica_core_autorizacion_resuelta_y_una_reservada_no_revela_el_valor_ni_el_documento()
    {
        const string Ruta = "/api/v1/pruebab/operacion-completa";
        using var e = await EscenarioAsync();
        var (admin, almacen, productos) = await MostradorAsync(e, 2);
        var (_, supervisor) = await e.UsuarioConLimitesAsync("supervisor", (ModuloDeMostradorDePrueba.Autorizar, 50m));

        async Task<(Guid Documento, string Solicitud)> PedirAsync(bool reservada)
        {
            var documento = Guid.NewGuid();
            var pide = await VentaAsync(e, admin, Ruta, new { documentoId = documento, primerConceptoId = productos[0], segundoConceptoId = productos[1], almacenId = almacen, autorizacionId = (string?)null, reservada }, "pide-" + documento);
            Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
            return (documento, pide.Propiedad("solicitudId")!);
        }

        var (docAprobado, aprobada) = await PedirAsync(false);
        var (_, rechazada) = await PedirAsync(false);
        var (docReservado, reservada) = await PedirAsync(true);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'core.autorizacion.resuelta'"));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{aprobada}/aprobar", supervisor, new { motivo = "Visto bueno" })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{rechazada}/rechazar", supervisor, new { motivo = "No procede" })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{reservada}/aprobar", supervisor, new { motivo = "Visto bueno" })).Estado);

        var cuerpos = (await FilasAsync(e, "SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'core.autorizacion.resuelta' ORDER BY secuencia")).Select(f => System.Text.Json.JsonElement.Parse((string)f[0])).ToList();
        Assert.Equal(3, cuerpos.Count);
        string Texto(System.Text.Json.JsonElement c, string p) => c.GetProperty(p).ToString();

        // Aprobada: quién pidió, quién resolvió, qué, cuánto y sobre qué documento.
        Assert.Equal($"{aprobada}|{ModuloDeMostradorDePrueba.Autorizar}|aprobada|10|{docAprobado}|False", $"{Texto(cuerpos[0], "autorizacionId")}|{Texto(cuerpos[0], "accion")}|{Texto(cuerpos[0], "estado")}|{cuerpos[0].GetProperty("valorSolicitado").GetDecimal():0.####}|{Texto(cuerpos[0], "documentoId")}|{Texto(cuerpos[0], "reservada")}");
        Assert.Equal(System.Text.Json.JsonValueKind.String, cuerpos[0].GetProperty("autorizadorId").ValueKind);
        Assert.NotEqual(Texto(cuerpos[0], "solicitanteId"), Texto(cuerpos[0], "autorizadorId"));
        Assert.Equal("rechazada", Texto(cuerpos[1], "estado"));

        // Reservada (DEC-153): ni valor, ni unidad, ni descripción, ni detalles, ni documento; sí quién y cuándo.
        var oculta = cuerpos[2];
        Assert.Equal($"{reservada}|aprobada|True", $"{Texto(oculta, "autorizacionId")}|{Texto(oculta, "estado")}|{Texto(oculta, "reservada")}");
        foreach (var campo in new[] { "valorSolicitado", "unidad", "motivo", "descripcion", "detalles", "documentoId" })
        {
            Assert.False(oculta.TryGetProperty(campo, out _), campo);
        }

        Assert.DoesNotContain(docReservado.ToString(), oculta.GetRawText(), StringComparison.OrdinalIgnoreCase);

        // Ningún evento lleva credenciales.
        Assert.All(cuerpos, c => Assert.DoesNotMatch("(?i)contrasena|password|secreto", c.GetRawText()));
    }
}

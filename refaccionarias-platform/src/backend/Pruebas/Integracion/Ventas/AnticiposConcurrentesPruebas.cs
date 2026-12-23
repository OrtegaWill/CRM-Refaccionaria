using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Verificacion;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-785 (SPEC-VEN-003 «Anticipos» y §5, BR-VEN-012): anticipos tocados a la vez por varias cajas. Las peticiones salen juntas desde una barrera y cada caso se repite
/// <see cref="Vueltas"/> veces para que la carrera ocurra. Las aplicaciones «de contrato» entran en proceso como lo haría POS (sin versión: el perdedor recibe
/// <c>ven.anticipo.saldo_insuficiente</c>); por la ruta HTTP la versión es obligatoria y el perdedor puede recibir <c>core.version_obsoleta</c>: ambas son respuestas válidas.
/// Datos ficticios; importes con centavos distintivos; rutas y códigos con literales propios (L4).
/// </summary>
public sealed class AnticiposConcurrentesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Vueltas = 5;

    /// <summary>IT-813: víctima de un bloqueo mutuo de MySQL tras agotar los reintentos; no deja efecto alguno y el estado final es el mismo que si la otra hubiera ganado sola.</summary>
    private const string Reintentable = "core.operacion.reintentable";

    private sealed record Mundo(MundoDeCorrecciones M, string Usuario, string Autorizador, string MotivoAnticipo, string Producto, string Cliente);

    private static async Task<Mundo> CrearAsync(MySqlDesechable mysql, string migraciones, string clave)
    {
        var m = await EscenarioCorrecciones.CrearAsync(mysql, migraciones);
        var usuario = await EscenarioCatalogo.UsuarioAsync(m.E, "anticipos", [.. EscenarioVentas.Todos, "ven.anticipo.recibir", "ven.venta.cancelar", "ven.devolucion.registrar"]);
        var autorizador = await EscenarioCatalogo.UsuarioAsync(m.E, "autoriza", ["ven.anticipo.autorizar", "ven.cancelacion.autorizar", "ven.devolucion.autorizar"]);
        await m.E.SerieAsync(m.T.Admin, "ven.anticipo");
        var motivo = EscenarioVentas.NuevoId();
        await m.E.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DESISTE', 'Desiste', 'devolucionAnticipo', 1, UTC_TIMESTAMP(3))");
        var producto = await m.E.ProductoAsync(m.T, clave, 1000m, existencia: 500m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente de anticipos concurrentes");
        return new Mundo(m, usuario, autorizador, motivo, producto, cliente);
    }

    /// <summary>Recibe un anticipo como lo haría POS y devuelve su identificador.</summary>
    private static async Task<string> RecibirAsync(Mundo w, decimal importe)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await w.M.E.EnProcesoAsync(
            w.Usuario, s => s.GetRequiredService<IAnticipos>().RecibirAsync(new RecibirAnticipoComando(Guid.Parse(id), Guid.Parse(w.Cliente), null, null, "Prueba", importe, null), CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return id;
    }

    private static Task<string> DocumentoAsync(Mundo w, decimal piezas = 1m) => w.M.VenderAsync([new(w.Producto, piezas)], w.Cliente);

    private static async Task<int> VersionAsync(Mundo w, string anticipo) =>
        (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", w.Usuario)).Cuerpo.GetProperty("version").GetInt32();

    private static async Task<decimal> SaldoAsync(Mundo w, string anticipo) =>
        (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", w.Usuario)).Cuerpo.GetProperty("saldo").GetDecimal();

    /// <summary>Aplicación por contrato, en proceso y sin versión (como POS): el perdedor de la carrera recibe el error de saldo.</summary>
    private static Task<Resultado<AplicacionDeAnticipo>> AplicarEnProcesoAsync(Mundo w, string anticipo, string documento, decimal importe, string? aplicacion = null) =>
        w.M.E.EnProcesoAsync(
            w.Usuario, s => s.GetRequiredService<IAnticipos>().AplicarAsync(Guid.Parse(anticipo), Guid.Parse(aplicacion ?? EscenarioVentas.NuevoId()), Guid.Parse(documento), importe, CancellationToken.None));

    private static Task<RespuestaHttp> AplicarAsync(Mundo w, string anticipo, string documento, decimal importe, int version, string aplicacion, string? clave = null) =>
        w.M.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/ven/anticipos/{anticipo}/aplicar", w.Usuario, new { aplicacionId = aplicacion, documentoId = documento, importe, version }, clave);

    private static Task<RespuestaHttp> DevolverAsync(Mundo w, string anticipo, decimal importe, int version, string devolucion, string? autorizacion = null) =>
        w.M.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/ven/anticipos/{anticipo}/devolver", w.Usuario,
            new { devolucionId = devolucion, importe, motivoId = w.MotivoAnticipo, observaciones = "Desiste", autorizacionId = autorizacion, version }, null);

    /// <summary>Pide la devolución (428), la aprueba otra persona y devuelve el identificador de la autorización para reenviarla.</summary>
    private static async Task<string> AutorizarDevolucionAsync(Mundo w, string anticipo, decimal importe, int version, string devolucion)
    {
        var pedida = await DevolverAsync(w, anticipo, importe, version, devolucion);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var r = await w.M.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", w.Autorizador, new { motivo = "Autorizado en la prueba" });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return solicitud;
    }

    /// <summary>Suelta las operaciones juntas desde una barrera y espera a todas, con tope: un interbloqueo falla en vez de colgar.</summary>
    private static async Task<T[]> JuntasAsync<T>(TimeSpan tope, params Func<Task<T>>[] operaciones)
    {
        var barrera = new TaskCompletionSource();
        var tareas = operaciones.Select(o => Task.Run(async () =>
        {
            await barrera.Task;
            return await o();
        })).ToArray();
        barrera.SetResult();
        return await Task.WhenAll(tareas).WaitAsync(tope);
    }

    private static Task<T[]> JuntasAsync<T>(params Func<Task<T>>[] operaciones) => JuntasAsync(TimeSpan.FromSeconds(60), operaciones);

    /// <summary>Lo aplicado y vigente del anticipo (sin lo regresado), recalculado por SQL de solo lectura.</summary>
    private static Task<decimal> AplicadoVigenteAsync(Mundo w, string anticipo) =>
        w.M.E.ConsultarEscalarAsync<decimal>(
            $"SELECT COALESCE(SUM(CASE WHEN compensa_a_id IS NULL THEN importe ELSE -importe END), 0) FROM ven_anticipo_aplicacion WHERE anticipo_id = UUID_TO_BIN('{anticipo}') AND tipo = 'aplicacion'");

    private static Task<decimal> DevueltoAsync(Mundo w, string anticipo) =>
        w.M.E.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(importe), 0) FROM ven_anticipo_aplicacion WHERE anticipo_id = UUID_TO_BIN('{anticipo}') AND tipo = 'devolucion'");

    private static Task<long> EventosAsync(Mundo w, string tipo) => w.M.E.ContarAsync("syn_bandeja_salida", $"tipo = '{tipo}'");

    [Fact(Timeout = 180_000)]
    public async Task BR_VEN_012_dos_aplicaciones_a_la_vez_del_mismo_anticipo_no_pasan_de_su_saldo()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto, "ANC-1");
        using var marco = w.M.E;
        for (var vuelta = 0; vuelta < Vueltas; vuelta++)
        {
            var anticipo = await RecibirAsync(w, 500.37m);
            var (x, y) = (await DocumentoAsync(w), await DocumentoAsync(w));
            var eventosAntes = await EventosAsync(w, "ven.anticipo.aplicado");

            // Por contrato (como POS): una se aplica y la otra recibe el saldo insuficiente, con el saldo que queda.
            var r = await JuntasAsync(() => AplicarEnProcesoAsync(w, anticipo, x, 400.11m), () => AplicarEnProcesoAsync(w, anticipo, y, 400.11m));
            Assert.Equal(1, r.Count(e => e.EsCorrecto));
            var perdedora = r.Single(e => !e.EsCorrecto);
            Assert.Equal("ven.anticipo.saldo_insuficiente", perdedora.Error?.Codigo);
            Assert.Equal(100.26m, await SaldoAsync(w, anticipo));
            Assert.Equal(400.11m, await AplicadoVigenteAsync(w, anticipo));
            Assert.Equal(eventosAntes + 1, await EventosAsync(w, "ven.anticipo.aplicado"));
            Assert.Equal(1, await w.M.E.ContarAsync("ven_anticipo_aplicacion", $"anticipo_id = UUID_TO_BIN('{anticipo}')"));

            // Límite exacto: lo que queda (100.26) sí se aplica y deja el saldo en cero; un centavo más ya no.
            var documentoPerdedor = r[0].EsCorrecto ? y : x;
            var exacta = await AplicarEnProcesoAsync(w, anticipo, documentoPerdedor, 100.26m);
            Assert.True(exacta.EsCorrecto, exacta.Error?.Codigo);
            Assert.Equal(0.00m, await SaldoAsync(w, anticipo));
            var uncentavo = await AplicarEnProcesoAsync(w, anticipo, documentoPerdedor, 0.01m);
            Assert.Equal("ven.anticipo.saldo_insuficiente", uncentavo.Error?.Codigo);
        }

        // Por la ruta: la misma versión llega a las dos; la que entra segunda recibe 409 de versión o 422 de saldo, nunca 2xx ni 5xx.
        for (var vuelta = 0; vuelta < Vueltas; vuelta++)
        {
            var anticipo = await RecibirAsync(w, 500.37m);
            var (x, y) = (await DocumentoAsync(w), await DocumentoAsync(w));
            var version = await VersionAsync(w, anticipo);
            var r = await JuntasAsync(() => AplicarAsync(w, anticipo, x, 400.11m, version, EscenarioVentas.NuevoId()), () => AplicarAsync(w, anticipo, y, 400.11m, version, EscenarioVentas.NuevoId()));
            Assert.Equal(1, r.Count(e => e.Estado == HttpStatusCode.OK));
            var perdedora = r.Single(e => e.Estado != HttpStatusCode.OK);
            // IT-813: o víctima de un bloqueo mutuo (409 reintentable); el saldo y el conteo de abajo valen igual para los dos desenlaces.
            Assert.Contains(((int)perdedora.Estado, perdedora.Codigo), new (int, string?)[] { (409, "core.version_obsoleta"), (422, "ven.anticipo.saldo_insuficiente"), (409, Reintentable) });
            Assert.Equal(100.26m, await SaldoAsync(w, anticipo));
            Assert.Equal(1, await w.M.E.ContarAsync("ven_anticipo_aplicacion", $"anticipo_id = UUID_TO_BIN('{anticipo}')"));
        }

        await VerificarDatosPruebas.ExigirSanosAsync(w.M.E.Cadena, ["ven"], "pasa  ven.anticipos:", "pasa  ven.saldos:");
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_VEN_012_aplicar_y_devolver_a_la_vez_el_mismo_anticipo_nunca_lo_dejan_negativo()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto, "ANC-2");
        using var marco = w.M.E;
        for (var vuelta = 0; vuelta < Vueltas; vuelta++)
        {
            var anticipo = await RecibirAsync(w, 500.37m);
            var doc = await DocumentoAsync(w);
            var version = await VersionAsync(w, anticipo);
            var devolucionId = EscenarioVentas.NuevoId();
            var autorizacion = await AutorizarDevolucionAsync(w, anticipo, 500.37m, version, devolucionId);

            // Aplicar 300 por contrato (sin versión) y devolver todo (500.37) por la ruta: no caben las dos.
            var r = await JuntasAsync<object>(
                async () => (object)await AplicarEnProcesoAsync(w, anticipo, doc, 300m),
                async () => (object)await DevolverAsync(w, anticipo, 500.37m, version, devolucionId, autorizacion));
            var aplicacion = (Resultado<AplicacionDeAnticipo>)r[0];
            var devolucion = (RespuestaHttp)r[1];
            Assert.DoesNotContain((int)devolucion.Estado, new[] { 500, 502, 503 });
            Assert.Equal(1, (aplicacion.EsCorrecto ? 1 : 0) + (devolucion.Estado == HttpStatusCode.OK ? 1 : 0));

            var (aplicado, devuelto, saldo) = (await AplicadoVigenteAsync(w, anticipo), await DevueltoAsync(w, anticipo), await SaldoAsync(w, anticipo));
            Assert.True(aplicado + devuelto <= 500.37m, $"{aplicado} + {devuelto}");
            Assert.Equal(aplicacion.EsCorrecto ? 300m : 0m, aplicado);
            Assert.Equal(devolucion.Estado == HttpStatusCode.OK ? 500.37m : 0m, devuelto);
            Assert.Equal(500.37m - aplicado - devuelto, saldo);
            Assert.True(saldo >= 0m, saldo.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        await VerificarDatosPruebas.ExigirSanosAsync(w.M.E.Cadena, ["ven"], "pasa  ven.anticipos:", "pasa  ven.saldos:");
    }

    [Fact(Timeout = 180_000)]
    public async Task SPEC_VEN_003_el_mismo_aplicacionId_con_dos_claves_a_la_vez_deja_una_sola_aplicacion()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto, "ANC-3");
        using var marco = w.M.E;
        for (var vuelta = 0; vuelta < Vueltas; vuelta++)
        {
            var anticipo = await RecibirAsync(w, 500.37m);
            var doc = await DocumentoAsync(w);
            var version = await VersionAsync(w, anticipo);
            var aplicacion = EscenarioVentas.NuevoId();
            var eventosAntes = await EventosAsync(w, "ven.anticipo.aplicado");

            var r = await JuntasAsync(
                () => AplicarAsync(w, anticipo, doc, 100.25m, version, aplicacion, Guid.NewGuid().ToString()),
                () => AplicarAsync(w, anticipo, doc, 100.25m, version, aplicacion, Guid.NewGuid().ToString()));
            Assert.Equal(1, r.Count(e => e.Estado == HttpStatusCode.OK));
            var otra = r.Single(e => e.Estado != HttpStatusCode.OK);
            Assert.Contains((otra.Estado, otra.Codigo), new (HttpStatusCode, string?)[] { (HttpStatusCode.Conflict, "ven.aplicacion.ya_registrada"), (HttpStatusCode.Conflict, Reintentable) });
            Assert.Equal(1, await w.M.E.ContarAsync("ven_anticipo_aplicacion", $"id = UUID_TO_BIN('{aplicacion}')"));
            Assert.Equal(1, await w.M.E.ContarAsync("ven_anticipo_aplicacion", $"anticipo_id = UUID_TO_BIN('{anticipo}')"));
            Assert.Equal(400.12m, await SaldoAsync(w, anticipo));
            Assert.Equal(eventosAntes + 1, await EventosAsync(w, "ven.anticipo.aplicado"));

            // Después, el mismo aplicacionId con otro importe y otra clave: 409 y nada cambia.
            var distinto = await AplicarAsync(w, anticipo, doc, 33.33m, await VersionAsync(w, anticipo), aplicacion, Guid.NewGuid().ToString());
            Assert.Equal((HttpStatusCode.Conflict, "ven.aplicacion.ya_registrada"), (distinto.Estado, distinto.Codigo));
            Assert.Equal(400.12m, await SaldoAsync(w, anticipo));
            Assert.Equal(100.25m, await AplicadoVigenteAsync(w, anticipo));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_VEN_08_cancelar_un_documento_y_aplicar_lo_que_regresa_a_otro_a_la_vez_cuadra_al_centavo()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto, "ANC-4");
        using var marco = w.M.E;
        for (var vuelta = 0; vuelta < Vueltas; vuelta++)
        {
            var anticipo = await RecibirAsync(w, 500.37m);
            var (x, y) = (await DocumentoAsync(w), await DocumentoAsync(w));
            var primera = await AplicarEnProcesoAsync(w, anticipo, x, 400.11m);
            Assert.True(primera.EsCorrecto, primera.Error?.Codigo);
            var versionDeX = await w.M.VersionAsync(x);
            var cancelacionId = EscenarioVentas.NuevoId();
            var autorizacion = await w.M.AprobarSolicitudAsync(await w.M.CancelarAsync(x, versionDeX, cancelacionId));

            var r = await JuntasAsync<object>(
                async () => (object)await w.M.CancelarAsync(x, versionDeX, cancelacionId, autorizacion),
                async () => (object)await AplicarEnProcesoAsync(w, anticipo, y, 400.11m));
            var cancelada = (RespuestaHttp)r[0];
            var aplicadaAY = (Resultado<AplicacionDeAnticipo>)r[1];
            // IT-813: la cancelación puede ser la víctima de un bloqueo mutuo (409 reintentable): entonces X sigue aplicado, no queda cancelado y Y no cabe.
            var canceloX = cancelada.Estado == HttpStatusCode.OK;
            Assert.True(canceloX || (cancelada.Estado, cancelada.Codigo) == (HttpStatusCode.Conflict, Reintentable), cancelada.Texto);

            // Si la aplicación a Y entró antes de que se regresara lo de X, el saldo no alcanzaba: se rechaza con el error de saldo, nunca queda a medias.
            Assert.True(aplicadaAY.EsCorrecto || aplicadaAY.Error?.Codigo == "ven.anticipo.saldo_insuficiente", aplicadaAY.Error?.Codigo);
            Assert.True(canceloX || !aplicadaAY.EsCorrecto, "Sin cancelar X solo quedan 100.26: Y no puede aplicarse");
            var vigente = await AplicadoVigenteAsync(w, anticipo);
            var saldo = await SaldoAsync(w, anticipo);
            Assert.Equal(canceloX ? (aplicadaAY.EsCorrecto ? 400.11m : 0m) : 400.11m, vigente);
            Assert.Equal(500.37m - vigente, saldo);
            Assert.True(saldo >= 0m, saldo.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(canceloX ? 0m : 400.11m, await w.M.E.ConsultarEscalarAsync<decimal>(
                $"SELECT COALESCE(SUM(CASE WHEN compensa_a_id IS NULL THEN importe ELSE -importe END), 0) FROM ven_anticipo_aplicacion WHERE documento_id = UUID_TO_BIN('{x}') AND tipo = 'aplicacion'"));
            Assert.Equal(canceloX ? 1 : 0, await w.M.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{x}') AND estado = 'cancelado'"));
        }

        await VerificarDatosPruebas.ExigirSanosAsync(w.M.E.Cadena, ["ven"], "pasa  ven.anticipos:", "pasa  ven.saldos:", "pasa  ven.cancelaciones:");
    }

    [Fact(Timeout = 180_000)]
    public async Task SPEC_VEN_003_orden_de_bloqueo_aplicar_a_X_y_devolver_X_a_la_vez_no_se_interbloquean()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto, "ANC-5");
        using var marco = w.M.E;
        for (var vuelta = 0; vuelta < Vueltas; vuelta++)
        {
            var anticipo = await RecibirAsync(w, 1000m);
            var x = await DocumentoAsync(w, 2m);
            var previa = await AplicarEnProcesoAsync(w, anticipo, x, 300m);
            Assert.True(previa.EsCorrecto, previa.Error?.Codigo);
            var linea = (await w.M.E.ObtenerAsync($"/api/v1/ven/documentos/{x}", w.Usuario)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
            var versionDeX = await w.M.VersionAsync(x);
            var devolucionId = EscenarioVentas.NuevoId();
            object[] unaPieza = [EscenarioCorrecciones.Linea(linea, 1m)];
            var autorizacion = await w.M.AprobarSolicitudAsync(await w.M.DevolverAsync(x, versionDeX, unaPieza, "saldoFavor", devolucionId));

            // Las dos terminan (sin interbloqueo ni espera sin fin) y los saldos cuadran, gane quien gane.
            var r = await JuntasAsync<object>(
                TimeSpan.FromSeconds(30),
                async () => (object)await AplicarEnProcesoAsync(w, anticipo, x, 200.17m),
                async () => (object)await w.M.DevolverAsync(x, versionDeX, unaPieza, "saldoFavor", devolucionId, [autorizacion]));
            var aplicacion = (Resultado<AplicacionDeAnticipo>)r[0];
            var devolucion = (RespuestaHttp)r[1];
            Assert.DoesNotContain((int)devolucion.Estado, new[] { 500, 502, 503 });
            Assert.NotEqual("core.error_interno", aplicacion.Error?.Codigo);

            var (vigente, devuelto, saldo) = (await AplicadoVigenteAsync(w, anticipo), await DevueltoAsync(w, anticipo), await SaldoAsync(w, anticipo));
            Assert.Equal(1000m - vigente - devuelto, saldo);
            Assert.True(saldo >= 0m, saldo.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(vigente >= 0m && vigente <= 300m + 200.17m, vigente.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT saldo_por_pagar FROM ven_documento WHERE id = UUID_TO_BIN('{x}')") >= 0m);
        }

        await VerificarDatosPruebas.ExigirSanosAsync(w.M.E.Cadena, ["ven"], "pasa  ven.anticipos:", "pasa  ven.saldos:");
    }
}

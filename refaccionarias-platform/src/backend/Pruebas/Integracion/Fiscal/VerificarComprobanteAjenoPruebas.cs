using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-1240: <c>POST /comprobantes/{id}/verificar</c> sobre un comprobante real de OTRA SUCURSAL y de OTRA EMPRESA (BR-CORE-001, BR-CORE-002; SPEC-FIS-001 §6.1 puntos 6 y 8).
/// Solo el simulador: nunca un proveedor real. El comprobante está incierto y el simulador ya lo timbró, así que consultarlo lo cambiaría. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class VerificarComprobanteAjenoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Cancelar = "fis.factura.cancelar";

    /// <summary>Lo que cuelga de un comprobante y lleva empresa y sucursal. Los impuestos cuelgan de sus conceptos.</summary>
    private static readonly string[] Hijas =
        ["fis_comprobante_concepto", "fis_comprobante_documento", "fis_comprobante_relacion", "fis_comprobante_xml", "fis_cola", "fis_bitacora"];

    /// <summary>Cuenta todo lo que se le pide al proveedor y delega en el simulador de la prueba.</summary>
    private sealed class ProveedorContado : IProveedorTimbrado
    {
        private int _llamadas;

        public IProveedorTimbrado Real { get; set; } = null!;

        public int Llamadas => Volatile.Read(ref _llamadas);

        /// <summary>Corre mientras la petición consulta al proveedor, entre la primera lectura y la bloqueada.</summary>
        public Func<Task>? AlBuscar { get; set; }

        public string Clave => Real.Clave;

        public bool EsDeDesarrollo => Real.EsDeDesarrollo;

        public CapacidadesDeProveedor Capacidades => Real.Capacidades;

        public Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c) => Contar().TimbrarAsync(s, c);

        public async Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c)
        {
            var real = Contar();
            if (AlBuscar is { } antes)
            {
                await antes();
            }

            return await real.BuscarAsync(r, c);
        }

        public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c) => Contar().CancelarAsync(s, c);

        public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c) => Contar().ConsultarEstadoAsync(d, c);

        public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c) => Contar().DescargarAsync(uuid, tipo, c);

        public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c) => Contar().ProbarAsync(c);

        private IProveedorTimbrado Contar()
        {
            _ = Interlocked.Increment(ref _llamadas);
            return Real;
        }
    }

    private sealed record Caso(MundoDeTimbrado M, ProveedorContado Proveedor, Guid Id, string Quien, int Version, string Serie, string Folio, string Uuid, string Subtotal, string Total)
    {
        public Task<RespuestaHttp> Verificar(Guid id, int version) =>
            M.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/fis/comprobantes/{id}/verificar", Quien, new { version }, Guid.NewGuid().ToString());
    }

    /// <summary>Un comprobante real por confirmar, que el simulador ya timbró sin que la respuesta llegara.</summary>
    private async Task<Caso> CrearAsync()
    {
        var proveedor = new ProveedorContado();
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s =>
        {
            s.RemoveAll<IProveedorTimbrado>();
            s.AddSingleton<IProveedorTimbrado>(p =>
            {
                proveedor.Real = p.GetRequiredService<ProveedorEspia>();
                return proveedor;
            });
        });
        // Importes propios y raros, con su venta: no salen por casualidad en otra parte de una respuesta.
        var producto = await m.E.ProductoAsync(m.T, "FIS-1240", 2417.63m, existencia: 5m);
        await m.E.EjecutarAsync(
            "INSERT INTO fis_clave_concepto (id, empresa_id, alcance, concepto_id, clave_producto, clave_unidad, objeto_impuesto, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'concepto', UUID_TO_BIN('{producto}'), '01010101', 'H87', '02', UTC_TIMESTAMP(3))");
        var documento = await m.VentaCobradaAsync(producto);
        var id = Guid.CreateVersion7();
        var facturado = await m.FacturarAsync(documento, id);
        Assert.True(facturado.Estado == HttpStatusCode.Created, facturado.Texto);
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.CodigoDesconocido);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        Assert.Equal(("porConfirmar", "porConfirmar"), (await m.EstadoAsync(id), await m.ColaAsync(id)));
        await m.TimbrarPorFueraAsync(id);

        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "verifica", Cancelar);
        var donde = $"FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')";
        var subtotal = await m.E.ConsultarEscalarAsync<string>($"SELECT CAST(subtotal AS CHAR) {donde}");
        var total = await m.E.ConsultarEscalarAsync<string>($"SELECT CAST(total AS CHAR) {donde}");
        Assert.Equal(("2084.16", "2417.63"), (subtotal, total));
        return new Caso(
            m,
            proveedor,
            id,
            quien,
            await m.E.ConsultarEscalarAsync<int>($"SELECT version {donde}"),
            await m.E.ConsultarEscalarAsync<string>($"SELECT serie {donde}"),
            await m.E.ConsultarEscalarAsync<string>($"SELECT CAST(folio AS CHAR) {donde}"),
            await m.UuidDelProveedorAsync(id),
            subtotal,
            total);
    }

    private static (Guid Empresa, Guid Sucursal) Destino(string variante) => variante == "otra_empresa"
        ? (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId)
        : (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);

    /// <summary>Mueve el comprobante con todo lo suyo y exige que haya quedado allá: sin esto, un 404 no probaría nada.</summary>
    private static async Task MoverAsync(Caso w, Guid empresa, Guid sucursal)
    {
        var comprobante = $"UUID_TO_BIN('{w.Id}')";
        var impuestos = ("fis_comprobante_impuesto", $"concepto_id IN (SELECT id FROM fis_comprobante_concepto WHERE comprobante_id = {comprobante})");
        foreach (var (tabla, condicion) in Hijas.Select(t => (t, $"comprobante_id = {comprobante}")).Append(impuestos).Append(("fis_comprobante", $"id = {comprobante}")))
        {
            await w.M.E.EjecutarAsync($"UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE {condicion}");
            var alla = await w.M.E.ContarAsync(tabla, $"{condicion} AND empresa_id = UUID_TO_BIN('{empresa}') AND sucursal_id = UUID_TO_BIN('{sucursal}')");
            Assert.Equal((tabla, await w.M.E.ContarAsync(tabla, condicion)), (tabla, alla));
        }

        Assert.Equal(1, await w.M.E.ContarAsync("fis_comprobante", $"id = {comprobante}"));
        Assert.Equal(1, await w.M.E.ContarAsync("fis_cola", $"comprobante_id = {comprobante}"));
    }

    /// <summary>Filas y <c>CHECKSUM TABLE</c> de todas las tablas, salvo <c>core_idempotencia</c> (el registro de la petición, no un efecto).</summary>
    private static async Task<Dictionary<string, (long Filas, long Suma)>> FotoAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var comando = new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion))
        await using (var lector = await comando.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, (long, long)>();
        foreach (var tabla in tablas)
        {
            await using var cuenta = new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion);
            var filas = Convert.ToInt64(await cuenta.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var comando = new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion);
            await using var suma = await comando.ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla] = (filas, suma.IsDBNull(1) ? 0 : suma.GetInt64(1));
        }

        return foto;
    }

    private static async Task ExigirSinCambiosAsync(EscenarioDeSesion e, Dictionary<string, (long Filas, long Suma)> antes)
    {
        var despues = await FotoAsync(e);
        var cambios = antes.Keys.Union(despues.Keys).Where(t => antes.GetValueOrDefault(t) != despues.GetValueOrDefault(t)).ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: verificar lo ajeno no puede dejar efecto: " + string.Join(", ", cambios));
    }

    /// <summary>El cuerpo completo, con los identificadores y la correlación (32 hexadecimales) a <c>#</c>.</summary>
    private static string Normalizado(RespuestaHttp r) =>
        Regex.Replace(r.Texto, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|[0-9a-f]{32}", "#", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>404 <c>core.no_existe</c> con el mismo cuerpo que un identificador que no existe, sin nada del comprobante ajeno.</summary>
    private static async Task ExigirNoExisteAsync(Caso w, int version)
    {
        var ajeno = await w.Verificar(w.Id, version);
        var nada = await w.Verificar(Guid.CreateVersion7(), version);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (nada.Estado, nada.Codigo));
        Assert.Equal((nada.Estado, Normalizado(nada)), (ajeno.Estado, Normalizado(ajeno)));

        // En el cuerpo tal como llegó: normalizado, el identificador y el folio fiscal ya serían «#» y la aserción no podría fallar.
        foreach (var dato in new[] { w.Id.ToString(), w.Uuid, "RECEPTOR INVENTADO", "BBB010101BBA", "Cliente Fiscal Ficticio" })
        {
            Assert.DoesNotContain(dato, ajeno.Texto, StringComparison.OrdinalIgnoreCase);
        }

        // Sin la correlación: sus hexadecimales podrían traer por casualidad un número corto.
        foreach (var dato in new[] { w.Serie, w.Folio, w.Subtotal, w.Total })
        {
            Assert.DoesNotContain(dato, Normalizado(ajeno), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task AC_1240_1_2_3_verificar_no_consulta_ni_revela_el_comprobante_de(string variante)
    {
        var w = await CrearAsync();
        using var m = w.M;
        var (empresa, sucursal) = Destino(variante);
        await MoverAsync(w, empresa, sucursal);
        var antes = await FotoAsync(m.E);
        var llamadas = w.Proveedor.Llamadas;

        // Primero con versión atrasada: si lo ajeno se leyera, respondería core.version_obsoleta y diría que existe.
        await ExigirNoExisteAsync(w, w.Version + 1);
        await ExigirNoExisteAsync(w, w.Version);

        Assert.Equal(llamadas, w.Proveedor.Llamadas);
        await ExigirSinCambiosAsync(m.E, antes);

        // Control: de vuelta en la sesión, la misma petición consulta una vez y toma el timbre; los 404 solo los explica el filtro.
        await MoverAsync(w, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        var atrasada = await w.Verificar(w.Id, w.Version + 1);
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (atrasada.Estado, atrasada.Codigo));
        var r = await w.Verificar(w.Id, w.Version);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(
            (w.Id.ToString(), "timbrado", w.Serie, w.Folio, w.Uuid),
            (r.Cuerpo.GetProperty("id").GetString(), r.Cuerpo.GetProperty("estado").GetString(), r.Cuerpo.GetProperty("serie").GetString(),
                r.Cuerpo.GetProperty("folio").GetString(), r.Cuerpo.GetProperty("uuid").GetString()));
        Assert.Equal(["sustituir", "cancelar"], r.Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()));
        // Los datos que se niegan arriba salen así cuando el comprobante sí es de la sesión.
        foreach (var dato in new[] { w.Id.ToString(), w.Uuid, "RECEPTOR INVENTADO", "BBB010101BBA", w.Serie, w.Folio, w.Subtotal, w.Total })
        {
            Assert.Contains(dato, r.Texto, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(llamadas + 1, w.Proveedor.Llamadas);
        Assert.Equal("terminada", await m.ColaAsync(w.Id));
        Assert.Single(m.Espia.Enviadas);
    }

    /// <summary>
    /// La relectura con bloqueo también se acota. En el producto un comprobante no cambia de sucursal; aquí se fuerza durante la consulta, que es la única forma de llegar a ella con lo ajeno.
    /// </summary>
    [Theory(Timeout = 300_000)]
    [InlineData("otra_sucursal")]
    [InlineData("otra_empresa")]
    public async Task AC_1240_1_2_la_relectura_bloqueada_no_toma_el_comprobante_de(string variante)
    {
        var w = await CrearAsync();
        using var m = w.M;
        var (empresa, sucursal) = Destino(variante);
        var antes = await FotoAsync(m.E);
        var llamadas = w.Proveedor.Llamadas;
        w.Proveedor.AlBuscar = () => MoverAsync(w, empresa, sucursal);

        var r = await w.Verificar(w.Id, w.Version);

        Assert.Equal(llamadas + 1, w.Proveedor.Llamadas);
        w.Proveedor.AlBuscar = null;
        var nada = await w.Verificar(Guid.CreateVersion7(), w.Version);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (nada.Estado, nada.Codigo));
        Assert.Equal((nada.Estado, Normalizado(nada)), (r.Estado, Normalizado(r)));

        await MoverAsync(w, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        await ExigirSinCambiosAsync(m.E, antes);
    }
}

using System.Net;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Compartido;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// El simulador visto por la cola: registra en orden las referencias que recibe y, si se pide, observa la base (otra conexión, solo lo confirmado) en el momento de enviar.
/// Todo lo demás lo hace <see cref="ProveedorSimulado"/>.
/// </summary>
internal sealed class ProveedorEspia(ProveedorSimulado real) : IProveedorTimbrado
{
    private readonly Lock _candado = new();
    private readonly List<string> _enviadas = [];

    public ProveedorSimulado Real { get; } = real;

    /// <summary>Se llama antes de cada envío; lo que devuelve queda en <see cref="Observado"/>.</summary>
    public Func<Task<string>>? Observador { get; set; }

    public List<string> Observado { get; } = [];

    public IReadOnlyList<string> Enviadas
    {
        get
        {
            lock (_candado)
            {
                return [.. _enviadas];
            }
        }
    }

    public string Clave => Real.Clave;

    public bool EsDeDesarrollo => Real.EsDeDesarrollo;

    public CapacidadesDeProveedor Capacidades => Real.Capacidades;

    public async Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(s);
        lock (_candado)
        {
            _enviadas.Add(s.Referencia.Valor);
        }

        if (Observador is { } observar)
        {
            Observado.Add(await observar());
        }

        return await Real.TimbrarAsync(s, c);
    }

    public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c) => Real.BuscarAsync(r, c);

    /// <summary>Las solicitudes de cancelación que recibió, en orden (FX5): con ellas se ve la clave <c>{referencia}-c{n}</c> que la cola pidió.</summary>
    public List<SolicitudDeCancelacion> Cancelaciones { get; } = [];

    public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c)
    {
        lock (_candado)
        {
            Cancelaciones.Add(s);
        }

        return Real.CancelarAsync(s, c);
    }

    public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c) => Real.ConsultarEstadoAsync(d, c);

    public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c) => Real.DescargarAsync(uuid, tipo, c);

    public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c) => Real.ProbarAsync(c);
}

/// <summary>Simula que la venta se canceló entre la primera lectura y la confirmación: desde la segunda lectura del mismo documento, C1 lo devuelve cancelado.</summary>
internal sealed class Relectura
{
    private readonly Dictionary<Guid, int> _lecturas = [];

    public bool CancelarEnLaRelectura { get; set; }

    public int Contar(Guid documentoId)
    {
        lock (_lecturas)
        {
            _lecturas[documentoId] = _lecturas.GetValueOrDefault(documentoId) + 1;
            return _lecturas[documentoId];
        }
    }
}

#pragma warning disable CA1852 // DispatchProxy necesita una clase que se pueda heredar.
internal class DocumentosConRelectura : DispatchProxy
#pragma warning restore CA1852
{
    public IDocumentosParaIntegracion Real { get; set; } = null!;

    public Relectura Estado { get; set; } = null!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var r = targetMethod!.Invoke(Real, args);
        return targetMethod.Name == nameof(IDocumentosParaIntegracion.ObtenerAsync) && Estado.CancelarEnLaRelectura
            ? CambiarAsync((Task<DocumentoParaIntegracion?>)r!, (Guid)args![2]!)
            : r;
    }

    private async Task<DocumentoParaIntegracion?> CambiarAsync(Task<DocumentoParaIntegracion?> tarea, Guid documentoId)
    {
        var d = await tarea;
        return d is not null && Estado.Contar(documentoId) >= 2 ? d with { Documento = d.Documento with { Estado = "cancelado" } } : d;
    }
}

/// <summary>
/// Una empresa lista para facturar con el simulador (SPEC-FIS-001 §6.1 puntos 6 y 8): emisor <c>simulado</c> puesto por SQL, catálogo con claves que pasan el esquema del SAT, certificado
/// generado al correr, una tienda con una venta cobrada por factura y la cola apagada para moverla a mano. Nada real: RFC, nombres y certificado son inventados.
/// </summary>
internal sealed class MundoDeTimbrado : IDisposable
{
    public const string RfcDelReceptor = "BBB010101BBA";
    private const string CodigoPostal = "06000";

    private MundoDeTimbrado(EscenarioFiscal f, Tienda t, string cliente, string producto)
    {
        F = f;
        T = t;
        Cliente = cliente;
        Producto = producto;
    }

    public EscenarioFiscal F { get; }

    public EscenarioDeSesion E => F.E;

    public Tienda T { get; }

    public string Cliente { get; }

    public string Producto { get; }

    public ProveedorEspia Espia => E.Servicios.GetRequiredService<ProveedorEspia>();

    public ProveedorSimulado Simulador => Espia.Real;

    public Relectura Relectura => E.Servicios.GetRequiredService<Relectura>();

    public static async Task<MundoDeTimbrado> CrearAsync(MySqlDesechable mysql, string migraciones, Action<IServiceCollection>? mas = null)
    {
        var relectura = new Relectura();
        var f = await EscenarioFiscal.CrearAsync(
            mysql, migraciones, conCatalogos: false,
            servicios: s =>
            {
                s.RemoveAll<IProveedorTimbrado>();
                s.AddSingleton(p => new ProveedorSimulado(p.GetRequiredService<IReloj>()));
                s.AddSingleton(p => new ProveedorEspia(p.GetRequiredService<ProveedorSimulado>()));
                s.AddSingleton<IProveedorTimbrado>(p => p.GetRequiredService<ProveedorEspia>());
                s.AddSingleton(relectura);
                mas?.Invoke(s);
                var original = s.Last(d => d.ServiceType == typeof(IDocumentosParaIntegracion));
                s.Add(ServiceDescriptor.Describe(
                    typeof(IDocumentosParaIntegracion),
                    p =>
                    {
                        var proxy = DispatchProxy.Create<IDocumentosParaIntegracion, DocumentosConRelectura>();
                        var d = (DocumentosConRelectura)(object)proxy;
                        d.Real = (IDocumentosParaIntegracion)(original.ImplementationInstance ?? original.ImplementationFactory?.Invoke(p)
                            ?? ActivatorUtilities.CreateInstance(p, original.ImplementationType!));
                        d.Estado = p.GetRequiredService<Relectura>();
                        return proxy;
                    },
                    original.Lifetime));
            },
            ajustes: new Dictionary<string, string?> { ["Plataforma:Fiscal:TareasProgramadas"] = "false" });

        var carga = await f.CargarAsync(EscenarioFiscal.Zip("catalogo-del-esquema", ClavesDelEsquema));
        Assert.True(carga.EsCorrecto, carga.Error?.Mensaje);

        var e = f.E;
        var empresa = EscenarioDeSesion.EmpresaId;

        // La empresa sembrada usa otra moneda; una factura de ingreso solo se emite en pesos (punto 6).
        await e.EjecutarAsync($"UPDATE core_empresa SET moneda = 'MXN' WHERE id = UUID_TO_BIN('{empresa}')");
        await e.EjecutarAsync(
            "INSERT INTO fis_emisor (id, empresa_id, rfc, nombre, regimen_fiscal, ambiente, proveedor, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), '{EscenarioFiscal.Rfc}', 'EMPRESA INVENTADA', '601', 'simulado', 'simulado', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fis_sucursal (id, empresa_id, sucursal_id, codigo_postal, zona_horaria, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), '{CodigoPostal}', 'America/Mexico_City', UTC_TIMESTAMP(3))");
        var cer = await f.SubirAsync(EscenarioFiscal.Par());
        Assert.True(cer.Estado == HttpStatusCode.Created, cer.Texto);

        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "fis.ingreso", prefijo = "S1F-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var cliente = await e.ClienteAsync(t, "Cliente Fiscal Ficticio");
        var producto = await e.ProductoAsync(t, "FIS-1", 116m, existencia: 500m);

        await e.EjecutarAsync(
            "INSERT INTO fis_receptor (id, empresa_id, tercero_id, rfc, nombre, regimen_fiscal, codigo_postal, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{cliente}'), '{RfcDelReceptor}', 'RECEPTOR INVENTADO', '601', '{CodigoPostal}', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fis_clave_concepto (id, empresa_id, alcance, concepto_id, clave_producto, clave_unidad, objeto_impuesto, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), 'concepto', UUID_TO_BIN('{producto}'), '01010101', 'H87', '02', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fis_impuesto (id, empresa_id, impuesto_clave, tasa, impuesto_sat, tipo_factor, tasa_o_cuota, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), 'IVA16', 16, '002', 'Tasa', 0.160000, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO fis_forma_pago (id, empresa_id, origen, forma_clave, clave_sat, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresa}'), 'forma', 'EFECTIVO', '01', UTC_TIMESTAMP(3))");

        // El arranque queda fijado aquí, como lo fija el servicio de la cola al arrancar el servidor; la revisión de lo anterior se gasta en la primera vuelta.
        _ = e.Servicios.GetRequiredService<ArranqueDeLaCola>();
        return new MundoDeTimbrado(f, t, cliente, producto);
    }

    /// <summary>Claves que el esquema del SAT admite (las de los <c>.xsd</c> incrustados); las descripciones son de la prueba.</summary>
    private static void ClavesDelEsquema(Dictionary<string, (string[] Atributos, List<FilaDePrueba> Filas)> c)
    {
        c["c_RegimenFiscal"] = (["fisica", "moral"], [new("601", "Régimen de la prueba", "", "", "0", "1"), new("616", "Régimen genérico de la prueba", "", "", "1", "0")]);
        c["c_UsoCFDI"] = (["fisica", "moral", "regimenes"], [new("G03", "Uso de la prueba", "", "", "1", "1", "601"), new("S01", "Uso genérico de la prueba", "", "", "1", "1", "616")]);
        c["c_CodigoPostal"] = ([], [new(CodigoPostal, "Código de la prueba")]);
        c["c_ClaveProdServ"] = ([], [new("01010101", "Producto de la prueba", "2022-01-01")]);
        c["c_ClaveUnidad"] = ([], [new("H87", "Unidad de la prueba")]);
        c["c_ObjetoImp"] = ([], [new("01", "Otro objeto de la prueba"), new("02", "Objeto de la prueba")]);
        c["c_Impuesto"] = ([], [new("002", "Impuesto de la prueba")]);
        c["c_FormaPago"] = ([], [new("01", "Forma de la prueba")]);
        c["c_Periodicidad"] = ([], [new("01", "Diario"), new("04", "Mensual")]);
        c["c_Meses"] = ([], [new("11", "Mes de la prueba"), new("12", "Otro mes de la prueba")]);
        c["c_TipoRelacion"] = ([], [new("01", "Relación de la prueba"), new("03", "Otra relación de la prueba"), new("04", "Sustitución de la prueba")]);
    }

    /// <summary>Vende una pieza al cliente y la cobra completa (lo que POS haría); devuelve el identificador del documento.</summary>
    public async Task<string> VentaCobradaAsync(string? producto = null, string? vendedor = null)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await E.CalcularYVenderAsync(vendedor ?? T.Admin, id, [new(producto ?? Producto, 1m)], Cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var total = await E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{id}')");
        var pago = await E.EnProcesoAsync(vendedor ?? T.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(id), Guid.CreateVersion7(), total, CancellationToken.None));
        Assert.True(pago.EsCorrecto, pago.Error?.Codigo);
        return id;
    }

    public async Task<int> VersionAsync(string documento) =>
        (await E.ObtenerAsync($"/api/v1/ven/documentos/{documento}", T.Admin)).Cuerpo.GetProperty("version").GetInt32();

    /// <summary><c>POST /fis/comprobantes</c> con los nombres del contrato escritos aquí (L4).</summary>
    public async Task<RespuestaHttp> FacturarAsync(string documento, Guid? comprobanteId = null, string? clave = null, int? version = null) =>
        await E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/comprobantes", F.Admin,
            new { comprobanteId = comprobanteId ?? Guid.CreateVersion7(), documentoId = documento, usoCfdi = "G03", formaPago = "01", versionDocumento = version ?? await VersionAsync(documento), versionReceptor = 1 },
            clave ?? Guid.NewGuid().ToString());

    /// <summary>Vende, cobra y factura; devuelve el comprobante.</summary>
    public async Task<Guid> ComprobanteAsync()
    {
        var documento = await VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        var r = await FacturarAsync(documento, id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    public Task<VueltaDeCola> VueltaAsync() =>
        E.EnOperacionAsync(s => s.GetRequiredService<ProcesadorDeCola>().ProcesarSiguienteAsync(CancellationToken.None));

    /// <summary>Atiende la cola hasta que no queda nada listo o una entrada pide detenerse.</summary>
    public async Task<VueltaDeCola> ProcesarAsync()
    {
        for (var i = 0; i < 200; i++)
        {
            var v = await VueltaAsync();
            if (v != VueltaDeCola.Siguiente)
            {
                return v;
            }
        }

        throw new InvalidOperationException("La cola no terminó en 200 vueltas.");
    }

    public Task<string> EstadoAsync(Guid comprobante) =>
        E.ConsultarEscalarAsync<string>($"SELECT estado FROM fis_comprobante WHERE id = UUID_TO_BIN('{comprobante}')");

    public Task<string> ColaAsync(Guid comprobante) =>
        E.ConsultarEscalarAsync<string>($"SELECT estado FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{comprobante}')");

    public static ReferenciaDeEnvio Referencia(Guid comprobante) => ReferenciaDeEnvio.De(comprobante);

    public ArranqueDeLaCola Arranque => E.Servicios.GetRequiredService<ArranqueDeLaCola>();

    public Task<string> UuidAsync(Guid comprobante) =>
        E.ConsultarEscalarAsync<string>($"SELECT CONVERT(uuid USING utf8mb4) FROM fis_comprobante WHERE id = UUID_TO_BIN('{comprobante}')");

    /// <summary>El folio fiscal que el simulador tiene para esa referencia (lo que el proveedor timbró).</summary>
    public async Task<string> UuidDelProveedorAsync(Guid comprobante)
    {
        var r = Assert.IsType<ResultadoDeBusqueda.Encontrado>(await Simulador.BuscarAsync(Referencia(comprobante), CancellationToken.None));
        return VerificacionDeTimbrado.Verificar(r.Xml.Span, VerificacionDeTimbrado.SelloDe(r.Xml.Span), out _)!.Uuid;
    }

    /// <summary>Lo que hace el proveedor cuando timbra y la respuesta no llega: timbra el último XML sellado fuera de la cola.</summary>
    public async Task TimbrarPorFueraAsync(Guid comprobante)
    {
        var xml = await E.ConsultarEscalarAsync<byte[]>(
            $"SELECT contenido FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{comprobante}') AND tipo = 'sellado' ORDER BY numero DESC LIMIT 1");
        var r = await Simulador.TimbrarAsync(SolicitudDeTimbrado.Crear(Referencia(comprobante), xml, "simulado"), CancellationToken.None);
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(r);
    }

    public void Dispose() => F.Dispose();
}

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>Falla inyectada: cuando está encendida, la bitácora de la orden lanza justo después de que se reservó el folio (criterio 7).</summary>
internal sealed class FallaDeTaller
{
    public volatile bool EnBitacoraDeOrden;

    private int _folios;

    /// <summary>Cuántas veces se pidió un folio a CORE.</summary>
    public int Folios => Volatile.Read(ref _folios);

    public void AnotarFolio() => Interlocked.Increment(ref _folios);

    /// <summary>Si se asigna, quien pide folio espera ahí a los demás: todos ya hicieron su primera lectura de órdenes abiertas (determinismo de la carrera, IT-398).</summary>
    public volatile Barrier? Barrera;

    /// <summary>Si se asigna, cada petición espera aquí (hasta 3 s, una vez) justo después de leer la orden: con el bloqueo de la orden la segunda no llega y la espera vence; sin él, las dos llegan juntas.</summary>
    public volatile Barrier? BarreraDeAsignacion;

    /// <summary>Verdadero si las dos peticiones llegaron juntas a la barrera: solo pasa si nada serializa la lectura de la orden.</summary>
    public volatile bool LlegaronJuntas;

    /// <summary>
    /// Si es mayor que cero, la siguiente lectura de un documento por <c>IConsultaDeDocumentos</c> (una sola) espera esos milisegundos después de leer: abre la ventana entre que el cobro
    /// complementario ve el principal confirmado y crea su documento (carrera con cancelar, IT-539 ciclo 1).
    /// </summary>
    public int PausaAlLeerDocumentoMs;

    /// <summary>
    /// Si es mayor que cero, la siguiente consulta de saldos sin bloqueo (<c>ISaldoDeDocumentos.ConsultarVariosAsync</c>, una sola) espera esos milisegundos después de leer: abre la ventana
    /// entre que la entrega ve el documento confirmado y registra la entrega (carrera con cancelar y con pasar a crédito, IT-553).
    /// </summary>
    public int PausaAlConsultarSaldosMs;

    /// <summary>
    /// Si es mayor que cero, el siguiente paso a crédito (uno solo) espera esos milisegundos antes de que VEN lo haga, con lo que TAL ya bloqueó. Si en esa espera una cancelación llega a la
    /// restricción de TAL, es que no la detuvo el bloqueo del documento (<see cref="CancelacionPasoDurantePausa"/>).
    /// </summary>
    public int PausaAntesDePasarACreditoMs;

    private int _pasosACredito;
    private int _restricciones;

    public int PasosACredito => Volatile.Read(ref _pasosACredito);

    public volatile bool CancelacionPasoDurantePausa;

    public void AnotarPasoACredito() => Interlocked.Increment(ref _pasosACredito);

    public void AnotarRestriccion() => Interlocked.Increment(ref _restricciones);

    public int Restricciones => Volatile.Read(ref _restricciones);
}

internal sealed class RestriccionContada(IRestriccionesDeDocumento real, FallaDeTaller falla) : IRestriccionesDeDocumento
{
    public Task<RestriccionDeDocumento> PuedeCancelarAsync(Guid documentoId, CancellationToken cancelacion)
    {
        falla.AnotarRestriccion();
        return real.PuedeCancelarAsync(documentoId, cancelacion);
    }
}

internal sealed class SaldoDeDocumentosConPausa(ISaldoDeDocumentos real, FallaDeTaller falla) : ISaldoDeDocumentos
{
    public Task<SaldoDeDocumentoDeVenta?> BloquearAsync(Guid documentoId, CancellationToken cancelacion) => real.BloquearAsync(documentoId, cancelacion);

    public async Task<IReadOnlyList<SaldoDeDocumentoDeVenta>> ConsultarVariosAsync(IReadOnlyList<Guid> documentoIds, CancellationToken cancelacion)
    {
        var leidos = await real.ConsultarVariosAsync(documentoIds, cancelacion);
        if (Interlocked.Exchange(ref falla.PausaAlConsultarSaldosMs, 0) is > 0 and var pausa)
        {
            await Task.Delay(pausa, cancelacion);
        }

        return leidos;
    }

    public async Task<Resultado<SaldoPasadoACredito>> PasarSaldoACreditoAsync(Guid documentoId, Guid? autorizacionCreditoId, CancellationToken cancelacion)
    {
        falla.AnotarPasoACredito();
        if (Interlocked.Exchange(ref falla.PausaAntesDePasarACreditoMs, 0) is > 0 and var pausa)
        {
            var antes = falla.Restricciones;
            await Task.Delay(pausa, cancelacion);
            falla.CancelacionPasoDurantePausa = falla.Restricciones != antes;
        }

        return await real.PasarSaldoACreditoAsync(documentoId, autorizacionCreditoId, cancelacion);
    }
}

internal sealed class ConsultaDeDocumentosConPausa(IConsultaDeDocumentos real, FallaDeTaller falla) : IConsultaDeDocumentos
{
    public async Task<DocumentoVentaDetalle?> ObtenerAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var leido = await real.ObtenerAsync(documentoId, cancelacion);
        if (Interlocked.Exchange(ref falla.PausaAlLeerDocumentoMs, 0) is > 0 and var pausa)
        {
            await Task.Delay(pausa, cancelacion);
        }

        return leido;
    }

    public Task<PaginaDe<PendienteDeCobro>> PendientesDeCobroAsync(FiltroDePendientes filtros, int pagina, int tamano, CancellationToken cancelacion) =>
        real.PendientesDeCobroAsync(filtros, pagina, tamano, cancelacion);

    public Task<IReadOnlyDictionary<Guid, int>> ContarPendientesDeCobroAsync(IReadOnlyCollection<Guid> capturadosPor, CancellationToken cancelacion) =>
        real.ContarPendientesDeCobroAsync(capturadosPor, cancelacion);
}

internal sealed class PermisosConBarrera(IPermisos real, FallaDeTaller falla) : IPermisos
{
    private bool _espero;

    public Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion) => real.DeLaSesionAsync(cancelacion);

    public async Task<bool> TieneAsync(string permiso, CancellationToken cancelacion)
    {
        if (permiso == "tal.orden.consultar_todas" && !_espero && falla.BarreraDeAsignacion is { } barrera)
        {
            _espero = true;
            if (await Task.Run(() => barrera.SignalAndWait(TimeSpan.FromSeconds(3)), cancelacion))
            {
                falla.LlegaronJuntas = true;
            }
        }

        return await real.TieneAsync(permiso, cancelacion);
    }
}

internal sealed class FoliosContados(IFolios real, FallaDeTaller falla) : IFolios
{
    public Task<Resultado<long>> AvanzarHastaAsync(Guid sucursalId, string tipoDocumento, long numeroUsado, CancellationToken cancelacion) => real.AvanzarHastaAsync(sucursalId, tipoDocumento, numeroUsado, cancelacion);

    public async Task<Resultado<FolioAsignado>> SiguienteAsync(Guid sucursalId, string tipoDocumento, CancellationToken cancelacion)
    {
        falla.AnotarFolio();
        if (falla.Barrera is { } barrera)
        {
            await Task.Run(() => barrera.SignalAndWait(TimeSpan.FromSeconds(20)), cancelacion);
        }

        return await real.SiguienteAsync(sucursalId, tipoDocumento, cancelacion);
    }
}

internal sealed class BitacoraConFallaDeTaller(IBitacora real, FallaDeTaller falla) : IBitacora
{
    public Task RegistrarAsync(EntradaDeBitacora entrada, CancellationToken cancelacion) =>
        falla.EnBitacoraDeOrden && entrada.Entidad == "tal_orden" ? throw new InvalidOperationException("Falla inyectada por la prueba después del folio.") : real.RegistrarAsync(entrada, cancelacion);
}

/// <summary>Lo que una orden de prueba necesita: quien recibe, quien solo lee, un cliente, un tipo de unidad y una unidad suya. Todo ficticio.</summary>
internal sealed record MundoDeTaller(EscenarioDeSesion E, string Asesor, string Lector, string Cliente, string Tipo, string Unidad);

/// <summary>Ayudas de las pruebas de TAL (IT-398, OC-07). Los nombres del contrato van escritos aquí con literales propios (L4); los datos son ficticios.</summary>
internal static class EscenarioTaller
{
    public const string Ruta = "/api/v1/tal/ordenes";

    public static readonly string[] PermisosDelAsesor =
    [
        .. EscenarioTerceros.Todos, "tal.orden.abrir", "tal.orden.consultar", "tal.orden.consultar_todas", "tal.asignacion.administrar",
    ];

    public static Task<EscenarioDeSesion> CrearAsync(MySqlDesechable mysql, string migraciones, FallaDeTaller? falla = null, string? carpetaDeArchivos = null)
    {
        var ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600", ["Plataforma:Taller:TareasProgramadas"] = "false" };
        if (carpetaDeArchivos is not null)
        {
            ajustes["Plataforma:Archivos:Ruta"] = carpetaDeArchivos;
        }

        return EscenarioDeSesion.CrearAsync(
            mysql, migraciones, ajustes,
            servicios: s =>
            {
                if (falla is not null)
                {
                    var folios = s.Last(d => d.ServiceType == typeof(IFolios));
                    s.Add(ServiceDescriptor.Describe(
                        typeof(IFolios),
                        p => new FoliosContados(
                            (IFolios)(folios.ImplementationInstance ?? folios.ImplementationFactory?.Invoke(p) ?? ActivatorUtilities.CreateInstance(p, folios.ImplementationType!)), falla),
                        folios.Lifetime));
                    var permisos = s.Last(d => d.ServiceType == typeof(IPermisos));
                    s.Add(ServiceDescriptor.Describe(
                        typeof(IPermisos),
                        p => new PermisosConBarrera(
                            (IPermisos)(permisos.ImplementationInstance ?? permisos.ImplementationFactory?.Invoke(p) ?? ActivatorUtilities.CreateInstance(p, permisos.ImplementationType!)), falla),
                        permisos.Lifetime));
                    var consulta = s.Last(d => d.ServiceType == typeof(IConsultaDeDocumentos));
                    s.Add(ServiceDescriptor.Describe(
                        typeof(IConsultaDeDocumentos),
                        p => new ConsultaDeDocumentosConPausa(
                            (IConsultaDeDocumentos)(consulta.ImplementationInstance ?? consulta.ImplementationFactory?.Invoke(p) ?? ActivatorUtilities.CreateInstance(p, consulta.ImplementationType!)), falla),
                        consulta.Lifetime));
                    var saldos = s.Last(d => d.ServiceType == typeof(ISaldoDeDocumentos));
                    s.Add(ServiceDescriptor.Describe(
                        typeof(ISaldoDeDocumentos),
                        p => new SaldoDeDocumentosConPausa(
                            (ISaldoDeDocumentos)(saldos.ImplementationInstance ?? saldos.ImplementationFactory?.Invoke(p) ?? ActivatorUtilities.CreateInstance(p, saldos.ImplementationType!)), falla),
                        saldos.Lifetime));
                    var restriccion = s.Single(d => d.ServiceType == typeof(IRestriccionesDeDocumento) && d.ImplementationType?.Name == "RestriccionDeTaller");
                    s[s.IndexOf(restriccion)] = ServiceDescriptor.Describe(
                        typeof(IRestriccionesDeDocumento),
                        p => new RestriccionContada((IRestriccionesDeDocumento)ActivatorUtilities.CreateInstance(p, restriccion.ImplementationType!), falla),
                        restriccion.Lifetime);
                    var original = s.Last(d => d.ServiceType == typeof(IBitacora));
                    s.Add(ServiceDescriptor.Describe(
                        typeof(IBitacora),
                        p => new BitacoraConFallaDeTaller(
                            (IBitacora)(original.ImplementationInstance ?? original.ImplementationFactory?.Invoke(p) ?? ActivatorUtilities.CreateInstance(p, original.ImplementationType!)), falla),
                        original.Lifetime));
                }
            });
    }

    public static async Task<MundoDeTaller> MundoAsync(EscenarioDeSesion e, string identificador = "ECO-1")
    {
        _ = await e.CrearUsuarioConRolAsync("asesor", PermisosDelAsesor);
        _ = await e.CrearUsuarioConRolAsync("lector", ["tal.orden.consultar", "tal.orden.consultar_todas"]);
        var asesor = await e.TokenDeAsync("asesor");
        var lector = await e.TokenDeAsync("lector");
        var cliente = await e.TerceroOkAsync(asesor, "Cliente Ficticio Taller");
        var (tipo, unidad) = await e.TipoYUnidadAsync(asesor, cliente, identificador);
        return new MundoDeTaller(e, asesor, lector, cliente, tipo, unidad);
    }

    public static string NuevoId() => Guid.CreateVersion7().ToString();

    /// <summary>El cuerpo de «Abrir». Lo que va nulo no se manda.</summary>
    public static Dictionary<string, object?> Apertura(
        string cliente, string unidad, string? ordenId = null, string motivo = "Ruido al frenar", object? recepcion = null, bool? confirmar = null, string? sintomas = null, string? borrador = null, string? cita = null)
    {
        var c = new Dictionary<string, object?> { ["ordenId"] = ordenId ?? NuevoId(), ["clienteId"] = cliente, ["unidadId"] = unidad, ["motivoIngreso"] = motivo };
        foreach (var (k, v) in new (string, object?)[] { ("recepcion", recepcion), ("confirmarOrdenAbierta", confirmar), ("sintomas", sintomas), ("borradorId", borrador), ("citaId", cita) })
        {
            if (v is not null)
            {
                c[k] = v;
            }
        }

        return c;
    }

    public static Task<RespuestaHttp> AbrirAsync(this MundoDeTaller m, Dictionary<string, object?>? cuerpo = null, string? token = null, string? clave = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, Ruta, token ?? m.Asesor, cuerpo ?? Apertura(m.Cliente, m.Unidad), clave ?? NuevoId());

    public static async Task<RespuestaHttp> AbiertaAsync(this MundoDeTaller m, Dictionary<string, object?>? cuerpo = null)
    {
        var r = await m.AbrirAsync(cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r;
    }

    public static async Task<(string Tipo, string Unidad)> OtraUnidadAsync(this MundoDeTaller m, string identificador)
    {
        var r = await m.E.PublicarAsync("/api/v1/ter/unidades", m.Asesor, new { tipoUnidadId = m.Tipo, identificador, descripcion = "Unidad ficticia " + identificador, propietarioId = m.Cliente });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (m.Tipo, r.Propiedad("id")!);
    }

    /// <summary>Una lista de ingreso con los puntos dados, para el tipo de unidad del mundo (o general si <paramref name="general"/>).</summary>
    public static async Task<RespuestaHttp> ListaAsync(this MundoDeTaller m, object[] puntos, bool general = false, bool activa = true, string nombre = "Lista ficticia")
    {
        var r = await m.E.PublicarAsync("/api/v1/tal/listas-verificacion", m.Asesor, new { nombre, momento = "ingreso", tipoUnidadId = general ? null : m.Tipo, activa, puntos });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r;
    }

    public static string PuntoId(RespuestaHttp lista, int i) => lista.Cuerpo.GetProperty("puntos")[i].GetProperty("id").GetString()!;

    /// <summary>Siembra un archivo vinculado a una entidad, con su contenido en disco, subido en la empresa y sucursal dadas.</summary>
    public static async Task<Guid> ArchivoAsync(EscenarioDeSesion e, string carpeta, string entidad, string entidadId, Guid? sucursal = null, string tipo = "image/png")
    {
        var id = Guid.CreateVersion7();
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 2, 8, 7 };
        await e.EjecutarAsync(
            "INSERT INTO core_archivo (id, empresa_id, sucursal_id, nombre, tipo, tamano, resumen, creado_en) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{sucursal ?? EscenarioDeSesion.SucursalId}'), 'sembrado', '{tipo}', 11, UNHEX(REPEAT('cd', 32)), UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO core_archivo_vinculo (id, archivo_id, entidad, entidad_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{id}'), '{entidad}', UUID_TO_BIN('{entidadId}'), UTC_TIMESTAMP(3))");
        var dir = Path.Combine(carpeta, EscenarioDeSesion.EmpresaId.ToString("N"));
        _ = Directory.CreateDirectory(dir);
        await File.WriteAllBytesAsync(Path.Combine(dir, id.ToString("N")), png);
        return id;
    }
}

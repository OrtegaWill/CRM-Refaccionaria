using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>Lo que una venta de prueba necesita ya dado de alta: quien vende, quien autoriza, almacén, unidad, impuesto y lista. Todo ficticio.</summary>
internal sealed record Tienda(string Admin, string Supervisor, string Almacen, string Unidad, string Iva, string Lista);

/// <summary>Una línea de la petición, con los nombres del contrato escritos aquí (L4): la prueba no usa los tipos del servidor para armar el cuerpo.</summary>
internal sealed record LineaDePrueba(string Concepto, decimal Cantidad, decimal? PrecioManual = null, decimal? DescuentoManual = null, string? Faltante = null, string? AlmacenId = null, string? LineaId = null)
{
    public string Id { get; } = LineaId ?? Guid.CreateVersion7().ToString();

    public object Cuerpo => new { lineaId = Id, conceptoId = Concepto, cantidad = Cantidad, precioManual = PrecioManual, descuentoManual = DescuentoManual, faltante = Faltante, almacenId = AlmacenId };
}

/// <summary>Qué paso de la confirmación debe fallar, y en qué orden se llamó a cada módulo. Lo comparten los decoradores de prueba.</summary>
internal sealed class Fallas
{
    private readonly List<string> _llamadas = [];

    public string? Paso { get; set; }

    /// <summary>Trabajo que corre justo antes de que INV registre las salidas: simula a otra terminal que tomó la pieza entre el cálculo y la salida.</summary>
    public Func<Task>? AntesDeLasSalidas { get; set; }

    public IReadOnlyList<string> Llamadas
    {
        get
        {
            lock (_llamadas)
            {
                return [.. _llamadas];
            }
        }
    }

    public void Anotar(string paso)
    {
        lock (_llamadas)
        {
            _llamadas.Add(paso);
        }
    }

    public void Limpiar()
    {
        lock (_llamadas)
        {
            _llamadas.Clear();
        }
    }

    public void FallarSi(string paso)
    {
        if (Paso == paso)
        {
            throw new InvalidOperationException("Falla inyectada por la prueba en el paso " + paso + ".");
        }
    }
}

/// <summary>Ayudas de las pruebas de VEN (IT-040): la tienda, los productos, los clientes y las peticiones por HTTP. Los datos son ficticios.</summary>
internal static class EscenarioVentas
{
    public static readonly string[] PermisosDeVender =
    [
        "ven.venta.crear", "ven.descuento.manual", "ven.precio.modificar",
    ];

    public static readonly string[] PermisosDeAutorizar =
    [
        "ven.descuento.autorizar", "ven.precio.autorizar", "ven.margen.autorizar", "inv.negativo.autorizar", "fin.credito.autorizar_excedente",
    ];

    public static readonly string[] Todos =
    [
        .. EscenarioInventarios.Todos, .. PermisosDeVender, PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroCrear, PermisosDeTerceros.TerceroEditar,
        PermisosDeTerceros.TerceroCondiciones, PermisosDeTerceros.TerceroBloquear, PermisosDeTerceros.TerceroInactivar,
    ];

    public static Task<EscenarioDeSesion> CrearAsync(MySqlDesechable mysql, string migraciones, Fallas? fallas = null, bool conFinanzas = false)
    {
        var compartidas = fallas ?? new Fallas();
        return EscenarioDeSesion.CrearAsync(
            mysql, migraciones, EscenarioInventarios.Ajustes,
            servicios: s =>
            {
                s.AddSingleton(compartidas);
                Decorar<IMovimientosPorDocumento>(s, (real, _) => new MovimientosConFalla(real, compartidas));
                Decorar<IFolios>(s, (real, _) => new FoliosConFalla(real, compartidas));
                Decorar<IEventos>(s, (real, _) => new EventosConFalla(real, compartidas));
                Decorar<IBitacora>(s, (real, _) => new BitacoraConFalla(real, compartidas));
                if (conFinanzas)
                {
                    s.AddScoped<ICredito>(p => new CreditoDePrueba(
                        p.GetRequiredService<ComandosSql>(), p.GetRequiredService<IConexionOperacion>(), p.GetRequiredService<IAutorizaciones>(), compartidas));
                }
            });
    }

    /// <summary>Sustituye el último registro de <typeparamref name="T"/> por otro que envuelve al real.</summary>
    private static void Decorar<T>(IServiceCollection servicios, Func<T, IServiceProvider, T> envolver)
        where T : class
    {
        var original = servicios.Last(d => d.ServiceType == typeof(T));
        servicios.Add(ServiceDescriptor.Describe(
            typeof(T),
            p => envolver(
                (T)(original.ImplementationInstance
                    ?? original.ImplementationFactory?.Invoke(p)
                    ?? ActivatorUtilities.CreateInstance(p, original.ImplementationType!)),
                p),
            original.Lifetime));
    }

    /// <summary>Un usuario con los permisos dados y, para los que admiten límite, el límite dado (los que no aparecen quedan sin definir).</summary>
    public static async Task<string> UsuarioConLimitesAsync(this EscenarioDeSesion e, string nombre, IEnumerable<string> permisos, IReadOnlyDictionary<string, decimal>? limites = null)
    {
        var lista = permisos.ToList();
        var creado = await e.EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, nombre, "Persona " + nombre, EscenarioDeSesion.Contrasena, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(creado.EsCorrecto, creado.Error?.Mensaje);
        var concesiones = lista.Select(p => new ConcesionSolicitada(p, limites is not null && limites.TryGetValue(p, out var l) ? l : null)).ToList();
        var rol = await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol("rol-" + nombre, concesiones), SolicitanteDePrueba.Con(lista), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(rol.EsCorrecto, rol.Error?.Mensaje);
        var asignada = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, creado.Valor.Id, rol.Valor.Id, TipoDeAlcance.Empresa, EscenarioDeSesion.EmpresaId, SolicitanteDePrueba.Con(lista), OrigenDelCambio.Anonimo,
            CancellationToken.None));
        Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        await e.LiberarDelCambioDeContrasenaAsync(creado.Valor.Id);
        return await e.TokenDeAsync(nombre);
    }

    /// <summary>
    /// La tienda lista para vender: quien vende (con todos los permisos, costo incluido, y sin límites definidos), quien autoriza, un almacén vendible que es el de la venta, la serie
    /// de folios <c>ven.documento</c>, un impuesto de 16 % y una lista que es la lista por omisión de la empresa.
    /// </summary>
    public static async Task<Tienda> TiendaAsync(this EscenarioDeSesion e, bool impuestoIncluido = true, bool conSerie = true, bool conAlmacenDeVenta = true, bool conListaPorOmision = true)
    {
        var admin = await EscenarioCatalogo.UsuarioAsync(e, "admin", Todos);
        var supervisor = await EscenarioCatalogo.UsuarioAsync(e, "supervisor", PermisosDeAutorizar);
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var iva = await e.PublicarAsync("/api/v1/cat/impuestos", admin, new { clave = "IVA16", nombre = "IVA 16 %", tasa = 16m });
        Assert.True(iva.Estado == HttpStatusCode.Created, iva.Texto);
        var lista = await e.PublicarAsync("/api/v1/cat/listas-precio", admin, new { clave = "MOSTRADOR", nombre = "Lista de mostrador", impuestoIncluido });
        Assert.True(lista.Estado == HttpStatusCode.Created, lista.Texto);
        if (conSerie)
        {
            var serie = await e.PublicarAsync("/api/v1/core/series", admin, new { tipoDocumento = "ven.documento", prefijo = "S1V-", siguiente = 1, longitud = 6 });
            Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        }

        if (conAlmacenDeVenta)
        {
            await e.ParametroAsync(admin, "ven.almacen_venta", "sucursal", almacen);
        }

        if (conListaPorOmision)
        {
            await e.ParametroAsync(admin, "ven.lista_precio_por_omision", "empresa", lista.Propiedad("id")!);
        }

        return new Tienda(admin, supervisor, almacen, unidad, iva.Propiedad("id")!, lista.Propiedad("id")!);
    }

    public static async Task ParametroAsync(this EscenarioDeSesion e, string token, string codigo, string nivel, object valor)
    {
        var r = await e.ReemplazarAsync("/api/v1/core/parametros/" + codigo, token, new { nivel, valor });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    /// <summary>Un producto con precio en la lista de la tienda, su impuesto y, si se pide, existencia en el almacén de venta al costo dado.</summary>
    public static async Task<string> ProductoAsync(
        this EscenarioDeSesion e, Tienda t, string codigo, decimal precio, decimal existencia = 0m, decimal costo = 10m, bool conIva = true, string tipo = "producto", string? categoriaId = null,
        string? marcaId = null, string? nombre = null)
    {
        var r = await e.PublicarAsync(
            "/api/v1/cat/conceptos", t.Admin,
            new { tipo, codigo, nombre = nombre ?? "Artículo " + codigo, unidadMedidaId = t.Unidad, impuestoIds = conIva ? new[] { t.Iva } : [], categoriaId, marcaId });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var id = r.Propiedad("id")!;
        var p = await e.PrecioAsync(t.Admin, id, t.Lista, precio);
        Assert.True(p.Estado == HttpStatusCode.Created, p.Texto);
        if (existencia > 0)
        {
            var entrada = await e.EntradaAsync(t.Admin, id, t.Almacen, existencia, costo);
            Assert.True(entrada.EsCorrecto, entrada.Error?.Mensaje);
        }

        return id;
    }

    public static async Task<string> ClienteAsync(this EscenarioDeSesion e, Tienda t, string nombre, object? condiciones = null)
    {
        var id = await e.TerceroOkAsync(t.Admin, nombre, roles: ["cliente"]);
        if (condiciones is not null)
        {
            var r = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}/condiciones", t.Admin, new { cliente = condiciones, motivo = "Acuerdo comercial de prueba" });
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        }

        return id;
    }

    public static Task<RespuestaHttp> CalcularAsync(this EscenarioDeSesion e, string token, IEnumerable<LineaDePrueba> lineas, string? clienteId = null) =>
        e.PublicarAsync("/api/v1/ven/precios/calcular", token, new { clienteId, lineas = lineas.Select(l => l.Cuerpo).ToList() });

    public static object CuerpoDeVenta(
        string documentoId, IEnumerable<LineaDePrueba> lineas, decimal totalEsperado, string? clienteId = null, bool aCredito = false, string? autorizacionId = null, string? observaciones = null,
        string? autorizacionCreditoId = null) =>
        new { documentoId, clienteId, lineas = lineas.Select(l => l.Cuerpo).ToList(), totalEsperado, aCredito, autorizacionId, autorizacionCreditoId, observaciones };

    /// <summary><c>POST /ven/documentos</c>. Con <paramref name="clave"/> manda <c>Idempotency-Key</c>.</summary>
    public static Task<RespuestaHttp> VenderAsync(
        this EscenarioDeSesion e, string token, string documentoId, IEnumerable<LineaDePrueba> lineas, decimal totalEsperado, string? clienteId = null, bool aCredito = false,
        string? autorizacionId = null, string? clave = null, string? observaciones = null, string? autorizacionCreditoId = null) =>
        e.ConClaveAsync(HttpMethod.Post, "/api/v1/ven/documentos", token, CuerpoDeVenta(documentoId, lineas, totalEsperado, clienteId, aCredito, autorizacionId, observaciones, autorizacionCreditoId), clave);

    /// <summary>Calcula y confirma con el total del servidor, como hace la pantalla. Devuelve la respuesta de la confirmación.</summary>
    public static async Task<RespuestaHttp> CalcularYVenderAsync(
        this EscenarioDeSesion e, string token, string documentoId, IReadOnlyList<LineaDePrueba> lineas, string? clienteId = null, bool aCredito = false, string? autorizacionId = null, string? clave = null)
    {
        var calculo = await e.CalcularAsync(token, lineas, clienteId);
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        return await e.VenderAsync(token, documentoId, lineas, calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal(), clienteId, aCredito, autorizacionId, clave);
    }

    public static async Task AprobarAsync(this EscenarioDeSesion e, Tienda t, string solicitudId)
    {
        var r = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitudId}/aprobar", t.Supervisor, new { motivo = "Autorizado en la prueba" });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    public static string NuevoId() => Guid.CreateVersion7().ToString();

    public static Task<long> FolioSiguienteAsync(this EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'ven.documento'");

    /// <summary>Llama a un contrato en proceso de VEN como una petición del usuario del token, dentro de una transacción, igual que lo hará POS.</summary>
    public static Task<Resultado<T>> EnProcesoAsync<T>(this EscenarioDeSesion e, string token, Func<IServiceProvider, Task<Resultado<T>>> trabajo) => e.ComoAsync(token, trabajo);
}

internal sealed class MovimientosConFalla(IMovimientosPorDocumento real, Fallas fallas) : IMovimientosPorDocumento
{
    public Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> RegistrarEntradasAsync(IReadOnlyList<EntradaDeInventario> entradas, CancellationToken cancelacion) => real.RegistrarEntradasAsync(entradas, cancelacion);

    public async Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> RegistrarSalidasAsync(IReadOnlyList<SalidaDeInventario> salidas, CancellationToken cancelacion)
    {
        fallas.Anotar("inv");
        if (fallas.AntesDeLasSalidas is { } antes)
        {
            await antes();
        }

        var r = await real.RegistrarSalidasAsync(salidas, cancelacion);
        fallas.FallarSi("inv");
        return r;
    }

    public Task<Resultado<ResultadoMovimiento>> CompensarAsync(Guid movimientoOriginalId, OrigenDocumento origenQueCompensa, string tipo, decimal? cantidad, CancellationToken cancelacion, Guid? almacenDestinoId = null) =>
        real.CompensarAsync(movimientoOriginalId, origenQueCompensa, tipo, cantidad, cancelacion, almacenDestinoId);

    public Task<IReadOnlyList<ResultadoMovimiento>> PorOrigenAsync(string origenTipo, Guid documentoId, Guid? lineaId, CancellationToken cancelacion) => real.PorOrigenAsync(origenTipo, documentoId, lineaId, cancelacion);
}

internal sealed class FoliosConFalla(IFolios real, Fallas fallas) : IFolios
{
    public Task<Resultado<long>> AvanzarHastaAsync(Guid sucursalId, string tipoDocumento, long numeroUsado, CancellationToken cancelacion) => real.AvanzarHastaAsync(sucursalId, tipoDocumento, numeroUsado, cancelacion);

    public async Task<Resultado<FolioAsignado>> SiguienteAsync(Guid sucursalId, string tipoDocumento, CancellationToken cancelacion)
    {
        if (tipoDocumento != "ven.documento")
        {
            return await real.SiguienteAsync(sucursalId, tipoDocumento, cancelacion);
        }

        fallas.Anotar("folio");
        var r = await real.SiguienteAsync(sucursalId, tipoDocumento, cancelacion);
        fallas.FallarSi("folio");
        return fallas.Paso == "folio-rechazado" ? Resultado.Fallo<FolioAsignado>(new ErrorRegla("prueba.folio.rechazado", "Falla de regla inyectada por la prueba.")) : r;
    }
}

internal sealed class EventosConFalla(IEventos real, Fallas fallas) : IEventos
{
    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        if (evento.Tipo.StartsWith("ven.", StringComparison.Ordinal))
        {
            fallas.Anotar("evento:" + evento.Tipo);
            fallas.FallarSi("evento");
        }

        return await real.PublicarAsync(evento, cancelacion);
    }
}

internal sealed class BitacoraConFalla(IBitacora real, Fallas fallas) : IBitacora
{
    public async Task RegistrarAsync(EntradaDeBitacora entrada, CancellationToken cancelacion)
    {
        await real.RegistrarAsync(entrada, cancelacion);
        if (entrada.Entidad == "ven_documento")
        {
            fallas.Anotar("bitacora");
            fallas.FallarSi("bitacora");
        }
    }
}

/// <summary>
/// Un FIN de prueba (FIN todavía no existe): la línea de crédito vive en una tabla propia de la prueba y se bloquea con <c>FOR UPDATE</c> dentro de la transacción de la venta,
/// como promete el contrato <c>ICredito</c>. Sin disponible pide la autorización <c>fin.credito.autorizar_excedente</c> sobre el documento de venta.
/// </summary>
internal sealed class CreditoDePrueba(ComandosSql sql, IConexionOperacion operacion, IAutorizaciones autorizaciones, Fallas fallas) : ICredito
{
    public const string Tablas =
        "CREATE TABLE IF NOT EXISTS prueba_fin_linea (tercero_id BINARY(16) NOT NULL PRIMARY KEY, limite DECIMAL(14,2) NOT NULL, saldo DECIMAL(14,2) NOT NULL); "
        + "CREATE TABLE IF NOT EXISTS prueba_fin_documento (documento_venta_id BINARY(16) NOT NULL PRIMARY KEY, tercero_id BINARY(16) NOT NULL, importe DECIMAL(14,2) NOT NULL, folio VARCHAR(40) NULL)";

    public async Task<CreditoConsultado?> ConsultarDisponibleAsync(Guid terceroId, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync("SELECT limite, saldo FROM prueba_fin_linea WHERE tercero_id = @t", l => (Limite: l.GetDecimal(0), Saldo: l.GetDecimal(1)), cancelacion, ("@t", terceroId));
        return filas.Count == 0
            ? null
            : new CreditoConsultado(filas[0].Limite, filas[0].Saldo, Math.Max(0m, filas[0].Limite - filas[0].Saldo), filas[0].Saldo > filas[0].Limite, new VencidoDeCliente(false, 0m, 0), EstadoDeLineaDeCredito.Activa);
    }

    public async Task<Resultado<DocumentoPorCobrarCreado>> ValidarYCrearDocumentoAsync(
        Guid terceroId, Guid documentoVentaId, decimal importe, DateTimeOffset fechaOperacion, Guid? autorizacionId, CancellationToken cancelacion)
    {
        Assert.NotNull(operacion.Transaccion);
        fallas.Anotar("fin");
        var filas = await sql.ListarAsync(
            "SELECT limite, saldo FROM prueba_fin_linea WHERE tercero_id = @t FOR UPDATE", l => (Limite: l.GetDecimal(0), Saldo: l.GetDecimal(1)), cancelacion, ("@t", terceroId));
        if (filas.Count == 0)
        {
            return Resultado.Fallo<DocumentoPorCobrarCreado>(new ErrorRegla("fin.credito.sin_linea", "El cliente no tiene línea de crédito."));
        }

        var disponible = Math.Max(0m, filas[0].Limite - filas[0].Saldo);
        if (importe > disponible)
        {
            var autorizada = await autorizaciones.ExigirAsync(
                new PeticionDeAutorizacion("fin.credito.autorizar_excedente", "ven.documento", documentoVentaId, importe, UnidadDeValor.Importe, disponible, true, autorizacionId), cancelacion);
            if (!autorizada.EsCorrecto)
            {
                return Resultado.Fallo<DocumentoPorCobrarCreado>(autorizada.Error!);
            }
        }

        _ = await sql.EjecutarAsync("UPDATE prueba_fin_linea SET saldo = saldo + @i WHERE tercero_id = @t", cancelacion, ("@i", importe), ("@t", terceroId));
        _ = await sql.EjecutarAsync(
            "INSERT INTO prueba_fin_documento (documento_venta_id, tercero_id, importe) VALUES (@d, @t, @i)", cancelacion, ("@d", documentoVentaId), ("@t", terceroId), ("@i", importe));
        fallas.FallarSi("fin");
        return Resultado.Correcto(new DocumentoPorCobrarCreado(documentoVentaId, DateOnly.FromDateTime(fechaOperacion.UtcDateTime).AddDays(30), importe, disponible - importe));
    }

    public async Task FijarFolioAsync(Guid documentoVentaId, string serie, long numero, DateTimeOffset fecha, string folio, CancellationToken cancelacion) =>
        _ = await sql.EjecutarAsync("UPDATE prueba_fin_documento SET folio = @f WHERE documento_venta_id = @d", cancelacion, ("@f", folio), ("@d", documentoVentaId));

    public Task<SaldoDeDocumento?> SaldoDeDocumentoAsync(Guid documentoVentaId, CancellationToken cancelacion) => Task.FromResult<SaldoDeDocumento?>(null);

    public Task<Resultado<SaldoReducido>> ReducirSaldoDeDocumentoAsync(Guid documentoVentaId, decimal importeMaximo, OrigenDeOperacion origen, CancellationToken cancelacion) =>
        throw new NotSupportedException("Fuera de IT-040.");

    public Task<Resultado<AbonosDeclarados>> DeclararAbonosASaldoFavorAsync(Guid documentoVentaId, decimal importe, OrigenDeOperacion origen, CancellationToken cancelacion) =>
        throw new NotSupportedException("Fuera de IT-040.");

    public Task<Resultado<DocumentoPorCobrarCancelado>> CancelarDocumentoPorCobrarAsync(Guid documentoVentaId, OrigenDeOperacion origen, CancellationToken cancelacion) =>
        throw new NotSupportedException("Fuera de IT-040.");
}

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>Falla un paso de POS: el evento <c>pos.pago.registrado</c> («pos.pago») o el momento de aplicar el pago al documento («aplicar»). Los demás pasos son de <see cref="Fallas"/>.</summary>
internal sealed class EventosDePosConFalla(IEventos real, Fallas fallas) : IEventos
{
    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        if (evento.Tipo == EventosDeCaja.PagoRegistrado)
        {
            fallas.Anotar("pos.pago");
            fallas.FallarSi("pos.pago");
        }

        return await real.PublicarAsync(evento, cancelacion);
    }
}

internal sealed class PagosDeDocumentoConFalla(IPagosDeDocumento real, Fallas fallas) : IPagosDeDocumento
{
    public async Task<Resultado<PagoAplicado>> AplicarAsync(Guid documentoId, Guid pagoId, decimal importe, CancellationToken cancelacion)
    {
        var r = await real.AplicarAsync(documentoId, pagoId, importe, cancelacion);
        fallas.Anotar("aplicar");
        fallas.FallarSi("aplicar");
        return r;
    }

    public Task<Resultado<PagoRevertido>> RevertirAsync(Guid documentoId, Guid pagoId, decimal importe, CancellationToken cancelacion) => real.RevertirAsync(documentoId, pagoId, importe, cancelacion);
}

/// <summary>Una tienda con caja: la tienda de VEN, dos cajas con su cajero, un supervisor, las formas de pago ficticias y un producto de 100 con existencia. Datos ficticios.</summary>
internal sealed record MarcoDeCobro(EscenarioDeSesion E, Tienda T, string Admin, string Cajero, string Otro, string Supervisor, string Caja1, string Caja2, string Producto) : IDisposable
{
    public static readonly string[] PermisosDeCobrador = [.. EscenarioCaja.PermisosDeCajero, PermisosDeCaja.CobroRegistrar];

    public void Dispose() => E.Dispose();

    public static async Task<MarcoDeCobro> CrearAsync(MySqlDesechable mysql, string migraciones, Fallas? fallas = null, bool conCredito = false)
    {
        var compartidas = fallas ?? new Fallas();
        var e = await EscenarioDeSesion.CrearAsync(
            mysql, migraciones, EscenarioInventarios.Ajustes,
            servicios: s =>
            {
                s.AddSingleton(compartidas);
                Decorar<IMovimientosPorDocumento>(s, real => new MovimientosConFalla(real, compartidas));
                Decorar<IFolios>(s, real => new FoliosConFalla(real, compartidas));
                Decorar<IEventos>(s, real => new EventosConFalla(new EventosDePosConFalla(real, compartidas), compartidas));
                Decorar<IBitacora>(s, real => new BitacoraConFalla(real, compartidas));
                Decorar<IPagosDeDocumento>(s, real => new PagosDeDocumentoConFalla(real, compartidas));
                if (conCredito)
                {
                    s.AddScoped<ICredito>(p => new CreditoDePrueba(
                        p.GetRequiredService<ComandosSql>(), p.GetRequiredService<IConexionOperacion>(), p.GetRequiredService<IAutorizaciones>(), compartidas));
                }
            });
        var t = await e.TiendaAsync();
        var admin = await e.ConPermisosAsync("adminpos", EscenarioCaja.PermisosDeAdministrador);
        await e.FormasAsync(admin);
        var cajero = await e.ConPermisosAsync("cajeropos", PermisosDeCobrador);
        var otro = await e.ConPermisosAsync("otropos", PermisosDeCobrador);
        var supervisor = await e.ConPermisosAsync("supervisorpos", [.. EscenarioCaja.PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar]);
        var producto = await e.ProductoAsync(t, "ATO-1", 100m, existencia: 50m);
        return new MarcoDeCobro(e, t, admin, cajero, otro, supervisor, await e.CajaAsync(admin), await e.CajaAsync(admin, "C2"), producto);
    }

    private static void Decorar<T>(IServiceCollection servicios, Func<T, T> envolver)
        where T : class
    {
        var original = servicios.Last(d => d.ServiceType == typeof(T));
        servicios.Add(ServiceDescriptor.Describe(
            typeof(T),
            p => envolver(
                (T)(original.ImplementationInstance ?? original.ImplementationFactory?.Invoke(p) ?? ActivatorUtilities.CreateInstance(p, original.ImplementationType!))),
            original.Lifetime));
    }

    public static object Pago(string forma, decimal importe, string? referencia = null, Guid? id = null) =>
        new { pagoId = id ?? Guid.CreateVersion7(), formaPagoId = forma, importe, referencia };

    public object Venta(string documentoId, decimal total, IEnumerable<object>? pagos, decimal cantidad = 1m, bool aCredito = false) =>
        new
        {
            documentoId,
            lineas = new[] { new { lineaId = Guid.Parse(documentoId), conceptoId = Producto, cantidad } },
            totalEsperado = total,
            aCredito,
            pagos = pagos?.ToList(),
        };

    public Task<RespuestaHttp> VenderAsync(string token, string documentoId, decimal total, IEnumerable<object>? pagos, string? clave = null, decimal cantidad = 1m) =>
        E.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", token, Venta(documentoId, total, pagos, cantidad), clave);

    public Task<RespuestaHttp> CobrarAsync(string token, string documentoId, IEnumerable<object> pagos, string? clave = null) =>
        E.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/cobros", token, new { documentoTipo = "ven.documento", documentoId, pagos = pagos.ToList() }, clave);

    /// <summary>Un documento pendiente de cobro (sin pagos), capturado por quien tiene el token, de <paramref name="cantidad"/> artículos de 100.</summary>
    public async Task<string> PendienteAsync(string token, decimal cantidad = 1m)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await E.VenderAsync(token, id, [new(Producto, cantidad)], 100m * cantidad);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    public async Task<string> TurnoAbiertoAsync(string token, string caja, decimal fondo = 0m) => await E.TurnoAsync(token, caja, fondo);
}

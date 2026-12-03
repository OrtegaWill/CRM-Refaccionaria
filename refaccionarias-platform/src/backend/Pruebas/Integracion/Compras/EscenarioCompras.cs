using System.Net;
using MySqlConnector;
using Plataforma.Compras.Contratos;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>Ayudas de las pruebas de COM: usuarios, series, proveedor, producto y almacén ficticios, y una conexión que retiene el bloqueo de una compra para que las carreras se traslapen de verdad.</summary>
internal sealed class MarcoDeCompras
{
    public required EscenarioDeSesion E { get; init; }

    public required string Admin { get; init; }

    public required string Almacenista { get; init; }

    public required string Autoriza { get; init; }

    public required string Proveedor { get; init; }

    public required string Almacen { get; init; }

    public required string Producto { get; init; }

    /// <summary>Recibe y devuelve, pero sin <c>cat.costo.consultar</c>: ningún costo le sale.</summary>
    public required string SinCosto { get; init; }

    /// <summary>Motivo del tipo <c>devolucionProveedor</c>.</summary>
    public required string Motivo { get; init; }

    /// <summary>Motivo del tipo <c>correccionRecepcion</c>.</summary>
    public required string MotivoDeCorreccion { get; init; }

    /// <summary>Motivo de otro tipo (<c>inventario</c>): no vale ni para corregir ni para devolver.</summary>
    public required string MotivoDeOtroTipo { get; init; }

    public static readonly string[] PermisosDeCom = [PermisosDeCompras.CompraRegistrar, PermisosDeCompras.RecepcionRegistrar, PermisosDeCompras.RecepcionAutorizar, PermisosDeCompras.DevolucionRegistrar];

    public static async Task<MarcoDeCompras> CrearAsync(Plataforma.Pruebas.Integracion.Base.MySqlDesechable mysql, string ruta)
    {
        var e = await EscenarioDeSesion.CrearAsync(mysql, ruta, EscenarioInventarios.Ajustes);
        _ = await e.CrearUsuarioConRolAsync("admin", [.. EscenarioInventarios.Todos, .. EscenarioTerceros.Todos, .. PermisosDeCom]);
        var admin = await e.TokenDeAsync("admin");
        _ = await e.CrearUsuarioConRolAsync("almacenista", [PermisosDeCompras.RecepcionRegistrar]);
        _ = await e.CrearUsuarioConRolAsync("autoriza", [PermisosDeCompras.RecepcionAutorizar]);
        await e.SerieAsync(admin, "com.compra");
        await e.SerieAsync(admin, "com.recepcion");
        await e.SerieAsync(admin, "com.devolucion");
        _ = await e.CrearUsuarioConRolAsync("devuelve", [PermisosDeCompras.RecepcionRegistrar, PermisosDeCompras.DevolucionRegistrar, PermisosDeCompras.CompraRegistrar]);
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "COM-1");
        var proveedor = await e.TerceroOkAsync(admin, "Proveedor Ficticio Uno", "ABC010101XX1", ["proveedor"]);
        return new MarcoDeCompras
        {
            E = e,
            Admin = admin,
            Almacenista = await e.TokenDeAsync("almacenista"),
            Autoriza = await e.TokenDeAsync("autoriza"),
            Proveedor = proveedor,
            Almacen = almacen,
            Producto = producto,
            SinCosto = await e.TokenDeAsync("devuelve"),
            Motivo = await MotivoDeTipoAsync(e, admin, "DEV", "devolucionProveedor"),
            MotivoDeCorreccion = await MotivoDeTipoAsync(e, admin, "COR", "correccionRecepcion"),
            MotivoDeOtroTipo = await e.MotivoAsync(admin),
        };
    }

    private static async Task<string> MotivoDeTipoAsync(EscenarioDeSesion e, string token, string clave, string tipo)
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave, descripcion = "Motivo " + clave, tipo });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static object LineaDeCompra(Guid linea, string concepto, decimal cantidad, decimal costo) => new { lineaId = linea, conceptoId = concepto, cantidad, costoUnitario = costo };

    public object CuerpoDeCompra(Guid compraId, Guid lineaId, decimal cantidad, decimal costo, string documento = "FAC-1", object? recepcionInmediata = null) =>
        new { compraId, proveedorId = Proveedor, documentoProveedor = documento, almacenId = Almacen, lineas = new[] { LineaDeCompra(lineaId, Producto, cantidad, costo) }, recepcionInmediata };

    public async Task<(string Id, string LineaId)> CompraAsync(decimal cantidad, decimal costo, string documento, string? producto = null)
    {
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var cuerpo = new { compraId = id, proveedorId = Proveedor, documentoProveedor = documento, almacenId = Almacen, lineas = new[] { LineaDeCompra(linea, producto ?? Producto, cantidad, costo) } };
        var r = await E.PublicarAsync("/api/v1/com/compras", Admin, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id.ToString(), linea.ToString());
    }

    public static object CuerpoDeRecepcion(Guid recepcionId, string compraLinea, decimal recibida, decimal danada = 0m, string? almacen = null) =>
        new { recepcionId, almacenId = almacen, lineas = new[] { new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = compraLinea, cantidadRecibida = recibida, cantidadDanada = danada } } };

    public Task<RespuestaHttp> RecibirAsync(string token, string compra, object cuerpo, string? clave = null) =>
        E.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/compras/{compra}/recepciones", token, cuerpo, clave);

    /// <summary>Retiene el bloqueo de la fila de la compra mientras corre <paramref name="durante"/>: lo que se lance dentro se traslapa de verdad.</summary>
    public async Task RetenerLaCompraAsync(string compra, Func<Task> durante)
    {
        await using var conexion = new MySqlConnection(E.Cadena);
        await conexion.OpenAsync();
        await using var tx = await conexion.BeginTransactionAsync();
        await using (var cmd = new MySqlCommand($"SELECT id FROM com_compra WHERE id = UUID_TO_BIN('{compra}') FOR UPDATE", conexion, tx))
        {
            _ = await cmd.ExecuteScalarAsync();
        }

        await durante();
        await tx.CommitAsync();
    }

    /// <summary>Una compra y su recepción completa, con el identificador de la línea recibida que las pruebas necesitan después.</summary>
    public async Task<Recibida> RecibidaAsync(decimal cantidad, decimal costo, string documento, string? producto = null, string? almacen = null)
    {
        var (compra, linea) = await CompraAsync(cantidad, costo, documento, producto);
        var recepcionId = Guid.CreateVersion7();
        var recepcionLinea = Guid.CreateVersion7();
        var r = await RecibirAsync(Admin, compra, new { recepcionId, almacenId = almacen, lineas = new[] { new { recepcionLineaId = recepcionLinea, compraLineaId = linea, cantidadRecibida = cantidad, cantidadDanada = 0m } } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return new Recibida(compra, linea, recepcionId.ToString(), recepcionLinea.ToString());
    }

    public async Task<int> VersionDeCompraAsync(string compra) => (await E.ObtenerAsync($"/api/v1/com/compras/{compra}", Admin)).Cuerpo.GetProperty("version").GetInt32();

    public object CuerpoDeCorreccion(Guid correccionId, string recepcionLinea, decimal recibida, decimal danada, int version, string? autorizacion = null, string? motivo = null) =>
        new { correccionId, motivoId = motivo ?? MotivoDeCorreccion, lineas = new[] { new { recepcionLineaId = recepcionLinea, cantidadRecibidaCorrecta = recibida, cantidadDanadaCorrecta = danada } }, autorizacionId = autorizacion, version };

    public Task<RespuestaHttp> CorregirAsync(string token, string recepcion, object cuerpo, string? clave = null) =>
        E.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/recepciones/{recepcion}/corregir", token, cuerpo, clave ?? Guid.NewGuid().ToString());

    /// <summary>Corrige con el ciclo completo: la primera vez pide la autorización (428); la resuelve quien puede y se reenvía con ella.</summary>
    public async Task<RespuestaHttp> CorregirAutorizadaAsync(string recepcion, Guid correccionId, string recepcionLinea, decimal recibida, decimal danada)
    {
        var version = await VersionDeCompraAsync(await CompraDeRecepcionAsync(recepcion));
        var primera = await CorregirAsync(Admin, recepcion, CuerpoDeCorreccion(correccionId, recepcionLinea, recibida, danada, version));
        Assert.Equal(HttpStatusCode.PreconditionRequired, primera.Estado);
        Assert.Equal(HttpStatusCode.OK, (await E.PublicarAsync($"/api/v1/core/autorizaciones/{primera.Propiedad("solicitudId")}/aprobar", Autoriza, new { motivo = "Error de captura" })).Estado);
        return await CorregirAsync(Admin, recepcion, CuerpoDeCorreccion(correccionId, recepcionLinea, recibida, danada, version, primera.Propiedad("solicitudId")));
    }

    public async Task<string> CompraDeRecepcionAsync(string recepcion) => (await E.ObtenerAsync($"/api/v1/com/recepciones/{recepcion}", Admin)).Propiedad("compraId")!;

    public static object CuerpoDeDevolucion(Guid devolucionId, string recepcion, string recepcionLinea, decimal cantidad, string motivo, string origen = "vendible", Guid? devolucionLinea = null) =>
        new { devolucionId, recepcionId = recepcion, motivoId = motivo, lineas = new[] { new { devolucionLineaId = devolucionLinea ?? Guid.CreateVersion7(), recepcionLineaId = recepcionLinea, cantidad, origen } } };

    public Task<RespuestaHttp> DevolverAsync(string token, object cuerpo, string? clave = null) =>
        E.ConClaveAsync(HttpMethod.Post, "/api/v1/com/devoluciones", token, cuerpo, clave ?? Guid.NewGuid().ToString());

    public async Task<RespuestaHttp> DevolverOkAsync(string recepcion, string recepcionLinea, decimal cantidad)
    {
        var r = await DevolverAsync(Admin, CuerpoDeDevolucion(Guid.CreateVersion7(), recepcion, recepcionLinea, cantidad, Motivo));
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r;
    }
}

internal sealed record Recibida(string Compra, string CompraLinea, string Recepcion, string RecepcionLinea);

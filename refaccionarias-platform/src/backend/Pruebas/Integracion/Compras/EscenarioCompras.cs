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
        };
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
}

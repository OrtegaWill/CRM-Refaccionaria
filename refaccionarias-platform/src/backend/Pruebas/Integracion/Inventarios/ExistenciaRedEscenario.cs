using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Ayudas de las pruebas de existencia en red (IT-452): S1 es la sucursal de la sesión de siempre y S2 la segunda de la misma empresa. Datos ficticios.</summary>
internal static class EscenarioExistenciaRed
{
    public static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    public static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;

    public sealed record EventoPublicado(long Secuencia, string Texto, JsonElement Cuerpo);

    /// <summary>S1 con un producto, un almacén vendible, existencia 7 y reservado 2 (disponible 5). Devuelve el administrador, el almacén y el producto.</summary>
    public static async Task<(string Admin, string Almacen, string Producto)> SembrarAsync(this EscenarioDeSesion e, string codigo = "RED-1")
    {
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), codigo);
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 7m, 10m)).EsCorrecto);
        var reserva = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(
            EscenarioInventarios.Linea("ven.documento_linea"), Guid.Parse(producto), Guid.Parse(almacen), 2m, null, false, CancellationToken.None));
        Assert.True(reserva.EsCorrecto, reserva.Error?.Mensaje);
        return (admin, almacen, producto);
    }

    /// <summary>Corre la tarea de publicación de S1 una vez y devuelve cuántos eventos publicó.</summary>
    public static Task<int> PublicarS1Async(this EscenarioDeSesion e, int tope = 1000) =>
        e.EnOperacionAsync(s => s.GetRequiredService<PublicarExistenciaRed>().PublicarSucursalAsync(EscenarioDeSesion.EmpresaId, S1, tope, CancellationToken.None));

    public static async Task<List<EventoPublicado>> EventosPublicadosAsync(this EscenarioDeSesion e)
    {
        var eventos = new List<EventoPublicado>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand("SELECT secuencia, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'inv.existencia.publicada' ORDER BY secuencia", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            using var json = JsonDocument.Parse(lector.GetString(1));
            eventos.Add(new EventoPublicado(lector.GetInt64(0), lector.GetString(1), json.RootElement.Clone()));
        }

        return eventos;
    }

    /// <summary>El sobre que el central entregaría a S2: el de S1 (o de la empresa y sucursal dadas) con el cuerpo dado.</summary>
    public static SobreDeEvento Sobre(string cuerpo, Guid? empresa = null, Guid? sucursal = null, string tipo = EventosDeInventarios.ExistenciaPublicada, int version = 1) =>
        new(Guid.NewGuid(), tipo, version, EscenarioDeSesion.OrganizacionId, empresa ?? EscenarioDeSesion.EmpresaId, sucursal ?? S1, null, null, Guid.NewGuid(), 1, 1, new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero), cuerpo);

    public static string Cuerpo(Guid sucursal, DateTimeOffset corte, params (string Concepto, decimal Disponible)[] conceptos) =>
        JsonSerializer.Serialize(new CargaExistenciaPublicada(sucursal, corte, [.. conceptos.Select(c => new ConceptoPublicado(Guid.Parse(c.Concepto), c.Disponible))]), Plataforma.Compartido.Rutas.RespuestasApi.OpcionesJson);

    /// <summary>S2 aplica un sobre dentro de una transacción, como lo hará el flujo de cambios.</summary>
    public static async Task<ResultadoDeAplicacion> AplicarEnS2Async(this EscenarioDeSesion e, SobreDeEvento sobre, Guid? sucursalReceptora = null) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await s.GetRequiredService<AplicarExistenciaRed>().AplicarAsync(EscenarioDeSesion.EmpresaId, sucursalReceptora ?? S2, sobre, ct)), CancellationToken.None))).Valor;

    /// <summary>Un usuario de S2 con los permisos dados (la primera vez da de alta la terminal de la segunda sucursal).</summary>
    public static async Task<string> UsuarioDeS2Async(this EscenarioDeSesion e, string nombre, bool primero, params string[] permisos)
    {
        if (primero)
        {
            return await e.UsuarioEnLaSegundaSucursalAsync(nombre, permisos);
        }

        _ = await e.CrearUsuarioConRolAsync(nombre, permisos);
        var inicio = await e.IniciarAsync(nombre, dispositivo: SegundaSucursal.Terminal);
        Assert.True(inicio.EsCorrecto && inicio.Valor.Sesion is not null, inicio.Error?.Mensaje);
        return inicio.Valor.Sesion!.Tokens.TokenAcceso;
    }

    public static Task<string> ExistenciaDeRedEnS2Async(this EscenarioDeSesion e, string concepto) =>
        e.ConsultarEscalarAsync<string>($"SELECT COALESCE((SELECT CAST(disponible AS CHAR) FROM inv_existencia_red WHERE sucursal_id = UUID_TO_BIN('{S2}') AND sucursal_origen_id = UUID_TO_BIN('{S1}') AND concepto_id = UUID_TO_BIN('{concepto}')), 'sin fila')");
}

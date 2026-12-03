using System.Net;
using Plataforma.Crm.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>Un usuario de prueba con su identificador y su sesión.</summary>
internal sealed record UsuarioCrm(Guid Id, string Token);

/// <summary>Escenario de SPEC-CRM-001 §6.1 punto 12: reloj controlado (2026-11-30 12:00 UTC, zona UTC), usuarios por rol y terceros ficticios. La tarea programada se llama a mano.</summary>
internal static class EscenarioCrm
{
    public static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "100000",
        ["Plataforma:Sesion:VidaRenovacionMinutos"] = "200000",
        ["Plataforma:Crm:TareasProgramadas"] = "false",
    };

    public const string Registrar = PermisosDeCrm.ActividadRegistrar;
    public const string TodasLasTareas = PermisosDeCrm.ActividadConsultarTodas;

    public static async Task<UsuarioCrm> UsuarioAsync(this EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        var (usuario, _) = await e.CrearUsuarioConRolAsync(nombre, [.. permisos, PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroCrear, PermisosDeTerceros.TerceroEditar]);
        return new UsuarioCrm(usuario.Id, await e.TokenDeAsync(nombre));
    }

    public static Task<UsuarioCrm> VendedorAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, Registrar);

    public static Task<UsuarioCrm> GerenteAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, Registrar, TodasLasTareas);

    public static async Task<string> NuevoTerceroAsync(this EscenarioDeSesion e, UsuarioCrm quien, string nombre) =>
        await e.TerceroOkAsync(quien.Token, nombre);

    public static string Dia(this EscenarioDeSesion e, int dias = 0) => DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime).AddDays(dias).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public static Task<RespuestaHttp> ConClaveAsync(this EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, object cuerpo, string clave) =>
        e.EnviarAsync(metodo, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", clave));

    public static async Task<RespuestaHttp> TareaAsync(this EscenarioDeSesion e, UsuarioCrm quien, string tercero, string asunto, int dias = 0, Guid? responsable = null) =>
        await e.PublicarAsync("/api/v1/crm/tareas", quien.Token, new { terceroId = tercero, asunto, fechaCompromiso = e.Dia(dias), responsableId = responsable });

    public static async Task<string> TareaOkAsync(this EscenarioDeSesion e, UsuarioCrm quien, string tercero, string asunto, int dias = 0, Guid? responsable = null)
    {
        var r = await e.TareaAsync(quien, tercero, asunto, dias, responsable);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public const string CotizacionCrear = "ven.cotizacion.crear";
    public const string CotizacionTodas = "ven.cotizacion.consultar_todas";

    /// <summary>La tienda con cotizaciones: serie, vigencia por omisión de 30 días (o la dada), un cliente y un producto de 100 con impuesto incluido. Datos ficticios.</summary>
    internal sealed record MundoCrm(Tienda T, string Cliente, string Producto);

    internal static async Task<MundoCrm> ConVentasAsync(this EscenarioDeSesion e, int vigenciaDias = 30)
    {
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", vigenciaDias.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var cliente = await e.ClienteAsync(t, "Cliente Cotizado Ficticio");
        var producto = await e.ProductoAsync(t, "CRM-1", 100m, existencia: 100m, costo: 47.31m);
        return new MundoCrm(t, cliente, producto);
    }

    /// <summary>Cotiza por la API (como lo haría el vendedor del token) y devuelve su identificador y su folio.</summary>
    internal static async Task<(string Id, string Folio)> CotizarAsync(this EscenarioDeSesion e, MundoCrm m, string token, string? cliente = null)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", token,
            new { cotizacionId = id, clienteId = cliente ?? m.Cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = m.Producto, cantidad = 1m } }, totalEsperado = 100m },
            Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id, r.Propiedad("folio")!);
    }

    /// <summary>Andamiaje de prueba: deja la cotización con la vigencia y el estado dados (a mano, sin pasar por la API).</summary>
    internal static Task FijarCotizacionAsync(this EscenarioDeSesion e, string id, int vigenciaEnDias, string estado = "abierta", string? actualizadoEn = null) =>
        e.EjecutarAsync(
            $"UPDATE ven_cotizacion SET vigente_hasta = '{e.Dia(vigenciaEnDias)}', estado = '{estado}'" + (actualizadoEn is null ? string.Empty : $", actualizado_en = '{actualizadoEn}'")
            + (estado == "perdida" ? $", perdida_motivo_id = UUID_TO_BIN('{Guid.NewGuid()}')" : string.Empty) + $" WHERE id = UUID_TO_BIN('{id}')");

    /// <summary>Enciende el interruptor de las tareas automáticas (la primera vez lo crea por la API) o lo apaga a mano.</summary>
    internal static async Task InterruptorAsync(this EscenarioDeSesion e, string admin, bool encendido)
    {
        if (encendido && await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_parametro_valor v JOIN core_parametro_definicion d ON d.id = v.parametro_id WHERE d.codigo = 'crm.tarea_automatica_por_vencer'") == 0)
        {
            await e.ParametroAsync(admin, "crm.tarea_automatica_por_vencer", "sucursal", true);
            return;
        }

        await e.EjecutarAsync(
            $"UPDATE core_parametro_valor SET valor = '{(encendido ? "true" : "false")}', version = version + 1 WHERE parametro_id = (SELECT id FROM core_parametro_definicion WHERE codigo = 'crm.tarea_automatica_por_vencer')");
    }

    public static Task<long> EventosAsync(this EscenarioDeSesion e, string tipo) => e.ContarAsync("syn_bandeja_salida", $"tipo = '{tipo}'");
}

/// <summary>Base de las pruebas de CRM: un escenario con los ajustes comunes.</summary>
public abstract class PruebaDeCrm(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private protected Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes);
}

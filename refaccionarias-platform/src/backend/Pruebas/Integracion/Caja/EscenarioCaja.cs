using System.Globalization;
using System.Net;
using Plataforma.Caja.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>Ayudas de las pruebas de POS: usuarios con permisos, altas por HTTP y pagos escritos directo en la tabla (el cobro llega en la segunda parte de IT-041). Datos ficticios.</summary>
internal static class EscenarioCaja
{
    /// <summary>El cajero real: registra entradas, pero no autoriza retiros ni salidas (DEC-234). Para probar la negativa.</summary>
    public static readonly string[] PermisosDeCajeroSinRetiros = [PermisosDeCaja.TurnoAbrir, PermisosDeCaja.MovimientoRegistrar, PermisosDeCaja.CorteRealizar, PermisosDeVentas.VentaCrear];

    /// <summary>Persona de prueba que además autoriza retiros: las pruebas anteriores a DEC-234 retiraban con ella sin cambiar de persona.</summary>
    public static readonly string[] PermisosDeCajero = [PermisosDeCaja.TurnoAbrir, PermisosDeCaja.MovimientoRegistrar, PermisosDeCaja.MovimientoAutorizarRetiro, PermisosDeCaja.CorteRealizar, PermisosDeVentas.VentaCrear];

    public static readonly string[] PermisosDeSupervisor =
        [.. PermisosDeCajero, PermisosDeCaja.CorteAutorizarDiferencia, PermisosDeCaja.TurnoReabrir];

    public static readonly string[] PermisosDeAdministrador =
        [.. PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar, PermisosDeCore.SucursalAdministrar, PermisosDeCore.ParametroEditar];

    public static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "200000", ["Plataforma:Sesion:VidaRenovacionMinutos"] = "300000" };

    public static async Task<string> ConPermisosAsync(this EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos);
        return await e.TokenDeAsync(nombre);
    }

    public static async Task<string> CajaAsync(this EscenarioDeSesion e, string admin, string clave = "C1", Guid? pc = null)
    {
        var r = await e.PublicarAsync("/api/v1/pos/cajas", admin, new { clave, nombre = "Caja " + clave, dispositivoId = pc });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    /// <summary>Una PC de SYN escrita directo en la tabla, con el estado dado. La activa lleva clave y fecha de activación (ck_syn_dispositivo_clave). Por omisión, activa y de la sucursal de la sesión.</summary>
    public static async Task<Guid> PcAsync(this EscenarioDeSesion e, string estado = "activa", Guid? empresa = null, Guid? sucursal = null)
    {
        var id = Guid.CreateVersion7();
        var clave = estado is "activa" or "suspendida" ? ", clave_publica, activada_en" : string.Empty;
        var valores = estado is "activa" or "suspendida" ? ", '{\"crv\":\"P-256\",\"kty\":\"EC\",\"x\":\"x\",\"y\":\"y\"}', UTC_TIMESTAMP(3)" : string.Empty;
        await e.EjecutarAsync(
            $"INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado{clave}, creado_en) VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresa ?? EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{sucursal ?? EscenarioDeSesion.SucursalId}'), 'PC {id.ToString()[^6..]}', 'caja', '{estado}'{valores}, UTC_TIMESTAMP(3))");
        return id;
    }

    public static async Task<string> MotivoAsync(this EscenarioDeSesion e, string admin, string clave = "MC")
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave, descripcion = "Motivo " + clave, tipo = "movimientoCaja" });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    /// <summary>Las formas de pago de prueba que siembra CORE (efectivo, tarjeta y transferencia) y una más de tipo «otro», «vales». El catálogo real lo da el negocio (SPEC-POS-001 N2).</summary>
    public static async Task FormasAsync(this EscenarioDeSesion e, string admin)
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/formas-pago", admin, new { clave = "vales", descripcion = "Vales", tipo = "otro", requiereReferencia = false });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    public static async Task<string> TurnoAsync(this EscenarioDeSesion e, string token, string caja, decimal fondo = 0m)
    {
        var r = await e.PublicarAsync("/api/v1/pos/turnos", token, new { cajaId = caja, fondoInicial = fondo });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static Task<RespuestaHttp> MovimientoAsync(this EscenarioDeSesion e, string token, string turno, string tipo, decimal importe, string motivo, Guid? id = null) =>
        e.PublicarAsync($"/api/v1/pos/turnos/{turno}/movimientos", token, new { movimientoId = id ?? Guid.CreateVersion7(), tipo, importe, motivoId = motivo });

    public static Task<RespuestaHttp> CorteAsync(this EscenarioDeSesion e, string token, string turno, int version, decimal efectivo, decimal? tarjeta = null, Guid? corteId = null, Guid? autorizacion = null)
    {
        var declarado = new List<object> { new { formaPagoId = "efectivo", importe = efectivo } };
        if (tarjeta is not null)
        {
            declarado.Add(new { formaPagoId = "tarjeta", importe = tarjeta });
        }

        return e.PublicarAsync($"/api/v1/pos/turnos/{turno}/corte", token, new { corteId = corteId ?? Guid.CreateVersion7(), declarado, version, autorizacionId = autorizacion });
    }

    /// <summary>Un pago confirmado en el turno, con importe positivo (cobro) o negativo (reembolso).</summary>
    public static Task PagoAsync(this EscenarioDeSesion e, string turno, string forma, decimal importe, decimal cambio = 0m) =>
        e.EjecutarAsync(
            "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, estado, pagado_tipo, pagado_id, creado_en) VALUES "
            + $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN('{turno}'), '{forma}', "
            + $"{importe.ToString(CultureInfo.InvariantCulture)}, {cambio.ToString(CultureInfo.InvariantCulture)}, 'confirmado', 'ven.documento', UUID_TO_BIN('{Guid.NewGuid()}'), UTC_TIMESTAMP(3))");

    public static decimal Importe(this System.Text.Json.JsonElement lista, string forma) =>
        lista.EnumerateArray().Single(x => x.GetProperty("formaPagoId").GetString() == forma).GetProperty("importe").GetDecimal();
}

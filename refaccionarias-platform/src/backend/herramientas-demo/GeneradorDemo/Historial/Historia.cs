using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// El historial (SPEC-DEMO-001 §4, R1 a R3, R8): del día <c>fin − días + 1</c> al día <c>fin</c>, con el reloj sustituido avanzando día por día.
/// Cada día: cada cajero abre turno en su caja, vende y cobra por <c>POST /pos/ventas</c> y corta antes de que el reloj pase al día siguiente.
/// Todo es determinista por semilla: el plan del día, los identificadores que manda la terminal y las claves de idempotencia, así que repetir
/// <c>generar</c> sobre la misma base devuelve lo ya hecho sin duplicar (reanudación).
/// </summary>
public static class Historia
{
    public const decimal Fondo = 1000m;
    public const int VentasPorDia = 12;
    private static readonly TimeOnly Apertura = new(9, 0);
    private static readonly TimeOnly Cierre = new(19, 0);

    private sealed class Cajero(string acceso, string caja, string contrasena)
    {
        public string Acceso { get; } = acceso;

        public string Caja { get; } = caja;

        public string Contrasena { get; } = contrasena;

        public SesionDeApi Sesion { get; set; } = null!;

        public DateTimeOffset IniciadaEn { get; set; }
    }

    /// <summary>Lapso tras el cual el generador vuelve a iniciar sesión: el token de acceso vence con el reloj de generación, que avanza horas en el día.</summary>
    private static readonly TimeSpan Renovar = TimeSpan.FromMinutes(5);

    /// <summary>La sesión del cajero vigente: si pasó <see cref="Renovar"/>, cierra la anterior y entra de nuevo por la ruta real (desafío firmado).</summary>
    private static async Task<SesionDeApi> SesionAsync(ContextoDeGeneracion c, Cajero cajero, string paso)
    {
        if (cajero.Sesion is not null && c.Reloj.Ahora - cajero.IniciadaEn < Renovar)
        {
            return cajero.Sesion;
        }

        if (cajero.Sesion is not null)
        {
            await c.Api.EnviarAsync(HttpMethod.Delete, paso + ".salir", "/core/sesiones", null, cajero.Sesion, exigirExito: false);
        }

        (cajero.Sesion, _) = await c.Api.IniciarSesionAsync(paso + ".sesion", cajero.Acceso, cajero.Contrasena, c.Admin.Pc);
        cajero.IniciadaEn = c.Reloj.Ahora;
        return cajero.Sesion;
    }

    private sealed class Turno(Guid id)
    {
        public Guid Id { get; } = id;

        public decimal Efectivo { get; set; } = Fondo;

        public decimal Tarjeta { get; set; }
    }

    public static async Task GenerarAsync(ContextoDeGeneracion c, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(c);
        var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
        var cajas = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "his.cajas", "/pos/cajas"), "clave");
        var cajeros = new List<Cajero>();
        foreach (var (acceso, caja) in new[] { ("demo.cajero1", "C1"), ("demo.cajero2", "C2") })
        {
            cajeros.Add(new Cajero(acceso, caja, await ContrasenaDeAsync(c, acceso)));
        }

        // Existencia que el plan conoce: la inicial de cada producto activo en el almacén de venta; cada venta la descuenta (BR-INV-006: sin existencia no se vende).
        var existencia = c.Productos.Where(p => !p.Inactivo && p.Almacen == "piso" && p.Existencia > 0).ToDictionary(p => p.Id, p => p.Existencia);
        var productos = c.Productos.Where(p => existencia.ContainsKey(p.Id)).OrderBy(p => p.Indice).ToList();
        var desde = c.Opciones.Fin.AddDays(1 - c.Opciones.Dias);
        for (var dia = 0; dia < c.Opciones.Dias; dia++)
        {
            cancelacion.ThrowIfCancellationRequested();
            var fecha = desde.AddDays(dia);
            var azar = new Random(unchecked((c.Opciones.Semilla * 100_003) + dia));
            IrA(c, zona, fecha, Apertura);
            var turnos = new List<Turno>();
            foreach (var cajero in cajeros)
            {
                // Cada día el cajero entra de nuevo: la sesión del día anterior ya venció con el reloj de generación.
                await SesionAsync(c, cajero, $"his.{dia:D3}.turno.{cajero.Caja}");
                var paso = $"his.{dia:D3}.turno.{cajero.Caja}";
                var r = await c.Api.EnviarAsync(HttpMethod.Post, paso, "/pos/turnos", new { cajaId = cajas[cajero.Caja].IdDe("cajaId") is var id && id != Guid.Empty ? id : cajas[cajero.Caja].IdDe(), fondoInicial = Fondo }, cajero.Sesion, c.Api.ClaveDe(paso));
                turnos.Add(new Turno(r.Cuerpo!.Value.IdDe("turnoId") is var t && t != Guid.Empty ? t : r.Id));
                c.Contar("historial.turnos");
            }

            var lapso = (Cierre.ToTimeSpan() - Apertura.ToTimeSpan() - TimeSpan.FromMinutes(30)) / (VentasPorDia + 1);
            for (var n = 0; n < VentasPorDia; n++)
            {
                IrA(c, zona, fecha, Apertura.Add(TimeSpan.FromMinutes(15) + (lapso * (n + 1))));
                var k = n % cajeros.Count;
                await VenderAsync(c, cajeros[k], turnos[k], $"his.{dia:D3}.v{n:D3}", azar, productos, existencia, cancelacion);
            }

            IrA(c, zona, fecha, Cierre);
            for (var k = 0; k < cajeros.Count; k++)
            {
                await CortarAsync(c, cajeros[k], turnos[k], $"his.{dia:D3}.corte.{cajeros[k].Caja}");
            }

            foreach (var cajero in cajeros)
            {
                await c.Api.EnviarAsync(HttpMethod.Delete, $"his.{dia:D3}.salir.{cajero.Caja}", "/core/sesiones", null, cajero.Sesion, exigirExito: false);
                cajero.Sesion = null!;
            }

            c.Registro.Escribir("historial.dia", fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "ok", 0);
        }
    }

    /// <summary>El reloj al instante local del día; nunca retrocede (R3). Si ya pasó (la llamada anterior consumió el lapso), se queda donde está.</summary>
    private static void IrA(ContextoDeGeneracion c, TimeZoneInfo zona, DateOnly fecha, TimeOnly hora)
    {
        var local = fecha.ToDateTime(hora);
        var instante = new DateTimeOffset(local, zona.GetUtcOffset(local)).ToUniversalTime();
        if (instante > c.Reloj.Ahora)
        {
            c.Reloj.IrA(instante);
        }
    }

    private static async Task VenderAsync(
        ContextoDeGeneracion c, Cajero cajero, Turno turno, string paso, Random azar, List<ProductoDemo> productos, Dictionary<Guid, decimal> existencia, CancellationToken cancelacion)
    {
        _ = cancelacion;
        await SesionAsync(c, cajero, paso);
        var renglones = 1 + azar.Next(3);
        var lineas = new List<object>();
        var elegidos = new HashSet<Guid>();
        for (var i = 0; i < renglones && productos.Count > 0; i++)
        {
            var p = productos[azar.Next(productos.Count)];
            var cantidad = 1m + azar.Next(2);
            if (!elegidos.Add(p.Id) || existencia[p.Id] < cantidad)
            {
                continue;
            }

            existencia[p.Id] -= cantidad;
            lineas.Add(new { lineaId = IdDeterminista(c, $"{paso}.l{i}"), conceptoId = p.Id, cantidad });
        }

        if (lineas.Count == 0)
        {
            return;
        }

        var calculo = await c.Api.EnviarAsync(HttpMethod.Post, paso + ".calcular", "/ven/precios/calcular", new { lineas, incluirExistencia = false }, cajero.Sesion);
        var total = TotalDe(calculo.Cuerpo!.Value);
        object[] pagos;
        if (azar.Next(3) == 0 && total > 1m)
        {
            // Varios métodos de pago: parte con tarjeta (con referencia, BR-POS-002) y el resto en efectivo exacto.
            var tarjeta = Math.Round(total / 2, 2, MidpointRounding.AwayFromZero);
            pagos =
            [
                new { pagoId = IdDeterminista(c, paso + ".p1"), formaPagoId = "tarjeta", importe = tarjeta, referencia = "DEMO-" + paso[^4..] },
                new { pagoId = IdDeterminista(c, paso + ".p2"), formaPagoId = "efectivo", importe = total - tarjeta },
            ];
            turno.Tarjeta += tarjeta;
            turno.Efectivo += total - tarjeta;
        }
        else
        {
            // Efectivo redondeado a la siguiente decena: el servidor da el cambio.
            var recibido = Math.Ceiling(total / 10m) * 10m;
            pagos = [new { pagoId = IdDeterminista(c, paso + ".p1"), formaPagoId = "efectivo", importe = recibido }];
            turno.Efectivo += total;
        }

        await c.Api.EnviarAsync(
            HttpMethod.Post, paso, "/pos/ventas", new { documentoId = IdDeterminista(c, paso), lineas, totalEsperado = total, pagos }, cajero.Sesion, c.Api.ClaveDe(paso));
        c.Contar("historial.ventas");
    }

    private static async Task CortarAsync(ContextoDeGeneracion c, Cajero cajero, Turno turno, string paso)
    {
        await SesionAsync(c, cajero, paso);
        var actual = await c.Api.GetAsync(paso + ".turno", $"/pos/turnos/{turno.Id}", cajero.Sesion);
        if (actual.TextoDe("estado") == "cerrado")
        {
            // Reanudación: el corte ya se hizo en una corrida anterior (su versión cambió, así que no se repite la petición).
            return;
        }

        var declarado = new List<object> { new { formaPagoId = "efectivo", importe = turno.Efectivo } };
        if (turno.Tarjeta > 0)
        {
            declarado.Add(new { formaPagoId = "tarjeta", importe = turno.Tarjeta });
        }

        await c.Api.EnviarAsync(
            HttpMethod.Post, paso, $"/pos/turnos/{turno.Id}/corte", new { corteId = IdDeterminista(c, paso), declarado, version = actual.Cuerpo!.Value.Version() }, cajero.Sesion, c.Api.ClaveDe(paso));
        c.Contar("historial.cortes");
    }

    private static decimal TotalDe(JsonElement calculo) =>
        calculo.TryGetProperty("totales", out var t) && t.TryGetProperty("total", out var v) ? v.GetDecimal()
        : calculo.TryGetProperty("total", out var directo) ? directo.GetDecimal()
        : throw new FallaDeRutaException("calcular", "/ven/precios/calcular", System.Net.HttpStatusCode.OK, "sin total");

    /// <summary>
    /// Contraseña de un cajero por rutas reales, en el día 0 con la sesión del administrador vigente: el administrador la restablece
    /// (<c>/core/usuarios/{id}/restablecer-contrasena</c>), el cajero entra con la temporal y la cambia por una aleatoria que solo vive en memoria.
    /// Vale igual en una corrida nueva y al reanudar.
    /// </summary>
    private static async Task<string> ContrasenaDeAsync(ContextoDeGeneracion c, string acceso)
    {
        var usuarios = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "his.usuarios", "/core/usuarios"), "nombreAcceso");
        var restablecida = await c.Api.EnviarAsync(HttpMethod.Post, "his.restablecer." + acceso, $"/core/usuarios/{usuarios[acceso].IdDe()}/restablecer-contrasena", new { }, c.Admin);
        var temporal = c.Secretos.Agregar(restablecida.TextoDe("contrasenaTemporal") ?? throw new FallaDeRutaException("his.restablecer." + acceso, "restablecer-contrasena", restablecida.Estado, "sin temporal"));
        var (sesion, debeCambiar) = await c.Api.IniciarSesionAsync("his.sesion." + acceso, acceso, temporal, c.Admin.Pc);
        if (!debeCambiar)
        {
            await c.Api.EnviarAsync(HttpMethod.Delete, "his.salir." + acceso, "/core/sesiones", null, sesion, exigirExito: false);
            return temporal;
        }

        var nueva = c.ContrasenaAleatoria();
        await c.Api.EnviarAsync(HttpMethod.Post, "his.contrasena." + acceso, "/core/sesiones/contrasena", new { contrasenaActual = temporal, contrasenaNueva = nueva }, sesion);
        return nueva;
    }

    /// <summary>
    /// Identificador que manda la terminal, determinista por semilla y paso (R8 y reanudación) y con forma UUIDv7: los primeros 48 bits son el
    /// instante del reloj de generación al que corresponde el paso; el resto sale de la huella del paso.
    /// </summary>
    public static Guid IdDeterminista(ContextoDeGeneracion c, string paso)
    {
        ArgumentNullException.ThrowIfNull(c);
        var huella = SHA256.HashData(Encoding.UTF8.GetBytes($"{c.Opciones.Semilla}|{paso}"));
        var dia = paso.Length > 8 && int.TryParse(paso.AsSpan(4, 3), NumberStyles.None, CultureInfo.InvariantCulture, out var d) ? d : 0;
        var milisegundos = new DateTimeOffset(c.Opciones.Fin.AddDays(1 - c.Opciones.Dias + dia).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeMilliseconds();
        var bytes = new byte[16];
        for (var i = 0; i < 6; i++)
        {
            bytes[i] = (byte)(milisegundos >> (8 * (5 - i)));
        }

        huella.AsSpan(0, 10).CopyTo(bytes.AsSpan(6));
        bytes[6] = (byte)(0x70 | (bytes[6] & 0x0F));
        bytes[8] = (byte)(0x80 | (bytes[8] & 0x3F));
        return new Guid(bytes, bigEndian: true);
    }
}

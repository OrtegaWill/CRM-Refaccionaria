using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// El historial (SPEC-DEMO-001 §4, R1 a R3, R8): del día <c>fin − días + 1</c> al día <c>fin</c>, con el reloj sustituido avanzando día por día.
/// Cada día abre turnos, vende (contado, varios métodos y crédito), opera almacén, compras, caja y CRM, y corta antes de pasar al día siguiente.
/// Todo es determinista por semilla: el plan del día, los identificadores que manda la terminal y las claves de idempotencia.
/// <para>
/// <b>Reanudación por día:</b> un día cuyos turnos ya están cortados se recorre sin llamar a las rutas de escritura (solo se aplica su plan al
/// estado que el generador conoce); el primer día incompleto se repite con las mismas claves. El corte es lo último de cada día.
/// </para>
/// </summary>
public static class Historia
{
    public const decimal Fondo = 1000m;
    public const int VentasPorDia = 12;
    public const decimal Abono = 800m;
    public const decimal Retiro = 500m;
    public const decimal Faltante = 20m;
    private static readonly TimeOnly Apertura = new(9, 0);
    private static readonly TimeOnly Cierre = new(19, 0);
    private static readonly TimeOnly Administracion = new(18, 45);

    internal static readonly string[] Accesos =
        ["demo.cajero1", "demo.cajero2", "demo.gerente", "demo.almacenista", "demo.comprador", "demo.vendedor", "demo.administrativo", "demo.asesor", "demo.jefetaller", "demo.mecanico1", "demo.mecanico2"];

    /// <summary>Genera el historial; devuelve los escenarios de §5 que se ejercieron (vacío si el último día ya estaba hecho).</summary>
    public static async Task<IReadOnlyList<ResultadoDeEscenario>> GenerarAsync(ContextoDeGeneracion c, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(c);
        var e = await EstadoDelHistorial.PrepararAsync(c);
        var desde = c.Opciones.Fin.AddDays(1 - c.Opciones.Dias);
        for (var dia = 0; dia < c.Opciones.Dias; dia++)
        {
            cancelacion.ThrowIfCancellationRequested();
            var fecha = desde.AddDays(dia);
            var j = new Jornada(c, e, dia, fecha, new Random(unchecked((c.Opciones.Semilla * 100_003) + dia)), !await DiaCompletoAsync(c, e, fecha, cancelacion));
            await DiaAsync(j);
            c.Registro.Escribir("historial.dia", F(fecha), j.Actuar ? "ok" : "ya-estaba", 0);
        }

        await OperacionesDePantallas.AvisosAsync(c, e);
        foreach (var p in e.Personal.Values)
        {
            await Personal.SalirAsync(c, p, "his.fin." + p.Acceso);
        }

        return e.Escenarios;
    }

    private static async Task DiaAsync(Jornada j)
    {
        var c = j.C;
        var e = j.E;
        j.IrA(Apertura);
        await OperacionesDeCotizacion.VencerAsync(j);
        var operadorC2 = j.Dia % 5 == 2 ? e.Personal["demo.gerente"] : e.Personal["demo.cajero2"];
        j.Turnos.Add(new TurnoDelDia("C1", e.Personal["demo.cajero1"]));
        j.Turnos.Add(new TurnoDelDia("C2", operadorC2));
        foreach (var t in j.Turnos)
        {
            if (j.Actuar)
            {
                var r = await Personal.PostAsync(c, t.Persona, $"his.{j.Dia:D3}.turno.{t.Caja}", "/pos/turnos", new { cajaId = e.Cajas[t.Caja], fondoInicial = Fondo });
                t.Id = r.Cuerpo!.Value.IdDe("turnoId") is var id && id != Guid.Empty ? id : r.Id;
            }

            c.Contar("historial.turnos");
        }

        var lapso = (Cierre.ToTimeSpan() - Apertura.ToTimeSpan() - TimeSpan.FromMinutes(45)) / (VentasPorDia + 1);
        for (var n = 0; n < VentasPorDia; n++)
        {
            j.IrA(Apertura.Add(TimeSpan.FromMinutes(15) + (lapso * (n + 1))));
            var turno = j.Turnos[n % 2];
            var credito = n == 5 && e.ClientesConCredito.Count > 0;
            await OperacionesDeCaja.VenderAsync(j, turno, $"his.{j.Dia:D3}.v{n:D3}", credito ? e.ClientesConCredito[j.Dia % e.ClientesConCredito.Count] : null);
            if (j.Actuar && c.InterrupcionDePrueba == (j.Dia, n))
            {
                throw new OperationCanceledException("Interrupción de prueba a media jornada (m6).");
            }

            switch (n)
            {
                case 1:
                    await OperacionesDeTaller.MananaAsync(j);
                    break;
                case 3:
                    await OperacionesDeAlmacen.DelDiaAsync(j);
                    break;
                case 2:
                    await OperacionesDePantallas.DelDiaAsync(j);
                    break;
                case 4:
                    await OperacionesDeCotizacion.DelDiaAsync(j);
                    break;
                case 6:
                    await OperacionesDeCaja.CorreccionesYMovimientosAsync(j);
                    break;
                case 7:
                    await OperacionesDeCredito.DelDiaAsync(j);
                    break;
                case 8:
                    await OperacionesDeTaller.TardeAsync(j);
                    break;
                case 9:
                    await OperacionesDeCrm.DelDiaAsync(j);
                    break;
                case 10 when j.Actuar && j.Dia == c.Opciones.Dias - 1:
                    await Escenarios.DeCajaAsync(j, e.Escenarios);
                    break;
            }
        }

        j.IrA(Administracion);
        await OperacionesDeAlmacen.AdministracionAsync(j);
        j.IrA(Cierre);
        foreach (var t in j.Turnos)
        {
            await OperacionesDeCaja.CortarAsync(j, t);
        }

        foreach (var p in e.Personal.Values)
        {
            await Personal.SalirAsync(c, p, $"his.{j.Dia:D3}.salir.{p.Acceso}");
        }

        if (j.Actuar && j.Dia == c.Opciones.Dias - 1)
        {
            await Escenarios.DeAccesoAsync(j, e.Escenarios);
        }
    }

    /// <summary>Un día está completo si sus dos turnos ya están cortados (el corte es lo último del día). Solo lectura.</summary>
    private static async Task<bool> DiaCompletoAsync(ContextoDeGeneracion c, EstadoDelHistorial e, DateOnly fecha, CancellationToken cancelacion)
    {
        var inicio = TimeZoneInfo.ConvertTimeToUtc(fecha.ToDateTime(TimeOnly.MinValue), e.Zona);
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync(cancelacion);
        await using var comando = new MySqlCommand("SELECT COUNT(*) FROM pos_turno WHERE estado = 'cerrado' AND abierto_en >= @i AND abierto_en < @f", conexion);
        comando.Parameters.AddWithValue("@i", inicio);
        comando.Parameters.AddWithValue("@f", inicio.AddDays(1));
        return Convert.ToInt64(await comando.ExecuteScalarAsync(cancelacion), CultureInfo.InvariantCulture) >= 2;
    }

    public static string F(DateOnly fecha) => fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static decimal Numero(JsonElement? cuerpo, params string[] ruta)
    {
        if (cuerpo is not { } actual)
        {
            return 0m;
        }

        foreach (var parte in ruta)
        {
            if (actual.ValueKind != JsonValueKind.Object || !actual.TryGetProperty(parte, out actual))
            {
                return 0m;
            }
        }

        return actual.ValueKind == JsonValueKind.Number ? actual.GetDecimal() : 0m;
    }

    /// <summary>Las filas de una respuesta: el arreglo de la raíz o el de la propiedad dada.</summary>
    public static IReadOnlyList<JsonElement> Filas(JsonElement? cuerpo, string propiedad = "datos")
    {
        if (cuerpo is not { } c)
        {
            return [];
        }

        if (c.ValueKind == JsonValueKind.Array)
        {
            return [.. c.EnumerateArray()];
        }

        return c.ValueKind == JsonValueKind.Object && c.TryGetProperty(propiedad, out var d) && d.ValueKind == JsonValueKind.Array ? [.. d.EnumerateArray()] : [];
    }

    /// <summary>
    /// Identificador que manda la terminal, determinista por semilla y paso (R8 y reanudación) y con forma UUIDv7: los primeros 48 bits son el
    /// día del paso (<c>his.ddd…</c>); el resto sale de la huella del paso.
    /// </summary>
    public static Guid IdDeterminista(ContextoDeGeneracion c, string paso)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(paso);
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

/// <summary>Un turno del día: caja, quién lo opera y lo que el generador sabe de su dinero (para declarar el corte).</summary>
public sealed class TurnoDelDia(string caja, Persona persona)
{
    public string Caja { get; } = caja;

    public Persona Persona { get; } = persona;

    public Guid Id { get; set; }

    public decimal Efectivo { get; set; } = Historia.Fondo;

    public decimal Tarjeta { get; set; }
}

/// <summary>Una venta del día que puede devolverse o cancelarse: sus líneas y su pago en efectivo.</summary>
public sealed record VentaDelDia(Guid DocumentoId, string Caja, bool SoloEfectivo, Guid PagoEfectivoId, IReadOnlyList<(Guid LineaId, Guid ConceptoId, decimal Cantidad)> Lineas);

/// <summary>Lo de un día: contexto, estado, azar del día y si se actúa (o solo se aplica el plan al reanudar).</summary>
public sealed class Jornada(ContextoDeGeneracion c, EstadoDelHistorial e, int dia, DateOnly fecha, Random azar, bool actuar)
{
    public ContextoDeGeneracion C { get; } = c;

    public EstadoDelHistorial E { get; } = e;

    public int Dia { get; } = dia;

    public DateOnly Fecha { get; } = fecha;

    public Random Azar { get; } = azar;

    public bool Actuar { get; } = actuar;

    public List<TurnoDelDia> Turnos { get; } = [];

    public List<VentaDelDia> Ventas { get; } = [];

    /// <summary>La orden de taller del día (§2 bis): la mañana la abre y la tarde la sigue.</summary>
    public OrdenDelDia? Taller { get; set; }

    /// <summary>El reloj a la hora local del día; nunca retrocede (R3). Si ya pasó, se queda donde está.</summary>
    public void IrA(TimeOnly hora)
    {
        var local = Fecha.ToDateTime(hora);
        var instante = new DateTimeOffset(local, E.Zona.GetUtcOffset(local)).ToUniversalTime();
        if (instante > C.Reloj.Ahora)
        {
            C.Reloj.IrA(instante);
        }
    }

    public Guid Id(string paso) => Historia.IdDeterminista(C, paso);
}

using System.Globalization;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using M = Plataforma.Pruebas.Integracion.Sincronizacion.Central.ModuloDeAplicacionDePrueba;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>Un evento de prueba para un lote: tipo, cuerpo JSON, operación y versión.</summary>
public sealed record EventoDePrueba(string Tipo, string Datos, Guid Operacion, int Version = 1);

/// <summary>
/// Arnés de IT-419: un central con los aplicadores de prueba y sus tablas, un enlace con token, y lotes que llegan por la ruta real
/// <c>POST /eventos</c>. Identificadores ficticios con literales propios (L4).
/// </summary>
public static class ArnesDeAplicacion
{
    public const string Nota = "Revisado con la sucursal ficticia";
    public static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    public static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;

    /// <summary>Un identificador ficticio del grupo dado (documentos 0xd01, operaciones 0xa01, registros 0xb01…).</summary>
    public static Guid G(long n, int grupo = 0xd01) =>
        Guid.Parse("00000000-0000-7000-" + (0x8000 + grupo).ToString("x4", CultureInfo.InvariantCulture) + "-" + n.ToString("x12", CultureInfo.InvariantCulture));

    /// <summary>El identificador del evento de la secuencia en la sucursal (una variante por sucursal).</summary>
    public static Guid IdDeEvento(Guid sucursal, long secuencia) => G(secuencia, sucursal == S1 ? 0xe01 : 0xe02);

    public static string Documento(Guid doc, string total) => "{\"documentoId\":\"" + doc + "\",\"total\":" + total + "}";

    public static string Importe(Guid doc, string importe) => "{\"documentoId\":\"" + doc + "\",\"importe\":" + importe + "}";

    public static string Cita(Guid doc, string campo, Guid citado) => "{\"documentoId\":\"" + doc + "\",\"" + campo + "\":\"" + citado + "\"}";

    public static EventoDePrueba Linea(long op, Guid doc, string importe = "2417.63") => new(M.Linea, Importe(doc, importe), G(op, 0xa01));

    private static string Sobre(Guid sucursal, long secuencia, EventoDePrueba e) =>
        "{\"id\":\"" + IdDeEvento(sucursal, secuencia) + "\",\"tipo\":\"" + e.Tipo + "\",\"version\":" + e.Version.ToString(CultureInfo.InvariantCulture)
        + ",\"organizacionId\":\"" + EscenarioDeSesion.OrganizacionId + "\",\"empresaId\":\"" + EscenarioDeSesion.EmpresaId + "\",\"sucursalId\":\"" + sucursal
        + "\",\"dispositivoId\":null,\"usuarioId\":null,\"operacionId\":\"" + e.Operacion + "\",\"epoca\":1,\"secuencia\":" + secuencia.ToString(CultureInfo.InvariantCulture)
        + ",\"ocurrio\":\"2026-11-30T11:00:00.000Z\",\"datos\":" + e.Datos + "}";

    public static string Lote(Guid sucursal, long desde, IReadOnlyList<EventoDePrueba> eventos) =>
        "{\"epoca\":1,\"desde\":" + desde.ToString(CultureInfo.InvariantCulture) + ",\"eventos\":["
        + string.Join(",", eventos.Select((e, i) => Sobre(sucursal, desde + i, e))) + "]}";

    public static async Task<(EscenarioCentral C, EstadoDeAplicacionDePrueba E, string Token, ServidorDePrueba Servidor)> CentralAsync(
        MySqlDesechable mysql, string rutaMigraciones, IReadOnlyDictionary<string, string?>? ajustes = null)
    {
        var estado = new EstadoDeAplicacionDePrueba();
        var c = await EscenarioCentral.CrearAsync(mysql, rutaMigraciones, ajustes: ajustes, servicios: M.Servicios(estado));
        foreach (var tabla in M.Tablas)
        {
            _ = await c.EjecutarSqlAsync(tabla);
        }

        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        return (c, estado, token, servidor);
    }

    public static async Task EnviarAsync(EscenarioCentral c, string token, Guid sucursal, long desde, IReadOnlyList<EventoDePrueba> eventos)
    {
        var r = await c.ConTokenAsync("eventos", token, Lote(sucursal, desde, eventos));
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    public static async Task<long> NumeroAsync(EscenarioCentral c, string sql) => Convert.ToInt64(await c.EscalarAsync(sql) ?? 0L, CultureInfo.InvariantCulture);

    public static async Task<string?> TextoAsync(EscenarioCentral c, string sql) => (await c.EscalarAsync(sql))?.ToString();

    public static Task<long> AplicadoHastaAsync(EscenarioCentral c, Guid sucursal) =>
        NumeroAsync(c, $"SELECT aplicado_hasta FROM syn_estado_sucursal WHERE sucursal_id = UUID_TO_BIN('{sucursal}')");

    public static Task<string?> EstadoDeEventoAsync(EscenarioCentral c, Guid sucursal, long secuencia) =>
        TextoAsync(c, $"SELECT estado FROM syn_bandeja_entrada WHERE id = UUID_TO_BIN('{IdDeEvento(sucursal, secuencia)}')");

    /// <summary>Estado y motivo de la revisión de la operación (o nulo si no hay).</summary>
    public static Task<string?> RevisionAsync(EscenarioCentral c, long operacion) =>
        TextoAsync(c, $"SELECT CONCAT(estado, '/', motivo) FROM syn_revision WHERE operacion_id = UUID_TO_BIN('{G(operacion, 0xa01)}')");

    public static async Task<Guid> IdDeRevisionAsync(EscenarioCentral c, long operacion) =>
        Guid.Parse((await TextoAsync(c, $"SELECT BIN_TO_UUID(id) FROM syn_revision WHERE operacion_id = UUID_TO_BIN('{G(operacion, 0xa01)}')"))!);
}

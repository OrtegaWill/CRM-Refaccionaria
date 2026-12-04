using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>Un aviso de la cola de la sucursal (punto 8). <see cref="MasAntiguaEn"/> solo lo trae el de atraso.</summary>
public sealed record AvisoDeColaDto(string Codigo, string Mensaje, int Comprobantes, DateTimeOffset? MasAntiguaEn = null);

/// <summary>El certificado de sello activo está por vencer (puntos 8 y 14). <see cref="Dias"/> son los días completos que le faltan.</summary>
public sealed record AvisoDeCertificadoDto(string Codigo, string Mensaje, DateTimeOffset VigenteHasta, int Dias);

/// <summary>Reglas puras de los avisos de la cola y del certificado.</summary>
public static class ReglasDeAvisos
{
    public const string CodigoColaAtrasada = "fis.cola.atrasada";
    public const string CodigoRequiereAtencion = "fis.cola.requiere_atencion";
    public const string CodigoColaDetenida = "fis.cola.detenida";
    public const string CodigoCertificadoPorVencer = "fis.certificado.por_vencer";

    /// <summary>La semilla de <c>fis.alerta_cola_horas</c>.</summary>
    public const int HorasDeColaPorOmision = 12;

    /// <summary>El punto 14 avisa a <c>fis.certificado_alerta_dias</c> y a 30, 15 y 7 días: el aviso nunca empieza después de 30.</summary>
    public const int PrimerAvisoFijoDeCertificado = 30;

    public static int HorasDeCola(string? valor) => int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out var h) ? h : HorasDeColaPorOmision;

    public static bool Atrasada(DateTimeOffset desde, DateTimeOffset ahora, int horas) => ahora - desde > TimeSpan.FromHours(horas);

    public static int DiasDeCertificado(string? valor) =>
        int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out var d) ? Math.Max(d, PrimerAvisoFijoDeCertificado) : PrimerAvisoFijoDeCertificado;

    /// <summary>El umbral para la pantalla: nulo si <c>fis.certificado_alerta_dias</c> no existe o no es entero (la pantalla usa entonces su valor por omisión).</summary>
    public static int? UmbralConfigurado(string? valor) => int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out _) ? DiasDeCertificado(valor) : null;

    /// <summary>Solo el que sigue vigente: vencido ya no es aviso, es el faltante <c>certificado</c>.</summary>
    public static bool PorVencer(DateTimeOffset vigenteHasta, DateTimeOffset ahora, int dias) => vigenteHasta >= ahora && vigenteHasta - ahora <= TimeSpan.FromDays(dias);
}

/// <summary>Las cuentas de la cola de una sucursal y sus avisos. Solo lee; lo usan <c>GET /preparacion</c> y la tarea programada.</summary>
public sealed class AvisosDeCola(ComandosSql sql, IReloj reloj, IParametros parametros)
{
    public const string Tarea = "fis.avisoDeCola";

    private const string Viva = "empresa_id = @e AND sucursal_id = @s AND estado <> 'terminada'";

    /// <summary>Lo no terminado de la sucursal: <c>pendientes</c> (en espera o enviándose), <c>porConfirmar</c> y desde cuándo espera la más antigua.</summary>
    public static async Task<(int Pendientes, int PorConfirmar, DateTimeOffset? MasAntiguaEn)> CuentasAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var filas = await sql.ListarAsync(
            $"SELECT COUNT(CASE WHEN estado IN ('pendiente', 'enviando') THEN 1 END), COUNT(CASE WHEN estado = 'porConfirmar' THEN 1 END), MIN(creado_en) FROM fis_cola WHERE {Viva}",
            l => ((int)l.GetInt64(0), (int)l.GetInt64(1), Utiles.FechaONula(l, 2)), cancelacion, ("@e", empresaId), ("@s", sucursalId));
        return filas[0];
    }

    public async Task<int?> UmbralDeCertificadoAsync(Guid sucursalId, CancellationToken cancelacion) =>
        ReglasDeAvisos.UmbralConfigurado(await ParametroAsync(ParametrosDeFiscal.CertificadoAlertaDias, sucursalId, cancelacion));

    public async Task<IReadOnlyList<object>> DeSucursalAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var ahora = reloj.Ahora;
        var avisos = new List<object>();
        var horas = ReglasDeAvisos.HorasDeCola(await ParametroAsync(ParametrosDeFiscal.AlertaColaHoras, sucursalId, cancelacion));
        var esperando = await sql.ListarAsync(
            $"SELECT creado_en FROM fis_cola WHERE {Viva} AND operacion = 'timbrar' ORDER BY creado_en", l => Utiles.Fecha(l, 0), cancelacion, ("@e", empresaId), ("@s", sucursalId));
        var atrasadas = esperando.Where(desde => ReglasDeAvisos.Atrasada(desde, ahora, horas)).ToList();
        if (atrasadas.Count > 0)
        {
            avisos.Add(new AvisoDeColaDto(
                ReglasDeAvisos.CodigoColaAtrasada,
                string.Create(CultureInfo.InvariantCulture, $"{atrasadas.Count} comprobante(s) llevan más de {horas} horas sin timbrar."),
                atrasadas.Count, atrasadas[0]));
        }

        var atencion = (int)await sql.ContarAsync(
            "SELECT COUNT(*) FROM fis_comprobante WHERE empresa_id = @e AND sucursal_id = @s AND requiere_atencion = 1", cancelacion, ("@e", empresaId), ("@s", sucursalId));
        if (atencion > 0)
        {
            avisos.Add(new AvisoDeColaDto(
                ReglasDeAvisos.CodigoRequiereAtencion, string.Create(CultureInfo.InvariantCulture, $"{atencion} comprobante(s) requieren atención."), atencion));
        }

        var detenida = await sql.ListarAsync(
            "SELECT cola_motivo FROM fis_emisor WHERE empresa_id = @e AND cola_detenida = 1", l => Utiles.TextoONulo(l, 0) ?? "sin motivo registrado", cancelacion, ("@e", empresaId));
        if (detenida.Count > 0)
        {
            var cuentas = await CuentasAsync(sql, empresaId, sucursalId, cancelacion);
            avisos.Add(new AvisoDeColaDto(
                ReglasDeAvisos.CodigoColaDetenida, $"La cola de timbrado está detenida: {detenida[0]}. Corrija la causa y reanúdela.", cuentas.Pendientes + cuentas.PorConfirmar));
        }

        var dias = ReglasDeAvisos.DiasDeCertificado(await ParametroAsync(ParametrosDeFiscal.CertificadoAlertaDias, sucursalId, cancelacion));
        var vigencias = await sql.ListarAsync(
            "SELECT vigente_hasta FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo'", l => Utiles.Fecha(l, 0), cancelacion, ("@e", empresaId));
        foreach (var hasta in vigencias.Where(hasta => ReglasDeAvisos.PorVencer(hasta, ahora, dias)))
        {
            var faltan = (int)(hasta - ahora).TotalDays;
            avisos.Add(new AvisoDeCertificadoDto(
                ReglasDeAvisos.CodigoCertificadoPorVencer,
                string.Create(CultureInfo.InvariantCulture, $"El certificado de sello vence el {hasta:yyyy-MM-dd HH:mm} UTC: faltan {faltan} día(s)."),
                hasta, faltan));
        }

        return avisos;
    }

    /// <summary>La revisión de la tarea: todas las sucursales con lugar de expedición. El detalle va a la bitácora de tareas.</summary>
    public async Task<string> RevisarAsync(CancellationToken cancelacion)
    {
        var sucursales = await sql.ListarAsync(
            "SELECT empresa_id, sucursal_id FROM fis_sucursal ORDER BY empresa_id, sucursal_id", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), cancelacion);
        var textos = new List<string>();
        foreach (var (empresa, sucursal) in sucursales)
        {
            foreach (var aviso in await DeSucursalAsync(empresa, sucursal, cancelacion))
            {
                var resumen = aviso switch
                {
                    AvisoDeColaDto c => string.Create(CultureInfo.InvariantCulture, $"{c.Codigo} {c.Comprobantes}"),
                    AvisoDeCertificadoDto c => string.Create(CultureInfo.InvariantCulture, $"{c.Codigo} {c.Dias}"),
                    _ => string.Empty,
                };
                textos.Add($"{resumen} {sucursal}");
            }
        }

        return textos.Count == 0 ? "sin avisos" : string.Join("; ", textos);
    }

    private async Task<string?> ParametroAsync(string codigo, Guid sucursalId, CancellationToken cancelacion) =>
        (await parametros.ObtenerAsync(codigo, sucursalId, cancelacion)) is { EsCorrecto: true } p ? p.Valor.Valor : null;
}

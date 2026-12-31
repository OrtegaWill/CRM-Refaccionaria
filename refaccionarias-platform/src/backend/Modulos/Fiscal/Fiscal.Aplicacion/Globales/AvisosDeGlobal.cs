using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Globales;

/// <summary>Un periodo cerrado con ventas que deben ir a la global y sin global viva, o con partes detenidas por un empate de forma de pago (DEC-354). <see cref="Limite"/> son las 24 horas desde el cierre; <see cref="Vencido"/>, si ya pasaron.</summary>
public sealed record AvisoDeGlobalDto(string Codigo, string Mensaje, DateOnly Desde, DateOnly Hasta, DateTimeOffset Limite, bool Vencido, int Documentos, decimal Total);

/// <summary>Reglas puras del aviso del plazo de la global (SPEC-FIS-001 §6.1 puntos 2 y 12: 24 horas desde el cierre del periodo, y se avisa antes).</summary>
public static class PlazoDeLaGlobal
{
    public const string CodigoPorVencer = "fis.global.plazo_por_vencer";
    public const string CodigoVencido = "fis.global.plazo_vencido";

    /// <summary>Con cuánto transcurrido se avisa si <c>fis.alerta_cola_horas</c> no da un valor menor que el plazo: su semilla, la mitad.</summary>
    public const int HorasDeAlertaPorOmision = 12;

    /// <summary>Para remitir la global, desde el cierre del periodo (S8, 2.7.1.21).</summary>
    public static TimeSpan Plazo { get; } = TimeSpan.FromHours(24);

    /// <summary>Los últimos periodos cerrados al día <paramref name="hoy"/> de la sucursal, del más antiguo al más reciente: 7 días, o el mes anterior.</summary>
    public static IReadOnlyList<(DateOnly Desde, DateOnly Hasta)> UltimosCerrados(string periodicidad, DateOnly hoy)
    {
        if (periodicidad == SeleccionDeGlobal.Diaria)
        {
            return [.. Enumerable.Range(0, 7).Select(n => hoy.AddDays(n - 7)).Select(d => (d, d))];
        }

        var desde = new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(-1);
        return [(desde, desde.AddMonths(1).AddDays(-1))];
    }

    /// <summary>El instante en que el periodo cierra: la medianoche que sigue a <paramref name="hasta"/> en la zona de la sucursal.</summary>
    public static DateTimeOffset Cierre(DateOnly hasta, TimeZoneInfo zona)
    {
        ArgumentNullException.ThrowIfNull(zona);
        var medianoche = hasta.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(medianoche, zona.GetUtcOffset(medianoche)).ToUniversalTime();
    }

    public static bool TocaAvisar(DateTimeOffset cierre, DateTimeOffset ahora, int horasDeAlerta) => ahora - cierre >= TimeSpan.FromHours(horasDeAlerta);

    public static bool Vencido(DateTimeOffset cierre, DateTimeOffset ahora) => ahora - cierre >= Plazo;
}

/// <summary>El aviso del plazo de la global de una sucursal. Solo lee; lo usan <c>GET /preparacion</c> y la tarea programada.</summary>
public sealed class AvisosDeGlobal(ComandosSql sql, IReloj reloj, IParametros parametros, IDocumentosParaIntegracion documentos)
{
    public const string Tarea = "fis.avisoDeGlobal";
    private const int Lote = 500;

    public async Task<IReadOnlyList<AvisoDeGlobalDto>> DeSucursalAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var periodicidad = (await parametros.ObtenerAsync(ParametrosDeFiscal.GlobalPeriodicidad, sucursalId, cancelacion)) is { EsCorrecto: true } pp ? pp.Valor.Valor : null;
        if (string.IsNullOrWhiteSpace(periodicidad) || !SeleccionDeGlobal.DescripcionEnCatalogo.ContainsKey(periodicidad))
        {
            return [];
        }

        var nombreDeZona = Utiles.Primero(await sql.ListarAsync(
            "SELECT zona_horaria FROM fis_sucursal WHERE empresa_id = @e AND sucursal_id = @s", l => l.GetString(0), cancelacion, ("@e", empresaId), ("@s", sucursalId)));
        if (nombreDeZona is null || ZonasHorarias.Buscar(nombreDeZona) is not { } zona)
        {
            return [];
        }

        var horas = (await parametros.ObtenerAsync(ParametrosDeFiscal.AlertaColaHoras, sucursalId, cancelacion)) is { EsCorrecto: true } ph
            && int.TryParse(ph.Valor.Valor, NumberStyles.None, CultureInfo.InvariantCulture, out var h) && h < PlazoDeLaGlobal.Plazo.TotalHours ? h : PlazoDeLaGlobal.HorasDeAlertaPorOmision;
        var ahora = reloj.Ahora;
        var hoy = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, zona).DateTime);
        var impuestos = await sql.ListarAsync(
            "SELECT impuesto_clave, tasa, impuesto_sat, tipo_factor FROM fis_impuesto WHERE empresa_id = @e",
            l => new ImpuestoCorrespondido(l.GetString(0), l.GetDecimal(1), l.GetString(2), l.GetString(3)), cancelacion, ("@e", empresaId));
        var avisos = new List<AvisoDeGlobalDto>();
        foreach (var (desde, hasta) in PlazoDeLaGlobal.UltimosCerrados(periodicidad, hoy))
        {
            var cierre = PlazoDeLaGlobal.Cierre(hasta, zona);
            if (!PlazoDeLaGlobal.TocaAvisar(cierre, ahora, horas))
            {
                continue;
            }

            // Con global viva solo falta lo que se retuvo por un empate; lo que llegó después es tardío (F5) y no tiene plazo de esta global.
            var vivas = await sql.ListarAsync(
                "SELECT parte, global_partes_retenidas FROM fis_comprobante WHERE empresa_id = @e AND global_viva_sucursal = @s AND periodo_desde = @desde AND periodo_hasta = @hasta",
                l => (Parte: l.GetInt32(0), Retenidas: Utiles.TextoONulo(l, 1)), cancelacion, ("@e", empresaId), ("@s", sucursalId), ("@desde", Utiles.Dia(desde)), ("@hasta", Utiles.Dia(hasta)));
            var retenidas = PartesRetenidas.Pendientes(vivas).SelectMany(r => r.Documentos).ToHashSet();
            if (vivas.Count > 0 && retenidas.Count == 0)
            {
                continue;
            }

            var ventas = await VentasAsync(empresaId, sucursalId, desde, hasta, cancelacion);
            if (ventas.Count == 0)
            {
                continue;
            }

            var seleccion = SeleccionDeGlobal.Seleccionar(ventas, await AmparadasAsync(empresaId, sucursalId, ventas, cancelacion), impuestos);

            // Cuentan las que entran y las que solo esperan una clave: esas también deben ir a la global.
            var sinClaves = seleccion.Excluidas.Where(x => x.Motivo == ErroresFiscales.CodigoClavesFaltantes).Select(x => x.DocumentoId).ToHashSet();
            var pendientes = seleccion.Incluidas.Select(v => v.Documento).Concat(ventas.Where(v => sinClaves.Contains(v.Documento.Id)))
                .Where(v => vivas.Count == 0 || retenidas.Contains(v.Documento.Id)).ToList();
            if (pendientes.Count == 0)
            {
                continue;
            }

            var vencido = PlazoDeLaGlobal.Vencido(cierre, ahora);
            var limite = cierre + PlazoDeLaGlobal.Plazo;
            var estado = vencido ? "pasó su plazo" : "está por pasar su plazo";
            var texto = string.Create(
                CultureInfo.InvariantCulture,
                $"La factura global del {desde:yyyy-MM-dd} al {hasta:yyyy-MM-dd} {estado} de 24 horas desde el cierre ({limite:yyyy-MM-dd HH:mm} UTC): {pendientes.Count} venta(s) sin comprobante.");
            avisos.Add(new AvisoDeGlobalDto(
                vencido ? PlazoDeLaGlobal.CodigoVencido : PlazoDeLaGlobal.CodigoPorVencer, texto, desde, hasta, limite, vencido, pendientes.Count, pendientes.Sum(v => v.Documento.Total)));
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
            foreach (var a in await DeSucursalAsync(empresa, sucursal, cancelacion))
            {
                textos.Add(string.Create(CultureInfo.InvariantCulture, $"{a.Codigo} {a.Desde:yyyy-MM-dd} {a.Documentos} {sucursal}"));
            }
        }

        return textos.Count == 0 ? "sin avisos" : string.Join("; ", textos);
    }

    private async Task<List<DocumentoParaIntegracion>> VentasAsync(Guid empresaId, Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var todas = new List<DocumentoParaIntegracion>();
        Guid? despues = null;
        while (true)
        {
            var lote = await documentos.PorFechaLocalAsync(empresaId, sucursalId, desde, hasta, despues, Lote, cancelacion);
            todas.AddRange(lote);
            if (lote.Count < Lote)
            {
                return todas;
            }

            despues = lote[^1].Documento.Id;
        }
    }

    private async Task<HashSet<Guid>> AmparadasAsync(Guid empresaId, Guid sucursalId, List<DocumentoParaIntegracion> ventas, CancellationToken cancelacion)
    {
        var amparadas = new HashSet<Guid>();
        foreach (var lote in ventas.Select(d => d.Documento.Id).Chunk(Lote))
        {
            var nombres = lote.Select((_, i) => "@d" + i.ToString(CultureInfo.InvariantCulture)).ToList();
            amparadas.UnionWith(await sql.ListarAsync(
                $"SELECT ampara_activo FROM fis_comprobante_documento WHERE empresa_id = @e AND sucursal_id = @s AND ampara_activo IN ({string.Join(", ", nombres)})",
                l => l.GetGuid(0), cancelacion, [("@e", empresaId), ("@s", sucursalId), .. lote.Select((d, i) => (nombres[i], (object?)d))]));
        }

        return amparadas;
    }
}

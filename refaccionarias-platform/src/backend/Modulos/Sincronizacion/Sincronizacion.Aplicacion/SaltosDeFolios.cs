using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Una propuesta de salto de folios y su firma, como se muestran en la sucursal.</summary>
public sealed record SaltoDeFoliosDto(
    Guid Id,
    string Estado,
    DateTimeOffset CreadoEn,
    long TotalFolios,
    IReadOnlyList<SaltoPendiente> Series,
    string? SolicitadoPor,
    string? FirmadoPor,
    DateTimeOffset? FirmadoEn,
    DateTimeOffset? UsadoEn,
    string? Operador);

/// <summary>La lista de saltos de folios de la sucursal.</summary>
public sealed record SaltosDeFoliosDto(IReadOnlyList<SaltoDeFoliosDto> Elementos);

/// <summary>
/// En la sucursal: ver los saltos de folios que propuso <c>aplicar-recuperacion</c> y firmarlos antes de que se hagan (SPEC-SYN-002 §8.9 punto 4, BR-CORE-004,
/// DEC-346 y DEC-348; IT-1324). La empresa y la sucursal salen de la sesión. Pide la firma quien tiene <c>syn.salto_folios.solicitar</c> y la da otra persona con
/// <c>syn.salto_folios.firmar</c>: quien solicita queda excluido aunque la empresa permita la autoautorización. Firmar no mueve ninguna serie: solo el comando salta.
/// </summary>
public sealed class SaltosDeFolios(IConexionOperacion operacion, IAutorizaciones autorizaciones, IUsuarios usuarios, IReloj reloj)
{
    /// <summary>Tipo de documento de la solicitud de autorización.</summary>
    public const string TipoDeDocumento = "syn.salto_folios";

    public const string AccionDeFirma = "salto_folios_firmado";

    public const int TopeDelMotivo = 300;

    /// <summary>Lo que cabe en una solicitud de autorización (CORE recorta lo demás).</summary>
    private const int TopeDeDetalles = 12;

    private const int TopeDeLaLista = 100;

    private const string Columnas = "id, estado, creado_en, total_folios, CAST(series AS CHAR), solicitante_id, autorizacion_id, firmado_en, usado_en, operador, enlace_id";

    private sealed record Fila(
        Guid Id, string Estado, DateTimeOffset CreadoEn, long TotalFolios, IReadOnlyList<SaltoPendiente> Series, Guid? SolicitanteId, Guid? AutorizacionId,
        DateTimeOffset? FirmadoEn, DateTimeOffset? UsadoEn, string? Operador, Guid EnlaceId);

    public async Task<SaltosDeFoliosDto> ListarAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var filas = await new ComandosSql(operacion).ListarAsync(
            $"SELECT {Columnas} FROM syn_salto_folios WHERE empresa_id = @e AND sucursal_id = @s ORDER BY creado_en DESC, id DESC LIMIT {TopeDeLaLista}",
            Mapa, cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return new SaltosDeFoliosDto(await ADtosAsync(filas, cancelacion));
    }

    /// <summary>
    /// Pide o consume la firma de la propuesta. Sin autorización aprobada CORE deja la solicitud y responde 428 (lanza <see cref="RequiereAutorizacionException"/>);
    /// con ella, la propuesta pasa a <c>firmado</c> en la misma transacción que la consume y escribe la bitácora.
    /// </summary>
    public async Task<Resultado<SaltoDeFoliosDto>> FirmarAsync(SesionActual sesion, Guid id, string? motivo, Guid? autorizacionId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var texto = motivo?.Trim();
        return await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var fila = await sql.PrimeroAsync(
                    $"SELECT {Columnas} FROM syn_salto_folios WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (fila is null)
                {
                    return Resultado.Fallo<SaltoDeFoliosDto>(ErroresSincronizacion.NoExiste("Salto de folios"));
                }

                if (fila.Estado != EstadosDeSaltoDeFolios.Pendiente)
                {
                    return Resultado.Fallo<SaltoDeFoliosDto>(ErroresSincronizacion.TransicionDeSaltoDeFolios(fila.Estado));
                }

                if (string.IsNullOrEmpty(texto) || texto.Length > TopeDelMotivo)
                {
                    return Resultado.Fallo<SaltoDeFoliosDto>(ErroresSincronizacion.MotivoDeSaltoDeFolios());
                }

                var exigida = await autorizaciones.ExigirAsync(
                    new PeticionDeAutorizacion(
                        PermisosDeSincronizacion.SaltoDeFoliosFirmar, TipoDeDocumento, fila.Id, fila.TotalFolios, UnidadDeValor.Cantidad, 0m, false, autorizacionId, texto,
                        "Salto de folios de la restauración", Detalles(fila.Series),
                        // DEC-346 P1: quien solicita no firma, y ningún parámetro lo permite.
                        Excluidos: [new ExclusionDeAutorizador(sesion.UsuarioId, false)]),
                    ct);
                if (!exigida.EsCorrecto)
                {
                    return Resultado.Fallo<SaltoDeFoliosDto>(exigida.Error!);
                }

                var ahora = reloj.Ahora;
                var firmadas = await sql.EjecutarAsync(
                    "UPDATE syn_salto_folios SET estado = @firmado, autorizacion_id = @a, solicitante_id = @u, firmado_en = @ahora, actualizado_en = @ahora, actualizado_por = @u, "
                    + "version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = @pendiente",
                    ct, ("@firmado", EstadosDeSaltoDeFolios.Firmado), ("@a", exigida.Valor), ("@u", sesion.UsuarioId), ("@ahora", ahora), ("@id", fila.Id),
                    ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@pendiente", EstadosDeSaltoDeFolios.Pendiente));
                if (firmadas != 1)
                {
                    return Resultado.Fallo<SaltoDeFoliosDto>(ErroresSincronizacion.TransicionDeSaltoDeFolios(fila.Estado));
                }

                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, fila.EnlaceId, AccionDeFirma,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeSaltoDeFolios.Pendiente }),
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                    {
                        ["estado"] = EstadosDeSaltoDeFolios.Firmado,
                        ["saltoId"] = fila.Id,
                        ["totalFolios"] = fila.TotalFolios,
                        ["series"] = fila.Series,
                        ["motivo"] = texto,
                    }),
                    null, null, exigida.Valor, ct, sesion.EmpresaId, sesion.SucursalId, ahora);

                var actual = fila with { Estado = EstadosDeSaltoDeFolios.Firmado, SolicitanteId = sesion.UsuarioId, AutorizacionId = exigida.Valor, FirmadoEn = ahora };
                return Resultado.Correcto((await ADtosAsync([actual], ct))[0]);
            },
            cancelacion);
    }

    private static List<DetalleDeAutorizacion> Detalles(IReadOnlyList<SaltoPendiente> series)
    {
        var caben = series.Count <= TopeDeDetalles ? series.Count : TopeDeDetalles - 1;
        var detalles = series.Take(caben)
            .Select(s => new DetalleDeAutorizacion(s.TipoDocumento, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"del {s.Desde} al {s.Hasta}")))
            .ToList();
        if (series.Count > caben)
        {
            detalles.Add(new DetalleDeAutorizacion("Otras series", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{series.Count - caben} series más")));
        }

        return detalles;
    }

    private async Task<List<SaltoDeFoliosDto>> ADtosAsync(IReadOnlyList<Fila> filas, CancellationToken cancelacion)
    {
        var nombres = await usuarios.ObtenerAsync(filas.Where(f => f.SolicitanteId is not null).Select(f => f.SolicitanteId!.Value).Distinct(), cancelacion);
        var resoluciones = await autorizaciones.ResolucionesAsync([.. filas.Where(f => f.AutorizacionId is not null).Select(f => f.AutorizacionId!.Value)], cancelacion);
        return
        [
            .. filas.Select(f => new SaltoDeFoliosDto(
                f.Id, f.Estado, f.CreadoEn, f.TotalFolios, f.Series,
                f.SolicitanteId is { } s ? nombres.GetValueOrDefault(s)?.Nombre : null,
                f.AutorizacionId is { } a ? resoluciones.GetValueOrDefault(a)?.AutorizadorNombre : null,
                f.FirmadoEn, f.UsadoEn, f.Operador)),
        ];
    }

    private static Fila Mapa(System.Data.Common.DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), ComandosSql.Fecha(l, 2), l.GetInt64(3), PropuestasDeSalto.LeerSeries(l.GetString(4)), l.IsDBNull(5) ? null : l.GetGuid(5),
        l.IsDBNull(6) ? null : l.GetGuid(6), ComandosSql.FechaONula(l, 7), ComandosSql.FechaONula(l, 8), ComandosSql.TextoONulo(l, 9), l.GetGuid(10));
}

/// <summary>Estados de <c>syn_salto_folios</c> (syn/0031).</summary>
internal static class EstadosDeSaltoDeFolios
{
    public const string Pendiente = "pendiente";
    public const string Firmado = "firmado";
    public const string Usado = "usado";
    public const string Sustituido = "sustituido";
}

/// <summary>La propuesta firmada que autoriza una corrida: sus series son exactamente lo que se puede saltar.</summary>
internal sealed record PropuestaFirmada(Guid Id, Guid AutorizacionId, IReadOnlyList<SaltoPendiente> Series);

/// <summary>
/// El lado del comando <c>aplicar-recuperacion</c>, que no tiene sesión: la empresa, la sucursal, el enlace y la época son los del enlace vigente. Todo corre dentro de
/// una transacción de la corrida y con su candado; solo la corrida inserta propuestas.
/// </summary>
internal static class PropuestasDeSalto
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<SaltoPendiente> LeerSeries(string json) => JsonSerializer.Deserialize<List<SaltoPendiente>>(json, OpcionesJson) ?? [];

    /// <summary>La firma de la época vigente, bloqueada hasta que termine la corrida. Una firma de otra época (venía en el respaldo) no autoriza nada.</summary>
    public static Task<PropuestaFirmada?> FirmadaAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, Guid enlaceId, int epoca, CancellationToken ct) =>
        sql.PrimeroAsync(
            "SELECT id, autorizacion_id, CAST(series AS CHAR) FROM syn_salto_folios "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND enlace_id = @en AND epoca = @epoca AND estado = @firmado FOR UPDATE",
            l => new PropuestaFirmada(l.GetGuid(0), l.GetGuid(1), LeerSeries(l.GetString(2))), ct,
            ("@e", empresaId), ("@s", sucursalId), ("@en", enlaceId), ("@epoca", epoca), ("@firmado", EstadosDeSaltoDeFolios.Firmado));

    /// <summary>La firma vale una vez: se gasta en la misma transacción que salta.</summary>
    public static async Task UsarAsync(ComandosSql sql, Guid id, ConfirmacionDeSalto confirmacion, DateTimeOffset ahora, CancellationToken ct)
    {
        var usadas = await sql.EjecutarAsync(
            "UPDATE syn_salto_folios SET estado = @usado, usado_en = @ahora, operador = @operador, motivo_operador = @motivo, actualizado_en = @ahora, version = version + 1 "
            + "WHERE id = @id AND estado = @firmado",
            ct, ("@usado", EstadosDeSaltoDeFolios.Usado), ("@ahora", ahora), ("@operador", confirmacion.Operador), ("@motivo", confirmacion.Motivo), ("@id", id),
            ("@firmado", EstadosDeSaltoDeFolios.Firmado));
        if (usadas != 1)
        {
            throw new InvalidOperationException("La firma del salto de folios ya no está disponible: la corrida se revierte.");
        }
    }

    /// <summary>
    /// Deja propuesto este salto. Si la propuesta abierta ya es la misma (enlace, época, series y rangos) no toca nada, ni su firma; si es otra, la marca sustituida y
    /// crea una pendiente. Devuelve si la propuesta que queda ya está firmada.
    /// </summary>
    public static async Task<bool> ProponerAsync(
        ComandosSql sql, Guid empresaId, Guid sucursalId, Guid enlaceId, int epoca, IReadOnlyList<SaltoPendiente> series, DateTimeOffset ahora, CancellationToken ct)
    {
        var abierta = await sql.PrimeroAsync(
            "SELECT id, estado, enlace_id, epoca, CAST(series AS CHAR) FROM syn_salto_folios WHERE empresa_id = @e AND sucursal_id = @s AND estado IN (@pendiente, @firmado) FOR UPDATE",
            l => new Abierta(l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetInt32(3), LeerSeries(l.GetString(4))), ct,
            ("@e", empresaId), ("@s", sucursalId), ("@pendiente", EstadosDeSaltoDeFolios.Pendiente), ("@firmado", EstadosDeSaltoDeFolios.Firmado));
        if (abierta is not null && abierta.EnlaceId == enlaceId && abierta.Epoca == epoca && abierta.Series.SequenceEqual(series))
        {
            return abierta.Estado == EstadosDeSaltoDeFolios.Firmado;
        }

        await CerrarAbiertasAsync(sql, empresaId, sucursalId, ahora, ct);
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_salto_folios (id, empresa_id, sucursal_id, enlace_id, epoca, series, total_folios, estado, creado_en, version) "
            + "VALUES (@id, @e, @s, @en, @epoca, @series, @total, @pendiente, @ahora, 1)",
            ct, ("@id", Guid.CreateVersion7()), ("@e", empresaId), ("@s", sucursalId), ("@en", enlaceId), ("@epoca", epoca),
            ("@series", JsonSerializer.Serialize(series, OpcionesJson)), ("@total", series.Sum(s => s.Hasta - s.Desde + 1)), ("@pendiente", EstadosDeSaltoDeFolios.Pendiente),
            ("@ahora", ahora));
        return false;
    }

    /// <summary>Lo abierto deja de esperar: lo reemplaza otro salto, o ya no hay ninguno que hacer.</summary>
    public static async Task CerrarAbiertasAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, DateTimeOffset ahora, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(
            "UPDATE syn_salto_folios SET estado = @sustituido, actualizado_en = @ahora, version = version + 1 WHERE empresa_id = @e AND sucursal_id = @s AND estado IN (@pendiente, @firmado)",
            ct, ("@sustituido", EstadosDeSaltoDeFolios.Sustituido), ("@ahora", ahora), ("@e", empresaId), ("@s", sucursalId),
            ("@pendiente", EstadosDeSaltoDeFolios.Pendiente), ("@firmado", EstadosDeSaltoDeFolios.Firmado));

    private sealed record Abierta(Guid Id, string Estado, Guid EnlaceId, int Epoca, IReadOnlyList<SaltoPendiente> Series);
}

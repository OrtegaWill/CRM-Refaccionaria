using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Lo que el central sabe de una PC de la sucursal (SPEC-SYN-005 §7 fila 2; ADR-016; IT-609 punto 1): identidad, sucursal, estado, la clave pública y la huella del equipo (IT-857; ADR-018),
/// que no son secretas. Nunca viajan <c>proteccion</c>, certificado, llave, PFX ni nada derivado (DEC-276), ni la descripción del equipo, la última actividad ni códigos o desafíos.
/// <c>Huella</c> es opcional y va al final: ausente o nula = sin huella (compatible hacia atrás y hacia delante, mismo tipo y versión del evento).
/// </summary>
public sealed record PcReplicada(
    Guid Id, Guid EmpresaId, Guid SucursalId, string Nombre, string Tipo, string Estado, string? ClavePublica, DateTimeOffset? ActivadaEn, int Version, byte[]? Huella = null)
{
    public static PcReplicada De(Dispositivo pc)
    {
        ArgumentNullException.ThrowIfNull(pc);
        return new(pc.Id, pc.EmpresaId, pc.SucursalId, pc.Nombre, pc.Tipo, Dispositivo.NombreDeEstado(pc.Estado), pc.ClavePublica, pc.ActivadaEn, pc.Version, pc.Huella);
    }
}

/// <summary>Cómo terminó guardar una PC en el central.</summary>
public enum GuardadoDePc
{
    /// <summary>Se escribió, o ya estaba igual o más nueva (idempotente por id y <c>version</c>).</summary>
    Aplicado,

    /// <summary>La sucursal aún no existe en el central: espera.</summary>
    FaltaSucursal,

    /// <summary>El id ya es de una PC de otra empresa o sucursal: va a revisión.</summary>
    OtraEmpresa,

    /// <summary>La huella no mide exactamente 32 bytes: no se escribe (MySQL rellena con ceros un <c>BINARY(32)</c> corto). Cubre aplicador, línea base y reenvío.</summary>
    HuellaInvalida,

    /// <summary>Otra PC no revocada del central ya tiene esa huella: va a revisión (IT-857).</summary>
    HuellaRepetida,
}

/// <summary>
/// PCs de la sucursal hacia el central (IT-609 punto 1). La sucursal publica <c>syn.pc.actualizada</c> en la misma transacción que activa, suspende, reactiva o
/// revoca una PC; el central la guarda en su propio <c>syn_dispositivo</c>, por id y <c>version</c> (un evento viejo o repetido no cambia nada). También publican registrar una PC, la orden <c>renombrarPc</c> (IT-692) y las órdenes
/// <c>suspenderPc</c>, <c>revocarPc</c> y <c>reactivarPc</c> (<c>OrdenSobrePc</c>).
/// </summary>
public static class PcsEnElCentral
{
    public const string TipoDeEvento = "syn.pc.actualizada";
    public const int VersionDelEvento = 1;
    public const string Referencia = "syn.pc";
    public const int LongitudDeHuella = 32;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Serializar(PcReplicada pc) => JsonSerializer.Serialize(pc, Json);

    public static PcReplicada? Leer(string datos) => JsonSerializer.Deserialize<PcReplicada>(datos, Json);

    /// <summary>Publica el estado de la PC en la transacción en curso. Llamar después de guardarla, con su <c>version</c> nueva.</summary>
    public static Task PublicarAsync(IEventos eventos, Dispositivo pc, DateTimeOffset ahora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(eventos);
        ArgumentNullException.ThrowIfNull(pc);
        return eventos.PublicarAsync(new EventoNuevo(pc.EmpresaId, pc.SucursalId, TipoDeEvento, VersionDelEvento, Serializar(PcReplicada.De(pc)), ahora), ct);
    }

    /// <summary>En el central: escribe la PC si es nueva o más reciente. Bloquea su fila (<c>FOR UPDATE</c>) para que dos aplicaciones no se pisen.</summary>
    public static async Task<GuardadoDePc> GuardarAsync(ComandosSql sql, ISucursales sucursales, PcReplicada pc, DateTimeOffset ahora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(sucursales);
        ArgumentNullException.ThrowIfNull(pc);
        if (pc.Huella is { Length: not LongitudDeHuella })
        {
            return GuardadoDePc.HuellaInvalida;
        }

        var actual = await sql.PrimeroAsync(
            "SELECT empresa_id, sucursal_id, version FROM syn_dispositivo WHERE id = @id FOR UPDATE",
            l => new { Empresa = l.GetGuid(0), Sucursal = l.GetGuid(1), Version = l.GetInt32(2) }, ct, ("@id", pc.Id));
        if (actual is not null)
        {
            if (actual.Empresa != pc.EmpresaId || actual.Sucursal != pc.SucursalId)
            {
                return GuardadoDePc.OtraEmpresa;
            }

            if (actual.Version >= pc.Version)
            {
                return GuardadoDePc.Aplicado;
            }

            if (await HuellaDeOtraAsync(sql, pc, ct))
            {
                return GuardadoDePc.HuellaRepetida;
            }

            try
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_dispositivo SET nombre = @n, tipo = @t, estado = @st, clave_publica = @k, huella = @h, activada_en = @a, actualizado_en = @ahora, version = @v "
                    + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, ("@n", pc.Nombre), ("@t", pc.Tipo), ("@st", pc.Estado), ("@k", pc.ClavePublica), ("@h", pc.Huella), ("@a", pc.ActivadaEn), ("@ahora", ahora), ("@v", pc.Version),
                    ("@id", pc.Id), ("@e", pc.EmpresaId), ("@s", pc.SucursalId));
            }
            catch (MySqlConnector.MySqlException ex) when (EsHuellaRepetida(ex))
            {
                return GuardadoDePc.HuellaRepetida;
            }

            return GuardadoDePc.Aplicado;
        }

        if (await sucursales.ConsultarAsync(pc.EmpresaId, pc.SucursalId, ct) is null)
        {
            return GuardadoDePc.FaltaSucursal;
        }

        if (await HuellaDeOtraAsync(sql, pc, ct))
        {
            return GuardadoDePc.HuellaRepetida;
        }

        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, huella, activada_en, creado_en, version) "
                + "VALUES (@id, @e, @s, @n, @t, @st, @k, @h, @a, @ahora, @v)",
                ct, ("@id", pc.Id), ("@e", pc.EmpresaId), ("@s", pc.SucursalId), ("@n", pc.Nombre), ("@t", pc.Tipo), ("@st", pc.Estado), ("@k", pc.ClavePublica),
                ("@h", pc.Huella), ("@a", pc.ActivadaEn), ("@ahora", ahora), ("@v", pc.Version));
        }
        catch (MySqlConnector.MySqlException ex) when (EsHuellaRepetida(ex))
        {
            return GuardadoDePc.HuellaRepetida;
        }

        return GuardadoDePc.Aplicado;
    }

    /// <summary>Una huella no revocada no se comparte entre PCs (ADR-018): la búsqueda previa evita el choque; la violación del índice único cubre la carrera.</summary>
    private static async Task<bool> HuellaDeOtraAsync(ComandosSql sql, PcReplicada pc, CancellationToken ct) =>
        pc.Huella is not null && pc.Estado != "revocada"
        && await sql.PrimeroAsync(
            "SELECT id FROM syn_dispositivo WHERE huella_vigente = @h AND id <> @id LIMIT 1", l => (object)l.GetGuid(0), ct, ("@h", pc.Huella), ("@id", pc.Id)) is not null;

    private static bool EsHuellaRepetida(MySqlConnector.MySqlException ex) =>
        ex.ErrorCode == MySqlConnector.MySqlErrorCode.DuplicateKeyEntry && ex.Message.Contains("uq_syn_dispositivo_huella_vigente", StringComparison.Ordinal);
}

/// <summary>Aplicador de <c>syn.pc.actualizada</c> en el central (SPEC-SYN-002 §8.3). Corre en la transacción que abre la aplicación, sin eco.</summary>
public sealed class AplicadorDePcs(IConexionOperacion operacion, ISucursales sucursales, IReloj reloj) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos { get; } = [PcsEnElCentral.TipoDeEvento];

    public IReadOnlyList<int> Versiones { get; } = [PcsEnElCentral.VersionDelEvento];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        return PcsEnElCentral.Leer(sobre.Datos) is { } pc ? [new ReferenciaDeEvento(PcsEnElCentral.Referencia, pc.Id)] : [];
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        PcReplicada? pc;
        try
        {
            pc = PcsEnElCentral.Leer(sobre.Datos);
        }
        catch (JsonException)
        {
            return ResultadoDeAplicacion.Error("syn.pc.cuerpo_no_valido");
        }

        if (pc is null || pc.Id == Guid.Empty || string.IsNullOrWhiteSpace(pc.Nombre) || string.IsNullOrWhiteSpace(pc.Estado) || pc.Version < 1)
        {
            return ResultadoDeAplicacion.Error("syn.pc.cuerpo_no_valido");
        }

        // La PC es de la sucursal que la envía (BR-CORE-001): el sobre ya se comparó con el enlace.
        if (pc.EmpresaId != sobre.EmpresaId || pc.SucursalId != sobre.SucursalId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(PcsEnElCentral.Referencia, pc.Id));
        }

        return await PcsEnElCentral.GuardarAsync(new ComandosSql(operacion), sucursales, pc, reloj.Ahora, cancelacion) switch
        {
            GuardadoDePc.FaltaSucursal => ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("core.sucursal", pc.SucursalId)),
            GuardadoDePc.OtraEmpresa => ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(PcsEnElCentral.Referencia, pc.Id)),
            GuardadoDePc.HuellaInvalida => ResultadoDeAplicacion.Error("syn.pc.cuerpo_no_valido"),
            GuardadoDePc.HuellaRepetida => ResultadoDeAplicacion.Error("syn.pc.huella_repetida"),
            _ => ResultadoDeAplicacion.Aplicado,
        };
    }
}

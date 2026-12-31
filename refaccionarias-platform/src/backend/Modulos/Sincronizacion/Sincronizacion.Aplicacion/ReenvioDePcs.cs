using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Cómo terminó una vuelta de <see cref="ReenviarPcs"/>.</summary>
public enum VueltaDeReenvio
{
    /// <summary>No hay enlace <c>enlazado</c>.</summary>
    SinEnlace,

    /// <summary>El central aún no tiene la línea base ni algún envío: reenviar anularía la línea base. Se intenta en otra vuelta.</summary>
    Pendiente,

    /// <summary>Este enlace ya reenvió sus PCs (<c>syn_enlace.pcs_reenviadas_en</c>).</summary>
    YaReenviadas,

    /// <summary>Se publicó un <c>syn.pc.actualizada</c> por cada PC no pendiente y quedó la marca.</summary>
    Reenviadas,
}

/// <summary>
/// Reenvío único de las PCs al central (IT-647; SPEC-SYN-002 §8.6; ADR-016). Una sucursal enlazada antes de IT-609 no mandó sus PCs y no las manda hasta
/// que cambian de estado, así que no puede usar la emergencia. Con el enlace <c>enlazado</c> y el central ya al tanto de la sucursal (<c>recibido_hasta &gt; 0</c>
/// o una línea base <c>aceptada</c>), publica una vez <c>syn.pc.actualizada</c> v1 por cada PC no <c>pendiente</c> de la sucursal del enlace, con su
/// <c>version</c> actual (no la sube: el central aplica por id y versión y no cambia lo que ya tiene, D2). Eventos, marca y bitácora van en UNA transacción:
/// fila del enlace <c>FOR UPDATE</c> → PCs → bitácora → contador de la bandeja (último). La llama <c>TareaDeEnvio</c> tras un latido correcto (D1).
/// </summary>
public sealed class ReenviarPcs(IConexionOperacion operacion, IEventos eventos, IReloj reloj)
{
    public const string AccionDeBitacora = "pcs_reenviadas";

    private sealed record Enlace(Guid Id, Guid EmpresaId, Guid SucursalId, int Epoca, string Estado, long RecibidoHasta, DateTimeOffset? ReenviadasEn);

    public async Task<VueltaDeReenvio> EjecutarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await VueltaAsync(ct)), cancelacion)).Valor;

    private async Task<VueltaDeReenvio> VueltaAsync(CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        var enlace = await sql.PrimeroAsync(
            "SELECT id, empresa_id, sucursal_id, epoca, estado, COALESCE(recibido_hasta, 0), pcs_reenviadas_en FROM syn_enlace WHERE vigente = 1 FOR UPDATE",
            l => new Enlace(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetInt32(3), l.GetString(4), l.GetInt64(5), ComandosSql.FechaONula(l, 6)), ct);
        if (enlace is not { Estado: "enlazado" })
        {
            return VueltaDeReenvio.SinEnlace;
        }

        if (enlace.ReenviadasEn is not null)
        {
            return VueltaDeReenvio.YaReenviadas;
        }

        // D3: con envíos previos (recibido_hasta > 0) o con la línea base aceptada DE LA ÉPOCA DEL ENLACE; antes no, porque un envío anularía la línea base.
        // Tras nueva-epoca, recibido_hasta vuelve a 0 y la línea base aceptada de una época anterior no cuenta.
        if (enlace.RecibidoHasta <= 0 && await sql.ContarAsync(
                "SELECT COUNT(*) FROM syn_linea_base WHERE empresa_id = @e AND sucursal_id = @s AND epoca = @ep AND estado = 'aceptada'",
                ct, ("@e", enlace.EmpresaId), ("@s", enlace.SucursalId), ("@ep", enlace.Epoca)) == 0)
        {
            return VueltaDeReenvio.Pendiente;
        }

        // BR-CORE-001: solo las PCs de la empresa y la sucursal del enlace; las pendientes no tienen clave ni llegan al central.
        var pcs = await sql.ListarAsync(
            "SELECT id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, version, huella FROM syn_dispositivo "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND estado <> 'pendiente' ORDER BY id",
            l => new PcReplicada(
                l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetString(5), ComandosSql.TextoONulo(l, 6), ComandosSql.FechaONula(l, 7), l.GetInt32(8), HuellaONula(l, 9)),
            ct, ("@e", enlace.EmpresaId), ("@s", enlace.SucursalId));

        var ahora = reloj.Ahora;
        foreach (var pc in pcs)
        {
            await eventos.PublicarAsync(
                new EventoNuevo(pc.EmpresaId, pc.SucursalId, PcsEnElCentral.TipoDeEvento, PcsEnElCentral.VersionDelEvento, PcsEnElCentral.Serializar(pc), ahora), ct);
        }

        _ = await sql.EjecutarAsync(
            "UPDATE syn_enlace SET pcs_reenviadas_en = @ahora, actualizado_en = @ahora WHERE id = @id AND pcs_reenviadas_en IS NULL", ct, ("@ahora", ahora), ("@id", enlace.Id));
        await EscritorDeBitacora.EscribirAsync(
            operacion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeBitacora, null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["pcs"] = pcs.Count }),
            null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);
        return VueltaDeReenvio.Reenviadas;
    }

    private static byte[]? HuellaONula(System.Data.Common.DbDataReader lector, int indice) => lector.IsDBNull(indice) ? null : (byte[])lector.GetValue(indice);
}

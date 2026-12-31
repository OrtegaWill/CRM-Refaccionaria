using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>
/// Cancelación por la cola (SPEC-FIS-001 §6.1 punto 13). Mismo patrón que el timbrado: <b>tomar</b> (transacción corta), <b>consultar el estado y, solo si no consta cancelado ni en proceso,
/// pedir la cancelación</b> sin transacción, y <b>anotar</b> en otra transacción corta. Pedir dos veces no cancela dos veces: antes de cada envío se consulta por folio fiscal.
/// El comprobante sigue vigente (<c>cancelacionEnProceso</c>) hasta el acuse; solo entonces libera el documento y, con motivo 01, el sustituto pasa a amparar la venta.
/// </summary>
public sealed partial class ProcesadorDeCola
{
    /// <summary>Motivo de la sustitución (S9): solo lo pone la cola cuando el sustituto ya está timbrado.</summary>
    public const string MotivoSustitucion = "01";

    /// <summary>Lo que anota <c>fis_cola.ultima_falla</c> mientras el receptor o el SAT no contestan.</summary>
    private const string EnProceso = "enProceso";

    /// <summary>
    /// Pide la cancelación de un comprobante <c>timbrado</c>: pasa a <c>cancelacionEnProceso</c>, entra a la cola <c>cancelar</c>, deja bitácora fiscal y publica
    /// <c>fis.comprobante.cancelacion_solicitada</c>, en la transacción de quien llama. Falso si el comprobante ya no estaba <c>timbrado</c> (otro proceso lo movió): no escribe nada.
    /// </summary>
    public async Task<bool> EncolarCancelacionAsync(
        Guid empresaId, Guid sucursalId, Guid comprobanteId, string motivo, string? sustitutoUuid, Guid? cancelacionId, string? observaciones, Guid? usuarioId, Guid? dispositivoId,
        DateTimeOffset ahora, CancellationToken ct)
    {
        var filas = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'cancelacionEnProceso', cancelacion_motivo = @m, cancelacion_sustituto_uuid = @su, cancelacion_id = @cid, cancelacion_solicitada_en = @ahora, " +
            "cancelacion_rechazo = NULL, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado = 'timbrado'",
            ct, ("@m", motivo), ("@su", sustitutoUuid), ("@cid", cancelacionId), ("@ahora", ahora), ("@u", usuarioId), ("@c", comprobanteId), ("@e", empresaId), ("@s", sucursalId));
        if (filas == 0)
        {
            return false;
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_cola (id, empresa_id, sucursal_id, operacion, comprobante_id, estado, intentos, proximo_en, creado_en, creado_por, dispositivo_id, version) " +
            "VALUES (@id, @e, @s, 'cancelar', @c, 'pendiente', 0, @ahora, @ahora, @u, @d, 1)",
            ct, ("@id", identificadores.Nuevo()), ("@e", empresaId), ("@s", sucursalId), ("@c", comprobanteId), ("@ahora", ahora), ("@u", usuarioId), ("@d", dispositivoId));
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, codigo, mensaje, referencia, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, 'cancelar', 'solicitada', @m, @msg, @ref, @ahora, @u, @d)",
            ct, ("@id", identificadores.Nuevo()), ("@e", empresaId), ("@s", sucursalId), ("@c", comprobanteId), ("@m", motivo), ("@msg", observaciones is null ? null : Recortar(observaciones, 500)),
            ("@ref", ReferenciaDeEnvio.De(comprobanteId).Valor), ("@ahora", ahora), ("@u", usuarioId), ("@d", dispositivoId));
        await EventoDeCancelacionAsync(empresaId, sucursalId, comprobanteId, EventosFiscales.CancelacionSolicitada, ahora, ct);
        return true;
    }

    /// <summary>
    /// En la transacción en que un sustituto queda <c>timbrado</c>: encola la cancelación del original con motivo 01 y el folio del sustituto (punto 13). Nunca antes (mutación 9).
    /// Si el original ya no está <c>timbrado</c>, nada se cancela y el sustituto pide atención.
    /// </summary>
    private async Task SustitutoTimbradoAsync(Entrada e, string uuid, DateTimeOffset ahora, CancellationToken ct)
    {
        var original = await sql.EscalarAsync(
            "SELECT sustituye_a_id FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        if (original is not Guid originalId)
        {
            return;
        }

        if (!await EncolarCancelacionAsync(e.EmpresaId, e.SucursalId, originalId, MotivoSustitucion, uuid, null, null, null, null, ahora, ct))
        {
            await AtencionAsync(e.EmpresaId, e.SucursalId, [e.ComprobanteId], "El original ya no estaba timbrado al timbrarse el sustituto: revise los dos comprobantes.", ahora, ct);
        }
    }

    /// <summary>Atiende la primera cancelación lista. Verdadero si atendió una.</summary>
    private async Task<bool> CancelarSiguienteAsync(DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var entrada = Utiles.Primero(await sql.ListarAsync(
            "SELECT c.id, c.empresa_id, c.sucursal_id, c.comprobante_id, c.ultima_falla FROM fis_cola c JOIN fis_emisor m ON m.empresa_id = c.empresa_id " +
            "WHERE c.operacion = 'cancelar' AND c.estado = 'pendiente' AND m.cola_detenida = 0 AND c.proximo_en <= @ahora ORDER BY c.secuencia LIMIT 1",
            l => Tuple.Create(new Entrada(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3)), Utiles.TextoONulo(l, 4)), cancelacion, ("@ahora", ahora)));
        if (entrada is null)
        {
            return false;
        }

        var (e, falla) = entrada;
        operacion.Auditoria.EmpresaId = e.EmpresaId;
        operacion.Auditoria.SucursalId = e.SucursalId;
        operacion.Auditoria.UsuarioId = null;
        operacion.Auditoria.DispositivoId = null;

        var c = Utiles.Primero(await sql.ListarAsync(
            "SELECT estado, CONVERT(uuid USING utf8mb4), emisor_rfc, receptor_rfc, total, ambiente, proveedor, cancelacion_motivo, CONVERT(cancelacion_sustituto_uuid USING utf8mb4), " +
            "cancelacion_solicitada_en, (SELECT COUNT(*) FROM fis_bitacora b WHERE b.comprobante_id = fis_comprobante.id AND b.empresa_id = fis_comprobante.empresa_id AND b.sucursal_id = fis_comprobante.sucursal_id " +
            "AND b.operacion = 'cancelar' AND b.resultado = 'solicitada') FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
            l => new ACancelar(l.GetString(0), Utiles.TextoONulo(l, 1), l.GetString(2), l.GetString(3), l.GetDecimal(4), l.GetString(5), l.GetString(6), Utiles.TextoONulo(l, 7),
                Utiles.TextoONulo(l, 8), Utiles.FechaONula(l, 9) ?? ahora, Math.Max(1, (int)l.GetInt64(10))),
            cancelacion, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId)));
        if (c is not { Estado: "cancelacionEnProceso", Uuid: not null, Motivo: not null })
        {
            // Otro proceso ya lo resolvió: la entrada se cierra sin llamar al proveedor.
            _ = await operacion.EjecutarAsync(ct => CerrarEntradaAsync(e, "sinEfecto", ahora, ct), cancelacion);
            return true;
        }

        var adaptador = proveedores.FirstOrDefault(p => string.Equals(p.Clave, c.Proveedor, StringComparison.Ordinal));
        if (adaptador is null)
        {
            _ = await operacion.EjecutarAsync(ct => DetenerColaAsync(e, ahora, "proveedor_no_disponible", "El proveedor del comprobante no está disponible en este servidor.", gastaIntento: false, ct), cancelacion);
            return true;
        }

        // 1. Tomar.
        var referencia = ReferenciaDeEnvio.De(e.ComprobanteId);
        var tomada = await operacion.EjecutarAsync(
            async ct =>
            {
                // IT-1208: el comprobante primero y después su entrada (el orden de anotar, descartar y verificar); sin esto la bitácora lo pedía con la entrada ya bloqueada.
                await BloquearComprobanteAsync(e, ct);
                var filas = await sql.EjecutarAsync(
                    "UPDATE fis_cola SET estado = 'enviando', enviado_en = @ahora, intentos = intentos + 1, actualizado_en = @ahora, version = version + 1 " +
                    "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'pendiente'",
                    ct, ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
                if (filas == 0)
                {
                    return Resultado.Fallo(new ErrorRegla("fis.cola.ya_tomada", "Otro proceso ya tomó la entrada."));
                }

                await BitacoraAsync(e, "cancelar", "enviando", c.Motivo, null, null, referencia, null, ahora, ct);
                return Resultado.Correcto();
            },
            cancelacion);
        if (!tomada.EsCorrecto)
        {
            return true;
        }

        // 2. Consultar y, si hace falta, pedir: sin transacción ni bloqueos.
        var protegido = new ProveedorProtegido(adaptador, TiempoMaximo);
        var reloj0 = Stopwatch.StartNew();
        var estado = await protegido.ConsultarEstadoAsync(new DatosDeConsulta(c.Uuid, c.EmisorRfc, c.ReceptorRfc, c.Total, c.Ambiente), cancelacion);
        var yaEstabaEnProceso = string.Equals(falla, EnProceso, StringComparison.Ordinal);
        ResultadoDeCancelacion resultado = estado switch
        {
            ResultadoDeEstado.Cancelado => new ResultadoDeCancelacion.Cancelado(ReadOnlyMemory<byte>.Empty),
            ResultadoDeEstado.CancelacionEnProceso => new ResultadoDeCancelacion.EnProceso(),
            ResultadoDeEstado.CancelacionRechazada or ResultadoDeEstado.Vigente when yaEstabaEnProceso =>
                new ResultadoDeCancelacion.Rechazada("receptor", "El receptor rechazó la cancelación o no procedió."),
            ResultadoDeEstado.NoSeSabe n => new ResultadoDeCancelacion.NoSeSabe(n.Motivo),
            ResultadoDeEstado.Vigente or ResultadoDeEstado.CancelacionRechazada or ResultadoDeEstado.NoEncontrado =>
                await protegido.CancelarAsync(new SolicitudDeCancelacion(c.Uuid, c.EmisorRfc, c.ReceptorRfc, c.Total, c.Motivo, c.SustitutoUuid, c.Ambiente, referencia, c.Numero), cancelacion),
            _ => new ResultadoDeCancelacion.NoSeSabe("Estado no reconocido."),
        };

        // El acuse, si consta cancelado y no llegó con la respuesta; tampoco con bloqueos.
        byte[]? acuse = resultado is ResultadoDeCancelacion.Cancelado k && !k.Acuse.IsEmpty ? k.Acuse.ToArray() : null;
        if (resultado is ResultadoDeCancelacion.Cancelado && acuse is null)
        {
            // La descarga no lleva referencia: la llave se toma de la empresa del comprobante (IT-592).
            using var empresa = Proveedores.CfdiExpress.EmpresaDeLaLlamada.Fijar(e.EmpresaId);
            if (await protegido.DescargarAsync(c.Uuid, TipoDeArchivo.Acuse, cancelacion) is ResultadoDeDescarga.Archivo archivo)
            {
                acuse = archivo.Bytes.ToArray();
            }
        }

        var duracion = (int)Math.Min(reloj0.ElapsedMilliseconds, int.MaxValue);

        // 3. Anotar.
        var despues = Utiles.Truncar(reloj.Ahora);
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                await AnotarCancelacionAsync(e, c, falla, resultado, acuse, duracion, despues, ct);
                return Resultado.Correcto();
            },
            cancelacion);
        return true;
    }

    private async Task AnotarCancelacionAsync(Entrada e, ACancelar c, string? falla, ResultadoDeCancelacion resultado, byte[]? acuse, int duracion, DateTimeOffset ahora, CancellationToken ct)
    {
        var referencia = ReferenciaDeEnvio.De(e.ComprobanteId);
        await BloquearComprobanteAsync(e, ct);
        switch (resultado)
        {
            case ResultadoDeCancelacion.Cancelado:
                await CanceladoAsync(e, c, acuse, duracion, referencia, ahora, ct);
                return;

            case ResultadoDeCancelacion.EnProceso:
                // Las primeras 24 horas se consulta cada hora; después, cada 6 (punto 13).
                var espera = ahora - c.SolicitadaEn < TimeSpan.FromHours(24) ? TimeSpan.FromHours(1) : TimeSpan.FromHours(6);
                await ColaDeCancelacionAsync(e, EnProceso, ahora + espera, ahora, ct);
                await BitacoraAsync(e, "cancelar", EnProceso, null, null, duracion, referencia, null, ahora, ct);

                // Un cancel_pending que no cambia pasa a atención a las fis.alerta_cola_horas (§6.7); se sigue consultando.
                var horas = ReglasDeAvisos.HorasDeCola(
                    await parametros.ObtenerAsync(ParametrosDeFiscal.AlertaColaHoras, e.SucursalId, ct) is { EsCorrecto: true } ph ? ph.Valor.Valor : null);
                if (CancelacionPendienteAtrasada(c.SolicitadaEn, ahora, horas))
                {
                    await AtencionAsync(e.EmpresaId, e.SucursalId, [e.ComprobanteId], string.Create(CultureInfo.InvariantCulture, $"La cancelación sigue pendiente después de {horas} horas: revísela con el proveedor."), ahora, ct);
                }

                return;

            case ResultadoDeCancelacion.Rechazada r:
                await NoProcedeAsync(e, c, Recortar(r.Codigo, 40), Recortar(r.Mensaje, 500), duracion, referencia, ahora, ct);
                return;

            case ResultadoDeCancelacion.NoCancelable n:
                await NoProcedeAsync(e, c, "noCancelable", Recortar("Tiene comprobantes relacionados vigentes: " + string.Join(", ", n.Relacionados), 500), duracion, referencia, ahora, ct);
                return;

            case ResultadoDeCancelacion.NoEnviado n:
                await EsperarCancelacionAsync(e, falla, "noEnviado", n.Motivo, duracion, referencia, ahora, ct);
                return;

            case ResultadoDeCancelacion.NoDisponible n:
                // 429 con Retry-After: no se intenta antes de ese plazo (SPEC-FIS-002 §6.7; mutación 12).
                await EsperarCancelacionAsync(e, falla, "noDisponible", n.Motivo, duracion, referencia, ahora, ct, n.ReintentarDespues);
                return;

            case ResultadoDeCancelacion.CuentaDetenida d:
                await DetenerColaAsync(e, ahora, "cuentaDetenida", Recortar(d.Motivo, 300), gastaIntento: false, ct);
                await BitacoraAsync(e, "cancelar", "cuentaDetenida", null, Recortar(d.Motivo, 500), duracion, referencia, null, ahora, ct);
                return;

            default:
                // NoSeSabe y lo que no se reconoce: se espera y, antes de reenviar, se vuelve a consultar el estado.
                var motivo = resultado is ResultadoDeCancelacion.NoSeSabe s ? s.Motivo : "Respuesta no reconocida.";
                await EsperarCancelacionAsync(e, falla, "noSeSabe", motivo, duracion, referencia, ahora, ct);
                return;
        }
    }

    /// <summary>Regla pura (§6.7): la cancelación en proceso pide atención al cumplirse las horas de alerta de la cola, no antes.</summary>
    public static bool CancelacionPendienteAtrasada(DateTimeOffset solicitadaEn, DateTimeOffset ahora, int horas) => ReglasDeAvisos.Atrasada(solicitadaEn, ahora, horas);

    private async Task CanceladoAsync(Entrada e, ACancelar c, byte[]? acuse, int duracion, ReferenciaDeEnvio referencia, DateTimeOffset ahora, CancellationToken ct)
    {
        var filas = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'cancelado', cancelado_en = @ahora, requiere_atencion = 0, atencion_motivo = NULL, actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado = 'cancelacionEnProceso'",
            ct, ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        if (filas == 0)
        {
            return;
        }

        // Libera el documento al acuse, no al pedirlo (mutación 9): primero el original deja de amparar y después el sustituto ampara, por la llave única de BR-FIS-002.
        _ = await sql.EjecutarAsync(
            "UPDATE fis_comprobante_documento SET activo = 0, actualizado_en = @ahora, version = version + 1 WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND activo = 1",
            ct, ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        if (string.Equals(c.Motivo, MotivoSustitucion, StringComparison.Ordinal))
        {
            var sustituto = await sql.EscalarAsync(
                "SELECT id FROM fis_comprobante WHERE sustituye_a_id = @c AND empresa_id = @e AND sucursal_id = @s AND estado IN ('timbrado', 'cancelacionEnProceso') AND uuid = @uuid",
                ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId), ("@uuid", c.SustitutoUuid));
            // Vigente aunque su propia cancelación esté en proceso: tras el acuse del original ningún documento queda con papel 'sustituye' activo.
            if (sustituto is Guid sid)
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE fis_comprobante_documento SET papel = 'ampara', actualizado_en = @ahora, version = version + 1 " +
                    "WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND papel = 'sustituye' AND activo = 1",
                    ct, ("@ahora", ahora), ("@c", sid), ("@e", e.EmpresaId), ("@s", e.SucursalId));
                _ = await sql.EjecutarAsync(
                    "UPDATE fis_comprobante SET requiere_atencion = 0, atencion_motivo = NULL, actualizado_en = @ahora, version = version + 1 WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
                    ct, ("@ahora", ahora), ("@c", sid), ("@e", e.EmpresaId), ("@s", e.SucursalId));
            }
        }

        if (acuse is not null)
        {
            var numero = await sql.ContarAsync(
                "SELECT COUNT(*) FROM fis_comprobante_xml WHERE comprobante_id = @c AND tipo = 'acuse' AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId)) + 1;
            _ = await XmlAsync(e, "acuse", (int)numero, acuse, SHA256.HashData(acuse), ahora, ct);
        }

        await CerrarEntradaAsync(e, "cancelado", ahora, ct);
        await BitacoraAsync(e, "cancelar", "cancelado", c.Motivo, null, duracion, referencia, null, ahora, ct);
        await EventoDeCancelacionAsync(e.EmpresaId, e.SucursalId, e.ComprobanteId, EventosFiscales.Cancelado, ahora, ct);
    }

    /// <summary>El receptor la rechazó o el proveedor dice que no procede: vuelve a <c>timbrado</c> con el motivo visible y se puede pedir otra vez.</summary>
    private async Task NoProcedeAsync(Entrada e, ACancelar c, string codigo, string mensaje, int duracion, ReferenciaDeEnvio referencia, DateTimeOffset ahora, CancellationToken ct)
    {
        var filas = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'timbrado', cancelacion_rechazo = @m, requiere_atencion = 0, atencion_motivo = NULL, actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado = 'cancelacionEnProceso'",
            ct, ("@m", mensaje), ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        if (filas == 0)
        {
            return;
        }

        if (string.Equals(c.Motivo, MotivoSustitucion, StringComparison.Ordinal))
        {
            // Dos vigentes por la misma venta (S9, pregunta 3): los dos piden atención; se vuelve a pedir o se cancela el sustituto con 02.
            var sustituto = await sql.EscalarAsync(
                "SELECT id FROM fis_comprobante WHERE sustituye_a_id = @c AND empresa_id = @e AND sucursal_id = @s AND estado = 'timbrado'",
                ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
            List<Guid> ambos = sustituto is Guid sid ? [e.ComprobanteId, sid] : [e.ComprobanteId];
            await AtencionAsync(
                e.EmpresaId, e.SucursalId, ambos,
                "La cancelación del original no procedió: hay dos facturas vigentes de la misma venta. Vuelva a pedirla o cancele el sustituto con motivo 02.", ahora, ct);
        }

        await CerrarEntradaAsync(e, codigo, ahora, ct);
        await BitacoraAsync(e, "cancelar", "rechazada", codigo, mensaje, duracion, referencia, null, ahora, ct);
        await EventoDeCancelacionAsync(e.EmpresaId, e.SucursalId, e.ComprobanteId, EventosFiscales.CancelacionRechazada, ahora, ct);
    }

    private async Task EsperarCancelacionAsync(
        Entrada e, string? fallaPrevia, string falla, string motivo, int duracion, ReferenciaDeEnvio referencia, DateTimeOffset ahora, CancellationToken ct, TimeSpan? reintentarDespues = null)
    {
        var intentos = Convert.ToInt32(await sql.EscalarAsync("SELECT intentos FROM fis_cola WHERE id = @id", ct, ("@id", e.Id)), CultureInfo.InvariantCulture);
        var espera = EsperasDeLaCola.Siguiente(intentos, (Random.Shared.NextDouble() * 2) - 1, reintentarDespues);

        // Si ya estaba en proceso, lo sigue estando: una consulta fallida no vuelve a pedir la cancelación.
        var queda = string.Equals(fallaPrevia, EnProceso, StringComparison.Ordinal) ? EnProceso : falla;
        await ColaDeCancelacionAsync(e, queda, ahora + espera, ahora, ct);
        await BitacoraAsync(e, "cancelar", falla, null, Recortar(motivo, 500), duracion, referencia, null, ahora, ct);
    }

    private Task<int> ColaDeCancelacionAsync(Entrada e, string falla, DateTimeOffset proximo, DateTimeOffset ahora, CancellationToken ct) =>
        sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = 'pendiente', ultima_falla = @f, proximo_en = @p, actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'enviando'",
            ct, ("@f", falla), ("@p", proximo), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));

    private async Task<Resultado> CerrarEntradaAsync(Entrada e, string falla, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = 'terminada', ultima_falla = @f, actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado <> 'terminada'",
            ct, ("@f", Recortar(falla, 40)), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        return Resultado.Correcto();
    }

    private async Task AtencionAsync(Guid empresaId, Guid sucursalId, IReadOnlyList<Guid> comprobantes, string motivo, DateTimeOffset ahora, CancellationToken ct)
    {
        foreach (var id in comprobantes)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE fis_comprobante SET requiere_atencion = 1, atencion_motivo = @m, actualizado_en = @ahora, version = version + 1 WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@m", Recortar(motivo, 300)), ("@ahora", ahora), ("@c", id), ("@e", empresaId), ("@s", sucursalId));
        }
    }

    private async Task EventoDeCancelacionAsync(Guid empresaId, Guid sucursalId, Guid comprobanteId, string tipo, DateTimeOffset ahora, CancellationToken ct)
    {
        var f = Utiles.Primero(await sql.ListarAsync(
            "SELECT estado, CONVERT(uuid USING utf8mb4), cancelacion_motivo, CONVERT(cancelacion_sustituto_uuid USING utf8mb4), cancelacion_rechazo, version FROM fis_comprobante " +
            "WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
            l => new { estado = l.GetString(0), uuid = Utiles.TextoONulo(l, 1), motivo = Utiles.TextoONulo(l, 2), sustitutoUuid = Utiles.TextoONulo(l, 3), rechazo = Utiles.TextoONulo(l, 4), version = l.GetInt32(5) },
            ct, ("@c", comprobanteId), ("@e", empresaId), ("@s", sucursalId)))!;
        var cuerpo = await Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.ConFilasAsync(
            sql, empresaId, sucursalId, comprobanteId, tipo,
            JsonSerializer.Serialize(new { comprobanteId, f.estado, f.uuid, cancelacion = new { f.motivo, f.sustitutoUuid, f.rechazo }, f.version }, OpcionesEvento), ct);
        _ = await eventos.PublicarAsync(new EventoNuevo(empresaId, sucursalId, tipo, EventosFiscales.Version, cuerpo, ahora), ct);
    }

    private sealed record ACancelar(
        string Estado, string? Uuid, string EmisorRfc, string ReceptorRfc, decimal Total, string Ambiente, string Proveedor, string? Motivo, string? SustitutoUuid, DateTimeOffset SolicitadaEn, int Numero);
}

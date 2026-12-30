using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>Cómo terminó una vuelta: si hay que seguir con la siguiente entrada ahora mismo.</summary>
public enum VueltaDeCola
{
    /// <summary>No hay nada listo para enviar.</summary>
    Nada,

    /// <summary>Se atendió una entrada; puede seguir la siguiente.</summary>
    Siguiente,

    /// <summary><c>NoEnviado</c>, cuenta detenida o proveedor ausente: no se intenta la siguiente en esta vuelta.</summary>
    Detener,
}

/// <summary>
/// Procesador de la cola de timbrado (SPEC-FIS-001 §6.1 punto 8). Sin sesión: llena el contexto de auditoría con empresa y sucursal. Por sucursal y por <c>secuencia</c>, en tres pasos:
/// <b>tomar</b> (transacción corta que deja constancia de que se va a enviar), <b>enviar</b> sin transacción por <see cref="ProveedorProtegido"/> y <b>anotar</b> en otra transacción corta.
/// El adaptador se elige por <c>fis_comprobante.proveedor</c>, nunca por la configuración de hoy (mutación 5). La recuperación (corte, búsqueda por referencia y nuevo armado) está en
/// <c>ProcesadorDeCola.Recuperacion.cs</c>.
/// </summary>
public sealed partial class ProcesadorDeCola(
    IConexionOperacion operacion,
    ComandosSql sql,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IEventos eventos,
    IEnumerable<IProveedorTimbrado> proveedores,
    AdministrarCertificados certificados,
    ArranqueDeLaCola arranque,
    IParametros parametros)
{
    private static readonly JsonSerializerOptions OpcionesEvento = new(JsonSerializerDefaults.Web);

    /// <summary>Tiempo máximo de cada llamada al proveedor; las pruebas lo acortan.</summary>
    public TimeSpan TiempoMaximo { get; set; } = ProveedorProtegido.TiempoMaximoPorOmision;

    /// <summary>Atiende la primera entrada lista de la cola. El orden es por sucursal y <c>secuencia</c>: una entrada que espera su reintento detiene a las que siguen.</summary>
    public async Task<VueltaDeCola> ProcesarSiguienteAsync(CancellationToken cancelacion)
    {
        var ahora = Utiles.Truncar(reloj.Ahora);

        // Recuperación primero: cortes, revisión al arrancar y una entrada por confirmar.
        await CortesAsync(ahora, cancelacion);
        await RevisarAlArrancarAsync(ahora, cancelacion);
        if (await ResolverPorConfirmarAsync(ahora, cancelacion))
        {
            return VueltaDeCola.Siguiente;
        }

        // Cancelaciones (punto 13): no dependen del orden del timbrado ni lo detienen.
        if (await CancelarSiguienteAsync(ahora, cancelacion))
        {
            return VueltaDeCola.Siguiente;
        }

        // La cabeza de cada sucursal (la pendiente más antigua por secuencia) de las empresas con la cola en marcha; se envía la primera cuyo turno ya llegó.
        var cabeza = Utiles.Primero(await sql.ListarAsync(
            "SELECT c.id, c.empresa_id, c.sucursal_id, c.comprobante_id FROM fis_cola c JOIN fis_emisor m ON m.empresa_id = c.empresa_id " +
            "WHERE c.operacion = 'timbrar' AND c.estado = 'pendiente' AND m.cola_detenida = 0 AND c.proximo_en <= @ahora " +
            "AND NOT EXISTS (SELECT 1 FROM fis_cola a WHERE a.sucursal_id = c.sucursal_id AND a.operacion = 'timbrar' AND a.estado = 'pendiente' AND a.secuencia < c.secuencia) " +
            "ORDER BY c.secuencia LIMIT 1",
            l => new Entrada(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3)), cancelacion, ("@ahora", ahora)));
        if (cabeza is null)
        {
            return VueltaDeCola.Nada;
        }

        operacion.Auditoria.EmpresaId = cabeza.EmpresaId;
        operacion.Auditoria.SucursalId = cabeza.SucursalId;
        operacion.Auditoria.UsuarioId = null;
        operacion.Auditoria.DispositivoId = null;

        var envio = await EnvioAsync(cabeza, cancelacion);
        if (envio is null)
        {
            return VueltaDeCola.Detener;
        }

        var adaptador = proveedores.FirstOrDefault(p => string.Equals(p.Clave, envio.Proveedor, StringComparison.Ordinal));
        if (adaptador is null)
        {
            // Sin el adaptador con que se armó no se envía a otro (mutación 5): se detiene la cola de la empresa con su causa.
            _ = await operacion.EjecutarAsync(ct => DetenerColaAsync(cabeza, ahora, "proveedor_no_disponible", "El proveedor del comprobante no está disponible en este servidor.", gastaIntento: false, ct), cancelacion);
            return VueltaDeCola.Detener;
        }

        // A las 70 horas los mismos bytes ya no sirven: se vuelve a armar solo si consta que no se timbró; si no, pasa a por confirmar para buscarlo (punto 8, paso 3). Con id del proveedor no
        // aplica: el adaptador solo consulta el recurso, nunca hace POST (SPEC-FIS-002 §6.2.1 paso 2).
        if (envio.ProveedorDocumentoId is null && ReglasDeRecuperacion.VencidoParaLosMismosBytes(envio.Fecha, envio.Zona, ahora))
        {
            if (!await ConstaQueNoSeEnvioAsync(cabeza, envio.Sha256, cancelacion))
            {
                _ = await operacion.EjecutarAsync(ct => AporConfirmarAsync(cabeza, "vencido", "Pasaron 70 horas y hay un envío cuyo resultado no consta.", ahora, cambiaComprobante: true, atencion: false, ct), cancelacion);
                return VueltaDeCola.Siguiente;
            }

            var rearmado = await operacion.EjecutarAsync(ct => RearmarAsync(cabeza, "vencido", ahora, ct), cancelacion);
            if (!rearmado.EsCorrecto)
            {
                return VueltaDeCola.Siguiente;
            }

            envio = await EnvioAsync(cabeza, cancelacion);
            if (envio is null)
            {
                return VueltaDeCola.Detener;
            }
        }

        // 1. Tomar: primero consta que se va a enviar (mutación 2).
        var referencia = ReferenciaDeEnvio.De(cabeza.ComprobanteId);
        DateTimeOffset? primerEnvio = null;
        // Si MySQL elige la toma como víctima de un interbloqueo con el descarte (1213) o agota la espera (1205), se repite solo la toma, en una transacción nueva (IT-1129).
        var tomada = await ReintentoDeOperacion.EjecutarAsync(
            operacion,
            "fis.cola.tomar",
            (_, ct) => operacion.EjecutarAsync(
                async ct2 =>
                {
                    var r = await TomarAsync(cabeza, referencia, envio.Sha256, ahora, ct2);
                    primerEnvio = r.PrimerEnvio;
                    return r.Resultado;
                },
                ct),
            puedeRepetirse: null,
            cancelacion);
        if (!tomada.EsCorrecto)
        {
            return VueltaDeCola.Siguiente;
        }

        // 2. Enviar, sin transacción ni bloqueos. La clave es la referencia y el armado; el id del proveedor y la hora del primer envío van como datos opacos (SPEC-FIS-002 §6.2, T-H5).
        var solicitud = SolicitudDeTimbrado.Crear(referencia, envio.Xml, envio.Ambiente) with
        {
            ArmadoNumero = envio.ArmadoNumero,
            ProveedorDocumentoId = envio.ProveedorDocumentoId,
            ClavePrimerEnvioEn = primerEnvio,
        };
        var reloj0 = Stopwatch.StartNew();
        var resultado = await new ProveedorProtegido(adaptador, TiempoMaximo).TimbrarAsync(solicitud, cancelacion);
        var duracion = (int)Math.Min(reloj0.ElapsedMilliseconds, int.MaxValue);

        // 3. Anotar.
        var despues = Utiles.Truncar(reloj.Ahora);
        var vuelta = VueltaDeCola.Siguiente;
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                vuelta = await AnotarAsync(cabeza, referencia, envio, adaptador.Capacidades, resultado, duracion, despues, ct);
                return Resultado.Correcto();
            },
            cancelacion);
        return vuelta;
    }

    /// <summary>Deja constancia del envío y, si es el primero con la clave vigente, su hora (<c>clave_primer_envio_en</c>, SPEC-FIS-002 §6.2.1). Devuelve la que había antes.</summary>
    private async Task<(Resultado Resultado, DateTimeOffset? PrimerEnvio)> TomarAsync(Entrada e, ReferenciaDeEnvio referencia, byte[] sha, DateTimeOffset ahora, CancellationToken ct)
    {
        // IT-1208: primero el comprobante y después su entrada, como anotar, descartar, verificar y cancelar. Con la entrada primero, la bitácora (llave foránea al comprobante) lo pedía
        // con la entrada ya bloqueada y se cruzaba con el descarte (1213).
        await BloquearComprobanteAsync(e, ct);
        var previo = Utiles.Primero(await sql.ListarAsync(
            "SELECT clave_primer_envio_en FROM fis_cola WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'pendiente' FOR UPDATE",
            l => new PrimerEnvio(l.IsDBNull(0) ? null : Utiles.Fecha(l, 0)), ct, ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId)));
        if (previo is null)
        {
            return (Resultado.Fallo(new ErrorRegla("fis.cola.ya_tomada", "Otro proceso ya tomó la entrada.")), null);
        }

        var filas = await sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = 'enviando', enviado_en = @ahora, intentos = intentos + 1, no_existe_veces = 0, no_existe_desde = NULL, " +
            "clave_primer_envio_en = COALESCE(clave_primer_envio_en, @ahora), actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'pendiente'",
            ct, ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        if (filas == 0)
        {
            return (Resultado.Fallo(new ErrorRegla("fis.cola.ya_tomada", "Otro proceso ya tomó la entrada.")), null);
        }

        await BitacoraAsync(e, "enviar", "enviando", null, null, null, referencia, sha, ahora, ct);
        return (Resultado.Correcto(), previo.En);
    }

    private async Task<VueltaDeCola> AnotarAsync(
        Entrada e, ReferenciaDeEnvio referencia, Envio envio, CapacidadesDeProveedor capacidades, ResultadoDeTimbrado resultado, int duracion, DateTimeOffset ahora, CancellationToken ct)
    {
        await BloquearComprobanteAsync(e, ct);

        // El id del proveedor se guarda en cuanto llega, en la misma transacción que el resultado (SPEC-FIS-002 §6.2.1 paso 1).
        await GuardarIdDelProveedorAsync(e, resultado.ProveedorDocumentoId, ahora, ct);
        switch (resultado)
        {
            case ResultadoDeTimbrado.Timbrado t:
                await RecibidoAsync(e, referencia, envio, t.Xml, "timbrado", duracion, ahora, null, ct);
                return VueltaDeCola.Siguiente;

            case ResultadoDeTimbrado.YaTimbrado { Xml: { } xml }:
                await RecibidoAsync(e, referencia, envio, xml, "yaTimbrado", duracion, ahora, null, ct);
                return VueltaDeCola.Siguiente;

            case ResultadoDeTimbrado.YaTimbrado:
                // Sin XML: queda por confirmar hasta obtenerlo por búsqueda o descarga (recuperación).
                await PorConfirmarAsync(e, "yaTimbrado", "El proveedor dice que ya lo certificó y no devolvió el XML.", referencia, envio.Sha256, duracion, ahora, atencion: null, ct);
                return VueltaDeCola.Siguiente;

            case ResultadoDeTimbrado.Rechazado r when r.Categoria == CategoriaDeRechazo.Certificado:
                await DetenerColaAsync(e, ahora, "certificado", Recortar("Rechazo por certificado: " + r.Codigo + " " + r.Mensaje, 300), gastaIntento: true, ct);
                await BitacoraAsync(e, "enviar", "rechazado", r.Codigo, Recortar(r.Mensaje, 500), duracion, referencia, envio.Sha256, ahora, ct);
                return VueltaDeCola.Detener;

            case ResultadoDeTimbrado.Rechazado r when r.Categoria == CategoriaDeRechazo.Fecha:
                // D-07 (SPEC-FIS-002 §6.8): se vuelve a fechar una sola vez y solo si no hubo un envío incierto; gastada esa vez, libera el documento solo si el proveedor declara
                // definitivos sus rechazos. Si no, atención: la venta sigue amparada y se resuelve con POST /comprobantes/{id}/resolver.
                var yaSeVolvioAFechar = await sql.ContarAsync(
                    "SELECT COUNT(*) FROM fis_bitacora WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND operacion = 'rearmar' AND resultado = 'rechazoFecha'",
                    ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId)) > 0;
                var envios = await ConteoDeEnviosAsync(e, envio.Sha256, ct);
                switch (ReglasDeRecuperacion.TrasRechazoPorFecha(yaSeVolvioAFechar, capacidades.RechazoDefinitivo, ReglasDeRecuperacion.HuboEnvioIncierto(envios.Tomas, envios.SinSalir + envios.Rechazados, envios.Total)))
                {
                    case DecisionTrasRechazoPorFecha.VolverAFechar:
                        await BitacoraAsync(e, "enviar", "rechazado", r.Codigo, Recortar(r.Mensaje, 500), duracion, referencia, envio.Sha256, ahora, ct);
                        _ = await RearmarAsync(e, "rechazoFecha", ahora, ct);
                        return VueltaDeCola.Siguiente;

                    case DecisionTrasRechazoPorFecha.RechazarYLiberar:
                        await RechazarAsync(e, r, referencia, duracion, ahora, ct);
                        return VueltaDeCola.Siguiente;

                    case DecisionTrasRechazoPorFecha.AtencionPorEnvioIncierto:
                        await RechazoConAtencionAsync(e, r, ReglasDeRecuperacion.MotivoFechaTrasEnvioIncierto, referencia, envio.Sha256, duracion, ahora, ct);
                        return VueltaDeCola.Siguiente;

                    default:
                        await RechazoConAtencionAsync(e, r, ReglasDeRecuperacion.MotivoFechaSinRechazoDefinitivo, referencia, envio.Sha256, duracion, ahora, ct);
                        return VueltaDeCola.Siguiente;
                }

            case ResultadoDeTimbrado.Rechazado r:
                await RechazarAsync(e, r, referencia, duracion, ahora, ct);
                return VueltaDeCola.Siguiente;

            case ResultadoDeTimbrado.NoEnviado n:
                await EsperarAsync(e, "noEnviado", n.Motivo, referencia, envio.Sha256, duracion, ahora, ct);
                return VueltaDeCola.Detener;

            case ResultadoDeTimbrado.NoDisponible n:
                // 429 con Retry-After: no se intenta antes de ese plazo (SPEC-FIS-002 §6.3; mutación 12).
                await EsperarAsync(e, "noDisponible", n.Motivo, referencia, envio.Sha256, duracion, ahora, ct, n.ReintentarDespues);
                return VueltaDeCola.Detener;

            case ResultadoDeTimbrado.CuentaDetenida d:
                // Nunca pasa a rechazado (mutación 7): la cola de la empresa se detiene y el comprobante sigue pendiente sin gastar el intento.
                await DetenerColaAsync(e, ahora, "cuentaDetenida", Recortar(d.Motivo, 300), gastaIntento: false, ct);
                await BitacoraAsync(e, "enviar", "cuentaDetenida", null, Recortar(d.Motivo, 500), duracion, referencia, envio.Sha256, ahora, ct);
                return VueltaDeCola.Detener;

            default:
                // NoSeSabe y todo lo que no se reconoce: por confirmar, nunca como no enviado (mutación 3).
                // Con atención (clave vencida sin confirmar, posible duplicado, reuso de clave): no se reintenta solo (SPEC-FIS-002 §6.2.1 y §6.3).
                var motivo = resultado is ResultadoDeTimbrado.NoSeSabe s ? s.Motivo : "Respuesta no reconocida.";
                var atencion = resultado is ResultadoDeTimbrado.NoSeSabe { RequiereAtencion: true } ? motivo : null;
                await PorConfirmarAsync(e, "noSeSabe", motivo, referencia, envio.Sha256, duracion, ahora, atencion, ct);
                return VueltaDeCola.Siguiente;
        }
    }

    private async Task RecibidoAsync(Entrada e, ReferenciaDeEnvio referencia, Envio envio, ReadOnlyMemory<byte> recibido, string resultado, int duracion, DateTimeOffset ahora, string? uuidEsperado, CancellationToken ct)
    {
        var bytes = recibido.ToArray();
        var sha = SHA256.HashData(bytes);
        // Si sella el proveedor se envió una solicitud (JSON), no un XML sellado: no hay sello nuestro que comparar y se cotejan los datos del comprobante aquí, en todos los caminos
        // (también la resolución manual, donde el adaptador solo descarga; revisión fiscal de IT-592).
        var timbre = VerificacionDeTimbrado.Verificar(bytes, envio.EsSolicitud ? null : VerificacionDeTimbrado.SelloDe(envio.Xml), out var motivo);
        if (timbre is not null && envio.EsSolicitud && await GuardadoAsync(e, ct) is var guardado && !VerificacionDeTimbrado.Coincide(bytes, guardado, out motivo))
        {
            timbre = null;
        }

        if (timbre is not null && uuidEsperado is not null && !string.Equals(timbre.Uuid, uuidEsperado, StringComparison.OrdinalIgnoreCase))
        {
            // Resolución manual: el XML descargado es nuestro, pero no trae el folio fiscal capturado.
            timbre = null;
            motivo = "El folio fiscal del XML descargado no es el capturado.";
        }

        if (timbre is null)
        {
            // No es nuestro: se guarda aparte, queda por confirmar con atención y no se reintenta solo (mutación 6).
            var numero = await sql.ContarAsync(
                "SELECT COUNT(*) FROM fis_comprobante_xml WHERE comprobante_id = @c AND tipo = 'noReconocido' AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId)) + 1;
            await XmlAsync(e, "noReconocido", (int)numero, bytes, sha, ahora, ct);
            await PorConfirmarAsync(e, "noReconocido", motivo, referencia, envio.Sha256, duracion, ahora, atencion: motivo, ct);
            return;
        }

        var filas = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'timbrado', uuid = @uuid, timbrado_en = @ahora, certificado_sat = @sat, requiere_atencion = 0, atencion_motivo = NULL, actualizado_en = @ahora, " +
            "version = version + 1 WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'porConfirmar') AND uuid IS NULL",
            ct, ("@uuid", timbre.Uuid), ("@ahora", ahora), ("@sat", timbre.CertificadoSat), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        if (filas == 0)
        {
            // Otro proceso ya lo movió: se relee y no se insiste (punto 4).
            return;
        }

        await XmlAsync(e, "timbrado", 1, bytes, sha, ahora, ct);
        await ColaAsync(e, "terminada", null, null, ahora, ct);
        await BitacoraAsync(e, "enviar", resultado, null, null, duracion, referencia, sha, ahora, ct);
        await EventoAsync(e, EventosFiscales.Timbrado, "timbrado", timbre.Uuid, ahora, ct);

        // Un sustituto timbrado pide, en esta misma transacción, la cancelación del original (punto 13).
        await SustitutoTimbradoAsync(e, timbre.Uuid, ahora, ct);

        // Una petición lograda adelanta a las que esperaban la red.
        _ = await sql.EjecutarAsync(
            "UPDATE fis_cola SET proximo_en = @ahora, actualizado_en = @ahora, version = version + 1 WHERE empresa_id = @e AND sucursal_id = @s AND operacion = 'timbrar' AND estado = 'pendiente' " +
            "AND proximo_en > @ahora AND ultima_falla IN ('noEnviado', 'noDisponible')",
            ct, ("@ahora", ahora), ("@e", e.EmpresaId), ("@s", e.SucursalId));
    }

    private async Task RechazarAsync(Entrada e, ResultadoDeTimbrado.Rechazado r, ReferenciaDeEnvio referencia, int duracion, DateTimeOffset ahora, CancellationToken ct)
    {
        var filas = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'rechazado', rechazo_codigo = @cod, rechazo_mensaje = @msg, actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'porConfirmar')",
            ct, ("@cod", Recortar(r.Codigo, 40)), ("@msg", Recortar(r.Mensaje, 500)), ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        if (filas == 0)
        {
            return;
        }

        // Libera el documento en la misma transacción (BR-FIS-002: la llave se sostiene por activo).
        _ = await sql.EjecutarAsync(
            "UPDATE fis_comprobante_documento SET activo = 0, actualizado_en = @ahora, version = version + 1 WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND activo = 1",
            ct, ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        await ColaAsync(e, "terminada", "rechazado", null, ahora, ct);
        await BitacoraAsync(e, "enviar", "rechazado", r.Codigo, Recortar(r.Mensaje, 500), duracion, referencia, null, ahora, ct);
        await EventoAsync(e, EventosFiscales.Rechazado, "rechazado", null, ahora, ct);
    }

    private async Task EsperarAsync(
        Entrada e, string falla, string motivo, ReferenciaDeEnvio referencia, byte[]? sha, int duracion, DateTimeOffset ahora, CancellationToken ct, TimeSpan? reintentarDespues = null)
    {
        var intentos = Convert.ToInt32(await sql.EscalarAsync("SELECT intentos FROM fis_cola WHERE id = @id", ct, ("@id", e.Id)), System.Globalization.CultureInfo.InvariantCulture);
        var espera = EsperasDeLaCola.Siguiente(intentos, (Random.Shared.NextDouble() * 2) - 1, reintentarDespues);

        // En la bitácora cuenta como «no disponible» (consta que no salió); en la cola se anota aparte para que otra petición lograda no la adelante.
        await ColaAsync(e, "pendiente", reintentarDespues is null ? falla : FallaConPlazoDelProveedor, ahora + espera, ahora, ct);
        await BitacoraAsync(e, "enviar", falla, null, Recortar(motivo, 500), duracion, referencia, sha, ahora, ct);
    }

    /// <summary><c>fis_cola.ultima_falla</c> de un <c>NoDisponible</c> con <c>Retry-After</c>.</summary>
    internal const string FallaConPlazoDelProveedor = "limiteDePeticiones";

    private async Task GuardarIdDelProveedorAsync(Entrada e, string? proveedorDocumentoId, DateTimeOffset ahora, CancellationToken ct)
    {
        // El largo real del id es pendiente de dato (SPEC-FIS-002 §4): uno que no cabe no se recorta; sin id, el adaptador sigue con la clave o la búsqueda.
        if (string.IsNullOrEmpty(proveedorDocumentoId) || proveedorDocumentoId.Length > LargoDelIdDelProveedor)
        {
            return;
        }

        _ = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET proveedor_documento_id = @pid, actualizado_en = @ahora WHERE id = @c AND empresa_id = @e AND sucursal_id = @s " +
            "AND (proveedor_documento_id IS NULL OR proveedor_documento_id <> @pid)",
            ct, ("@pid", proveedorDocumentoId), ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
    }

    /// <summary>Largo de <c>fis_comprobante.proveedor_documento_id</c> (<c>fis/0007</c>).</summary>
    internal const int LargoDelIdDelProveedor = 64;

    /// <summary>Rechazo por fecha que no libera (D-07): queda en la bitácora como rechazo y el comprobante por confirmar con atención; no se reintenta solo.</summary>
    private async Task RechazoConAtencionAsync(Entrada e, ResultadoDeTimbrado.Rechazado r, string atencion, ReferenciaDeEnvio referencia, byte[] sha, int duracion, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'porConfirmar', requiere_atencion = 1, atencion_motivo = @a, actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'porConfirmar')",
            ct, ("@a", Recortar(atencion, 300)), ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        await ColaAsync(e, "porConfirmar", "rechazoFecha", null, ahora, ct);
        await BitacoraAsync(e, "enviar", "rechazado", r.Codigo, Recortar(r.Mensaje, 500), duracion, referencia, sha, ahora, ct);
    }

    private async Task PorConfirmarAsync(Entrada e, string resultado, string motivo, ReferenciaDeEnvio referencia, byte[]? sha, int duracion, DateTimeOffset ahora, string? atencion, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'porConfirmar', requiere_atencion = IF(@a IS NULL, requiere_atencion, 1), atencion_motivo = COALESCE(@a, atencion_motivo), actualizado_en = @ahora, " +
            "version = version + 1 WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'porConfirmar')",
            ct, ("@a", atencion is null ? null : Recortar(atencion, 300)), ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        await ColaAsync(e, "porConfirmar", resultado, null, ahora, ct);
        await BitacoraAsync(e, "enviar", resultado, null, Recortar(motivo, 500), duracion, referencia, sha, ahora, ct);
    }

    private async Task<Resultado> DetenerColaAsync(Entrada e, DateTimeOffset ahora, string falla, string motivo, bool gastaIntento, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "UPDATE fis_emisor SET cola_detenida = 1, cola_motivo = @m, actualizado_en = @ahora, version = version + 1 WHERE empresa_id = @e",
            ct, ("@m", motivo), ("@ahora", ahora), ("@e", e.EmpresaId));
        _ = await sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = 'pendiente', ultima_falla = @f, intentos = IF(@gasta, intentos, GREATEST(intentos - 1, 0)), actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'enviando')",
            ct, ("@f", falla), ("@gasta", gastaIntento), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        return Resultado.Correcto();
    }

    /// <summary>
    /// Todo lo que anota la cola bloquea primero el comprobante y después su entrada: el mismo orden que descartar y verificar. Sin esto, la bitácora (llave foránea) pediría el comprobante con la
    /// entrada ya bloqueada. Si es un sustituto, antes se bloquea su original: el mismo orden que cancelar, porque al timbrarse el sustituto la cola escribe también el original.
    /// </summary>
    private async Task BloquearComprobanteAsync(Entrada e, CancellationToken ct)
    {
        // Sin bloquear: a quién sustituye un comprobante no cambia después de creado.
        if (await sql.EscalarAsync(
                "SELECT sustituye_a_id FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId)) is Guid originalId)
        {
            await BloquearFilaAsync(e, originalId, ct);
        }

        await BloquearFilaAsync(e, e.ComprobanteId, ct);
    }

    private Task<object?> BloquearFilaAsync(Entrada e, Guid comprobanteId, CancellationToken ct) =>
        sql.EscalarAsync("SELECT id FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", ct, ("@c", comprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));

    private Task<int> ColaAsync(Entrada e, string estado, string? falla, DateTimeOffset? proximo, DateTimeOffset ahora, CancellationToken ct) =>
        sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = @estado, ultima_falla = COALESCE(@f, ultima_falla), proximo_en = COALESCE(@p, proximo_en), actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado IN ('enviando', 'porConfirmar')",
            ct, ("@estado", estado), ("@f", falla), ("@p", proximo), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));

    private Task<int> XmlAsync(Entrada e, string tipo, int numero, byte[] bytes, byte[] sha, DateTimeOffset ahora, CancellationToken ct) =>
        sql.EjecutarAsync(
            "INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en) VALUES (@id, @e, @s, @c, @t, @n, @x, @sha, @ahora)",
            ct, ("@id", identificadores.Nuevo()), ("@e", e.EmpresaId), ("@s", e.SucursalId), ("@c", e.ComprobanteId), ("@t", tipo), ("@n", numero), ("@x", bytes), ("@sha", sha), ("@ahora", ahora));

    private Task<int> BitacoraAsync(
        Entrada e, string operacionFiscal, string resultado, string? codigo, string? mensaje, int? duracion, ReferenciaDeEnvio referencia, byte[]? sha, DateTimeOffset ahora, CancellationToken ct) =>
        sql.EjecutarAsync(
            "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, codigo, mensaje, duracion_ms, referencia, xml_sha256, creado_en) " +
            "VALUES (@id, @e, @s, @c, @op, @res, @cod, @msg, @dur, @ref, @sha, @ahora)",
            ct, ("@id", identificadores.Nuevo()), ("@e", e.EmpresaId), ("@s", e.SucursalId), ("@c", e.ComprobanteId), ("@op", operacionFiscal), ("@res", resultado),
            ("@cod", codigo is null ? null : Recortar(codigo, 40)), ("@msg", mensaje), ("@dur", duracion), ("@ref", referencia.Valor), ("@sha", sha), ("@ahora", ahora));

    private async Task EventoAsync(Entrada e, string tipo, string estado, string? uuid, DateTimeOffset ahora, CancellationToken ct)
    {
        var version = Convert.ToInt32(
            await sql.EscalarAsync("SELECT version FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId)),
            System.Globalization.CultureInfo.InvariantCulture);
        var cuerpo = await Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.ConFilasAsync(
            sql, e.EmpresaId, e.SucursalId, e.ComprobanteId, tipo, JsonSerializer.Serialize(new { comprobanteId = e.ComprobanteId, estado, uuid, version }, OpcionesEvento), ct);
        _ = await eventos.PublicarAsync(new EventoNuevo(e.EmpresaId, e.SucursalId, tipo, EventosFiscales.Version, cuerpo, ahora), ct);
    }

    private static string Recortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..maximo];

    private sealed record Entrada(Guid Id, Guid EmpresaId, Guid SucursalId, Guid ComprobanteId);

    /// <summary>Serie, folio, RFC del receptor y total guardados del comprobante (tabla propia) y la tolerancia del total, para cotejar lo que selló el proveedor.</summary>
    private async Task<ComprobanteBuscado> GuardadoAsync(Entrada e, CancellationToken ct)
    {
        var guardado = (await sql.ListarAsync(
            "SELECT serie, folio, receptor_rfc, total FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
            l => new ComprobanteBuscado(l.GetString(0), l.GetString(1), l.GetString(2), l.GetDecimal(3)),
            ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId))).Single();
        return guardado with { ToleranciaEnCentavos = await ComprobanteGuardadoEnSql.ToleranciaAsync(parametros, e.SucursalId, ct) };
    }

    private sealed record Envio(string Proveedor, string Ambiente, byte[] Xml, byte[] Sha256, DateTime Fecha, string Zona, int ArmadoNumero, string? ProveedorDocumentoId, bool EsSolicitud = false);

    private sealed record PrimerEnvio(DateTimeOffset? En);
}

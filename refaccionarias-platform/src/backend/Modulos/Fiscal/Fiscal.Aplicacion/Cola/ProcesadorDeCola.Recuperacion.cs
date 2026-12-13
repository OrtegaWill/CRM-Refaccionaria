using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Fiscal.Aplicacion.Comprobantes;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Dominio.Xml;

namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>
/// Recuperación de la cola (SPEC-FIS-001 §6.1 punto 8): un <c>enviando</c> con más de dos veces el tiempo máximo pasa a <c>porConfirmar</c> (corte); al arrancar, lo pendiente de antes se busca por
/// referencia antes de enviarse; lo <c>porConfirmar</c> se busca y, si no aparece, se reenvían los mismos bytes al mismo proveedor; a las 70 horas se vuelve a armar (fecha y sello nuevos, mismo
/// folio interno) solo si consta que no se timbró; sin esa prueba, atención para ese comprobante, no para la cola.
/// </summary>
public sealed partial class ProcesadorDeCola
{
    private async Task<Envio?> EnvioAsync(Entrada e, CancellationToken ct) =>
        Utiles.Primero(await sql.ListarAsync(
            "SELECT c.proveedor, c.ambiente, x.contenido, x.sha256, c.fecha, c.zona_horaria, c.armado_numero, c.proveedor_documento_id, x.tipo FROM fis_comprobante c " +
            "JOIN fis_comprobante_xml x ON x.comprobante_id = c.id AND x.tipo IN ('sellado', 'solicitud') " +
            "WHERE c.id = @c AND c.empresa_id = @e AND c.sucursal_id = @s ORDER BY x.numero DESC LIMIT 1",
            l => new Envio(l.GetString(0), l.GetString(1), Utiles.Bytes(l, 2), Utiles.Bytes(l, 3), l.GetDateTime(4), l.GetString(5), l.GetInt32(6), l.IsDBNull(7) ? null : l.GetString(7), l.GetString(8) == "solicitud"),
            ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId)));

    private static T? PrimeraFila<T>(IReadOnlyList<T> filas) where T : struct => filas.Count > 0 ? filas[0] : null;

    private void Auditar(Entrada e)
    {
        operacion.Auditoria.EmpresaId = e.EmpresaId;
        operacion.Auditoria.SucursalId = e.SucursalId;
        operacion.Auditoria.UsuarioId = null;
        operacion.Auditoria.DispositivoId = null;
    }

    /// <summary>El proceso murió entre tomar y anotar: pasa a por confirmar.</summary>
    private async Task CortesAsync(DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var limite = ahora - (TiempoMaximo * 2);
        var cortadas = await sql.ListarAsync(
            "SELECT id, empresa_id, sucursal_id, comprobante_id FROM fis_cola WHERE operacion = 'timbrar' AND estado = 'enviando' AND enviado_en < @limite ORDER BY secuencia LIMIT 50",
            l => new Entrada(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3)), cancelacion, ("@limite", limite));
        foreach (var e in cortadas)
        {
            Auditar(e);
            _ = await operacion.EjecutarAsync(ct => AporConfirmarAsync(e, "corte", "El envío no se anotó: el proceso se detuvo entre enviar y anotar.", ahora, cambiaComprobante: true, atencion: false, ct), cancelacion);
        }
    }

    /// <summary>Una vez por arranque: lo pendiente de antes del arranque se busca antes de enviarse, si su proveedor busca por referencia.</summary>
    private async Task RevisarAlArrancarAsync(DateTimeOffset ahora, CancellationToken cancelacion)
    {
        if (!arranque.TomarRevision())
        {
            return;
        }

        var previas = await sql.ListarAsync(
            "SELECT q.id, q.empresa_id, q.sucursal_id, q.comprobante_id, c.proveedor FROM fis_cola q JOIN fis_comprobante c ON c.id = q.comprobante_id " +
            "WHERE q.operacion = 'timbrar' AND q.estado = 'pendiente' AND q.creado_en < @arranque ORDER BY q.secuencia",
            l => (Entrada: new Entrada(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3)), Proveedor: l.GetString(4)), cancelacion, ("@arranque", arranque.Instante));
        foreach (var (e, proveedor) in previas)
        {
            if (proveedores.FirstOrDefault(p => string.Equals(p.Clave, proveedor, StringComparison.Ordinal)) is not { Capacidades.ConsultaPorReferencia: true })
            {
                continue;
            }

            Auditar(e);
            _ = await operacion.EjecutarAsync(ct => AporConfirmarAsync(e, "arranque", "Pendiente de antes del arranque: se busca por referencia antes de enviarse.", ahora, cambiaComprobante: false, atencion: false, ct), cancelacion);
        }
    }

    /// <summary>Resuelve una entrada por confirmar sin timbrar dos veces. Falso si no había ninguna lista.</summary>
    private async Task<bool> ResolverPorConfirmarAsync(DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var fila = PrimeraFila(await sql.ListarAsync(
            "SELECT q.id, q.empresa_id, q.sucursal_id, q.comprobante_id, q.no_existe_veces, q.no_existe_desde, q.intentos FROM fis_cola q " +
            "JOIN fis_emisor m ON m.empresa_id = q.empresa_id JOIN fis_comprobante c ON c.id = q.comprobante_id " +
            "WHERE q.operacion = 'timbrar' AND q.estado = 'porConfirmar' AND m.cola_detenida = 0 AND c.requiere_atencion = 0 AND q.proximo_en <= @ahora ORDER BY q.secuencia LIMIT 1",
            l => (Entrada: new Entrada(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3)), Veces: l.GetInt32(4), Desde: l.IsDBNull(5) ? (DateTimeOffset?)null : Utiles.Fecha(l, 5), Intentos: l.GetInt32(6)),
            cancelacion, ("@ahora", ahora)));
        if (fila is not { } f)
        {
            return false;
        }

        var e = f.Entrada;
        Auditar(e);
        var envio = await EnvioAsync(e, cancelacion);
        if (envio is null)
        {
            return false;
        }

        var adaptador = proveedores.FirstOrDefault(p => string.Equals(p.Clave, envio.Proveedor, StringComparison.Ordinal));
        if (adaptador is null)
        {
            _ = await operacion.EjecutarAsync(ct => DetenerColaAsync(e, ahora, "proveedor_no_disponible", "El proveedor del comprobante no está disponible en este servidor.", gastaIntento: false, ct), cancelacion);
            return true;
        }

        // 1. Buscar por referencia, sin transacción.
        var referencia = ReferenciaDeEnvio.De(e.ComprobanteId);
        var busqueda = await new ProveedorProtegido(adaptador, TiempoMaximo).BuscarAsync(referencia, cancelacion);
        var despues = Utiles.Truncar(reloj.Ahora);
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                await AnotarBusquedaAsync(e, f.Veces, f.Desde, f.Intentos, envio, referencia, busqueda, despues, ct);
                return Resultado.Correcto();
            },
            cancelacion);
        return true;
    }

    private async Task AnotarBusquedaAsync(
        Entrada e, int veces, DateTimeOffset? desde, int intentos, Envio envio, ReferenciaDeEnvio referencia, ResultadoDeBusqueda busqueda, DateTimeOffset ahora, CancellationToken ct)
    {
        await BloquearComprobanteAsync(e, ct);
        switch (busqueda)
        {
            case ResultadoDeBusqueda.Encontrado encontrado:
                // Se verifica igual que una respuesta de timbrado: si no es nuestro sello, atención (mutación 6).
                await RecibidoAsync(e, referencia, envio, encontrado.Xml, "encontrado", 0, ahora, null, ct);
                return;

            case ResultadoDeBusqueda.NoExiste:
                (veces, var primera) = ReglasDeRecuperacion.TrasNoExiste(veces, desde, ahora);
                desde = primera;
                _ = await sql.EjecutarAsync(
                    "UPDATE fis_cola SET no_existe_veces = @v, no_existe_desde = @d, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'porConfirmar'",
                    ct, ("@v", veces), ("@d", desde), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
                await BitacoraAsync(e, "buscar", "noExiste", null, null, null, referencia, envio.Sha256, ahora, ct);
                break;

            case ResultadoDeBusqueda.NoAdmitido:
                await BitacoraAsync(e, "buscar", "noAdmitido", null, null, null, referencia, envio.Sha256, ahora, ct);
                break;

            default:
                // No se sabe: reinicia la cuenta de «no existe» y espera, sin reenviar.
                var motivo = busqueda is ResultadoDeBusqueda.NoSeSabe s ? s.Motivo : "Respuesta no reconocida.";
                _ = await sql.EjecutarAsync(
                    "UPDATE fis_cola SET no_existe_veces = 0, no_existe_desde = NULL, proximo_en = @p, actualizado_en = @ahora, version = version + 1 " +
                    "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'porConfirmar'",
                    ct, ("@p", ahora + EsperasDeLaCola.Siguiente(Math.Max(intentos, 1), (Random.Shared.NextDouble() * 2) - 1)), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
                await BitacoraAsync(e, "buscar", "noSeSabe", null, Recortar(motivo, 500), null, referencia, envio.Sha256, ahora, ct);
                return;
        }

        // 2. Con id del proveedor no hay reenvío sino consulta del recurso (SPEC-FIS-002 §6.2.1 paso 2), a cualquier hora y con espera creciente (202 que tarda, needsReconciliation).
        if (envio.ProveedorDocumentoId is not null)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE fis_cola SET estado = 'pendiente', proximo_en = @p, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'porConfirmar'",
                ct, ("@p", ahora + EsperasDeLaCola.Siguiente(Math.Max(intentos, 1), (Random.Shared.NextDouble() * 2) - 1)), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
            return;
        }

        // 3. No aparece: antes de las 70 horas se reenvían los mismos bytes al mismo proveedor (si ya estaba, contesta «ya timbrado»). El primer reenvío va de inmediato; los siguientes, con
        // espera creciente (409 en proceso, 500 o 503, búsqueda cortada: SPEC-FIS-002 §6.2.1 y §6.3), para no insistir en cada vuelta.
        if (!ReglasDeRecuperacion.VencidoParaLosMismosBytes(envio.Fecha, envio.Zona, ahora))
        {
            var proximo = intentos <= 1 ? ahora : ahora + EsperasDeLaCola.Siguiente(intentos - 1, (Random.Shared.NextDouble() * 2) - 1);
            _ = await sql.EjecutarAsync(
                "UPDATE fis_cola SET estado = 'pendiente', proximo_en = @p, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'porConfirmar'",
                ct, ("@p", proximo), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
            return;
        }

        // 4. Vencido: se vuelve a armar solo si consta que no se timbró.
        if (await ConstaQueNoSeEnvioAsync(e, envio.Sha256, ct) || ReglasDeRecuperacion.ConstaPorBusqueda(veces))
        {
            _ = await RearmarAsync(e, "vencido", ahora, ct);
            return;
        }

        if (busqueda is ResultadoDeBusqueda.NoExiste && desde is { } d)
        {
            // Falta la segunda búsqueda, 10 minutos después de la primera.
            _ = await sql.EjecutarAsync(
                "UPDATE fis_cola SET proximo_en = @p, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'porConfirmar'",
                ct, ("@p", d + ReglasDeRecuperacion.EntreBusquedas), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
            return;
        }

        // 5. Sin prueba: atención para este comprobante; la cola sigue.
        _ = await AporConfirmarAsync(e, "sinPrueba", "Pasaron 70 horas y no consta que no se timbró: el proveedor no busca por referencia y hubo un envío incierto.", ahora, cambiaComprobante: true, atencion: true, ct);
    }

    /// <summary>Todos los envíos del XML vigente terminaron sin salir (o no hubo envíos).</summary>
    private async Task<bool> ConstaQueNoSeEnvioAsync(Entrada e, byte[] sha, CancellationToken ct)
    {
        var c = await ConteoDeEnviosAsync(e, sha, ct);

        // Cada envío deja dos renglones (la toma y su resultado). Si hay resultados de otra clase o un envío sin resultado, no consta.
        return ReglasDeRecuperacion.ConstaQueNoSeEnvio(c.Tomas, c.SinSalir) && c.Total == c.Tomas + c.SinSalir;
    }

    /// <summary>Renglones <c>enviar</c> de la bitácora con esa huella: todos, los que prueban que no salió y las tomas.</summary>
    /// <summary>
    /// Renglones <c>enviar</c> de la bitácora con esa huella: todos, los que prueban que no salió, las tomas y los rechazos (el proveedor dice que esa solicitud no se timbró, R2). Dos armados
    /// hechos en el mismo segundo dan los mismos bytes y comparten huella; sus rechazos no son envíos inciertos.
    /// </summary>
    private async Task<(long Total, long SinSalir, long Tomas, long Rechazados)> ConteoDeEnviosAsync(Entrada e, byte[] sha, CancellationToken ct)
    {
        var cuenta = PrimeraFila(await sql.ListarAsync(
            "SELECT COUNT(*), COALESCE(SUM(resultado IN (@n1, @n2)), 0), COALESCE(SUM(resultado = 'enviando'), 0), COALESCE(SUM(resultado = 'rechazado'), 0) FROM fis_bitacora " +
            "WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND operacion = 'enviar' AND xml_sha256 = @sha",
            l => (Total: l.GetInt64(0), SinSalir: Numero(l, 1), Tomas: Numero(l, 2), Rechazados: Numero(l, 3)),
            ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId), ("@sha", sha), ("@n1", ReglasDeRecuperacion.SinSalir[0]), ("@n2", ReglasDeRecuperacion.SinSalir[1])));
        return cuenta ?? (0, 0, 0, 0);
    }

    private static long Numero(System.Data.Common.DbDataReader l, int i) => Convert.ToInt64(l.GetValue(i), System.Globalization.CultureInfo.InvariantCulture);

    private async Task<Resultado> AporConfirmarAsync(Entrada e, string falla, string motivo, DateTimeOffset ahora, bool cambiaComprobante, bool atencion, CancellationToken ct)
    {
        await BloquearComprobanteAsync(e, ct);
        var filas = await sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = 'porConfirmar', ultima_falla = @f, proximo_en = @ahora, actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'enviando', 'porConfirmar')" + (falla == "corte" ? " AND estado = 'enviando'" : string.Empty),
            ct, ("@f", falla), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        if (filas == 0)
        {
            return Resultado.Correcto();
        }

        if (cambiaComprobante)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE fis_comprobante SET estado = 'porConfirmar', requiere_atencion = IF(@a, 1, requiere_atencion), atencion_motivo = IF(@a, @m, atencion_motivo), actualizado_en = @ahora, " +
                "version = version + 1 WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'porConfirmar')",
                ct, ("@a", atencion), ("@m", Recortar(motivo, 300)), ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        }

        await BitacoraAsync(e, "recuperar", falla, null, Recortar(motivo, 500), null, ReferenciaDeEnvio.De(e.ComprobanteId), null, ahora, ct);
        return Resultado.Correcto();
    }

    /// <summary>
    /// Vuelve a armar con fecha y sello nuevos y el mismo folio interno: parte del último XML sellado (nada más cambia), guarda el XML <c>sellado</c> siguiente, suma <c>armado_numero</c> y
    /// regresa la entrada a pendiente. Solo se llama cuando consta que no se timbró. Sin certificado activo o si no se puede sellar, atención.
    /// </summary>
    private async Task<Resultado> RearmarAsync(Entrada e, string motivo, DateTimeOffset ahora, CancellationToken ct)
    {
        var actual = PrimeraFila(await sql.ListarAsync(
            "SELECT c.zona_horaria, x.numero, x.contenido, x.tipo FROM fis_comprobante c JOIN fis_comprobante_xml x ON x.comprobante_id = c.id AND x.tipo IN ('sellado', 'solicitud') " +
            "WHERE c.id = @c AND c.empresa_id = @e AND c.sucursal_id = @s AND c.estado IN ('pendiente', 'porConfirmar') ORDER BY x.numero DESC LIMIT 1 FOR UPDATE",
            l => (Zona: l.GetString(0), Numero: l.GetInt32(1), Xml: Utiles.Bytes(l, 2), Tipo: l.GetString(3)), ct, ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId)));
        if (actual is not { } a)
        {
            return Resultado.Fallo(new ErrorRegla("fis.cola.no_se_puede_rearmar", "El comprobante ya no está pendiente."));
        }

        if (string.Equals(a.Tipo, "solicitud", StringComparison.Ordinal))
        {
            return await RearmarSolicitudAsync(e, motivo, a.Zona, a.Numero, a.Xml, ahora, ct);
        }

        var certificado = PrimeraFila(await sql.ListarAsync(
            "SELECT id, numero, certificado FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo'",
            l => (Id: l.GetGuid(0), Numero: l.GetString(1), Der: Utiles.Bytes(l, 2)), ct, ("@e", e.EmpresaId)));
        var llave = await certificados.LlaveActivaAsync(e.EmpresaId, ct);
        if (certificado is not { } cert || !llave.EsCorrecto)
        {
            return await SinRearmarAsync(e, "No hay certificado activo para volver a armar.", ahora, ct);
        }

        Dominio.Armado.Comprobante leido;
        try
        {
            leido = LectorDeComprobante.Leer(a.Xml);
        }
        catch (Exception ex) when (ex is FormatException or System.Xml.XmlException)
        {
            CryptographicOperations.ZeroMemory(llave.Valor);
            return await SinRearmarAsync(e, "El XML sellado no se pudo leer para volver a armar.", ahora, ct);
        }

        var fecha = ReglasDeRecuperacion.FechaLocal(ahora, a.Zona);
        var sellado = SolicitarComprobante.Sellar(leido with { Encabezado = leido.Encabezado with { Fecha = fecha } }, cert.Der, llave.Valor);
        if (sellado.Sellado is null)
        {
            return await SinRearmarAsync(e, "No se pudo sellar de nuevo: " + sellado.Errores[0].Mensaje, ahora, ct);
        }

        var bytes = Encoding.UTF8.GetBytes(sellado.Sellado.Xml);
        var sha = SHA256.HashData(bytes);
        _ = await XmlAsync(e, "sellado", a.Numero + 1, bytes, sha, ahora, ct);
        _ = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'pendiente', fecha = @f, armado_numero = armado_numero + 1, certificado_id = @cert, certificado_numero = @num, requiere_atencion = 0, " +
            "atencion_motivo = NULL, proveedor_documento_id = NULL, actualizado_en = @ahora, version = version + 1 WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@f", fecha), ("@cert", cert.Id), ("@num", cert.Numero), ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        _ = await sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = 'pendiente', proximo_en = @ahora, no_existe_veces = 0, no_existe_desde = NULL, clave_primer_envio_en = NULL, ultima_falla = @m, " +
            "actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'enviando', 'porConfirmar')",
            ct, ("@m", motivo), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        await BitacoraAsync(e, "rearmar", motivo, null, null, null, ReferenciaDeEnvio.De(e.ComprobanteId), sha, ahora, ct);
        return Resultado.Correcto();
    }

    /// <summary>
    /// Volver a armar en modo «sella el proveedor» (SPEC-FIS-002 §6.1, IT-424): solo cambia <c>fecha</c> en la solicitud guardada; no hay certificado ni llave que tocar. Guarda la
    /// <c>solicitud</c> siguiente, suma <c>armado_numero</c> (la clave de idempotencia pasa a la siguiente) y limpia el id del proveedor y la hora del primer envío.
    /// </summary>
    private async Task<Resultado> RearmarSolicitudAsync(Entrada e, string motivo, string zona, int numero, byte[] anterior, DateTimeOffset ahora, CancellationToken ct)
    {
        var fecha = ReglasDeRecuperacion.FechaLocal(ahora, zona);
        byte[] bytes;
        try
        {
            bytes = ConvertidorDeSolicitud.ConFecha(anterior, fecha);
        }
        catch (System.Text.Json.JsonException)
        {
            return await SinRearmarAsync(e, "La solicitud guardada no se pudo leer para volver a armar.", ahora, ct);
        }
        catch (FormatException)
        {
            return await SinRearmarAsync(e, "La solicitud guardada no se pudo leer para volver a armar.", ahora, ct);
        }

        var sha = SHA256.HashData(bytes);
        _ = await XmlAsync(e, "solicitud", numero + 1, bytes, sha, ahora, ct);
        _ = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'pendiente', fecha = @f, armado_numero = armado_numero + 1, requiere_atencion = 0, " +
            "atencion_motivo = NULL, proveedor_documento_id = NULL, actualizado_en = @ahora, version = version + 1 WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@f", fecha), ("@ahora", ahora), ("@c", e.ComprobanteId), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        _ = await sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = 'pendiente', proximo_en = @ahora, no_existe_veces = 0, no_existe_desde = NULL, clave_primer_envio_en = NULL, ultima_falla = @m, " +
            "actualizado_en = @ahora, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado IN ('pendiente', 'enviando', 'porConfirmar')",
            ct, ("@m", motivo), ("@ahora", ahora), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        await BitacoraAsync(e, "rearmar", motivo, null, null, null, ReferenciaDeEnvio.De(e.ComprobanteId), sha, ahora, ct);
        return Resultado.Correcto();
    }

    private async Task<Resultado> SinRearmarAsync(Entrada e, string motivo, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await AporConfirmarAsync(e, "sinRearmar", motivo, ahora, cambiaComprobante: true, atencion: true, ct);
        return Resultado.Fallo(new ErrorRegla("fis.cola.no_se_puede_rearmar", motivo));
    }
}

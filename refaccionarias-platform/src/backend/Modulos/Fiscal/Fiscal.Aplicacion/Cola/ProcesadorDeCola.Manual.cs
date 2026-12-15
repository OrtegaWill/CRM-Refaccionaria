using System.Text.Json;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>Lo que descartar y verificar escriben en la cola (SPEC-FIS-001 §6.1 punto 6), con la entrada y el comprobante ya bloqueados por quien llama.</summary>
public sealed partial class ProcesadorDeCola
{
    internal async Task DescartarEnTransaccionAsync(Guid colaId, SesionActual sesion, Guid id, string motivo, DateTimeOffset ahora, CancellationToken ct)
    {
        (string, object?)[] p = [("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@ahora", ahora), ("@u", sesion.UsuarioId)];
        var filas = await sql.EjecutarAsync(
            "UPDATE fis_comprobante SET estado = 'descartado', requiere_atencion = 0, atencion_motivo = NULL, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 " +
            "WHERE id = @c AND empresa_id = @e AND sucursal_id = @s AND estado = 'pendiente'", ct, p);
        var entradas = await sql.EjecutarAsync(
            "UPDATE fis_cola SET estado = 'terminada', ultima_falla = 'descartado', actualizado_en = @ahora, actualizado_por = @u, version = version + 1 " +
            "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'pendiente'", ct, [.. p, ("@id", colaId)]);
        if (filas != 1 || entradas != 1)
        {
            throw new InvalidOperationException("El comprobante o su entrada cambiaron estando bloqueados.");
        }

        // Libera los documentos en la misma transacción (BR-FIS-002: la llave se sostiene por activo).
        _ = await sql.EjecutarAsync(
            "UPDATE fis_comprobante_documento SET activo = 0, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 " +
            "WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND activo = 1", ct, p);
        await BitacoraDeSesionAsync(sesion, id, "descartar", "descartado", motivo, ahora, ct);
        var version = Convert.ToInt32(
            await sql.EscalarAsync("SELECT version FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", ct, p), System.Globalization.CultureInfo.InvariantCulture);
        var cuerpo = await Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.ConFilasAsync(
            sql, sesion.EmpresaId, sesion.SucursalId, id, EventosFiscales.Descartado,
            JsonSerializer.Serialize(new { comprobanteId = id, estado = "descartado", uuid = (string?)null, version }, OpcionesEvento), ct);
        _ = await eventos.PublicarAsync(new EventoNuevo(sesion.EmpresaId, sesion.SucursalId, EventosFiscales.Descartado, EventosFiscales.Version, cuerpo, ahora), ct);
    }

    /// <summary>
    /// Anota una consulta pedida por una persona. Nunca envía. Con atención, un «no existe» no regresa la entrada a la cola: solo cuenta como prueba y, vencidos los mismos bytes y con dos
    /// búsquedas separadas, vuelve a armar (punto 8). Sin atención, rige la búsqueda automática. Devuelve lo que contestó el proveedor.
    /// </summary>
    internal async Task<string> AnotarVerificacionAsync(Guid colaId, SesionActual sesion, Guid id, ResultadoDeBusqueda busqueda, DateTimeOffset ahora, CancellationToken ct)
    {
        var e = new Entrada(colaId, sesion.EmpresaId, sesion.SucursalId, id);
        var envio = await EnvioAsync(e, ct) ?? throw new InvalidOperationException("El comprobante no tiene XML sellado.");
        var f = PrimeraFila(await sql.ListarAsync(
            "SELECT q.no_existe_veces, q.no_existe_desde, q.intentos, c.requiere_atencion FROM fis_cola q JOIN fis_comprobante c ON c.id = q.comprobante_id " +
            "WHERE q.id = @id AND q.empresa_id = @e AND q.sucursal_id = @s",
            l => (Veces: l.GetInt32(0), Desde: l.IsDBNull(1) ? (DateTimeOffset?)null : Utiles.Fecha(l, 1), Intentos: l.GetInt32(2), Atencion: l.GetBoolean(3)),
            ct, ("@id", colaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))) ?? throw new InvalidOperationException("La entrada no existe.");
        var referencia = ReferenciaDeEnvio.De(id);
        var contesto = busqueda switch
        {
            ResultadoDeBusqueda.Encontrado => "encontrado",
            ResultadoDeBusqueda.NoExiste => "noExiste",
            ResultadoDeBusqueda.NoAdmitido => "noAdmitido",
            _ => "noSeSabe",
        };
        await BitacoraDeSesionAsync(sesion, id, "verificar", contesto, null, ahora, ct);

        switch (busqueda)
        {
            case ResultadoDeBusqueda.NoAdmitido:
                // Sin consulta no hay nada que confirmar: nada cambia.
                break;

            case ResultadoDeBusqueda.NoExiste when f.Atencion:
                var (veces, desde) = ReglasDeRecuperacion.TrasNoExiste(f.Veces, f.Desde, ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE fis_cola SET no_existe_veces = @v, no_existe_desde = @d, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'porConfirmar'",
                    ct, ("@v", veces), ("@d", desde), ("@ahora", ahora), ("@id", colaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                // Con id del proveedor no se rearma: el recurso existe y solo se consulta (SPEC-FIS-002 §6.2.1 paso 2; mismo candado que la vuelta de la cola).
                if (envio.ProveedorDocumentoId is null && ReglasDeRecuperacion.VencidoParaLosMismosBytes(envio.Fecha, envio.Zona, ahora) && ReglasDeRecuperacion.ConstaPorBusqueda(veces))
                {
                    _ = await RearmarAsync(e, "vencido", ahora, ct);
                }

                break;

            default:
                await AnotarBusquedaAsync(e, f.Veces, f.Desde, f.Intentos, envio, referencia, busqueda, ahora, ct);
                break;
        }

        return contesto;
    }

    private Task<int> BitacoraDeSesionAsync(SesionActual sesion, Guid id, string operacionFiscal, string resultado, string? mensaje, DateTimeOffset ahora, CancellationToken ct) =>
        sql.EjecutarAsync(
            "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, mensaje, referencia, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, @op, @r, @m, @ref, @ahora, @u, @d)",
            ct, ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", id), ("@op", operacionFiscal), ("@r", resultado), ("@m", mensaje),
            ("@ref", ReferenciaDeEnvio.De(id).Valor), ("@ahora", ahora), ("@u", sesion.UsuarioId), ("@d", sesion.DispositivoId));
}

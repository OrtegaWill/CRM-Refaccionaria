using System.Data.Common;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dice <c>cat.precio_sucursal.cambiado</c> (SPEC-CAT-002 §4, DV2-10; SPEC-SYN-002 §7.2, §8.3 (3 y 6); IT-607). Copia la fila del cuerpo, sin
/// recalcular el rango ni publicar eventos, en la transacción que abre SYN.
/// <para><b>Idempotente</b> por el identificador y su <c>version</c>: una fila que ya está solo avanza si el evento trae una versión mayor (vigencia y cancelación; nunca
/// importe, concepto, lista ni sucursal). Repetir el evento no inserta ni vuelve a cerrar nada.</para>
/// <para>Como en la sucursal: el alta cierra el abierto anterior de (sucursal, concepto, lista). La cancelación primero cancela y después reabre el que cerraba en su
/// inicio: el evento solo trae la fila cancelada.</para>
/// <para>La sucursal del cuerpo debe ser la del sobre; la empresa, la del sobre (BR-CORE-001). Sin el concepto, la lista o el usuario que canceló: <c>Falta</c>.
/// Un evento sin <c>filas</c> (anterior a IT-832) no trae quién creó el precio: <c>creado_por</c> queda nulo (IT-607 D2); con <c>filas</c> se copian la fila y su auditoría
/// tal cual, junto con las vecinas que el hecho cambió (IT-832).</para>
/// Orden de bloqueos: la fila del evento y después el abierto o el cerrado de su llave.
/// </summary>
public sealed class AplicadorDePrecioDeSucursal(ComandosSql sql, IReloj reloj) : IAplicadorDeEvento
{
    private const string Tipo = "cat.precio_sucursal";

    public IReadOnlyList<string> Tipos { get; } = [EventosDeCatalogo.PrecioSucursalCambiado];

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeCambios.VersionDeEvento];

    /// <summary>El concepto: el precio espera detrás de su alta (también la urgente). Un cuerpo ilegible no declara nada: <c>AplicarAsync</c> responde <c>Error</c>.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            return [new ReferenciaDeEvento("cat.concepto", JsonElement.Parse(sobre.Datos).GetProperty("conceptoId").GetGuid())];
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (!Tipos.Contains(sobre.Tipo) || !Versiones.Contains(sobre.Version))
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que CAT no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        try
        {
            var p = JsonElement.Parse(sobre.Datos);
            var id = p.GetProperty("id").GetGuid();
            if (p.GetProperty("empresaId").GetGuid() != sobre.EmpresaId)
            {
                return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Tipo, id));
            }

            // El precio es de la sucursal que lo envía: una sucursal no escribe el de otra.
            if (p.GetProperty("sucursalId").GetGuid() != sobre.SucursalId)
            {
                return ResultadoDeAplicacion.Error("La sucursal del precio no es la que envía el evento.");
            }

            return CopiaDeFilasDeCatalogo.Trae(p, TablasDeCatalogoReplicadas.PrecioSucursal, id, out var filas)
                ? await CopiaDeFilasDeCatalogo.AplicarAsync(sql, sobre, TablasDeCatalogoReplicadas.PrecioSucursal, Tipo, p, filas, cancelacion)
                : await AplicarAsync(sobre, p, id, cancelacion);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException or OverflowException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
    }

    private async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, JsonElement p, Guid id, CancellationToken ct)
    {
        var empresa = sobre.EmpresaId;
        var sucursal = sobre.SucursalId;
        var concepto = p.GetProperty("conceptoId").GetGuid();
        var lista = p.GetProperty("listaPrecioId").GetGuid();
        var desde = p.GetProperty("vigenteDesde").GetDateTimeOffset();
        var hasta = FechaONula(p, "vigenteHasta");
        var estado = Obligatorio(p, "estado");
        var version = p.GetProperty("version").GetInt32();
        var canceladoEn = FechaONula(p, "canceladoEn");
        var canceladoPor = GuidONulo(p, "canceladoPor");
        var motivoCancelacion = Texto(p, "motivoCancelacion");

        foreach (var (tabla, tipo, referencia) in new[] { ("cat_concepto", "cat.concepto", concepto), ("cat_lista_precio", "cat.lista_precio", lista) })
        {
            var duenos = await sql.ListarAsync($"SELECT empresa_id FROM {tabla} WHERE id = @id", l => l.GetGuid(0), ct, ("@id", referencia));
            if (duenos.Count == 0)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(tipo, referencia));
            }

            if (duenos[0] != empresa)
            {
                return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, referencia));
            }
        }

        var actual = await sql.ListarAsync(
            "SELECT empresa_id, sucursal_id, concepto_id, lista_precio_id, estado, version FROM cat_precio_sucursal WHERE id = @id FOR UPDATE",
            l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1), Concepto: l.GetGuid(2), Lista: l.GetGuid(3), Estado: l.GetString(4), Version: l.GetInt32(5)), ct, ("@id", id));
        var ahora = reloj.Ahora;
        try
        {
            if (actual.Count > 0)
            {
                var a = actual[0];
                if (a.Empresa != empresa)
                {
                    return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Tipo, id));
                }

                if (a.Sucursal != sucursal || a.Concepto != concepto || a.Lista != lista)
                {
                    return ResultadoDeAplicacion.Error("El precio de sucursal ya existe con otra sucursal, concepto o lista.");
                }

                if (a.Version >= version)
                {
                    return ResultadoDeAplicacion.Aplicado;
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE cat_precio_sucursal SET vigente_hasta = @hasta, estado = @estado, cancelado_en = @cen, cancelado_por = @cpor, motivo_cancelacion = @cmot, actualizado_en = @ahora, "
                    + "version = @version WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, ("@hasta", hasta), ("@estado", estado), ("@cen", canceladoEn), ("@cpor", canceladoPor), ("@cmot", motivoCancelacion), ("@ahora", ahora), ("@version", version),
                    ("@id", id), ("@e", empresa), ("@s", sucursal));

                // Cancelado un programado, el que cerraba en su inicio recupera su cierre (el de la fila cancelada), como en la sucursal. Después de cancelar: si no, habría dos abiertos.
                if (a.Estado == "activo" && estado == "cancelado")
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE cat_precio_sucursal SET vigente_hasta = @hasta, actualizado_en = @ahora, version = version + 1 WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c "
                        + "AND lista_precio_id = @l AND estado = 'activo' AND vigente_hasta = @desde AND id <> @id",
                        ct, ("@hasta", hasta), ("@ahora", ahora), ("@e", empresa), ("@s", sucursal), ("@c", concepto), ("@l", lista), ("@desde", desde), ("@id", id));
                }

                return ResultadoDeAplicacion.Aplicado;
            }

            // El alta cierra el abierto anterior de la misma llave (el evento solo trae la fila nueva).
            if (estado == "activo")
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE cat_precio_sucursal SET vigente_hasta = @desde, actualizado_en = @ahora, version = version + 1 WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c "
                    + "AND lista_precio_id = @l AND abierto = 1 AND vigente_desde < @desde",
                    ct, ("@desde", desde), ("@ahora", ahora), ("@e", empresa), ("@s", sucursal), ("@c", concepto), ("@l", lista));
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO cat_precio_sucursal (id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, autorizacion_id, "
                + "cancelado_en, cancelado_por, motivo_cancelacion, creado_en, version) "
                + "VALUES (@id, @e, @s, @c, @l, @importe, @desde, @hasta, @estado, @motivo, @aut, @cen, @cpor, @cmot, @creado, @version)",
                ct, ("@id", id), ("@e", empresa), ("@s", sucursal), ("@c", concepto), ("@l", lista), ("@importe", p.GetProperty("importe").GetDecimal()), ("@desde", desde),
                ("@hasta", hasta), ("@estado", estado), ("@motivo", Obligatorio(p, "motivo")), ("@aut", GuidONulo(p, "autorizacionId")), ("@cen", canceladoEn), ("@cpor", canceladoPor),
                ("@cmot", motivoCancelacion), ("@creado", p.GetProperty("creadoEn").GetDateTimeOffset()), ("@version", version));
        }
        catch (DbException ex) when (ex.SqlState == "23000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Quien canceló todavía no está en el central: el evento espera. SYN revierte lo escrito.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("core.usuario", canceladoPor ?? id));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra vigencia abierta o con el mismo inicio: no se pisa; lo revisa una persona.
            return ResultadoDeAplicacion.Error("La vigencia del precio de sucursal choca con otra que ya está en el central.");
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private static Guid? GuidONulo(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetGuid() : null;

    private static string? Texto(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;

    private static string Obligatorio(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetString() ?? throw new FormatException(propiedad);

    private static DateTimeOffset? FechaONula(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetDateTimeOffset() : null;
}

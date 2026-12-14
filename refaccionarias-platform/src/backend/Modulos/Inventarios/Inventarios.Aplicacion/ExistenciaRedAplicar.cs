using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Guarda en una sucursal lo que otra publicó (SPEC-INV-003 §5.3, SC-035 D-T01; IT-452): recibe el sobre de <c>inv.existencia.publicada</c> y escribe <c>inv_existencia_red</c>
/// de la sucursal receptora. Se llama dentro de la transacción de quien aplica los cambios (INV no abre otra ni conoce a SYN; una iteración posterior lo conecta al flujo de cambios).
/// Reglas: solo guarda un concepto si su <c>fechaCorte</c> es más nueva que la que ya tiene (un evento repetido o fuera de orden no cambia nada); un sobre de otra empresa no se guarda
/// (<c>OtraEmpresa</c>); el de la propia sucursal se ignora (la existencia propia es <c>/inv/saldos</c>); un concepto que la sucursal aún no conoce hace esperar el evento (<c>Falta</c>).
/// </summary>
public sealed class AplicarExistenciaRed(ComandosSql sql, IConceptos conceptos, IGeneradorIdentificador identificadores, IReloj reloj)
{
    public static IReadOnlyList<string> Tipos { get; } = [EventosDeInventarios.ExistenciaPublicada];

    public static IReadOnlyList<int> Versiones { get; } = [CargasDeEventosDeRed.Version];

    /// <param name="empresaId">Empresa de la sucursal que recibe.</param>
    /// <param name="sucursalId">Sucursal que recibe (la propia).</param>
    /// <param name="sobre">El sobre del evento tal como lo entrega el central; su <c>EmpresaId</c> y <c>SucursalId</c> son los de quien publicó.</param>
    /// <param name="cancelacion">Cancelación de la operación.</param>
    public Task<ResultadoDeAplicacion> AplicarAsync(Guid empresaId, Guid sucursalId, SobreDeEvento sobre, CancellationToken cancelacion) =>
        AplicarAsync(empresaId, sucursalId, sobre, false, cancelacion);

    /// <summary>
    /// Como <see cref="AplicarAsync(Guid, Guid, SobreDeEvento, CancellationToken)"/>, pero un concepto que la sucursal aún no conoce se omite y se guardan los demás (IT-617, D2):
    /// el dato es informativo y vuelve con el siguiente corte, y un <c>Falta</c> detendría todo el flujo de cambios de la sucursal (IT-584, D2).
    /// </summary>
    public Task<ResultadoDeAplicacion> AplicarOmitiendoDesconocidosAsync(Guid empresaId, Guid sucursalId, SobreDeEvento sobre, CancellationToken cancelacion) =>
        AplicarAsync(empresaId, sucursalId, sobre, true, cancelacion);

    private async Task<ResultadoDeAplicacion> AplicarAsync(Guid empresaId, Guid sucursalId, SobreDeEvento sobre, bool omitirDesconocidos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (sobre.Tipo != EventosDeInventarios.ExistenciaPublicada || sobre.Version != CargasDeEventosDeRed.Version)
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que INV no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        if (sobre.EmpresaId != empresaId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento("core.sucursal", sobre.SucursalId));
        }

        if (sobre.SucursalId == sucursalId)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        CargaExistenciaPublicada? carga;
        try
        {
            carga = JsonSerializer.Deserialize<CargaExistenciaPublicada>(sobre.Datos, RespuestasApi.OpcionesJson);
        }
        catch (JsonException ex)
        {
            return ResultadoDeAplicacion.Error("El cuerpo de inv.existencia.publicada no se puede leer: " + ex.Message);
        }

        if (carga is null || carga.SucursalId != sobre.SucursalId || carga.Conceptos is null || carga.Conceptos.Any(c => c.Disponible < 0))
        {
            return ResultadoDeAplicacion.Error("El cuerpo de inv.existencia.publicada no es válido.");
        }

        // Si un concepto viene dos veces en el mismo evento, vale el último.
        var porConcepto = carga.Conceptos.GroupBy(c => c.ConceptoId).Select(g => g.Last()).ToList();
        if (porConcepto.Count == 0)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        var conocidos = await conceptos.ObtenerVariosAsync(empresaId, [.. porConcepto.Select(c => c.ConceptoId)], cancelacion);
        if (omitirDesconocidos)
        {
            porConcepto = [.. porConcepto.Where(c => conocidos.ContainsKey(c.ConceptoId))];
            if (porConcepto.Count == 0)
            {
                return ResultadoDeAplicacion.Aplicado;
            }
        }

        var falta = porConcepto.FirstOrDefault(c => !conocidos.ContainsKey(c.ConceptoId));
        if (falta is not null)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("cat.concepto", falta.ConceptoId));
        }

        var corte = Utiles.Truncar(carga.FechaCorte);
        var ahora = Utiles.Truncar(reloj.Ahora);
        var valores = string.Join(", ", porConcepto.Select((_, i) => $"(@id{i}, @e, @s, @o, @c{i}, @d{i}, @f, @ahora, @ahora)"));
        var parametros = new List<(string, object?)> { ("@e", empresaId), ("@s", sucursalId), ("@o", sobre.SucursalId), ("@f", corte), ("@ahora", ahora) };
        for (var i = 0; i < porConcepto.Count; i++)
        {
            parametros.Add(($"@id{i}", identificadores.Nuevo()));
            parametros.Add(($"@c{i}", porConcepto[i].ConceptoId));
            parametros.Add(($"@d{i}", porConcepto[i].Disponible));
        }

        // Solo se sobrescribe con un corte más nuevo. Las asignaciones se evalúan de izquierda a derecha: fecha_corte va al final para que las demás vean la fecha anterior.
        _ = await sql.EjecutarAsync(
            "INSERT INTO inv_existencia_red (id, empresa_id, sucursal_id, sucursal_origen_id, concepto_id, disponible, fecha_corte, recibido_en, creado_en) VALUES " + valores
            + " AS n ON DUPLICATE KEY UPDATE"
            + " disponible = IF(n.fecha_corte > inv_existencia_red.fecha_corte, n.disponible, inv_existencia_red.disponible),"
            + " recibido_en = IF(n.fecha_corte > inv_existencia_red.fecha_corte, n.recibido_en, inv_existencia_red.recibido_en),"
            + " actualizado_en = IF(n.fecha_corte > inv_existencia_red.fecha_corte, n.creado_en, inv_existencia_red.actualizado_en),"
            + " version = IF(n.fecha_corte > inv_existencia_red.fecha_corte, inv_existencia_red.version + 1, inv_existencia_red.version),"
            + " fecha_corte = IF(n.fecha_corte > inv_existencia_red.fecha_corte, n.fecha_corte, inv_existencia_red.fecha_corte)",
            cancelacion, [.. parametros]);
        return ResultadoDeAplicacion.Aplicado;
    }
}

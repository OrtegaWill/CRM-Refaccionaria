using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>Las cantidades de surtido de una línea (modelo común B). <c>ConsumidoDeLaReserva</c> es lo entregado sin restar devoluciones, según INV.</summary>
public sealed record SurtidoDeLinea(decimal Pendiente, decimal Reservada, decimal PorSurtir, decimal ConsumidoDeLaReserva);

/// <summary>
/// <c>RevisarEspera</c> (SPEC-TAL-001, modelo común B; SPEC-TAL-002 §6.1 punto 4; IT-519, OC-11): la única función que decide las filas 8, 10 y 11. La llaman, después de mover las reservas y en su
/// transacción, todas las operaciones que cambian lo autorizado, lo consumido, lo no requerido o las reservas (OC-11 a OC-14). Basta una línea con faltante (CP-TAL-68). Sin INV habilitado el
/// faltante es siempre cero. El estado avisa, no detiene. Las reservas se leen de INV con K2 (<c>ConsultarDeDocumentosAsync</c>), una sola consulta por orden.
/// </summary>
public sealed class EsperaDeRefacciones(ComandosSql sql, IIntegracionOpcional<IReservas> reservas)
{
    public const string OrigenDeReserva = "tal.orden_linea";
    public const string EstadoActiva = "activa";

    /// <summary>Una refacción autorizada que maneja existencias y tiene almacén: la única que se reserva y puede faltar.</summary>
    internal static bool SeSurte(FilaLinea l) => l.Estado == AutorizacionesDelCliente.Autorizada && l.Tipo == LineasDeOrden.Refaccion && l.ManejaExistencias && l.AlmacenId is not null;

    /// <summary>Las cantidades de surtido de las líneas que se surten; las demás no aparecen (viajan en cero). Sin INV, reservada y faltante cero.</summary>
    internal async Task<IReadOnlyDictionary<Guid, SurtidoDeLinea>> SurtidoAsync(Guid ordenId, IReadOnlyList<FilaLinea> lineas, CancellationToken ct)
    {
        var surtibles = lineas.Where(SeSurte).ToList();
        if (surtibles.Count == 0)
        {
            return new Dictionary<Guid, SurtidoDeLinea>();
        }

        var inv = await reservas.ObtenerAsync(ct);
        var consultadas = inv is null ? new Dictionary<Guid, ReservaConsultada>() : await inv.ConsultarDeDocumentosAsync(OrigenDeReserva, [ordenId], ct);
        var resultado = new Dictionary<Guid, SurtidoDeLinea>();
        foreach (var l in surtibles)
        {
            var pendiente = SurtidoDeOrden.Pendiente(l.Autorizada, l.Consumida, l.NoRequerida);
            var reserva = consultadas.GetValueOrDefault(l.Id);
            var reservada = reserva is { Estado: EstadoActiva } ? reserva.Pendiente : 0m;
            resultado[l.Id] = new SurtidoDeLinea(pendiente, reservada, inv is null ? 0m : SurtidoDeOrden.Faltante(pendiente, reservada), reserva?.CantidadConsumida ?? 0m);
        }

        return resultado;
    }

    /// <summary>
    /// Relee las líneas (ya bloqueadas por quien llama), calcula el faltante y, si corresponde, cambia el estado en <paramref name="dominio"/> con el sistema como autor (filas 8, 10 y 11).
    /// Devuelve las cantidades para la respuesta. No escribe la orden: lo hace quien llama al cerrar (<c>EscrituraDePresupuesto.CerrarAsync</c>).
    /// </summary>
    internal async Task<IReadOnlyDictionary<Guid, SurtidoDeLinea>> RevisarAsync(Actor actor, Guid ordenId, Orden dominio, DateTimeOffset ahora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dominio);
        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct);
        var surtido = await SurtidoAsync(ordenId, lineas, ct);
        var conFaltante = surtido.Where(s => s.Value.PorSurtir > 0m).Select(s => s.Key).ToList();
        if (dominio.Estado is { } estado && SurtidoDeOrden.DestinoDeEspera(estado, conFaltante.Count > 0) is { } destino)
        {
            var detalle = JsonSerializer.Serialize(new { lineasConFaltante = conFaltante, faltante = conFaltante.Select(id => new { lineaId = id, porSurtir = surtido[id].PorSurtir }) });
            _ = dominio.CambiarEstado(destino, "revisar_espera", new ContextoDeCambio(null, null, Utiles.Truncar(ahora).UtcDateTime, null, detalle));
        }

        return surtido;
    }
}

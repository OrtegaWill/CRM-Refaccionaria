using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>
/// Mide en la sucursal cuántos precios de empresa cambian entre el bloque de CAT de la versión ACTIVA y el recibido (enmienda de la política de precios
/// E7, DEC-284 N3; IT-704). Misma regla que el portal (<see cref="DiferenciasDeCatalogo"/>): por concepto y lista, el precio activo de vigencia más
/// reciente de cada bloque; cambia si su importe es otro o si aparece o desaparece. La proporción es la de
/// <see cref="DiferenciasDeCatalogo.ProporcionDePreciosQueCambian"/> (fracción de 0 a 1). Solo lee los dos bloques: no toca la base.
/// </summary>
public sealed class EvaluadorDeCambioDePrecios : IEvaluadorDeCambioDeVersion
{
    public string Ambito => "empresa";

    public Task<CambioDePreciosDeVersion?> ProporcionAsync(BloqueDeVersion? activo, BloqueDeVersion recibido, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(recibido);
        if (DiferenciasDeCatalogo.Leer(recibido) is not { } despues)
        {
            return Task.FromResult<CambioDePreciosDeVersion?>(null);
        }

        var previos = DiferenciasDeCatalogo.Vigentes(activo is null ? null : DiferenciasDeCatalogo.Leer(activo));
        var actuales = DiferenciasDeCatalogo.Vigentes(despues);
        var pares = previos.Keys.Union(actuales.Keys).ToList();
        var cambian = pares.Count(par =>
            (previos.TryGetValue(par, out var a) ? a.Importe : (decimal?)null) != (actuales.TryGetValue(par, out var n) ? n.Importe : (decimal?)null));
        return Task.FromResult<CambioDePreciosDeVersion?>(
            new CambioDePreciosDeVersion(DiferenciasDeCatalogo.ProporcionDePreciosQueCambian(cambian, pares.Count), cambian, pares.Count));
    }
}

using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>Lo que se hace antes de volver a mandar un armado (SPEC-FIS-002 §6.2.1).</summary>
public enum PasoAntesDeEnviar
{
    /// <summary>Primer envío con esa clave: <c>POST</c> con la clave del armado.</summary>
    PrimerEnvio,

    /// <summary>Hay id del proveedor: se consulta el recurso; nunca <c>POST</c> (paso 2).</summary>
    Consultar,

    /// <summary>Sin id y con la clave vigente: los mismos bytes con la misma clave (paso 3).</summary>
    Reenviar,

    /// <summary>Sin id y con la clave vencida: no se reenvía; se busca por serie y folio (paso 4).</summary>
    Buscar,
}

/// <summary>El estado del recurso del proveedor, ya traducido por el adaptador a un vocabulario propio (ningún tipo del proveedor sale de él, T-H3).</summary>
public enum EstadoDelRecurso
{
    Timbrado,
    Timbrando,
    Fallido,

    /// <summary>404, o recurso de otra cuenta, otro modo (<c>livemode</c>) u otra serie y folio.</summary>
    NoReconocido,
}

/// <summary>Qué resultado del puerto corresponde al recurso consultado (§6.2.1, tabla del paso 2).</summary>
public enum AccionTrasConsulta
{
    /// <summary>Descargar el XML y verificarlo (§6.4): <c>Timbrado</c>.</summary>
    DescargarYVerificar,

    /// <summary><c>NoSeSabe</c>; se vuelve a consultar con espera creciente. Nunca <c>POST</c>.</summary>
    EsperarYConsultar,

    /// <summary><c>Rechazado</c> con el código y el detalle del recurso fallido.</summary>
    Rechazado,

    /// <summary><c>noReconocido</c> con atención.</summary>
    NoReconocidoConAtencion,
}

/// <summary>Cómo terminó la búsqueda por serie y folio de una clave vencida (§6.2.1 paso 4).</summary>
public abstract record DesenlaceDeBusqueda
{
    private DesenlaceDeBusqueda()
    {
    }

    /// <summary>Una coincidencia exacta: se guarda su id y se consulta (paso 2).</summary>
    public sealed record Una(string ProveedorDocumentoId) : DesenlaceDeBusqueda;

    /// <summary>Ninguna: no prueba que no se timbró (R4). Atención; no se rearma.</summary>
    public sealed record Ninguna : DesenlaceDeBusqueda;

    /// <summary>Dos o más: atención por posible duplicado; no se rearma.</summary>
    public sealed record Varias(int Cuantas) : DesenlaceDeBusqueda;

    /// <summary>La paginación se cortó: <c>NoSeSabe</c> y se repite completa. Nunca cuenta como «ninguna».</summary>
    public sealed record Incompleta : DesenlaceDeBusqueda;
}

/// <summary>Un renglón del listado del proveedor, ya traducido. Importes en <c>decimal</c>.</summary>
public sealed record RenglonDeBusqueda(string ProveedorDocumentoId, string Serie, string Folio, string ReceptorRfc, decimal Total);

/// <summary>Lo guardado del comprobante con que se compara cada renglón.</summary>
public sealed record ComprobanteBuscado(string Serie, string Folio, string ReceptorRfc, decimal Total, int ToleranciaEnCentavos = 0)
{
    /// <summary>DEC-245 (B5): el total recibido es el guardado si la diferencia no pasa de <c>fis.tolerancia_centavos</c>; serie, folio y RFC se comparan exactos.</summary>
    public bool TotalCoincide(decimal recibido) => ConvertidorDeSolicitud.TotalDentroDeTolerancia(recibido, Total, ToleranciaEnCentavos);
}

/// <summary>
/// Consulta antes de reenviar (SPEC-FIS-002 §6.2.1; DEC-244, DF-01). Regla pura: el reloj llega por parámetro y la vigencia y el margen, de la configuración del adaptador
/// (<c>VigenciaClaveHoras</c>, <c>MargenVigenciaMinutos</c>). Con id del proveedor se consulta y nunca se reenvía; sin id y con la clave vigente se reenvía igual; sin id y con la clave
/// vencida se busca por serie y folio y, si no aparece, decide una persona. Ningún camino rearma: eso solo lo decide la cola con prueba de no timbrado.
/// </summary>
public static class ConsultaAntesDeReenviar
{
    /// <summary>Motivo de atención cuando la clave venció y la búsqueda no lo encontró (§6.2.1 paso 4).</summary>
    public const string MotivoClaveVencida = "La clave del proveedor venció sin confirmar el timbrado: confirme en el portal del proveedor o del SAT.";

    /// <summary>Motivo de atención cuando la búsqueda encontró más de una coincidencia.</summary>
    public const string MotivoPosibleDuplicado = "Posible duplicado en el proveedor: confirme en el portal del proveedor o del SAT.";

    /// <param name="proveedorDocumentoId">Id del recurso en el proveedor, si ya llegó.</param>
    /// <param name="clavePrimerEnvioEn">Primer envío con la clave vigente, antes de este (<c>t0</c>); nulo si no hubo.</param>
    /// <param name="ahora">Del reloj inyectado.</param>
    /// <param name="vigencia">Vigencia de la clave en el proveedor (72 h, R1).</param>
    /// <param name="margen">Margen técnico antes de darla por vencida (T-H6).</param>
    public static PasoAntesDeEnviar Decidir(string? proveedorDocumentoId, DateTimeOffset? clavePrimerEnvioEn, DateTimeOffset ahora, TimeSpan vigencia, TimeSpan margen)
    {
        if (vigencia <= TimeSpan.Zero || margen < TimeSpan.Zero || margen >= vigencia)
        {
            throw new ArgumentOutOfRangeException(nameof(margen), "La vigencia debe ser positiva y mayor que el margen.");
        }

        if (!string.IsNullOrEmpty(proveedorDocumentoId))
        {
            return PasoAntesDeEnviar.Consultar;
        }

        if (clavePrimerEnvioEn is not { } t0)
        {
            return PasoAntesDeEnviar.PrimerEnvio;
        }

        return ahora < t0 + (vigencia - margen) ? PasoAntesDeEnviar.Reenviar : PasoAntesDeEnviar.Buscar;
    }

    /// <summary>Traduce la consulta por id. Lo que no es nuestro va primero; <c>needsReconciliation</c> manda sobre el estado («en cualquier estado»).</summary>
    public static AccionTrasConsulta TrasConsulta(EstadoDelRecurso estado, bool necesitaConciliacion) => estado switch
    {
        EstadoDelRecurso.NoReconocido => AccionTrasConsulta.NoReconocidoConAtencion,
        _ when necesitaConciliacion => AccionTrasConsulta.EsperarYConsultar,
        EstadoDelRecurso.Timbrado => AccionTrasConsulta.DescargarYVerificar,
        EstadoDelRecurso.Fallido => AccionTrasConsulta.Rechazado,
        _ => AccionTrasConsulta.EsperarYConsultar,
    };

    /// <summary>
    /// Conserva las coincidencias exactas de serie, folio y RFC del receptor con el total dentro de la tolerancia. <paramref name="completa"/> falso (la paginación se cortó) da <see cref="DesenlaceDeBusqueda.Incompleta"/>
    /// aunque ya haya coincidencias: otra podría estar en la página que faltó.
    /// </summary>
    public static DesenlaceDeBusqueda Clasificar(IEnumerable<RenglonDeBusqueda> renglones, bool completa, ComprobanteBuscado buscado)
    {
        ArgumentNullException.ThrowIfNull(renglones);
        ArgumentNullException.ThrowIfNull(buscado);
        if (!completa)
        {
            return new DesenlaceDeBusqueda.Incompleta();
        }

        var exactas = renglones
            .Where(r => string.Equals(r.Serie, buscado.Serie, StringComparison.Ordinal)
                && string.Equals(r.Folio, buscado.Folio, StringComparison.Ordinal)
                && string.Equals(r.ReceptorRfc, buscado.ReceptorRfc, StringComparison.Ordinal)
                && buscado.TotalCoincide(r.Total))
            .Select(r => r.ProveedorDocumentoId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return exactas.Count switch
        {
            0 => new DesenlaceDeBusqueda.Ninguna(),
            1 => new DesenlaceDeBusqueda.Una(exactas[0]),
            var n => new DesenlaceDeBusqueda.Varias(n),
        };
    }
}

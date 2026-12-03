using Plataforma.Compartido;

namespace Plataforma.Automotriz.Contratos;

// Contrato en proceso de AUT (SPEC-AUT-001 §5.1, «Contratos en proceso»). No es HTTP. Todo es de lectura: AUT no abre ni cierra transacciones por este contrato
// ni bloquea filas; quien lo llama (TAL, de forma opcional) conserva su propia transacción y puede repetir cualquier llamada sin efecto. La empresa y la sucursal
// salen de IContextoOperacion, nunca de un parámetro. Con AUT deshabilitado el contrato no responde y el consumidor sigue la columna «Si falta» de la matriz:
// la unidad se describe con datos generales (VEN no conoce a AUT, SC-014).

/// <summary>Resultado de comparar un concepto con una configuración vehicular. Solo por la tabla de aplicaciones efectivas (BR-AUT-001): un concepto sin vínculo es <see cref="SinAplicacion"/>.</summary>
public enum EstadoDeCompatibilidad
{
    /// <summary>Alguna aplicación está revisada.</summary>
    Aplica,

    /// <summary>Todas las aplicaciones están sin revisar (BR-AUT-007).</summary>
    Verificar,

    /// <summary>No hay aplicación a esa configuración: no se presenta como compatible.</summary>
    SinAplicacion,
}

/// <summary>Una aplicación efectiva de una parte a una configuración. <see cref="Posicion"/> y <see cref="Lado"/> son valores de catálogo (por ejemplo <c>delantera</c>, <c>izquierdo</c>).</summary>
public sealed record AplicacionDeCompatibilidad(Guid Id, string Posicion, string Lado, bool Revisada);

/// <summary>El estado de compatibilidad de un concepto con una configuración y las aplicaciones que lo sostienen.</summary>
public sealed record CompatibilidadDeConcepto(Guid ConceptoId, EstadoDeCompatibilidad Estado, IReadOnlyList<AplicacionDeCompatibilidad> Aplicaciones);

/// <summary>Una configuración vehicular de una unidad. <see cref="Motor"/> puede faltar; <see cref="NumeroSerie"/> y <see cref="Placa"/> no son obligatorios (DEC-127).</summary>
public sealed record ConfiguracionDeUnidad(Guid ConfiguracionId, string Marca, string Modelo, int Anio, string? Motor, string Region, string? NumeroSerie, string? Placa);

/// <summary>Una parte compatible con una configuración, con su estado.</summary>
public sealed record ParteCompatible(Guid ConceptoId, EstadoDeCompatibilidad Estado);

/// <summary>Una configuración del mismo modelo y año que se ofrece cuando el tipo de parte exige motor.</summary>
public sealed record MotorDisponible(Guid ConfiguracionId, string Motor);

/// <summary>Un concepto alternativo: <see cref="Relacion"/> <c>equivalente</c> (ambos sentidos) o <c>sustituye</c> (solo en el sentido permitido, BR-AUT-004). Sin precio ni existencia.</summary>
public sealed record AlternativaDeConcepto(Guid ConceptoId, string Relacion);

/// <summary>Código del error cuando el tipo de parte depende del motor y la configuración no lo trae (BR-AUT-002); el error lleva <c>motores</c> al nivel del error.</summary>
public static class ErroresDeCompatibilidad
{
    public const string MotorRequerido = "aut.configuracion.motor_requerido";
    public const string TipoParteNoValido = "aut.tipo_parte.no_valido";
}

/// <summary>Compatibilidad entre conceptos del catálogo y configuraciones vehiculares, para TAL de forma opcional (SPEC-AUT-001 §5.1).</summary>
public interface ICompatibilidad
{
    /// <summary>Un concepto o una configuración de otra empresa es <c>core.no_existe</c>.</summary>
    Task<Resultado<CompatibilidadDeConcepto>> EvaluarAsync(Guid conceptoId, Guid configuracionId, CancellationToken cancelacion);

    /// <summary>La misma evaluación por lote, en una consulta. Un identificador ajeno o inexistente no aparece en el resultado.</summary>
    Task<IReadOnlyDictionary<Guid, CompatibilidadDeConcepto>> EvaluarVariosAsync(IReadOnlyCollection<Guid> conceptoIds, Guid configuracionId, CancellationToken cancelacion);

    /// <summary>
    /// Conceptos con aplicación efectiva a la configuración, página a página (el tamaño máximo es 200). Exige motor cuando el tipo lo pide (BR-AUT-002) y lo informa con
    /// el error <see cref="ErroresDeCompatibilidad.MotorRequerido"/> y <c>motores</c> en <see cref="ErrorRegla.Datos"/>, no con una excepción de infraestructura.
    /// </summary>
    Task<Resultado<PaginaDePartesCompatibles>> PartesCompatiblesAsync(Guid configuracionId, Guid? tipoParteId, int pagina, int tamano, CancellationToken cancelacion);

    /// <summary>La configuración vehicular de la unidad de TER, o nulo si no tiene datos de vehículo (la unidad se describe con datos generales).</summary>
    Task<ConfiguracionDeUnidad?> ConfiguracionDeUnidadAsync(Guid unidadId, CancellationToken cancelacion);

    /// <summary>El texto «marca modelo año motor» para que un documento guarde su copia (BR-VEN-007 y su equivalente en el taller). Nulo si no existe.</summary>
    Task<string?> DescribirConfiguracionAsync(Guid configuracionId, CancellationToken cancelacion);

    /// <summary>Conceptos equivalentes y sustitutos permitidos por la dirección (BR-AUT-004), sin precio ni existencia.</summary>
    Task<IReadOnlyList<AlternativaDeConcepto>> AlternativasAsync(Guid conceptoId, CancellationToken cancelacion);
}

/// <summary>Una página de partes compatibles. <see cref="Total"/> es el de toda la configuración;</summary>
public sealed record PaginaDePartesCompatibles(int Total, IReadOnlyList<ParteCompatible> Elementos);

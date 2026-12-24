namespace Plataforma.Terceros.Contratos;

/// <summary>Quién puede ver qué al pedir documentos por seguir: empresa y sucursal vienen de la sesión (o de la sucursal que recorre la tarea programada) y <c>SoloResponsableId</c>, si trae valor, limita a lo suyo (SPEC-CRM-001 §6.1 punto 2).</summary>
public sealed record AlcanceDeSeguimiento(Guid EmpresaId, Guid SucursalId, Guid? SoloResponsableId);

public enum VistaDeSeguimiento
{
    Abiertos,
    PorVencer,
    Vencidos,

    /// <summary>Diseño 2026-12: los abiertos y los vencidos juntos (lo que se ve con «Todos»).</summary>
    Todos,
}

public sealed record FiltroDeSeguimiento(VistaDeSeguimiento Vista, DateOnly Hoy, int DiasPorVencer, int DiasVencidos, Guid? ResponsableId, Guid? TerceroId);

/// <summary>Un documento comercial por seguir tal como lo ve CRM. Sin líneas, costo ni margen.</summary>
public sealed record DocumentoPorSeguir(
    Guid Id, string Folio, Guid TerceroId, string TerceroNombre, Guid? ResponsableId, decimal Importe, string Moneda, DateOnly? VigenteHasta, string Estado);

public sealed record PaginaDeDocumentosPorSeguir(int Total, IReadOnlyList<DocumentoPorSeguir> Elementos);

/// <summary>Un periodo de calendario ya convertido a instantes con la zona de la sucursal: <c>Inicio</c> incluido y <c>FinExcluido</c> excluido.</summary>
public sealed record PeriodoDeCierres(DateOnly Desde, DateOnly Hasta, DateTimeOffset Inicio, DateTimeOffset FinExcluido, DateOnly Hoy);

public sealed record CierresDeDocumentos(int Convertidos, int Vencidos, int Perdidos);

/// <summary>
/// Puerto de documentos por seguir (cotizaciones hoy; presupuestos de taller en E2). Vive en TER como <see cref="ISeccionHistorialTercero"/>: CRM lo consume sin conocer al módulo que lo implementa.
/// Sin sesión: recibe empresa, sucursal y alcance como datos, de solo lectura y sin transacción propia.
/// </summary>
public interface IDocumentosPorSeguir
{
    /// <summary>Código del módulo dueño (por ejemplo <c>ven</c>).</summary>
    string Modulo { get; }

    /// <summary>Tipo de documento (por ejemplo <c>ven.cotizacion</c>).</summary>
    string Tipo { get; }

    string Titulo { get; }

    /// <summary>Quien no lo tiene no recibe esta fuente.</summary>
    string PermisoRequerido { get; }

    /// <summary>Quien no lo tiene solo ve lo suyo.</summary>
    string PermisoVerTodos { get; }

    /// <summary>Si la tarea programada de CRM crea sus tareas automáticas «por vencer» (SPEC-TAL-005 §8, P3: la fuente que no, se sigue a mano).</summary>
    bool CreaTareaPorVencer => true;

    /// <summary><paramref name="tomar"/> = 0 devuelve solo el total.</summary>
    Task<PaginaDeDocumentosPorSeguir> ListarAsync(AlcanceDeSeguimiento alcance, FiltroDeSeguimiento filtro, int saltar, int tomar, CancellationToken cancelacion);

    /// <summary>Los documentos pedidos en cualquier estado, con el mismo alcance. Lo ajeno o inexistente no aparece.</summary>
    Task<IReadOnlyDictionary<Guid, DocumentoPorSeguir>> ObtenerAsync(AlcanceDeSeguimiento alcance, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion);

    Task<CierresDeDocumentos> CierresAsync(AlcanceDeSeguimiento alcance, PeriodoDeCierres periodo, CancellationToken cancelacion);
}

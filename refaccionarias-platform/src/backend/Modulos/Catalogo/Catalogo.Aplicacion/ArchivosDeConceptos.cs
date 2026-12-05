using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>
/// Imágenes del concepto (SPEC-CAT-001, DEC-125 punto 4; SPEC-CORE-002 §5.1): sube quien administra el catálogo y las ve quien lo consulta.
/// El concepto debe existir y ser de la empresa de la sesión.
/// </summary>
public sealed class ArchivosDeConceptos(ComandosSql sql) : IEntidadConArchivos
{
    public const string NombreDeEntidad = "cat_concepto";

    public string Entidad => NombreDeEntidad;

    /// <summary><c>cat_concepto</c> es de nivel empresa (catalogo-tablas.md): su imagen se ve en todas las sucursales (DEC-212, N-11).</summary>
    public AlcanceDeArchivos Alcance => AlcanceDeArchivos.Empresa;

    public string PermisoDeCarga => PermisosDeCatalogo.ProductoAdministrar;

    public string PermisoDeLectura => PermisosDeCatalogo.ProductoConsultar;

    public async Task<bool> ExisteAsync(Guid empresaId, Guid entidadId, CancellationToken cancelacion) =>
        (await sql.ListarAsync("SELECT 1 FROM cat_concepto WHERE id = @id AND empresa_id = @e", l => l.GetInt32(0), cancelacion, ("@id", entidadId), ("@e", empresaId))).Count == 1;
}

using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>
/// Documentos del tercero (SPEC-TER-001, DEC-125 punto 4; SPEC-CORE-002 §5.1). Llevan datos personales: subirlos y verlos exige
/// <c>ter.tercero.editar</c>. El tercero debe existir y ser de la empresa de la sesión.
/// </summary>
public sealed class ArchivosDeTerceros(ComandosSql sql) : IEntidadConArchivos
{
    public const string NombreDeEntidad = "ter_tercero";

    public string Entidad => NombreDeEntidad;

    /// <summary><c>ter_tercero</c> es de nivel empresa (catalogo-tablas.md): su documento se ve en todas las sucursales (DEC-212, N-11).</summary>
    public AlcanceDeArchivos Alcance => AlcanceDeArchivos.Empresa;

    public string PermisoDeCarga => PermisosDeTerceros.TerceroEditar;

    public string PermisoDeLectura => PermisosDeTerceros.TerceroEditar;

    public async Task<bool> ExisteAsync(Guid empresaId, Guid entidadId, CancellationToken cancelacion) =>
        (await sql.ListarAsync("SELECT 1 FROM ter_tercero WHERE id = @id AND empresa_id = @e", l => l.GetInt32(0), cancelacion, ("@id", entidadId), ("@e", empresaId))).Count == 1;
}

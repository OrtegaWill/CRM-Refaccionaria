using Plataforma.Compartido.Datos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Terceros.Aplicacion;

public sealed class TiposDeUnidadEnProceso(ComandosSql sql) : ITiposDeUnidad
{
    public async Task<bool> ExisteAsync(Guid empresaId, Guid tipoUnidadId, CancellationToken cancelacion) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM ter_tipo_unidad WHERE id = @i AND empresa_id = @e", cancelacion, ("@i", tipoUnidadId), ("@e", empresaId)) > 0;
}

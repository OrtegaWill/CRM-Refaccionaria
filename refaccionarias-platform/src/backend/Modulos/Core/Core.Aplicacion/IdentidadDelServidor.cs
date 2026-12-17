using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion;

/// <summary>Lee la identidad de la base local (SPEC-SYN-002 §7.1, enmienda E-1, DEC-293). Tablas globales de la base: sin filtro de empresa, porque describe al servidor.</summary>
public sealed class LectorDeIdentidadDelServidor(ComandosSql sql) : IIdentidadDelServidor
{
    public async Task<Resultado<IdentidadDelServidor?>> LeerAsync(CancellationToken cancelacion)
    {
        var organizaciones = await sql.ListarAsync("SELECT id FROM core_organizacion", l => l.GetGuid(0), cancelacion);
        if (organizaciones.Count == 0)
        {
            return Resultado.Correcto<IdentidadDelServidor?>(null);
        }

        var empresas = await sql.ListarAsync("SELECT id FROM core_empresa", l => l.GetGuid(0), cancelacion);
        var sucursales = await sql.ListarAsync("SELECT id FROM core_sucursal", l => l.GetGuid(0), cancelacion);
        if (organizaciones.Count != 1 || empresas.Count != 1 || sucursales.Count != 1)
        {
            return Resultado.Fallo<IdentidadDelServidor?>(new ErrorRegla(
                CodigosDeIdentidad.NoEsUnica,
                "La base de una sucursal debe tener una sola organización, una sola empresa y una sola sucursal (SPEC-SYN-002 §7.1)."));
        }

        return Resultado.Correcto<IdentidadDelServidor?>(new IdentidadDelServidor(organizaciones[0], empresas[0], sucursales[0]));
    }
}

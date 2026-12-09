using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Registra la organización licenciataria (FR-CORE-001, UC-CORE-01).</summary>
public sealed class RegistrarOrganizacion(
    IConexionOperacion operacion,
    IRepositorioOrganizaciones organizaciones,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<OrganizacionDto>> EjecutarAsync(string? nombre, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var creada = Organizacion.Crear(identificadores.Nuevo(), nombre, reloj.Ahora, origen);
                if (!creada.EsCorrecto)
                {
                    return Resultado.Fallo<OrganizacionDto>(creada.Error!);
                }

                var organizacion = creada.Valor;
                // IT-482 (m2): core/0020 quitó la unicidad del nombre; el identificador distingue a dos organizaciones con el mismo nombre.
                await organizaciones.AgregarAsync(organizacion, ct);
                return Resultado.Correcto(OrganizacionDto.De(organizacion));
            },
            cancelacion);
}

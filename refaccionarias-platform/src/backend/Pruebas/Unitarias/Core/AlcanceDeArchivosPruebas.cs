using Plataforma.Core.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

public sealed class AlcanceDeArchivosPruebas
{
    /// <summary>DEC-212 (IT-292): un alcance sin asignar no puede dar el alcance amplio; el valor por omisión es el de sucursal.</summary>
    [Fact]
    public void DEC_212_el_alcance_por_omision_es_el_de_sucursal() => Assert.Equal(AlcanceDeArchivos.Sucursal, default(AlcanceDeArchivos));
}

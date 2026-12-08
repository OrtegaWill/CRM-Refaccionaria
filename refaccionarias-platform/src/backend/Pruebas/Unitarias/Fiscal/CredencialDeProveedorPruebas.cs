using Plataforma.Fiscal.Aplicacion.Proveedores;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>IT-427 (SPEC-FIS-002 §5.2): el prefijo de la llave debe corresponder al ambiente y la llave no sale en su texto. Literales propios y falsos (L4).</summary>
public sealed class CredencialDeProveedorPruebas
{
    [Theory]
    [InlineData("sk_test_falsa123", "pruebas", true)]
    [InlineData("sk_live_falsa123", "produccion", true)]
    [InlineData("sk_live_falsa123", "pruebas", false)]
    [InlineData("sk_test_falsa123", "produccion", false)]
    [InlineData("sk_test_", "pruebas", false)]
    [InlineData("falsa123", "pruebas", false)]
    [InlineData("sk_test_con espacio", "pruebas", false)]
    [InlineData("", "pruebas", false)]
    [InlineData(null, "pruebas", false)]
    public void CP_427_5_el_prefijo_corresponde_al_ambiente(string? llave, string ambiente, bool valida) =>
        Assert.Equal(valida, AdministrarProveedor.Validar(llave, ambiente) is null);

    [Fact]
    public void CP_427_2_el_motivo_y_el_texto_de_la_credencial_no_repiten_la_llave()
    {
        const string Llave = "sk_live_inventada-0001";
        Assert.DoesNotContain(Llave, new CredencialDeProveedor(Llave).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Llave, new PeticionDeProveedor("cfdiexpress", "pruebas", new CredencialDeProveedor(Llave), null).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Llave, AdministrarProveedor.Validar(Llave, "pruebas") ?? string.Empty, StringComparison.Ordinal);
    }
}

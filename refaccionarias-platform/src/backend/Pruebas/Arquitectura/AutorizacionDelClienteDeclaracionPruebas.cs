using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Datos;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// IT-1003 (PS-30, SPEC-TAL-002 §9 punto 12, BR-INV-001): la declaración de tablas no concede Actualizar ni Borrar sobre la autorización del cliente del taller.
/// </summary>
public sealed class AutorizacionDelClienteDeclaracionPruebas
{
    // Literales propios (L4); la tabla debe existir en la declaración (no vale que falte) y conceder solo Leer e Insertar.
    [Theory]
    [InlineData("tal_autorizacion")]
    [InlineData("tal_autorizacion_linea")]
    [InlineData("tal_presupuesto_linea")]
    [InlineData("tal_presupuesto_linea_impuesto")]
    [InlineData("tal_presupuesto_linea_autorizacion")]
    public void PS30_la_declaracion_solo_concede_leer_e_insertar_en_la_autorizacion_del_cliente(string tabla)
    {
        var declarada = CuentasDeBaseDeDatos.Declaraciones.SelectMany(d => d.Tablas).SingleOrDefault(t => t.Nombre == tabla);

        Assert.NotNull(declarada);
        Assert.Equal(OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar, declarada.Operaciones);
    }
}

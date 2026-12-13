using Plataforma.Taller.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>SPEC-TAL-001 §6.1 puntos 2 y 3, <c>permisos.md</c> §3.4 y <c>catalogo-api.md</c> §7: lo que declara el módulo, con literales de la prueba.</summary>
public sealed class DeclaracionDeTallerPruebas
{
    [Fact]
    public void SPEC_TAL_001_el_modulo_se_llama_tal_y_depende_de_ter_cat_y_ven()
    {
        Assert.Equal("tal", DeclaracionTaller.Declaracion.Codigo);
        Assert.Equal(["ter", "cat", "ven"], DeclaracionTaller.Declaracion.Dependencias);
        Assert.Equal(["aut", "inv"], IntegracionesOpcionalesDeTaller.SiFalta.Keys.Order(StringComparer.Ordinal));
        Assert.All(IntegracionesOpcionalesDeTaller.SiFalta.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
    }

    [Fact]
    public void NFR_PRO_04_solo_tal_orden_evento_es_de_solo_insercion_y_el_borrador_es_lo_unico_que_se_borra()
    {
        var tablas = TablasDeTaller.Declaracion.Tablas.ToDictionary(t => t.Nombre);

        Assert.Equal(
            [
                "tal_actividad", "tal_actividad_tramo", "tal_asignacion", "tal_autorizacion", "tal_autorizacion_linea", "tal_bahia", "tal_cierre", "tal_cierre_linea", "tal_cita", "tal_consumo_no_cobrado", "tal_control_calidad", "tal_control_calidad_prueba", "tal_entrega", "tal_entrega_refaccion", "tal_garantia", "tal_hallazgo", "tal_linea_surtido", "tal_lista_verificacion", "tal_lista_verificacion_punto", "tal_orden", "tal_orden_evento",
                "tal_orden_linea", "tal_pertenencia", "tal_presupuesto", "tal_presupuesto_linea", "tal_presupuesto_linea_autorizacion", "tal_presupuesto_linea_impuesto", "tal_recepcion", "tal_recepcion_borrador",
                "tal_recepcion_campo", "tal_sustitucion", "tal_sustitucion_impuesto", "tal_tecnico", "tal_verificacion_respuesta",
            ],
            tablas.Keys.Order(StringComparer.Ordinal));
        // IT-498: la autorización del cliente y las copias del presupuesto enviado también son de solo inserción (SPEC-TAL-002 §9); IT-523, las entregas y devoluciones de refacciones; IT-528, las sustituciones; IT-536, el control de calidad; IT-538, las líneas del cierre (el cierre cambia de estado desde IT-539); IT-553, la entrega y las garantías.
        Assert.Equal(
            ["tal_autorizacion", "tal_autorizacion_linea", "tal_cierre_linea", "tal_consumo_no_cobrado", "tal_control_calidad", "tal_control_calidad_prueba", "tal_entrega", "tal_entrega_refaccion", "tal_garantia", "tal_orden_evento", "tal_presupuesto_linea", "tal_presupuesto_linea_autorizacion", "tal_presupuesto_linea_impuesto",
                "tal_sustitucion", "tal_sustitucion_impuesto"],
            tablas.Values.Where(t => t.Operaciones == (Plataforma.Compartido.Datos.OperacionesDeTabla.Leer | Plataforma.Compartido.Datos.OperacionesDeTabla.Insertar)).Select(t => t.Nombre).Order(StringComparer.Ordinal));
        Assert.Equal(["tal_recepcion_borrador"], tablas.Values.Where(t => (t.Operaciones & Plataforma.Compartido.Datos.OperacionesDeTabla.Borrar) != 0).Select(t => t.Nombre));
    }
}

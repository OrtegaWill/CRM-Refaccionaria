using Plataforma.Compartido.Datos;

namespace Plataforma.Automotriz.Contratos;

/// <summary>
/// Tablas del módulo AUT y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// </summary>
public static class TablasDeAutomotriz
{
    public static DeclaracionDeTablas Declaracion { get; } = new("aut",
    [
        new("aut_aplicacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("aut_cerrojo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar), // se toma con «ON DUPLICATE KEY UPDATE» (IT-065)
        new("aut_configuracion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("aut_marca_vehiculo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true), // la carga de paquete las escribe con un SQL armado con el nombre de la tabla
        new("aut_modelo_vehiculo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true), // la carga de paquete las escribe con un SQL armado con el nombre de la tabla
        new("aut_numero_alterno", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("aut_parte_referencia", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("aut_referencia_cruzada", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("aut_regla_normalizacion", OperacionesDeTabla.Leer),
        new("aut_sinonimo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("aut_tipo_parte", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("aut_unidad_vehiculo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("aut_version_catalogo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("aut_version_error", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("aut_version_marca", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("aut_version_pendiente", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // DEC-213 (C-01): lo no versionado que se aplica al activar
        new("aut_vinculo_concepto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
    ]);
}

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

    ]);
}

namespace Plataforma.Compartido.Datos;

/// <summary>Lo que la cuenta de operar puede hacer en una tabla (IT-055, modelo-fisico.md §6). Leer siempre se concede.</summary>
[Flags]
public enum OperacionesDeTabla
{
    Ninguna = 0,
    Leer = 1,
    Insertar = 2,
    Actualizar = 4,
    Borrar = 8,
}

/// <summary>Una tabla y sus operaciones. <paramref name="NoContrastable"/>: la escribe el ORM o un SQL armado con el nombre de la tabla, así que no se contrasta con el SQL escrito a mano.</summary>
public sealed record TablaDeclarada(string Nombre, OperacionesDeTabla Operaciones, bool NoContrastable = false);

/// <summary>Las tablas de un módulo y las operaciones que su código necesita (una declaración por módulo; la concede <see cref="ConcesionDePrivilegios"/>).</summary>
public sealed record DeclaracionDeTablas(string Modulo, IReadOnlyList<TablaDeclarada> Tablas);

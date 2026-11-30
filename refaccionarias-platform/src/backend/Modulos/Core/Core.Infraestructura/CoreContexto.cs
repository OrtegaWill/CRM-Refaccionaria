using Microsoft.EntityFrameworkCore;

namespace Plataforma.Core.Infraestructura;

/// <summary>
/// Contexto de datos del módulo CORE. Todavía sin tablas: las nueve de CORE entran con el código que las usa
/// (regla 4 del flujo de implementación).
/// </summary>
public sealed class CoreContexto(DbContextOptions<CoreContexto> opciones) : DbContext(opciones);

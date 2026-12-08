namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Los datos maestros DEMO por rutas reales (SPEC-DEMO-001 §4). Se completa por módulo.</summary>
public static class Maestros
{
    public static Task CargarAsync(ContextoDeGeneracion c, CancellationToken cancelacion)
    {
        _ = (c, cancelacion);
        return Task.CompletedTask;
    }
}

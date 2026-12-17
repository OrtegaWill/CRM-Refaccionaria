namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Los datos maestros de la demostración por rutas reales (SPEC-DEMO-001 §4), en el orden de las dependencias entre módulos.</summary>
public static class Maestros
{
    public static async Task CargarAsync(ContextoDeGeneracion c, CancellationToken cancelacion)
    {
        _ = cancelacion;
        await MaestrosDeCore.CargarAsync(c);
        await MaestrosDeCatalogo.CargarAsync(c);
        await MaestrosDeTerceros.CargarAsync(c);
        await MaestrosDeInventario.CargarAsync(c);
        await MaestrosDeOperacion.CargarAsync(c);
        await MaestrosDeTaller.CargarAsync(c);
        await MaestrosDeFiscal.CargarAsync(c);
        await MaestrosDePantallas.CargarAsync(c);
    }
}

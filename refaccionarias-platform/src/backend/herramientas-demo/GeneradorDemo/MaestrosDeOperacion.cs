namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>POS: cajas ligadas a sus PCs; CRM: etapas del embudo (SPEC-DEMO-001 §4).</summary>
public static class MaestrosDeOperacion
{
    private static readonly (string Nombre, int Orden, int Probabilidad, string Tipo)[] Etapas =
    [
        ("DEMO Nuevo", 1, 10, "abierta"),
        ("DEMO Contactado", 2, 25, "abierta"),
        ("DEMO Cotizado", 3, 50, "abierta"),
        ("DEMO Negociación", 4, 75, "abierta"),
        ("DEMO Ganada", 5, 100, "ganada"),
        ("DEMO Perdida", 6, 0, "perdida"),
    ];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        foreach (var (clave, nombre, pc) in new[] { ("C1", "DEMO Caja 1", "DEMO Caja 1"), ("C2", "DEMO Caja 2", "DEMO Caja 2") })
        {
            await c.Api.PostAsync("pos.caja." + clave, "/pos/cajas", new { clave, nombre, dispositivoId = c.Ids["pc." + pc] }, c.Admin);
        }

        c.Contar("pos.cajas", 2);

        foreach (var (nombre, orden, probabilidad, tipo) in Etapas)
        {
            await c.Api.PostAsync("crm.etapa." + orden, "/crm/etapas", new { nombre, orden, probabilidadBase = probabilidad, tipo }, c.Admin);
        }

        c.Contar("crm.etapas", Etapas.Length);
        await MaestrosDeAutomotriz.CargarAsync(c);
    }
}

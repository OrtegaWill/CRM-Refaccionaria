namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>POS: cajas ligadas a sus PCs; VEN: vigencia de cotizaciones (IT-595); CRM: etapas del embudo (SPEC-DEMO-001 §4).</summary>
public static class MaestrosDeOperacion
{
    /// <summary>Nombres de las PCs de las cajas (IT-588: de <c>Datos/textos.json</c>).</summary>
    public static string PcCaja1 => DatosDeLaDemo.Actual.Texto("pcs.caja1");

    public static string PcCaja2 => DatosDeLaDemo.Actual.Texto("pcs.caja2");

    /// <summary>El nombre de la etapa n (0 a 5) del embudo del CRM.</summary>
    public static string Etapa(int n) => DatosDeLaDemo.Actual.Lista("etapasCrm")[n];

    private static readonly (string Nombre, int Orden, int Probabilidad, string Tipo)[] Etapas =
    [
        (Etapa(0), 1, 10, "abierta"),
        (Etapa(1), 2, 25, "abierta"),
        (Etapa(2), 3, 50, "abierta"),
        (Etapa(3), 4, 75, "abierta"),
        (Etapa(4), 5, 100, "ganada"),
        (Etapa(5), 6, 0, "perdida"),
    ];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        foreach (var (clave, nombre, pc) in new[] { ("C1", "Caja 1", PcCaja1), ("C2", "Caja 2", PcCaja2) })
        {
            await c.Api.PostAsync("pos.caja." + clave, "/pos/cajas", new { clave, nombre, dispositivoId = c.Ids["pc." + pc] }, c.Admin);
        }

        c.Contar("pos.cajas", 2);

        // IT-595: vigencia de las cotizaciones de mostrador (dato de la demo; sin ella VEN no cotiza).
        await MaestrosDeCore.Parametro(c, "ven.cotizacion_vigencia_dias", "empresa", Historial.OperacionesDeCotizacion.VigenciaDias);

        foreach (var (nombre, orden, probabilidad, tipo) in Etapas)
        {
            await c.Api.PostAsync("crm.etapa." + orden, "/crm/etapas", new { nombre, orden, probabilidadBase = probabilidad, tipo }, c.Admin);
        }

        c.Contar("crm.etapas", Etapas.Length);
        await MaestrosDeAutomotriz.CargarAsync(c);
    }
}

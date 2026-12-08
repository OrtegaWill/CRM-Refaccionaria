namespace Plataforma.Herramientas.PreparadorDemo;

/// <summary>Entrada del preparador. No usa instrucciones de nivel superior para no chocar con el <c>Program</c> del servidor que referencia.</summary>
public static class Entrada
{
    /// <summary>SPEC-DEMO-001 §6.4: <c>preparar --manifiesto &lt;archivo&gt;</c>; la configuración, la del servicio instalado (entorno).</summary>
    public static Task<int> Main(string[] args) => Preparador.EjecutarAsync(args, Console.Out, Console.Error);
}

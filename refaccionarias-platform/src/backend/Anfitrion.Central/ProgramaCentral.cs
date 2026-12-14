namespace Plataforma.Anfitrion.Central;

/// <summary>Punto de entrada del central. Sin clase <c>Program</c> global, para no chocar con la de la sucursal en las pruebas.</summary>
public static class ProgramaCentral
{
    public static async Task<int> Main(string[] args)
    {
        if (ComandosDelCentral.EsComando(args))
        {
            return await ComandosDelCentral.EjecutarAsync(args, Console.Out, Console.Error);
        }

        var aplicacion = AnfitrionCentral.Construir(WebApplication.CreateBuilder(args));
        await aplicacion.RunAsync();
        return 0;
    }
}

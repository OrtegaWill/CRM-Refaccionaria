using Plataforma.Anfitrion.Sucursal;
using Plataforma.Anfitrion.Sucursal.Comandos;

// Los comandos del servidor (codigo-primera-pc, desbloquear-usuario) corren en este mismo ejecutable y no abren el servidor HTTP.
if (ComandosDelServidor.EsComando(args))
{
    return await ComandosDelServidor.EjecutarAsync(args, Console.Out, Console.Error);
}

var constructor = WebApplication.CreateBuilder(args);
var aplicacion = AnfitrionSucursal.Construir(constructor, ModulosDeSucursal.Todos);
await aplicacion.RunAsync();
return 0;

/// <summary>Necesario para que las pruebas de integración levanten el anfitrión.</summary>
public partial class Program;

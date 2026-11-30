using Plataforma.Anfitrion.Sucursal;

var constructor = WebApplication.CreateBuilder(args);
var aplicacion = AnfitrionSucursal.Construir(constructor, ModulosDeSucursal.Todos);
await aplicacion.RunAsync();

/// <summary>Necesario para que las pruebas de integración levanten el anfitrión.</summary>
public partial class Program;

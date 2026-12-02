using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Casos.ModuloNuevo;

/// <summary>
/// Un módulo nuevo completo para demostrar el criterio 1 de IT-037: una ruta de lectura, una de escritura idempotente, dos permisos y una migración, y todo lo que
/// hay que declarar para las pruebas que cuentan está en esta carpeta (<see cref="CuentasDelModuloNuevo"/> se descubre por reflexión). Ningún archivo compartido
/// se edita. Las banderas lo estropean a propósito para las mutaciones.
/// </summary>
public sealed class ModuloNuevoDePrueba(bool rutaSinAcceso = false, bool escrituraSinIdempotencia = false, bool rutaDeMas = false) : IModulo
{
    public const string Codigo = "nuevo";

    /// <summary>El guion de la única migración del módulo.</summary>
    public const string Guion = "CREATE TABLE nuevo_cosa (id BINARY(16) NOT NULL PRIMARY KEY);\n";

    public ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        [],
        [new PermisoDeclarado("nuevo.cosa.leer", "Leer cosas"), new PermisoDeclarado("nuevo.cosa.crear", "Crear cosas")]);

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/cosa", () => "ok").ConPermiso("nuevo.cosa.leer");
        var escritura = grupo.MapPost("/cosa", () => "ok").ConPermiso("nuevo.cosa.crear");
        if (!escrituraSinIdempotencia)
        {
            escritura.Idempotente();
        }

        if (rutaSinAcceso)
        {
            grupo.MapGet("/sin-permiso", () => "ok");
        }

        if (rutaDeMas)
        {
            grupo.MapGet("/otra", () => "ok").ConPermiso("nuevo.cosa.leer");
        }
    }
}

/// <summary>Las cuentas del módulo nuevo, en su carpeta: se descubren sin tocar ninguna lista compartida.</summary>
public sealed record CuentasDelModuloNuevo() : CuentasDelModulo(
    ModuloNuevoDePrueba.Codigo,
    Rutas: 2,
    Permisos: 2,
    Migraciones: ["0001_crea_cosa:" + LectorGuiones.Huella(ModuloNuevoDePrueba.Guion)[..ReglasArquitectura.LargoDeHuellaDeclarada]]);

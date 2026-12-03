using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>Ayudas de las pruebas de AUT. Todo dato es inventado y evidente (Marca de prueba, PRB-0001); los normalizados se escriben a mano, con literales propios.</summary>
internal static class EscenarioAutomotriz
{
    public const string Revisar = "aut.compatibilidad.revisar";

    public const string Importar = "aut.catalogo.importar";

    /// <summary>Permiso con que se leen la navegación y los tipos de parte (SPEC-AUT-001 §5.1: el de CAT).</summary>
    public const string ConsultarNavegacion = "cat.producto.consultar";

    public static readonly string[] Todos = [.. new[] { Revisar, Importar, ConsultarNavegacion }.Concat(EscenarioCatalogo.TodosLosPermisos).Concat(EscenarioTerceros.Todos).Distinct()];

    public static async Task<string> AdminAutAsync(this EscenarioDeSesion e, string nombre = "admin", params string[] permisos)
    {
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos.Length == 0 ? Todos : permisos);
        return await e.TokenDeAsync(nombre);
    }

    private static string Id(Guid? g) => g is null ? "NULL" : $"UUID_TO_BIN('{g}')";

    private static string Empresa(Guid? g) => Id(g);

    public static async Task<Guid> MarcaAsync(this EscenarioDeSesion e, string clave, string nombre, Guid? empresa)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync($"INSERT INTO aut_marca_vehiculo (id, empresa_id, clave, nombre, creado_en) VALUES ({Id(id)}, {Empresa(empresa)}, '{clave}', '{nombre}', UTC_TIMESTAMP(3))");
        return id;
    }

    public static async Task<Guid> ModeloAsync(this EscenarioDeSesion e, Guid marca, string clave, string nombre, Guid? empresa)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync($"INSERT INTO aut_modelo_vehiculo (id, empresa_id, marca_id, clave, nombre, creado_en) VALUES ({Id(id)}, {Empresa(empresa)}, {Id(marca)}, '{clave}', '{nombre}', UTC_TIMESTAMP(3))");
        return id;
    }

    public static async Task<Guid> ConfiguracionAsync(this EscenarioDeSesion e, Guid modelo, int anio, string? motor, Guid? empresa, string region = "MX")
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            $"INSERT INTO aut_configuracion (id, empresa_id, modelo_id, anio, motor, region, creado_en) VALUES ({Id(id)}, {Empresa(empresa)}, {Id(modelo)}, {anio}, {(motor is null ? "NULL" : $"'{motor}'")}, '{region}', UTC_TIMESTAMP(3))");
        return id;
    }

    public static async Task<Guid> TipoParteAsync(this EscenarioDeSesion e, string clave, string nivel, bool dependeDeMotor, Guid? padre = null, Guid? empresa = null)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            $"INSERT INTO aut_tipo_parte (id, empresa_id, clave, nombre, nivel, padre_id, depende_de_motor, creado_en) VALUES ({Id(id)}, {Empresa(empresa)}, '{clave}', 'Tipo {clave}', '{nivel}', {Id(padre)}, {(dependeDeMotor ? 1 : 0)}, UTC_TIMESTAMP(3))");
        return id;
    }

    public static async Task<Guid> ParteAsync(this EscenarioDeSesion e, string numero, string normalizado, Guid tipo, Guid? empresa = null, string? marca = null)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            $"INSERT INTO aut_parte_referencia (id, empresa_id, numero, numero_normalizado, marca_parte, descripcion, tipo_parte_id, creado_en) VALUES ({Id(id)}, {Empresa(empresa)}, '{numero}', '{normalizado}', {(marca is null ? "NULL" : $"'{marca}'")}, 'Parte de prueba {numero}', {Id(tipo)}, UTC_TIMESTAMP(3))");
        return id;
    }

    /// <summary>Una aplicación escrita directo en la base (de una versión o manual), para probar qué es efectiva.</summary>
    public static async Task<Guid> AplicacionDirectaAsync(
        this EscenarioDeSesion e, Guid parte, Guid configuracion, Guid tipo, Guid? empresa, string estado = "vigente", Guid? versionId = null, int? desde = null, int? hasta = null, string posicion = "delantera", string lado = "ambos")
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO aut_aplicacion (id, empresa_id, parte_referencia_id, configuracion_id, tipo_parte_id, posicion, lado, fuente, estado, version_catalogo_id, version_desde, version_hasta, creado_en) "
            + $"VALUES ({Id(id)}, {Empresa(empresa)}, {Id(parte)}, {Id(configuracion)}, {Id(tipo)}, '{posicion}', '{lado}', 'Fuente de prueba', '{estado}', {Id(versionId)}, {(desde is null ? "NULL" : desde.ToString())}, {(hasta is null ? "NULL" : hasta.ToString())}, UTC_TIMESTAMP(3))");
        return id;
    }

    public static async Task<Guid> VersionAsync(this EscenarioDeSesion e, int numero, string estado, Guid? empresa)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync($"INSERT INTO aut_version_catalogo (id, empresa_id, numero, estado, nombre_archivo, hash, creado_en) VALUES ({Id(id)}, {Empresa(empresa)}, {numero}, '{estado}', 'paquete-de-prueba.csv', '{new string('a', 64)}', UTC_TIMESTAMP(3))");
        return id;
    }

    public static string[] Claves(this JsonElement objeto) => [.. objeto.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal)];

    public static Task<RespuestaHttp> ConClaveAsync(this EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, object? cuerpo, string clave) =>
        e.EnviarAsync(metodo, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, [("Idempotency-Key", clave)]);

    public static void Es(this RespuestaHttp r, HttpStatusCode estado, string? codigo = null)
    {
        Assert.True(r.Estado == estado, r.Texto);
        if (codigo is not null)
        {
            Assert.Equal(codigo, r.Codigo);
        }
    }
}

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// Primera configuración, PCs y sesión del administrador por el mecanismo vigente (SPEC-DEMO-001 R1 a y b, instalacion-reloj-y-activacion §4).
/// La configuración y el código de la primera PC son los servicios de aplicación que usan los comandos del ejecutable, invocados en proceso.
/// </summary>
public static class PreparacionDeSesion
{
    public static async Task PrepararAsync(ContextoDeGeneracion c, CancellationToken cancelacion)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();

        // 1. Primera configuración (idempotente: repetirla no cambia nada).
        var datos = new DatosDePrimeraConfiguracion(
            Generador.NombreDeLaOrganizacion, Generador.RazonSocial, Generador.RfcDePrueba, Generador.CodigoDeSucursal, Generador.NombreDeLaSucursal,
            "America/Mexico_City", DatosDeLaDemo.Actual.Acceso(Generador.AdminNombreAcceso), DatosDeLaDemo.Actual.Persona(Generador.AdminNombreAcceso), "MXN", true);
        var configurada = await alcance.ServiceProvider.GetRequiredService<PrimeraConfiguracion>().EjecutarAsync(datos, cancelacion);
        if (!configurada.EsCorrecto)
        {
            throw new FallaDeRutaException("primera-configuracion", "PrimeraConfiguracion", HttpStatusCode.UnprocessableEntity, configurada.Error!.Codigo);
        }

        var config = configurada.Valor;
        c.OrganizacionId = config.OrganizacionId;
        c.EmpresaId = config.EmpresaId;
        c.SucursalId = config.SucursalId;
        c.Registro.Escribir("primera-configuracion", "PrimeraConfiguracion", config.YaEstabaConfigurado ? "ya-existia" : "creada", 0);

        // Sin contraseña temporal (la base ya estaba configurada): el administrador pide una nueva por el caso de uso de restablecer contraseña,
        // la misma excepción cerrada que el preparador (R1 b, DEMO-D4); la temporal solo vive en memoria.
        var temporal = config.ContrasenaTemporal;
        if (temporal is null)
        {
            var administrador = await BuscarAdministradorAsync(c.Cadena, config.AdminNombreAcceso, cancelacion);
            var restablecida = await alcance.ServiceProvider.GetRequiredService<RestablecerContrasena>()
                .EjecutarAsync(config.OrganizacionId, config.EmpresaId, administrador, OrigenDelCambio.Anonimo, cancelacion);
            if (!restablecida.EsCorrecto)
            {
                throw new FallaDeRutaException("reanudar-administrador", "RestablecerContrasena", HttpStatusCode.UnprocessableEntity, restablecida.Error!.Codigo);
            }

            temporal = restablecida.Valor.ContrasenaTemporal;
            c.Registro.Escribir("reanudar-administrador", "RestablecerContrasena", "ok", 0);
        }

        c.Secretos.Agregar(temporal);

        // 2. La PC del generador: código de la primera PC (servicio del comando) y activación por la ruta real con un par en memoria.
        // El nombre de una PC es único en la sucursal y la llave de la corrida anterior ya no existe: cada corrida registra su propia PC del generador.
        var anteriores = await ContarGeneradoresAsync(c.Cadena, cancelacion);
        var nombreDelGenerador = anteriores == 0 ? Generador.NombreDelGenerador : $"{Generador.NombreDelGenerador} {(anteriores + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        var primera = await alcance.ServiceProvider.GetRequiredService<GenerarCodigoDeLaPrimeraPc>()
            .EjecutarAsync(nombreDelGenerador, "administracion", Generador.CodigoDeSucursal, confirmar: true, cancelacion);
        if (!primera.EsCorrecto || primera.Valor.Pc is not { } pcDelCodigo)
        {
            throw new FallaDeRutaException("codigo-primera-pc", "GenerarCodigoDeLaPrimeraPc", HttpStatusCode.UnprocessableEntity, primera.Error?.Codigo ?? primera.Valor.Rechazo.ToString());
        }

        c.Secretos.Agregar(pcDelCodigo.Codigo);
        c.Registro.Escribir("codigo-primera-pc", "GenerarCodigoDeLaPrimeraPc", "ok", 0);
        var generador = await ActivarAsync(c, pcDelCodigo.DispositivoId, nombreDelGenerador, pcDelCodigo.Codigo, "pc.generador");

        // 3. Sesión del administrador y cambio de la contraseña temporal por una aleatoria en memoria.
        var (sesion, debeCambiar) = await c.Api.IniciarSesionAsync("sesion.admin", config.AdminNombreAcceso, temporal, generador);
        if (debeCambiar)
        {
            var nueva = c.ContrasenaAleatoria();
            await c.Api.EnviarAsync(HttpMethod.Post, "sesion.admin.contrasena", "/core/sesiones/contrasena", new { contrasenaActual = temporal, contrasenaNueva = nueva }, sesion);
            (sesion, _) = await c.Api.IniciarSesionAsync("sesion.admin.nueva", config.AdminNombreAcceso, nueva, generador);
        }

        c.Admin = sesion;

        // Las PCs del generador de corridas anteriores ya no tienen llave: se revocan por la ruta real. Queda activa solo la de esta corrida.
        foreach (var anterior in (await Ayudas.ListarTodoAsync(c, "pc.generadores", "/syn/dispositivos")).Where(f => Generador.EsPcDelGenerador(f.Cadena("nombre")) && f.IdDe() != generador.Id && f.Cadena("estado") == "activa"))
        {
            await c.Api.PostAsync("pc.revocar." + anterior.Cadena("nombre"), $"/syn/dispositivos/{anterior.IdDe()}/revocar", new { version = anterior.Version() }, c.Admin, idempotente: false);
        }

        // 4. Las PCs de la demostración (se dan de alta y se activan igual; sus llaves se descartan al terminar).
        var existentes = await NombresDeDispositivosAsync(c);
        foreach (var (nombreExistente, idExistente) in existentes)
        {
            c.Ids["pc." + nombreExistente] = idExistente;
        }
        foreach (var (nombre, tipo) in new[] { (MaestrosDeOperacion.PcCaja1, "caja"), (MaestrosDeOperacion.PcCaja2, "caja"), (DatosDeLaDemo.Actual.Texto("pcs.mostrador"), "mostrador") })
        {
            if (existentes.ContainsKey(nombre))
            {
                continue;
            }

            var alta = await c.Api.EnviarAsync(HttpMethod.Post, "pc.alta." + nombre, "/syn/dispositivos", new { nombre, tipo }, c.Admin);
            var codigo = await c.Api.EnviarAsync(HttpMethod.Post, "pc.codigo." + nombre, $"/syn/dispositivos/{alta.Id}/codigo", new { }, c.Admin);
            var texto = c.Secretos.Agregar(codigo.TextoDe("codigo")!);
            using var pc = await ActivarAsync(c, alta.Id, nombre, texto, "pc.activacion." + nombre);
            c.Ids["pc." + nombre] = alta.Id;
        }

        c.Ids["pc." + nombreDelGenerador] = generador.Id;
        c.Contar("syn.dispositivos", c.Ids.Keys.Count(k => k.StartsWith("pc.", StringComparison.Ordinal)));
    }

    private static async Task<PcEnMemoria> ActivarAsync(ContextoDeGeneracion c, Guid dispositivoId, string nombre, string codigo, string paso)
    {
        var clave = PcEnMemoria.NuevaClave();
        var pc = new PcEnMemoria(dispositivoId, nombre, clave);
        await c.Api.EnviarAsync(
            HttpMethod.Post, paso, "/syn/activacion",
            new { codigo, clavePublica = new { kty = "EC", crv = "P-256", x = pc.X, y = pc.Y }, descripcion = new { nombre, navegador = "GeneradorDemo", sistema = "Generador" } });
        return pc;
    }

    private static async Task<Dictionary<string, Guid>> NombresDeDispositivosAsync(ContextoDeGeneracion c)
    {
        var lista = await c.Api.GetAsync("pc.listar", "/syn/dispositivos", c.Admin);
        var nombres = new Dictionary<string, Guid>(StringComparer.Ordinal);
        if (lista.Cuerpo is { } cuerpo)
        {
            var filas = cuerpo.ValueKind == JsonValueKind.Array ? cuerpo : cuerpo.TryGetProperty("datos", out var d) ? d : default;
            if (filas.ValueKind == JsonValueKind.Array)
            {
                foreach (var fila in filas.EnumerateArray())
                {
                    if (fila.Cadena("nombre") is { } texto)
                    {
                        nombres[texto] = fila.IdDe();
                    }
                }
            }
        }

        return nombres;
    }

    private static async Task<long> ContarGeneradoresAsync(string cadena, CancellationToken cancelacion)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        await using var comando = new MySqlCommand("SELECT COUNT(*) FROM syn_dispositivo WHERE nombre REGEXP @n", conexion);
        comando.Parameters.AddWithValue("@n", "^" + Generador.NombreDelGenerador + "( [0-9]+)?$");
        return Convert.ToInt64(await comando.ExecuteScalarAsync(cancelacion), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<Guid> BuscarAdministradorAsync(string cadena, string nombreAcceso, CancellationToken cancelacion)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        await using var comando = new MySqlCommand("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = @n", conexion);
        comando.Parameters.AddWithValue("@n", nombreAcceso);
        return Guid.Parse((string)(await comando.ExecuteScalarAsync(cancelacion))!);
    }

    public static async Task TerminarAsync(ContextoDeGeneracion c, CancellationToken cancelacion)
    {
        _ = cancelacion;
        await c.Api.EnviarAsync(HttpMethod.Delete, "sesion.admin.cerrar", "/core/sesiones", null, c.Admin, exigirExito: false);
        c.Admin.Pc.Dispose();
    }
}

using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MySqlConnector;
using Plataforma.Compartido.Migraciones;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Anfitrion.Central;

/// <summary>
/// Comandos del servidor central (SPEC-SYN-003 §11). <c>crear-operador --correo C --organizacion ID</c> migra lo pendiente y emite una invitación de un solo uso
/// para la primera cuenta del portal; el código se muestra una sola vez y solo se guarda su resumen. La organización debe existir (el operador vive en ella).
/// <c>invitar-administrador --correo C (--organizacion ID | --nombre N)</c> (IT-614, D1) emite la invitación del primer administrador de una organización;
/// con <c>--nombre</c> crea la organización si no hay otra con ese nombre. Con <c>--ficha -</c> (IT-727c) lee de la entrada estándar la ficha de adopción
/// de la sucursal y crea la organización con su identificador; excluye <c>--organizacion</c> y <c>--nombre</c>.
/// IT-713 (SPEC-INS-002): <c>crear-operador --correo C --organizacion-nombre N</c> crea la organización si no hay otra con ese nombre; <c>migrar</c> migra con la
/// cuenta de migrar y concede a la de la aplicación; <c>registrar-respaldo --resultado correcto|fallido [--instantanea ARCHIVO]</c> avanza <c>purgable_hasta</c>.
/// </summary>
public static class ComandosDelCentral
{
    public const string ComandoCrearOperador = "crear-operador";
    public const string ComandoInvitarAdministrador = "invitar-administrador";
    public const string ComandoMigrar = "migrar";
    public const string ComandoRegistrarRespaldo = "registrar-respaldo";

    /// <summary>La cuenta de migrar (la misma clave que la sucursal, <c>CuentasDeBaseDeDatos.CadenaMigrar</c>; el central no referencia la sucursal).</summary>
    public const string CadenaMigrar = "Plataforma:BaseDatos:CadenaConexionMigrar";

    /// <summary>La cuenta de la aplicación, a la que se conceden privilegios cuando la cadena principal ya es la de migrar (la pone el comando <c>migrar</c>).</summary>
    public const string CadenaOperar = "Plataforma:BaseDatos:CadenaConexionOperar";

    public const int Correcto = 0;
    public const int Fallido = 1;
    public const int UsoIncorrecto = 2;

    public static bool EsComando(string[] args) =>
        args is { Length: > 0 } && args[0] is ComandoCrearOperador or ComandoInvitarAdministrador or ComandoMigrar or ComandoRegistrarRespaldo;

    public static Task<int> EjecutarAsync(
        string[] args, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar = null, CancellationToken cancelacion = default) =>
        EjecutarAsync(args, Console.In, salida, errores, configurar, cancelacion);

    /// <summary>Como la anterior, con la entrada estándar de la que se lee la ficha de adopción.</summary>
    public static async Task<int> EjecutarAsync(
        string[] args, TextReader entrada, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar = null, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(errores);
        if (EsComando(args) && args[0] == ComandoMigrar)
        {
            return await MigrarAsync(args, errores, salida, configurar, cancelacion);
        }

        if (EsComando(args) && args[0] == ComandoRegistrarRespaldo)
        {
            return await RegistrarRespaldoAsync(args, salida, errores, configurar, cancelacion);
        }

        string? correo = null;
        Guid? organizacion = null;
        string? nombre = null;
        var conFicha = false;
        var administrador = EsComando(args) && args[0] == ComandoInvitarAdministrador;
        var valido = EsComando(args) && args.Length % 2 == 1;
        for (var i = 1; valido && i < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--correo":
                    correo = args[i + 1];
                    break;
                case "--organizacion" when Guid.TryParse(args[i + 1], out var id):
                    organizacion = id;
                    break;
                case "--nombre" when administrador:
                case "--organizacion-nombre" when !administrador:
                    nombre = args[i + 1];
                    break;
                case "--ficha" when administrador && args[i + 1] == "-":
                    conFicha = true;
                    break;
                default:
                    valido = false;
                    break;
            }
        }

        // Exactamente uno de: identificador, nombre o ficha.
        if (!valido || correo is null || (organizacion is null ? 0 : 1) + (nombre is null ? 0 : 1) + (conFicha ? 1 : 0) != 1)
        {
            await errores.WriteLineAsync(administrador
                ? "Uso: " + ComandoInvitarAdministrador + " --correo <correo> (--organizacion <id> | --nombre <nombre> | --ficha - < ficha.json)"
                : "Uso: " + ComandoCrearOperador + " --correo <correo> (--organizacion <id> | --organizacion-nombre <nombre>)");
            return UsoIncorrecto;
        }

        FichaDeAdopcion? ficha = null;
        if (conFicha && !FichaDeAdopcion.TryLeer(await entrada.ReadToEndAsync(cancelacion), out ficha))
        {
            // Nada de la ficha se escribe en la salida ni en el registro.
            var error = AdoptarSucursal.FichaNoValida();
            await errores.WriteLineAsync(error.Codigo + ": " + error.Detalle[0].Mensaje);
            return Fallido;
        }

        return await EjecutarSeguroAsync(
            "No se pudo emitir la invitación: ", () => EmitirInvitacionAsync(correo, organizacion, nombre, ficha, administrador, salida, errores, configurar, cancelacion), errores);
    }

    /// <summary>
    /// Ninguna falla sale sin filtrar (IT-784, SPEC-INS-002 §3): lo que el cuerpo deje escapar sale con <see cref="Fallido"/> y el mensaje de <see cref="MensajeSeguro"/>, sin pila ni
    /// excepción interna. La cancelación no es una falla del comando y se propaga.
    /// </summary>
    private static async Task<int> EjecutarSeguroAsync(string prefijo, Func<Task<int>> cuerpo, TextWriter errores)
    {
        try
        {
            return await cuerpo();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await errores.WriteLineAsync(prefijo + MensajeSeguro(ex));
            return Fallido;
        }
    }

    private static async Task<int> EmitirInvitacionAsync(
        string correo, Guid? organizacion, string? nombre, FichaDeAdopcion? ficha, bool administrador, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar, CancellationToken cancelacion)
    {
        var constructor = WebApplication.CreateBuilder();
        constructor.Configuration["Logging:LogLevel:Default"] = "Warning";
        configurar?.Invoke(constructor);
        await using var aplicacion = AnfitrionCentral.Construir(constructor);

        // El comando no arranca el anfitrión: valida aquí las llaves del portal, igual que el arranque (IT-606).
        try
        {
            _ = aplicacion.Services.GetRequiredService<IOptions<OpcionesDelPortal>>().Value;
        }
        catch (OptionsValidationException)
        {
            await errores.WriteLineAsync(OpcionesDelPortal.MensajeSinLlaves);
            return Fallido;
        }

        if (await MigrarOVerificarAsync(aplicacion, errores, cancelacion) is { } falla)
        {
            return falla;
        }

        await using var alcance = aplicacion.Services.CreateAsyncScope();
        Plataforma.Compartido.Resultado<InvitacionEmitida> resultado;
        if (!administrador && nombre is not null)
        {
            // El correo se valida antes de crear nada: una organización sin operador no se deja a medias por un correo malo.
            if (!CuentaDelPortal.TieneForma(CuentaDelPortal.Normalizar(correo)))
            {
                await errores.WriteLineAsync("Correo no válido.");
                return Fallido;
            }

            if (await alcance.ServiceProvider.GetRequiredService<IRepositorioOrganizaciones>().ExisteNombreAsync(nombre.Trim(), cancelacion))
            {
                await errores.WriteLineAsync("Ya existe una organización con ese nombre: use --organizacion <id>.");
                return Fallido;
            }

            var creada = await alcance.ServiceProvider.GetRequiredService<RegistrarOrganizacion>().EjecutarAsync(nombre, OrigenDelCambio.Anonimo, cancelacion);
            if (!creada.EsCorrecto)
            {
                await errores.WriteLineAsync(creada.Error!.Codigo + ": " + creada.Error.Mensaje);
                return Fallido;
            }

            await salida.WriteLineAsync("Organización creada: " + creada.Valor.Id);
            resultado = await alcance.ServiceProvider.GetRequiredService<CrearOperador>().EjecutarAsync(correo, creada.Valor.Id, cancelacion);
        }
        else if (!administrador)
        {
            resultado = await alcance.ServiceProvider.GetRequiredService<CrearOperador>().EjecutarAsync(correo, organizacion!.Value, cancelacion);
        }
        else if (ficha is not null)
        {
            var adopcion = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().DesdeFichaAsync(correo, ficha.Organizacion, cancelacion);
            if (adopcion is { EsCorrecto: true, Valor.Creada: true })
            {
                await salida.WriteLineAsync("Organización creada: " + ficha.Organizacion.Id);
            }
            else if (adopcion.EsCorrecto)
            {
                // El resumen de la ficha no prueba de dónde viene: quien ejecuta el comando confirma que la organización es la del cliente.
                await salida.WriteLineAsync(
                    "AVISO: la organización " + ficha.Organizacion.Id + " ya existía: no se creó nada y esta invitación da acceso de administrador a ella. "
                    + "La ficha no prueba su origen: confirme que la organización es la del cliente antes de entregar la invitación.");
            }

            resultado = adopcion.EsCorrecto ? Plataforma.Compartido.Resultado.Correcto(adopcion.Valor.Invitacion) : Plataforma.Compartido.Resultado.Fallo<InvitacionEmitida>(adopcion.Error!);
        }
        else if (organizacion is { } existente)
        {
            resultado = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, existente, null, cancelacion);
        }
        else
        {
            var nueva = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().ConOrganizacionNuevaAsync(correo, nombre, cancelacion);
            if (nueva.EsCorrecto)
            {
                await salida.WriteLineAsync("Organización creada: " + nueva.Valor.OrganizacionId);
            }

            resultado = nueva.EsCorrecto ? Plataforma.Compartido.Resultado.Correcto(nueva.Valor.Invitacion) : Plataforma.Compartido.Resultado.Fallo<InvitacionEmitida>(nueva.Error!);
        }

        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync(resultado.Error!.Codigo + ": " + resultado.Error.Mensaje);
            return Fallido;
        }

        await salida.WriteLineAsync("Invitación de un solo uso (se muestra una vez): " + resultado.Valor.Codigo);
        await salida.WriteLineAsync("Vence: " + resultado.Valor.VenceEn.ToString("u", System.Globalization.CultureInfo.InvariantCulture));
        return Correcto;
    }

    /// <summary>
    /// Arranca las migraciones del central (lo configurado: aplicar o solo verificar) y traduce sus fallas a un mensaje sin cadenas de conexión.
    /// Devuelve el código de salida si falló, o nulo.
    /// </summary>
    private static async Task<int?> MigrarOVerificarAsync(WebApplication aplicacion, TextWriter errores, CancellationToken cancelacion)
    {
        try
        {
            foreach (var migraciones in aplicacion.Services.GetServices<IHostedService>().OfType<MigracionesDelCentral>())
            {
                await migraciones.StartAsync(cancelacion);
            }

            return null;
        }
        catch (Exception ex) when (ex is MigracionInvalidaException or MigracionModificadaException or InvalidOperationException or MySqlException)
        {
            await errores.WriteLineAsync("Las migraciones del central fallaron: " + MensajeSeguro(ex));
            return Fallido;
        }
    }

    private static readonly string[] FormasDeLaCadena =
        ["Pwd=", "Password", "Server=", "Host=", "Data Source=", "Uid=", "User Id=", "UserID=", "User=", "Username=", "Database=", "Initial Catalog=", "Addr=", "Address=", "Network Address=", "Port="];

    /// <summary>
    /// Nunca deja pasar una cadena de conexión: un mensaje que mencione usuario, contraseña, servidor o base en cualquiera de las formas que acepta MySqlConnector se reemplaza por uno
    /// genérico. De una excepción que no es de la base ni de las migraciones solo sale el nombre de su tipo: no se sabe qué lleva su mensaje. Pública solo para su prueba (IT-784).
    /// </summary>
    public static string MensajeSeguro(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        if (ex is not (MySqlException or InvalidOperationException or MigracionInvalidaException or MigracionModificadaException))
        {
            return ex.GetType().Name + " (detalle omitido).";
        }

        var mensaje = ex is MySqlException m ? $"la base rechazó la operación (código {(int)m.ErrorCode})." : ex.Message;
        var normalizado = Regex.Replace(mensaje, @"\s*=\s*", "=", RegexOptions.None, TimeSpan.FromSeconds(1));
        return FormasDeLaCadena.Any(f => normalizado.Contains(f, StringComparison.OrdinalIgnoreCase)) ? "revise la configuración de la base." : mensaje;
    }

    /// <summary><c>migrar</c> (SPEC-INS-002 §3): sin opciones; aplica lo pendiente con la cuenta de migrar y concede a la de la aplicación.</summary>
    private static async Task<int> MigrarAsync(string[] args, TextWriter errores, TextWriter salida, Action<WebApplicationBuilder>? configurar, CancellationToken cancelacion)
    {
        if (args.Length != 1)
        {
            await errores.WriteLineAsync("Uso: " + ComandoMigrar + " (sin opciones)");
            return UsoIncorrecto;
        }

        return await EjecutarSeguroAsync("Las migraciones del central fallaron: ", () => MigrarCuerpoAsync(errores, salida, configurar, cancelacion), errores);
    }

    private static async Task<int> MigrarCuerpoAsync(TextWriter errores, TextWriter salida, Action<WebApplicationBuilder>? configurar, CancellationToken cancelacion)
    {
        var constructor = WebApplication.CreateBuilder();
        constructor.Configuration["Logging:LogLevel:Default"] = "Warning";
        configurar?.Invoke(constructor);
        // El comando existe para migrar: aplica lo pendiente aunque el servicio esté configurado para solo verificar, y solo él.
        constructor.Configuration["Plataforma:Migraciones:EjecutarAlArrancar"] = "true";
        var migrar = constructor.Configuration[CadenaMigrar];
        if (!string.IsNullOrWhiteSpace(migrar))
        {
            constructor.Configuration[CadenaOperar] = constructor.Configuration[Plataforma.Compartido.Configuracion.ClavesConfiguracion.CadenaConexion];
            constructor.Configuration[Plataforma.Compartido.Configuracion.ClavesConfiguracion.CadenaConexion] = migrar;
        }

        await using var aplicacion = AnfitrionCentral.Construir(constructor);
        if (await MigrarOVerificarAsync(aplicacion, errores, cancelacion) is { } falla)
        {
            return falla;
        }

        await salida.WriteLineAsync("Migraciones al día.");
        return Correcto;
    }

    /// <summary><c>registrar-respaldo</c> (SPEC-INS-002 §2.1): con un respaldo verificado avanza <c>purgable_hasta</c>; con uno fallido no avanza nada.</summary>
    private static async Task<int> RegistrarRespaldoAsync(string[] args, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar, CancellationToken cancelacion)
    {
        const string Uso = "Uso: " + ComandoRegistrarRespaldo + " --resultado correcto|fallido [--instantanea <archivo>]";
        string? resultado = null;
        string? archivo = null;
        var valido = args.Length % 2 == 1;
        for (var i = 1; valido && i < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--resultado" when args[i + 1] is "correcto" or "fallido":
                    resultado = args[i + 1];
                    break;
                case "--instantanea":
                    archivo = args[i + 1];
                    break;
                default:
                    valido = false;
                    break;
            }
        }

        if (!valido || resultado is null || (resultado == "correcto" && string.IsNullOrWhiteSpace(archivo)))
        {
            await errores.WriteLineAsync(Uso);
            return UsoIncorrecto;
        }

        if (resultado == "fallido")
        {
            await salida.WriteLineAsync("Respaldo fallido: no se avanzó nada.");
            return Correcto;
        }

        return await EjecutarSeguroAsync("No se pudo registrar el respaldo: ", () => RegistrarInstantaneaAsync(archivo!, salida, errores, configurar, cancelacion), errores);
    }

    private static async Task<int> RegistrarInstantaneaAsync(string archivo, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar, CancellationToken cancelacion)
    {
        // Se valida todo antes de escribir: una línea mala no deja nada a medias.
        var lineas = new List<LineaDeRespaldo>();
        string[] texto;
        try
        {
            texto = await File.ReadAllLinesAsync(archivo, cancelacion);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await errores.WriteLineAsync("No se pudo leer la instantánea.");
            return UsoIncorrecto;
        }

        for (var n = 0; n < texto.Length; n++)
        {
            if (string.IsNullOrWhiteSpace(texto[n]))
            {
                continue;
            }

            if (LineaDeInstantanea(texto[n]) is not { } linea)
            {
                await errores.WriteLineAsync($"Línea {n + 1} de la instantánea no válida: se espera SUCURSAL(32 hexadecimales)<TAB>época<TAB>recibido_hasta.");
                return UsoIncorrecto;
            }

            lineas.Add(linea);
        }

        var constructor = WebApplication.CreateBuilder();
        constructor.Configuration["Logging:LogLevel:Default"] = "Warning";
        configurar?.Invoke(constructor);
        await using var aplicacion = AnfitrionCentral.Construir(constructor);
        try
        {
            await using var alcance = aplicacion.Services.CreateAsyncScope();
            var caso = ActivatorUtilities.CreateInstance<RegistrarRespaldoDelCentral>(alcance.ServiceProvider);
            var resumen = await caso.EjecutarAsync(lineas, cancelacion);
            await salida.WriteLineAsync($"Respaldo registrado: {resumen.Avanzaron} sucursales avanzaron, {resumen.SinCambio} sin cambio.");
            return Correcto;
        }
        catch (Exception ex) when (ex is MySqlException or InvalidOperationException)
        {
            await errores.WriteLineAsync("No se pudo registrar el respaldo: " + MensajeSeguro(ex));
            return Fallido;
        }
    }

    private static LineaDeRespaldo? LineaDeInstantanea(string linea)
    {
        var partes = linea.TrimEnd('\r').Split('\t');
        return partes.Length == 3 && partes[0].Length == 32 && partes[0].All(char.IsAsciiHexDigit)
            && int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var epoca) && epoca >= 1
            && long.TryParse(partes[2], NumberStyles.None, CultureInfo.InvariantCulture, out var recibido)
            ? new LineaDeRespaldo(partes[0], epoca, recibido)
            : null;
    }
}

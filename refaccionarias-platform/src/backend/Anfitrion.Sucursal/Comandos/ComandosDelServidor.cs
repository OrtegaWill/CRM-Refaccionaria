using System.Globalization;
using Microsoft.Extensions.Logging.Console;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;
using OrigenDelCambio = Plataforma.Core.Dominio.OrigenDelCambio;
using SucursalDeCore = Plataforma.Core.Dominio.Sucursal;

namespace Plataforma.Anfitrion.Sucursal.Comandos;

/// <summary>
/// Comandos del servidor, en el mismo ejecutable que el servidor y sin abrir el servidor HTTP (SPEC-SYN-001 §6.1.5, ADR-016 punto 9,
/// DEC-101). Quien los corre ya tiene acceso al servidor, así que no hay sesión ni permiso. Funcionan en Windows y en Linux y no usan
/// la red: solo la base de la sucursal. Hacen las mismas verificaciones de arranque que el servidor (configuración, esquema).
/// <list type="bullet">
/// <item><c>codigo-primera-pc --nombre &lt;n&gt; --tipo &lt;t&gt; [--sucursal &lt;código&gt;] [--confirmar]</c></item>
/// <item><c>desbloquear-usuario --nombre-acceso &lt;n&gt;</c></item>
/// <item><c>migrar</c>: aplica las migraciones pendientes y termina; para el instalador, que no arranca con <c>EjecutarAlArrancar</c> activo (SPEC-INS-001).</item>
/// <item><c>primera-configuracion --organizacion &lt;n&gt; --empresa &lt;razón social&gt; --rfc &lt;r&gt; --sucursal-codigo &lt;c&gt; --sucursal-nombre &lt;n&gt; --zona &lt;IANA&gt;
/// --admin-nombre-acceso &lt;u&gt; --admin-nombre &lt;n&gt; [--moneda &lt;ISO&gt;] [--precios-con-impuesto &lt;true|false&gt;]</c>: crea la organización, la empresa, la sucursal y
/// el primer administrador, sin repetir lo que ya existe; muestra la contraseña temporal una sola vez, en la consola.</item>
/// <item><c>aplicar-recuperacion [--confirmar-salto-de-folios --operador &lt;nombre&gt; --motivo &lt;texto&gt;]</c> (IT-912, Q-131): aplica lo recuperado del central. Sin la opción no
/// salta folios: si hiciera falta, sale con 3. Con ella solo salta exactamente lo que otra persona firmó en la sucursal (BR-CORE-004, DEC-346).</item>
/// <item><c>verificar-datos</c>: tras migrar o restaurar, comprueba saldos, folios y referencias huérfanas de cada módulo que ofrece verificación; solo lee. Sale con 0 si pasa y 1 si falla.</item>
/// <item><c>registrar-respaldo --resultado correcto|fallido --inicio &lt;ISO 8601&gt; --fin &lt;ISO 8601&gt; [--detalle &lt;texto&gt;]</c>: guarda la ejecución de la tarea <c>respaldo</c>
/// que corrió el guion de respaldo fuera del servidor (SPEC-CORE-002 §8, DEC-121); no abre HTTP.</item>
/// <item><c>cargar-catalogos-fiscales &lt;zip&gt; [--reactivar]</c>: carga la versión de los catálogos del SAT que viaja en el ZIP (SPEC-FIS-001 §6.1 punto 15). Repetir el mismo archivo no cambia
/// nada; si falla, la versión anterior sigue vigente. Sin <c>--reactivar</c> (así lo llama el instalador) no reactiva una versión reemplazada ni reemplaza la vigente por una publicación
/// anterior; no abre HTTP.</item>
/// <item><c>marca-instalacion leer</c> | <c>marca-instalacion fijar [--tipo productiva|demo] [--catalogos no_solicitados|cargados|pendientes]</c> (IT-489, DEC-257 y DEC-258): lee o fija la marca
/// de la instalación y escribe <c>tipo=…</c> y <c>catalogos=…</c>; un valor inválido sale con 2 sin escribir. Un <c>cargar-catalogos-fiscales</c> correcto pasa «pendientes» a «cargados».</item>
/// <item><c>subir-linea-base</c> | <c>abandonar-linea-base</c> (IT-727b, DEC-265): con un enlace «adoptar», sube la historia previa como línea base (reanudable; sale con 0 solo si el central la aceptó,
/// y entonces el envío empieza en corte + 1) o abandona la preparada. Mientras no se acepta, el envío sigue retenido.</item>
/// <item><c>ficha-de-adopcion</c> (IT-727c, SPEC-SYN-002 §8.6 paso 1): antes de enlazar, escribe en la salida la ficha (solo ASCII, sin secretos) con los identificadores y datos
/// de la organización, la empresa y la sucursal de este servidor; los avisos van a la salida de errores. Solo lee.</item>
/// <item><c>conciliar-base [--cadena-conexion &lt;c&gt;] [--desde &lt;f&gt; --hasta &lt;f&gt;] [--sucursal &lt;código&gt;] [--contra &lt;archivo&gt;]</c> (IT-836, SPEC-SYN-002 §8.10): calcula sobre otra base (una restaurada)
/// los totales de la conciliación diaria y los emite en JSON; con <c>--contra</c> los compara con los de otra corrida y sale con 1 si difieren. Solo lee la base alterna; su cadena nunca se imprime.</item>
/// </list>
/// Códigos de salida: 0 correcto; 1 la regla lo rechazó; 2 uso incorrecto; 3 pide confirmación (<c>--confirmar</c>); 4 ya estaba configurado (no se cambió nada).
/// </summary>
public static class ComandosDelServidor
{
    public const string PrimeraPc = "codigo-primera-pc";
    public const string DesbloquearUsuario = "desbloquear-usuario";
    public const string Migrar = "migrar";
    public const string PrimeraConfiguracion = "primera-configuracion";
    public const string RegistrarRespaldo = "registrar-respaldo";
    public const string CargarCatalogosFiscales = "cargar-catalogos-fiscales";
    public const string VerificarLosDatos = "verificar-datos";
    public const string EnlazarCentral = "enlazar-central";
    public const string MarcaInstalacion = "marca-instalacion";
    public const string NuevaEpoca = "nueva-epoca";
    public const string RecuperarDelCentral = "recuperar-del-central";
    public const string AplicarRecuperacion = "aplicar-recuperacion";
    public const string SubirLaLineaBase = "subir-linea-base";
    public const string AbandonarLaLineaBase = "abandonar-linea-base";
    public const string ConciliarLaBase = "conciliar-base";
    public const string FichaDeLaAdopcion = "ficha-de-adopcion";

    private const string OpcionDeConfirmarSalto = "--confirmar-salto-de-folios";

    public const int Correcto = 0;
    public const int Rechazado = 1;
    public const int UsoIncorrecto = 2;
    public const int NecesitaConfirmacion = 3;
    public const int YaConfigurado = 4;

    /// <summary>Categoría con la que los comandos dejan su rastro en el registro del servidor.</summary>
    public const string CategoriaDeRegistro = "Plataforma.Comandos";

    public static bool EsComando(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Length > 0 && args[0] is PrimeraPc or DesbloquearUsuario or Migrar or PrimeraConfiguracion or RegistrarRespaldo or CargarCatalogosFiscales or VerificarLosDatos or EnlazarCentral or MarcaInstalacion or NuevaEpoca or RecuperarDelCentral or AplicarRecuperacion or SubirLaLineaBase or AbandonarLaLineaBase or ConciliarLaBase or FichaDeLaAdopcion;
    }

    /// <param name="args">El comando y sus opciones.</param>
    /// <param name="salida">Donde se escribe el resultado.</param>
    /// <param name="errores">Donde se escriben los errores.</param>
    /// <param name="configurar">Ajuste de la configuración antes de construir el anfitrión (las pruebas la dan en memoria).</param>
    /// <param name="cancelacion">Cancelación del comando.</param>
    public static Task<int> EjecutarAsync(
        string[] args, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar = null, CancellationToken cancelacion = default)
    {
        var ejecutar = () => DespacharAsync(args, salida, errores, configurar, cancelacion);
        // IT-836: de conciliar-base no sale ninguna excepción; su mensaje o su pila pueden traer (parte de) la cadena.
        return args is [ConciliarLaBase, ..] ? ConciliarBase.SinRevelarAsync(errores, ejecutar) : ejecutar();
    }

    private static async Task<int> DespacharAsync(
        string[] args, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(errores);
        if (!EsComando(args))
        {
            await errores.WriteLineAsync("Comando desconocido. Comandos: " + PrimeraPc + ", " + DesbloquearUsuario + ", " + Migrar + ", " + PrimeraConfiguracion + ", " + RegistrarRespaldo + ", " + CargarCatalogosFiscales + ", " + VerificarLosDatos + ", " + EnlazarCentral + ", " + NuevaEpoca + ", " + RecuperarDelCentral + ", " + AplicarRecuperacion + ", " + SubirLaLineaBase + ", " + AbandonarLaLineaBase + ", " + ConciliarLaBase + ", " + FichaDeLaAdopcion + ".");
            return UsoIncorrecto;
        }

        var comando = args[0];
        // El único comando con un argumento sin nombre: la ruta del ZIP.
        var reactivar = comando == CargarCatalogosFiscales && args.Length == 3 && args[2] == "--reactivar";
        var zip = comando == CargarCatalogosFiscales && (args.Length == 2 || reactivar) && !args[1].StartsWith("--", StringComparison.Ordinal) ? args[1] : null;
        // marca-instalacion lleva su subcomando (leer | fijar) como primer argumento sin nombre.
        var subcomando = comando == MarcaInstalacion && args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal) ? args[1] : null;
        var opciones = LeerOpciones(args.AsSpan(comando == CargarCatalogosFiscales ? args.Length : subcomando is null ? 1 : 2), out var errorDeUso);
        // IT-836: ese error repite el argumento, que en conciliar-base puede ser la cadena sin el nombre de su opción.
        errorDeUso = comando == ConciliarLaBase && errorDeUso is not null ? ConciliarBase.ArgumentosNoValidos : errorDeUso;
        if (comando == CargarCatalogosFiscales && string.IsNullOrWhiteSpace(zip))
        {
            errorDeUso = "Falta la ruta del ZIP, y no admite otros argumentos que --reactivar después de ella.";
        }

        if (errorDeUso is null)
        {
            errorDeUso = comando switch
            {
                PrimeraPc => ValidarPrimeraPc(opciones),
                Migrar or VerificarLosDatos or FichaDeLaAdopcion => Desconocidas(opciones, []),
                PrimeraConfiguracion => ValidarPrimeraConfiguracion(opciones),
                RegistrarRespaldo => ValidarRespaldo(opciones),
                CargarCatalogosFiscales => null,
                MarcaInstalacion => ValidarMarca(subcomando, opciones),
                EnlazarCentral => Falta(opciones, "--url") ?? Falta(opciones, "--codigo") ?? Desconocidas(opciones, ["--url", "--codigo"]),
                AplicarRecuperacion => ValidarAplicacionDeRecuperacion(opciones),
                RecuperarDelCentral or SubirLaLineaBase or AbandonarLaLineaBase => Desconocidas(opciones, []),
                ConciliarLaBase => ConciliarBase.Validar(opciones),
                NuevaEpoca => Desconocidas(opciones, ["--epoca"]) ?? (opciones.TryGetValue("--epoca", out var epoca) && !EpocaValida(epoca) ? "La época debe ser un número entero mayor que 1." : null),
                _ => ValidarDesbloqueo(opciones),
            };
        }

        if (errorDeUso is not null)
        {
            await errores.WriteLineAsync(errorDeUso);
            await errores.WriteLineAsync(Uso(comando));
            return UsoIncorrecto;
        }

        // Sin argumentos: las opciones del comando no son configuración del anfitrión.
        var constructor = WebApplication.CreateBuilder();
        constructor.Configuration["Logging:LogLevel:Default"] = "Warning";
        constructor.Configuration[$"Logging:LogLevel:{CategoriaDeRegistro}"] = "Information";
        configurar?.Invoke(constructor);
        if (comando == ConciliarLaBase)
        {
            // Todo el proceso lee la base alterna (IT-836); la de la sucursal no se abre. La cadena no se registra ni se imprime.
            constructor.Configuration[ClavesConfiguracion.CadenaConexion] = ConciliarBase.CadenaAlterna(opciones);
        }

        if (comando == FichaDeLaAdopcion)
        {
            // La salida estándar es solo la ficha (se redirige a un archivo): el registro del servidor va a la salida de errores.
            constructor.Services.Configure<ConsoleLoggerOptions>(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        }

        // Un comando no carga catálogos por su cuenta al arrancar: chocaría con la carga que se le pide, o la cortaría al terminar.
        constructor.Configuration["Plataforma:Fiscal:CatalogosZip"] = string.Empty;
        if (comando == Migrar)
        {
            // El comando existe para migrar: aplica lo pendiente aunque el servidor esté configurado para solo verificar (ADR-014 D5).
            constructor.Configuration["Plataforma:Migraciones:EjecutarAlArrancar"] = "true";
        }

        if (comando is Migrar or PrimeraConfiguracion)
        {
            // Con dos cuentas (IT-055) estos comandos trabajan con la de migrar; la de operar queda solo para saber a quién conceder.
            var migrar = constructor.Configuration[CuentasDeBaseDeDatos.CadenaMigrar];
            if (!string.IsNullOrWhiteSpace(migrar))
            {
                constructor.Configuration[CuentasDeBaseDeDatos.CadenaOperar] = constructor.Configuration[ClavesConfiguracion.CadenaConexion];
                constructor.Configuration[ClavesConfiguracion.CadenaConexion] = migrar;
            }
        }

        await using var anfitrion = AnfitrionSucursal.Construir(constructor, ModulosDeSucursal.Todos);

        try
        {
            // Solo las verificaciones y migraciones de la plataforma; no se inicia el servidor HTTP.
            // Para verificar datos, conciliar y emitir la ficha solo corre la comprobación de la configuración: las demás tareas de arranque escriben (permisos, migraciones, colas).
            foreach (var servicio in anfitrion.Services.GetServices<IHostedService>().Where(s => s.GetType().Namespace?.StartsWith("Plataforma.", StringComparison.Ordinal) == true
                && (comando is not (VerificarLosDatos or ConciliarLaBase or FichaDeLaAdopcion) || s is VerificadorArranque)))
            {
                await servicio.StartAsync(cancelacion);
            }

            if (comando is VerificarLosDatos or FichaDeLaAdopcion)
            {
                await VerificarDatos.VerificarEsquemaAsync(anfitrion.Services, cancelacion);
            }
        }
        catch (MigracionInvalidaException ex) when (comando == VerificarLosDatos)
        {
            await salida.WriteLineAsync("FALLA esquema: " + ex.Message);
            return Rechazado;
        }
        catch (MigracionInvalidaException ex) when (comando == FichaDeLaAdopcion)
        {
            await errores.WriteLineAsync("No se emitió la ficha: el esquema de la base no está al día. " + ex.Message);
            return Rechazado;
        }
        catch (ArranqueInvalidoException ex)
        {
            await errores.WriteLineAsync("El servidor no está bien configurado: " + string.Join(" | ", ex.Problemas));
            return Rechazado;
        }
        catch (Exception ex) when (comando == AplicarRecuperacion && ex is not OperationCanceledException)
        {
            // Falló al arrancar: la corrida no había empezado, con la opción o sin ella.
            return await RecuperacionInterrumpidaAsync(ex, "Esta corrida no llegó a aplicar nada", errores);
        }

        await using var alcance = anfitrion.Services.CreateAsyncScope();
        var registro = alcance.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(CategoriaDeRegistro);
        switch (comando)
        {
            case Migrar:
                registro.LogInformation("Comando {Comando}: migraciones al día", Migrar);
                await salida.WriteLineAsync("Migraciones al día.");
                return Correcto;
            case VerificarLosDatos:
                var codigo = await VerificarDatos.EjecutarAsync(alcance.ServiceProvider, salida, cancelacion);
                registro.LogInformation("Comando {Comando}: terminó con código {Codigo}", VerificarLosDatos, codigo);
                return codigo;
            case FichaDeLaAdopcion:
                return await EjecutarFichaDeAdopcionAsync(alcance.ServiceProvider, salida, errores, cancelacion);
            case ConciliarLaBase:
                return await ConciliarBase.EjecutarAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion);
            case RegistrarRespaldo:
                return await EjecutarRespaldoAsync(alcance.ServiceProvider, opciones, salida, registro, cancelacion);
            case CargarCatalogosFiscales:
                return await EjecutarCargaDeCatalogosAsync(alcance.ServiceProvider, zip!, reactivar, salida, errores, registro, cancelacion);
            case PrimeraConfiguracion:
                return await EjecutarPrimeraConfiguracionAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion);
            case MarcaInstalacion:
                return await EjecutarMarcaAsync(alcance.ServiceProvider, subcomando!, opciones, salida, errores, registro, cancelacion);
            case EnlazarCentral:
                return await EjecutarEnlaceAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion);
            case NuevaEpoca:
                return await EjecutarNuevaEpocaAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion);
            case RecuperarDelCentral:
                return await EjecutarRecuperacionAsync(alcance.ServiceProvider, salida, errores, registro, cancelacion);
            case AplicarRecuperacion:
                return await EjecutarAplicacionDeRecuperacionAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion);
            case SubirLaLineaBase:
                return await EjecutarSubidaDeLineaBaseAsync(alcance.ServiceProvider, salida, errores, registro, cancelacion);
            case AbandonarLaLineaBase:
                return await EjecutarAbandonoDeLineaBaseAsync(alcance.ServiceProvider, salida, registro, cancelacion);
            case PrimeraPc:
                return await EjecutarPrimeraPcAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion);
            default:
                return await EjecutarDesbloqueoAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion);
        }
    }

    /// <summary>
    /// <c>ficha-de-adopcion</c> (SPEC-SYN-002 §8.6 paso 1; IT-727c, SC-041): la ficha de la sucursal que ya opera, para que el central tome sus identificadores. Solo lee. La ficha va a
    /// la salida y los avisos a la de errores; nada de ella se escribe en el registro. Se niega (1) si la base no sabe cuál es su sucursal, si no tiene organización, si la sucursal no
    /// está activa, si ya hay un enlace vigente o si sus datos no los aceptaría el central.
    /// </summary>
    private static async Task<int> EjecutarFichaDeAdopcionAsync(IServiceProvider servicios, TextWriter salida, TextWriter errores, CancellationToken cancelacion)
    {
        var resultado = await servicios.GetRequiredService<IConexionOperacion>().EjecutarAsync(ct => LeerFichaDeAdopcionAsync(servicios, ct), cancelacion);
        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync($"No se emitió la ficha ({resultado.Error!.Codigo}): {resultado.Error.Mensaje}");
            foreach (var detalle in resultado.Error.Detalle)
            {
                await errores.WriteLineAsync($"  {detalle.Campo}: {detalle.Mensaje}");
            }

            return Rechazado;
        }

        await salida.WriteLineAsync(resultado.Valor.Escribir());
        await errores.WriteLineAsync(
            "Ficha de adopción emitida; no se cambió nada. Péguela en el portal del central («Adoptar sucursal existente»). Desde que la adopte hasta que se acepte la línea base, "
            + "no capture nada en el portal para esa empresa, tampoco catálogo ni precios.");
        return Correcto;
    }

    private static async Task<Resultado<FichaDeAdopcion>> LeerFichaDeAdopcionAsync(IServiceProvider servicios, CancellationToken cancelacion)
    {
        var identidad = await servicios.GetRequiredService<IIdentidadDelServidor>().LeerAsync(cancelacion);
        if (!identidad.EsCorrecto)
        {
            return Resultado.Fallo<FichaDeAdopcion>(identidad.Error!);
        }

        if (identidad.Valor is not { OrganizacionId: { } organizacionId, EmpresaId: { } empresaId } propia
            || await servicios.GetRequiredService<IRepositorioOrganizaciones>().BuscarAsync(organizacionId, cancelacion) is not { } organizacion
            || await servicios.GetRequiredService<IRepositorioEmpresas>().BuscarAsync(organizacionId, empresaId, cancelacion) is not { } empresa
            || await servicios.GetRequiredService<IRepositorioSucursales>().BuscarAsync(empresaId, propia.SucursalId, cancelacion) is not { } sucursal)
        {
            return Resultado.Fallo<FichaDeAdopcion>(ErroresCore.NoExiste("Organización"));
        }

        if (sucursal.Estado != EstadoSucursal.Activa)
        {
            return Resultado.Fallo<FichaDeAdopcion>(ErroresCore.TransicionInvalida("adoptar", SucursalDeCore.NombreDeEstado(sucursal.Estado)));
        }

        if (await servicios.GetRequiredService<IPropiedadDeLosDatos>().LoAdministraElCentralAsync(empresaId, cancelacion))
        {
            return Resultado.Fallo<FichaDeAdopcion>(ErroresSincronizacion.YaEnlazada());
        }

        // Las mismas reglas con las que el central la creará: mejor decirlo aquí que al pegar la ficha.
        var ahora = servicios.GetRequiredService<IReloj>().Ahora;
        var comoEmpresa = Empresa.Crear(
            empresa.Id, organizacion.Id, empresa.RazonSocial, empresa.IdentificadorFiscal, empresa.Moneda, empresa.ZonaHoraria, empresa.PreciosConImpuesto, ahora, OrigenDelCambio.Anonimo);
        var comoSucursal = SucursalDeCore.Crear(sucursal.Id, empresa.Id, sucursal.Codigo, sucursal.Nombre, ahora, OrigenDelCambio.Anonimo, sucursal.ZonaHoraria);
        if (!comoEmpresa.EsCorrecto || !comoSucursal.EsCorrecto)
        {
            return Resultado.Fallo<FichaDeAdopcion>(ErroresCore.DatosInvalidos([.. comoEmpresa.Error?.Detalle ?? [], .. comoSucursal.Error?.Detalle ?? []]));
        }

        return Resultado.Correcto(new FichaDeAdopcion(
            new OrganizacionDeLaFicha(organizacion.Id, organizacion.Nombre),
            new EmpresaDeLaFicha(empresa.Id, empresa.RazonSocial, empresa.IdentificadorFiscal, empresa.Moneda, empresa.ZonaHoraria, empresa.PreciosConImpuesto),
            new SucursalDeLaFicha(sucursal.Id, sucursal.Codigo, sucursal.Nombre, sucursal.ZonaHoraria)));
    }

    private static async Task<int> EjecutarCargaDeCatalogosAsync(
        IServiceProvider servicios, string ruta, bool reactivar, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        if (!File.Exists(ruta))
        {
            await errores.WriteLineAsync("No existe el archivo de catálogos: " + ruta);
            return Rechazado;
        }

        await using var archivo = File.OpenRead(ruta);
        var cargador = servicios.GetRequiredService<CargadorDeCatalogos>();
        var resultado = reactivar ? await cargador.CargarAsync(archivo, null, cancelacion) : await cargador.CargarSinReactivarAsync(archivo, cancelacion);
        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync($"No se cargaron los catálogos ({resultado.Error!.Codigo}): {resultado.Error.Mensaje}");
            return Rechazado;
        }

        // IT-489 (DEC-258): una carga correcta quita la marca «catálogos SAT pendientes» que dejó un fallo del instalador; con otra marca no toca nada.
        _ = await servicios.GetRequiredService<IMarcaDeInstalacion>().CatalogosCargadosAsync(cancelacion);
        var carga = resultado.Valor;
        registro.LogInformation("Comando {Comando}: {Filas} filas; sin cambios: {SinCambios}", CargarCatalogosFiscales, carga.Filas, carga.SinCambios);
        await salida.WriteLineAsync(
            !carga.SinCambios ? $"Catálogos cargados: {carga.Filas.ToString(CultureInfo.InvariantCulture)} filas."
            : carga.Estado == "vigente" ? "Esos catálogos ya estaban cargados. No se cambió nada."
            : "Esos catálogos son anteriores a los vigentes o ya fueron reemplazados. No se cambió nada; para volver a ellos agregue --reactivar.");
        return Correcto;
    }

    private static string? ValidarMarca(string? subcomando, Dictionary<string, string?> opciones) => subcomando switch
    {
        "leer" => Desconocidas(opciones, []),
        "fijar" => Desconocidas(opciones, ["--tipo", "--catalogos"])
            ?? (opciones.Count == 0 ? "Indique --tipo y/o --catalogos." : null)
            ?? (opciones.Values.Any(string.IsNullOrWhiteSpace) ? "Una opción no lleva valor." : null),
        _ => "Falta el subcomando: leer o fijar.",
    };

    private static async Task<int> EjecutarMarcaAsync(
        IServiceProvider servicios, string subcomando, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var marca = servicios.GetRequiredService<IMarcaDeInstalacion>();
        if (subcomando == "fijar")
        {
            var fijada = await marca.FijarAsync(opciones.GetValueOrDefault("--tipo"), opciones.GetValueOrDefault("--catalogos"), cancelacion);
            if (!fijada.EsCorrecto)
            {
                await errores.WriteLineAsync(fijada.Error!.Mensaje + " " + string.Join(" ", fijada.Error.Detalle.Select(d => d.Mensaje)));
                await errores.WriteLineAsync(Uso(MarcaInstalacion));
                return UsoIncorrecto;
            }

            registro.LogInformation("Comando {Comando}: {Resultado}", MarcaInstalacion, fijada.Valor ? "marca cambiada" : "sin cambios");
        }

        var actual = await marca.LeerAsync(cancelacion);
        await salida.WriteLineAsync("tipo=" + actual.Tipo);
        await salida.WriteLineAsync("catalogos=" + actual.Catalogos);
        return Correcto;
    }

    private static async Task<int> EjecutarRespaldoAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, ILogger registro, CancellationToken cancelacion)
    {
        var correcta = opciones["--resultado"] == "correcto";
        var inicio = FechaIso(opciones["--inicio"])!.Value;
        var fin = FechaIso(opciones["--fin"])!.Value;
        await servicios.GetRequiredService<ITareasProgramadas>().RegistrarAsync(
            ConsultarEstadoDeRespaldo.Tarea, correcta, opciones.GetValueOrDefault("--detalle"), inicio, fin, cancelacion);
        registro.LogInformation("Comando {Comando}: respaldo {Resultado} registrado", RegistrarRespaldo, opciones["--resultado"]);
        await salida.WriteLineAsync("Respaldo registrado: " + opciones["--resultado"] + ".");
        return Correcto;
    }

    private static DateTimeOffset? FechaIso(string? texto) =>
        DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind | DateTimeStyles.AssumeUniversal, out var fecha) ? fecha : null;

    private static string? ValidarRespaldo(Dictionary<string, string?> opciones)
    {
        var error = Falta(opciones, "--resultado") ?? Falta(opciones, "--inicio") ?? Falta(opciones, "--fin") ?? Desconocidas(opciones, ["--resultado", "--inicio", "--fin", "--detalle"]);
        if (error is not null)
        {
            return error;
        }

        if (opciones["--resultado"] is not ("correcto" or "fallido"))
        {
            return "--resultado debe ser correcto o fallido.";
        }

        if (FechaIso(opciones["--inicio"]) is not { } inicio || FechaIso(opciones["--fin"]) is not { } fin)
        {
            return "--inicio y --fin deben ser fechas ISO 8601.";
        }

        return fin < inicio ? "--fin no puede ser anterior a --inicio." : null;
    }

    private static async Task<int> EjecutarPrimeraConfiguracionAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var precios = !opciones.TryGetValue("--precios-con-impuesto", out var texto) || !bool.TryParse(texto, out var valor) || valor;
        if (opciones.TryGetValue("--precios-con-impuesto", out var crudo) && !bool.TryParse(crudo, out _))
        {
            await errores.WriteLineAsync("--precios-con-impuesto debe ser true o false.");
            return UsoIncorrecto;
        }

        var datos = new DatosDePrimeraConfiguracion(
            opciones["--organizacion"], opciones["--empresa"], opciones["--rfc"], opciones["--sucursal-codigo"], opciones["--sucursal-nombre"], opciones["--zona"],
            opciones["--admin-nombre-acceso"], opciones["--admin-nombre"], opciones.GetValueOrDefault("--moneda") ?? MonedaPorOmision, precios);
        var resultado = await servicios.GetRequiredService<PrimeraConfiguracion>().EjecutarAsync(datos, cancelacion);
        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync($"No se configuró: {resultado.Error!.Mensaje}");
            foreach (var detalle in resultado.Error.Detalle)
            {
                await errores.WriteLineAsync($"  {detalle.Campo}: {detalle.Mensaje}");
            }

            return Rechazado;
        }

        var r = resultado.Valor;
        if (r.Aviso is not null)
        {
            await salida.WriteLineAsync(r.Aviso);
        }

        if (r.YaEstabaConfigurado)
        {
            await salida.WriteLineAsync($"Ya estaba configurado: organización, empresa, sucursal y administrador «{r.AdminNombreAcceso}» existen. No se cambió nada.");
            return YaConfigurado;
        }

        // La contraseña temporal solo va a la consola de quien lo pidió: nunca al registro del servidor ni a la bitácora.
        registro.LogInformation("Comando {Comando}: configuración creada (organización {Organizacion}, empresa {Empresa}, sucursal {Sucursal})", PrimeraConfiguracion, r.OrganizacionId, r.EmpresaId, r.SucursalId);
        await salida.WriteLineAsync($"Configuración creada. Administrador: {r.AdminNombreAcceso}.");
        if (r.ContrasenaTemporal is not null)
        {
            await salida.WriteLineAsync($"Contraseña temporal: {r.ContrasenaTemporal}");
            await salida.WriteLineAsync($"Vence: {r.VenceEn!.Value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)} (48 horas); debe cambiarla al entrar.");
        }

        return Correcto;
    }

    /// <summary>Moneda de la empresa si no se indica (<c>--moneda</c>): valor por omisión de prueba, pendiente de confirmar con el negocio.</summary>
    public const string MonedaPorOmision = "MXN";

    private static readonly string[] ObligatoriasDePrimeraConfiguracion =
        ["--organizacion", "--empresa", "--rfc", "--sucursal-codigo", "--sucursal-nombre", "--zona", "--admin-nombre-acceso", "--admin-nombre"];

    private static readonly string[] ValidasDePrimeraConfiguracion = [.. ObligatoriasDePrimeraConfiguracion, "--moneda", "--precios-con-impuesto"];

    private static string? ValidarPrimeraConfiguracion(Dictionary<string, string?> opciones) =>
        ObligatoriasDePrimeraConfiguracion.Select(o => Falta(opciones, o)).FirstOrDefault(m => m is not null)
        ?? Desconocidas(opciones, ValidasDePrimeraConfiguracion);

    private static async Task<int> EjecutarPrimeraPcAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var resultado = await servicios.GetRequiredService<GenerarCodigoDeLaPrimeraPc>().EjecutarAsync(
            opciones["--nombre"], opciones["--tipo"], opciones.GetValueOrDefault("--sucursal"), opciones.ContainsKey("--confirmar"), cancelacion);
        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync($"No se registró la PC: {resultado.Error!.Mensaje}");
            foreach (var detalle in resultado.Error.Detalle)
            {
                await errores.WriteLineAsync($"  {detalle.Campo}: {detalle.Mensaje}");
            }

            return Rechazado;
        }

        var primera = resultado.Valor;
        switch (primera.Rechazo)
        {
            case RechazoDePrimeraPc.SinSucursal:
                await errores.WriteLineAsync("No hay una sucursal activa donde registrar la PC (o el código de --sucursal no existe).");
                return Rechazado;
            case RechazoDePrimeraPc.SucursalAmbigua:
                await errores.WriteLineAsync("Hay más de una sucursal activa; indique cuál con --sucursal <código>: " + string.Join(", ", primera.Sucursales) + ".");
                return Rechazado;
            case RechazoDePrimeraPc.NecesitaConfirmacion:
                await errores.WriteLineAsync(
                    "La sucursal ya tiene una PC activa. Si necesita otra PC (por ejemplo, para recuperarse), repita el comando con --confirmar.");
                return NecesitaConfirmacion;
            default:
                break;
        }

        var pc = primera.Pc!;
        // El código en claro solo va a la consola de quien lo pidió, nunca al registro del servidor.
        registro.LogInformation("Comando {Comando}: PC {DispositivoId} ({Nombre}, {Tipo}) registrada en la sucursal {Sucursal}", PrimeraPc, pc.DispositivoId, pc.Nombre, pc.Tipo, pc.SucursalCodigo);
        await salida.WriteLineAsync($"PC registrada: {pc.Nombre} ({pc.Tipo}) en la sucursal {pc.SucursalCodigo}.");
        await salida.WriteLineAsync($"Código de activación: {pc.Codigo}");
        await salida.WriteLineAsync($"Vence: {pc.VenceEn.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)} (15 minutos, un solo uso).");
        return Correcto;
    }

    private static async Task<int> EjecutarDesbloqueoAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var resultado = await servicios.GetRequiredService<DesbloquearDesdeElServidor>().EjecutarAsync(opciones["--nombre-acceso"], cancelacion);
        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync($"No se desbloqueó al usuario: {resultado.Error!.Mensaje}");
            foreach (var detalle in resultado.Error.Detalle)
            {
                await errores.WriteLineAsync($"  {detalle.Campo}: {detalle.Mensaje}");
            }

            return Rechazado;
        }

        var usuario = resultado.Valor;
        registro.LogInformation("Comando {Comando}: usuario {UsuarioId} liberado del bloqueo por intentos", DesbloquearUsuario, usuario.Id);
        await salida.WriteLineAsync($"Usuario {usuario.NombreAcceso} desbloqueado. Sus contadores de intentos quedaron en cero; la contraseña no cambió.");
        return Correcto;
    }

    /// <summary>
    /// <c>enlazar-central --url https://… --codigo &lt;código&gt;</c> (SPEC-SYN-002 §7.1; SYN-01): enlaza este servidor con el central. Con un enlace
    /// vigente se rechaza sin cambiar nada. El código no se escribe en el registro del servidor.
    /// </summary>
    private static async Task<int> EjecutarEnlaceAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var resultado = await servicios.GetRequiredService<EnlazarSucursal>().EjecutarAsync(opciones["--url"], opciones["--codigo"], cancelacion, retenerEnvioSiAdopta: true);
        if (!resultado.EsCorrecto && resultado.Error!.Codigo == ErroresSincronizacion.CodigoIdentidadNoCoincide)
        {
            await errores.WriteLineAsync(
                $"No se enlazó con el central ({resultado.Error.Codigo}): este servidor tiene otra organización, empresa o sucursal que la que el central tiene para ese código. "
                + "No se enlazó nada ni se guardó ninguna llave. Si el central debe usar los identificadores de este servidor, adopte la sucursal antes de enlazar: corra "
                + FichaDeLaAdopcion + ", péguela en el portal del central y genere otro código; vea docs/guias/prueba-central-sucursal.md.");
            return Rechazado;
        }

        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync($"No se enlazó con el central ({resultado.Error!.Codigo}): {resultado.Error.Mensaje}");
            return Rechazado;
        }

        var enlace = resultado.Valor;
        registro.LogInformation("Comando {Comando}: enlace {EnlaceId} con el central {Url}, modo {Modo}", EnlazarCentral, enlace.EnlaceId, enlace.UrlCentral, enlace.Modo);
        await salida.WriteLineAsync($"Sucursal enlazada con el central {enlace.UrlCentral} (enlace {enlace.EnlaceId}, modo {enlace.Modo}, época {enlace.Epoca}).");
        if (enlace.Modo == "adoptar")
        {
            await salida.WriteLineAsync(
                "Siguiente paso: corra subir-linea-base para subir la historia que ya tiene esta sucursal. Mientras tanto no se envían eventos al central (la venta sigue con normalidad); el latido sí sale.");
        }

        return Correcto;
    }

    /// <summary>
    /// <c>subir-linea-base</c> (SPEC-SYN-002 §8.6 pasos 3 a 6; IT-727b, DEC-265): toma la línea base de la historia previa (o reanuda la preparada) y la sube. Sale con 0
    /// solo si el central la aceptó; en cualquier otro caso sale con 1 y el envío sigue retenido. Repetirlo reanuda una subida cortada.
    /// </summary>
    private static async Task<int> EjecutarSubidaDeLineaBaseAsync(IServiceProvider servicios, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var r = await LineaBaseAlAdoptar.EjecutarAsync(
            servicios.GetRequiredService<IConexionOperacion>(), servicios.GetRequiredService<TomarLineaBase>(), servicios.GetRequiredService<SubirLineaBase>(), cancelacion);
        if (r.Error is { } error)
        {
            await errores.WriteLineAsync($"No se subió la línea base ({error.Codigo}): {error.Mensaje}");
            return Rechazado;
        }

        if (r.YaAceptada)
        {
            await salida.WriteLineAsync("La línea base ya estaba aceptada; el envío por eventos está activo. No se cambió nada.");
            return Correcto;
        }

        var subida = r.Subida!;
        await salida.WriteLineAsync($"Línea base {(r.Reanudada ? "preparada (se reanuda)" : "tomada")}: corte {r.Corte}, {r.Partes} partes.");
        registro.LogInformation("Comando {Comando}: corte {Corte}, {Partes} partes, resultado {Vuelta}", SubirLaLineaBase, r.Corte, r.Partes, subida.Vuelta);
        switch (subida.Vuelta)
        {
            case VueltaDeLineaBase.Aceptada:
                await salida.WriteLineAsync($"Línea base aceptada por el central. El envío de eventos empieza en la secuencia {r.Corte + 1}.");
                return Correcto;
            case VueltaDeLineaBase.Rechazada:
                await errores.WriteLineAsync(
                    $"Línea base rechazada: los totales no cuadran. Diferencias por módulo: {subida.Diferencias}. El envío sigue retenido. Revise con el administrador y vuelva a correr subir-linea-base (toma una nueva) o corra abandonar-linea-base.");
                return Rechazado;
            case VueltaDeLineaBase.Abandonada:
                await errores.WriteLineAsync("El central ya tenía eventos de esta sucursal: la línea base no aplica y se abandonó. Avise a soporte.");
                return Rechazado;
            case VueltaDeLineaBase.Falla:
                await errores.WriteLineAsync("La subida se cortó (red o central). Lo subido se conserva: vuelva a correr subir-linea-base para reanudar. El envío sigue retenido.");
                return Rechazado;
            case VueltaDeLineaBase.Suspendida:
                await errores.WriteLineAsync("El enlace está suspendido o revocado: no se pudo subir. El envío sigue retenido.");
                return Rechazado;
            default:
                await errores.WriteLineAsync($"No se pudo subir la línea base ({subida.Vuelta}). El envío sigue retenido.");
                return Rechazado;
        }
    }

    /// <summary>
    /// <c>abandonar-linea-base</c> (IT-727b): abandona la línea base preparada sin efectos en la sucursal. La retención del envío sigue puesta; volver a correr
    /// <c>subir-linea-base</c> toma una nueva.
    /// </summary>
    private static async Task<int> EjecutarAbandonoDeLineaBaseAsync(IServiceProvider servicios, TextWriter salida, ILogger registro, CancellationToken cancelacion)
    {
        var n = await servicios.GetRequiredService<AbandonarLineaBase>().EjecutarAsync(cancelacion);
        registro.LogInformation("Comando {Comando}: {Abandonadas} líneas base abandonadas", AbandonarLaLineaBase, n);
        await salida.WriteLineAsync(n == 0
            ? "No había línea base preparada. No se cambió nada."
            : "Línea base abandonada. El envío sigue retenido: corra subir-linea-base para tomar una nueva.");
        return Correcto;
    }

    /// <summary>
    /// <c>nueva-epoca [--epoca N]</c> (SPEC-SYN-002 §8.9 punto 1; IT-618): lo corre el guion de restauración tras cargar la base, sin red. Sube la época del
    /// enlace y de la bandeja y renumera los pendientes; sin enlace no hace nada (0). <c>--epoca</c> fija la época (restaurar dos veces el mismo respaldo):
    /// si no es mayor que la actual, sale con 1 sin cambiar nada.
    /// </summary>
    private static async Task<int> EjecutarNuevaEpocaAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        int? pedida = opciones.TryGetValue("--epoca", out var texto) ? int.Parse(texto!, CultureInfo.InvariantCulture) : null;
        var r = await servicios.GetRequiredService<AbrirEpocaNueva>().EjecutarAsync(pedida, cancelacion);
        if (r.SinEnlace)
        {
            await salida.WriteLineAsync("Sin enlace con el central: no hay época que subir. No se cambió nada.");
            return Correcto;
        }

        if (r.EpocaNoMayor)
        {
            await errores.WriteLineAsync($"La época {r.Nueva} no es mayor que la actual ({r.Anterior}). No se cambió nada.");
            return Rechazado;
        }

        registro.LogInformation("Comando {Comando}: época {Anterior} -> {Nueva}, {Renumerados} pendientes renumerados", NuevaEpoca, r.Anterior, r.Nueva, r.Renumerados);
        await salida.WriteLineAsync($"Época nueva: {r.Nueva} (antes {r.Anterior}). Eventos pendientes renumerados: {r.Renumerados}.");
        return Correcto;
    }

    /// <summary>
    /// <c>recuperar-del-central</c> (SPEC-SYN-002 §8.9 punto 3; IT-649): tras <c>nueva-epoca</c> y con red, baja del central lo que el respaldo perdió y lo
    /// guarda sin aplicarlo. Sin enlace o sin época nueva no hace nada (0). Falla de red o del central, enlace suspendido o un sobre ajeno: sale con 1; lo
    /// guardado se queda y repetir el comando sigue desde ahí sin duplicar.
    /// </summary>
    private static async Task<int> EjecutarRecuperacionAsync(
        IServiceProvider servicios, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var r = await servicios.GetRequiredService<Plataforma.Sincronizacion.Aplicacion.RecuperarDelCentral>().EjecutarAsync(cancelacion);
        switch (r.Fin)
        {
            case FinDeRecuperacion.SinEnlace:
                await salida.WriteLineAsync("Sin enlace con el central: no hay nada que recuperar. No se cambió nada.");
                return Correcto;
            case FinDeRecuperacion.SinEpocaNueva:
                await salida.WriteLineAsync("El enlace no tiene época nueva (corra nueva-epoca tras restaurar): no hay nada que recuperar. No se cambió nada.");
                return Correcto;
            case FinDeRecuperacion.Completa:
                registro.LogInformation("Comando {Comando}: {Guardados} eventos guardados desde época {Epoca}, secuencia {Secuencia}", RecuperarDelCentral, r.Guardados, r.DesdeEpoca, r.DesdeSecuencia);
                await salida.WriteLineAsync($"Recuperación completa: {r.Guardados} eventos guardados (desde época {r.DesdeEpoca}, secuencia {r.DesdeSecuencia}).");
                return Correcto;
            default:
                registro.LogWarning("Comando {Comando}: {Fin} ({Detalle}); {Guardados} guardados", RecuperarDelCentral, r.Fin, r.Detalle, r.Guardados);
                await errores.WriteLineAsync($"La recuperación no terminó ({r.Fin}: {r.Detalle}). Guardados en esta corrida: {r.Guardados}. Repita el comando: sigue desde lo guardado.");
                return Rechazado;
        }
    }

    /// <summary>
    /// <c>aplicar-recuperacion</c> (SPEC-SYN-002 §8.9 y DEC-304; IT-912, R6): aplica en orden lo que <c>recuperar-del-central</c> guardó, una operación por transacción y sin
    /// enviar nada al central. Sale con 0 si todo quedó aplicado (o no había nada), con 1 si algún sobre quedó en revisión o detenido detrás de uno y con 3 si habría que
    /// saltar folios y falta <c>--confirmar-salto-de-folios</c> (Q-131) o la firma previa de ese salto (BR-CORE-004, IT-1324); en ese caso deja el salto propuesto. Los mensajes llevan solo cuentas, series, folios, tipos de evento y códigos de motivo: ni cadena
    /// de conexión, ni pila, ni texto de excepciones.
    /// </summary>
    private static async Task<int> EjecutarAplicacionDeRecuperacionAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var confirmacion = opciones.ContainsKey(OpcionDeConfirmarSalto) ? new ConfirmacionDeSalto(opciones["--operador"]!.Trim(), opciones["--motivo"]!.Trim()) : null;
        ResultadoDeAplicacionDeRecuperacion r;
        try
        {
            r = await servicios.GetRequiredService<AplicacionDeLaRecuperacion>().EjecutarAsync(confirmacion, cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return await RecuperacionInterrumpidaAsync(ex, "La corrida va en una sola transacción: no quedó nada aplicado", errores);
        }

        // Aviso, no error: no cambia el código de salida.
        foreach (var n in r.NoRestaurados)
        {
            var razon = n.Razon switch
            {
                AplicacionDeLaRecuperacion.RazonFiscal => "lo fiscal está fuera de la restauración, DEC-310",
                AplicacionDeLaRecuperacion.RazonInformativo => "evento informativo, DEC-299",
                AplicacionDeLaRecuperacion.RazonPc => "registro de PCs de la sucursal",
                AplicacionDeLaRecuperacion.RazonSaltoDeFolios => "firma del salto de folios",
                _ => "evento del núcleo",
            };
            await salida.WriteLineAsync($"AVISO: no restaurados a propósito: {n.Cuantos} sobres {n.Tipo} ({razon}).");
        }

        switch (r.Fin)
        {
            case FinDeAplicacionDeRecuperacion.SinEnlace:
                await salida.WriteLineAsync("Sin enlace con el central: no hay nada que aplicar. No se cambió nada.");
                return Correcto;
            case FinDeAplicacionDeRecuperacion.Limpia:
                registro.LogInformation("Comando {Comando}: {Aplicados} sobres aplicados, {Folios} folios saltados", AplicarRecuperacion, r.Aplicados, r.FoliosSaltados);
                await salida.WriteLineAsync($"Recuperación aplicada: {r.Aplicados} sobres; folios saltados por la restauración: {r.FoliosSaltados}.");
                return Correcto;
            case FinDeAplicacionDeRecuperacion.Ocupada:
                registro.LogWarning("Comando {Comando}: otra aplicación de la recuperación está en curso", AplicarRecuperacion);
                await errores.WriteLineAsync("Otra aplicación de la recuperación está en curso en este servidor. No se cambió nada; repita el comando al terminar.");
                return Rechazado;
            case FinDeAplicacionDeRecuperacion.FaltaConfirmarElSalto:
                registro.LogWarning("Comando {Comando}: falta la firma o la confirmación del salto de folios; no se aplicó nada", AplicarRecuperacion);
                var pendientes = string.Join("; ", r.SaltosPendientes.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.TipoDocumento} del {s.Desde} al {s.Hasta}")));
                var falta = r.SaltoYaFirmado
                    ? "El salto ya está firmado y falta aplicarlo."
                    : "Falta la firma del salto de folios: Administración → Saltos de folios. Firmado,";
                await errores.WriteLineAsync(
                    $"La recuperación tiene que saltar folios (DEC-308): {pendientes}. No se aplicó nada. {falta} "
                    + $"{(r.SaltoYaFirmado ? "Repita" : "repita")} el comando con {OpcionDeConfirmarSalto} --operador <nombre> --motivo <texto>. "
                    + "La venta no se detiene: hasta aplicarlo, los folios nuevos pueden repetir los ya impresos.");
                return NecesitaConfirmacion;
            default:
                registro.LogWarning("Comando {Comando}: {Aplicados} aplicados, {Revision} en revisión, {Detenidos} detenidos", AplicarRecuperacion, r.Aplicados, r.EnRevision.Count, r.Detenidos);
                await errores.WriteLineAsync(
                    $"La recuperación no quedó completa: {r.Aplicados} sobres aplicados, {r.EnRevision.Count} en revisión, {r.Detenidos} detenidos detrás de uno en revisión. "
                    + "Lo aplicado se queda; los sobres en revisión se reintentan al repetir el comando.");
                foreach (var s in r.EnRevision)
                {
                    await errores.WriteLineAsync($"  En revisión: {s.Tipo} (época {s.Epoca}, secuencia {s.Secuencia}): {s.Motivo}.");
                }

                return Rechazado;
        }
    }

    /// <summary>Una falla que cortó <c>aplicar-recuperacion</c> (la base caída, un bloqueo que no cedió): solo el tipo de la excepción, nunca su texto ni la pila.</summary>
    private static async Task<int> RecuperacionInterrumpidaAsync(Exception ex, string loQueQuedo, TextWriter errores)
    {
        await errores.WriteLineAsync($"La aplicación de la recuperación se interrumpió ({ex.GetType().Name}). {loQueQuedo}; repita el comando.");
        return Rechazado;
    }

    /// <summary>Confirmar el salto exige operador y motivo; sin confirmarlo no se admiten, para que nadie crea que lo confirmó.</summary>
    private static string? ValidarAplicacionDeRecuperacion(Dictionary<string, string?> opciones)
    {
        var desconocida = Desconocidas(opciones, [OpcionDeConfirmarSalto, "--operador", "--motivo"]);
        if (desconocida is not null)
        {
            return desconocida;
        }

        if (!opciones.TryGetValue(OpcionDeConfirmarSalto, out var valor))
        {
            return opciones.Count == 0 ? null : $"--operador y --motivo solo van con {OpcionDeConfirmarSalto}.";
        }

        return valor is not null ? $"{OpcionDeConfirmarSalto} no lleva valor." : Falta(opciones, "--operador") ?? Falta(opciones, "--motivo")
            ?? Excede(opciones, "--operador", ConfirmacionDeSalto.TopeDelOperador) ?? Excede(opciones, "--motivo", ConfirmacionDeSalto.TopeDelMotivo);
    }

    private static string? Excede(Dictionary<string, string?> opciones, string nombre, int tope) =>
        opciones[nombre]!.Trim().Length is var largo && largo > tope ? string.Create(CultureInfo.InvariantCulture, $"{nombre} admite hasta {tope} caracteres y trae {largo}.") : null;

    private static bool EpocaValida(string? texto) =>
        int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 1;

    private static string? ValidarPrimeraPc(Dictionary<string, string?> opciones) =>
        Falta(opciones, "--nombre") ?? Falta(opciones, "--tipo") ?? Desconocidas(opciones, ["--nombre", "--tipo", "--sucursal", "--confirmar"]);

    private static string? ValidarDesbloqueo(Dictionary<string, string?> opciones) =>
        Falta(opciones, "--nombre-acceso") ?? Desconocidas(opciones, ["--nombre-acceso"]);

    private static string? Falta(Dictionary<string, string?> opciones, string nombre) =>
        opciones.TryGetValue(nombre, out var valor) && !string.IsNullOrWhiteSpace(valor) ? null : $"Falta la opción {nombre}.";

    private static string? Desconocidas(Dictionary<string, string?> opciones, string[] validas) =>
        opciones.Keys.FirstOrDefault(k => !validas.Contains(k)) is { } rara ? $"Opción desconocida: {rara}." : null;

    private static string Uso(string comando) => comando switch
    {
        PrimeraPc => "Uso: codigo-primera-pc --nombre <nombre> --tipo <caja|mostrador|almacen|administracion|taller> [--sucursal <código>] [--confirmar]",
        Migrar => "Uso: migrar",
        VerificarLosDatos => "Uso: verificar-datos",
        EnlazarCentral => "Uso: enlazar-central --url <https://central> --codigo <código de enlace>",
        NuevaEpoca => "Uso: nueva-epoca [--epoca <número>]",
        RecuperarDelCentral => "Uso: recuperar-del-central",
        AplicarRecuperacion => "Uso: aplicar-recuperacion [--confirmar-salto-de-folios --operador <nombre> --motivo <texto>] (el salto exige antes la firma de otra persona en Administración → Saltos de folios)",
        SubirLaLineaBase => "Uso: subir-linea-base",
        AbandonarLaLineaBase => "Uso: abandonar-linea-base",
        ConciliarLaBase => ConciliarBase.Uso,
        FichaDeLaAdopcion => "Uso: ficha-de-adopcion > ficha.json",
        CargarCatalogosFiscales => "Uso: cargar-catalogos-fiscales <zip> [--reactivar]",
        MarcaInstalacion => "Uso: marca-instalacion leer | marca-instalacion fijar [--tipo <productiva|demo>] [--catalogos <no_solicitados|cargados|pendientes>]",
        RegistrarRespaldo => "Uso: registrar-respaldo --resultado <correcto|fallido> --inicio <ISO 8601> --fin <ISO 8601> [--detalle <texto>]",
        PrimeraConfiguracion =>
            "Uso: primera-configuracion --organizacion <n> --empresa <razón social> --rfc <r> --sucursal-codigo <c> --sucursal-nombre <n> --zona <IANA> "
            + "--admin-nombre-acceso <u> --admin-nombre <n> [--moneda <ISO>] [--precios-con-impuesto <true|false>]",
        _ => "Uso: desbloquear-usuario --nombre-acceso <nombre de acceso>",
    };

    /// <summary>Lee <c>--opcion valor</c>, <c>--opcion=valor</c> y las opciones sin valor (<c>--confirmar</c>).</summary>
    private static Dictionary<string, string?> LeerOpciones(ReadOnlySpan<string> args, out string? error)
    {
        error = null;
        var opciones = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var actual = args[i];
            if (!actual.StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Argumento inesperado: {actual}.";
                return opciones;
            }

            var igual = actual.IndexOf('=', StringComparison.Ordinal);
            if (igual > 0)
            {
                opciones[actual[..igual]] = actual[(igual + 1)..];
            }
            else if (actual is "--confirmar" or OpcionDeConfirmarSalto)
            {
                opciones[actual] = null;
            }
            else if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                opciones[actual] = args[++i];
            }
            else
            {
                error = $"Falta el valor de {actual}.";
                return opciones;
            }
        }

        return opciones;
    }
}

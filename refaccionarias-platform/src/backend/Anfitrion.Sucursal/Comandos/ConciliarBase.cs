using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Anfitrion.Sucursal.Comandos;

/// <summary>
/// El comando <c>conciliar-base</c> (IT-836, propuesta de respaldo local B5a; SPEC-SYN-002 §8.10): calcula sobre OTRA base, la que se da en
/// <c>--cadena-conexion</c> (o en la variable <see cref="Variable"/>, que evita dejarla en la lista de procesos), los mismos totales que la conciliación diaria
/// calcula sobre la de la sucursal, y los escribe en un solo documento JSON estable. Usa <see cref="CalculoDeConciliacion"/>, la misma lógica de
/// <see cref="ConciliarDelDia"/>. Con <c>--contra &lt;archivo&gt;</c> compara contra un resultado anterior (el de producción) y sale con 1 si difieren.
/// Solo lee: la sesión de la base alterna se abre en modo de solo lectura, no se escribe bitácora, no se publica ningún evento y no se llama al central.
/// La cadena de conexión nunca se imprime ni se registra.
/// </summary>
internal static class ConciliarBase
{
    public const string Variable = "PLATAFORMA_CONCILIAR_CADENA";
    public const string OpcionCadena = "--cadena-conexion";
    public const string Uso = "Uso: conciliar-base [--cadena-conexion <cadena>] [--desde <aaaa-mm-dd> --hasta <aaaa-mm-dd>] [--sucursal <código>] [--contra <archivo JSON>] "
        + "(sin --cadena-conexion se lee la variable " + Variable + "; sin fechas, los últimos 7 días locales cerrados)";

    /// <summary>En lugar del error que repite un argumento o una opción: cualquiera de ellos puede ser (parte de) la cadena.</summary>
    public const string ArgumentosNoValidos = "Argumentos no válidos (no se repiten: pueden contener la cadena de la base alterna). La cadena va entre comillas después de " + OpcionCadena + ".";

    private const int Formato = 1;
    private const int MaximoDeDias = 366;
    private static readonly string[] Validas = [OpcionCadena, "--desde", "--hasta", "--sucursal", "--contra"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    /// <summary>La cadena alterna: la opción o, si falta, la variable de entorno. Nulo si no hay.</summary>
    public static string? CadenaAlterna(Dictionary<string, string?> opciones) =>
        opciones.TryGetValue(OpcionCadena, out var valor) && !string.IsNullOrWhiteSpace(valor) ? valor
        : Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } entorno ? entorno : null;

    public static string? Validar(Dictionary<string, string?> opciones)
    {
        if (opciones.Keys.Any(k => !Validas.Contains(k)))
        {
            return ArgumentosNoValidos;
        }

        if (CadenaAlterna(opciones) is null)
        {
            return "Falta la cadena de la base alterna: --cadena-conexion o la variable " + Variable + ".";
        }

        var desde = opciones.GetValueOrDefault("--desde");
        var hasta = opciones.GetValueOrDefault("--hasta");
        if ((desde is null) != (hasta is null))
        {
            return "--desde y --hasta se dan juntas.";
        }

        if (desde is not null)
        {
            if (Fecha(desde) is not { } d || Fecha(hasta) is not { } h)
            {
                return "--desde y --hasta deben ser fechas aaaa-mm-dd.";
            }

            if (h < d || h.DayNumber - d.DayNumber >= MaximoDeDias)
            {
                return $"El rango debe ir de menor a mayor y no pasar de {MaximoDeDias} días.";
            }
        }

        return opciones.TryGetValue("--contra", out var archivo) && string.IsNullOrWhiteSpace(archivo) ? "--contra lleva la ruta de un archivo." : null;
    }

    private static DateOnly? Fecha(string? texto) =>
        DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha) ? fecha : null;

    /// <summary>
    /// Envuelve el comando entero (configuración, arranque y cálculo): ante cualquier excepción escribe solo su tipo, nunca su mensaje ni su pila. Una cadena mal
    /// formada deja un trozo de sí misma en el mensaje de quien la lee (por ejemplo, lo que sigue a un «;» de una contraseña sin comillas).
    /// </summary>
    public static async Task<int> SinRevelarAsync(TextWriter errores, Func<Task<int>> ejecutar)
    {
        try
        {
            return await ejecutar();
        }
        catch (Exception ex)
        {
            await errores.WriteLineAsync(
                "conciliar-base no terminó (" + ex.GetType().Name + "). Revise la cadena de la base alterna (una contraseña con «;» va entre comillas) y los argumentos.");
            return ComandosDelServidor.Rechazado;
        }
    }

    public static async Task<int> EjecutarAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        try
        {
            return await CalcularAsync(servicios, opciones, salida, errores, registro, cancelacion);
        }
        catch (DbException ex)
        {
            // Nunca el mensaje de la excepción: puede nombrar el servidor o la cuenta de la cadena alterna.
            registro.LogWarning("Comando {Comando}: no se pudo leer la base alterna ({Tipo})", ComandosDelServidor.ConciliarLaBase, ex.GetType().Name);
            await errores.WriteLineAsync("No se pudo leer la base alterna (" + ex.GetType().Name + "). Revise la cadena de conexión y que la base tenga el esquema de la plataforma.");
            return ComandosDelServidor.Rechazado;
        }
    }

    private static async Task<int> CalcularAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var operacion = servicios.GetRequiredService<IConexionOperacion>();
        await operacion.Conexion.OpenAsync(cancelacion);
        await using (var soloLectura = operacion.Conexion.CreateCommand())
        {
            // La base alterna no se escribe: toda transacción de esta sesión nace de solo lectura.
            soloLectura.CommandText = "SET SESSION TRANSACTION READ ONLY";
            _ = await soloLectura.ExecuteNonQueryAsync(cancelacion);
        }

        var sucursales = (await servicios.GetRequiredService<ISucursales>().ListarTodasAsync(cancelacion))
            .Where(s => !opciones.TryGetValue("--sucursal", out var codigo) || s.Codigo == codigo).ToList();
        if (sucursales.Count != 1)
        {
            await errores.WriteLineAsync(sucursales.Count == 0 ? "La base alterna no tiene esa sucursal." : "La base alterna tiene varias sucursales: indique --sucursal <código>.");
            return ComandosDelServidor.UsoIncorrecto;
        }

        var sucursal = sucursales[0];
        var hoy = await servicios.GetRequiredService<IZonaDeLaSucursal>()
            .FechaLocalDeSucursalAsync(sucursal.EmpresaId, sucursal.Id, servicios.GetRequiredService<IReloj>().Ahora, cancelacion);
        var hasta = Fecha(opciones.GetValueOrDefault("--hasta")) ?? hoy.AddDays(-1);
        var desde = Fecha(opciones.GetValueOrDefault("--desde")) ?? hasta.AddDays(-6);
        if (hasta >= hoy)
        {
            await errores.WriteLineAsync($"--hasta debe ser un día local cerrado: anterior a {hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} en la zona de la sucursal.");
            return ComandosDelServidor.UsoIncorrecto;
        }

        var exportadores = servicios.GetServices<IExportadorDeLineaBase>().ToList();
        var dias = new List<DiaConciliado>();
        for (var dia = desde; dia <= hasta; dia = dia.AddDays(1))
        {
            var totales = await CalculoDeConciliacion.TotalesDelDiaAsync(exportadores, sucursal.Id, dia, cancelacion);
            dias.Add(new DiaConciliado(dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), totales.Select(t => new ModuloConciliado(t.Modulo, t.Totales)).ToList()));
        }

        List<Diferencia>? diferencias = null;
        if (opciones.GetValueOrDefault("--contra") is { } archivo)
        {
            if (!File.Exists(archivo))
            {
                // Sin la ruta: en su lugar puede venir la cadena.
                await errores.WriteLineAsync("No existe el archivo indicado en --contra.");
                return ComandosDelServidor.UsoIncorrecto;
            }

            try
            {
                diferencias = Comparar(await File.ReadAllTextAsync(archivo, cancelacion), sucursal.Codigo, dias);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                await errores.WriteLineAsync("El archivo para comparar no es un resultado de conciliar-base.");
                return ComandosDelServidor.UsoIncorrecto;
            }

            if (diferencias is null)
            {
                await errores.WriteLineAsync("El archivo para comparar es de otra sucursal o de otro formato.");
                return ComandosDelServidor.UsoIncorrecto;
            }
        }

        var resultado = diferencias is null ? "sin_comparacion" : diferencias.Count == 0 ? "cuadra" : "difiere";
        await salida.WriteLineAsync(JsonSerializer.Serialize(
            new
            {
                formato = Formato,
                sucursal = sucursal.Codigo,
                desde = desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                hasta = hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                resultado,
                dias,
                diferencias = diferencias ?? [],
            },
            Json));
        registro.LogInformation("Comando {Comando}: {Dias} días, resultado {Resultado}", ComandosDelServidor.ConciliarLaBase, dias.Count, resultado);
        return resultado == "difiere" ? ComandosDelServidor.Rechazado : ComandosDelServidor.Correcto;
    }

    /// <summary>
    /// Lo de <paramref name="anterior"/> (el JSON de otra corrida) contra lo calculado ahora, clave por clave; una clave que falta de un lado también es diferencia.
    /// Nulo si ese JSON es de otra sucursal o de otro formato: no se compara.
    /// </summary>
    private static List<Diferencia>? Comparar(string anterior, string sucursal, List<DiaConciliado> ahora)
    {
        using var documento = JsonDocument.Parse(anterior);
        if (documento.RootElement.GetProperty("formato").GetInt32() != Formato || documento.RootElement.GetProperty("sucursal").GetString() != sucursal)
        {
            return null;
        }

        var antes = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var dia in documento.RootElement.GetProperty("dias").EnumerateArray())
        {
            foreach (var modulo in dia.GetProperty("modulos").EnumerateArray())
            {
                foreach (var total in modulo.GetProperty("totales").EnumerateObject())
                {
                    antes[Clave(dia.GetProperty("dia").GetString()!, modulo.GetProperty("modulo").GetString()!, total.Name)] = total.Value.GetDecimal();
                }
            }
        }

        var despues = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var dia in ahora)
        {
            foreach (var modulo in dia.Modulos)
            {
                foreach (var (clave, valor) in modulo.Totales)
                {
                    despues[Clave(dia.Dia, modulo.Modulo, clave)] = valor;
                }
            }
        }

        var diferencias = new List<Diferencia>();
        foreach (var clave in antes.Keys.Union(despues.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var (a, d) = (antes.TryGetValue(clave, out var va) ? va : (decimal?)null, despues.TryGetValue(clave, out var vd) ? vd : (decimal?)null);
            if (a != d)
            {
                var partes = clave.Split('\u001f');
                diferencias.Add(new Diferencia(partes[0], partes[1], partes[2], a, d));
            }
        }

        return diferencias;
    }

    private static string Clave(string dia, string modulo, string total) => dia + '\u001f' + modulo + '\u001f' + total;

    private sealed record ModuloConciliado(string Modulo, IReadOnlyDictionary<string, decimal> Totales);

    private sealed record DiaConciliado(string Dia, List<ModuloConciliado> Modulos);

    /// <summary>Una clave distinta: <c>esperado</c> es lo del archivo (producción) y <c>obtenido</c> lo de esta base.</summary>
    private sealed record Diferencia(string Dia, string Modulo, string Clave, decimal? Esperado, decimal? Obtenido);
}

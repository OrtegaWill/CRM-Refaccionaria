using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>Los nombres con que un saldo inicial se reconoce en el libro, los saldos a favor y las autorizaciones (SPEC-FIN-001 §14.3).</summary>
public static class SaldosIniciales
{
    public const string Origen = "fin.saldo_inicial";
    public const string OrigenDeReversa = "fin.saldo_inicial_reversa";
    public const string DocumentoCarga = "fin.saldo_inicial_carga";
    public const string DocumentoPartida = "fin.saldo_inicial_partida";
    public const string TipoDeMotivo = "reversaSaldoInicial";
    public const int ErroresMaximos = 10_000;
    public const int ErroresEnElRechazo = 100;
    public const decimal ImporteMaximo = 999_999_999_999.99m;
}

/// <summary>Lo que llega en el multiparte de <c>POST /fin/saldos-iniciales</c>, tal como texto. No hay campo de empresa ni de sucursal (SPEC-FIN-001 §14 R12).</summary>
public sealed record PeticionDeCargaDeSaldos(
    string NombreArchivo, byte[] Contenido, string? Simular, string? FechaCorte, string? Huella, string? TotalPorCobrarEsperado, string? TotalAFavorEsperado, string? PartidasCargoEsperadas, string? PartidasFavorEsperadas);

public sealed record PeticionDeReversaDeSaldo(Guid? OperacionId, Guid? MotivoId, Guid? AutorizacionId, int? Version);

public sealed record ErrorDeFilaDeSaldo(int Fila, string? Columna, string Codigo, string Mensaje, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CargaId = null);

public sealed record ResumenDeClienteDeCarga(
    Guid TerceroId, string Nombre, string Clave, int PartidasCargo, decimal PorCobrar, decimal Vencido, decimal AFavor,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Limite, bool Excedido, IReadOnlyList<string> Advertencias);

public sealed record PartidaDeCargaDto(
    Guid Id, int Fila, Guid TerceroId, string Tipo, string Referencia, decimal Importe, decimal SaldoActual, bool Revertida,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? DocumentoPorCobrarId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? SaldoFavorId, int Version);

public sealed record TotalesDeControl(
    decimal PorCobrar, decimal AFavor,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PartidasCargo,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PartidasFavor);

public sealed record ReversaDeCargaDto(Guid MotivoId, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PersonaDto? AutorizadoPor, DateTimeOffset RevertidaEn);

public sealed record PendienteDeReversaDto(Guid PartidaId, OrigenDeOperacion Origen, string Folio, decimal Importe);

public sealed record CargaDeSaldosDto(
    Guid Id, string Estado, string NombreArchivo, DateOnly FechaCorte, string Huella, int TotalFilas, int FilasCorrectas, int FilasConError, int FilasConAdvertencia, int PartidasCargo, decimal ImportePorCobrar,
    int PartidasFavor, decimal ImporteAFavor, int Clientes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TotalesDeControl? Esperado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ResumenDeClienteDeCarga>? ResumenPorCliente,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PartidaDeCargaDto>? Partidas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ErrorDeFilaDeSaldo>? Errores,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ErrorDeFilaDeSaldo>? Advertencias,
    PersonaDto CreadoPor, DateTimeOffset CreadoEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReversaDeCargaDto? Reversa,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Acciones, int Version);

/// <summary>Una fila del archivo, aún en texto; <see cref="DeMas"/> avisa de celdas con contenido más allá del encabezado.</summary>
public sealed record FilaLeidaDeSaldos(int Numero, IReadOnlyDictionary<string, string> Valores, bool DeMas);

/// <summary>
/// Lector de la plantilla CSV de saldos iniciales (SPEC-FIN-001 §14.4): UTF-8 con o sin BOM o Windows-1252, coma o punto y coma, RFC 4180, 5,000 filas y 5 MB como máximo.
/// Es propio de FIN: un módulo no usa la aplicación de otro (T-SI-3).
/// </summary>
public static class LectorDeSaldosIniciales
{
    public const int FilasMaximas = 5000;
    public const int BytesMaximos = 5 * 1024 * 1024;

    public static IReadOnlyList<string> Columnas { get; } = ["cliente", "tipo", "referencia", "fecha_documento", "vence", "saldo", "observaciones"];

    public static byte[] Plantilla() => [.. new UTF8Encoding(true).GetPreamble(), .. new UTF8Encoding(false).GetBytes(string.Join(',', Columnas) + "\r\n")];

    public static (IReadOnlyList<FilaLeidaDeSaldos>? Filas, ErrorRegla? Error) Leer(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        if (contenido.Length > BytesMaximos)
        {
            return (null, ErroresFinanzas.ArchivoDeSaldosDemasiadoGrande());
        }

        if (contenido is [0x50, 0x4B, 0x03, 0x04, ..])
        {
            return (null, ErroresFinanzas.ArchivoDeSaldosNoValido("No se admiten archivos .xlsx: guárdelo desde su hoja de cálculo como CSV."));
        }

        var texto = Decodificar(contenido);
        if (texto.Length > 0 && texto[0] == '﻿')
        {
            texto = texto[1..];
        }

        if (texto.Contains('\0', StringComparison.Ordinal))
        {
            return (null, ErroresFinanzas.ArchivoDeSaldosNoValido("El archivo no es un CSV de texto."));
        }

        var filas = Partir(texto);
        if (filas is null)
        {
            return (null, ErroresFinanzas.ArchivoDeSaldosNoValido("Hay una comilla sin cerrar."));
        }

        var encabezado = filas.Count == 0 ? [] : filas[0].Select(h => h.ToLowerInvariant()).ToList();
        if (encabezado.Count != Columnas.Count || !Columnas.All(encabezado.Contains))
        {
            return (null, ErroresFinanzas.ArchivoDeSaldosNoValido("El encabezado debe ser exactamente: " + string.Join(',', Columnas) + "."));
        }

        if (filas.Count == 1)
        {
            return (null, ErroresFinanzas.ArchivoDeSaldosNoValido("El archivo no trae ninguna fila."));
        }

        if (filas.Count - 1 > FilasMaximas)
        {
            return (null, ErroresFinanzas.ArchivoDeSaldosDemasiadoGrande());
        }

        var leidas = new List<FilaLeidaDeSaldos>(filas.Count - 1);
        for (var i = 1; i < filas.Count; i++)
        {
            var celdas = filas[i];
            var valores = encabezado.Select((c, n) => (c, v: n < celdas.Count ? celdas[n] : string.Empty)).ToDictionary(x => x.c, x => x.v, StringComparer.Ordinal);
            leidas.Add(new FilaLeidaDeSaldos(i + 1, valores, celdas.Skip(encabezado.Count).Any(c => c.Length > 0)));
        }

        return (leidas, null);
    }

    private static string Decodificar(byte[] contenido)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(contenido);
        }
        catch (ArgumentException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(contenido);
        }
    }

    /// <summary>Las filas con algún contenido, o nulo si quedó una comilla abierta. El separador es el que más aparece en el primer renglón.</summary>
    private static List<IReadOnlyList<string>>? Partir(string texto)
    {
        var primera = texto.Split('\n', 2)[0];
        var separador = primera.Count(c => c == ';') > primera.Count(c => c == ',') ? ';' : ',';
        var filas = new List<IReadOnlyList<string>>();
        var fila = new List<string>();
        var celda = new StringBuilder();
        var entreComillas = false;
        void CerrarFila()
        {
            fila.Add(celda.ToString().Trim());
            _ = celda.Clear();
            if (fila.Any(c => c.Length > 0))
            {
                filas.Add([.. fila]);
            }

            fila.Clear();
        }

        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (entreComillas)
            {
                if (c == '"' && i + 1 < texto.Length && texto[i + 1] == '"')
                {
                    _ = celda.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreComillas = false;
                }
                else
                {
                    _ = celda.Append(c);
                }
            }
            else if (c == '"')
            {
                entreComillas = true;
            }
            else if (c == separador)
            {
                fila.Add(celda.ToString().Trim());
                _ = celda.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                {
                    i++;
                }

                CerrarFila();
            }
            else
            {
                _ = celda.Append(c);
            }
        }

        if (entreComillas)
        {
            return null;
        }

        if (celda.Length > 0 || fila.Count > 0)
        {
            CerrarFila();
        }

        return filas;
    }
}

/// <summary>Una fila ya interpretada, con su cliente y sus errores.</summary>
internal sealed class FilaDeSaldo(int numero)
{
    public int Numero { get; } = numero;

    public string Clave { get; set; } = string.Empty;

    public string Tipo { get; set; } = string.Empty;

    public string Referencia { get; set; } = string.Empty;

    public DateOnly? FechaDocumento { get; set; }

    public DateOnly? Vence { get; set; }

    public decimal Saldo { get; set; }

    public string? Observaciones { get; set; }

    public TerceroResumen? Cliente { get; set; }

    public List<ErrorDeFilaDeSaldo> Errores { get; } = [];

    public void Error(string columna, string codigo, string mensaje, Guid? cargaId = null) => Errores.Add(new ErrorDeFilaDeSaldo(Numero, columna, codigo, mensaje, cargaId));

    public void Invalido(string columna, string mensaje) => Error(columna, ErroresFinanzas.DatosInvalidosCodigo, mensaje);
}

/// <summary>Lo que resulta de validar un archivo: sus filas, el reporte y los totales de lo que está correcto.</summary>
internal sealed record Analisis(
    IReadOnlyList<FilaDeSaldo> Filas, IReadOnlyList<ErrorDeFilaDeSaldo> Errores, IReadOnlyList<ErrorDeFilaDeSaldo> Advertencias, IReadOnlyList<ResumenDeClienteDeCarga> Resumen)
{
    public IReadOnlyList<FilaDeSaldo> Correctas { get; } = [.. Filas.Where(f => f.Errores.Count == 0)];

    public int ConError => Filas.Count - Correctas.Count;

    public int ConAdvertencia => Advertencias.Select(a => a.Fila).Distinct().Count();

    public int Cargos => Correctas.Count(f => f.Tipo == "cargo");

    public int Favores => Correctas.Count(f => f.Tipo == "favor");

    public decimal PorCobrar => Correctas.Where(f => f.Tipo == "cargo").Sum(f => f.Saldo);

    public decimal AFavor => Correctas.Where(f => f.Tipo == "favor").Sum(f => f.Saldo);
}

/// <summary>
/// Simular y aplicar la carga de saldos iniciales (SPEC-FIN-001 §14.2 y §14.4). Todo o nada (R7): con una fila en error no se escribe ninguna partida y la carga queda
/// <c>fallida</c> en una transacción propia, porque la de la petición se revierte. Aplicar valida otra vez con el candado de cada cliente puesto, en orden de cliente (R13).
/// </summary>
public sealed class CargarSaldosIniciales(
    IConexionOperacion operacion, ComandosSql sql, FabricaDeOperaciones fabrica, LibroDeCobranza libro, CalculoDeCredito calculo, ITerceros terceros, RegistroDeCambios registro,
    ConsultarSaldosIniciales consultas, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private const int Lote = 500;

    private sealed record Control(bool Simular, DateOnly FechaCorte, TotalesDeControl? Esperado);

    private sealed record Encabezado(Guid Id, string Estado, string Nombre, byte[] Huella, DateOnly FechaCorte, TotalesDeControl? Esperado);

    public async Task<Resultado<CargaDeSaldosDto>> EjecutarAsync(SesionActual sesion, PeticionDeCargaDeSaldos peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(peticion);
        var (control, error) = Interpretar(peticion);
        if (control is null)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(error!);
        }

        var (leidas, errorDeArchivo) = LectorDeSaldosIniciales.Leer(peticion.Contenido);
        if (leidas is null)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(errorDeArchivo!);
        }

        var huella = SHA256.HashData(peticion.Contenido);
        return await ReintentoDeOperacion.EjecutarAsync(
            operacion, "fin.saldo_inicial.cargar",
            (_, ct) => operacion.EjecutarAsync(c => EnTransaccionAsync(sesion, peticion, control, huella, leidas, c), ct),
            null, cancelacion);
    }

    private static (Control? Control, ErrorRegla? Error) Interpretar(PeticionDeCargaDeSaldos p)
    {
        var errores = new List<DetalleError>();
        if (!bool.TryParse(p.Simular, out var simular))
        {
            errores.Add(new DetalleError("simular", "Es obligatorio (true o false) y no tiene valor por omisión."));
        }

        if (!TryFecha(p.FechaCorte, out var corte))
        {
            errores.Add(new DetalleError("fechaCorte", "Es obligatoria, con la forma AAAA-MM-DD."));
        }

        if (errores.Count > 0)
        {
            return (null, ErroresFinanzas.DatosInvalidos(errores));
        }

        if (simular)
        {
            return (new Control(true, corte, null), null);
        }

        if (string.IsNullOrWhiteSpace(p.Huella))
        {
            return (null, ErroresFinanzas.SimulacionDeSaldosRequerida());
        }

        if (string.IsNullOrWhiteSpace(p.TotalPorCobrarEsperado) || string.IsNullOrWhiteSpace(p.TotalAFavorEsperado))
        {
            return (null, ErroresFinanzas.TotalesDeControlRequeridos());
        }

        var porCobrar = Total(p.TotalPorCobrarEsperado, "totalPorCobrarEsperado", errores);
        var aFavor = Total(p.TotalAFavorEsperado, "totalAFavorEsperado", errores);
        var cargos = Cuenta(p.PartidasCargoEsperadas, "partidasCargoEsperadas", errores);
        var favores = Cuenta(p.PartidasFavorEsperadas, "partidasFavorEsperadas", errores);
        return errores.Count > 0 ? (null, ErroresFinanzas.DatosInvalidos(errores)) : (new Control(false, corte, new TotalesDeControl(porCobrar, aFavor, cargos, favores)), null);
    }

    private static bool TryFecha(string? texto, out DateOnly fecha) => DateOnly.TryParseExact(texto?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha);

    private static bool TryImporte(string texto, out decimal importe) =>
        decimal.TryParse(texto.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out importe) && importe <= SaldosIniciales.ImporteMaximo && decimal.Round(importe, 2) == importe;

    private static decimal Total(string texto, string campo, List<DetalleError> errores)
    {
        if (TryImporte(texto, out var v))
        {
            return v;
        }

        errores.Add(new DetalleError(campo, "Debe ser un importe con punto decimal y dos decimales como máximo."));
        return 0m;
    }

    private static int? Cuenta(string? texto, string campo, List<DetalleError> errores)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        if (int.TryParse(texto.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var v))
        {
            return v;
        }

        errores.Add(new DetalleError(campo, "Debe ser un número entero."));
        return null;
    }

    private async Task<Resultado<CargaDeSaldosDto>> EnTransaccionAsync(
        SesionActual sesion, PeticionDeCargaDeSaldos peticion, Control control, byte[] huella, IReadOnlyList<FilaLeidaDeSaldos> leidas, CancellationToken ct)
    {
        var actor = Actor.De(sesion);
        var hoy = await calculo.HoyAsync(ct);
        if (control.FechaCorte > hoy)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.FechaDeCorteNoValida());
        }

        if (!control.Simular
            && (!string.Equals(peticion.Huella!.Trim(), Convert.ToHexStringLower(huella), StringComparison.OrdinalIgnoreCase)
                || await sql.ContarAsync(
                    "SELECT COUNT(*) FROM fin_saldo_inicial_carga WHERE empresa_id = @e AND huella = @h AND fecha_corte = @f AND estado = 'simulada' AND filas_con_error = 0", ct,
                    ("@e", actor.EmpresaId), ("@h", huella), ("@f", control.FechaCorte)) == 0))
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.SimulacionDeSaldosObsoleta());
        }

        var filas = leidas.Select(l => Validar(l, control.FechaCorte)).ToList();
        await ResolverClientesAsync(actor.EmpresaId, filas, ct);
        var clientes = filas.Where(f => f.Cliente is not null).Select(f => f.Cliente!.Id).Distinct().OrderBy(i => i, Comparer<Guid>.Create(Utiles.Comparar)).ToList();
        var bloqueados = new Dictionary<Guid, ClienteBloqueado>();
        if (!control.Simular)
        {
            // R13: el candado de cada cliente, en orden de cliente, antes de leer cualquier cosa que decida.
            foreach (var cliente in clientes)
            {
                bloqueados[cliente] = await libro.BloquearClienteAsync(actor.EmpresaId, cliente, ct);
            }
        }

        await MarcarRepetidasAsync(actor.EmpresaId, filas, clientes, ct);
        var analisis = await AnalizarAsync(actor.EmpresaId, filas, clientes, bloqueados, hoy, ct);
        if (analisis.PorCobrar > SaldosIniciales.ImporteMaximo || analisis.AFavor > SaldosIniciales.ImporteMaximo)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.ArchivoDeSaldosNoValido("La suma del archivo pasa del importe máximo: divídalo en varios archivos."));
        }

        var nombre = Nombre(peticion.NombreArchivo);
        var id = identificadores.Nuevo();
        if (control.Simular)
        {
            await GuardarCargaAsync(sql, actor, new Encabezado(id, "simulada", nombre, huella, control.FechaCorte, null), analisis, ct);
            return await consultas.ObtenerAsync(sesion, id, new ParametrosDePagina(1, SaldosIniciales.ErroresEnElRechazo), ct);
        }

        if (analisis.ConError > 0)
        {
            await GuardarFallidaAsync(actor, new Encabezado(id, "fallida", nombre, huella, control.FechaCorte, control.Esperado), analisis, ct);
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.SaldosInicialesConErrores(id, analisis.Errores.Take(SaldosIniciales.ErroresEnElRechazo).ToList()));
        }

        var esperado = control.Esperado!;
        if (esperado.PorCobrar != analisis.PorCobrar || esperado.AFavor != analisis.AFavor
            || (esperado.PartidasCargo is { } pc && pc != analisis.Cargos) || (esperado.PartidasFavor is { } pf && pf != analisis.Favores))
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.TotalesDeControlNoCuadran(new TotalesDeControl(analisis.PorCobrar, analisis.AFavor, analisis.Cargos, analisis.Favores), esperado));
        }

        await GuardarCargaAsync(sql, actor, new Encabezado(id, "aplicada", nombre, huella, control.FechaCorte, esperado), analisis, ct);
        await EscribirPartidasAsync(actor, id, control.FechaCorte, analisis, ct);
        await registro.BitacoraAsync(SaldosIniciales.DocumentoCarga, id, "aplicar", null, Resumen(control.FechaCorte, huella, analisis), ct);
        return await consultas.ObtenerAsync(sesion, id, new ParametrosDePagina(1, SaldosIniciales.ErroresEnElRechazo / 2), ct);
    }

    private static string Nombre(string nombre)
    {
        var limpio = new string([.. (nombre ?? string.Empty).Where(c => !char.IsControl(c))]).Trim();
        return limpio.Length == 0 ? "saldos.csv" : limpio[..Math.Min(limpio.Length, 200)];
    }

    private static Dictionary<string, object?> Resumen(DateOnly corte, byte[] huella, Analisis a) => new()
    {
        ["fecha_corte"] = corte.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["huella"] = Convert.ToHexStringLower(huella),
        ["total_filas"] = a.Filas.Count,
        ["filas_con_error"] = a.ConError,
        ["partidas_cargo"] = a.Cargos,
        ["importe_por_cobrar"] = a.PorCobrar,
        ["partidas_favor"] = a.Favores,
        ["importe_a_favor"] = a.AFavor,
    };

    /// <summary>Las reglas de cada columna (SPEC-FIN-001 §14.4 y R3). El mensaje nunca repite lo que trae la celda.</summary>
    private static FilaDeSaldo Validar(FilaLeidaDeSaldos leida, DateOnly corte)
    {
        var f = new FilaDeSaldo(leida.Numero);
        var v = leida.Valores;
        if (leida.DeMas)
        {
            f.Invalido("fila", "La fila trae datos de más: revise los separadores y los decimales.");
        }

        f.Clave = Obligatorio(f, "cliente", v["cliente"], 50);
        f.Referencia = Obligatorio(f, "referencia", v["referencia"], 40);
        f.Tipo = v["tipo"].ToLowerInvariant();
        if (f.Tipo is not ("cargo" or "favor"))
        {
            f.Invalido("tipo", "Debe ser cargo o favor.");
        }

        if (v["saldo"].Length == 0 || !TryImporte(v["saldo"], out var saldo) || saldo <= 0m)
        {
            f.Invalido("saldo", "Es obligatorio: mayor que cero, con punto decimal y dos decimales como máximo.");
        }
        else
        {
            f.Saldo = saldo;
        }

        if (v["observaciones"].Length > 200)
        {
            f.Invalido("observaciones", "No puede pasar de 200 caracteres.");
        }
        else
        {
            f.Observaciones = v["observaciones"].Length == 0 ? null : v["observaciones"];
        }

        if (f.Tipo == "favor")
        {
            foreach (var columna in new[] { "fecha_documento", "vence" })
            {
                if (v[columna].Length > 0)
                {
                    f.Invalido(columna, "Debe ir vacía en un saldo a favor.");
                }
            }

            return f;
        }

        if (f.Tipo != "cargo")
        {
            return f;
        }

        // R3: las dos fechas vienen en el archivo y se copian; el vencimiento nunca se calcula con el plazo de la línea.
        f.FechaDocumento = Fecha(f, "fecha_documento", v["fecha_documento"]);
        f.Vence = Fecha(f, "vence", v["vence"]);
        if (f.FechaDocumento is { } fecha)
        {
            if (fecha > corte)
            {
                f.Error("fecha_documento", ErroresFinanzas.SaldoInicialFechaPosteriorAlCorte, "La fecha del documento es posterior a la fecha de corte.");
            }

            if (f.Vence is { } vence && vence < fecha)
            {
                f.Error("vence", ErroresFinanzas.SaldoInicialVenceAnterior, "El vencimiento es anterior a la fecha del documento.");
            }
        }

        return f;
    }

    private static string Obligatorio(FilaDeSaldo f, string columna, string valor, int largo)
    {
        if (valor.Length == 0 || valor.Length > largo)
        {
            f.Invalido(columna, $"Es obligatoria y no puede pasar de {largo} caracteres.");
            return string.Empty;
        }

        return valor.Normalize();
    }

    private static DateOnly? Fecha(FilaDeSaldo f, string columna, string valor)
    {
        if (TryFecha(valor, out var fecha) && fecha.Year >= 1000)
        {
            return fecha;
        }

        f.Invalido(columna, "Es obligatoria en un cargo, con la forma AAAA-MM-DD.");
        return null;
    }

    /// <summary>R5: el cliente se reconoce por su clave externa, preguntando a TER; FIN no lee sus tablas.</summary>
    private async Task ResolverClientesAsync(Guid empresaId, List<FilaDeSaldo> filas, CancellationToken ct)
    {
        var claves = filas.Where(f => f.Clave.Length > 0).Select(f => f.Clave).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var encontrados = claves.Count == 0
            ? new Dictionary<string, TerceroResumen>()
            : await terceros.BuscarPorClavesExternasAsync(empresaId, claves, ct);
        var porClave = new Dictionary<string, TerceroResumen>(encontrados, StringComparer.OrdinalIgnoreCase);
        foreach (var f in filas.Where(f => f.Clave.Length > 0))
        {
            if (!porClave.TryGetValue(f.Clave, out var t))
            {
                f.Error("cliente", ErroresFinanzas.SaldoInicialClienteNoEncontrado, "No hay un cliente de la empresa con esa clave.");
            }
            else if (t.EsPublicoGeneral || !t.Roles.Contains("cliente"))
            {
                f.Error("cliente", ErroresFinanzas.CreditoClienteNoValido, "El tercero no es un cliente identificado (BR-TER-005).");
            }
            else
            {
                f.Cliente = t;
            }
        }
    }

    /// <summary>R8: ni repetida dentro del archivo ni ya cargada y viva. La unicidad es por cliente, tipo y referencia.</summary>
    private async Task MarcarRepetidasAsync(Guid empresaId, List<FilaDeSaldo> filas, List<Guid> clientes, CancellationToken ct)
    {
        var comparables = filas.Where(f => f.Cliente is not null && f.Tipo is "cargo" or "favor" && f.Referencia.Length > 0).ToList();
        foreach (var grupo in comparables.GroupBy(f => (f.Cliente!.Id, f.Tipo, f.Referencia)))
        {
            foreach (var f in grupo.Skip(1))
            {
                f.Error("referencia", ErroresFinanzas.SaldoInicialReferenciaRepetida, "La misma referencia de este cliente y tipo ya está antes en el archivo.");
            }
        }

        var vivas = new Dictionary<(Guid, string, string), Guid>();
        foreach (var lote in clientes.Chunk(Lote))
        {
            var encontradas = await sql.ListarAsync(
                "SELECT tercero_id, tipo, referencia_anterior, carga_id FROM fin_saldo_inicial_partida WHERE empresa_id = @e AND revertida = 0 AND tercero_id IN (" + Utiles.Lista("@t", lote.Length) + ")",
                l => (Tercero: l.GetGuid(0), Tipo: l.GetString(1), Referencia: l.GetString(2), Carga: l.GetGuid(3)), ct, [("@e", empresaId), .. lote.Select((t, i) => ($"@t{i}", (object?)t))]);
            foreach (var x in encontradas)
            {
                vivas[(x.Tercero, x.Tipo, x.Referencia)] = x.Carga;
            }
        }

        foreach (var f in comparables)
        {
            if (vivas.TryGetValue((f.Cliente!.Id, f.Tipo, f.Referencia), out var carga))
            {
                f.Error("referencia", ErroresFinanzas.SaldoInicialYaCargado, $"Esa partida ya está cargada (carga {carga}): para corregirla, reviértala primero.", carga);
            }
        }
    }

    /// <summary>Las advertencias de R16 (no bloquean) y el resumen por cliente de las filas correctas. Lo del cliente se anota en su primera fila.</summary>
    private async Task<Analisis> AnalizarAsync(
        Guid empresaId, List<FilaDeSaldo> filas, List<Guid> clientes, Dictionary<Guid, ClienteBloqueado> bloqueados, DateOnly hoy, CancellationToken ct)
    {
        var saldos = new Dictionary<Guid, decimal>();
        var lineas = new Dictionary<Guid, LineaFila>();
        var conMovimientos = new HashSet<Guid>();
        foreach (var lote in clientes.Chunk(Lote))
        {
            var en = Utiles.Lista("@t", lote.Length);
            (string, object?)[] p = [("@e", empresaId), .. lote.Select((t, i) => ($"@t{i}", (object?)t))];
            foreach (var (tercero, saldo) in await sql.ListarAsync(
                $"SELECT tercero_id, SUM(saldo) FROM fin_documento_cobrar WHERE empresa_id = @e AND saldo > 0 AND tercero_id IN ({en}) GROUP BY tercero_id", l => (l.GetGuid(0), l.GetDecimal(1)), ct, p))
            {
                saldos[tercero] = saldo;
            }

            if (bloqueados.Count == 0)
            {
                foreach (var linea in await sql.ListarAsync(LibroDeCobranza.SeleccionDeLinea + $" AND tercero_id IN ({en})", LibroDeCobranza.MapaDeLinea, ct, p))
                {
                    lineas[linea.TerceroId] = linea;
                }
            }

            conMovimientos.UnionWith(await sql.ListarAsync(
                $"SELECT tercero_id FROM fin_documento_cobrar WHERE empresa_id = @e AND origen_tipo = 'ven.documento' AND tercero_id IN ({en}) "
                + $"UNION SELECT tercero_id FROM fin_abono WHERE empresa_id = @e AND tercero_id IN ({en}) "
                + $"UNION SELECT tercero_id FROM fin_saldo_favor WHERE empresa_id = @e AND origen_tipo <> 'fin.saldo_inicial' AND tercero_id IN ({en})",
                l => l.GetGuid(0), ct, p));
        }

        foreach (var (tercero, bloqueado) in bloqueados)
        {
            if (bloqueado.Linea is { } linea)
            {
                lineas[tercero] = linea;
            }
        }

        var advertencias = new List<ErrorDeFilaDeSaldo>();
        var resumen = new List<ResumenDeClienteDeCarga>();
        foreach (var grupo in filas.Where(f => f.Errores.Count == 0).GroupBy(f => f.Cliente!.Id))
        {
            var primera = grupo.First();
            var cliente = primera.Cliente!;
            var codigos = new List<string>();
            void Avisar(int fila, string columna, string codigo, string mensaje)
            {
                advertencias.Add(new ErrorDeFilaDeSaldo(fila, columna, codigo, mensaje));
                if (!codigos.Contains(codigo))
                {
                    codigos.Add(codigo);
                }
            }

            var cargos = grupo.Where(f => f.Tipo == "cargo").ToList();
            var porCobrar = cargos.Sum(f => f.Saldo);
            decimal? limite = lineas.TryGetValue(grupo.Key, out var l) && l.Estado == "activa" ? l.Limite : null;
            var excedido = limite is { } tope && ReglasDeFinanzas.Excedido(tope, saldos.GetValueOrDefault(grupo.Key) + porCobrar);
            if (limite is null)
            {
                Avisar(primera.Numero, "cliente", "sin_linea", "El cliente no tiene una línea de crédito activa: puede abonar, pero no comprar a crédito.");
            }

            if (excedido)
            {
                Avisar(primera.Numero, "cliente", "excede_limite", "Con este saldo el cliente supera su límite de crédito.");
            }

            if (cliente.Estado != "activo" || cliente.BloqueadoVentas)
            {
                Avisar(primera.Numero, "cliente", "cliente_inactivo", "El cliente está inactivo o bloqueado para ventas.");
            }

            if (conMovimientos.Contains(grupo.Key))
            {
                Avisar(primera.Numero, "cliente", "cliente_con_movimientos", "El cliente ya tiene movimientos en este sistema: revise que el saldo anterior no los incluya.");
            }

            var vencidos = cargos.Where(f => f.Vence < hoy).ToList();
            foreach (var f in vencidos)
            {
                Avisar(f.Numero, "vence", "vencido", "El documento ya está vencido.");
            }

            resumen.Add(new ResumenDeClienteDeCarga(
                grupo.Key, cliente.Nombre, primera.Clave, cargos.Count, porCobrar, vencidos.Sum(f => f.Saldo), grupo.Where(f => f.Tipo == "favor").Sum(f => f.Saldo), limite, excedido, codigos));
        }

        return new Analisis(
            filas, [.. filas.SelectMany(f => f.Errores).Take(SaldosIniciales.ErroresMaximos)], [.. advertencias.OrderBy(a => a.Fila).Take(SaldosIniciales.ErroresMaximos)],
            [.. resumen.OrderBy(r => r.Nombre, StringComparer.Ordinal).ThenBy(r => r.TerceroId)]);
    }

    private async Task GuardarCargaAsync(ComandosSql destino, Actor actor, Encabezado c, Analisis a, CancellationToken ct) =>
        _ = await destino.EjecutarAsync(
            "INSERT INTO fin_saldo_inicial_carga (id, empresa_id, sucursal_id, estado, nombre_archivo, huella, fecha_corte, total_filas, filas_con_error, filas_con_advertencia, partidas_cargo, importe_por_cobrar, "
            + "partidas_favor, importe_a_favor, clientes, total_por_cobrar_esperado, total_a_favor_esperado, partidas_cargo_esperadas, partidas_favor_esperadas, resumen_clientes, errores, advertencias, "
            + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @estado, @nombre, @h, @corte, @tf, @fe, @fa, @pc, @ic, @pf, @if, @cl, @epc, @eaf, @enc, @enf, @res, @err, @adv, " + Utiles.ValoresDeCreacion + ")",
            ct, Utiles.Origen(actor, reloj.Ahora).Con(
                ("@id", c.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@estado", c.Estado), ("@nombre", c.Nombre), ("@h", c.Huella), ("@corte", c.FechaCorte), ("@tf", a.Filas.Count), ("@fe", a.ConError),
                ("@fa", a.ConAdvertencia), ("@pc", a.Cargos), ("@ic", a.PorCobrar), ("@pf", a.Favores), ("@if", a.AFavor), ("@cl", a.Resumen.Count), ("@epc", c.Esperado?.PorCobrar), ("@eaf", c.Esperado?.AFavor),
                ("@enc", c.Esperado?.PartidasCargo), ("@enf", c.Esperado?.PartidasFavor), ("@res", Json(a.Resumen)), ("@err", Json(a.Errores)), ("@adv", Json(a.Advertencias))));

    private static string Json(object valor) => JsonSerializer.Serialize(valor, RespuestasApi.OpcionesJson);

    /// <summary>La carga que falló al aplicar queda consultable con sus errores y en bitácora (R7, R14) aunque la transacción de la petición se revierta.</summary>
    private async Task GuardarFallidaAsync(Actor actor, Encabezado encabezado, Analisis analisis, CancellationToken cancelacion)
    {
        await using var propia = fabrica.Nueva();
        propia.Auditoria.UsuarioId = actor.UsuarioId;
        propia.Auditoria.DispositivoId = actor.DispositivoId;
        propia.Auditoria.EmpresaId = actor.EmpresaId;
        propia.Auditoria.SucursalId = actor.SucursalId;
        propia.Auditoria.Correlacion = operacion.Auditoria.Correlacion;
        var propio = new ComandosSql(propia);
        _ = await propia.EjecutarAsync(
            async ct =>
            {
                await GuardarCargaAsync(propio, actor, encabezado, analisis, ct);
                await EscritorDeBitacora.EscribirAsync(
                    propia, SaldosIniciales.DocumentoCarga, encabezado.Id, "fallida", null, EscritorDeBitacora.Serializar(Resumen(encabezado.FechaCorte, encabezado.Huella, analisis)),
                    actor.UsuarioId, actor.DispositivoId, null, ct, actor.EmpresaId, actor.SucursalId, reloj.Ahora);
                return Resultado.Correcto();
            },
            cancelacion);
    }

    /// <summary>Documentos, saldos a favor y partidas, en lotes; después los eventos: uno por documento, uno de saldos a favor por cliente y el resumen de la carga.</summary>
    private async Task EscribirPartidasAsync(Actor actor, Guid cargaId, DateOnly corte, Analisis analisis, CancellationToken ct)
    {
        var ahora = Utiles.Truncar(reloj.Ahora);
        var nuevas = analisis.Correctas.Select(f => (Fila: f, Partida: identificadores.Nuevo(), Destino: identificadores.Nuevo())).ToList();
        var cargos = nuevas.Where(n => n.Fila.Tipo == "cargo").ToList();
        var favores = nuevas.Where(n => n.Fila.Tipo == "favor").ToList();
        await InsertarAsync(
            actor, "INSERT INTO fin_documento_cobrar (id, empresa_id, sucursal_id, tercero_id, documento_venta_id, origen_tipo, folio, fecha_documento, importe, saldo, vence, estado, ",
            cargos, n => [n.Destino, actor.EmpresaId, actor.SucursalId, n.Fila.Cliente!.Id, null, SaldosIniciales.Origen, n.Fila.Referencia, n.Fila.FechaDocumento, n.Fila.Saldo, n.Fila.Saldo, n.Fila.Vence, "abierto"], ct);
        await InsertarAsync(
            actor, "INSERT INTO fin_saldo_favor (id, empresa_id, tercero_id, origen_tipo, origen_id, importe, saldo, ",
            favores, n => [n.Destino, actor.EmpresaId, n.Fila.Cliente!.Id, SaldosIniciales.Origen, n.Partida, n.Fila.Saldo, n.Fila.Saldo], ct);
        await InsertarAsync(
            actor, "INSERT INTO fin_saldo_inicial_partida (id, empresa_id, sucursal_id, carga_id, tercero_id, tipo, referencia_anterior, fila, importe, documento_cobrar_id, saldo_favor_id, observaciones, ",
            nuevas, n => [n.Partida, actor.EmpresaId, actor.SucursalId, cargaId, n.Fila.Cliente!.Id, n.Fila.Tipo, n.Fila.Referencia, n.Fila.Numero, n.Fila.Saldo,
                n.Fila.Tipo == "cargo" ? n.Destino : null, n.Fila.Tipo == "favor" ? n.Destino : null, n.Fila.Observaciones], ct);

        foreach (var n in cargos)
        {
            await registro.EventoAsync(
                actor, EventosDeFinanzas.DocumentoCobrarRegistrado,
                new
                {
                    documentoPorCobrarId = n.Destino,
                    terceroId = n.Fila.Cliente!.Id,
                    documentoVentaId = (Guid?)null,
                    folio = n.Fila.Referencia,
                    folioSerie = (string?)null,
                    folioNumero = (long?)null,
                    fechaDocumento = n.Fila.FechaDocumento,
                    importe = n.Fila.Saldo,
                    saldo = n.Fila.Saldo,
                    vence = n.Fila.Vence,
                    estado = "abierto",
                    creadoEn = ahora,
                    origenTipo = SaldosIniciales.Origen,
                    referenciaAnterior = n.Fila.Referencia,
                },
                ct, RegistroDeCambios.VersionDeDocumentoRegistrado);
        }

        foreach (var grupo in favores.GroupBy(n => n.Fila.Cliente!.Id))
        {
            await registro.EventoAsync(
                actor, EventosDeFinanzas.SaldoFavorMovido,
                new
                {
                    terceroId = grupo.Key,
                    movimiento = "alta",
                    saldos = grupo.Select(n => SaldosFavorInternos.CuerpoDeSaldo(new SaldoFavorFila(n.Destino, grupo.Key, SaldosIniciales.Origen, n.Partida, n.Fila.Saldo, n.Fila.Saldo, ahora))).ToList(),
                    aplicaciones = Array.Empty<object>(),
                },
                ct);
        }

        await registro.EventoAsync(
            actor, EventosDeFinanzas.SaldoInicialAplicado,
            new
            {
                cargaId,
                fechaCorte = corte,
                partidasCargo = analisis.Cargos,
                importePorCobrar = analisis.PorCobrar,
                partidasFavor = analisis.Favores,
                importeAFavor = analisis.AFavor,
                clientes = analisis.Resumen.Count,
                creadoEn = ahora,
            },
            ct);
    }

    private async Task InsertarAsync<T>(Actor actor, string insercion, IReadOnlyList<T> elementos, Func<T, object?[]> valores, CancellationToken ct)
    {
        foreach (var lote in elementos.Chunk(Lote))
        {
            var parametros = new List<(string, object?)>(Utiles.Origen(actor, reloj.Ahora));
            var renglones = new List<string>(lote.Length);
            for (var i = 0; i < lote.Length; i++)
            {
                var v = valores(lote[i]);
                var nombres = v.Select((_, j) => string.Create(CultureInfo.InvariantCulture, $"@v{i}_{j}")).ToList();
                parametros.AddRange(v.Select((x, j) => (nombres[j], x)));
                renglones.Add("(" + string.Join(", ", nombres) + ", " + Utiles.ValoresDeCreacion + ")");
            }

            _ = await sql.EjecutarAsync(insercion + Utiles.ColumnasDeCreacion + ") VALUES " + string.Join(", ", renglones), ct, [.. parametros]);
        }
    }
}

/// <summary>Una carga tal como está en la base.</summary>
internal sealed record CargaFila(
    Guid Id, string Estado, string NombreArchivo, byte[] Huella, DateOnly FechaCorte, int TotalFilas, int FilasConError, int FilasConAdvertencia, int PartidasCargo, decimal ImportePorCobrar, int PartidasFavor,
    decimal ImporteAFavor, int Clientes, decimal? EsperadoPorCobrar, decimal? EsperadoAFavor, int? EsperadoCargos, int? EsperadoFavores, Guid? ReversaMotivoId, Guid? ReversaAutorizacionId,
    DateTimeOffset? RevertidaEn, DateTimeOffset CreadoEn, Guid? CreadoPor, int Version);

/// <summary>Lecturas de las cargas de saldos iniciales: la lista, el detalle paginado y lo que impide revertir. Todo por la empresa de la sesión (BR-FIN-001, §14 R12).</summary>
public sealed class ConsultarSaldosIniciales(ComandosSql sql, IUsuarios usuarios, IPermisos permisos, IAutorizaciones autorizaciones)
{
    private const string Columnas =
        "SELECT id, estado, nombre_archivo, huella, fecha_corte, total_filas, filas_con_error, filas_con_advertencia, partidas_cargo, importe_por_cobrar, partidas_favor, importe_a_favor, clientes, "
        + "total_por_cobrar_esperado, total_a_favor_esperado, partidas_cargo_esperadas, partidas_favor_esperadas, reversa_motivo_id, reversa_autorizacion_id, revertida_en, creado_en, creado_por, version";

    internal const string Seleccion = Columnas + " FROM fin_saldo_inicial_carga WHERE empresa_id = @e";

    internal static CargaFila Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), (byte[])l.GetValue(3), Lectura.Dia(l, 4), l.GetInt32(5), l.GetInt32(6), l.GetInt32(7), l.GetInt32(8), l.GetDecimal(9), l.GetInt32(10), l.GetDecimal(11), l.GetInt32(12),
        Lectura.DecimalONulo(l, 13), Lectura.DecimalONulo(l, 14), l.IsDBNull(15) ? null : l.GetInt32(15), l.IsDBNull(16) ? null : l.GetInt32(16), Lectura.GuidONulo(l, 17), Lectura.GuidONulo(l, 18),
        Lectura.FechaONula(l, 19), ComandosSql.Fecha(l, 20), Lectura.GuidONulo(l, 21), l.GetInt32(22));

    public async Task<Resultado<PaginaDeDatos<CargaDeSaldosDto>>> ListarAsync(
        SesionActual sesion, string? estado, DateTimeOffset? desde, DateTimeOffset? hasta, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (estado is not (null or "simulada" or "aplicada" or "fallida" or "revertida"))
        {
            return Resultado.Fallo<PaginaDeDatos<CargaDeSaldosDto>>(ErroresFinanzas.DatoInvalido("estado", "Debe ser simulada, aplicada, fallida o revertida."));
        }

        const string Filtro = " AND (@est IS NULL OR estado = @est) AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta)";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@est", estado), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM fin_saldo_inicial_carga WHERE empresa_id = @e" + Filtro, cancelacion, p);
        var filas = await sql.ListarAsync(Seleccion + Filtro + " ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @o", Mapa, cancelacion, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var tocadas = (await PendientesAsync(sesion.EmpresaId, "carga_id", [.. filas.Where(f => f.Estado == "aplicada").Select(f => f.Id)], cancelacion)).Select(x => x.CargaId).ToHashSet();
        var puede = await permisos.TieneAsync(PermisosDeFinanzas.SaldoInicialCargar, cancelacion);
        var personas = await usuarios.ObtenerAsync([.. filas.Where(f => f.CreadoPor is not null).Select(f => f.CreadoPor!.Value).Distinct()], cancelacion);
        var datos = filas.Select(f => Armar(f, personas, null, null, null, null, null, Acciones(f, puede, tocadas.Contains(f.Id)))).ToList();
        return Resultado.Correcto(new PaginaDeDatos<CargaDeSaldosDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>El objeto carga con sus cuatro listas paginadas con la misma página y tamaño (§14.4).</summary>
    public async Task<Resultado<CargaDeSaldosDto>> ObtenerAsync(SesionActual sesion, Guid id, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var f = await sql.PrimeroAsync(Seleccion + " AND id = @id", Mapa, cancelacion, ("@e", sesion.EmpresaId), ("@id", id));
        if (f is null)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.NoExiste());
        }

        var listas = await sql.ListarAsync(
            "SELECT resumen_clientes, errores, advertencias FROM fin_saldo_inicial_carga WHERE empresa_id = @e AND id = @id",
            l => (Resumen: Lectura.TextoONulo(l, 0), Errores: Lectura.TextoONulo(l, 1), Advertencias: Lectura.TextoONulo(l, 2)), cancelacion, ("@e", sesion.EmpresaId), ("@id", id));
        var partidas = await sql.ListarAsync(
            "SELECT p.id, p.fila, p.tercero_id, p.tipo, p.referencia_anterior, p.importe, COALESCE(d.saldo, s.saldo, 0), p.revertida, p.documento_cobrar_id, p.saldo_favor_id, p.version "
            + "FROM fin_saldo_inicial_partida p LEFT JOIN fin_documento_cobrar d ON d.id = p.documento_cobrar_id AND d.empresa_id = p.empresa_id "
            + "LEFT JOIN fin_saldo_favor s ON s.id = p.saldo_favor_id AND s.empresa_id = p.empresa_id WHERE p.empresa_id = @e AND p.carga_id = @id ORDER BY p.fila, p.id LIMIT @n OFFSET @o",
            l => new PartidaDeCargaDto(l.GetGuid(0), l.GetInt32(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetDecimal(5), l.GetDecimal(6), l.GetBoolean(7), Lectura.GuidONulo(l, 8), Lectura.GuidONulo(l, 9), l.GetInt32(10)),
            cancelacion, ("@e", sesion.EmpresaId), ("@id", id), ("@n", pagina.Tamano), ("@o", pagina.Saltar));
        ReversaDeCargaDto? reversa = null;
        if (f.Estado == "revertida" && f.ReversaMotivoId is { } motivo)
        {
            var resolucion = f.ReversaAutorizacionId is { } a ? await autorizaciones.ResolucionAsync(a, cancelacion) : null;
            reversa = new ReversaDeCargaDto(motivo, resolucion is null ? null : new PersonaDto(resolucion.AutorizadorId, resolucion.AutorizadorNombre), f.RevertidaEn ?? f.CreadoEn);
        }

        var tocada = f.Estado == "aplicada" && (await PendientesAsync(sesion.EmpresaId, "carga_id", [f.Id], cancelacion)).Count > 0;
        var puede = await permisos.TieneAsync(PermisosDeFinanzas.SaldoInicialCargar, cancelacion);
        var personas = await usuarios.ObtenerAsync(f.CreadoPor is { } u ? [u] : [], cancelacion);
        return Resultado.Correcto(Armar(
            f, personas, Pagina<ResumenDeClienteDeCarga>(listas[0].Resumen, pagina), partidas, Pagina<ErrorDeFilaDeSaldo>(listas[0].Errores, pagina), Pagina<ErrorDeFilaDeSaldo>(listas[0].Advertencias, pagina),
            reversa, Acciones(f, puede, tocada)));
    }

    private static List<T> Pagina<T>(string? json, ParametrosDePagina pagina) =>
        json is null ? [] : [.. JsonSerializer.Deserialize<List<T>>(json, RespuestasApi.OpcionesJson)!.Skip(pagina.Saltar).Take(pagina.Tamano)];

    private static IReadOnlyList<string> Acciones(CargaFila f, bool puede, bool tocada) => f.Estado == "aplicada" && puede && !tocada ? ["revertir"] : [];

    private static CargaDeSaldosDto Armar(
        CargaFila f, IReadOnlyDictionary<Guid, UsuarioResumen> personas, IReadOnlyList<ResumenDeClienteDeCarga>? resumen, IReadOnlyList<PartidaDeCargaDto>? partidas, IReadOnlyList<ErrorDeFilaDeSaldo>? errores,
        IReadOnlyList<ErrorDeFilaDeSaldo>? advertencias, ReversaDeCargaDto? reversa, IReadOnlyList<string> acciones)
    {
        var creador = f.CreadoPor is { } id && personas.TryGetValue(id, out var p) ? new PersonaDto(p.Id, p.Nombre) : new PersonaDto(f.CreadoPor ?? Guid.Empty, "Sistema");
        var esperado = f.EsperadoPorCobrar is { } pc && f.EsperadoAFavor is { } af ? new TotalesDeControl(pc, af, f.EsperadoCargos, f.EsperadoFavores) : null;
        return new CargaDeSaldosDto(
            f.Id, f.Estado, f.NombreArchivo, f.FechaCorte, Convert.ToHexStringLower(f.Huella), f.TotalFilas, f.TotalFilas - f.FilasConError, f.FilasConError, f.FilasConAdvertencia, f.PartidasCargo, f.ImportePorCobrar,
            f.PartidasFavor, f.ImporteAFavor, f.Clientes, esperado, resumen, partidas, errores, advertencias, creador, f.CreadoEn, reversa, acciones, f.Version);
    }

    /// <summary>
    /// Lo que impide revertir (R9): las aplicaciones vigentes sobre los documentos y los saldos a favor de las partidas vivas, agrupadas por partida y origen.
    /// <paramref name="columna"/> dice por qué se filtra: <c>carga_id</c> o <c>id</c> (de la partida).
    /// </summary>
    internal async Task<IReadOnlyList<(Guid CargaId, Guid PartidaId, string OrigenTipo, Guid OrigenId, decimal Importe)>> PendientesAsync(
        Guid empresaId, string columna, IReadOnlyList<Guid> ids, CancellationToken cancelacion)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var en = Utiles.Lista("@i", ids.Count);
        return await sql.ListarAsync(
            "SELECT p.carga_id, p.id, a.origen_tipo, a.origen_id, SUM(a.importe) FROM fin_saldo_inicial_partida p "
            + "JOIN fin_abono_aplicacion a ON a.documento_cobrar_id = p.documento_cobrar_id AND a.empresa_id = p.empresa_id "
            + $"WHERE p.empresa_id = @e AND p.revertida = 0 AND p.{columna} IN ({en}) AND a.tipo <> 'reversa' "
            + "AND NOT EXISTS (SELECT 1 FROM fin_abono_aplicacion r WHERE r.compensa_a_id = a.id AND r.empresa_id = a.empresa_id) GROUP BY p.carga_id, p.id, a.origen_tipo, a.origen_id "
            + "UNION ALL SELECT p.carga_id, p.id, u.destino_tipo, u.destino_id, SUM(u.importe) FROM fin_saldo_inicial_partida p "
            + "JOIN fin_saldo_favor_aplicacion u ON u.saldo_favor_id = p.saldo_favor_id AND u.empresa_id = p.empresa_id "
            + $"WHERE p.empresa_id = @e AND p.revertida = 0 AND p.{columna} IN ({en}) AND u.compensa_a_id IS NULL "
            + "AND NOT EXISTS (SELECT 1 FROM fin_saldo_favor_aplicacion c WHERE c.compensa_a_id = u.id AND c.empresa_id = u.empresa_id) GROUP BY p.carga_id, p.id, u.destino_tipo, u.destino_id",
            l => (CargaId: l.GetGuid(0), PartidaId: l.GetGuid(1), OrigenTipo: l.GetString(2), OrigenId: l.GetGuid(3), Importe: l.GetDecimal(4)), cancelacion,
            [("@e", empresaId), .. ids.Select((g, i) => ($"@i{i}", (object?)g))]);
    }

    /// <summary>Los pendientes con el folio de lo que se aplicó, cuando FIN lo conoce (abonos y ventas a crédito).</summary>
    internal async Task<IReadOnlyList<PendienteDeReversaDto>> DescribirAsync(
        Guid empresaId, IReadOnlyList<(Guid CargaId, Guid PartidaId, string OrigenTipo, Guid OrigenId, decimal Importe)> pendientes, CancellationToken cancelacion)
    {
        var resultado = new List<PendienteDeReversaDto>(pendientes.Count);
        foreach (var x in pendientes.OrderBy(x => x.PartidaId, Comparer<Guid>.Create(Utiles.Comparar)).ThenBy(x => x.OrigenId, Comparer<Guid>.Create(Utiles.Comparar)))
        {
            var folio = x.OrigenTipo switch
            {
                "fin.abono" => await sql.PrimeroAsync("SELECT folio FROM fin_abono WHERE empresa_id = @e AND id = @id", l => l.GetString(0), cancelacion, ("@e", empresaId), ("@id", x.OrigenId)),
                "ven.documento" => await sql.PrimeroAsync(
                    "SELECT COALESCE(folio, '') FROM fin_documento_cobrar WHERE empresa_id = @e AND documento_venta_id = @id", l => l.GetString(0), cancelacion, ("@e", empresaId), ("@id", x.OrigenId)),
                _ => null,
            };
            resultado.Add(new PendienteDeReversaDto(x.PartidaId, new OrigenDeOperacion(x.OrigenTipo, x.OrigenId), folio ?? string.Empty, x.Importe));
        }

        return resultado;
    }
}

/// <summary>
/// La reversa de una carga completa o de una partida (SPEC-FIN-001 §14.4, R9): solo de lo que nadie ha tocado, con motivo y con una autorización ligada a la acción, al documento
/// y al importe vigente. No borra ni edita: agrega la cancelación al libro y agota el saldo a favor.
/// </summary>
public sealed class RevertirSaldosIniciales(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LibroDeCobranza libro, RegistroDeCambios registro, ConsultarSaldosIniciales consultas, IMotivos motivos,
    IAutorizaciones autorizaciones, ITerceros terceros, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private sealed record Partida(Guid Id, Guid CargaId, Guid TerceroId, string Tipo, string Referencia, decimal Importe, Guid? DocumentoId, Guid? SaldoFavorId, bool Revertida, int Version);

    private const string SeleccionDePartida =
        "SELECT id, carga_id, tercero_id, tipo, referencia_anterior, importe, documento_cobrar_id, saldo_favor_id, revertida, version FROM fin_saldo_inicial_partida WHERE empresa_id = @e";

    private static Partida Mapa(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetDecimal(5), Lectura.GuidONulo(l, 6), Lectura.GuidONulo(l, 7), l.GetBoolean(8), l.GetInt32(9));

    public Task<Resultado<CargaDeSaldosDto>> CargaAsync(Guid cargaId, PeticionDeReversaDeSaldo peticion, CancellationToken cancelacion) => EjecutarAsync(cargaId, null, peticion, cancelacion);

    public Task<Resultado<CargaDeSaldosDto>> PartidaAsync(Guid partidaId, PeticionDeReversaDeSaldo peticion, CancellationToken cancelacion) => EjecutarAsync(null, partidaId, peticion, cancelacion);

    private async Task<Resultado<CargaDeSaldosDto>> EjecutarAsync(Guid? cargaPedida, Guid? partidaPedida, PeticionDeReversaDeSaldo peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var errores = new List<DetalleError>();
        if (peticion.OperacionId is null || peticion.OperacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("operacionId", "Es obligatorio."));
        }

        if (peticion.MotivoId is null || peticion.MotivoId == Guid.Empty)
        {
            errores.Add(new DetalleError("motivoId", "Es obligatorio."));
        }

        if (peticion.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.DatosInvalidos(errores));
        }

        return await ReintentoDeOperacion.EjecutarAsync(
            operacion, "fin.saldo_inicial.revertir",
            (_, ct) => operacion.EjecutarAsync(c => EnTransaccionAsync(cargaPedida, partidaPedida, peticion, c), ct),
            null, cancelacion);
    }

    private async Task<Resultado<CargaDeSaldosDto>> EnTransaccionAsync(Guid? cargaPedida, Guid? partidaPedida, PeticionDeReversaDeSaldo peticion, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        var empresa = actor.EmpresaId;
        var operacionId = peticion.OperacionId!.Value;
        var motivoId = peticion.MotivoId!.Value;

        var visibles = partidaPedida is { } pedida
            ? await sql.ListarAsync(SeleccionDePartida + " AND id = @id", Mapa, ct, ("@e", empresa), ("@id", pedida))
            : await sql.ListarAsync(SeleccionDePartida + " AND carga_id = @id", Mapa, ct, ("@e", empresa), ("@id", cargaPedida));
        var cargaId = cargaPedida ?? (visibles.Count > 0 ? visibles[0].CargaId : Guid.Empty);
        if ((partidaPedida is not null && visibles.Count == 0)
            || await sql.ContarAsync("SELECT COUNT(*) FROM fin_saldo_inicial_carga WHERE empresa_id = @e AND id = @id", ct, ("@e", empresa), ("@id", cargaId)) == 0)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.NoExiste());
        }

        // R13: primero el candado de cada cliente, en orden de cliente; después la carga, sus partidas y, por identificador, documentos y saldos a favor.
        var clientes = new List<ClienteBloqueado>();
        foreach (var tercero in visibles.Select(p => p.TerceroId).Distinct().OrderBy(i => i, Comparer<Guid>.Create(Utiles.Comparar)))
        {
            clientes.Add(await libro.BloquearClienteAsync(empresa, tercero, ct));
        }

        var carga = (await sql.PrimeroAsync(ConsultarSaldosIniciales.Seleccion + " AND id = @id FOR UPDATE", ConsultarSaldosIniciales.Mapa, ct, ("@e", empresa), ("@id", cargaId)))!;
        if (await RepetidaAsync(sesion, empresa, operacionId, ct) is { } yaHecha)
        {
            return yaHecha;
        }

        var partidas = partidaPedida is { } una
            ? await sql.ListarAsync(SeleccionDePartida + " AND id = @id FOR UPDATE", Mapa, ct, ("@e", empresa), ("@id", una))
            : await sql.ListarAsync(SeleccionDePartida + " AND carga_id = @id ORDER BY id FOR UPDATE", Mapa, ct, ("@e", empresa), ("@id", cargaId));
        if (carga.Estado != "aplicada" || (partidaPedida is not null && partidas[0].Revertida))
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.TransicionDeSaldoInicial());
        }

        if (peticion.Version != (partidaPedida is null ? carga.Version : partidas[0].Version))
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.VersionObsoleta());
        }

        if (!await motivos.ExisteActivoDeTipoAsync(empresa, motivoId, SaldosIniciales.TipoDeMotivo, ct))
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.DatoInvalido("motivoId", "El motivo no existe, no está activo o no es de reversa de saldo inicial."));
        }

        var vivas = partidas.Where(p => !p.Revertida).ToList();
        var documentos = new Dictionary<Guid, DocumentoFila>();
        var favores = new Dictionary<Guid, SaldoFavorFila>();
        foreach (var cliente in clientes)
        {
            var suyas = vivas.Where(p => p.TerceroId == cliente.TerceroId).ToList();
            foreach (var d in await libro.BloquearDocumentosAsync(cliente, [.. suyas.Where(p => p.DocumentoId is not null).Select(p => p.DocumentoId!.Value)], ct))
            {
                documentos[d.Id] = d;
            }

            foreach (var f in await SaldosFavorInternos.BloquearAsync(sql, cliente, [.. suyas.Where(p => p.SaldoFavorId is not null).Select(p => p.SaldoFavorId!.Value)], ct))
            {
                favores[f.Id] = f;
            }
        }

        var pendientes = await consultas.PendientesAsync(empresa, partidaPedida is null ? "carga_id" : "id", [partidaPedida ?? cargaId], ct);
        if (pendientes.Count > 0)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.SaldoInicialConAplicacionesVigentes(await consultas.DescribirAsync(empresa, pendientes, ct)));
        }

        var porCobrar = documentos.Values.Sum(d => d.Saldo);
        var aFavor = favores.Values.Sum(f => f.Saldo);
        var documentoTipo = partidaPedida is null ? SaldosIniciales.DocumentoCarga : SaldosIniciales.DocumentoPartida;
        var documentoId = partidaPedida ?? cargaId;
        var detalles = new List<DetalleDeAutorizacion>
        {
            new("Fecha de corte", carga.FechaCorte.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new("Por cobrar que se cancela", porCobrar.ToString("0.00", CultureInfo.InvariantCulture)),
            new("Saldo a favor que se retira", aFavor.ToString("0.00", CultureInfo.InvariantCulture)),
        };
        if (partidaPedida is not null)
        {
            var nombre = (await terceros.ObtenerAsync(empresa, partidas[0].TerceroId, ct))?.Nombre ?? string.Empty;
            detalles.InsertRange(0, [new("Cliente", nombre), new("Referencia", partidas[0].Referencia)]);
        }

        var exigida = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeFinanzas.SaldoInicialAutorizarReversa, documentoTipo, documentoId, porCobrar + aFavor, UnidadDeValor.Importe, 0m, true, peticion.AutorizacionId,
                Descripcion: partidaPedida is null ? "Reversa de una carga de saldos iniciales" : "Reversa de una partida de saldos iniciales", Detalles: detalles),
            ct);
        if (!exigida.EsCorrecto)
        {
            return Resultado.Fallo<CargaDeSaldosDto>(exigida.Error!);
        }

        var autorizacion = exigida.Valor;
        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            // Antes de cualquier efecto: si otra reversa con esta operación está en curso (de otra carga), la llave primaria hace esperar a esta.
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_saldo_inicial_reversa_operacion (empresa_id, operacion_id, sucursal_id, carga_id, creado_en, creado_por) VALUES (@e, @op, @s, @carga, @ahora, @u)",
                ct, ("@e", empresa), ("@op", operacionId), ("@s", actor.SucursalId), ("@carga", cargaId), ("@ahora", ahora), ("@u", actor.UsuarioId));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // La otra confirmó después de la consulta de arriba: se responde con su registro y todo lo de aquí, también la autorización usada, se revierte.
            return (await RepetidaAsync(sesion, empresa, operacionId, ct))!;
        }

        var origen = new OrigenDeOperacion(SaldosIniciales.OrigenDeReversa, operacionId);
        foreach (var cliente in clientes)
        {
            var aplicaciones = new List<AplicacionDeEvento>();
            var estados = new List<SaldoPorCobrar>();
            var usos = new List<object>();
            var saldos = new List<object>();
            foreach (var p in vivas.Where(p => p.TerceroId == cliente.TerceroId))
            {
                if (p.DocumentoId is { } d)
                {
                    var (aplicacion, estado) = await libro.AplicarAsync(actor, documentos[d], origen, "cancelacion", documentos[d].Saldo, null, ct);
                    aplicaciones.Add(aplicacion);
                    estados.Add(estado);
                }
                else
                {
                    var favor = favores[p.SaldoFavorId!.Value];
                    var (uso, nuevo) = await SaldosFavorInternos.UsarAsync(sql, registro, identificadores, reloj, actor, favor, origen, favor.Saldo, null, "revertir_saldo_inicial", ct, autorizacion, anotar: false);
                    usos.Add(SaldosFavorInternos.CuerpoDeUso(uso));
                    saldos.Add(SaldosFavorInternos.CuerpoDeSaldo(nuevo));
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE fin_saldo_inicial_partida SET revertida = 1, reversa_operacion_id = @op, revertida_en = @ahora, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                    ct, Utiles.Origen(actor, reloj.Ahora).Con(("@op", operacionId), ("@id", p.Id), ("@e", empresa)));
            }

            if (usos.Count > 0)
            {
                await registro.EventoAsync(actor, EventosDeFinanzas.SaldoFavorMovido, new { terceroId = cliente.TerceroId, movimiento = "aplicacion", saldos, aplicaciones = usos }, ct);
            }

            if (aplicaciones.Count > 0)
            {
                await registro.EventoAsync(actor, EventosDeFinanzas.AplicacionRegistrada, new { terceroId = cliente.TerceroId, origen, aplicaciones, documentos = estados }, ct);
            }
        }

        if (partidaPedida is null)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE fin_saldo_inicial_carga SET estado = 'revertida', reversa_motivo_id = @m, reversa_autorizacion_id = @a, reversa_operacion_id = @op, revertida_en = @ahora, " + Utiles.AsignacionDeCambio
                + " WHERE id = @id AND empresa_id = @e",
                ct, Utiles.Origen(actor, reloj.Ahora).Con(("@m", motivoId), ("@a", autorizacion), ("@op", operacionId), ("@id", cargaId), ("@e", empresa)));
        }
        else
        {
            // La carga sigue aplicada, pero cambió: quien tenga una versión anterior de ella vuelve a leerla antes de revertirla entera.
            _ = await sql.EjecutarAsync(
                "UPDATE fin_saldo_inicial_carga SET " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e", ct, Utiles.Origen(actor, reloj.Ahora).Con(("@id", cargaId), ("@e", empresa)));
        }

        await registro.BitacoraAsync(
            documentoTipo, documentoId, "revertir", new Dictionary<string, object?> { ["estado"] = partidaPedida is null ? "aplicada" : "viva" },
            new Dictionary<string, object?>
            {
                ["estado"] = "revertida",
                ["carga_id"] = cargaId,
                ["operacion_id"] = operacionId,
                ["motivo_id"] = motivoId,
                ["importe"] = porCobrar + aFavor,
                ["importe_por_cobrar"] = porCobrar,
                ["importe_a_favor"] = aFavor,
            },
            ct, autorizacion);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.SaldoInicialRevertido,
            new { cargaId, partidaIds = vivas.Select(p => p.Id).ToList(), operacionId, motivoId, autorizacionId = autorizacion, importePorCobrar = porCobrar, importeAFavor = aFavor, creadoEn = ahora }, ct);
        return await consultas.ObtenerAsync(sesion, cargaId, new ParametrosDePagina(1, 50), ct);
    }

    /// <summary>La negativa con el registro si la operación ya revirtió algo: la guardan las partidas y, en la reversa de una carga entera, también la carga (puede no tener partidas vivas).</summary>
    private async Task<Resultado<CargaDeSaldosDto>?> RepetidaAsync(SesionActual sesion, Guid empresa, Guid operacionId, CancellationToken ct)
    {
        var repetida = await sql.ListarAsync(
            "SELECT id FROM fin_saldo_inicial_carga WHERE empresa_id = @e AND reversa_operacion_id = @op "
            + "UNION ALL SELECT carga_id FROM fin_saldo_inicial_partida WHERE empresa_id = @e AND reversa_operacion_id = @op LIMIT 1",
            l => l.GetGuid(0), ct, ("@e", empresa), ("@op", operacionId));
        if (repetida.Count == 0)
        {
            return null;
        }

        var registrada = await consultas.ObtenerAsync(sesion, repetida[0], new ParametrosDePagina(1, 50), ct);
        return Resultado.Fallo<CargaDeSaldosDto>(ErroresFinanzas.OperacionDeSaldoRepetida(registrada.Valor));
    }
}

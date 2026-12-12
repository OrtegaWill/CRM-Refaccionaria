using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion.Sincronizacion;

/// <summary>
/// La sección de VEN de la versión de ámbito <c>empresa</c>: las reglas de descuento (SPEC-SYN-002 §5, §7.2 y §8.5; IT-527). Dato de empresa que administra
/// el central y llega con un solo número junto con CORE y CAT. <c>ExportarAsync</c> corre en el central; <c>ValidarAsync</c> y <c>ActivarAsync</c> en la
/// sucursal e ignoran los bloques de otra sección. Activar escribe solo las reglas distintas y nunca borra una (se desactivan, SPEC-VEN-001 §6.1).
/// Las ventas ya hechas no cambian: cada línea guarda su copia del descuento (BR-VEN-007); el cálculo (un descuento por línea, el mayor, BR-VEN-004) no se toca.
/// </summary>
public sealed class SeccionDeVersionDeDescuentos(ComandosSql sql, IReloj reloj, IConfiguracionDeEmpresa empresas) : ISeccionDeVersion
{
    public const int Formato = 1;
    public const string Seccion = "ven";
    public const string Lista = "reglasDescuento";

    private const string FormatoFecha = "yyyy-MM-dd'T'HH:mm:ss.fff";

    private const string Columnas = "id, empresa_id, tipo, nombre, concepto_id, categoria_id, cantidad_minima, porcentaje, vigente_desde, vigente_hasta, activa";

    private static readonly string[] Tipos = [TiposDeDescuento.Producto, TiposDeDescuento.Categoria, TiposDeDescuento.Volumen, TiposDeDescuento.Promocion];

    public string Ambito => "empresa";

    public async Task<BloqueDeVersion> ExportarAsync(Guid empresaId, CancellationToken cancelacion)
    {
        if (await empresas.PreciosConImpuestoAsync(empresaId, cancelacion) is null)
        {
            throw new InvalidOperationException("ven.version.empresa_no_existe: la empresa no existe.");
        }

        using var memoria = new MemoryStream();
        await using (var w = Escritor(memoria))
        {
            w.WriteStartObject();
            w.WriteNumber("formato", Formato);
            w.WriteString("seccion", Seccion);
            w.WriteString("empresaId", empresaId.ToString("D", CultureInfo.InvariantCulture));
            w.WriteStartArray(Lista);
            foreach (var regla in await LeerAsync(empresaId, cancelacion))
            {
                EscribirFila(w, regla);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return new BloqueDeVersion(Ambito, Encoding.UTF8.GetString(memoria.ToArray()));
    }

    public async Task<IReadOnlyList<string>> ValidarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(bloque.Contenido);
        }
        catch (JsonException)
        {
            // Un bloque que no es JSON no es de nadie: CORE ya lo reporta.
            return [];
        }

        using (documento)
        {
            if (!EsDeVentas(documento.RootElement))
            {
                return [];
            }

            var motivos = new List<string>();
            if (Leer(documento.RootElement, motivos) is not { } leido)
            {
                return motivos;
            }

            Revisar(leido, motivos);
            var ids = leido.Reglas.Select(r => r.Id).ToHashSet();

            // Un identificador que en la base es de otra empresa no se toca, aunque el bloque lo traiga con la empresa propia (BR-CORE-001).
            var ajenos = await sql.ListarAsync("SELECT id FROM ven_regla_descuento WHERE empresa_id <> @e", l => l.GetGuid(0), cancelacion, ("@e", leido.EmpresaId));
            motivos.AddRange(ajenos.Where(ids.Contains).Select(id => "ven.version.otra_empresa: " + id));
            return motivos.Count > 50 ? [.. motivos.Take(50), $"ven.version.mas_motivos: {motivos.Count - 50} más"] : motivos;
        }
    }

    public async Task ActivarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        using var documento = JsonDocument.Parse(bloque.Contenido);
        if (!EsDeVentas(documento.RootElement))
        {
            return;
        }

        var motivos = new List<string>();
        var leido = Leer(documento.RootElement, motivos) ?? throw new InvalidOperationException(string.Join("; ", motivos));

        // Defensa: SYN solo activa lo validado, pero una regla de otra empresa o que la tabla rechazaría nunca se escribe (BR-CORE-001).
        Revisar(leido, motivos);
        if (motivos.Count > 0)
        {
            throw new InvalidOperationException(string.Join("; ", motivos.Take(50)));
        }

        // La empresa es de CORE y puede llegar en el bloque de CORE de esta misma versión, que se activa antes (CoreModulo se registra antes que VEN).
        if (await empresas.PreciosConImpuestoAsync(leido.EmpresaId, cancelacion) is null)
        {
            throw new InvalidOperationException("ven.version.referencia_faltante: empresa " + leido.EmpresaId);
        }

        var ahora = reloj.Ahora;
        var existentes = (await LeerAsync(leido.EmpresaId, cancelacion)).ToDictionary(r => r.Id, Canonica);
        try
        {
            foreach (var regla in leido.Reglas)
            {
                if (!existentes.TryGetValue(regla.Id, out var actual))
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO ven_regla_descuento ({Columnas}, creado_en, version) "
                        + "VALUES (@id, @e, @tipo, @nombre, @c, @k, @min, @p, @desde, @hasta, @activa, @ahora, 1)",
                        cancelacion, Parametros(regla, ahora));
                }
                else if (actual != Canonica(regla))
                {
                    // La empresa y el tipo no cambian (el tipo tampoco cambia por la ruta); el WHERE asegura la empresa.
                    _ = await sql.EjecutarAsync(
                        "UPDATE ven_regla_descuento SET tipo = @tipo, nombre = @nombre, concepto_id = @c, categoria_id = @k, cantidad_minima = @min, porcentaje = @p, "
                        + "vigente_desde = @desde, vigente_hasta = @hasta, activa = @activa, actualizado_en = @ahora, actualizado_por = NULL, version = version + 1 "
                        + "WHERE id = @id AND empresa_id = @e",
                        cancelacion, Parametros(regla, ahora));
                }
            }
        }
        catch (MySqlException ex) when (ex.Number is 1062 or 1451 or 1452 or 3819)
        {
            throw new InvalidOperationException("ven.version.activacion_rechazada: " + ex.Message, ex);
        }
    }

    internal static bool EsDeVentas(JsonElement raiz) =>
        raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("seccion", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() == Seccion;

    private static (string, object?)[] Parametros(Regla r, DateTimeOffset ahora) =>
    [
        ("@id", r.Id), ("@e", r.EmpresaId), ("@tipo", r.Tipo), ("@nombre", r.Nombre), ("@c", r.ConceptoId), ("@k", r.CategoriaId), ("@min", r.CantidadMinima),
        ("@p", r.Porcentaje), ("@desde", r.VigenteDesde), ("@hasta", r.VigenteHasta), ("@activa", r.Activa), ("@ahora", ahora),
    ];

    private Task<IReadOnlyList<Regla>> LeerAsync(Guid empresaId, CancellationToken ct) =>
        sql.ListarAsync($"SELECT {Columnas} FROM ven_regla_descuento WHERE empresa_id = @e ORDER BY id", Mapa, ct, ("@e", empresaId));

    private static Regla Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.IsDBNull(4) ? null : l.GetGuid(4), l.IsDBNull(5) ? null : l.GetGuid(5),
        l.IsDBNull(6) ? null : l.GetDecimal(6), l.GetDecimal(7), Utc(l.GetDateTime(8)), l.IsDBNull(9) ? null : Utc(l.GetDateTime(9)), l.GetBoolean(10));

    private static DateTime Utc(DateTime fecha) => DateTime.SpecifyKind(fecha, DateTimeKind.Utc);

    /// <summary>Lee el bloque; si el formato no sirve agrega el motivo y devuelve nulo.</summary>
    private static BloqueDeDescuentos? Leer(JsonElement raiz, List<string> motivos)
    {
        if (!raiz.TryGetProperty("formato", out var formato) || formato.ValueKind != JsonValueKind.Number || !formato.TryGetInt32(out var f) || f != Formato)
        {
            motivos.Add("ven.version.formato_no_soportado");
            return null;
        }

        if (!raiz.TryGetProperty(Lista, out var lista) || lista.ValueKind != JsonValueKind.Array)
        {
            motivos.Add("ven.version.formato_invalido: falta " + Lista);
            return null;
        }

        try
        {
            var empresa = Guid.ParseExact(raiz.GetProperty("empresaId").GetString()!, "D");
            return new BloqueDeDescuentos(empresa, [.. lista.EnumerateArray().Select(DesdeJson)]);
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentNullException or OverflowException)
        {
            motivos.Add("ven.version.formato_invalido: " + ex.GetType().Name);
            return null;
        }
    }

    private static Regla DesdeJson(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("fila");
        }

        Guid? GuidONulo(string p) => e.GetProperty(p) is { ValueKind: JsonValueKind.Null } ? null : Guid.ParseExact(e.GetProperty(p).GetString()!, "D");
        DateTime? FechaONula(string p) => e.GetProperty(p) is { ValueKind: JsonValueKind.Null }
            ? null
            : DateTime.SpecifyKind(DateTime.ParseExact(e.GetProperty(p).GetString()!, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None), DateTimeKind.Utc);
        decimal Numero(JsonElement v) => v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : throw new FormatException("numero");
        string Texto(string p) => e.GetProperty(p).GetString() ?? throw new FormatException(p);

        return new Regla(
            GuidONulo("id") ?? throw new FormatException("id"), GuidONulo("empresaId") ?? throw new FormatException("empresaId"), Texto("tipo"), Texto("nombre"),
            GuidONulo("conceptoId"), GuidONulo("categoriaId"), e.GetProperty("cantidadMinima") is { ValueKind: JsonValueKind.Null } ? null : Numero(e.GetProperty("cantidadMinima")),
            Numero(e.GetProperty("porcentaje")), FechaONula("vigenteDesde") ?? throw new FormatException("vigenteDesde"), FechaONula("vigenteHasta"), e.GetProperty("activa").GetBoolean());
    }

    /// <summary>Lo que el bloque debe cumplir sin mirar la base: empresa, ids únicos y las reglas de la tabla <c>ven_regla_descuento</c> (ven/0001).</summary>
    private static void Revisar(BloqueDeDescuentos b, List<string> motivos)
    {
        motivos.AddRange(b.Reglas.Where(r => r.EmpresaId != b.EmpresaId).Select(r => "ven.version.otra_empresa: " + r.Id));
        motivos.AddRange(b.Reglas.GroupBy(r => r.Id).Where(g => g.Count() > 1).Select(g => "ven.version.id_repetido: " + g.Key));
        foreach (var r in b.Reglas)
        {
            if (Motivo(r) is { } motivo)
            {
                motivos.Add($"ven.version.regla_no_valida: {r.Id} {motivo}");
            }
        }
    }

    private static string? Motivo(Regla r)
    {
        if (!Tipos.Contains(r.Tipo))
        {
            return "tipo";
        }

        if (r.Nombre.Trim().Length == 0 || r.Nombre.Length > 200)
        {
            return "nombre";
        }

        if (r.Porcentaje <= 0 || r.Porcentaje > 100 || decimal.Round(r.Porcentaje, 4) != r.Porcentaje)
        {
            return "porcentaje";
        }

        if (r.VigenteHasta is { } hasta && hasta < r.VigenteDesde)
        {
            return "vigenteHasta";
        }

        if (r.Tipo == TiposDeDescuento.Volumen
            ? r.CantidadMinima is not { } minima || minima <= 0 || decimal.Round(minima, 4) != minima || minima >= 10_000_000_000m
            : r.CantidadMinima is not null)
        {
            return "cantidadMinima";
        }

        var alcanceValido = r.Tipo switch
        {
            TiposDeDescuento.Producto => r.ConceptoId is not null && r.CategoriaId is null,
            TiposDeDescuento.Categoria => r.CategoriaId is not null && r.ConceptoId is null,
            _ => r.ConceptoId is null || r.CategoriaId is null,
        };
        return alcanceValido ? null : "alcance";
    }

    /// <summary>Una regla en su forma canónica: dos reglas con los mismos datos dan el mismo texto (así se decide cuáles son distintas al activar).</summary>
    private static string Canonica(Regla r)
    {
        using var memoria = new MemoryStream();
        using (var w = Escritor(memoria))
        {
            EscribirFila(w, r);
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    private static Utf8JsonWriter Escritor(Stream destino) => new(destino, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static void EscribirFila(Utf8JsonWriter w, Regla r)
    {
        static string G(Guid g) => g.ToString("D", CultureInfo.InvariantCulture);
        void GuidONulo(string p, Guid? g)
        {
            if (g is { } v)
            {
                w.WriteString(p, G(v));
            }
            else
            {
                w.WriteNull(p);
            }
        }

        void Fecha(string p, DateTime? f)
        {
            if (f is { } v)
            {
                w.WriteString(p, v.ToString(FormatoFecha, CultureInfo.InvariantCulture));
            }
            else
            {
                w.WriteNull(p);
            }
        }

        void Cuatro(string p, decimal? d)
        {
            w.WritePropertyName(p);
            if (d is { } v)
            {
                w.WriteRawValue(v.ToString("F4", CultureInfo.InvariantCulture));
            }
            else
            {
                w.WriteNullValue();
            }
        }

        w.WriteStartObject();
        w.WriteString("id", G(r.Id));
        w.WriteString("empresaId", G(r.EmpresaId));
        w.WriteString("tipo", r.Tipo);
        w.WriteString("nombre", r.Nombre);
        GuidONulo("conceptoId", r.ConceptoId);
        GuidONulo("categoriaId", r.CategoriaId);
        Cuatro("cantidadMinima", r.CantidadMinima);
        Cuatro("porcentaje", r.Porcentaje);
        Fecha("vigenteDesde", r.VigenteDesde);
        Fecha("vigenteHasta", r.VigenteHasta);
        w.WriteBoolean("activa", r.Activa);
        w.WriteEndObject();
    }

    private sealed record Regla(
        Guid Id, Guid EmpresaId, string Tipo, string Nombre, Guid? ConceptoId, Guid? CategoriaId, decimal? CantidadMinima, decimal Porcentaje, DateTime VigenteDesde,
        DateTime? VigenteHasta, bool Activa);

    private sealed record BloqueDeDescuentos(Guid EmpresaId, IReadOnlyList<Regla> Reglas);
}

using System.Globalization;
using System.Text.Json;

namespace Plataforma.Core.Dominio.Licencias;

/// <summary>Tipo de derecho (SPEC-SYN-004 §5.1).</summary>
public enum TipoDeDerecho
{
    Modulo,
    Limite,
    Servicio,
}

/// <summary>Nivel del alcance de un derecho.</summary>
public enum NivelDeAlcance
{
    Organizacion,
    Empresa,
    Sucursal,
}

/// <summary>Modalidad comercial de un derecho. No cambia el cálculo: solo se informa.</summary>
public enum ModalidadDeDerecho
{
    Renta,
    PagoUnico,
    Prueba,
    Cortesia,
}

/// <summary>A quién aplica un derecho: el nivel y su identificador.</summary>
public sealed record AlcanceDeDerecho(NivelDeAlcance Nivel, Guid Id);

/// <summary>
/// Un derecho de la licencia (§5.1). <see cref="Valor"/> nulo es «sin tope» y no aplica a módulos; <see cref="Hasta"/> nulo no vence.
/// Los días de gracia los fija quien emite: el código no pone valor (N3).
/// </summary>
public sealed record Derecho(
    TipoDeDerecho Tipo,
    string Codigo,
    int? Valor,
    AlcanceDeDerecho Alcance,
    ModalidadDeDerecho Modalidad,
    DateOnly Desde,
    DateOnly? Hasta,
    int GraciaDias);

/// <summary>El documento de licencia, formato 1 (§6). Se obtiene solo de <see cref="VerificadorDeLicencia"/> o de <see cref="Licencia.Leer"/>.</summary>
public sealed record Licencia(
    int Formato,
    Guid LicenciaId,
    long Numero,
    long? SustituyeA,
    Guid OrganizacionId,
    DateTimeOffset EmitidaEn,
    DateTimeOffset HoraDeEmision,
    IReadOnlyList<Derecho> Derechos,
    string Contacto)
{
    /// <summary>Único formato que esta versión entiende.</summary>
    public const int FormatoActual = 1;

    /// <summary>
    /// Lee el documento desde sus bytes UTF-8 (ya verificados). Devuelve el motivo en palabras si algún campo falta o no es válido.
    /// Un formato distinto de 1 se rechaza.
    /// </summary>
    public static (Licencia? Licencia, string? Motivo) Leer(ReadOnlySpan<byte> utf8)
    {
        try
        {
            var lector = new Utf8JsonReader(utf8);
            using var documento = JsonDocument.ParseValue(ref lector);
            return LeerRaiz(documento.RootElement);
        }
        catch (JsonException)
        {
            return (null, "El documento no es JSON válido.");
        }
    }

    private static (Licencia?, string?) LeerRaiz(JsonElement raiz)
    {
        if (raiz.ValueKind != JsonValueKind.Object)
        {
            return (null, "El documento no es un objeto.");
        }

        if (!Entero(raiz, "formato", out var formato) || formato != FormatoActual)
        {
            return (null, "El formato de la licencia no es el que esta versión entiende.");
        }

        if (!Identificador(raiz, "licenciaId", out var licenciaId) || !Identificador(raiz, "organizacionId", out var organizacionId))
        {
            return (null, "Falta el identificador de la licencia o de la organización.");
        }

        if (!Largo(raiz, "numero", out var numero) || numero < 1)
        {
            return (null, "El número de la licencia no es válido.");
        }

        long? sustituyeA = null;
        if (raiz.TryGetProperty("sustituyeA", out var sustituye) && sustituye.ValueKind != JsonValueKind.Null)
        {
            if (sustituye.ValueKind != JsonValueKind.Number || !sustituye.TryGetInt64(out var anterior) || anterior < 1 || anterior >= numero)
            {
                return (null, "La licencia que sustituye no es válida.");
            }

            sustituyeA = anterior;
        }

        if (!Hora(raiz, "emitidaEn", out var emitidaEn) || !Hora(raiz, "horaDeEmision", out var horaDeEmision))
        {
            return (null, "Falta la fecha de emisión.");
        }

        if (!raiz.TryGetProperty("derechos", out var lista) || lista.ValueKind != JsonValueKind.Array)
        {
            return (null, "Falta la lista de derechos.");
        }

        var derechos = new List<Derecho>();
        var posicion = 0;
        foreach (var elemento in lista.EnumerateArray())
        {
            posicion++;
            var derecho = LeerDerecho(elemento);
            if (derecho is null)
            {
                return (null, $"El derecho {posicion.ToString(CultureInfo.InvariantCulture)} no es válido.");
            }

            derechos.Add(derecho);
        }

        var contacto = raiz.TryGetProperty("contacto", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString()! : string.Empty;
        return (new Licencia(formato, licenciaId, numero, sustituyeA, organizacionId, emitidaEn, horaDeEmision, derechos, contacto), null);
    }

    private static Derecho? LeerDerecho(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object
            || !Texto(e, "tipo", out var tipoTexto)
            || !Texto(e, "codigo", out var codigo)
            || !Texto(e, "modalidad", out var modalidadTexto)
            || !Fecha(e, "desde", out var desde)
            || !Entero(e, "graciaDias", out var gracia) || gracia < 0
            || !e.TryGetProperty("alcance", out var alcance) || alcance.ValueKind != JsonValueKind.Object
            || !Texto(alcance, "nivel", out var nivelTexto)
            || !Identificador(alcance, "id", out var alcanceId))
        {
            return null;
        }

        TipoDeDerecho? tipo = tipoTexto switch
        {
            "modulo" => TipoDeDerecho.Modulo,
            "limite" => TipoDeDerecho.Limite,
            "servicio" => TipoDeDerecho.Servicio,
            _ => null,
        };
        NivelDeAlcance? nivel = nivelTexto switch
        {
            "organizacion" => NivelDeAlcance.Organizacion,
            "empresa" => NivelDeAlcance.Empresa,
            "sucursal" => NivelDeAlcance.Sucursal,
            _ => null,
        };
        ModalidadDeDerecho? modalidad = modalidadTexto switch
        {
            "renta" => ModalidadDeDerecho.Renta,
            "pagoUnico" => ModalidadDeDerecho.PagoUnico,
            "prueba" => ModalidadDeDerecho.Prueba,
            "cortesia" => ModalidadDeDerecho.Cortesia,
            _ => null,
        };
        if (tipo is null || nivel is null || modalidad is null || string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        int? valor = null;
        if (tipo == TipoDeDerecho.Limite && e.TryGetProperty("valor", out var v) && v.ValueKind != JsonValueKind.Null)
        {
            if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var numero) || numero < 0)
            {
                return null;
            }

            valor = numero;
        }

        DateOnly? hasta = null;
        if (e.TryGetProperty("hasta", out var h) && h.ValueKind != JsonValueKind.Null)
        {
            if (!Fecha(e, "hasta", out var fin) || fin < desde)
            {
                return null;
            }

            hasta = fin;
        }

        return new Derecho(tipo.Value, codigo, valor, new AlcanceDeDerecho(nivel.Value, alcanceId), modalidad.Value, desde, hasta, gracia);
    }

    private static bool Texto(JsonElement o, string nombre, out string valor)
    {
        valor = o.TryGetProperty(nombre, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString()! : string.Empty;
        return valor.Length > 0;
    }

    private static bool Entero(JsonElement o, string nombre, out int valor)
    {
        valor = 0;
        return o.TryGetProperty(nombre, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out valor);
    }

    private static bool Largo(JsonElement o, string nombre, out long valor)
    {
        valor = 0;
        return o.TryGetProperty(nombre, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt64(out valor);
    }

    private static bool Identificador(JsonElement o, string nombre, out Guid valor)
    {
        valor = System.Guid.Empty;
        return Texto(o, nombre, out var texto) && System.Guid.TryParse(texto, CultureInfo.InvariantCulture, out valor) && valor != System.Guid.Empty;
    }

    private static bool Hora(JsonElement o, string nombre, out DateTimeOffset valor)
    {
        valor = default;
        return Texto(o, nombre, out var texto)
            && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out valor);
    }

    private static bool Fecha(JsonElement o, string nombre, out DateOnly valor)
    {
        valor = default;
        return Texto(o, nombre, out var texto) && DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out valor);
    }
}

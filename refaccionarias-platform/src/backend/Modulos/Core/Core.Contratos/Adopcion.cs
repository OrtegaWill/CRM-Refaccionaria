using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>La organización de la sucursal que emite la ficha.</summary>
public sealed record OrganizacionDeLaFicha(Guid Id, string Nombre);

/// <summary>La empresa de la sucursal, con sus datos.</summary>
public sealed record EmpresaDeLaFicha(Guid Id, string RazonSocial, string IdentificadorFiscal, string Moneda, string ZonaHoraria, bool PreciosConImpuesto);

/// <summary>La sucursal; la zona horaria nula hereda la de la empresa.</summary>
public sealed record SucursalDeLaFicha(Guid Id, string Codigo, string Nombre, string? ZonaHoraria);

/// <summary>
/// Ficha de adopción (SPEC-SYN-002 §8.6 paso 1; IT-727c, SC-041): los identificadores y datos de la sucursal que ya opera. La emite la sucursal y la
/// leen el comando y el portal del central. JSON solo con ASCII y sin secretos. El <c>resumen</c> (SHA-256 de lo demás en forma canónica) detecta una
/// copia dañada; <b>no</b> prueba quién la emitió. No caduca.
/// </summary>
public sealed record FichaDeAdopcion(OrganizacionDeLaFicha Organizacion, EmpresaDeLaFicha Empresa, SucursalDeLaFicha Sucursal)
{
    public const int Formato = 1;

    /// <summary>SHA-256 en hexadecimal (minúsculas) de la forma canónica: el mismo JSON sin <c>resumen</c>, sin espacios y con las propiedades en orden fijo.</summary>
    public string Resumen => Convert.ToHexStringLower(SHA256.HashData(Json(null)));

    /// <summary>El JSON de la ficha, con su resumen. Los caracteres que no son ASCII salen como <c>\uXXXX</c>.</summary>
    public string Escribir() => Encoding.ASCII.GetString(Json(Resumen));

    /// <summary>Lee una ficha escrita como texto. Falso si no es JSON o si <see cref="TryLeer(JsonElement, out FichaDeAdopcion?)"/> la rechaza.</summary>
    public static bool TryLeer(string? texto, out FichaDeAdopcion? ficha)
    {
        ficha = null;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        try
        {
            return TryLeer(JsonElement.Parse(texto.Trim().TrimStart('\uFEFF')), out ficha);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Exige exactamente las propiedades del formato (ni de más, ni repetidas, ni de menos), identificadores en su forma de 36 caracteres en minúsculas y
    /// un resumen que coincida. La validez de los datos (moneda, zona, longitudes) la comprueba quien los usa.
    /// </summary>
    public static bool TryLeer(JsonElement raiz, out FichaDeAdopcion? ficha)
    {
        ficha = null;
        if (!EsObjetoCon(raiz, "formato", "organizacion", "empresa", "sucursal", "resumen")
            || raiz.GetProperty("formato") is not { ValueKind: JsonValueKind.Number } formato || !formato.TryGetInt32(out var numero) || numero != Formato)
        {
            return false;
        }

        var o = raiz.GetProperty("organizacion");
        var e = raiz.GetProperty("empresa");
        var s = raiz.GetProperty("sucursal");
        if (!EsObjetoCon(o, "id", "nombre")
            || !EsObjetoCon(e, "id", "razonSocial", "identificadorFiscal", "moneda", "zonaHoraria", "preciosConImpuesto")
            || !EsObjetoCon(s, "id", "codigo", "nombre", "zonaHoraria")
            || Id(o) is not { } organizacionId || Id(e) is not { } empresaId || Id(s) is not { } sucursalId
            || Texto(o, "nombre") is not { } nombre
            || Texto(e, "razonSocial") is not { } razonSocial || Texto(e, "identificadorFiscal") is not { } identificadorFiscal
            || Texto(e, "moneda") is not { } moneda || Texto(e, "zonaHoraria") is not { } zonaDeLaEmpresa
            || e.GetProperty("preciosConImpuesto") is not { ValueKind: JsonValueKind.True or JsonValueKind.False } precios
            || Texto(s, "codigo") is not { } codigo || Texto(s, "nombre") is not { } nombreDeSucursal)
        {
            return false;
        }

        string? zonaDeSucursal = null;
        if (s.GetProperty("zonaHoraria").ValueKind != JsonValueKind.Null)
        {
            if (Texto(s, "zonaHoraria") is not { } zona)
            {
                return false;
            }

            zonaDeSucursal = zona;
        }

        var leida = new FichaDeAdopcion(
            new OrganizacionDeLaFicha(organizacionId, nombre),
            new EmpresaDeLaFicha(empresaId, razonSocial, identificadorFiscal, moneda, zonaDeLaEmpresa, precios.GetBoolean()),
            new SucursalDeLaFicha(sucursalId, codigo, nombreDeSucursal, zonaDeSucursal));
        if (!string.Equals(Texto(raiz, "resumen"), leida.Resumen, StringComparison.Ordinal))
        {
            return false;
        }

        ficha = leida;
        return true;
    }

    private byte[] Json(string? resumen)
    {
        var salida = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(salida))
        {
            w.WriteStartObject();
            w.WriteNumber("formato", Formato);
            w.WriteStartObject("organizacion");
            w.WriteString("id", Organizacion.Id.ToString("D"));
            w.WriteString("nombre", Organizacion.Nombre);
            w.WriteEndObject();
            w.WriteStartObject("empresa");
            w.WriteString("id", Empresa.Id.ToString("D"));
            w.WriteString("razonSocial", Empresa.RazonSocial);
            w.WriteString("identificadorFiscal", Empresa.IdentificadorFiscal);
            w.WriteString("moneda", Empresa.Moneda);
            w.WriteString("zonaHoraria", Empresa.ZonaHoraria);
            w.WriteBoolean("preciosConImpuesto", Empresa.PreciosConImpuesto);
            w.WriteEndObject();
            w.WriteStartObject("sucursal");
            w.WriteString("id", Sucursal.Id.ToString("D"));
            w.WriteString("codigo", Sucursal.Codigo);
            w.WriteString("nombre", Sucursal.Nombre);
            w.WriteString("zonaHoraria", Sucursal.ZonaHoraria);
            w.WriteEndObject();
            if (resumen is not null)
            {
                w.WriteString("resumen", resumen);
            }

            w.WriteEndObject();
        }

        return salida.WrittenSpan.ToArray();
    }

    /// <summary>El objeto tiene exactamente esas propiedades: la cuenta descarta las de más y las repetidas.</summary>
    private static bool EsObjetoCon(JsonElement elemento, params ReadOnlySpan<string> nombres)
    {
        if (elemento.ValueKind != JsonValueKind.Object || elemento.EnumerateObject().Count() != nombres.Length)
        {
            return false;
        }

        try
        {
            foreach (var nombre in nombres)
            {
                if (!elemento.TryGetProperty(nombre, out _))
                {
                    return false;
                }
            }
        }
        catch (InvalidOperationException)
        {
            return false; // Un nombre de propiedad con un sustituto suelto no es texto: al compararlo, .NET no puede leerlo.
        }

        return true;
    }

    private static string? Texto(JsonElement objeto, string nombre)
    {
        var valor = objeto.GetProperty(nombre);
        if (valor.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return valor.GetString();
        }
        catch (InvalidOperationException)
        {
            return null; // Un par sustituto suelto no es texto.
        }
    }

    private static Guid? Id(JsonElement objeto)
    {
        var texto = Texto(objeto, "id");
        return Guid.TryParseExact(texto, "D", out var id) && id != Guid.Empty && string.Equals(id.ToString("D"), texto, StringComparison.Ordinal) ? id : null;
    }
}

/// <summary>
/// Si la sucursal adoptada sigue esperando su línea base (§8.6): hasta que se acepte, la empresa y la sucursal adoptadas son de solo lectura y solo
/// admiten códigos <c>adoptar</c>. Lo implementa CORE, dueño de la marca de adopción; lo consulta SYN.
/// </summary>
public interface IAdopciones
{
    Task<bool> LineaBasePendienteAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);
}

/// <summary>Si el central ya aceptó la línea base de una sucursal. Lo implementa SYN, dueño de las líneas base; lo consulta CORE.</summary>
public interface ILineaBaseDeAdopcion
{
    Task<bool> AceptadaAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);
}

/// <summary>El error que comparten CORE y SYN mientras la línea base de una sucursal adoptada no se acepta (409).</summary>
public static class ErroresDeAdopcion
{
    public const string CodigoLineaBasePendiente = "core.adopcion.linea_base_pendiente";

    public static ErrorRegla LineaBasePendiente() =>
        new(CodigoLineaBasePendiente, "La sucursal adoptada aún no tiene su línea base aceptada: sus datos son de solo lectura (SPEC-SYN-002 §8.6).");
}

using System.Globalization;
using System.Security.Cryptography;

namespace Plataforma.Fiscal.Aplicacion.Proveedores;

/// <summary>
/// Puerto del proveedor de timbrado (SPEC-FIS-001 §6.1 punto 8). Un adaptador por proveedor; ningún tipo del proveedor sale del adaptador. El PAC no está elegido (DP-15):
/// aquí solo vive el contrato. Las llamadas ocurren siempre sin transacción abierta ni bloqueos tomados (punto 3). Quien llama usa <see cref="ProveedorProtegido"/>,
/// que pone el tiempo máximo y convierte en <c>NoSeSabe</c> todo lo que el adaptador no reconozca.
/// </summary>
public interface IProveedorTimbrado
{
    /// <summary>«simulado», …; se guarda en <c>fis_comprobante.proveedor</c> y nunca cambia.</summary>
    string Clave { get; }

    /// <summary>Verdadero solo en el simulador: fuera de desarrollo y pruebas el servidor no arranca con uno así (punto 8, candado 2).</summary>
    bool EsDeDesarrollo { get; }

    CapacidadesDeProveedor Capacidades { get; }

    Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c);

    /// <summary>Busca por la referencia propia (el id del comprobante).</summary>
    Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c);

    Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c);

    /// <summary>Por folio fiscal.</summary>
    Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c);

    /// <summary>XML o acuse.</summary>
    Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c);

    /// <summary>Credenciales, sin timbrar.</summary>
    Task<ResultadoDePrueba> ProbarAsync(CancellationToken c);
}

/// <summary>Lo que el proveedor sabe hacer. Si sella el proveedor, el XML va sin sello y la verificación compara datos en lugar del sello (punto 14).</summary>
public sealed record CapacidadesDeProveedor(bool SellaElEmisor, bool ConsultaPorReferencia, int TamanoMaximoXml, bool ConsultaReceptor);

/// <summary>Los ambientes del comprobante (punto 5). <c>simulado</c> solo lo pone el simulador; no se elige en pantalla ni por parámetro (candado 4).</summary>
public static class AmbientesFiscales
{
    public const string Simulado = "simulado";
    public const string Pruebas = "pruebas";
    public const string Produccion = "produccion";

    /// <summary>Los que acepta <c>PUT /emisor</c>.</summary>
    public static bool EsElegible(string? ambiente) => ambiente is Pruebas or Produccion;
}

/// <summary>La referencia propia de un envío: el id del comprobante en 32 hexadecimales en minúsculas.</summary>
public sealed record ReferenciaDeEnvio
{
    public ReferenciaDeEnvio(string valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        if (valor.Length != 32 || !valor.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("La referencia son 32 hexadecimales en minúsculas.", nameof(valor));
        }

        Valor = valor;
    }

    public string Valor { get; }

    public static ReferenciaDeEnvio De(Guid comprobanteId) => new(comprobanteId.ToString("N", CultureInfo.InvariantCulture));

    public override string ToString() => Valor;
}

/// <summary>Los bytes exactos del XML sellado, su SHA-256 y el ambiente. El adaptador recibe las credenciales ya descifradas y no las guarda ni las registra.</summary>
public sealed record SolicitudDeTimbrado(ReferenciaDeEnvio Referencia, ReadOnlyMemory<byte> Xml, ReadOnlyMemory<byte> Sha256, string Ambiente)
{
    public static SolicitudDeTimbrado Crear(ReferenciaDeEnvio referencia, byte[] xml, string ambiente)
    {
        ArgumentNullException.ThrowIfNull(xml);
        return new SolicitudDeTimbrado(referencia, xml, SHA256.HashData(xml), ambiente);
    }
}

/// <summary>Por qué rechazó el proveedor. <c>Fecha</c> se vuelve a fechar una sola vez y <c>Certificado</c> detiene la cola (punto 8).</summary>
public enum CategoriaDeRechazo
{
    Receptor,
    Concepto,
    Importe,
    Fecha,
    Certificado,
    Otra,
}

/// <summary>Resultado de timbrar (punto 8). Todo lo que no se reconoce es <see cref="NoSeSabe"/>, nunca <see cref="NoEnviado"/>.</summary>
public abstract record ResultadoDeTimbrado
{
    private ResultadoDeTimbrado()
    {
    }

    /// <summary>Respuesta completa con el XML timbrado.</summary>
    public sealed record Timbrado(ReadOnlyMemory<byte> Xml) : ResultadoDeTimbrado;

    /// <summary>El proveedor dice que ese documento ya se certificó; con o sin XML.</summary>
    public sealed record YaTimbrado(string? Uuid, ReadOnlyMemory<byte>? Xml) : ResultadoDeTimbrado;

    public sealed record Rechazado(string Codigo, string Mensaje, CategoriaDeRechazo Categoria) : ResultadoDeTimbrado;

    /// <summary>Consta que la petición no salió.</summary>
    public sealed record NoEnviado(string Motivo) : ResultadoDeTimbrado;

    /// <summary>El proveedor contestó que no procesó la petición.</summary>
    public sealed record NoDisponible(string Motivo) : ResultadoDeTimbrado;

    /// <summary>Tiempo agotado, conexión cortada tras empezar a enviar, respuesta ilegible o código desconocido.</summary>
    public sealed record NoSeSabe(string Motivo) : ResultadoDeTimbrado;

    /// <summary>Credenciales no válidas, cuenta sin timbres o suspendida: detiene la cola completa.</summary>
    public sealed record CuentaDetenida(string Motivo) : ResultadoDeTimbrado;
}

public abstract record ResultadoDeBusqueda
{
    private ResultadoDeBusqueda()
    {
    }

    public sealed record Encontrado(ReadOnlyMemory<byte> Xml) : ResultadoDeBusqueda;

    public sealed record NoExiste : ResultadoDeBusqueda;

    public sealed record NoSeSabe(string Motivo) : ResultadoDeBusqueda;

    /// <summary>El proveedor no busca por referencia.</summary>
    public sealed record NoAdmitido : ResultadoDeBusqueda;
}

/// <summary>Lo que se pide cancelar. Motivo y sustituto con los valores de la especificación de cancelación (punto 13).</summary>
public sealed record SolicitudDeCancelacion(string Uuid, string EmisorRfc, string ReceptorRfc, decimal Total, string Motivo, string? SustitutoUuid, string Ambiente);

public abstract record ResultadoDeCancelacion
{
    private ResultadoDeCancelacion()
    {
    }

    public sealed record Cancelado(ReadOnlyMemory<byte> Acuse) : ResultadoDeCancelacion;

    public sealed record EnProceso : ResultadoDeCancelacion;

    public sealed record NoCancelable(IReadOnlyList<string> Relacionados) : ResultadoDeCancelacion;

    public sealed record Rechazada(string Codigo, string Mensaje) : ResultadoDeCancelacion;

    public sealed record NoEnviado(string Motivo) : ResultadoDeCancelacion;

    public sealed record NoDisponible(string Motivo) : ResultadoDeCancelacion;

    public sealed record NoSeSabe(string Motivo) : ResultadoDeCancelacion;

    public sealed record CuentaDetenida(string Motivo) : ResultadoDeCancelacion;
}

public sealed record DatosDeConsulta(string Uuid, string EmisorRfc, string ReceptorRfc, decimal Total, string Ambiente);

public abstract record ResultadoDeEstado
{
    private ResultadoDeEstado()
    {
    }

    public sealed record Vigente : ResultadoDeEstado;

    public sealed record CancelacionEnProceso : ResultadoDeEstado;

    public sealed record CancelacionRechazada : ResultadoDeEstado;

    public sealed record Cancelado(DateTimeOffset Fecha) : ResultadoDeEstado;

    public sealed record NoEncontrado : ResultadoDeEstado;

    public sealed record NoSeSabe(string Motivo) : ResultadoDeEstado;
}

public enum TipoDeArchivo
{
    Xml,
    Acuse,
}

public abstract record ResultadoDeDescarga
{
    private ResultadoDeDescarga()
    {
    }

    public sealed record Archivo(ReadOnlyMemory<byte> Bytes) : ResultadoDeDescarga;

    public sealed record NoDisponibleAun : ResultadoDeDescarga;

    public sealed record NoExiste : ResultadoDeDescarga;

    public sealed record NoSeSabe(string Motivo) : ResultadoDeDescarga;
}

public abstract record ResultadoDePrueba
{
    private ResultadoDePrueba()
    {
    }

    public sealed record Correcta : ResultadoDePrueba;

    public sealed record CuentaDetenida(string Motivo) : ResultadoDePrueba;

    public sealed record NoSeSabe(string Motivo) : ResultadoDePrueba;
}

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Plataforma.Core.Contratos;

/// <summary>Estado de una terminal ante el servidor de la sucursal (PS-03, DEC-094).</summary>
public enum EstadoDeDispositivo
{
    /// <summary>Enrolada y autorizada para operar.</summary>
    Activo,

    /// <summary>Registrada y aún sin activar.</summary>
    Pendiente,

    /// <summary>Bloqueada (ADR-010). Se trata como suspendida.</summary>
    Bloqueado,

    /// <summary>Suspendida de forma reversible (ADR-016, punto 6).</summary>
    Suspendido,

    /// <summary>Revocada de forma definitiva (ADR-016, punto 6).</summary>
    Revocado,
}

/// <summary>Valores del campo <c>motivo</c> del 403 de una terminal registrada que no está autorizada (SPEC-SYN-001 §5, precisiones).</summary>
public static class MotivosDeDispositivo
{
    public const string Suspendida = "suspendida";
    public const string Revocada = "revocada";
    public const string NoReconocida = "no-reconocida";

    /// <returns>El motivo que se le dice al cliente para un estado distinto de activo.</returns>
    public static string De(EstadoDeDispositivo estado) => estado switch
    {
        EstadoDeDispositivo.Suspendido or EstadoDeDispositivo.Bloqueado => Suspendida,
        EstadoDeDispositivo.Revocado => Revocada,
        _ => NoReconocida,
    };
}

/// <summary>Motivos reales (para el historial de accesos) con los que se rechaza una prueba de posesión. Nunca viajan al cliente.</summary>
public static class MotivosDeRechazoDePosesion
{
    public const string Desconocido = "dispositivo_desconocido";
    public const string NoActivo = "dispositivo_no_activo";
    public const string PosesionNoValida = "dispositivo_posesion_no_valida";
}

/// <summary>Lo que se sabe de una terminal reconocida: quién es, a qué sucursal pertenece y en qué estado está.</summary>
public sealed record DispositivoVerificado(Guid DispositivoId, Guid SucursalId, EstadoDeDispositivo Estado);

/// <summary>
/// Puerto que identifica la terminal de una petición por el encabezado <c>X-Dispositivo</c> (ADR-010, ADR-016). CORE lo define y
/// SYN lo implementa: SYN depende de CORE, nunca al revés. La implementación de desarrollo (token fijo) solo existe en
/// <c>Development</c> y <c>Pruebas</c>.
/// </summary>
public interface IVerificadorDispositivo
{
    /// <summary>
    /// Verdadero solo en una implementación provisional para desarrollo. El arranque en producción se detiene si alguna
    /// de las registradas lo declara. Una implementación real no lo sobrescribe.
    /// </summary>
    bool EsDeDesarrollo => false;

    /// <summary>
    /// Verdadero si lo que viaja en el encabezado es una credencial (un token que solo la terminal conoce) y por eso basta para abrir
    /// sesión. Falso si es un identificador que no es secreto (ADR-016): abrir o renovar sesión exige la prueba de posesión.
    /// </summary>
    bool BastaParaAbrirSesion => true;

    /// <returns>La terminal, con su estado, o nulo si el valor falta o no se reconoce.</returns>
    Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion);
}

/// <summary>Lo que la terminal envía en <c>dispositivo</c> al iniciar o renovar la sesión: su id, el desafío y la firma (SPEC-SYN-001 §5).</summary>
public sealed record PruebaDePosesion(string? Id, string? Desafio, string? Firma);

/// <summary>Una PC registrada que no se autorizó: su id y su sucursal, para que el rechazo quede atribuido a ella en el historial (IT-690).</summary>
public sealed record PcConocida(Guid DispositivoId, Guid SucursalId);

/// <summary>
/// Resultado de verificar una prueba de posesión. <see cref="Dispositivo"/> viene solo si la firma es válida y la terminal está activa.
/// <see cref="Motivo"/> viene cuando la terminal está registrada y no se autoriza; nulo si no se conoce. <see cref="Conocido"/> viene cuando la PC existe y no está
/// activa (IT-690); una PC desconocida lo deja nulo.
/// </summary>
public sealed record ResultadoDePosesion(DispositivoVerificado? Dispositivo, string? Motivo, string MotivoInterno, PcConocida? Conocido = null)
{
    public static ResultadoDePosesion Correcto(DispositivoVerificado dispositivo) => new(dispositivo, null, "ok");

    public static ResultadoDePosesion Rechazado(string? motivo, string motivoInterno, PcConocida? conocido = null) => new(null, motivo, motivoInterno, conocido);
}

/// <summary>
/// Puerto de la prueba de posesión (ADR-016, punto 2): verifica la firma del desafío con la clave pública de la terminal y consume el
/// desafío, que es de un solo uso. Corre dentro de la transacción de la operación que abre o renueva la sesión.
/// </summary>
public interface IVerificadorDePosesion
{
    Task<ResultadoDePosesion> VerificarAsync(PruebaDePosesion prueba, CancellationToken cancelacion);
}

/// <summary>
/// Puerto con el que el canal avisa que una terminal activa hizo una petición. SYN lo implementa y registra la última actividad, a lo
/// más una vez cada cinco minutos por terminal (DEC-094).
/// </summary>
public interface IActividadDeDispositivos
{
    Task RegistrarAsync(Guid dispositivoId, CancellationToken cancelacion);
}

/// <summary>
/// Puerto con el que el canal pregunta si el tipo de la PC admite el módulo de la ruta (BR-SYN-003, SC-011, arquitectura-core §3 paso 6).
/// CORE lo define y SYN lo implementa, como los demás puertos de dispositivo: CORE no depende de SYN. La tabla de tipos y módulos
/// (<c>*</c> = todos) es de SYN; el canal solo exceptúa a CORE y SYN, que se admiten siempre.
/// </summary>
public interface IAdmisionDeModulosPorDispositivo
{
    /// <returns>Verdadero si el tipo de la PC admite el módulo; falso si no lo admite o la PC no se conoce.</returns>
    Task<bool> AdmiteAsync(Guid dispositivoId, string modulo, CancellationToken cancelacion);

    /// <summary>Los módulos que admite el tipo de la PC (<c>*</c> = todos); nulo si la PC no se conoce (DEC-125 punto 3).</summary>
    Task<IReadOnlyList<string>?> ModulosAdmitidosAsync(Guid dispositivoId, CancellationToken cancelacion);
}

/// <summary>Dice si un permiso de administración exige una asignación con alcance de toda la empresa (DEC-099, punto 8).</summary>
public interface IPermisosDeAdministracion
{
    bool ExigeAlcanceDeEmpresa(string permiso);
}

/// <summary>
/// Puerto con el que un módulo pregunta si una PC existe, está activa y es de esa empresa y sucursal (SPEC-POS-001 T8, DEC-164). CORE lo define y
/// SYN lo implementa, como los demás puertos de dispositivo: ningún módulo de operación depende de SYN. Un solo resultado para todo lo que no
/// cumple: no dice si la PC existe en otra sucursal o empresa.
/// </summary>
public interface IDispositivoDeLaSucursal
{
    /// <returns>Verdadero solo si la PC existe, está activa y pertenece a la empresa y a la sucursal dadas.</returns>
    Task<bool> EsActivoDeLaSucursalAsync(Guid empresaId, Guid sucursalId, Guid dispositivoId, CancellationToken cancelacion);
}

/// <summary>
/// La huella del certificado que la PC presentó en la conexión TLS: el SHA-256 de su <c>RawData</c>, 32 bytes (ADR-018, decisión 4). Su única
/// fábrica es <see cref="DeCertificado"/>: no hay constructor público ni manera de crearla desde un texto o un arreglo de bytes, así que la
/// huella solo puede salir de la conexión y nunca de un encabezado o del cuerpo. No es un secreto.
/// </summary>
public sealed class HuellaDeConexion : IEquatable<HuellaDeConexion>
{
    public const int Longitud = 32;

    private readonly byte[] _bytes;

    private HuellaDeConexion(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>Una copia de los 32 bytes.</summary>
    public byte[] Bytes => [.. _bytes];

    /// <returns>Nulo si la conexión no trajo certificado; si lo trajo, el SHA-256 de su <c>RawData</c>.</returns>
    public static HuellaDeConexion? DeCertificado(X509Certificate2? certificado) =>
        certificado is null ? null : new HuellaDeConexion(SHA256.HashData(certificado.RawData));

    public bool Equals(HuellaDeConexion? otra) => otra is not null && _bytes.AsSpan().SequenceEqual(otra._bytes);

    public override bool Equals(object? obj) => Equals(obj as HuellaDeConexion);

    public override int GetHashCode()
    {
        var codigo = new HashCode();
        codigo.AddBytes(_bytes);
        return codigo.ToHashCode();
    }

    /// <summary>Solo los primeros 8 caracteres hexadecimales: basta para reconocerla en un registro.</summary>
    public override string ToString() => Convert.ToHexStringLower(_bytes.AsSpan(0, 4));
}

/// <summary>
/// Lo que se sabe del equipo de una conexión con certificado: <see cref="Dispositivo"/> si está activo; si no, <see cref="Motivo"/>
/// (<c>no-reconocida</c>, <c>suspendida</c> o <c>revocada</c>, SPEC-SYN-001 §5).
/// </summary>
public sealed record ResultadoDeEquipo(DispositivoVerificado? Dispositivo, string? Motivo, PcConocida? Conocido = null)
{
    public static ResultadoDeEquipo Activo(DispositivoVerificado dispositivo) => new(dispositivo, null);

    /// <param name="motivo"><c>no-reconocida</c>, <c>suspendida</c> o <c>revocada</c>.</param>
    /// <param name="conocido">La PC dueña de la huella cuando existe y no está activa (suspendida o revocada), para atribuirle el rechazo en el historial (IT-690); nulo si la huella no es de ninguna PC.</param>
    public static ResultadoDeEquipo Rechazado(string motivo, PcConocida? conocido = null) => new(null, motivo, conocido);
}

/// <summary>
/// Puerto que identifica el equipo de una petición por la huella del certificado de su conexión TLS (ADR-018, decisiones 3 a 5). CORE lo
/// define y SYN lo implementa. No recibe ningún texto del cliente: solo la huella que calculó el anfitrión. El estado se consulta en cada
/// llamada, sin caché.
/// </summary>
public interface IVerificadorDeEquipoPorCertificado
{
    Task<ResultadoDeEquipo> VerificarAsync(HuellaDeConexion huella, CancellationToken cancelacion);
}

/// <summary>
/// Puerto que cierra las sesiones abiertas de una PC (ADR-018; plan de iteraciones §1.5). Corre dentro de la transacción de quien llama.
/// Lo implementa IT-846.
/// </summary>
public interface ICierreDeSesionesDePc
{
    /// <returns>Cuántas sesiones se cerraron.</returns>
    Task<int> CerrarAsync(Guid dispositivoId, DateTimeOffset ahora, CancellationToken cancelacion);
}

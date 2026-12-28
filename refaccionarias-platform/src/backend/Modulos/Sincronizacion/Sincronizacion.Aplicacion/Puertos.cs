using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>La base rechazó una escritura porque repetiría una llave única de negocio.</summary>
public sealed class ConflictoDeUnicidadException(Exception? interna = null)
    : Exception("La escritura repetiría una llave única de negocio.", interna);

/// <summary>La base rechazó una escritura porque el registro cambió desde que se leyó (concurrencia por versión).</summary>
public sealed class ConflictoDeVersionException(Exception? interna = null)
    : Exception("El registro cambió desde que se leyó.", interna);

/// <summary>Página pedida: <c>?pagina=1&amp;tamano=50</c>, con tamaño máximo 200 (catalogo-api §1).</summary>
public sealed record ParametrosDePagina(int Pagina, int Tamano)
{
    public const int TamanoPorOmision = 50;
    public const int TamanoMaximo = 200;

    public static ParametrosDePagina Normalizar(int? pagina, int? tamano) =>
        new(Math.Max(pagina ?? 1, 1), Math.Clamp(tamano ?? TamanoPorOmision, 1, TamanoMaximo));

    public int Saltar => (int)Math.Min((long)(Pagina - 1) * Tamano, int.MaxValue);
}

/// <summary>Respuesta de una lista: <c>datos</c>, <c>pagina</c>, <c>tamano</c> y <c>total</c> (catalogo-api §1).</summary>
public sealed record PaginaDeDatos<T>(IReadOnlyList<T> Datos, int Pagina, int Tamano, int Total)
{
    public PaginaDeDatos<TSalida> Convertir<TSalida>(Func<T, TSalida> convertir) =>
        new([.. Datos.Select(convertir)], Pagina, Tamano, Total);
}

/// <summary>Persistencia de PCs. Toda búsqueda administrativa va acotada por empresa y sucursal (BR-CORE-001, BR-CORE-002).</summary>
public interface IRepositorioDispositivos
{
    /// <summary>Agrega y guarda. Un nombre repetido en la sucursal lanza <see cref="ConflictoDeUnicidadException"/>.</summary>
    Task AgregarAsync(Dispositivo dispositivo, CancellationToken cancelacion);

    /// <summary>Busca para modificar: la entidad queda seguida y <see cref="GuardarAsync"/> guarda sus cambios.</summary>
    Task<Dispositivo?> BuscarParaModificarAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion);

    Task<Dispositivo?> BuscarAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion);

    /// <summary>Por identificador, sin acotar: lo usan la identificación en el canal, el desafío y la activación, que no tienen sesión.</summary>
    Task<Dispositivo?> BuscarPorIdAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Como <see cref="BuscarPorIdAsync"/>, pero la entidad queda seguida y su fila bloqueada hasta el final de la operación.</summary>
    Task<Dispositivo?> BuscarPorIdParaModificarAsync(Guid id, CancellationToken cancelacion);

    /// <summary>
    /// Sin seguimiento, la PC con esa huella (ADR-018): primero la no revocada (<c>huella_vigente</c>, a lo más una); si no hay, una revocada
    /// con esa huella; nula si ninguna. Sin acotar por sucursal: la base es de una sola, y una PC de otra sucursal no está en ella (CA-314-10).
    /// </summary>
    Task<Dispositivo?> BuscarPorHuellaAsync(HuellaDeEquipo huella, CancellationToken cancelacion);

    Task GuardarAsync(CancellationToken cancelacion);

    Task<PaginaDeDatos<Dispositivo>> ListarAsync(
        Guid empresaId, Guid sucursalId, EstadoDePc? estado, string? tipo, ParametrosDePagina pagina, CancellationToken cancelacion);

    Task<bool> ExisteNombreAsync(Guid sucursalId, string nombre, CancellationToken cancelacion);

    /// <summary>La PC no revocada de la sucursal con ese nombre, para modificar y con su fila bloqueada (H6, DEC-137).</summary>
    Task<Dispositivo?> BuscarNoRevocadaPorNombreParaModificarAsync(Guid sucursalId, string nombre, CancellationToken cancelacion);

    Task<bool> HayActivaAsync(Guid sucursalId, CancellationToken cancelacion);

    Task<bool> ExisteTipoAsync(string codigo, CancellationToken cancelacion);

    /// <summary>Los módulos que admite un tipo; <c>*</c> significa todos.</summary>
    Task<IReadOnlyList<string>> ModulosDelTipoAsync(string tipo, CancellationToken cancelacion);

    /// <summary>
    /// Registra la última actividad de una PC activa a lo más una vez cada <paramref name="intervalo"/> (DEC-094), sin cambiar su versión.
    /// </summary>
    /// <returns>Verdadero si escribió.</returns>
    Task<bool> RegistrarActividadAsync(Guid id, DateTimeOffset ahora, TimeSpan intervalo, CancellationToken cancelacion);
}

public interface IRepositorioCodigos
{
    Task AgregarAsync(CodigoActivacion codigo, CancellationToken cancelacion);

    Task<bool> ExisteResumenAsync(byte[] resumen, CancellationToken cancelacion);

    /// <summary>El código con ese resumen, para modificar y con su fila bloqueada: dos activaciones con el mismo código se ejecutan una tras otra.</summary>
    Task<CodigoActivacion?> BuscarPorResumenParaModificarAsync(byte[] resumen, CancellationToken cancelacion);

    /// <summary>
    /// Los códigos sin usar y sin vencer de una PC, para anularlos al generar otro, con sus filas bloqueadas hasta el final de la operación (IT-1051). Sin
    /// códigos no bloquea nada: quien vaya a crear uno se turna además en la fila de la PC (<see cref="GeneradorDeCodigos.BloquearPcAsync"/>).
    /// </summary>
    Task<IReadOnlyList<CodigoActivacion>> ListarVigentesDeParaModificarAsync(Guid pcId, DateTimeOffset ahora, CancellationToken cancelacion);

    /// <summary>
    /// Anula los códigos sin usar y sin vencer de la PC (vencen ahora) y guarda. Devuelve cuántos anuló; con ninguno no escribe nada (IT-845).
    /// </summary>
    Task<int> AnularVigentesAsync(Guid pcId, DateTimeOffset ahora, OrigenDelCambio origen, CancellationToken cancelacion);

    /// <summary>El vencimiento del código vigente de cada PC dada que tenga uno; sin seguimiento. Nunca el código ni su resumen (IT-845).</summary>
    Task<IReadOnlyDictionary<Guid, DateTimeOffset>> VencimientosVigentesAsync(IReadOnlyCollection<Guid> pcIds, DateTimeOffset ahora, CancellationToken cancelacion);

    Task GuardarAsync(CancellationToken cancelacion);
}

/// <summary>Nombres de los candados de SYN.</summary>
public static class AmbitosDeCandado
{
    public const string ActivacionPorOrigen = "syn.activacion";
    public const string ActivacionPorCodigo = "syn.activacion.codigo";
    public const string DesafioPorOrigen = "syn.desafio";
    public const string AltaDeEnlacePorOrigen = "syn.enlace.alta";
    public const string AltaDeEnlacePorCodigo = "syn.enlace.alta.codigo";
    public const string DesafioDeEnlacePorOrigen = "syn.enlace.desafio";
}

public interface ICandadoPorClave
{
    /// <summary>
    /// Ejecuta <paramref name="trabajo"/> sin que otra petición con el mismo ámbito y clave corra a la vez: el candado se toma antes de la
    /// transacción y se suelta después de confirmarla, así que un conteo ve todo lo anterior. Si no se consigue a tiempo, devuelve
    /// <paramref name="siOcupado"/>.
    /// </summary>
    Task<T> EnExclusivaAsync<T>(string ambito, string clave, Func<CancellationToken, Task<T>> trabajo, T siOcupado, CancellationToken cancelacion);
}

public interface IRepositorioDesafios
{
    /// <summary>Guarda el desafío, borra los vencidos de hace más de un día y deja a lo más <paramref name="maximoVivos"/> sin consumir ni vencer por PC.</summary>
    Task AgregarAsync(Desafio desafio, int maximoVivos, CancellationToken cancelacion);

    /// <summary>
    /// Consume el desafío de la PC con ese resumen si existe, no se ha consumido y no ha vencido. La escritura es una sola
    /// sentencia condicionada: de dos intentos simultáneos con el mismo desafío, solo uno lo consume.
    /// </summary>
    Task<bool> ConsumirAsync(Guid pcId, byte[] resumen, DateTimeOffset ahora, CancellationToken cancelacion);

    /// <summary>El desafío se contestó con una firma válida: ya no cuenta para el límite de su origen.</summary>
    Task DarPorContestadoAsync(Guid pcId, byte[] resumen, CancellationToken cancelacion);

    /// <summary>El momento del último desafío sin contestar que pidió el origen, o nulo si no hay.</summary>
    Task<DateTimeOffset?> UltimoSinContestarAsync(string origen, CancellationToken cancelacion);

    /// <summary>Cuántos desafíos sin contestar pidió el origen en el intervalo <c>[desde, hasta]</c>.</summary>
    Task<int> ContarSinContestarAsync(string origen, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancelacion);
}

public interface IRepositorioIntentosDeActivacion
{
    Task AgregarAsync(IntentoDeActivacion intento, CancellationToken cancelacion);

    /// <summary>El momento del último intento fallido del origen, o nulo si no hay.</summary>
    Task<DateTimeOffset?> UltimoAsync(string origen, CancellationToken cancelacion);

    /// <summary>Cuántos intentos fallidos tiene el origen en el intervalo <c>[desde, hasta]</c>.</summary>
    Task<int> ContarAsync(string origen, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancelacion);

    /// <summary>El momento del último intento fallido con el código de ese resumen, desde cualquier origen, o nulo si no hay.</summary>
    Task<DateTimeOffset?> UltimoDeCodigoAsync(byte[] resumen, CancellationToken cancelacion);

    /// <summary>Cuántos intentos fallidos tiene el código en el intervalo <c>[desde, hasta]</c>.</summary>
    Task<int> ContarDeCodigoAsync(byte[] resumen, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken cancelacion);

    /// <summary>Borra los intentos anteriores a <paramref name="anterioresA"/>: ya no cuentan para ninguna espera.</summary>
    Task PurgarAsync(DateTimeOffset anterioresA, CancellationToken cancelacion);
}

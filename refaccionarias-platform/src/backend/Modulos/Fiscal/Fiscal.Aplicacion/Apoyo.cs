using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion;

internal static class Utiles
{
    public static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    public static T? Primero<T>(IReadOnlyList<T> lista)
        where T : class => lista.Count > 0 ? lista[0] : null;

    public static DateTime Dia(DateOnly fecha) => fecha.ToDateTime(TimeOnly.MinValue);

    public static (string, object?)[] Con(this (string, object?)[] origen, params (string, object?)[] mas) => [.. origen, .. mas];

    /// <summary>Parámetros de origen: <c>@ahora</c>, <c>@u</c> (usuario) y <c>@dsp</c> (terminal; nulo si la sesión no tiene).</summary>
    public static (string, object?)[] Origen(SesionActual sesion, DateTimeOffset ahora) =>
        [("@ahora", Truncar(ahora)), ("@u", sesion.UsuarioId), ("@dsp", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId)];

    public static DateOnly? DiaONulo(DbDataReader l, int i) => l.IsDBNull(i) ? null : DateOnly.FromDateTime(l.GetDateTime(i));

    public static string? TextoONulo(DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetString(i);

    public static Guid? GuidONulo(DbDataReader l, int i) => l.IsDBNull(i) ? null : l.GetGuid(i);

    public static DateTimeOffset Fecha(DbDataReader l, int i) => ComandosSql.Fecha(l, i);

    public static DateTimeOffset? FechaONula(DbDataReader l, int i) => ComandosSql.FechaONula(l, i);

    /// <summary>Una columna binaria como bytes. La conexión entrega toda <c>BINARY(16)</c> como identificador (<c>GuidFormat=Binary16</c>), y la etiqueta del cifrado mide 16: se devuelven sus bytes tal cual.</summary>
    public static byte[] Bytes(DbDataReader l, int i) => l.GetValue(i) is Guid g ? g.ToByteArray(bigEndian: true) : (byte[])l.GetValue(i);

    public static string CadenaDeHex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
}

/// <summary>
/// Escribe la bitácora de CORE de una operación de configuración (BR-CORE-003). <b>Nunca lleva</b> llave, contraseña, credencial, nonce ni etiqueta: solo números, fechas y
/// estados (SPEC-FIS-001 §6.1 punto 14, CP-FIS-75). La configuración no publica evento: sus datos viajan como versión (punto 7).
/// </summary>
public sealed class RegistroFiscal(IBitacora bitacora)
{
    public Task BitacoraAsync(string entidad, Guid id, string accion, IReadOnlyDictionary<string, object?>? anteriores, IReadOnlyDictionary<string, object?>? nuevos, CancellationToken cancelacion) =>
        bitacora.RegistrarAsync(new EntradaDeBitacora(entidad, id, accion, anteriores, nuevos), cancelacion);
}

/// <summary>Lo que comparten los casos de uso de configuración: permisos de la sesión, el día local de la sucursal y el catálogo vigente.</summary>
public sealed class ApoyoFiscal(IPermisos permisos, IReloj reloj, IZonaDeLaSucursal zona, ConsultaDeCatalogos catalogos)
{
    /// <summary>«Cualquiera de FIS»: las rutas de consulta general exigen al menos uno de los permisos del módulo.</summary>
    public async Task<ErrorRegla?> ExigirAlgunoAsync(CancellationToken cancelacion)
    {
        foreach (var permiso in PermisosDeFiscal.Todos)
        {
            if (await permisos.TieneAsync(permiso, cancelacion))
            {
                return null;
            }
        }

        return ErroresFiscales.PermisoDenegado();
    }

    public Task<bool> TieneAsync(string permiso, CancellationToken cancelacion) => permisos.TieneAsync(permiso, cancelacion);

    public Task<DateOnly> HoyAsync(CancellationToken cancelacion) => zona.FechaLocalAsync(reloj.Ahora, cancelacion);

    public async Task<Resultado<VersionDeCatalogo>> CatalogoVigenteAsync(CancellationToken cancelacion)
    {
        var version = await catalogos.VigenteAsync(cancelacion);
        return version is null ? Resultado.Fallo<VersionDeCatalogo>(ErroresFiscales.CatalogoNoCargado()) : Resultado.Correcto(version);
    }
}

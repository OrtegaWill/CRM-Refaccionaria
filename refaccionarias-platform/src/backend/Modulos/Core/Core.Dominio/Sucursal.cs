using Plataforma.Compartido;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Dominio;

/// <summary>Punto de operación de una empresa, con ciclo de vida (FR-CORE-003).</summary>
public sealed class Sucursal : EntidadDeCore
{
    public const int LongitudCodigo = 50;
    public const int LongitudNombre = 200;

    /// <summary>Un código de sucursal NUEVO mide esto como máximo (DEC-143): el prefijo de los folios lo lleva. Los anteriores, hasta <see cref="LongitudCodigo"/>, se respetan.</summary>
    public const int LongitudCodigoNuevo = SeriesDeFolio.LongitudMaximaDelCodigoDeSucursal;

    private Sucursal()
    {
    }

    public Guid EmpresaId { get; private set; }

    /// <summary>Único dentro de la empresa. No se edita: otros datos lo usan como referencia.</summary>
    public string Codigo { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;

    public EstadoSucursal Estado { get; private set; } = EstadoSucursal.Activa;

    /// <summary>Zona horaria IANA propia de la sucursal; nula = hereda la de su empresa (SPEC-SYN-002 T6). La zona efectiva la resuelve <see cref="ZonaEfectiva"/>.</summary>
    public string? ZonaHoraria { get; private set; }

    /// <summary>La zona de la sucursal si la tiene; si no, la de su empresa.</summary>
    public static string ZonaEfectiva(string? zonaDeLaSucursal, string zonaDeLaEmpresa) =>
        string.IsNullOrWhiteSpace(zonaDeLaSucursal) ? zonaDeLaEmpresa : zonaDeLaSucursal;

    /// <summary>Valida una zona opcional: vacío o nulo es «hereda» (nulo); si trae valor, debe ser IANA conocida.</summary>
    private static string? ZonaOpcional(string? valor, List<DetalleError> errores) =>
        string.IsNullOrWhiteSpace(valor) ? null : Validaciones.ZonaHoraria(valor, errores);

    public static Resultado<Sucursal> Crear(
        Guid id, Guid empresaId, string? codigo, string? nombre, DateTimeOffset ahora, OrigenDelCambio origen, string? zonaHoraria = null)
    {
        var errores = new List<DetalleError>();
        var sucursal = new Sucursal
        {
            EmpresaId = empresaId,
            Codigo = Validaciones.Texto("codigo", codigo, LongitudCodigoNuevo, errores),
            Nombre = Validaciones.Texto("nombre", nombre, LongitudNombre, errores),
            ZonaHoraria = ZonaOpcional(zonaHoraria, errores),
        };
        if (errores.Count > 0)
        {
            return Resultado.Fallo<Sucursal>(ErroresCore.DatosInvalidos(errores));
        }

        sucursal.MarcarCreada(id, ahora, origen);
        return Resultado.Correcto(sucursal);
    }

    /// <summary>Cambia el nombre. Exige la versión que el cliente leyó; si no cambia nada, no se toca la versión.</summary>
    public Resultado Editar(int versionEsperada, string? nombre, DateTimeOffset ahora, OrigenDelCambio origen, string? zonaHoraria = null)
    {
        if (Estado == EstadoSucursal.Baja)
        {
            return Resultado.Fallo(ErroresCore.TransicionInvalida("editar", NombreDeEstado(Estado)));
        }

        if (versionEsperada != Version)
        {
            return Resultado.Fallo(ErroresCore.VersionObsoleta("Sucursal"));
        }

        var errores = new List<DetalleError>();
        var nuevoNombre = Validaciones.Texto("nombre", nombre, LongitudNombre, errores);
        var nuevaZona = ZonaOpcional(zonaHoraria, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo(ErroresCore.DatosInvalidos(errores));
        }

        if (nuevoNombre != Nombre || nuevaZona != ZonaHoraria)
        {
            Nombre = nuevoNombre;
            ZonaHoraria = nuevaZona;
            MarcarCambiada(ahora, origen);
        }

        return Resultado.Correcto();
    }

    /// <summary>Una sucursal activa pasa a suspendida. Los impedimentos de otros módulos los consulta el caso de uso antes.</summary>
    public Resultado Suspender(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado != EstadoSucursal.Activa)
        {
            return Resultado.Fallo(ErroresCore.TransicionInvalida("suspender", NombreDeEstado(Estado)));
        }

        Estado = EstadoSucursal.Suspendida;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>Una sucursal suspendida vuelve a estar activa.</summary>
    public Resultado Reactivar(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado != EstadoSucursal.Suspendida)
        {
            return Resultado.Fallo(ErroresCore.TransicionInvalida("reactivar", NombreDeEstado(Estado)));
        }

        Estado = EstadoSucursal.Activa;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>
    /// Una sucursal activa o suspendida pasa a baja. Es definitiva (DEC-075): conserva toda su historia en solo lectura, no se
    /// edita, no se reactiva y no recibe operaciones. Los impedimentos de otros módulos los consulta el caso de uso antes.
    /// </summary>
    public Resultado DarDeBaja(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado == EstadoSucursal.Baja)
        {
            return Resultado.Fallo(ErroresCore.TransicionInvalida("dar de baja", NombreDeEstado(Estado)));
        }

        Estado = EstadoSucursal.Baja;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>Valor que se guarda en la columna <c>estado</c>.</summary>
    public static string NombreDeEstado(EstadoSucursal estado) => estado switch
    {
        EstadoSucursal.Activa => "activa",
        EstadoSucursal.Suspendida => "suspendida",
        EstadoSucursal.Baja => "baja",
        _ => throw new ArgumentOutOfRangeException(nameof(estado)),
    };

    public static EstadoSucursal EstadoDeNombre(string nombre) => nombre switch
    {
        "activa" => EstadoSucursal.Activa,
        "suspendida" => EstadoSucursal.Suspendida,
        "baja" => EstadoSucursal.Baja,
        _ => throw new ArgumentOutOfRangeException(nameof(nombre), nombre, "Estado de sucursal desconocido."),
    };
}

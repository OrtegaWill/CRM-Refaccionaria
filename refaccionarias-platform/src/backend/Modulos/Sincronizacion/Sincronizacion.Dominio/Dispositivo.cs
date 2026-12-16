using Plataforma.Compartido;

namespace Plataforma.Sincronizacion.Dominio;

/// <summary>Estados de una PC (DEC-094): <c>pendiente</c> (registrada, sin activar), <c>activa</c>, <c>suspendida</c> (reversible) y <c>revocada</c> (definitiva).</summary>
public enum EstadoDePc
{
    Pendiente,
    Activa,
    Suspendida,
    Revocada,
}

/// <summary>Lo que la PC cuenta de sí misma al activarse (SPEC-SYN-001 §5).</summary>
public sealed record DescripcionDePc(string? Nombre, string? Navegador, string? Sistema);

/// <summary>
/// Una PC (terminal) de una sucursal, autorizada por su par de claves (ADR-016). Solo guarda la clave pública. El estado cambia solo
/// por las transiciones de abajo: <c>pendiente → activa</c> (con un código), <c>activa ⇄ suspendida</c>, y <c>revocar</c> desde
/// cualquier estado que no sea ya revocada. Una PC revocada no vuelve: se activa de nuevo como otra PC.
/// </summary>
public sealed class Dispositivo : EntidadDeSincronizacion
{
    public const int LongitudNombre = 100;
    public const int LongitudDescripcion = 100;

    private Dispositivo()
    {
    }

    public Guid EmpresaId { get; private set; }

    public Guid SucursalId { get; private set; }

    public string Nombre { get; private set; } = string.Empty;

    /// <summary>Código del tipo de terminal (DEC-095): una fila de <c>syn_tipo_dispositivo</c>.</summary>
    public string Tipo { get; private set; } = string.Empty;

    public EstadoDePc Estado { get; private set; }

    /// <summary>JWK canónico de la clave pública; nulo mientras la PC no se activa.</summary>
    public string? ClavePublica { get; private set; }

    public string? NombreDeclarado { get; private set; }

    public string? Navegador { get; private set; }

    public string? Sistema { get; private set; }

    public DateTimeOffset? ActivadaEn { get; private set; }

    public DateTimeOffset? UltimaActividadEn { get; private set; }

    public static Resultado<Dispositivo> Registrar(
        Guid id, Guid empresaId, Guid sucursalId, string? nombre, string? tipo, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        var errores = new List<DetalleError>();
        var limpioNombre = Texto("nombre", nombre, LongitudNombre, errores);
        var limpioTipo = Texto("tipo", tipo, 20, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<Dispositivo>(ErroresSincronizacion.DatosInvalidos(errores));
        }

        var pc = new Dispositivo
        {
            EmpresaId = empresaId,
            SucursalId = sucursalId,
            Nombre = limpioNombre,
            Tipo = limpioTipo,
            Estado = EstadoDePc.Pendiente,
        };
        pc.MarcarCreada(id, ahora, origen);
        return Resultado.Correcto(pc);
    }

    /// <summary>Activa una PC pendiente: guarda su clave pública y su descripción (ADR-016, punto 1).</summary>
    public Resultado Activar(ClavePublica clave, DescripcionDePc descripcion, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentNullException.ThrowIfNull(clave);
        ArgumentNullException.ThrowIfNull(descripcion);
        if (Estado != EstadoDePc.Pendiente)
        {
            return Resultado.Fallo(ErroresSincronizacion.TransicionInvalida("activar", NombreDeEstado(Estado)));
        }

        ClavePublica = clave.Jwk;
        NombreDeclarado = Recortar(descripcion.Nombre);
        Navegador = Recortar(descripcion.Navegador);
        Sistema = Recortar(descripcion.Sistema);
        Estado = EstadoDePc.Activa;
        ActivadaEn = ahora;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    public Resultado Suspender(DateTimeOffset ahora, OrigenDelCambio origen) =>
        Transicionar(EstadoDePc.Activa, EstadoDePc.Suspendida, "suspender", ahora, origen);

    public Resultado Reactivar(DateTimeOffset ahora, OrigenDelCambio origen) =>
        Transicionar(EstadoDePc.Suspendida, EstadoDePc.Activa, "reactivar", ahora, origen);

    /// <summary>Revoca de forma definitiva una PC pendiente, activa o suspendida. Una ya revocada no se revoca otra vez.</summary>
    public Resultado Revocar(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado == EstadoDePc.Revocada)
        {
            return Resultado.Fallo(ErroresSincronizacion.TransicionInvalida("revocar", NombreDeEstado(Estado)));
        }

        Estado = EstadoDePc.Revocada;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>
    /// Cambia el nombre de una PC pendiente, activa o suspendida (IT-692; SPEC-SYN-002 §10): mismo recorte, obligatoriedad y largo que <see cref="Registrar"/>.
    /// Una revocada no se renombra. Con el mismo nombre no cambia nada (ni la versión).
    /// </summary>
    public Resultado Renombrar(string? nombre, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado == EstadoDePc.Revocada)
        {
            return Resultado.Fallo(ErroresSincronizacion.TransicionInvalida("renombrar", NombreDeEstado(Estado)));
        }

        var errores = new List<DetalleError>();
        var limpio = Texto("nombre", nombre, LongitudNombre, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo(ErroresSincronizacion.DatosInvalidos(errores));
        }

        if (string.Equals(limpio, Nombre, StringComparison.Ordinal))
        {
            return Resultado.Correcto();
        }

        Nombre = limpio;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>La versión que el cliente leyó debe ser la actual.</summary>
    public bool EsVersion(int version) => Version == version;

    public static string NombreDeEstado(EstadoDePc estado) => estado switch
    {
        EstadoDePc.Pendiente => "pendiente",
        EstadoDePc.Activa => "activa",
        EstadoDePc.Suspendida => "suspendida",
        EstadoDePc.Revocada => "revocada",
        _ => throw new ArgumentOutOfRangeException(nameof(estado)),
    };

    public static EstadoDePc EstadoDeNombre(string nombre) => nombre switch
    {
        "pendiente" => EstadoDePc.Pendiente,
        "activa" => EstadoDePc.Activa,
        "suspendida" => EstadoDePc.Suspendida,
        "revocada" => EstadoDePc.Revocada,
        _ => throw new ArgumentOutOfRangeException(nameof(nombre)),
    };

    private Resultado Transicionar(EstadoDePc desde, EstadoDePc hacia, string accion, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado != desde)
        {
            return Resultado.Fallo(ErroresSincronizacion.TransicionInvalida(accion, NombreDeEstado(Estado)));
        }

        Estado = hacia;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    private static string Texto(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        var limpio = (valor ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
        }
        else if (limpio.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"No puede pasar de {maximo} caracteres."));
        }
        else if (limpio.Any(char.IsControl))
        {
            errores.Add(new DetalleError(campo, "No puede llevar caracteres de control."));
        }

        return limpio;
    }

    private static string? Recortar(string? valor)
    {
        var limpio = new string((valor ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (limpio.Length == 0)
        {
            return null;
        }

        return limpio.Length > LongitudDescripcion ? limpio[..LongitudDescripcion] : limpio;
    }
}

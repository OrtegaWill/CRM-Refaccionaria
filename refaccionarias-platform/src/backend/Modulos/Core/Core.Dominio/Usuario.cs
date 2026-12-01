using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

public enum EstadoDeUsuario
{
    Activo,

    /// <summary>Bloqueado por un administrador: no se desbloquea solo (IT-005 P4).</summary>
    Bloqueado,

    /// <summary>Ya no se usa. Se desactiva, no se borra (BR-CORE-005); un administrador puede reactivarlo (DEC-080).</summary>
    Desactivado,
}

/// <summary>Persona que inicia sesión (FR-CORE-004). Pertenece a una organización; su nombre de acceso es único en ella.</summary>
public sealed class Usuario : EntidadDeCore
{
    public const int LongitudNombreAcceso = 100;
    public const int LongitudNombre = 200;

    /// <summary>Fallos consecutivos que bloquean la cuenta de forma temporal (SPEC-CORE-001 §8).</summary>
    public const int IntentosFallidosMaximos = 5;

    private Usuario()
    {
    }

    public Guid OrganizacionId { get; private set; }

    public string NombreAcceso { get; private set; } = string.Empty;

    public string Nombre { get; private set; } = string.Empty;

    /// <summary>Texto de <see cref="DerivacionDeContrasena"/>. Nunca sale de CORE.</summary>
    public string ResumenContrasena { get; private set; } = string.Empty;

    public EstadoDeUsuario Estado { get; private set; } = EstadoDeUsuario.Activo;

    public int IntentosFallidos { get; private set; }

    /// <summary>Si es posterior a la hora actual, el acceso está bloqueado de forma temporal.</summary>
    public DateTimeOffset? BloqueadoHasta { get; private set; }

    /// <summary>FR-CORE-005: toda cuenta nueva debe cambiar su contraseña en el primer acceso.</summary>
    public bool DebeCambiarContrasena { get; private set; } = true;

    /// <summary>
    /// Crea un usuario con una contraseña ya derivada. La política de la contraseña la valida quien la deriva
    /// (<see cref="PoliticaDeContrasena"/>), porque derivar es caro y no se hace con datos inválidos.
    /// </summary>
    public static Resultado<Usuario> Crear(
        Guid id,
        Guid organizacionId,
        string? nombreAcceso,
        string? nombre,
        string resumenContrasena,
        DateTimeOffset ahora,
        OrigenDelCambio origen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resumenContrasena);
        var errores = new List<DetalleError>();
        var usuario = new Usuario
        {
            OrganizacionId = organizacionId,
            NombreAcceso = NormalizarNombreAcceso(nombreAcceso, errores),
            Nombre = Validaciones.Texto("nombre", nombre, LongitudNombre, errores),
            ResumenContrasena = resumenContrasena,
        };
        if (errores.Count > 0)
        {
            return Resultado.Fallo<Usuario>(ErroresCore.DatosInvalidos(errores));
        }

        usuario.MarcarCreada(id, ahora, origen);
        return Resultado.Correcto(usuario);
    }

    /// <summary>Valida el nombre de acceso y el nombre, sin crear nada. Lo usa quien necesita avisar de todos los errores a la vez.</summary>
    public static void ValidarDatos(string? nombreAcceso, string? nombre, List<DetalleError> errores)
    {
        NormalizarNombreAcceso(nombreAcceso, errores);
        Validaciones.Texto("nombre", nombre, LongitudNombre, errores);
    }

    /// <summary>Sin espacios en los extremos y sin espacios dentro; la base lo compara sin distinguir mayúsculas.</summary>
    public static string NormalizarNombreAcceso(string? valor, List<DetalleError> errores)
    {
        var limpio = Validaciones.Texto("nombreAcceso", valor, LongitudNombreAcceso, errores);
        if (limpio.Any(char.IsWhiteSpace) || limpio.Any(char.IsControl))
        {
            errores.Add(new DetalleError("nombreAcceso", "No puede llevar espacios ni caracteres de control."));
        }

        return limpio;
    }

    public bool TieneBloqueoTemporal(DateTimeOffset ahora) => BloqueadoHasta is { } hasta && hasta > ahora;

    public Resultado Bloquear(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado != EstadoDeUsuario.Activo)
        {
            return Resultado.Fallo(ErroresCore.TransicionDeUsuarioInvalida("bloquear", NombreDeEstado(Estado)));
        }

        Estado = EstadoDeUsuario.Bloqueado;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>Un usuario bloqueado por un administrador vuelve a estar activo y el contador de fallos empieza de cero.</summary>
    public Resultado Desbloquear(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado != EstadoDeUsuario.Bloqueado)
        {
            return Resultado.Fallo(ErroresCore.TransicionDeUsuarioInvalida("desbloquear", NombreDeEstado(Estado)));
        }

        Estado = EstadoDeUsuario.Activo;
        IntentosFallidos = 0;
        BloqueadoHasta = null;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    public Resultado Desactivar(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado == EstadoDeUsuario.Desactivado)
        {
            return Resultado.Fallo(ErroresCore.TransicionDeUsuarioInvalida("desactivar", NombreDeEstado(Estado)));
        }

        Estado = EstadoDeUsuario.Desactivado;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>Un administrador reactiva a un usuario desactivado (DEC-080). Nada se borra: conserva su historia y sus asignaciones.</summary>
    public Resultado Reactivar(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado != EstadoDeUsuario.Desactivado)
        {
            return Resultado.Fallo(ErroresCore.TransicionDeUsuarioInvalida("reactivar", NombreDeEstado(Estado)));
        }

        Estado = EstadoDeUsuario.Activo;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>Cambia el nombre. El nombre de acceso no se edita: otros datos lo usan como referencia. Exige la versión leída.</summary>
    public Resultado Editar(int versionEsperada, string? nombre, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (versionEsperada != Version)
        {
            return Resultado.Fallo(ErroresCore.VersionObsoleta("Usuario"));
        }

        var errores = new List<DetalleError>();
        var nuevoNombre = Validaciones.Texto("nombre", nombre, LongitudNombre, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo(ErroresCore.DatosInvalidos(errores));
        }

        if (nuevoNombre != Nombre)
        {
            Nombre = nuevoNombre;
            MarcarCambiada(ahora, origen);
        }

        return Resultado.Correcto();
    }

    /// <summary>
    /// Cuenta un fallo de contraseña. Al quinto consecutivo el acceso queda bloqueado por <paramref name="duracion"/> y el
    /// contador vuelve a cero, de modo que al terminar el bloqueo hay cinco intentos nuevos (IT-005 P4).
    /// </summary>
    /// <returns>Verdadero si este fallo produjo el bloqueo.</returns>
    public bool RegistrarFalloDeAcceso(DateTimeOffset ahora, TimeSpan duracion, OrigenDelCambio origen)
    {
        IntentosFallidos++;
        var bloquea = IntentosFallidos >= IntentosFallidosMaximos;
        if (bloquea)
        {
            BloqueadoHasta = ahora + duracion;
            IntentosFallidos = 0;
        }

        MarcarCambiada(ahora, origen);
        return bloquea;
    }

    /// <summary>Un acceso correcto reinicia el contador. Si no había nada que reiniciar, no toca la versión.</summary>
    public void RegistrarAccesoCorrecto(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (IntentosFallidos == 0 && BloqueadoHasta is null)
        {
            return;
        }

        IntentosFallidos = 0;
        BloqueadoHasta = null;
        MarcarCambiada(ahora, origen);
    }

    /// <summary>Guarda la contraseña nueva ya derivada y levanta la obligación de cambiarla.</summary>
    public void CambiarContrasena(string resumenContrasena, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resumenContrasena);
        ResumenContrasena = resumenContrasena;
        DebeCambiarContrasena = false;
        IntentosFallidos = 0;
        BloqueadoHasta = null;
        MarcarCambiada(ahora, origen);
    }

    public static string NombreDeEstado(EstadoDeUsuario estado) => estado switch
    {
        EstadoDeUsuario.Activo => "activo",
        EstadoDeUsuario.Bloqueado => "bloqueado",
        EstadoDeUsuario.Desactivado => "desactivado",
        _ => throw new ArgumentOutOfRangeException(nameof(estado)),
    };

    public static EstadoDeUsuario EstadoDeNombre(string nombre) => nombre switch
    {
        "activo" => EstadoDeUsuario.Activo,
        "bloqueado" => EstadoDeUsuario.Bloqueado,
        "desactivado" => EstadoDeUsuario.Desactivado,
        _ => throw new ArgumentOutOfRangeException(nameof(nombre), nombre, "Estado de usuario desconocido."),
    };
}

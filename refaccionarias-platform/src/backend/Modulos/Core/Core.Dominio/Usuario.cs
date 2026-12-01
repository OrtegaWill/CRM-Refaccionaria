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

/// <summary>
/// Valores del bloqueo por fallos (DEC-085): cuántos fallos seguidos bloquean, por cuánto tiempo y cuántos bloqueos en un mismo
/// día exigen al administrador. Vienen de <c>OpcionesDeSesion</c>.
/// </summary>
public sealed record PoliticaDeBloqueo(int Intentos, TimeSpan Duracion, int BloqueosPorDia);

/// <summary>Lo que produjo un fallo de contraseña.</summary>
public enum ResultadoDeFallo
{
    /// <summary>Se contó el fallo y la cuenta sigue abierta.</summary>
    Contado,

    /// <summary>Era el último intento: la cuenta queda bloqueada por un tiempo.</summary>
    BloqueoTemporal,

    /// <summary>Era el último bloqueo permitido en el día: solo un administrador la libera.</summary>
    ExigeAdministrador,
}

/// <summary>Persona que inicia sesión (FR-CORE-004). Pertenece a una organización; su nombre de acceso es único en ella.</summary>
public sealed class Usuario : EntidadDeCore
{
    public const int LongitudNombreAcceso = 100;
    public const int LongitudNombre = 200;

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

    /// <summary>La contraseña que había antes de la actual: la nueva no puede repetirla (DEC-085). Texto de <see cref="DerivacionDeContrasena"/>.</summary>
    public string? ResumenContrasenaAnterior { get; private set; }

    /// <summary>Si la contraseña es temporal (alta o restablecimiento), cuándo vence. Vencida, solo un administrador la restablece.</summary>
    public DateTimeOffset? ContrasenaTemporalVenceEn { get; private set; }

    /// <summary>Bloqueos por fallos que la cuenta lleva en el día <see cref="DiaDeBloqueos"/>.</summary>
    public int BloqueosDelDia { get; private set; }

    /// <summary>Día, en la zona horaria de la empresa, al que se refiere <see cref="BloqueosDelDia"/>.</summary>
    public DateOnly? DiaDeBloqueos { get; private set; }

    /// <summary>El estado bloqueado lo puso el límite diario de bloqueos, no un administrador (el restablecimiento solo levanta ese).</summary>
    public bool BloqueadoPorIntentos { get; private set; }

    /// <summary>
    /// Empresa en la que se creó el usuario, tomada de la sesión de quien lo creó (IT-015). Mientras el usuario no tenga
    /// asignaciones solo es visible para esa empresa (DEC-091). Nula en usuarios anteriores que no se pudieron rellenar: nadie los ve.
    /// </summary>
    public Guid? EmpresaOrigenId { get; private set; }

    /// <summary>
    /// Crea un usuario con una contraseña temporal ya derivada, que vence en <paramref name="temporalVenceEn"/> (DEC-085). La política de la contraseña la valida quien la deriva
    /// (<see cref="PoliticaDeContrasena"/>), porque derivar es caro y no se hace con datos inválidos.
    /// </summary>
    public static Resultado<Usuario> Crear(
        Guid id,
        Guid organizacionId,
        Guid? empresaOrigenId,
        string? nombreAcceso,
        string? nombre,
        string resumenContrasena,
        DateTimeOffset temporalVenceEn,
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
            EmpresaOrigenId = empresaOrigenId,
            ContrasenaTemporalVenceEn = temporalVenceEn,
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
        BloqueadoPorIntentos = false;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>
    /// Un usuario bloqueado vuelve a estar activo y los contadores de fallos y de bloqueos empiezan de cero. También levanta el bloqueo
    /// temporal por intentos fallidos de un usuario activo (DEC-113): el administrador no espera los 15 minutos. Un usuario activo sin
    /// bloqueo temporal no tiene nada que desbloquear.
    /// </summary>
    public Resultado Desbloquear(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado == EstadoDeUsuario.Desactivado || (Estado == EstadoDeUsuario.Activo && !TieneBloqueoTemporal(ahora)))
        {
            return Resultado.Fallo(ErroresCore.TransicionDeUsuarioInvalida("desbloquear", NombreDeEstado(Estado)));
        }

        Estado = EstadoDeUsuario.Activo;
        ReiniciarContadores();
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>
    /// Libera lo que los intentos fallidos le pusieron a la cuenta (DEC-101): el bloqueo por intentos o por tres bloqueos en un día,
    /// y el bloqueo temporal. Reinicia los contadores. No toca la contraseña ni un bloqueo que puso un administrador, y no hace nada
    /// con una cuenta desactivada.
    /// </summary>
    public Resultado LiberarBloqueoPorIntentos(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado == EstadoDeUsuario.Desactivado)
        {
            return Resultado.Fallo(ErroresCore.TransicionDeUsuarioInvalida("desbloquear", NombreDeEstado(Estado)));
        }

        if (Estado == EstadoDeUsuario.Bloqueado && !BloqueadoPorIntentos)
        {
            return Resultado.Fallo(ErroresCore.BloqueoPuestoPorAdministrador());
        }

        if (Estado == EstadoDeUsuario.Activo && IntentosFallidos == 0 && BloqueadoHasta is null && BloqueosDelDia == 0)
        {
            return Resultado.Fallo(ErroresCore.UsuarioNoBloqueado());
        }

        Estado = EstadoDeUsuario.Activo;
        ReiniciarContadores();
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

    /// <summary>
    /// Un administrador reactiva a un usuario desactivado (DEC-080). Nada se borra: conserva su historia y sus asignaciones. Los
    /// contadores de fallos y de bloqueos empiezan de cero (DEC-099, punto 10).
    /// </summary>
    public Resultado Reactivar(DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado != EstadoDeUsuario.Desactivado)
        {
            return Resultado.Fallo(ErroresCore.TransicionDeUsuarioInvalida("reactivar", NombreDeEstado(Estado)));
        }

        Estado = EstadoDeUsuario.Activo;
        ReiniciarContadores();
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
    /// Cuenta un fallo de contraseña. Al llegar al máximo de fallos seguidos el acceso queda bloqueado por
    /// <see cref="PoliticaDeBloqueo.Duracion"/> y el contador de fallos vuelve a cero, de modo que al terminar el bloqueo hay
    /// intentos nuevos. El bloqueo se cuenta en el día local de <paramref name="hoy"/>; el último permitido del día deja la cuenta
    /// bloqueada hasta que un administrador la libere (DEC-085).
    /// </summary>
    public ResultadoDeFallo RegistrarFalloDeAcceso(DateTimeOffset ahora, PoliticaDeBloqueo politica, DateOnly hoy, OrigenDelCambio origen)
    {
        ArgumentNullException.ThrowIfNull(politica);
        IntentosFallidos++;
        var resultado = ResultadoDeFallo.Contado;
        if (IntentosFallidos >= politica.Intentos)
        {
            IntentosFallidos = 0;
            if (DiaDeBloqueos != hoy)
            {
                DiaDeBloqueos = hoy;
                BloqueosDelDia = 0;
            }

            BloqueosDelDia++;
            if (BloqueosDelDia >= politica.BloqueosPorDia)
            {
                Estado = EstadoDeUsuario.Bloqueado;
                BloqueadoPorIntentos = true;
                BloqueadoHasta = null;
                resultado = ResultadoDeFallo.ExigeAdministrador;
            }
            else
            {
                BloqueadoHasta = ahora + politica.Duracion;
                resultado = ResultadoDeFallo.BloqueoTemporal;
            }
        }

        MarcarCambiada(ahora, origen);
        return resultado;
    }

    /// <summary>Intentos que le quedan antes del siguiente bloqueo; cero si la cuenta ya está bloqueada (DEC-088, b).</summary>
    public int IntentosRestantes(DateTimeOffset ahora, PoliticaDeBloqueo politica)
    {
        ArgumentNullException.ThrowIfNull(politica);
        return Estado != EstadoDeUsuario.Activo || TieneBloqueoTemporal(ahora)
            ? 0
            : Math.Max(0, politica.Intentos - IntentosFallidos);
    }

    /// <summary>Un acceso correcto reinicia el contador de fallos seguidos. Si no había nada que reiniciar, no toca la versión.</summary>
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

    /// <summary>La contraseña es temporal y ya venció: solo un administrador puede restablecerla (DEC-085).</summary>
    public bool ContrasenaTemporalVencida(DateTimeOffset ahora) =>
        ContrasenaTemporalVenceEn is { } vence && vence <= ahora;

    /// <summary>
    /// Guarda la contraseña nueva ya derivada, conserva la que había como «anterior» y levanta la obligación de cambiarla y el
    /// vencimiento de la temporal.
    /// </summary>
    public void CambiarContrasena(string resumenContrasena, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resumenContrasena);
        ResumenContrasenaAnterior = ResumenContrasena;
        ResumenContrasena = resumenContrasena;
        DebeCambiarContrasena = false;
        ContrasenaTemporalVenceEn = null;
        IntentosFallidos = 0;
        BloqueadoHasta = null;
        MarcarCambiada(ahora, origen);
    }

    /// <summary>
    /// Un administrador restablece la contraseña con una temporal ya derivada (DEC-085, DEC-099 punto 11): la cuenta debe
    /// cambiarla antes de seguir y la temporal vence en <paramref name="venceEn"/>. Se reinician los contadores y se levanta
    /// el bloqueo por fallos; un bloqueo que puso un administrador no se toca.
    /// </summary>
    public Resultado RestablecerContrasena(string resumenTemporal, DateTimeOffset venceEn, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resumenTemporal);
        if (Estado == EstadoDeUsuario.Desactivado)
        {
            return Resultado.Fallo(ErroresCore.TransicionDeUsuarioInvalida("restablecer la contraseña de", NombreDeEstado(Estado)));
        }

        ResumenContrasenaAnterior = ResumenContrasena;
        ResumenContrasena = resumenTemporal;
        DebeCambiarContrasena = true;
        ContrasenaTemporalVenceEn = venceEn;
        if (Estado == EstadoDeUsuario.Bloqueado && BloqueadoPorIntentos)
        {
            Estado = EstadoDeUsuario.Activo;
            BloqueadoPorIntentos = false;
        }

        ReiniciarContadores();
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    private void ReiniciarContadores()
    {
        IntentosFallidos = 0;
        BloqueadoHasta = null;
        BloqueosDelDia = 0;
        DiaDeBloqueos = null;
        BloqueadoPorIntentos = false;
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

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

    /// <summary>SHA-256 del certificado del equipo (ADR-018), 32 bytes; nulo para una PC del método anterior (clave en el navegador).</summary>
    public byte[]? Huella { get; private set; }

    /// <summary>Dónde vive la llave privada del equipo; nulo si no hay huella.</summary>
    public ProteccionDeLlave? Proteccion { get; private set; }

    /// <summary>La PC se identifica por la huella de su certificado y no por la clave del navegador.</summary>
    public bool UsaHuella => Huella is not null;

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

    /// <summary>
    /// «Autorizar de nuevo» (ADR-018, decisiones 2 y 7): desde <c>pendiente</c>, <c>activa</c> o <c>revocada</c> deja la PC <c>activa</c> con la
    /// huella nueva (la anterior queda en la bitácora). Conserva id, nombre, tipo, empresa y sucursal, y también la clave pública del método
    /// anterior (DEC-315, P3 opción A). Una <c>suspendida</c> primero se reactiva o se revoca.
    /// </summary>
    public Resultado AutorizarConHuella(
        HuellaDeEquipo huella, ProteccionDeLlave proteccion, DescripcionDePc descripcion, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentNullException.ThrowIfNull(huella);
        ArgumentNullException.ThrowIfNull(descripcion);
        if (Estado == EstadoDePc.Suspendida)
        {
            return Resultado.Fallo(ErroresSincronizacion.TransicionInvalida("autorizar de nuevo", NombreDeEstado(Estado)));
        }

        // Una PC solo guarda 'tpm', 'software' o 'enclave' (Mac, IT-861): 'archivo' es de los teléfonos y tabletas (IT-854) y un valor fuera de la lista no es un tipo de protección.
        if (!Enum.IsDefined(proteccion) || (proteccion == ProteccionDeLlave.Archivo && Tipo is not ("movil" or "tableta")))
        {
            return Resultado.Fallo(ErroresSincronizacion.DatosInvalidos([new DetalleError("proteccion", "Una PC solo admite protección tpm, software o enclave.")]));
        }

        // Misma huella y misma protección en una PC activa: no hay nada que cambiar (ni ActivadaEn ni la versión).
        if (Estado == EstadoDePc.Activa && Proteccion == proteccion && Huella is not null && huella.Equals(HuellaDeEquipo.Crear(Huella)))
        {
            return Resultado.Correcto();
        }

        Huella = huella.Bytes;
        Proteccion = proteccion;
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

    /// <summary>
    /// Edita nombre y tipo de una PC pendiente, activa o suspendida (IT-845; SPEC-SYN-001 §5, «Editar»): mismas reglas de texto que <see cref="Registrar"/>.
    /// Un dato nulo no se toca. Una revocada no se edita. Una ya autorizada no cambia de tipo (IT-1118). Sin cambios reales no cambia nada (ni la versión); con cambios, la versión sube una vez.
    /// No toca la autorización (huella, protección, estado).
    /// </summary>
    public Resultado Editar(string? nombre, string? tipo, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        if (Estado == EstadoDePc.Revocada)
        {
            return Resultado.Fallo(ErroresSincronizacion.TransicionInvalida("editar", NombreDeEstado(Estado)));
        }

        var errores = new List<DetalleError>();
        var limpioNombre = nombre is null ? Nombre : Texto("nombre", nombre, LongitudNombre, errores);
        var limpioTipo = tipo is null ? Tipo : Texto("tipo", tipo, 20, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo(ErroresSincronizacion.DatosInvalidos(errores));
        }

        if (string.Equals(limpioNombre, Nombre, StringComparison.Ordinal) && string.Equals(limpioTipo, Tipo, StringComparison.Ordinal))
        {
            return Resultado.Correcto();
        }

        // IT-1118 (D1): autorizado = ActivadaEn con valor; desde ahí el tipo no cambia, tampoco entre tipos de PC.
        if (ActivadaEn is not null && !string.Equals(limpioTipo, Tipo, StringComparison.Ordinal))
        {
            return Resultado.Fallo(ErroresSincronizacion.TipoFijo());
        }

        Nombre = limpioNombre;
        Tipo = limpioTipo;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }

    /// <summary>Cambia solo el tipo (IT-845); ver <see cref="Editar"/>.</summary>
    public Resultado CambiarTipo(string? tipo, DateTimeOffset ahora, OrigenDelCambio origen) => Editar(null, tipo ?? string.Empty, ahora, origen);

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

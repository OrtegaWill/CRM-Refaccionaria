using Plataforma.Compartido;

namespace Plataforma.Taller.Dominio;

/// <summary>Todos los códigos de error de TAL, en un solo archivo. El código es estable y trazable a SPEC-TAL-001 §6.1; las iteraciones siguientes agregan los suyos aquí.</summary>
public static class ErroresTaller
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string OrdenTransicionInvalida = "tal.orden.transicion_invalida";

    // IT-398 (OC-07; SPEC-TAL-001 §6.1 puntos 4 a 6). Los de conflicto (409) los mapea la ruta: no terminan en un sufijo que el canal reconozca.
    public const string ClienteNoValido = "tal.cliente.no_valido";
    public const string ClienteBloqueado = "tal.cliente.bloqueado";
    public const string UnidadNoValida = "tal.unidad.no_valida";
    public const string PropietarioDeLaUnidad = "BR-TER-004";
    public const string CamposObligatorios = "BR-TAL-020";
    public const string ListaNoVigente = "tal.lista.no_vigente";
    public const string ListaRepetida = "tal.lista.repetida";
    public const string LecturaMenor = "tal.recepcion.lectura_menor";
    public const string UnidadConOrdenAbierta = "tal.unidad.con_orden_abierta";
    public const string CitaNoValida = "tal.cita.no_valida";
    public const string OrdenYaAbierta = "tal.orden.ya_abierta";
    public const string RecepcionCambio = "tal.recepcion.cambio";
    public const string RecepcionYaAceptada = "tal.recepcion.ya_aceptada";
    public const string ArchivoNoValido = "tal.archivo.no_valido";

    /// <summary>Los códigos que responden 409 (el canal solo reconoce unos sufijos).</summary>
    public static bool EsConflicto(string codigo) =>
        codigo is OrdenYaAbierta or UnidadConOrdenAbierta or RecepcionCambio or RecepcionYaAceptada or CodigoVersionObsoleta or OrdenTransicionInvalida;

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) => new(CodigoDatosInvalidos, "Revise los datos: alguno no es válido.", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string que) => new(CodigoNoExiste, $"{que} no existe.");

    public static ErrorRegla VersionObsoleta(string que) => new(CodigoVersionObsoleta, $"{que} cambió desde que se consultó; vuelva a consultar.");

    public static ErrorRegla Cliente() => new(ClienteNoValido, "El cliente no existe, está inactivo, no es cliente o es «público en general» (BR-TAL-001).");

    public static ErrorRegla ClienteEstaBloqueado() => new(ClienteBloqueado, "El cliente está bloqueado para ventas.");

    public static ErrorRegla Unidad() => new(UnidadNoValida, "La unidad no existe o está de baja.");

    public static ErrorRegla OtroPropietario(Guid id, string? nombre) =>
        new(PropietarioDeLaUnidad, "La unidad pertenece a otro cliente (BR-TER-004): cambie su propietario antes de abrir la orden.")
        {
            Datos = new Dictionary<string, object?> { ["propietarioActual"] = new { id, nombre } },
        };

    public static ErrorRegla Faltantes(IReadOnlyList<DetalleError> detalle) => new(CamposObligatorios, "Faltan datos obligatorios de la recepción (BR-TAL-020).", detalle);

    public static ErrorRegla ListaFueraDeVigencia() => new(ListaNoVigente, "La lista de verificación no es la vigente para el tipo de unidad.", [new DetalleError("recepcion.listaId", "No es la lista vigente.")]);

    public static ErrorRegla ListaDuplicada() => new(ListaRepetida, "Ya hay otra lista activa para ese tipo de unidad y momento.");

    public static ErrorRegla LecturaMenorQueLaUltima(decimal ultima) =>
        new(LecturaMenor, "La lectura es menor que la última registrada: agregue la nota que lo explica.", [new DetalleError("recepcion.lecturaMenorNota", "Es obligatoria con una lectura menor.")])
        {
            Datos = new Dictionary<string, object?> { ["ultimaLectura"] = ultima },
        };

    public static ErrorRegla ConOrdenAbierta(IReadOnlyList<object> ordenes) =>
        new(UnidadConOrdenAbierta, "La unidad ya tiene una orden abierta: confirme para abrir otra.") { Datos = new Dictionary<string, object?> { ["ordenes"] = ordenes } };

    public static ErrorRegla Cita() => new(CitaNoValida, "La cita no es válida: debe estar agendada, ser de la sucursal y del mismo cliente.", [new DetalleError("citaId", "No es válida.")]);

    public static ErrorRegla YaAbierta(Guid ordenId, string? folio) =>
        new(OrdenYaAbierta, "Esa orden ya se abrió.") { Datos = new Dictionary<string, object?> { ["ordenId"] = ordenId, ["folio"] = folio } };

    public static ErrorRegla CambioDeRecepcion() => new(RecepcionCambio, "La recepción cambió mientras se firmaba: vuelva a consultarla.");

    public static ErrorRegla YaAceptada() => new(RecepcionYaAceptada, "La recepción ya está firmada y no se edita; anote lo nuevo como hallazgo o fotografía.");

    public static ErrorRegla ArchivoInvalido(string campo) =>
        new(ArchivoNoValido, "El archivo no es una imagen o PDF subido a la firma de ingreso de esta orden.", [new DetalleError(campo, "No es válido.")]);

    /// <summary>Editar o aceptar una orden entregada o cancelada: la tabla B no tiene salida desde un estado final (no se inventa otro código).</summary>
    public static ErrorRegla Cerrada(string estado) => TransicionInvalida(estado, estado);

    /// <summary>
    /// Un cambio de estado fuera de la tabla B de SPEC-TAL-001 (BR-TAL-002; AC-TAL-03). Responde 409. <c>estado</c> y <c>destino</c> van al nivel del error, en camelCase
    /// como todo enumerado de la API; <c>estado</c> es nulo cuando la orden todavía no existe.
    /// </summary>
    public static ErrorRegla TransicionInvalida(string? estado, string destino) =>
        new(OrdenTransicionInvalida, $"La orden no puede pasar de «{estado ?? "sin estado"}» a «{destino}» (BR-TAL-002; SPEC-TAL-001, tabla B).")
        {
            Datos = new Dictionary<string, object?>
            {
                ["estado"] = estado is null ? null : EstadosDeOrden.ACamelCase(estado),
                ["destino"] = EstadosDeOrden.ACamelCase(destino),
            },
        };
}

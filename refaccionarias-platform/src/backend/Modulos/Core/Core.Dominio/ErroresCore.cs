using Plataforma.Compartido;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Errores de regla de la organización, la empresa y la sucursal. El código es estable y trazable; el mensaje nombra la
/// regla o la especificación que lo exige.
/// </summary>
public static class ErroresCore
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoNombreOrganizacionRepetido = "core.organizacion.nombre_repetido";
    public const string CodigoIdentificadorFiscalRepetido = "core.empresa.identificador_fiscal_repetido";
    public const string CodigoCodigoSucursalRepetido = "core.sucursal.codigo_repetido";
    public const string CodigoAdopcionIdentificadorEnUso = "core.adopcion.identificador_en_uso";
    public const string CodigoAdopcionOrganizacionConDatos = "core.adopcion.organizacion_con_datos";
    public const string CodigoTransicionInvalida = "core.sucursal.transicion_invalida";
    public const string CodigoSuspensionImpedida = "core.sucursal.suspension_impedida";
    public const string CodigoNombreAccesoRepetido = "core.usuario.nombre_acceso_repetido";
    public const string CodigoTransicionDeUsuarioInvalida = "core.usuario.transicion_invalida";
    public const string CodigoNombreDeRolRepetido = "core.rol.nombre_repetido";
    public const string CodigoAsignacionRepetida = "core.asignacion.repetida";
    public const string CodigoContrasenaNoCumplePolitica = "core.usuario.contrasena_no_cumple_politica";
    public const string CodigoPermisoExigeEmpresa = "core.asignacion.permiso_exige_alcance_de_empresa";
    public const string CodigoAlcanceExcedeElPropio = "core.asignacion.alcance_excede_el_propio";

    public const string CodigoRolSemillaNoEditable = "core.rol.semilla_no_editable";
    public const string CodigoPermisoDesconocido = "core.rol.permiso_desconocido";
    public const string CodigoAsignacionFueraDeLaEmpresa = "core.asignacion.fuera_de_la_empresa";
    public const string CodigoEscaladaDePermisos = "core.rol.escalada_de_permisos";
    public const string CodigoSucursalDeLaSesion = "core.sucursal.es_la_de_la_sesion";
    public const string CodigoZonaConOperacion = "core.empresa.zona_con_operacion";
    public const string CodigoZonaDeSucursalConOperacion = "core.sucursal.zona_con_operacion";
    public const string CodigoUltimoAdministrador = "core.empresa.ultimo_administrador";
    public const string CodigoBloqueoPuestoPorAdministrador = "core.usuario.bloqueo_puesto_por_administrador";
    public const string CodigoUsuarioNoBloqueado = "core.usuario.no_bloqueado";
    public const string CodigoNombreAccesoAmbiguo = "core.usuario.nombre_acceso_ambiguo";

    // Licencias (SPEC-SYN-004 §8, IT-599): 422 y 409. Los mismos textos que CodigosDeLicencia del dominio.
    public const string CodigoLicenciaNoValida = Licencias.CodigosDeLicencia.NoValida;
    public const string CodigoLicenciaNumeroAnterior = Licencias.CodigosDeLicencia.NumeroAnterior;
    public const string CodigoLicenciaTopeAlcanzado = "core.licencia.tope_alcanzado";
    public const string CodigoLicenciaModuloNoContratado = "core.licencia.modulo_no_contratado";

    // Sesión (IT-005 P5). El mensaje de los rechazos de acceso no distingue la causa: no da pistas a un atacante.
    public const string CodigoCredencialesOAccesoNoValidos = "core.sesion.credenciales_o_acceso_no_validos";
    public const string CodigoDispositivoNoAutorizado = ErroresDeCanal.CodigoDispositivoNoAutorizado;
    public const string CodigoSesionNoValida = "core.sesion.no_valida";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-CORE-001 §7).", detalle);

    public static ErrorRegla NoExiste(string entidad) =>
        new(CodigoNoExiste, $"{entidad}: no existe, o no pertenece al nivel indicado (SPEC-CORE-001 §7).");

    public static ErrorRegla VersionObsoleta(string entidad) =>
        new(CodigoVersionObsoleta, $"{entidad}: otro cambio se guardó antes; vuelva a leer el registro y repita la edición (modelo-fisico §7).");

    public static ErrorRegla NombreOrganizacionRepetido() =>
        new(CodigoNombreOrganizacionRepetido, "Ya existe una organización con ese nombre (modelo-logico §2).");

    public static ErrorRegla IdentificadorFiscalRepetido() =>
        new(CodigoIdentificadorFiscalRepetido, "Ya existe una empresa con ese identificador fiscal en la organización (modelo-logico §2).");

    /// <summary>409: un identificador de la ficha ya existe con otros datos o en otra organización; no dice de quién es (IT-727c).</summary>
    public static ErrorRegla AdopcionIdentificadorEnUso() =>
        new(CodigoAdopcionIdentificadorEnUso, "Un identificador de la ficha ya está en uso; no se cambia ni se toma (SPEC-SYN-002 §8.6).");

    /// <summary>409: la organización ya tiene empresa, sucursal o adopción; se adopta una sola sucursal (IT-727c, D-2 y D-4).</summary>
    public static ErrorRegla AdopcionOrganizacionConDatos() =>
        new(CodigoAdopcionOrganizacionConDatos, "La organización ya tiene empresas o una sucursal adoptada; solo se adopta la primera (SPEC-SYN-002 §8.6).");

    public static ErrorRegla CodigoSucursalRepetido() =>
        new(CodigoCodigoSucursalRepetido, "Ya existe una sucursal con ese código en la empresa (modelo-logico §2).");

    public static ErrorRegla TransicionInvalida(string accion, string estadoActual) =>
        new(CodigoTransicionInvalida, $"No se puede {accion} una sucursal en estado '{estadoActual}' (SPEC-CORE-001 §5).");

    public static ErrorRegla SuspensionImpedida(IReadOnlyList<string> motivos) =>
        new(
            CodigoSuspensionImpedida,
            "La sucursal no se puede suspender mientras haya motivos que lo impidan (SPEC-CORE-001 §6, punto 4).",
            [.. motivos.Select(m => new DetalleError("motivo", m))]);

    public static ErrorRegla NombreAccesoRepetido() =>
        new(CodigoNombreAccesoRepetido, "Ya existe un usuario con ese nombre de acceso en la organización (SPEC-CORE-001 §7).");

    /// <summary>422 de la política de contraseña. El detalle lleva una entrada por regla incumplida; su mensaje es el código de la regla.</summary>
    public static ErrorRegla ContrasenaNoCumplePolitica(IReadOnlyList<DetalleError> detalle, int longitudMinima, int longitudMaxima) =>
        new(CodigoContrasenaNoCumplePolitica, PoliticaDeContrasena.Explicar(detalle, longitudMinima, longitudMaxima), detalle);

    public static ErrorRegla AlcanceExcedeElPropio() =>
        new(CodigoAlcanceExcedeElPropio, "No se puede asignar un alcance mayor que el suyo (DEC-099, punto 8).");

    /// <summary>
    /// Alta con un nombre de acceso que existe en otra empresa: responde como cualquier dato inválido, sin decir que el nombre
    /// existe (IT-015, pendiente D).
    /// </summary>
    public static ErrorRegla NombreAccesoNoDisponible() =>
        DatosInvalidos([new DetalleError("nombreAcceso", "No se puede usar este nombre de acceso.")]);

    public static ErrorRegla TransicionDeUsuarioInvalida(string accion, string estadoActual) =>
        new(CodigoTransicionDeUsuarioInvalida, $"No se puede {accion} un usuario en estado '{estadoActual}' (FR-CORE-004).");

    public static ErrorRegla NombreDeRolRepetido() =>
        new(CodigoNombreDeRolRepetido, "Ya existe un rol con ese nombre en la empresa (modelo-logico §2).");

    public static ErrorRegla AsignacionRepetida() =>
        new(CodigoAsignacionRepetida, "El usuario ya tiene ese rol con ese alcance (modelo-logico §2).");

    public static ErrorRegla RolSemillaNoEditable() =>
        new(CodigoRolSemillaNoEditable, "Un rol semilla no se edita: se copia y se modifica la copia (SPEC-CORE-001 §7).");

    public static ErrorRegla PermisoDesconocido(string permiso) =>
        new(
            CodigoPermisoDesconocido,
            "El rol incluye un permiso que no existe o un límite que ese permiso no admite (FR-CORE-008).",
            [new DetalleError("permisos", permiso)]);

    /// <summary>Un rol con permisos de administración solo se asigna con alcance de toda la empresa (DEC-099, punto 8): se dice al asignar, no se acepta para dar 403 después.</summary>
    public static ErrorRegla PermisoExigeAlcanceDeEmpresa(IReadOnlyList<string> permisos) =>
        new(
            CodigoPermisoExigeEmpresa,
            "El rol tiene permisos que exigen alcance de toda la empresa; asígnelo con alcance de empresa, no de sucursal (DEC-099, punto 8).",
            [new DetalleError("alcance", string.Join(", ", permisos))]);

    public static ErrorRegla AsignacionFueraDeLaEmpresa() =>
        new(CodigoAsignacionFueraDeLaEmpresa, "Un rol solo se asigna con alcance dentro de su empresa: la empresa o una de sus sucursales (DEC-080).");

    /// <summary>No nombra el permiso: quien no lo tiene no debe aprender cuáles existen ni cuáles se le niegan (DEC-091, punto 2).</summary>
    public static ErrorRegla EscaladaDePermisos() =>
        new(CodigoEscaladaDePermisos, "No se puede conceder ni asignar un permiso que usted no tiene, ni con un límite mayor que el suyo (DEC-091).");

    public static ErrorRegla SucursalDeLaSesion(string accion) =>
        new(CodigoSucursalDeLaSesion, $"No se puede {accion} la sucursal de la propia sesión; hágalo desde otra sucursal (DEC-091).");

    public static ErrorRegla ZonaConOperacion() =>
        new(CodigoZonaConOperacion, "La zona horaria no se cambia cuando la empresa ya tiene operación fechada: movería sus operaciones de día.", [new DetalleError("zonaHoraria", "La empresa ya tiene operación fechada.")]);

    public static ErrorRegla ZonaDeSucursalConOperacion() =>
        new(CodigoZonaDeSucursalConOperacion, "La zona horaria efectiva de la sucursal no se cambia cuando la empresa ya tiene operación fechada: movería sus operaciones de día.", [new DetalleError("zonaHoraria", "La empresa ya tiene operación fechada.")]);

    public static ErrorRegla UltimoAdministrador() =>
        new(CodigoUltimoAdministrador, "No se puede quitar al último administrador de la empresa (SPEC-CORE-001 §7).");

    public static ErrorRegla BloqueoPuestoPorAdministrador() =>
        new(CodigoBloqueoPuestoPorAdministrador, "El bloqueo lo puso un administrador; se levanta con la ruta de desbloqueo y no con este comando (DEC-101).");

    public static ErrorRegla UsuarioNoBloqueado() =>
        new(CodigoUsuarioNoBloqueado, "El usuario no está bloqueado por intentos fallidos (DEC-101).");

    public static ErrorRegla NombreAccesoAmbiguo() =>
        new(CodigoNombreAccesoAmbiguo, "Hay más de un usuario con ese nombre de acceso en el servidor; no se puede elegir uno solo (DEC-101).");

    /// <summary>Respuesta única a todo rechazo de inicio de sesión que no es del dispositivo (IT-005 P5).</summary>
    public static ErrorRegla CredencialesOAccesoNoValidos() =>
        new(CodigoCredencialesOAccesoNoValidos, "Credenciales o acceso no válidos.");

    public static ErrorRegla DispositivoNoAutorizado() => ErroresDeCanal.DispositivoNoAutorizado();

    public static ErrorRegla SesionNoValida() =>
        new(CodigoSesionNoValida, "La sesión no es válida o venció. Inicie sesión de nuevo (SPEC-CORE-001 §8).");

    /// <summary>422: la licencia no se instala (firma, formato, cadena de llaves, otra organización); la explicación va en palabras (SPEC-SYN-004 §8).</summary>
    public static ErrorRegla LicenciaNoValida(string explicacion) =>
        new(CodigoLicenciaNoValida, "La licencia no es válida; sigue la que estaba instalada (SPEC-SYN-004 §9.1).", [new DetalleError("archivo", explicacion)]);

    /// <summary>409: el número es menor al instalado, o es el mismo con otro contenido (SPEC-SYN-004 §6; IT-599, D5).</summary>
    public static ErrorRegla LicenciaNumeroAnterior(string explicacion) =>
        new(CodigoLicenciaNumeroAnterior, "La licencia no sustituye a la instalada: el número solo sube (SPEC-SYN-004 §6).", [new DetalleError("numero", explicacion)]);

    /// <summary>
    /// 422: agregar uno más pasaría el tope contratado (SPEC-SYN-004 §5.1, §7 y §8; IT-685). El detalle lleva <c>codigo</c>, <c>tope</c>, <c>usado</c> y
    /// <c>contacto</c> (vacío si la licencia no lo trae). Nada se apaga: solo se niega el alta.
    /// </summary>
    public static ErrorRegla LicenciaTopeAlcanzado(string codigo, int tope, int usado, string? contacto, bool soloReponer = false) =>
        new(
            CodigoLicenciaTopeAlcanzado,
            soloReponer && usado < tope
                ? $"El derecho de «{codigo}» de la licencia venció: solo se repone una que se revocó, no se agregan más ({usado} de {tope}) (SPEC-SYN-004 §7)."
                : $"Se alcanzó el tope de «{codigo}» de la licencia ({usado} de {tope}); no se agregan más. Lo que ya existe sigue operando (SPEC-SYN-004 §7).",
            [
                new DetalleError("codigo", codigo),
                new DetalleError("tope", tope.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new DetalleError("usado", usado.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new DetalleError("contacto", contacto ?? string.Empty),
            ]);

    /// <summary>422: el módulo no está en la licencia en este lugar (SPEC-SYN-004 §7 y §8; IT-685). Los datos y lo ya habilitado no se tocan.</summary>
    public static ErrorRegla LicenciaModuloNoContratado(string modulo, string? contacto) =>
        new(
            CodigoLicenciaModuloNoContratado,
            $"El módulo «{modulo}» no está contratado en la licencia; no se habilita (SPEC-SYN-004 §7).",
            [new DetalleError("modulo", modulo), new DetalleError("contacto", contacto ?? string.Empty)]);
}

using Plataforma.Compartido;

namespace Plataforma.Fiscal.Aplicacion;

/// <summary>Un requisito que falta para facturar: su código es estable y el mensaje dice qué hacer (SPEC-FIS-001 §6.1 punto 6, <c>GET /preparacion</c>).</summary>
public sealed record Faltante(string Codigo, string Mensaje);

/// <summary>
/// Errores de regla de FIS en la configuración. El código es estable y trazable al contrato (SPEC-FIS-001 §6.1 punto 6); el mensaje nombra la regla.
/// Ningún mensaje lleva certificado, llave, contraseña ni credencial (punto 14).
/// </summary>
public static class ErroresFiscales
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string CodigoEmisorIncompleto = "fis.emisor.incompleto";
    public const string CodigoCertificadoNoDisponible = "fis.certificado.no_disponible";
    public const string CodigoCatalogoNoCargado = "fis.catalogo.no_cargado";
    public const string CodigoCertificadoNoCorresponde = "fis.certificado.no_corresponde";
    public const string CodigoContrasenaIncorrecta = "fis.certificado.contrasena_incorrecta";
    public const string CodigoCertificadoVencido = "fis.certificado.vencido";
    public const string CodigoCertificadoDeOtroRfc = "fis.certificado.de_otro_rfc";
    public const string CodigoCertificadoNoEsDeSello = "fis.certificado.no_es_de_sello";
    public const string CodigoCertificadoYaRegistrado = "fis.certificado.ya_registrado";
    public const string CodigoCertificadoTransicionInvalida = "fis.certificado.transicion_invalida";
    public const string CodigoCatalogoArchivoNoValido = "fis.catalogo.archivo_no_valido";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-FIS-001 §6.1 punto 6).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste(string entidad) => new(CodigoNoExiste, $"{entidad}: no existe, o no es visible para usted (BR-CORE-001).");

    public static ErrorRegla VersionObsoleta(string entidad) =>
        new(CodigoVersionObsoleta, $"{entidad}: otro cambio se guardó antes; vuelva a leerlo y repita la acción (modelo-fisico §7).");

    public static ErrorRegla PermisoDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para esta operación (SPEC-FIS-001 §6.1 punto 6).");

    public static ErrorRegla EmisorIncompleto() =>
        Con(new(CodigoEmisorIncompleto, "Falta capturar el emisor (RFC, nombre y régimen fiscal) antes de esta operación (SPEC-FIS-001 §6.1 punto 6)."), new Faltante("emisor", "Capture el emisor."));

    public static ErrorRegla CertificadoNoDisponible() =>
        Con(
            new(CodigoCertificadoNoDisponible, "No hay certificado de sello disponible o falta la llave maestra: se puede vender, pero no facturar (SPEC-FIS-001 §6.1 punto 14)."),
            new Faltante("certificado", "Cargue el certificado de sello o restablezca la llave maestra de la instalación."));

    public static ErrorRegla CatalogoNoCargado() =>
        Con(new(CodigoCatalogoNoCargado, "Los catálogos del SAT no están cargados (SPEC-FIS-001 §6.1 punto 15)."), new Faltante("catalogos", "Cargue los catálogos del SAT con la herramienta de carga."));

    public static ErrorRegla CertificadoNoCorresponde() =>
        new(CodigoCertificadoNoCorresponde, "La llave no corresponde al certificado (SPEC-FIS-001 §6.1 punto 14).");

    public static ErrorRegla ContrasenaIncorrecta() =>
        new(CodigoContrasenaIncorrecta, "La llave no abre con esa contraseña, o el archivo de la llave no es válido (SPEC-FIS-001 §6.1 punto 14).");

    public static ErrorRegla CertificadoVencido() =>
        new(CodigoCertificadoVencido, "El certificado no está vigente en este momento (SPEC-FIS-001 §6.1 punto 14).");

    public static ErrorRegla CertificadoDeOtroRfc() =>
        new(CodigoCertificadoDeOtroRfc, "El RFC del certificado no es el del emisor (SPEC-FIS-001 §6.1 punto 14).");

    public static ErrorRegla CertificadoNoEsDeSello() =>
        new(CodigoCertificadoNoEsDeSello, "No se confirmó que sea un certificado de sello digital y no una e.firma: confirme expresamente que lo es (SPEC-FIS-001 §6.1 punto 14, T10).");

    public static ErrorRegla CertificadoYaRegistrado() => new(CodigoCertificadoYaRegistrado, "Ese certificado ya está registrado y activo.");

    public static ErrorRegla CertificadoTransicionInvalida() => new(CodigoCertificadoTransicionInvalida, "El certificado ya está retirado.");

    public static ErrorRegla CatalogoArchivoNoValido(string motivo) =>
        new(CodigoCatalogoArchivoNoValido, $"El archivo de catálogos no es válido: {motivo} (SPEC-FIS-001 §6.1 punto 15).");

    // ---------- solicitud del comprobante (IT-072; punto 6) ----------

    public const string CodigoYaAmparado = "BR-FIS-002";
    public const string CodigoReceptorSinDatos = "BR-FIS-001";
    public const string CodigoClavesFaltantes = "BR-FIS-005";
    public const string CodigoNoCuadra = "BR-CAT-006";
    public const string CodigoProveedorNoConfigurado = "fis.proveedor.no_configurado";
    public const string CodigoProveedorNoAdmitido = "fis.proveedor.no_admitido";
    public const string CodigoCredencialIncompleta = "fis.proveedor.credencial_incompleta";
    public const string CodigoComprobanteYaRegistrado = "fis.comprobante.ya_registrado";
    public const string CodigoReceptorNoEsElCliente = "fis.receptor.no_es_el_cliente";
    public const string CodigoReceptorPublicoEnGeneral = "fis.receptor.publico_en_general";
    public const string CodigoDocumentoCancelado = "fis.documento.cancelado";
    public const string CodigoDevueltoPorCompleto = "fis.documento.devuelto_por_completo";
    public const string CodigoPendienteDeCobro = "fis.documento.pendiente_de_cobro";
    public const string CodigoCreditoNoHabilitado = "fis.documento.credito_no_habilitado";
    public const string CodigoMonedaNoAdmitida = "fis.documento.moneda_no_admitida";
    public const string CodigoOtroCliente = "fis.documento.otro_cliente";
    public const string CodigoEnFacturaGlobal = "fis.documento.en_factura_global";
    public const string CodigoFormaPagoDistinta = "fis.forma_pago.distinta";
    public const string CodigoFormaPagoRequerida = "fis.forma_pago.requerida";
    public const string CodigoFormaPagoEmpate = "fis.forma_pago.empate_sin_seleccion";
    public const string CodigoFormaPagoSeleccionNoValida = "fis.forma_pago.seleccion_no_valida";
    public const string CodigoTransicionNoValida = "fis.comprobante.transicion_no_valida";
    public const string CodigoYaEnviado = "fis.comprobante.ya_enviado";
    public const string CodigoNoDescargado = "fis.comprobante.no_descargado";
    public const string CodigoSinTimbrar = "fis.comprobante.sin_timbrar";

    public static ErrorRegla YaAmparado(object? comprobante) =>
        new ErrorRegla(CodigoYaAmparado, "El documento ya está amparado por otro comprobante vigente: un documento se factura una sola vez (BR-FIS-002).") { Datos = new Dictionary<string, object?> { ["comprobante"] = comprobante } };

    public static ErrorRegla ReceptorSinDatos() =>
        new(CodigoReceptorSinDatos, "El cliente no tiene datos fiscales válidos: la venta no se bloquea e irá a la factura global (BR-FIS-001).");

    public static ErrorRegla ReceptorPublicoEnGeneral() =>
        new(CodigoReceptorPublicoEnGeneral, "El «público en general» no lleva datos fiscales: sin quien pida la factura, la venta va a la factura global (BR-FIS-001, BR-TER-005).");

    public static ErrorRegla ReceptorNoEsElCliente() => new(CodigoReceptorNoEsElCliente, "El receptor no es el cliente del documento (SPEC-FIS-001 §6.1 punto 6, F15).");

    public static ErrorRegla ClavesFaltantes(IReadOnlyList<object> lineas) =>
        new ErrorRegla(CodigoClavesFaltantes, "Hay conceptos, unidades, impuestos o formas de pago sin clave del SAT validada y vigente (BR-FIS-005).") { Datos = new Dictionary<string, object?> { ["lineas"] = lineas } };

    public static ErrorRegla NoCuadra(string mensaje, decimal totalDocumento) =>
        new ErrorRegla(CodigoNoCuadra, mensaje + " (BR-CAT-006).") { Datos = new Dictionary<string, object?> { ["totalDocumento"] = totalDocumento } };

    public static ErrorRegla DeArmado(string codigo, string mensaje) => new(codigo, mensaje + " (SPEC-FIS-001 §6.1 puntos 9 y 10).");

    public static ErrorRegla ProveedorNoConfigurado() =>
        Con(new(CodigoProveedorNoConfigurado, "No hay proveedor de timbrado configurado: se puede vender, pero no facturar (SPEC-FIS-001 §6.1 punto 8) [PAC]."), new Faltante("proveedor", "Configure el proveedor de timbrado."));

    /// <summary>SPEC-FIS-002 §5.2. El mensaje nombra el campo y nunca repite lo que se recibió.</summary>
    public static ErrorRegla ProveedorNoAdmitido() => new(CodigoProveedorNoAdmitido, "Ese proveedor de timbrado no está admitido (SPEC-FIS-002 §5.2).");

    public static ErrorRegla CredencialIncompleta(string motivo) => new(CodigoCredencialIncompleta, "La credencial del proveedor está incompleta o no corresponde al ambiente: " + motivo + " (SPEC-FIS-002 §5.2).");

    public static ErrorRegla ComprobanteYaRegistrado() => new(CodigoComprobanteYaRegistrado, "Ese identificador de comprobante ya se usó con otros datos (SPEC-FIS-001 §6.1 punto 3).");

    public static ErrorRegla DocumentoCancelado() => new(CodigoDocumentoCancelado, "El documento de venta está cancelado: no se puede facturar (SPEC-FIS-001 §6.1 punto 6).");

    public static ErrorRegla DevueltoPorCompleto() => new(CodigoDevueltoPorCompleto, "El documento está devuelto por completo: no se puede facturar (SPEC-FIS-001 §6.1 punto 9, F6).");

    public static ErrorRegla PendienteDeCobro() => new(CodigoPendienteDeCobro, "El documento de contado aún no está cobrado por completo: primero se cobra (SPEC-FIS-001 §6.1 punto 11, F4).");

    public static ErrorRegla CreditoNoHabilitado() => new(CodigoCreditoNoHabilitado, "Facturar ventas a crédito no está habilitado (fis.facturar_credito; SPEC-FIS-001 §6.1 punto 11, F3).");

    public static ErrorRegla MonedaNoAdmitida() => new(CodigoMonedaNoAdmitida, "La moneda del documento no se admite para facturar (SPEC-FIS-001 §6.1 punto 6).");

    public static ErrorRegla OtroCliente(Guid documentoId) =>
        new ErrorRegla(CodigoOtroCliente, "El documento es de otro cliente: el consolidado solo junta documentos del mismo cliente y receptor (FR-FIS-012, SPEC-VEN-004 §7).")
        { Datos = new Dictionary<string, object?> { ["documentoId"] = documentoId } };

    public static ErrorRegla EnFacturaGlobal(Guid documentoId) =>
        new ErrorRegla(CodigoEnFacturaGlobal, "El documento ya está en una factura global: no entra a un consolidado (BR-FIS-002, SPEC-VEN-004 §5).")
        { Datos = new Dictionary<string, object?> { ["documentoId"] = documentoId } };

    public static ErrorRegla FormaPagoDistinta() =>
        new(CodigoFormaPagoDistinta, "Los documentos no resuelven a la misma forma y el mismo método de pago: facture por separado (IT-613 D1, pendiente del contador).");

    public static ErrorRegla FormaPagoRequerida(IReadOnlyList<string> opciones) =>
        new ErrorRegla(CodigoFormaPagoRequerida, "Elija la forma de pago: no se conocen los pagos (SPEC-FIS-001 §6.1 punto 11).") { Datos = new Dictionary<string, object?> { ["opciones"] = opciones } };

    /// <summary><paramref name="partes"/>: en la factura global, cada parte empatada con sus opciones.</summary>
    public static ErrorRegla FormaPagoEmpate(IReadOnlyList<string> opciones, IReadOnlyList<object>? partes = null) =>
        new ErrorRegla(CodigoFormaPagoEmpate, "Hay empate en la forma de pago: elija una de las empatadas (DEC-354).")
        { Datos = partes is null ? new Dictionary<string, object?> { ["opciones"] = opciones } : new Dictionary<string, object?> { ["opciones"] = opciones, ["partes"] = partes } };

    public static ErrorRegla FormaPagoSeleccionNoValida(IReadOnlyList<string> opciones) =>
        new ErrorRegla(CodigoFormaPagoSeleccionNoValida, "La forma de pago elegida no está entre las empatadas, o no hay empate que resolver (DEC-354).")
        { Datos = new Dictionary<string, object?> { ["opciones"] = opciones } };

    public static ErrorRegla TransicionNoValida(string mensaje) => new(CodigoTransicionNoValida, mensaje + " (SPEC-FIS-001 §6.1 punto 8).");

    public static ErrorRegla YaEnviado() =>
        new(CodigoYaEnviado, "Solo se descarta un comprobante pendiente que no se está enviando ni confirmando: este ya se envió o ya terminó (SPEC-FIS-001 §6.1 punto 6).");

    public static ErrorRegla SinTimbrar() => new(CodigoSinTimbrar, "El comprobante no está timbrado: todavía no hay XML que descargar (SPEC-FIS-001 §6.1 punto 16).");

    public static ErrorRegla NoDescargado(string mensaje) =>
        new(CodigoNoDescargado, "No se pudo descargar el XML de ese folio fiscal: " + mensaje + " Verifique el folio o intente más tarde (SPEC-FIS-001 §6.1 punto 8).");

    public const string CodigoMotivoNoValido = "fis.cancelacion.motivo_no_valido";
    public const string CodigoConRelacionados = "fis.comprobante.con_relacionados";
    public const string CodigoSustitucionEnCurso = "fis.comprobante.sustitucion_en_curso";

    public static ErrorRegla MotivoNoValido(string mensaje) => new(CodigoMotivoNoValido, mensaje + " (SPEC-FIS-001 §6.1 punto 13).");

    public static ErrorRegla ConRelacionados(IReadOnlyList<object> relacionados) =>
        new ErrorRegla(CodigoConRelacionados, "El comprobante tiene notas de crédito vivas relacionadas: cancélelas antes, en orden (SPEC-FIS-001 §6.1 punto 2, regla 5; F14).")
        {
            Datos = new Dictionary<string, object?> { ["relacionados"] = relacionados },
        };

    public static ErrorRegla SustitutoConOriginalSinResolver() =>
        new(CodigoSustitucionEnCurso, "La cancelación 01 del original sigue en proceso o no se ha resuelto: el sustituto se cancela solo si la del original no procedió (SPEC-FIS-001 §6.1 punto 13).");

    public static ErrorRegla SustitucionEnCurso() =>
        new(CodigoSustitucionEnCurso, "El comprobante tiene una sustitución en curso: una a la vez, y el original no se cancela por separado mientras tanto (SPEC-FIS-001 §6.1 punto 13).");

    // ---------- reintento de una nota de crédito (enmienda de DEC-195) ----------

    public const string CodigoNotaYaReintentada = "fis.nota_credito.ya_reintentada";
    public const string CodigoNotaYaViva = "fis.nota_credito.ya_viva";
    public const string CodigoNotaEnEspera = "fis.nota_credito.en_espera";

    public static ErrorRegla NotaYaReintentada(object? reintento) =>
        new ErrorRegla(CodigoNotaYaReintentada, "Esa nota de crédito ya se volvió a emitir: se reintenta el último intento, no uno anterior (SPEC-FIS-001, enmienda de DEC-195).")
        {
            Datos = new Dictionary<string, object?> { ["reintento"] = reintento },
        };

    public static ErrorRegla NotaYaViva(object? comprobante) =>
        new ErrorRegla(CodigoNotaYaViva, "La devolución ya tiene otra nota de crédito viva (BR-FIS-003).") { Datos = new Dictionary<string, object?> { ["comprobante"] = comprobante } };

    public static ErrorRegla NotaDeCreditoEnEspera(string motivo) => new ErrorRegla(CodigoNotaEnEspera, MensajeDeEspera) { Datos = new Dictionary<string, object?> { ["motivo"] = motivo } };

    public static ErrorRegla EnEsperaPorPreparacion(Faltante faltante) =>
        new ErrorRegla(CodigoNotaEnEspera, MensajeDeEspera) { Datos = new Dictionary<string, object?> { ["motivo"] = "preparacion", ["faltantes"] = new[] { faltante } } };

    private const string MensajeDeEspera = "La nota de crédito todavía no se puede emitir; no se guardó nada (SPEC-FIS-001, enmienda de DEC-195).";

    private static ErrorRegla Con(ErrorRegla error, Faltante faltante) => error with { Datos = new Dictionary<string, object?> { ["faltantes"] = new[] { faltante } } };
}

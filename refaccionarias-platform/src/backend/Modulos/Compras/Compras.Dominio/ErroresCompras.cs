using Plataforma.Compartido;

namespace Plataforma.Compras.Dominio;

/// <summary>
/// Todos los códigos de error de COM, en un solo archivo (SPEC-COM-001 §5.1 y sus precisiones). Los datos extra de un error (<c>compraId</c>, <c>id</c>, <c>lineas</c>, <c>disponible</c>)
/// van al nivel del error, no dentro de <c>detalle</c>. Ningún error lleva costos.
/// </summary>
public static class ErroresCompras
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";
    public const string CodigoSinExistencias = "BR-CAT-005";

    public const string InventariosModuloNoDisponible = "com.inventarios.modulo_no_disponible";
    public const string RecepcionCorreccionSinExistencia = "com.recepcion.correccion_sin_existencia";
    public const string RecepcionCorreccionAfectaReservas = "com.recepcion.correccion_afecta_reservas";
    public const string DevolucionSinExistencia = "com.devolucion.sin_existencia";

    public const string CodigoProveedorNoValido = "com.proveedor.no_valido";
    public const string CodigoProveedorBloqueado = "com.proveedor.bloqueado";
    public const string CodigoConceptoInactivo = "com.concepto.inactivo";
    public const string CodigoProductoProveedorRepetido = "com.producto_proveedor.repetido";
    public const string CodigoProductoProveedorCodigoRepetido = "com.producto_proveedor.codigo_repetido";

    public const string CodigoCompraSinLineas = "com.compra.sin_lineas";
    public const string CodigoCompraDocumentoRepetido = "com.compra.documento_repetido";
    public const string CodigoCompraConRecepciones = "com.compra.con_recepciones";
    public const string CodigoCompraYaRegistrada = "com.compra.ya_registrada";
    public const string CodigoCompraCancelada = "com.compra.cancelada";
    public const string CodigoCompraCerrada = "com.compra.cerrada";
    public const string CodigoCompraRecibida = "com.compra.recibida";
    public const string CodigoCompraTransicion = "com.compra.transicion_invalida";
    public const string CodigoCompraLineaAjena = "com.compra.linea_no_es_de_la_compra";

    public const string CodigoRecepcionSinLineas = "com.recepcion.sin_lineas";
    public const string CodigoRecepcionYaRegistrada = "com.recepcion.ya_registrada";
    public const string CodigoAlmacenNoDefinido = "com.almacen.no_definido";
    public const string CodigoAlmacenNoValido = "com.almacen.no_valido";
    public const string CodigoTopeDeDevolucion = "BR-COM-003";
    public const string CodigoDevolucionYaRegistrada = "com.devolucion.ya_registrada";
    public const string CodigoDevolucionSinLineas = "com.devolucion.sin_lineas";
    public const string CodigoDevolucionRecepcionNoValida = "com.devolucion.recepcion_no_valida";
    public const string CodigoRecepcionNoCorregible = "com.recepcion.no_corregible";

    public const string CodigoRequisicionSinLineas = "com.requisicion.sin_lineas";
    public const string CodigoRequisicionYaRegistrada = "com.requisicion.ya_registrada";
    public const string CodigoRequisicionEstadoNoValido = "com.requisicion.estado_no_valido";

    public const string CodigoCotizacionYaRegistrada = "com.cotizacion_proveedor.ya_registrada";
    public const string CodigoCotizacionEstadoNoValido = "com.cotizacion_proveedor.estado_no_valido";

    public const string CodigoOrdenSinLineas = "com.orden.sin_lineas";
    public const string CodigoOrdenYaRegistrada = "com.orden.ya_registrada";
    public const string CodigoOrdenEstadoNoValido = "com.orden.estado_no_valido";
    public const string CodigoOrdenConRecepciones = "com.orden.con_recepciones";
    public const string CodigoOrdenLineaNoValida = "com.orden.linea_no_valida";
    public const string CodigoCompraDeOrden = "com.compra.de_orden";

    public const string CodigoDocumentoYaRegistrado = "com.documento_proveedor.ya_registrada";
    public const string CodigoDocumentoOrigenNoValido = "com.documento_proveedor.origen_no_valido";
    public const string CodigoDocumentoOrigenYaDocumentado = "com.documento_proveedor.origen_ya_documentado";
    public const string CodigoDocumentoRepetido = "com.documento_proveedor.repetido";
    public const string CodigoDocumentoConPagos = "com.documento_proveedor.con_pagos";
    public const string CodigoDocumentoEstadoNoValido = "com.documento_proveedor.estado_no_valido";
    public const string CodigoDocumentoFinNoDisponible = "com.documento_proveedor.fin_no_disponible";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) => new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-COM-001 §7).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    /// <summary>La base impide repetir el identificador de una línea (SPEC-COM-001 §5.1, idempotencia): es un dato que no cumple, no una falla.</summary>
    public static ErrorRegla LineaYaUsada(string campo) => DatoInvalido(campo, "Ese identificador de línea ya se usó en otro registro.");

    public static ErrorRegla NoExiste() => new(CodigoNoExiste, "El recurso no existe en esta sucursal.");

    public static ErrorRegla VersionObsoleta() => new(CodigoVersionObsoleta, "El registro cambió desde que lo leyó: vuelva a consultarlo.");

    public static ErrorRegla PermisoDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para esta operación en esta sucursal.");

    /// <summary>Recepción o devolución con INV deshabilitado o ausente: COM solo compra servicios y gastos y no hay recepción de existencias (arquitectura-modular §4).</summary>
    public static ErrorRegla InventariosNoDisponible() =>
        new(InventariosModuloNoDisponible, "No se puede recibir ni devolver mercancía: el módulo de inventarios no está habilitado.");

    public static ErrorRegla SinExistencias() => new(CodigoSinExistencias, "El concepto no maneja existencias (BR-CAT-005).");

    public static ErrorRegla ProveedorNoValido() => new(CodigoProveedorNoValido, "El proveedor no existe, no tiene el rol de proveedor o no está activo.");

    public static ErrorRegla ProveedorBloqueado() => new(CodigoProveedorBloqueado, "El proveedor está bloqueado para compras (BR-TER-002).");

    public static ErrorRegla ConceptoInactivo() => new(CodigoConceptoInactivo, "El concepto no está activo.");

    public static ErrorRegla ProductoProveedorRepetido() => new(CodigoProductoProveedorRepetido, "El proveedor ya tiene este producto.");

    public static ErrorRegla ProductoProveedorCodigoRepetido() => new(CodigoProductoProveedorCodigoRepetido, "El código del proveedor ya se usa en otro producto de este proveedor.");

    public static ErrorRegla CompraSinLineas() => new(CodigoCompraSinLineas, "La compra necesita al menos una línea.");

    public static ErrorRegla CompraDocumentoRepetido(Guid compraId, string folio) =>
        new(CodigoCompraDocumentoRepetido, "Ya hay una compra no cancelada de este proveedor con ese documento.") { Datos = new Dictionary<string, object?> { ["compraId"] = compraId, ["folio"] = folio } };

    public static ErrorRegla CompraConRecepciones() => new(CodigoCompraConRecepciones, "La compra ya tiene recepciones: no se puede editar ni cancelar.");

    public static ErrorRegla CompraTransicion(string estado) => new(CodigoCompraTransicion, $"La compra está {estado}: la acción no es válida en ese estado.");

    public static ErrorRegla CompraYaRegistrada(Guid id) =>
        new(CodigoCompraYaRegistrada, "Ya hay una compra con ese identificador y contenido distinto.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    public static ErrorRegla RecepcionYaRegistrada(Guid id) =>
        new(CodigoRecepcionYaRegistrada, "Ya hay una recepción con ese identificador y contenido distinto.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    public static ErrorRegla CompraNoAdmiteRecepcion(string estado) => estado switch
    {
        "cancelada" => new(CodigoCompraCancelada, "La compra está cancelada: no admite recepciones."),
        "cerrada" => new(CodigoCompraCerrada, "La compra está cerrada: no admite recepciones."),
        _ => new(CodigoCompraRecibida, "La compra ya está recibida completa: no admite más recepciones."),
    };

    public static ErrorRegla LineaAjena(string campo) => new(CodigoCompraLineaAjena, "La línea no es de esta compra.", [new DetalleError(campo, "No es una línea de esta compra.")]);

    public static ErrorRegla RecepcionSinLineas() => new(CodigoRecepcionSinLineas, "La recepción necesita al menos una línea.");

    public static ErrorRegla AlmacenNoValido(string campo, string mensaje) => new(CodigoAlmacenNoValido, "El almacén no existe o no es de esta sucursal.", [new DetalleError(campo, mensaje)]);

    public static ErrorRegla AlmacenNoDefinido(string mensaje) => new(CodigoAlmacenNoDefinido, mensaje);

    public static ErrorRegla DevolucionYaRegistrada(Guid id) =>
        new(CodigoDevolucionYaRegistrada, "Ya hay una devolución con ese identificador y contenido distinto.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    public static ErrorRegla DevolucionSinLineas() => new(CodigoDevolucionSinLineas, "La devolución necesita al menos una línea.");

    public static ErrorRegla DevolucionRecepcionNoValida() =>
        new(CodigoDevolucionRecepcionNoValida, "Una recepción correctiva no se devuelve: se devuelve la recepción original.");

    public static ErrorRegla RecepcionNoCorregible() => new(CodigoRecepcionNoCorregible, "Una recepción correctiva no se corrige: se corrige la recepción original.");

    /// <summary>BR-COM-003: lo que se devuelve o se corrige no pasa de lo recibido menos lo ya corregido y devuelto. Los datos por línea van al nivel del error.</summary>
    public static ErrorRegla TopeDeDevolucion(IReadOnlyList<(Guid RecepcionLineaId, decimal Recibida, decimal Devuelta, decimal Devolvible)> lineas) =>
        new(CodigoTopeDeDevolucion, "No se puede devolver ni corregir más de lo recibido menos lo ya corregido y devuelto (BR-COM-003).")
        {
            Datos = new Dictionary<string, object?>
            {
                ["lineas"] = lineas.Select(l => new { recepcionLineaId = l.RecepcionLineaId, recibida = l.Recibida, devuelta = l.Devuelta, devolvible = l.Devolvible }).ToList(),
            },
        };

    public static ErrorRegla SinExistenciaParaDevolver(decimal disponible, Guid? recepcionLineaId) =>
        new(DevolucionSinExistencia, "No hay existencia en el almacén para esta devolución.")
        {
            Datos = new Dictionary<string, object?> { ["disponible"] = disponible, ["recepcionLineaId"] = recepcionLineaId },
        };

    /// <summary>R26-3: lleva los mismos datos que dio INV (existencia, reservado, disponible, faltante y reservas) y la línea.</summary>
    public static ErrorRegla CorreccionAfectaReservas(IReadOnlyDictionary<string, object?>? datos, Guid recepcionLineaId) =>
        new(RecepcionCorreccionAfectaReservas, "Parte de lo recibido está reservado: libere o reduzca primero esas reservas y vuelva a corregir.")
        {
            Datos = new Dictionary<string, object?>(datos ?? new Dictionary<string, object?>()) { ["recepcionLineaId"] = recepcionLineaId },
        };

    public static ErrorRegla SinExistenciaParaCorregir(decimal disponible, Guid? recepcionLineaId) =>
        new(RecepcionCorreccionSinExistencia, "Parte de lo recibido ya salió: la corrección dejaría la existencia debajo de cero.")
        {
            Datos = new Dictionary<string, object?> { ["disponible"] = disponible, ["recepcionLineaId"] = recepcionLineaId },
        };

    public static ErrorRegla RequisicionSinLineas() => new(CodigoRequisicionSinLineas, "La requisición necesita al menos una línea.");

    public static ErrorRegla RequisicionYaRegistrada(Guid id) =>
        new(CodigoRequisicionYaRegistrada, "Ya hay una requisición con ese identificador y contenido distinto.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    /// <summary>Cambiar, cancelar o rechazar solo vale sin atender y sin acción previa (SPEC-COM-002 §5.1). El estado va al nivel del error.</summary>
    public static ErrorRegla RequisicionEstadoNoValido(string estado) =>
        new(CodigoRequisicionEstadoNoValido, $"La requisición está {estado}: la acción no es válida en ese estado.") { Datos = new Dictionary<string, object?> { ["estado"] = estado } };

    public static ErrorRegla CotizacionYaRegistrada(Guid id) =>
        new(CodigoCotizacionYaRegistrada, "Ya hay una cotización con ese identificador y contenido distinto.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    /// <summary>Una cotización descartada no se descarta otra vez ni entra a la comparación (SPEC-COM-002 §5.2). El estado va al nivel del error.</summary>
    public static ErrorRegla CotizacionEstadoNoValido(string estado) =>
        new(CodigoCotizacionEstadoNoValido, $"La cotización está {estado}: la acción no es válida en ese estado.") { Datos = new Dictionary<string, object?> { ["estado"] = estado } };

    public static ErrorRegla OrdenSinLineas() => new(CodigoOrdenSinLineas, "La orden necesita al menos una línea.");

    public static ErrorRegla OrdenYaRegistrada(Guid id) =>
        new(CodigoOrdenYaRegistrada, "Ya hay una orden con ese identificador y contenido distinto.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    /// <summary>La acción no vale en ese estado de la orden (SPEC-COM-002 §5.3 y §8). El estado va al nivel del error y, si ya tiene compra, también <c>compraId</c>.</summary>
    public static ErrorRegla OrdenEstadoNoValido(string estado, Guid? compraId = null)
    {
        var datos = new Dictionary<string, object?> { ["estado"] = estado };
        if (compraId is { } c)
        {
            datos["compraId"] = c;
        }

        return new(CodigoOrdenEstadoNoValido, $"La orden está {estado}: la acción no es válida en ese estado.") { Datos = datos };
    }

    public static ErrorRegla OrdenConRecepciones() => new(CodigoOrdenConRecepciones, "La orden enviada ya tiene recepciones: no se puede cancelar.");

    /// <summary>La línea cita una línea de requisición o de cotización que no existe en la sucursal, no es de la requisición o cotización indicada o es de otro concepto.</summary>
    public static ErrorRegla OrdenLineaNoValida(string campo, string mensaje) => new(CodigoOrdenLineaNoValida, "Una línea cita una línea de requisición o de cotización que no corresponde.", [new DetalleError(campo, mensaje)]);

    /// <summary>La compra que nació de una orden solo cambia desde su orden (RP-COM-03).</summary>
    public static ErrorRegla CompraDeOrden(Guid ordenId) =>
        new(CodigoCompraDeOrden, "La compra nació de una orden: se cambia, cancela o cierra desde la orden.") { Datos = new Dictionary<string, object?> { ["ordenId"] = ordenId } };

    public static ErrorRegla DocumentoYaRegistrado(Guid id) =>
        new(CodigoDocumentoYaRegistrado, "Ya hay un documento del proveedor con ese identificador y contenido distinto.") { Datos = new Dictionary<string, object?> { ["id"] = id } };

    /// <summary>El origen no existe en la sucursal, es de otro proveedor, es una recepción correctiva o no corresponde al tipo del documento (factura: recepciones; nota de crédito: devoluciones).</summary>
    public static ErrorRegla DocumentoOrigenNoValido(string campo, string mensaje) =>
        new(CodigoDocumentoOrigenNoValido, "Un origen del documento no es válido para este proveedor y tipo.", [new DetalleError(campo, mensaje)]);

    /// <summary>Una recepción o devolución está en un solo documento vigente (RP-COM-04): el identificador del existente va al nivel del error.</summary>
    public static ErrorRegla DocumentoOrigenYaDocumentado(Guid documentoId) =>
        new(CodigoDocumentoOrigenYaDocumentado, "Un origen ya está en un documento del proveedor vigente.") { Datos = new Dictionary<string, object?> { ["documentoId"] = documentoId } };

    public static ErrorRegla DocumentoRepetido(Guid documentoId) =>
        new(CodigoDocumentoRepetido, "Ya hay un documento vigente de ese proveedor, tipo y folio.") { Datos = new Dictionary<string, object?> { ["documentoId"] = documentoId } };

    /// <summary>FIN no acepta cancelar: el documento por pagar o el saldo a favor ya tiene pagos o aplicaciones (RP-COM-06).</summary>
    public static ErrorRegla DocumentoConPagos() => new(CodigoDocumentoConPagos, "El documento ya tiene pagos o aplicaciones en finanzas: no se puede cancelar.");

    public static ErrorRegla DocumentoEstadoNoValido(string estado) =>
        new(CodigoDocumentoEstadoNoValido, $"El documento está {estado}: la acción no es válida en ese estado.") { Datos = new Dictionary<string, object?> { ["estado"] = estado } };

    /// <summary>El documento tiene adeudo en FIN y FIN no está habilitado: no se puede comprobar que no tenga pagos, así que no se cancela.</summary>
    public static ErrorRegla DocumentoFinNoDisponible() =>
        new(CodigoDocumentoFinNoDisponible, "El documento tiene adeudo en finanzas y ese módulo no está disponible: no se puede comprobar que no tenga pagos.");
}

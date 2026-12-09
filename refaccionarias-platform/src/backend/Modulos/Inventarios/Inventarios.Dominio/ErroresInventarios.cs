using Plataforma.Compartido;

namespace Plataforma.Inventarios.Dominio;

/// <summary>
/// Errores de regla de INV, todos aquí (modulo-backend). El código es estable y trazable al contrato (SPEC-INV-001 §5.1, SPEC-INV-002 §5.1, DEC-129): el de la
/// regla (<c>BR-…</c>) cuando §8 lo define, y <c>inv.…</c> en los demás casos. Los datos extra de un error (<c>disponible</c>, <c>conteoId</c>) van al nivel del
/// error, no dentro de <c>detalle</c> (DEC-129 punto 8). Ningún error lleva costos.
/// </summary>
public static class ErroresInventarios
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoVersionObsoleta = "core.version_obsoleta";
    public const string CodigoPeticionMalFormada = "core.peticion_mal_formada";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    public const string CodigoSinExistencias = "BR-CAT-005";
    public const string CodigoMotivoNoValido = "BR-INV-003";
    public const string CodigoReservaSinDisponible = "BR-INV-004";
    public const string CodigoSinDisponible = "BR-INV-006";

    public const string CodigoAlmacenClaveRepetida = "inv.almacen.clave_repetida";
    public const string CodigoAlmacenNoVendible = "inv.almacen.no_vendible";
    public const string CodigoAlmacenConExistencia = "inv.almacen.con_existencia";
    public const string CodigoAlmacenConNegativos = "inv.almacen.con_negativos_pendientes";
    public const string CodigoUbicacionClaveRepetida = "inv.ubicacion.clave_repetida";
    public const string CodigoUbicacionCiclo = "inv.ubicacion.ciclo";
    public const string CodigoUbicacionNivel = "inv.ubicacion.nivel_no_valido";

    public const string CodigoCostoRequerido = "inv.movimiento.costo_requerido";
    public const string CodigoOrigenConDatosDistintos = "inv.movimiento.origen_con_datos_distintos";
    public const string CodigoMovimientoNoExiste = "inv.movimiento.no_existe";
    public const string CodigoCompensacionExcede = "inv.compensacion.excede_original";
    public const string CodigoCompensacionAfectaReservas = "inv.compensacion.afecta_reservas";

    public const string CodigoReservaNoExiste = "inv.reserva.no_existe";
    public const string CodigoReservaTransicion = "inv.reserva.transicion_invalida";
    public const string CodigoReservaExcedePendiente = "inv.reserva.excede_pendiente";
    public const string CodigoReservaMotivoRequerido = "inv.reserva.motivo_requerido";

    public const string CodigoAperturaConErrores = "inv.apertura.con_errores";
    public const string CodigoAperturaArchivoNoValido = "inv.apertura.archivo_no_valido";
    public const string CodigoAperturaConceptoConMovimientos = "inv.apertura.concepto_con_movimientos";
    public const string CodigoAperturaSimulacionRequerida = "inv.apertura.simulacion_requerida";
    public const string CodigoAperturaSimulacionObsoleta = "inv.apertura.simulacion_obsoleta";

    public const string CodigoConteoAlcanceVacio = "inv.conteo.alcance_vacio";
    public const string CodigoConteoProductoEnOtro = "inv.conteo.producto_en_otro_conteo";
    public const string CodigoConteoAjustePosterior = "inv.conteo.ajuste_posterior";
    public const string CodigoConteoTransicion = "inv.conteo.transicion_invalida";
    public const string CodigoConteoSinCapturas = "inv.conteo.sin_capturas";
    public const string CodigoConteoAutorizacionDelContador = "inv.conteo.autorizacion_del_contador";
    public const string CodigoConteoMotivoRequerido = "inv.conteo.motivo_requerido";
    public const string CodigoConteoRecapturaRequerida = "inv.conteo.recaptura_requerida";

    public const string CodigoAjusteSinLineas = "inv.ajuste.sin_lineas";
    public const string CodigoAjusteTransicion = "inv.ajuste.transicion_invalida";
    public const string CodigoAjusteAutoautorizacion = "inv.ajuste.autoautorizacion_no_permitida";
    public const string CodigoAjusteMotivoRequerido = "inv.ajuste.motivo_requerido";
    public const string CodigoAjusteYaRegistrado = "inv.ajuste.ya_registrado";
    public const string CodigoAjusteRecepcionPosterior = "inv.ajuste.recepcion_posterior_sin_conciliar";

    public const string CodigoTraspasoOrigenIgualDestino = "inv.traspaso.origen_igual_destino";
    public const string CodigoTraspasoSinLineas = "inv.traspaso.sin_lineas";
    public const string CodigoTraspasoConceptoRepetido = "inv.traspaso.concepto_repetido";
    public const string CodigoTraspasoTransicion = "inv.traspaso.transicion_invalida";
    public const string CodigoTraspasoMayorDisponible = "inv.traspaso.cantidad_mayor_disponible";
    public const string CodigoTraspasoMayorSolicitada = "inv.traspaso.cantidad_mayor_solicitada";
    public const string CodigoTraspasoRecibidoMayorEnviado = "inv.traspaso.recibido_mayor_enviado";
    public const string CodigoTraspasoMotivoRequerido = "inv.traspaso.motivo_requerido";
    public const string CodigoTraspasoYaRegistrado = "inv.traspaso.ya_registrado";
    public const string CodigoTraspasoSucursalNoValida = "inv.traspaso.sucursal_no_valida";
    public const string CodigoTraspasoAunNoLlega = "inv.traspaso.aun_no_llega";
    public const string CodigoRecepcionYaRegistrada = "inv.recepcion.ya_registrada";

    public const string CodigoProductoAlmacenRango = "inv.producto_almacen.rango_invalido";

    public const string CodigoVerificacionProductoEnConteo = "inv.verificacion.producto_en_conteo";
    public const string CodigoVerificacionOrigenInconsistente = "inv.verificacion.origen_inconsistente";

    public static ErrorRegla DatosInvalidos(IReadOnlyList<DetalleError> detalle) =>
        new(CodigoDatosInvalidos, "Hay datos que no cumplen las validaciones (SPEC-INV-001 §8).", detalle);

    public static ErrorRegla DatoInvalido(string campo, string mensaje) => DatosInvalidos([new DetalleError(campo, mensaje)]);

    public static ErrorRegla NoExiste() => new(CodigoNoExiste, "El recurso no existe en esta sucursal.");

    public static ErrorRegla VersionObsoleta() => new(CodigoVersionObsoleta, "El registro cambió desde que lo leyó: vuelva a consultarlo.");

    public static ErrorRegla PermisoDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para esta operación en esta sucursal.");

    /// <summary>BR-CAT-005: un concepto que no maneja existencias no tiene saldo ni movimientos.</summary>
    public static ErrorRegla SinExistencias() => new(CodigoSinExistencias, "El concepto no maneja existencias (BR-CAT-005).");

    public static ErrorRegla MotivoNoValido() =>
        new(CodigoMotivoNoValido, "Todo movimiento manual lleva un motivo del catálogo de motivos (BR-INV-003).", [new DetalleError("motivoId", "Es obligatorio y debe ser del catálogo de motivos.")]);

    public static ErrorRegla ReservaSinDisponible(decimal disponible) =>
        new(CodigoReservaSinDisponible, "Una reserva no puede pasar del disponible (BR-INV-004).") { Datos = new Dictionary<string, object?> { ["disponible"] = disponible } };

    /// <summary>BR-INV-006: sin existencia no se vende ni se surte, salvo excepción parametrizada, con permiso y registro.</summary>
    public static ErrorRegla SinDisponible(decimal disponible) =>
        new(CodigoSinDisponible, "No hay existencia disponible para esta salida (BR-INV-006).") { Datos = new Dictionary<string, object?> { ["disponible"] = disponible } };

    public static ErrorRegla AlmacenClaveRepetida() =>
        new(CodigoAlmacenClaveRepetida, "Ya hay un almacén con esa clave en la sucursal.", [new DetalleError("clave", "Ya existe.")]);

    public static ErrorRegla AlmacenNoVendible() =>
        new(CodigoAlmacenNoVendible, "Un almacén no vendible no vende, no consume órdenes ni reserva: use ajuste, merma, traspaso o devolución a proveedor.");

    public static ErrorRegla AlmacenConExistencia() =>
        new(CodigoAlmacenConExistencia, "El almacén tiene existencia, reservado o mercancía en tránsito: no se puede desactivar.");

    /// <summary>C-03 (DEC-213, BR-INV-006): el mensaje nombra hasta 10 artículos; los datos llevan hasta 20 y el total. Sin costos.</summary>
    public static ErrorRegla AlmacenConNegativos(IReadOnlyList<NegativoPorRegularizar> negativos)
    {
        ArgumentNullException.ThrowIfNull(negativos);
        var nombrados = negativos.Take(10).Select(n =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{n.Codigo} · {n.Nombre} (faltan {n.Pendiente:0.####})"));
        var resto = negativos.Count > 10 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $" y {negativos.Count - 10} más") : string.Empty;
        return new(CodigoAlmacenConNegativos, $"El almacén tiene existencias negativas pendientes de regularizar y no se puede desactivar: {string.Join("; ", nombrados)}{resto}.")
        {
            Datos = new Dictionary<string, object?> { ["total"] = negativos.Count, ["negativos"] = negativos.Take(20).ToList() },
        };
    }

    public static ErrorRegla UbicacionClaveRepetida() =>
        new(CodigoUbicacionClaveRepetida, "Ya hay una ubicación con esa clave dentro del mismo padre.", [new DetalleError("clave", "Ya existe.")]);

    public static ErrorRegla UbicacionCiclo() => new(CodigoUbicacionCiclo, "La ubicación no puede ser su propio ancestro.");

    public static ErrorRegla UbicacionNivel(string siguiente) =>
        new(CodigoUbicacionNivel, $"El nivel debe ser el siguiente al del padre: «{siguiente}».", [new DetalleError("nivel", $"Debe ser «{siguiente}».")]);

    public static ErrorRegla CostoRequerido() =>
        new(CodigoCostoRequerido, "Toda entrada lleva el costo unitario.", [new DetalleError("costoUnitario", "Es obligatorio en una entrada.")]);

    public static ErrorRegla OrigenConDatosDistintos() =>
        new(CodigoOrigenConDatosDistintos, "Esa línea de origen ya produjo un movimiento con otro concepto, almacén, cantidad o reserva (BR-INV-009).");

    public static ErrorRegla MovimientoNoExiste() => new(CodigoMovimientoNoExiste, "El movimiento no existe en esta sucursal.");

    public static ErrorRegla CompensacionExcede() =>
        new(CodigoCompensacionExcede, "Lo compensado no puede pasar de lo que el movimiento original movió (BR-INV-001).");

    /// <summary>R26-2: la salida compensatoria dejaría la existencia debajo de lo reservado. Los datos van al nivel del error.</summary>
    public static ErrorRegla CompensacionAfectaReservas(decimal existencia, decimal reservado, decimal faltante, IReadOnlyList<ReservaAfectada> reservas) =>
        new(CodigoCompensacionAfectaReservas, "La compensación dejaría la existencia por debajo de lo reservado: libere o reduzca primero las reservas (BR-INV-004).")
        {
            Datos = new Dictionary<string, object?>
            {
                ["existencia"] = existencia,
                ["reservado"] = reservado,
                ["disponible"] = existencia - reservado,
                ["faltante"] = faltante,
                ["reservas"] = reservas,
            },
        };

    public static ErrorRegla ReservaNoExiste() => new(CodigoReservaNoExiste, "No hay una reserva para ese origen.");

    public static ErrorRegla ReservaTransicion() => new(CodigoReservaTransicion, "La reserva ya está consumida o liberada.");

    public static ErrorRegla ReservaExcedePendiente() => new(CodigoReservaExcedePendiente, "La cantidad excede lo pendiente de la reserva.");

    public static ErrorRegla ReservaMotivoRequerido() =>
        new(CodigoReservaMotivoRequerido, "Liberar una reserva exige un motivo.", [new DetalleError("motivo", "Es obligatorio.")]);

    public static ErrorRegla AperturaConceptoConMovimientos() =>
        new(CodigoAperturaConceptoConMovimientos, "Un producto de la carga ya tiene movimientos en este almacén: no se aplicó nada (SPEC-INV-001 §5.1). Simule de nuevo.");

    public static ErrorRegla AperturaConErrores() => new(CodigoAperturaConErrores, "La carga trae errores: no se aplicó nada.");

    public static ErrorRegla AperturaArchivoNoValido(string mensaje) =>
        new(CodigoAperturaArchivoNoValido, mensaje, [new DetalleError("archivo", mensaje)]);

    public static ErrorRegla AperturaSimulacionRequerida() =>
        new(CodigoAperturaSimulacionRequerida, "Aplicar la existencia inicial exige simularla antes: envíe «huella» de la simulación (DEC-129 punto 5).", [new DetalleError("huella", "Es obligatoria para aplicar.")]);

    public static ErrorRegla AperturaSimulacionObsoleta() =>
        new(CodigoAperturaSimulacionObsoleta, "Lo que se carga no es lo que se simuló o el inventario cambió: simule de nuevo antes de aplicar.", [new DetalleError("huella", "Ya no corresponde.")]);

    public static ErrorRegla ConteoAlcanceVacio() => new(CodigoConteoAlcanceVacio, "El alcance del conteo no alcanza ningún producto.");

    public static ErrorRegla ConteoProductoEnOtro(Guid conteoId, string estado) =>
        new(CodigoConteoProductoEnOtro, "Un producto del alcance ya está en otro conteo de este almacén sin terminar: autorícelo o cancélelo primero (SPEC-INV-002 §7).")
        {
            Datos = new Dictionary<string, object?> { ["conteoId"] = conteoId, ["estado"] = estado },
        };

    /// <summary>R27-2: otro conteo ya ajustó el producto después de abrirse este. Autorizar sus diferencias las aplicaría dos veces.</summary>
    public static ErrorRegla ConteoAjustePosterior(IReadOnlyList<LineaConAjustePosterior> lineas) =>
        new(CodigoConteoAjustePosterior, "Otro conteo ya ajustó productos de este después de su apertura: autorice sin esas líneas, o cancele y vuelva a contar.")
        {
            Datos = new Dictionary<string, object?> { ["lineas"] = lineas },
        };

    public static ErrorRegla ConteoTransicion() => new(CodigoConteoTransicion, "El conteo no está en un estado que admita esa acción.");

    public static ErrorRegla ConteoSinCapturas() => new(CodigoConteoSinCapturas, "El conteo no tiene ninguna captura: no se puede cerrar.");

    public static ErrorRegla ConteoAutorizacionDelContador() =>
        new(CodigoConteoAutorizacionDelContador, "Quien cuenta no autoriza sus propias diferencias (SPEC-INV-002 §7).");

    public static ErrorRegla ConteoMotivoRequerido() =>
        new(CodigoConteoMotivoRequerido, "Cancelar un conteo exige un motivo.", [new DetalleError("motivo", "Es obligatorio.")]);

    /// <summary>Enmienda H-46: una línea capturada sin corte no dice contra qué existencia se contó.</summary>
    public static ErrorRegla ConteoRecapturaRequerida(IReadOnlyList<LineaSinCorte> lineas) =>
        new(CodigoConteoRecapturaRequerida, "Hay líneas capturadas sin corte de movimientos: vuelva a capturarlas o cancele el conteo (inv.conteo.recaptura_requerida).")
        {
            Datos = new Dictionary<string, object?> { ["lineas"] = lineas },
        };

    public static ErrorRegla AjusteSinLineas() => new(CodigoAjusteSinLineas, "El ajuste necesita al menos una línea.", [new DetalleError("lineas", "Es obligatoria.")]);

    public static ErrorRegla AjusteTransicion() => new(CodigoAjusteTransicion, "El ajuste no está en un estado que admita esa acción.");

    public static ErrorRegla AjusteAutoautorizacion() =>
        new(CodigoAjusteAutoautorizacion, "Quien solicitó el ajuste no puede autorizarlo: la autoautorización está apagada (BR-CORE-011).");

    public static ErrorRegla AjusteMotivoRequerido() =>
        new(CodigoAjusteMotivoRequerido, "Rechazar un ajuste exige un motivo.", [new DetalleError("motivo", "Es obligatorio.")]);

    public static ErrorRegla AjusteRecepcionPosterior() =>
        new(CodigoAjusteRecepcionPosterior, "El destino recibió después del cierre: el ajuste del traspaso declara una pérdida mayor que la real y no se autoriza hasta conciliarlo (recházalo y registra lo que corresponda).");

    public static ErrorRegla AjusteYaRegistrado() => new(CodigoAjusteYaRegistrado, "Ese ajuste ya se registró: consúltelo (inv.ajuste.ya_registrado).");

    public static ErrorRegla TraspasoYaRegistrado() => new(CodigoTraspasoYaRegistrado, "Ese traspaso ya se registró: consúltelo (inv.traspaso.ya_registrado).");

    /// <summary>RP-INV-02: el otro extremo de un documento de red debe ser otra sucursal activa de la misma empresa.</summary>
    public static ErrorRegla TraspasoSucursalNoValida(string campo) =>
        new(CodigoTraspasoSucursalNoValida, "La otra sucursal debe ser una sucursal activa de la empresa, distinta de la propia (RP-INV-02).", [new DetalleError(campo, "No es una sucursal válida.")]);

    /// <summary>SPEC-INV-003 §8: el destino pide recibir un traspaso cuyo envío aún no le ha llegado (o que no es suyo; no se distingue).</summary>
    public static ErrorRegla TraspasoAunNoLlega() =>
        new(CodigoTraspasoAunNoLlega, "Ese traspaso aún no llega a esta sucursal: espere a que se sincronice (inv.traspaso.aun_no_llega).");

    public static ErrorRegla RecepcionYaRegistrada() => new(CodigoRecepcionYaRegistrada, "Esa recepción ya se registró: consúltela (inv.recepcion.ya_registrada).");

    /// <summary>El identificador que mandó la terminal está tomado fuera de la sucursal de la sesión: no se dice nada de ese documento, solo que genere otro.</summary>
    public static ErrorRegla IdentificadorNoUtilizable(string campo) => DatoInvalido(campo, "Ese identificador no se puede usar: genere otro.");

    public static ErrorRegla TraspasoOrigenIgualDestino() =>
        new(CodigoTraspasoOrigenIgualDestino, "El almacén de origen y el de destino deben ser distintos.", [new DetalleError("almacenDestinoId", "Debe ser distinto del origen.")]);

    public static ErrorRegla TraspasoSinLineas() => new(CodigoTraspasoSinLineas, "El traspaso necesita al menos una línea.", [new DetalleError("lineas", "Es obligatoria.")]);

    public static ErrorRegla TraspasoConceptoRepetido() =>
        new(CodigoTraspasoConceptoRepetido, "Un producto no puede repetirse en el traspaso.", [new DetalleError("lineas", "Hay un producto repetido.")]);

    public static ErrorRegla TraspasoTransicion() => new(CodigoTraspasoTransicion, "El traspaso no está en un estado que admita esa acción.");

    public static ErrorRegla TraspasoMayorDisponible(decimal disponible) =>
        new(CodigoTraspasoMayorDisponible, "La cantidad a enviar es mayor que el disponible del almacén de origen (SPEC-INV-002 §7).") { Datos = new Dictionary<string, object?> { ["disponible"] = disponible } };

    public static ErrorRegla TraspasoMayorSolicitada() =>
        new(CodigoTraspasoMayorSolicitada, "La cantidad a enviar es mayor que la solicitada.");

    public static ErrorRegla TraspasoRecibidoMayorEnviado() =>
        new(CodigoTraspasoRecibidoMayorEnviado, "Lo recibido más lo dañado no puede pasar de lo enviado (SPEC-INV-002 §7).");

    public static ErrorRegla TraspasoMotivoRequerido() =>
        new(CodigoTraspasoMotivoRequerido, "Cerrar un traspaso con diferencia exige un motivo.", [new DetalleError("motivo", "Es obligatorio.")]);

    /// <summary>Enmienda H-40: la foto de un conteo vivo salió del saldo errado; se cancela, se recalcula y se vuelve a contar.</summary>
    public static ErrorRegla VerificacionProductoEnConteo(Guid conteoId, string folio, string estado) =>
        new(CodigoVerificacionProductoEnConteo, "Un producto está en un conteo sin terminar de ese almacén: cancele el conteo y después recalcule (inv.verificacion.producto_en_conteo).")
        {
            Datos = new Dictionary<string, object?> { ["conteoId"] = conteoId, ["folio"] = folio, ["estado"] = estado },
        };

    public static ErrorRegla VerificacionOrigenInconsistente() =>
        new(CodigoVerificacionOrigenInconsistente, "Lo reservado o en tránsito calculado resulta negativo: revise las reservas y los traspasos; no se fuerza el saldo (inv.verificacion.origen_inconsistente).");

    public static ErrorRegla ProductoAlmacenRango() =>
        new(CodigoProductoAlmacenRango, "Se exige mínimo ≤ punto de reorden ≤ máximo.", [new DetalleError("minimo", "Debe cumplir mínimo ≤ punto de reorden ≤ máximo.")]);
}

/// <summary>Lo que falta regularizar de un artículo en un almacén (C-03).</summary>
public sealed record NegativoPorRegularizar(Guid ConceptoId, string Codigo, string Nombre, decimal Pendiente);

/// <summary>El documento que aparta existencia en una reserva afectada.</summary>
public sealed record OrigenDeReservaAfectada(string Tipo, Guid Id, Guid LineaId);

/// <summary>Una reserva activa que la compensación dejaría sin respaldo (R26-2).</summary>
public sealed record ReservaAfectada(Guid ReservaId, OrigenDeReservaAfectada Origen, decimal Pendiente);

/// <summary>Una línea por autorizar cuyo producto ya ajustó otro conteo (R27-2).</summary>
public sealed record LineaConAjustePosterior(Guid LineaId, Guid ConceptoId, string Codigo, Guid ConteoId, string Folio);

/// <summary>Una línea capturada que no tiene corte de movimientos (enmienda H-46).</summary>
public sealed record LineaSinCorte(Guid LineaId, Guid ConceptoId, string Codigo);

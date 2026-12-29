using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// NFR-INT-04 (IT-774): toda columna <c>BINARY(16)</c> de referencia (<c>*_id</c>, distinta de la llave primaria) tiene llave
/// foránea o está en una lista explícita con su motivo. La base es la migrada con todas las migraciones del producto.
/// </summary>
public sealed class LlavesForaneasDeclaradasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>Sin llave foránea por diseño: tabla.columna → motivo con cita.</summary>
    private static readonly Dictionary<string, string> SinLlavePorDiseno = new(StringComparer.Ordinal)
    {
        ["core_archivo_vinculo.entidad_id"] = "modelo-logico.md §8 línea 169: entidad relacionada genérica",
        ["core_asignacion_rol.alcance_id"] = "diccionario-datos.md línea 659: polimórfico",
        ["core_bitacora.entidad_id"] = "modelo-logico.md §8 línea 169: entidad relacionada genérica",
        ["crm_interaccion.relacionado_id"] = "modelo-logico.md §8 línea 169: entidad relacionada genérica",
        ["crm_oportunidad.relacionado_id"] = "modelo-logico.md §8 línea 169: entidad relacionada genérica",
        ["crm_tarea.relacionado_id"] = "modelo-logico.md §8 línea 169: entidad relacionada genérica",
        ["fin_abono.turno_id"] = "diccionario-datos.md línea 433: opaco de POS",
        ["fin_abono_aplicacion.origen_id"] = "modelo-logico.md §8 líneas 164-165 y diccionario-datos.md líneas 354/437: documento de origen genérico",
        ["fin_documento_cobrar.documento_venta_id"] = "diccionario-datos.md líneas 413 y 528: sin llave foránea",
        ["fin_saldo_favor_aplicacion.destino_id"] = "diccionario-datos.md línea 441: destino genérico, sin llave foránea",
        ["inv_movimiento.origen_id"] = "modelo-logico.md §8 líneas 164-165 y diccionario-datos.md líneas 354/437: documento de origen genérico",
        ["inv_movimiento.origen_linea_id"] = "modelo-logico.md §8 línea 164: documento de origen genérico (línea)",
        ["inv_reserva.origen_id"] = "modelo-logico.md §8 líneas 164-165 y diccionario-datos.md líneas 354/437: documento de origen genérico",
        ["inv_reserva.origen_linea_id"] = "modelo-logico.md §8 línea 164: documento de origen genérico (línea)",
        ["inv_solicitud_red.traspaso_id"] = "diccionario-datos.md línea 1628: opaco",
        ["inv_solicitud_red_recibida.almacen_destino_id"] = "diccionario-datos.md línea 1629: opaco",
        ["inv_traspaso.solicitud_id"] = "diccionario-datos.md línea 1589: opaco (inv/0006)",
        ["inv_traspaso_entrante.solicitud_id"] = "diccionario-datos.md línea 1589: opaco (inv/0006)",
        ["pos_caja.pc_id"] = "diccionario-datos.md línea 367: PC de SYN, sin llave foránea (DEC-094)",
        ["pos_pago.pagado_id"] = "modelo-logico.md §8 línea 163 y diccionario-datos.md línea 270: pago genérico (tipo e identificador)",
        ["tal_entrega_refaccion.movimiento_id"] = "modelo-logico.md §8 línea 167: identificador validado en la aplicación",
        ["tal_orden.documento_venta_id"] = "diccionario-datos.md líneas 413 y 528: sin llave foránea",
        ["ven_anticipo.origen_id"] = "modelo-logico.md §8 líneas 164-165 y diccionario-datos.md líneas 354/437: documento de origen genérico",
        ["ven_anticipo_aplicacion.origen_id"] = "modelo-logico.md §8 líneas 164-165 y diccionario-datos.md líneas 354/437: documento de origen genérico",
        ["ven_cotizacion.contexto_id"] = "diccionario-datos.md línea 294: opaco, sin llave foránea",
        ["ven_cotizacion_linea.lista_precio_id"] = "diccionario-datos.md línea 238: copia, sin llave foránea",
        ["ven_documento.origen_id"] = "modelo-logico.md §8 líneas 164-165 y diccionario-datos.md líneas 354/437: documento de origen genérico",
        ["ven_documento.turno_id"] = "diccionario-datos.md línea 212: opaco de POS",
        ["ven_documento_linea.lista_precio_id"] = "diccionario-datos.md línea 238: copia, sin llave foránea",
        ["ven_documento_linea.origen_linea_id"] = "modelo-logico.md §8 línea 164: documento de origen genérico (línea)",
        ["inv_saldo.ultimo_movimiento_id"] = "referencia circular saldo↔movimiento: el saldo se escribe antes que su movimiento",
        ["inv_movimiento.motivo_id"] = "modelo-logico §8 no la admite; pendiente de enmienda",
        ["crm_interaccion.contacto_id"] = "modelo-logico §8 no la admite; pendiente de enmienda",
        ["crm_oportunidad.motivo_cierre_id"] = "modelo-logico §8 no la admite; pendiente de enmienda",
        ["rep_exportacion.archivo_id"] = "modelo-logico §8 no la admite; pendiente de enmienda",
        ["cat_precio_sucursal.autorizacion_id"] = "la copia del central no trae la tabla referida: core_autorizacion no llega al central (AplicadorDeVentas) y el central copia autorizacion_id; IT-777, decisión del coordinador",
        ["inv_ajuste.autorizacion_id"] = "la copia del central no trae la tabla referida: core_autorizacion no llega al central (AplicadorDeVentas) y el central copia autorizacion_id; IT-777, decisión del coordinador",
        ["inv_movimiento.autorizacion_id"] = "la copia del central no trae la tabla referida: core_autorizacion no llega al central (AplicadorDeVentas) y el central copia autorizacion_id; IT-777, decisión del coordinador",
        ["inv_negativo_pendiente.autorizacion_id"] = "la copia del central no trae la tabla referida: core_autorizacion no llega al central (AplicadorDeVentas) y el central copia autorizacion_id; IT-777, decisión del coordinador",
        ["inv_solicitud_red_recibida.traspaso_id"] = "diccionario-datos.md línea 1630: opaco de otra sucursal (el traspaso vive en el origen, inv/0006)",
        ["inv_traspaso_entrante.ajuste_origen_id"] = "diccionario-datos.md línea 1630: opaco de otra sucursal (el ajuste vive en el origen, inv/0006)",
        ["ter_condicion_cliente.lista_precio_id"] = "frontera de módulos: TER no depende de CAT (CLAUDE.md regla dura 3, ter/0001) y diccionario-datos.md anota «sin llave foránea»",
    };

    /// <summary>
    /// Columnas sin llave en toda tabla, por nombre: <c>dispositivo_id</c> nunca tiene llave porque la tabla de dispositivos es de SYN
    /// (diccionario-datos.md línea 591, DEC-070 y DEC-094).
    /// </summary>
    private const string ColumnaDeDispositivo = "dispositivo_id";

    /// <summary>Hallazgos: parece que falta la llave; van a fichas de migración aparte. tabla.columna → por qué parece faltar.</summary>
    private static readonly Dictionary<string, string> PendientesDeLlave = new(StringComparer.Ordinal)
    {
        ["ven_documento.cliente_id"] = "mutacion M4: ya tiene llave",
        ["aut_version_catalogo.sucursal_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["aut_version_marca.fila_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["aut_version_marca.prev_version_catalogo_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["aut_version_pendiente.concepto_id"] = "referencia a cat_concepto; modelo-logico.md §8 línea 160 la exige con llave",
        ["aut_version_pendiente.fila_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["aut_version_pendiente.padre_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["aut_version_pendiente.parte_referencia_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["aut_version_pendiente.tipo_parte_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_compra.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_compra.orden_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_cotizacion_proveedor_linea.requisicion_linea_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_devolucion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["com_devolucion.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["com_devolucion_linea.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_devolucion_linea.movimiento_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_documento_proveedor.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["com_documento_proveedor.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["com_documento_proveedor.por_pagar_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_documento_proveedor_origen.origen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_orden.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_orden.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["com_orden.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["com_orden_linea.cotizacion_linea_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_orden_linea.requisicion_linea_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_recepcion.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_recepcion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["com_recepcion.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["com_recepcion_linea.almacen_danados_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_recepcion_linea.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["com_recepcion_linea.movimiento_danados_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_recepcion_linea.movimiento_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["com_requisicion.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["core_acceso_de_sucursal.sesion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["core_acceso_de_sucursal.usuario_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["core_autorizacion.documento_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["core_aviso.destino_usuario_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["core_aviso.enlace_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["core_bitacora.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["core_bitacora.empresa_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["core_bitacora.sucursal_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["core_bitacora.usuario_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["core_credencial_central.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["core_idempotencia.usuario_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["core_intento_de_acceso.usuario_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["core_licencia.activa_organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["core_parametro_valor.nivel_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["core_sesion_emergencia.emergencia_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["core_sesion_emergencia.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["fin_abono.descuento_autorizacion_id"] = "referencia a core_autorizacion (CORE); sin llave foránea por SPEC-FIN-001 §15.5 y diccionario-datos.md",
        ["fin_abono.reversa_autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["fin_abono.reversa_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_abono.reversa_motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["fin_devolucion_de_abono.origen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_documento_pagar.origen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_pago_proveedor.forma_pago_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_pago_proveedor.reversa_autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["fin_pago_proveedor.reversa_motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["fin_pago_proveedor.reversa_operacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_pago_proveedor_aplicacion.origen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_saldo_favor.origen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_saldo_favor_proveedor.origen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_saldo_favor_proveedor_aplicacion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["fin_saldo_favor_proveedor_aplicacion.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["fin_saldo_favor_proveedor_aplicacion.operacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_saldo_inicial_carga.reversa_autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["fin_saldo_inicial_carga.reversa_motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["fin_saldo_inicial_carga.reversa_operacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_saldo_inicial_partida.reversa_operacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fin_saldo_inicial_reversa_operacion.operacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fis_clave_concepto.categoria_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fis_clave_concepto.concepto_id"] = "referencia a cat_concepto; modelo-logico.md §8 línea 160 la exige con llave",
        ["fis_comprobante.cancelacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fis_comprobante.receptor_tercero_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave",
        ["fis_comprobante_concepto.documento_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["fis_comprobante_concepto.documento_linea_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["pos_abono_cobrado.tercero_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave",
        ["pos_anticipo_cobrado.cliente_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave",
        ["pos_anticipo_cobrado.origen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["pos_corte.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["pos_corte.turno_corte_vigente_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["pos_corte_intento.empresa_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["pos_corte_intento.sucursal_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["pos_corte_intento.turno_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["pos_movimiento_caja.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["pos_turno.caja_abierta_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["pos_turno.usuario_abierto_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["pos_venta_espera.cliente_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave",
        ["pos_venta_espera.cotizacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["syn_alta_de_pc_clave.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_alta_de_pc_clave.usuario_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["syn_bandeja_entrada.operacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["syn_bandeja_entrada.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_bandeja_entrada.usuario_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["syn_bandeja_salida.operacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["syn_cambio.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_emergencia.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_emergencia_local.emergencia_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["syn_emergencia_local.orden_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["syn_enlace.empresa_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_enlace.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_enlace.sucursal_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_linea_base.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_orden.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_revision.operacion_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["syn_revision.referencia_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["syn_revision_clave.clave_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["syn_sucursal_enlace.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["syn_version_publicada.organizacion_id"] = "referencia a CORE; modelo-logico.md §8 línea 157 y modelo-fisico.md línea 222: con llave a CORE",
        ["tal_autorizacion.evidencia_archivo_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_cierre.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["tal_cierre.documento_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_cierre_linea.documento_linea_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_cita.cliente_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave pero modelo-fisico.md línea 222 la deja sin ella en tal_ (conflicto entre documentos)",
        ["tal_cita.unidad_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave pero modelo-fisico.md línea 222 la deja sin ella en tal_ (conflicto entre documentos)",
        ["tal_consumo_no_cobrado.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["tal_entrega.aceptacion_archivo_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_entrega.autorizacion_saldo_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["tal_entrega_refaccion.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_garantia.unidad_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave pero modelo-fisico.md línea 222 la deja sin ella en tal_ (conflicto entre documentos)",
        ["tal_lista_verificacion.tipo_unidad_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave pero modelo-fisico.md línea 222 la deja sin ella en tal_ (conflicto entre documentos)",
        ["tal_orden.cancelacion_autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["tal_orden.cita_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_orden.cliente_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave pero modelo-fisico.md línea 222 la deja sin ella en tal_ (conflicto entre documentos)",
        ["tal_orden.unidad_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave pero modelo-fisico.md línea 222 la deja sin ella en tal_ (conflicto entre documentos)",
        ["tal_orden.unidad_tipo_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave pero modelo-fisico.md línea 222 la deja sin ella en tal_ (conflicto entre documentos)",
        ["tal_orden_evento.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["tal_orden_evento.usuario_id"] = "referencia a core_usuario; modelo-logico.md §8 línea 157: toda tabla con llave",
        ["tal_orden_linea.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_orden_linea.concepto_id"] = "referencia a cat_concepto; modelo-logico.md §8 línea 160 la exige con llave (modelo-fisico.md línea 222 dice lo contrario para tal_)",
        ["tal_orden_linea.lista_precio_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_presupuesto_linea.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_presupuesto_linea.concepto_id"] = "referencia a cat_concepto; modelo-logico.md §8 línea 160 la exige con llave (modelo-fisico.md línea 222 dice lo contrario para tal_)",
        ["tal_presupuesto_linea.lista_precio_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_presupuesto_linea_autorizacion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["tal_recepcion.aceptacion_archivo_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["tal_recepcion_campo.tipo_unidad_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave pero modelo-fisico.md línea 222 la deja sin ella en tal_ (conflicto entre documentos)",
        ["ven_anticipo.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["ven_anticipo.turno_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["ven_anticipo_aplicacion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["ven_anticipo_aplicacion.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["ven_anticipo_aplicacion.saldo_favor_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["ven_anticipo_aplicacion.turno_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["ven_cancelacion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["ven_cancelacion.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["ven_cotizacion.perdida_motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["ven_cotizacion.unidad_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave",
        ["ven_cotizacion_linea_autorizacion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["ven_devolucion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["ven_devolucion.autorizacion_plazo_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["ven_devolucion.motivo_id"] = "referencia a core_motivo; modelo-logico.md §8 línea 159: con llave",
        ["ven_devolucion.saldo_favor_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["ven_devolucion_linea.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["ven_devolucion_linea.movimiento_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["ven_documento.autorizacion_credito_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["ven_documento.unidad_id"] = "referencia a TER; modelo-logico.md §8 la exige con llave",
        ["ven_documento_linea.almacen_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
        ["ven_documento_linea_autorizacion.autorizacion_id"] = "referencia a core_autorizacion (CORE); sin cita de excepción en el diccionario",
        ["ven_regla_descuento.categoria_id"] = "referencia sin cita de «sin llave foránea» en el diccionario ni en modelo-logico §8; verificar si es del mismo módulo (llave) o de otro (frontera, ADR-005)",
    };

    private const string ConsultaFaltantes = """
        SELECT c.table_name, c.column_name
        FROM information_schema.columns c
        JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
        WHERE c.table_schema = DATABASE()
          AND c.column_type = 'binary(16)'
          AND c.column_name LIKE '%\_id'
          AND c.column_name <> 'id'
          AND NOT EXISTS (
              SELECT 1 FROM information_schema.key_column_usage k
              WHERE k.table_schema = c.table_schema AND k.table_name = c.table_name AND k.column_name = c.column_name
                AND k.referenced_table_name IS NOT NULL)
        ORDER BY c.table_name, c.column_name
        """;

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);
        return cadena;
    }

    private static async Task<List<string>> SinLlaveAsync(string cadena)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(ConsultaFaltantes, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(lector.GetString(0) + "." + lector.GetString(1));
        }

        return filas;
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task NFR_INT_04_1_toda_columna_de_referencia_tiene_llave_foranea_o_esta_en_una_lista_con_motivo()
    {
        var cadena = await BaseMigradaAsync();

        var nuevas = (await SinLlaveAsync(cadena))
            .Where(c => !c.EndsWith('.' + ColumnaDeDispositivo, StringComparison.Ordinal) && !SinLlavePorDiseno.ContainsKey(c) && !PendientesDeLlave.ContainsKey(c))
            .ToList();

        Assert.True(
            nuevas.Count == 0,
            "NFR-INT-04: columnas de referencia sin llave foránea ni motivo. Declare la llave en una migración o agréguelas, con cita, a SinLlavePorDiseno (o a PendientesDeLlave si falta la llave):\n"
            + string.Join("\n", nuevas));
    }

    [Fact(Timeout = 120_000)]
    public async Task NFR_INT_04_2_ninguna_entrada_de_las_listas_sobra()
    {
        var cadena = await BaseMigradaAsync();
        var sinLlave = (await SinLlaveAsync(cadena)).ToHashSet(StringComparer.Ordinal);

        var sobran = SinLlavePorDiseno.Keys.Concat(PendientesDeLlave.Keys).Where(c => !sinLlave.Contains(c)).Order(StringComparer.Ordinal).ToList();
        var sinRegla = sinLlave.Any(c => c.EndsWith('.' + ColumnaDeDispositivo, StringComparison.Ordinal)) ? [] : new List<string> { "regla dispositivo_id sin ninguna columna" };
        var repetidas = SinLlavePorDiseno.Keys.Intersect(PendientesDeLlave.Keys).ToList();

        Assert.True(
            sobran.Count == 0 && repetidas.Count == 0 && sinRegla.Count == 0,
            "NFR-INT-04: entradas que ya no aplican (la columna no existe o ya tiene llave) o repetidas en las dos listas; quítelas:\n"
            + string.Join("\n", sobran.Concat(repetidas).Concat(sinRegla)));
    }

    [Fact(Timeout = 120_000)]
    public async Task NFR_INT_04_3_la_consulta_detecta_una_columna_sin_llave_y_respeta_la_que_la_tiene()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, "CREATE TABLE zz_padre (id BINARY(16) NOT NULL PRIMARY KEY) ENGINE=InnoDB");
        await EjecutarAsync(cadena, "CREATE TABLE zz_prueba (id BINARY(16) NOT NULL PRIMARY KEY, otra_id BINARY(16) NULL, con_llave_id BINARY(16) NULL, UNIQUE KEY uq_zz_otra (otra_id), CONSTRAINT fk_zz_con FOREIGN KEY (con_llave_id) REFERENCES zz_padre (id)) ENGINE=InnoDB");

        var sinLlave = await SinLlaveAsync(cadena);

        Assert.Contains("zz_prueba.otra_id", sinLlave);
        Assert.DoesNotContain("zz_prueba.con_llave_id", sinLlave);
        Assert.DoesNotContain("zz_prueba.id", sinLlave);
    }

    private static async Task EjecutarSinLlavesAsync(string cadena, params string[] sentencias)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand("SET FOREIGN_KEY_CHECKS = 0", conexion).ExecuteNonQueryAsync();
        foreach (var sql in sentencias)
        {
            _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task NFR_INT_04_4_agregar_la_llave_con_una_fila_huerfana_falla_y_sin_cambios()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarSinLlavesAsync(
            cadena,
            "ALTER TABLE cat_importacion DROP FOREIGN KEY fk_cat_importacion_sucursal_id",
            "ALTER TABLE cat_importacion DROP INDEX ix_cat_importacion_sucursal_id",
            "INSERT INTO cat_importacion (id, empresa_id, sucursal_id, nombre_archivo, estado, simular, total_filas, filas_correctas, filas_con_error, errores, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), 'p.csv', 'simulada', 1, 0, 0, 0, '[]', NOW(3))");
        var guion = await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "cat", "0008_llaves_foraneas.sql"));
        var bloque = guion[guion.IndexOf("ALTER TABLE cat_importacion", StringComparison.Ordinal)..];

        _ = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, bloque));

        Assert.Contains("cat_importacion.sucursal_id", await SinLlaveAsync(cadena));
    }

    [Fact(Timeout = 120_000)]
    public async Task NFR_INT_04_5_la_llave_de_cat_concepto_restringe_y_borrar_la_sucursal_referida_falla()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarSinLlavesAsync(
            cadena,
            "INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, zona_horaria, creado_en) VALUES (UNHEX('33333333333333333333333333333333'), UUID_TO_BIN(UUID()), 'ZZ777', 'prueba', 'UTC', NOW(3))",
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, creado_en, alta_sucursal_id) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), 'producto', 'ZZ777', 'prueba', UUID_TO_BIN(UUID()), 1, NOW(3), UNHEX('33333333333333333333333333333333'))");

        _ = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, "DELETE FROM core_sucursal WHERE id = UNHEX('33333333333333333333333333333333')"));

        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        Assert.Equal(1L, Convert.ToInt64(await new MySqlCommand("SELECT COUNT(*) FROM core_sucursal WHERE id = UNHEX('33333333333333333333333333333333')", conexion).ExecuteScalarAsync()));
    }

    private static readonly (string Tabla, string Columna, string Referida)[] LlavesDeVentas =
    [
        ("ven_anticipo", "cliente_id", "ter_tercero"), ("ven_cotizacion", "cliente_id", "ter_tercero"),
        ("ven_cotizacion_linea", "concepto_id", "cat_concepto"), ("ven_cotizacion_linea", "descuento_regla_id", "ven_regla_descuento"),
        ("ven_cotizacion_linea_autorizacion", "autorizador_id", "core_usuario"),
        ("ven_devolucion_linea", "concepto_id", "cat_concepto"), ("ven_devolucion_linea", "documento_id", "ven_documento"),
        ("ven_documento", "cliente_id", "ter_tercero"), ("ven_documento_linea", "concepto_id", "cat_concepto"),
        ("ven_documento_linea", "descuento_regla_id", "ven_regla_descuento"), ("ven_documento_linea_autorizacion", "autorizador_id", "core_usuario"),
        ("ven_regla_descuento", "concepto_id", "cat_concepto"),
    ];

    [Fact(Timeout = 120_000)]
    public async Task NFR_INT_04_6_cada_llave_de_ventas_apunta_a_su_tabla_con_restrict()
    {
        var cadena = await BaseMigradaAsync();
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            """
            SELECT k.table_name, k.column_name, k.referenced_table_name, r.delete_rule, r.update_rule
            FROM information_schema.key_column_usage k
            JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.constraint_name = k.constraint_name AND r.table_name = k.table_name
            WHERE k.table_schema = DATABASE() AND k.table_name LIKE 'ven\_%' AND k.referenced_table_name IS NOT NULL
            """, conexion).ExecuteReaderAsync();
        var halladas = new Dictionary<string, string>(StringComparer.Ordinal);
        while (await lector.ReadAsync())
        {
            halladas[lector.GetString(0) + "." + lector.GetString(1)] = lector.GetString(2) + "|" + lector.GetString(3) + "|" + lector.GetString(4);
        }

        foreach (var (tabla, columna, referida) in LlavesDeVentas)
        {
            Assert.True(halladas.TryGetValue(tabla + "." + columna, out var dato), $"{tabla}.{columna} sin llave");
            Assert.Equal(referida + "|RESTRICT|RESTRICT", dato);
        }

        Assert.DoesNotContain(await SinLlaveAsync(cadena), c => LlavesDeVentas.Any(l => l.Tabla + "." + l.Columna == c));
    }

    [Fact(Timeout = 120_000)]
    public async Task NFR_INT_04_7_agregar_la_llave_de_ventas_con_una_fila_huerfana_falla_con_1452_y_sin_cambios()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarSinLlavesAsync(
            cadena,
            "ALTER TABLE ven_regla_descuento DROP FOREIGN KEY fk_ven_regla_descuento_concepto_id",
            "ALTER TABLE ven_regla_descuento DROP INDEX ix_ven_regla_descuento_concepto_id",
            "INSERT INTO ven_regla_descuento (id, empresa_id, tipo, nombre, concepto_id, porcentaje, vigente_desde, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), 'producto', 'p', UUID_TO_BIN(UUID()), 5, NOW(3), NOW(3))");
        var guion = await File.ReadAllTextAsync(Path.Combine(RutaDeMigracionesDelProducto, "ven", "0018_llaves_foraneas.sql"));
        var bloque = guion[guion.IndexOf("ALTER TABLE ven_regla_descuento", StringComparison.Ordinal)..];

        var error = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, bloque));

        Assert.Equal(1452, error.Number);
        Assert.Contains("ven_regla_descuento.concepto_id", await SinLlaveAsync(cadena));
    }
}

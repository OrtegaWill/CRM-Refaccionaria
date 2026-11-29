---
name: cfdi-40
description: Facturación CFDI 4.0 del Sistema Integral para Refaccionarias (M-12). Usar cuando se programe o revise facturación, timbrado, factura global, nota de crédito, cancelación, cola de timbrado pendiente o autofacturación. Contiene RN-17, RN-18, datos fiscales, claves SAT y la regla de un folio, una factura. No inventar el PAC ni las claves SAT.
---

# CFDI 4.0 — M-12

Fuente: funcionalidad mínima v2.2 §3.8, especificación `02-reglas-transversales.md` §6 y `06-integraciones.md` §1, modelo `01-modelo-datos.md` §9.
Alcance MVP: factura individual, factura global, nota de crédito y cancelación. El resto (complementos de pago, QR de autofacturación) va en el mismo módulo, no en otro.

## 1. Lo que nunca se puede romper

- RN-18: un folio de venta se factura UNA sola vez. Aunque se reintente el timbrado, no se factura dos veces.
- RN-17: sin datos fiscales válidos no hay factura individual; la venta va a factura global del período. La venta NO se bloquea.
- El CFDI nunca se edita. El UUID fiscal es inmutable. Una corrección es nota de crédito o cancelación con sustitución, nunca edición del XML original.
- Toda venta del día está facturada individualmente o incluida en la global; ninguna queda fuera.
- El flujo fiscal debe validarse con el PAC y asesoría contable/fiscal antes de producción. Esta skill no sustituye esa validación.

## 2. Datos fiscales del cliente

Capturar en `DatoFiscal` (por cliente) y copiar como snapshot en el CFDI:
- RFC, razón social, régimen fiscal, código postal fiscal y uso de CFDI.
- Validar contra constancia de situación fiscal cuando esté disponible.
- Si los datos están incompletos o inválidos: no timbrar individual, marcar la venta para la global, registrar el motivo y seguir vendiendo.
- Guardar en el CFDI el snapshot (`rfc_snapshot`, `razon_social_snapshot`, `regimen_snapshot`, `cp_fiscal_snapshot`, `uso_cfdi_snapshot`): un cambio posterior en el cliente no reescribe facturas ya emitidas.

## 3. Timbrado vía PAC

- Timbrar la factura individual desde la venta, vía PAC.
- PAC — Por definir. NO inventar proveedor, endpoint, credenciales ni modo de timbrado offline. Si el código necesita un PAC, dejar el proveedor como parámetro de configuración y pedirlo al coordinador / Ortega. No hardcodear credenciales ni URLs del PAC.
- Datos que entran al PAC: RFC, razón social, régimen, código postal fiscal y uso de CFDI del cliente; clave de producto/servicio y unidad del SAT por tipo de parte; folio de venta, líneas con precio aplicado, impuestos y total.
- Datos que salen del PAC: UUID fiscal, XML timbrado, PDF de representación impresa, estado de timbrado.
- Guardar en `CFDI`: `uuid_fiscal` (único, nunca se edita), `xml_ref`, `estado` (vigente, cancelado, pendiente_offline), `motivo_cancelacion`, `cfdi_sustitucion_id` cuando aplique, `fecha_timbrado`, y la liga a `venta_id`.
- Guardar en `SolicitudTimbrado`: tipo (individual, global, nota_credito), estado (pendiente, en_proceso, timbrado, error), `intentos` y `ultimo_error`.
- Guardar en `BitacoraFiscal` cada acción: timbrado, cancelación, nota de crédito, reintento, con usuario y fecha.

## 4. Claves SAT

- Asignar clave de producto/servicio y unidad del SAT por tipo de parte.
- `TipoParte` guarda `clave_sat_sugerida` y `unidad_sat`.
- Catálogos SAT por tipo de parte — Por definir. No inventar claves. Si un tipo de parte no tiene clave definida, marcarlo como pendiente de definición y no timbrar con una clave genérica inventada.

## 5. Factura individual

Flujo:
1. Venta confirmada con folio consecutivo por sucursal y serie.
2. Verificar que ese folio no tenga ya un CFDI vigente. Si lo tiene, detener y reportar duplicado.
3. Verificar datos fiscales válidos. Si no los hay, ir a §6 (global), no bloquear la venta.
4. Armar líneas con precio aplicado (el mismo que guardó la venta, con su snapshot), impuestos y total. Redondeo a dos decimales, total reconciliable con la venta.
5. Timbrar vía PAC. Guardar UUID, XML y PDF, y ligar el CFDI al folio de venta.
6. Entregar PDF y XML al cliente y enviar por correo si se pide.

## 6. Factura global de público en general

- Generar por periodo (el periodo lo define la configuración fiscal de la empresa).
- Agrupa las ventas del período sin factura individual: mostrador sin datos fiscales, ventas sin RFC válido.
- Una venta incluida en la global no se factura después de forma individual.
- La global también se timbra vía PAC y guarda su propio UUID, XML y PDF.

## 7. Nota de crédito y cancelación

- Devolución de venta facturada → nota de crédito relacionada (`tipo = egreso`), ligada a la venta y a la devolución. Nunca editar el CFDI original.
- Cancelar CFDI con motivo obligatorio y, en su caso, con CFDI de sustitución (`cfdi_sustitucion_id`).
- Registrar motivo, usuario, fecha y CFDI afectado en `BitacoraFiscal`.
- La nota de crédito y la cancelación también pasan por el PAC cuando aplique.

## 8. Sin internet: cola de timbrado pendiente

- La venta se registra local aunque no haya internet; el timbrado queda en `SolicitudTimbrado` en estado pendiente, con intentos y último error.
- Al recuperar conexión, timbrar en orden, después de inventario, ventas y cotizaciones. Reintento sin duplicar timbrado ni folio (RN-23).
- Estado `pendiente_offline` en el CFDI mientras no se timbra. No prometer al cliente un UUID que aún no existe.
- Un error de timbrado no borra la venta ni revierte el cobro. Queda en cola hasta timbrarse o hasta que un humano lo revise.

## 9. Autofacturación y complementos

- Emitir ticket con código QR para autofacturación del cliente. El QR apunta al flujo de autofacturación, no contiene el XML.
- Emitir complementos de pago cuando el cobro lo requiera (pago en parcialidades o diferido, según configuración fiscal).
- Facturar una orden de servicio cerrada con un clic, incluyendo mano de obra y piezas (M-19, posterior Fase 2 taller; la estructura de líneas ya debe soportar refacción + mano de obra).

## 10. Checklist para el revisor (M-12)

Verificar pasa/falla:
1. ¿Un folio se factura una sola vez, incluso reintentando el timbrado?
2. ¿Una venta sin datos fiscales válidos no se bloquea y queda en la global?
3. ¿El UUID fiscal es único y nunca se edita?
4. ¿La devolución facturada genera nota de crédito relacionada, no edición?
5. ¿La cancelación exige motivo y registra sustitución cuando aplica?
6. ¿La cola de timbrado pendiente reintenta sin duplicar folio ni timbrado?
7. ¿El total del CFDI reconcilia a dos decimales con la venta?
8. ¿No hay credenciales, URLs ni proveedor de PAC hardcodeados en el código?

Si algo falla, devolver la lista exacta de fallos. El revisor no corrige código.

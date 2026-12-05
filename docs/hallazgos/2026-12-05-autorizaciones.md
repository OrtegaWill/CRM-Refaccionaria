# Hallazgos 2026-12-05: autorizaciones de segunda persona (BR-CORE-003, BR-CORE-004)

Auditoría por lectura de `main`, sin compilar ni ejecutar. Venta, caja, inventario, compras, precios, finanzas y fiscal.
Rutas relativas a `refaccionarias-platform/src/backend/`. No repite los demás documentos de `docs/hallazgos/`.

## A-1 (alta). La autorización de crédito excedido no queda ligada al cliente

- **Dónde:** `Modulos/Finanzas/Finanzas.Aplicacion/Credito.cs:136`: la petición usa `documentoVentaId` y el importe; `terceroId`
  solo viaja en los detalles que lee quien autoriza. `Modulos/Ventas/Ventas.Aplicacion/ConfirmarVenta.cs:220` pasa como
  documento el identificador de venta que elige la terminal, y el 428 deja la venta sin guardar.
- **Contraste:** las excepciones de precio y descuento sí incluyen el cliente en su huella (`ConfirmarVenta.cs`, `ExcepcionesDe`).
- **Escenario:** se aprueba el excedente para el cliente A. Antes de confirmar cambia el cliente a B, con el mismo
  identificador de venta e importe a crédito. La aprobación se consume (con o sin `autorizacionId`, DEC-125) y la deuda queda
  a B; la bitácora la atribuye a quien aprobó mirando a A.
- **Corrección mínima:** el documento de la solicitud debe ser una huella de venta, cliente e importe (y, de preferencia,
  del motivo: vencido o sin disponible). SPEC-FIN-001 (línea 78) fija `documentoId` de la venta: si el 428 lo expone así, el
  coordinador precisa el contrato.
- **Prueba:** en `Pruebas/Integracion/Finanzas/CreditoPruebas.cs`, aprobar para A y repetir con B, mismo documento e importe:
  con identificador, 422 `core.autorizacion.no_valida`; sin él, 428 nuevo y ningún documento por cobrar.

## A-2 (media). Autorizar «corregir y sustituir» no cubre lo que se corrige

- **Dónde:** `Modulos/Fiscal/Fiscal.Aplicacion/Comprobantes/CancelarComprobante.cs:233`: la huella es acción, comprobante, total y
  motivo (fijo al sustituir). `SustituirComprobante.cs:96` la pide sin receptor, uso de CFDI ni forma de pago, que sí se
  escriben en el sustituto. Los detalles tampoco los muestran, y `observaciones` (qué se corrige) queda fuera de la huella.
- **Escenario:** factura sobre el límite del rol, de una venta al público en general. Se aprueba la sustitución descrita en
  las observaciones; el envío que la consume lleva otro receptor (permitido en `SolicitarComprobante.cs:403-420`), otro uso
  u otra forma de pago, y se acepta.
- **Corrección mínima:** al sustituir, sumar a la huella receptor resuelto, uso, forma de pago y observaciones, y mostrar
  los tres primeros en los detalles. Cancelar no cambia.
- **Prueba:** en las pruebas de sustitución de FIS, aprobar con un receptor y reenviar con otro (y otro caso con otro uso):
  422 y ningún comprobante nuevo.

## A-3 (baja). El precio bajo el costo se autoriza sin su fecha de vigencia

- **Dónde:** `Modulos/Catalogo/Catalogo.Aplicacion/ListasYPrecios.cs:365`: la huella es concepto, lista e importe; `vigenteDesde`
  no entra ni aparece en los detalles. El cambio masivo sí incluye vigencia y motivo en su huella (línea 607).
- **Escenario:** se pide un precio bajo el costo para que rija de inmediato; ya aprobado, se guarda con una vigencia futura
  que quien autorizó no vio (o al revés).
- **Corrección mínima:** incluir en la huella la vigencia pedida (con la marca `ahora` si se omite, como el masivo) y
  agregarla a los detalles.
- **Prueba:** en las pruebas de precios de CAT, aprobar sin `vigenteDesde` y reenviar con fecha futura: 422 y sin precio nuevo.

## Revisado sin hallazgo

CORE: uso único (actualización condicionada al estado), vencimiento, solicitante, acción, documento, valor y unidad exactos,
límite y autoautorización de quien resuelve, bitácora de resolver y usar. Huellas de cancelación, devolución, devolución de
anticipo, ajuste, conteo, recepción con excedente, corrección de recepción, corte de caja, reversa de abono y cambio masivo:
sin otro defecto demostrado. No se revisaron taller, CRM, sincronización ni las pantallas.

# Cuestionario para el contador: solo lo que requiere su criterio

> **Borrador interno: no se envía al contador hasta que Ortega lo apruebe.**

Preparado el 30 de diciembre de 2026 a partir del cuestionario vigente (`docs/cuestionario-contador.md`, versión con DEC-354 a DEC-358) y del registro de decisiones (DEC-245 y DEC-353 a DEC-358). Ningún dato del negocio ni del cliente forma parte de este documento; todos los importes son inventados y los únicos RFC que aparecen son los genéricos públicos del SAT.

**34 preguntas fueron resueltas por el coordinador** (20 de clase A y 14 de clase B, con validación diferida) con autorización de Ortega del 2026-12-30; ver `docs/cuestionario-respuestas-del-coordinador.md`. Esas respuestas son revisables por usted antes del timbrado productivo y se repasan en la corrida de certificación (no son preguntas nuevas). Aquí quedan **10 preguntas** que sí requieren su criterio.

**Numeración.** Cada pregunta conserva su número original (1 a 41, más 24 bis, 40A y 40B) para cruzarla con el cuestionario completo. Faltan, por estar resueltas: 1, 2, 3, 4, 5, 7, 8, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 23, 24, 24 bis, 25, 26, 27, 28, 29, 30, 32, 33, 34, 35, 36 y 40.

## Cómo responder

El sistema emite facturas CFDI 4.0 desde el mostrador. **No decide criterios fiscales**: aplica lo que usted confirme y, mientras no haya respuesta, no emite nada dudoso. En cada pregunta marque ☐ **De acuerdo** con la propuesta o ☐ **Cambios**, y escriba su criterio. «Propuesta» es una sugerencia del equipo, no un criterio fiscal validado.

**Fuentes que cita el cuestionario:** Anexo 20 del CFDI 4.0 (DOF 13-01-2022); Guía de llenado del CFDI; Guía de llenado del CFDI global; Código Fiscal de la Federación (CFF); Reglamento del CFF; Resolución Miscelánea Fiscal 2026 (RMF); Esquema y preguntas frecuentes de cancelación 2026 del SAT. Este documento solo las cita por su nombre.

La construcción avanza contra un proveedor de timbrado simulado: el proveedor es solo de demostración y **no hay timbrado productivo sin orden escrita de Ortega** (DEC-295).

| Bloque | Preguntas | Bloquean |
|---|---|---|
| 1 | 37, 38, 39, 41, 40A, 40B | La construcción de la regularización y de las devoluciones con la global (DEC-355 (7) pide su validación antes de programar) |
| 2 | 9, 6, 22, 31 | Solo el encendido (lo demás se construye con salvaguarda) |

---

## Parte 1. Bloque 1: bloquean la construcción

Todas tratan la venta de público en general que ya entró a una o varias facturas globales. Ortega ya aprobó las propuestas (DEC-355 a DEC-358), pero decidió que **no se programen hasta su validación**.

### 37. Regularización con abonos en varias globales [CONSTRUCCIÓN]
- **Por qué importa:** si se regulariza solo la última global, quedan importes en las anteriores; si se excluye dos veces un importe, se pierde ingreso.
- **Ejemplo:** venta de 11,600.00; abono de 3,000.00 en la global de enero y de 2,000.00 en la de febrero; el comprador pide factura en marzo.
- **Por qué no la resolvemos:** es la validez del esquema de cancelación con motivo 04 ante el SAT cuando hay varias globales, y DEC-355 (7) exige su validación antes de programar.
- **Propuesta** (aprobada por Ortega, DEC-356): cancelar con motivo 04 **cada** global afectada y reexpedirla sin el abono de esa venta; agrupar en una sola cancelación y reexpedición las regularizaciones abiertas de un mismo mes; una global reexpedida no se vuelve a cancelar mientras ese grupo siga abierto.
- **Si no se tiene:** la regularización (ficha IT-1359) no se programa; la nominativa directa sigue impedida y la solicitud queda registrada como pendiente.
- **Respuesta:** ☐ De acuerdo ☐ Cambios: solo la más reciente ☐ Otro: __________

### 38. Pagos anteriores al emitir después la factura nominativa [CONSTRUCCIÓN]
- **Por qué importa:** si la venta se factura a nombre del cliente después de cobrar parte, hay que decidir cómo quedan los abonos ya cobrados frente a la nueva factura y sus complementos.
- **Ejemplo:** el caso de la 37, con 6,600.00 todavía por cobrar. ¿Cambia la respuesta si el periodo de la global ya cerró o si la venta aún tiene saldo? (antes pregunta 36).
- **Por qué no la resolvemos:** es tratamiento fiscal de los cobros ya recibidos (tipo de factura y complementos), y Ortega acordó no inventarlo (DEC-358, pasos 6 a 8).
- **Propuesta** (pendiente de usted y del proveedor, DEC-358): factura nominativa a crédito (`PPD`) y complementos por los cobros ya recibidos. Requisito fijo: la factura y sus complementos cuadran al centavo con lo cobrado y con el saldo.
- **Si no se tiene:** bloqueo con `fis.regularizacion.pendiente_del_contador`: el sistema prepara la propuesta y no la autoriza.
- **Respuesta:** Tipo de nominativa: ☐ Contado ☐ Crédito · Complementos y sus importes: __________ · ¿Cambia si el periodo cerró o hay saldo? __________

### 39. Cancelación y reexpedición de la global [CONSTRUCCIÓN]
- **Por qué importa:** cancelar una global afecta a todas las ventas del periodo; el orden de los pasos y los plazos deciden si la operación queda bien amparada.
- **Ejemplo:** global de marzo con 120 ventas; una de 580.00 pide factura en abril.
- **Por qué no la resolvemos:** el orden de los pasos, los plazos y el folio fiscal que se relaciona en cada paso son criterio fiscal y plazos legales.
- **Propuesta** (aprobada por Ortega, DEC-356): el sistema calcula y muestra los plazos antes de proponer, sin fijar plazos propios; si el plazo del motivo 04 venció, la propuesta pasa al egreso con autorización de Ortega y suya; las demás ventas del periodo quedan retenidas mientras se reexpide; quien prepara no autoriza; la regularización se cierra solo con la confirmación de la cancelación, la reexpedición y la nominativa.
- **Si no se tiene:** el orden y los plazos no se programan; la propuesta se muestra sin plazo.
- **Respuesta:** Orden: __________ · Plazo del motivo 04: ______ · Plazo de reexpedición: ______ · Relación: ______

### 41. Relaciones fiscales y efectos de los egresos [CONSTRUCCIÓN]
- **Por qué importa:** cada camino crea relaciones distintas entre la global original, la cancelada, la reexpedida, la nominativa y los egresos.
- **Ejemplo:** global de marzo cancelada, global de marzo reexpedida, factura nominativa de abril y, en otro caso, un egreso a la global de marzo.
- **Por qué no la resolvemos:** los tipos de relación (04 en la reexpedida; 01 y 03 de un egreso a una global) deben validarse contra el Anexo 20, el Apéndice 2 de la Guía de llenado del CFDI global y el proveedor (DEC-358).
- **Propuesta cerrada por Ortega** (DEC-358): ningún comprobante se modifica; un egreso nuevo va al comprobante **vigente** donde quedó la operación (reexpedida o nominativa), nunca a uno cancelado; un egreso emitido contra la global original antes de cancelarla (caso C) se cancela y reemite como paso agrupado, con autorización de Ortega y suya; el egreso en lugar de la cancelación 04, solo con esa autorización.
- **Si no se tiene:** no se programa nada de las relaciones; el egreso relacionado con una global no se emite en productivo.
- **Respuesta:** ☐ Confirmo ☐ Cambios: __________ · Relación 04 en la reexpedida: ______ · Relaciones 01/03 de egreso a global: ______ · Caso C: ☐ De acuerdo ☐ Cambios: ______

### 40A. Devolución antes de generar la global [CONSTRUCCIÓN]
- **Por qué importa:** define el importe que entra a la global cuando la devolución ocurre antes del cierre del periodo.
- **Ejemplo:** venta de 1,160.00 en marzo; el 20 de marzo se devuelve una pieza de 232.00; la global de marzo se genera el 1 de abril.
- **Por qué no la resolvemos:** es cómo se refleja fiscalmente una devolución previa en la global; DEC-355 (7) y DEC-357 (7) piden su validación (es la misma pregunta 21 del cuestionario completo).
- **Propuesta** (decisión de Ortega, DEC-357): se ajusta el comprobante de operación y la global incorpora solo 928.00; no se emite egreso por una operación que no entró a una global, salvo que exista otro CFDI previo que ajustar.
- **Si no se tiene:** la ficha IT-1364 no se programa.
- **Respuesta:** ☐ De acuerdo ☐ Cambios: __________

### 40B. Devolución después de generar la global [CONSTRUCCIÓN]
- **Por qué importa:** define el egreso relacionado con la global, parcial o total, y su desglose de impuestos.
- **Ejemplo:** venta incluida completa en la global de marzo; en abril se devuelven 232.00 (egreso de 232.00: base 200.00, IVA 32.00) o toda la venta (egreso de 1,160.00). Otro caso: venta a crédito con 400.00 cobrados en la global de enero, 100.00 en la de febrero y el resto pendiente.
- **Por qué no la resolvemos:** el procedimiento del egreso relacionado con una global y su límite en ventas incorporadas por cobros es criterio fiscal (DEC-357 (7)).
- **Propuesta** (aprobada por Ortega, pendiente de usted): se conservan la venta y la global; egreso por lo devuelto que estaba incluido, sin exceder lo incorporado; lo pendiente que nunca se incorporó se ajusta en cuentas por cobrar; si toca varias globales, un egreso por cada una, repartido en proporción a lo incorporado (el centavo sobrante a la de mayor residuo); si la global está en regularización, el egreso espera.
- **Si no se tiene:** la ficha IT-1364 no se programa; la devolución comercial sí se registra.
- **Respuesta:** ☐ De acuerdo ☐ Cambios en el reparto: __________ ☐ Otro: __________

---

## Parte 2. Bloque 2: bloquean solo el encendido

### 9. Saldo a favor y anticipos en la forma de pago [ENCENDIDO]
- **Por qué importa:** cada forma de la caja corresponde a una clave del catálogo del SAT. Lo demás de esta pregunta ya lo decidió Ortega (DEC-354: débito `28`, crédito `04`, efectivo `01`, transferencia `03`; con varias formas, la de mayor importe; en empate, elige una persona). Quedan dos puntos.
- **Ejemplo:** venta de 1,000.00 cubierta con 700.00 de saldo a favor y 300.00 en efectivo.
- **Por qué no la resolvemos:** asignar una clave del catálogo a un saldo a favor o reflejar la forma de un anticipo no tiene base en el repositorio; inventarla sería criterio fiscal.
- **Propuesta:** ninguna clave propia; el anticipo conserva la forma real con que se recibió (DEC-354 (4 bis)).
- **Si no se tiene:** un comprobante cuyo mayor importe dependa de un saldo a favor o de un anticipo sin forma real queda «pendiente del contador» y no se timbra; todo lo demás se factura.
- **Respuesta:** (a) Clave al aplicar un saldo a favor: __________ · (b) Anticipos y forma real: __________ · Tabla: Documento D3

### 6. Impuestos que se venden y su tratamiento [ENCENDIDO]
- **Por qué importa:** cada impuesto del sistema debe corresponder a un impuesto, un tipo de factor (tasa, cuota o exento) y una tasa del catálogo del SAT; para las líneas sin impuesto hay que indicar el objeto de impuesto.
- **Ejemplo:** venta con tres líneas: base 100.00 al 16 % (16.00), base 50.00 al 0 % (0.00) y base 30.00 exenta. Total 196.00.
- **Por qué no la resolvemos:** el tratamiento de impuestos de cada familia de productos es criterio fiscal (el 6-dic usted indicó que confirma la tasa por familia, B13).
- **Propuesta:** ninguna por omisión: el sistema toma la correspondencia técnica del catálogo cargado y usted llena el tratamiento por familia (D2).
- **Si no se tiene:** sin tasa, el timbrado de ese producto se bloquea con un mensaje que lo nombra; la venta no se bloquea (DEC-245).
- **Respuesta:** ☐ Lleno la tabla D2 ☐ Comentarios: __________

### 22. Plazos de la cancelación y del motivo 04 [ENCENDIDO]
- **Por qué importa:** el sistema ofrece los motivos 01 (solo «Corregir y sustituir»), 02, 03 y 04 (regularización); un comprobante con relacionados vigentes no se cancela hasta cancelar sus relacionados; el comprobante sigue vigente hasta el acuse (Esquema de cancelación 2026; RMF, reglas 2.7.1.34, 2.7.1.35 y 2.7.2.9). El plazo legal (CFF, art. 29-A) se avisa y no se bloquea. Lo demás ya lo decidió Ortega (DEC-354/355).
- **Ejemplo:** factura de 580.00 con RFC mal capturado: se timbra el sustituto y después se cancela la original con motivo 01.
- **Por qué no la resolvemos:** son plazos legales aplicables al negocio; DEC-355 (8 b) prohíbe fijar plazos propios.
- **Propuesta:** si venció el plazo del 04, pasar a la ruta de egreso con autorización de Ortega y suya (aprobado por Ortega); una sola cancelación y reexpedición por periodo.
- **Si no se tiene:** el sistema no muestra plazo ni aviso de vencimiento; cancelar sigue siendo posible con el acuse del proveedor.
- **Respuesta:** (1) Plazo del aviso de cancelación: ______ · (2) Plazo para pedir el 04: ______ · (3) Agrupar por periodo: ☐ Sí ☐ No

### 31. Ventas sin impuestos en la global [ENCENDIDO]
- **Por qué importa:** cada venta es un concepto de la global con un solo objeto de impuesto; hoy una venta sin impuestos queda fuera si a una línea le falta ese dato o si sus líneas tienen objetos distintos.
- **Ejemplo:** venta de 150.00 sin impuestos: una línea «no objeto» y otra «sí objeto sin desglose».
- **Por qué no la resolvemos:** qué objeto de impuesto lleva el concepto, o si la venta se parte, es criterio fiscal.
- **Propuesta:** mientras tanto, dejarla fuera de la global y listarla.
- **Si no se tiene:** esas ventas no se amparan en la global y quedan en la lista de «ventas sin comprobante» para que el responsable las atienda.
- **Respuesta:** ☐ Fuera y listada ☐ Entra así: __________

---

## Parte 3. Documentos e información que se le piden

| Id | Documento o dato | Para qué | Cuándo |
|---|---|---|---|
| D1 | Constancia de situación fiscal del emisor (RFC, nombre, régimen, código postal) | Configurar el emisor | Antes de encender |
| D2 | Tabla de impuestos: por cada familia, impuesto del SAT, tipo de factor, tasa u objeto de impuesto | Pregunta 6 | Antes de encender |
| D3 | Clave del SAT para saldo a favor y tratamiento de anticipos | Pregunta 9 | Antes de encender |
| D4 | Validación de las claves de producto y de unidad por categoría (la lista la llena el negocio) | Respuesta 7 del coordinador | Antes de encender |
| D5 | Código postal y zona horaria de cada sucursal (los da el negocio) | Respuesta 3 del coordinador | Antes de encender |
| D8 | Respuestas de este cuestionario | Todas | Bloque 1, cuanto antes |

El certificado de sello digital ya lo cargó el dueño en el panel del proveedor y la lista de casos de certificación ya está definida: no se le piden. El repositorio del proyecto es público: no se envían ni se guardan certificados, XML reales ni datos del negocio.

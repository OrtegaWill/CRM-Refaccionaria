# Respuestas del coordinador al cuestionario del contador

> **Documento interno del equipo; no se envía al contador como cuestionario.** Encargo de Ortega del 2026-12-30: «analiza las preguntas para el contador; las que puedas responder con tus sugerencias hazlo para disminuir la lista» y «las preguntas que respondas tú y no necesiten del contador quítalas del archivo y aplica tus sugerencias». Las que sí requieren al contador quedaron en `docs/cuestionario-contador-por-temas.md`. La aplicación a especificaciones y fichas se registra como **DEC-359** (PR aparte).

Cada respuesta de este documento es una **Respuesta del coordinador, autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo.** *(Cerrado por DEC-360 (d): se comprueban en la certificación; no queda nada pendiente del contador.)* Ninguna habilita el timbrado productivo: siguen DEC-295 (proveedor solo en demostración), DEC-310, DEC-311 y DEC-358. No se cita ningún artículo ni regla que el repositorio no cite ya, y ningún dato del negocio aparece aquí: todos los importes son inventados y los únicos RFC son los genéricos públicos del SAT.

**Clases.** **A** respondida por el coordinador (decisión de producto, diseño, configuración o política; ya decidida por Ortega o una DEC; ya respondida por el contador el 6-dic; o dato técnico del catálogo o de la guía que el repositorio ya cita). **B** respondida con salvaguarda: se construye con un comportamiento conservador y la parte fiscal queda como **validación diferida** (no bloquea la construcción; bloquea solo el encendido productivo). **C** requiere al contador: sigue en el cuestionario.

## 1. Tabla de clasificación

| # | Tema | Clase | Respuesta en una línea |
|---|---|---|---|
| 1 | T1 Emisor | A | Un régimen y un RFC por empresa: el confirmado en DEC-353; otro régimen deja el crédito sin habilitar |
| 2 | T1 Alcance | B | E1 solo en pesos, sin retenciones, impuestos locales, comercio exterior ni carta porte; lo que lo requiera no se factura y se lista |
| 3 | T1 Expedición | A | Código postal y zona horaria de la sucursal que vende (Guía de llenado, pregunta 17) |
| 4 | T2 Receptor | A | RFC, nombre tal como la constancia, régimen, código postal y uso; validación de catálogo y compatibilidad |
| 5 | T2 Receptor | A | Solo al cliente de la venta, salvo público en general; extranjeros fuera de E1 |
| 34 | T2 Receptor | A | Genéricos: solo `XAXX010101000` y `XEXX010101000` |
| 6 | T3 Impuestos | **C → cerrada** | Tratamiento de impuestos por familia: lo llena el contador (D2). **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 7 | T3 Claves | B | Clave por categoría y excepciones por producto; sin clave genérica; faltantes listados |
| 8 | T3 Importación | A | No importa (DEC-168): fuera de E1 |
| 9 | T4 Formas | **C → cerrada** | Resuelta por DEC-354 salvo (a) saldo a favor y (b) anticipos, que siguen con el contador. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 10 | T4 Formas | A | Primero se cobra y después se factura |
| 11 | T5 Individual | B | Precio neto por concepto; el ticket muestra el descuento (DEC-245); B4 del contador sigue abierta |
| 12 | T5 Individual | B | Línea con 100 % de descuento: la factura individual no se emite y la venta se lista |
| 13 | T5 Individual | B | Aviso a las 12 h; se rearma con fecha nueva a las 70 h solo si consta que no se timbró |
| 14 | T5 Individual | A | E1: descarga e impresión; correo en una etapa posterior |
| 32 | T5 Individual | A | El PDF muestra cada clave con su descripción del catálogo vigente |
| 33 | T5 Individual | B | Sin fecha anterior: se factura desde la captura, con referencia a la nota y aviso al cambiar de mes |
| 15 | T6 Global | B | Mensual, propuesta por el sistema y confirmada por una persona; ventas tardías listadas, nunca solas al periodo siguiente |
| 16 | T6 Global | A | Valores fijos de la guía; un concepto por tasa y por abono; partir en orden cronológico; forma por parte |
| 30 | T6 Global | B | DEC-354; por parte; varios abonos de una venta con formas distintas → la persona elige entre las usadas |
| 31 | T6 Global | **C → cerrada** | Venta sin impuestos con objetos de impuesto distintos: cómo se presenta en la global. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 18 | T7 Crédito | A | Sí, como iteración propia: un complemento por abono, sin sustitución (DEC-356) |
| 19 | T7 Crédito | A | Flujo de efectivo: en la global solo lo cobrado (DEC-353) |
| 17 | T8 Regularización | A | Cancelar la global con motivo 04, reexpedir y emitir la nominativa (DEC-355) |
| 36 | T8 Regularización | B | Se regularizan todas las globales afectadas; los pagos anteriores quedan bloqueados hasta la 38 |
| 37 | T8 Regularización | **C → cerrada** | DEC-355 (7) exige validación del contador antes de programar. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 38 | T8 Regularización | **C → cerrada** | Tratamiento de los pagos anteriores: sin propuesta fiscal. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 39 | T8 Regularización | **C → cerrada** | Orden de los pasos, plazos y relación. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 41 | T8 Regularización | **C → cerrada** | Propuesta cerrada por Ortega (DEC-358); relaciones por validar. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 20 | T9 Devoluciones | B | Nota de crédito: relación 01, uso `G02`, forma de la factura; factura no pagada no se da en E1 |
| 21 | T9 Devoluciones | A | Cubierta por 40A/40B (camino 2 antes y camino 1 después, DEC-357); no es respuesta propia |
| 40 | T9 Devoluciones | A | Cubierta por 40A/40B; el principio de DEC-357 (0) no se repite |
| 40A | T9 Devoluciones | **C → cerrada** | DEC-355 (7) exige validación del contador antes de programar. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 40B | T9 Devoluciones | **C → cerrada** | Ídem; reparto entre globales y venta por cobros. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 24 bis | T9 Devoluciones | B | Devolución que queda en 0.00: se registra sin egreso y se lista (excepción diferida a BR-FIS-003, pendiente del contador) |
| 22 | T10 Cancelación | **C → cerrada** | Plazos legales de la cancelación y del motivo 04. **Cerrada por las respuestas del 30-dic** (DEC-360) |
| 23 | T10 Cancelación | A | Primero se cancelan las notas, después se sustituye la factura; el sistema lo impone |
| 24 | T11 Redondeo | B | Método de DEC-142 y Guía de llenado; validación en la certificación |
| 25 | T11 Redondeo | B | Tolerancia de $0.01 por comprobante (decisión de Ortega, DEC-245); B5 del contador sigue abierta |
| 26 | T11 Redondeo | B | Mayor residuo (en empate, la tasa menor); egreso a seis decimales |
| 27 | T12 Certificado | A | Uno por empresa, cargado por el dueño en el panel del proveedor; avisos 60, 30, 15 y 7 días |
| 28 | T12 Proveedor | A | CFDI Express (DEC-189), aceptado por el contador (B1), solo demostración (DEC-295) |
| 29 | T12 Certificación | A | Lista ampliada de casos; el contador verifica la primera factura real |
| 35 | T12 Certificado | A | El proveedor guarda el certificado y sella: aceptado por el contador (B2) |

**Conteo:** 44 preguntas. **A: 20** · **B: 14** · **C: 10**. Bloqueaban la construcción **11** (8, 9, 18, 30, 37, 38, 39, 40, 40A, 40B y 41); **ahora bloquean 6** (37, 38, 39, 40A, 40B y 41), todas por DEC-355 (7), que pide la validación del contador antes de programar. La 8 y la 18 quedan resueltas y la 40 queda cubierta por 40A/40B; la 9 y la 30 se construyen con salvaguarda.

**Contradicciones encontradas con lo aprobado (pasadas a C, no aplicadas):** responder aquí las preguntas 37, 38, 39, 40A, 40B y 41 contradiría DEC-355 (7) («Validación del contador antes de programar») y DEC-358 («el contador la confirma»); por eso siguen en el cuestionario aunque Ortega ya aprobó sus propuestas. En la 30, sumar varios abonos de una venta es «propuesta del coordinador, pendiente del contador, no se programa» (DEC-354 (3 bis)): la respuesta de abajo **no** la programa y usa la elección humana.

**Actualización DEC-360 (2026-12-30):** las diez preguntas de clase C (6, 9, 22, 31, 37, 38, 39, 41, 40A y 40B) quedan **cerradas por las respuestas del 30-dic** del contador; no queda ninguna pregunta para el contador y no se le envía nada. La respuesta B de la 20 queda **sustituida** en la relación fija 01 y en la espera del egreso de `PPD` (DEC-360 (4)); la de la 36, en el bloqueo de los pagos anteriores (DEC-360 (6)).

**Validaciones diferidas** (clase B): no son preguntas nuevas. ~~Se revisan con el contador en la corrida de certificación~~ **Cerradas por DEC-360 (d):** se comprueban en la corrida de certificación con sus casos CP-FIS (pregunta 29) y se marcan en la ficha de encendido; no son tareas del contador.

---

## 2. Respuestas

### T1. Emisor, régimen y alcance

#### 1. Régimen fiscal y tipo de persona del emisor · **A**
**Pregunta original:** el régimen y el RFC del emisor van en cada factura, y el catálogo del SAT limita qué usos y regímenes son compatibles entre emisor y receptor. Si el negocio tuviera dos regímenes, habría que decidir cuál se usa en cada factura.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** un solo régimen y un solo RFC emisor por empresa (`fis_emisor`, una fila por empresa). El régimen es el confirmado por el contador en DEC-353 (0): persona física con actividades empresariales y profesionales, por flujo de efectivo. El dato real se captura en el servidor del negocio desde la constancia (D1), nunca en el repositorio.
- **Ejemplo:** todas las facturas de la empresa llevan el régimen de la constancia como emisor; una venta a crédito con otro régimen configurado responde `fis.documento.credito_no_habilitado` (DEC-353 (5)).
- **Por qué es prudente:** es lo que el contador ya confirmó; con un solo régimen no hay regla de elección por venta que pueda equivocarse.
- **Alternativa descartada:** varios regímenes por empresa con regla por venta: nadie la pidió y no está construida.
- **Cómo se revierte:** si apareciera un segundo régimen, se abre una ficha para la regla de elección; mientras tanto el sistema solo factura con el configurado.
- **Qué cambia:** nada en código. SPEC-FIS-001 registra la respuesta.

#### 2. Alcance de la primera entrega · **B**
**Pregunta original:** la primera entrega solo cubre ventas en pesos mexicanos, sin retenciones, sin impuestos locales, sin comercio exterior y sin carta porte.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla** (sin código nuevo: el armado de hoy no tiene moneda distinta ni retenciones; IT-1365 solo agrega el motivo visible en la lista): E1 emite solo en `MXN`, sin retenciones, sin impuestos locales, sin complemento de comercio exterior ni carta porte. Una operación que necesite cualquiera de ellos **no se factura con el sistema**: el armado la rechaza con el motivo y la venta aparece en «ventas sin comprobante» para que el responsable la atienda fuera del sistema. El sistema nunca la timbra a medias ni sin el dato.
- **Ejemplo:** una venta que el cliente pide con retención no se arma; se lista con «Esta operación necesita un dato fiscal que el sistema todavía no maneja.»
- **Por qué es prudente:** el sistema no supone que la operación no lo necesita: si lo necesita, se detiene.
- **Alternativa descartada:** construir ahora monedas o retenciones sin un caso real: más alcance sin especificación.
- **Cómo se revierte:** si el contador o el negocio detectan un caso, se agrega una especificación y entra antes del encendido.
- **Qué cambia:** SPEC-FIS-001 deja el alcance como respuesta y pide revisar retenciones antes de facturar servicios del taller (E2), sin suponer que aplican.
- **Validación diferida:** que el negocio no opere nada de lo anterior. No bloquea la construcción; bloquea solo el encendido productivo (se confirma en la certificación).

#### 3. Lugar de expedición por sucursal · **A**
**Pregunta original:** el sistema pone como lugar de expedición el código postal de la sucursal que vende, no el de la matriz (Guía de llenado del CFDI, pregunta 17).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** `LugarExpedicion` = código postal de la sucursal de la sesión (`PUT /fis/sucursal`); la fecha se arma en la zona horaria de esa sucursal (`ReglasDeRecuperacion.FechaLocal`, `Fiscal.Aplicacion/Cola/ReglasDeRecuperacion.cs:27`). Sin código postal la sucursal no factura (`GET /fis/preparacion` lo dice).
- **Ejemplo:** venta en una sucursal con código postal 00001 lleva 00001 aunque la matriz esté en 00002.
- **Por qué es prudente:** es el criterio de la guía que el repositorio ya cita; no es opinable.
- **Alternativa descartada:** el código postal de la matriz.
- **Cómo se revierte:** cambiar el origen del dato es un cambio pequeño en el armado.
- **Qué cambia:** nada en código. El dato lo da el negocio (D5).

### T2. Datos del receptor

#### 4. Datos que se piden al cliente que solicita factura · **A**
**Pregunta original:** el sistema valida el formato del RFC, que régimen, código postal y uso existan y estén vigentes, y que el uso sea compatible con el régimen y el tipo de persona. Guarda el nombre como viene en la constancia, en mayúsculas, sin agregar ni quitar el régimen de capital.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** se piden cinco datos: RFC, nombre, régimen fiscal, código postal y uso del CFDI. Se validan contra el catálogo cargado (`fis_catalogo_valor`) y su compatibilidad; el nombre se guarda tal como la constancia, en mayúsculas. Al capturarlos se muestra el aviso de privacidad y se registra la aceptación (B14 del 6-dic).
- **Ejemplo:** constancia «REFACCIONES DEL NORTE» (persona moral) → se guarda exactamente eso.
- **Por qué es prudente:** son los datos del receptor que exige el estándar; lo que no se puede validar en local (que coincidan con el SAT) lo dice el proveedor al timbrar y la factura no sale.
- **Alternativa descartada:** pedir menos datos o autocompletar el régimen de capital: el proveedor rechazaría la factura.
- **Cómo se revierte:** un campo de más o de menos es un cambio de pantalla y de validación.
- **Qué cambia:** nada en código; SPEC-FIS-001 la registra como respondida.

#### 5. Facturar a alguien distinto del cliente de la venta, y a extranjeros · **A**
**Pregunta original:** evita facturar a terceros por error. El RFC genérico del público en general y el de extranjeros se reconocen como genéricos (RMF, regla 2.7.1.23).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** solo se factura al cliente de la venta; si la venta es de público en general, se puede facturar a quien la pida con sus datos. En venta a nombre de un cliente, 422 `fis.receptor.no_es_el_cliente` (ya construido, `Fiscal/LEEME.md:107`). La clasificación por lo que pide el comprador sigue DEC-353 (1). Extranjeros con RFC genérico: fuera de E1. Hoy `XEXX010101000` se acepta como genérico (`Emisor.cs:13`); el rechazo de una factura a extranjero **se construirá en IT-1365**.
- **Ejemplo:** venta registrada al cliente A; el cliente B pide la factura → se rechaza. Venta a «público en general» → B la puede pedir.
- **Por qué es prudente:** es una política de control, no un criterio fiscal: impide facturar a quien no compró.
- **Alternativa descartada:** permitir siempre cambiar el receptor.
- **Cómo se revierte:** relajar la regla es quitar una validación; agregar extranjeros es una especificación.
- **Qué cambia:** nada en código.

#### 34. Identificadores fiscales genéricos · **A**
**Pregunta original:** varias fichas de cliente pueden compartir un RFC genérico; cualquier otro RFC repetido se trata como duplicado.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** genéricos solo `XAXX010101000` y `XEXX010101000`, como ya está en `Fiscal/Fiscal.Aplicacion/Emisor.cs:13`. Cualquier otro RFC repetido es duplicado.
- **Ejemplo:** dos clientes con `XAXX010101000` conviven; dos con el mismo RFC inventado, no.
- **Por qué es prudente:** son valores públicos del SAT (aceptado el 6-dic, B8).
- **Alternativa descartada:** lista abierta de genéricos.
- **Cómo se revierte:** se agrega un valor a la lista.
- **Qué cambia:** nada.

### T3. Impuestos y claves

#### 7. Claves de producto y de unidad · **B**
**Pregunta original:** cada concepto necesita clave de producto o servicio y clave de unidad. El sistema no usa clave genérica de respaldo: una clave equivocada obliga a reexpedir (Guía de llenado, pregunta 12).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** clave por categoría y, por producto, solo en las excepciones (`PUT /fis/claves-concepto`). Sin clave de producto, de unidad o tasa, el timbrado de ese concepto se bloquea con un mensaje que nombra el producto y lo que falta; la venta no se bloquea (DEC-245, B12 y B13). `GET /fis/claves-concepto/faltantes` lista lo pendiente. Las llena el negocio (D4); nadie del equipo las inventa.
- **Ejemplo:** 12 categorías y unas 8,000 piezas: 12 claves por categoría y 5 claves propias para piezas que no encajan.
- **Por qué es prudente:** no hay clave de respaldo que pueda salir mal; lo que falta se ve en una lista.
- **Alternativa descartada:** clave por producto desde el inicio (mucho más trabajo) o una clave genérica (obliga a reexpedir).
- **Cómo se revierte:** se pueden poner claves por producto en cualquier momento; la excepción gana a la categoría.
- **Qué cambia:** nada en código.
- **Validación diferida:** que la tabla D4 sea correcta. No bloquea la construcción; bloquea solo el encendido productivo.

#### 8. Piezas que el negocio importa por sí mismo · **A**
**Pregunta original:** en ventas de primera mano de mercancía importada, la factura lleva número y fecha del documento aduanero (CFF, art. 29-A, fracción VIII).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** fuera de E1. El negocio contestó el 2026-12-03 que no importa (DEC-168; SPEC-FIS-001 F20). El inventario no guarda pedimentos.
- **Ejemplo:** ninguna factura lleva número de pedimento.
- **Por qué es prudente:** es un dato del negocio ya dado.
- **Alternativa descartada:** guardar pedimento por lote sin un caso.
- **Cómo se revierte:** si aparece un caso, especificación de INV y FIS antes del encendido.
- **Qué cambia:** nada. Deja de bloquear la construcción.

### T4. Formas de pago y cobro

#### 10. Venta de contado que se factura antes de cobrarse · **A**
**Pregunta original:** facturar sin cobro implicaría método `PPD` y la obligación de emitir complemento de pago por cada cobro.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** primero se cobra y después se factura. Una venta de contado no cobrada completa no se factura (SPEC-FIS-001 F4: «Se impide»). La venta a crédito nominativa sigue DEC-353 (2), con `fis.facturar_credito` apagado por omisión.
- **Ejemplo:** el cliente aparta una pieza de 580.00 y paga mañana: la factura se emite mañana, al cobrar.
- **Por qué es prudente:** no crea obligaciones de complemento para el contado.
- **Alternativa descartada:** facturar antes de cobrar (`PPD` con complementos para el contado).
- **Cómo se revierte:** se especifica junto con el complemento de pago, si el negocio lo pide.
- **Qué cambia:** nada.

### T5. Factura individual

#### 11. Mostrar el descuento en la factura · **B**
**Pregunta original:** el ticket muestra el descuento; la factura puede mostrarlo o presentar solo el precio final.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** decisión de Ortega en DEC-245 sobre B4: el comprobante lleva el **precio neto por concepto**, sin `cartDiscount`; el ticket muestra el descuento. La propuesta anterior del cuestionario («mostrar el descuento») y F18 de SPEC-FIS-001 quedan sustituidas.
- **Respuesta contraria del contador, registrada:** el 6-dic (B4, `docs/propuestas/fis/respuestas-contador.md:12`) el contador respondió que **el descuento debe reflejarse en el CFDI** (en `cartDiscount`, prorrateado); quedó «abierta y en conflicto» con DF-02, y Ortega dejó vigente el precio neto mientras se confirma con él.
- **Ejemplo:** pieza de lista 200.00 con 10 %: concepto de 180.00, impuesto 28.80, total 208.80; el ticket muestra 200.00 − 20.00.
- **Por qué es prudente:** es lo que Ortega dejó vigente mientras B4 sigue abierta; simplifica el cuadre de centavos y el total cobrado es el mismo en ambos casos.
- **Alternativa descartada:** mostrar el descuento en el CFDI.
- **Cómo se revierte:** cambio de presentación y del cuadre (preguntas 24 y 25), en una ficha.
- **Qué cambia:** SPEC-FIS-001 F18 pasa a «Decidida por Ortega (DEC-245); B4 del contador abierta».
- **Validación diferida:** B4 del contador sigue abierta. No bloquea la construcción; bloquea solo el encendido productivo. Si el contador mantiene B4, se cambia la presentación y el cuadre (preguntas 24 y 25).

#### 12. Línea con 100 % de descuento · **B**
**Pregunta original:** el estándar exige base mayor que cero en el traslado; una pieza regalada tendría base cero.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** se conserva lo construido: la **factura individual** de una venta con una línea de importe cero no se arma (`fis.documento.linea_en_cero`, `Pruebas/Unitarias/Fiscal/CuadreDeCentavosPruebas.cs:150`); la venta no se bloquea y aparece en «ventas sin comprobante» con ese motivo. No se omite la línea en automático.
- **Ejemplo:** pieza de 100.00 más una regalada: el cliente que pide factura recibe el mensaje «Esta venta tiene una pieza sin importe; la factura la atiende el responsable.»
- **Por qué es prudente:** el sistema no decide cómo se presenta un regalo.
- **Alternativa descartada:** omitir la línea en silencio (es una interpretación fiscal).
- **Cómo se revierte:** si el contador acepta omitirla, un parámetro de empresa `fis.linea_cero_omitir` (por omisión `false`) lo activa sin tocar el resto.
- **Qué cambia:** SPEC-FIS-001 agrega el parámetro, apagado.
- **Validación diferida:** cómo se presenta la línea. No bloquea la construcción; bloquea solo la factura individual de esas ventas.

#### 13. Plazos de envío y nueva fecha por corte largo · **B**
**Pregunta original:** la factura individual se remite a certificar dentro de las 24 horas siguientes (RCFF, art. 39); el proveedor rechaza un comprobante con más de 72 horas o con fecha futura (RMF, regla 2.7.2.9).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** aviso cuando un comprobante lleva más de `fis.alerta_cola_horas` = **12** horas sin timbrar (`Cola/AvisosDeCola.cs:24`); a las **70** horas de su fecha se vuelve a armar con fecha y sello nuevos **solo si consta que no se timbró** (todos los envíos sin salir, o dos búsquedas «no existe» con 10 minutos entre ellas; `Cola/ReglasDeRecuperacion.cs:3-14`). Si no consta, la cola lo marca «requiere atención» y decide una persona.
- **Ejemplo:** armada el lunes 09:00; el internet regresa el jueves 10:30: se rearma con la fecha del jueves.
- **Por qué es prudente:** nunca timbra dos veces; el rearmado es la única forma técnica de timbrar pasado el límite del proveedor.
- **Alternativa descartada:** rearmar sin comprobar el estado (riesgo de doble timbrado).
- **Cómo se revierte:** si el contador no acepta rearmar, el rearmado pasa a decisión humana en la cola (sin cambiar lo demás).
- **Qué cambia:** nada en código.
- **Validación diferida:** que la nueva fecha sea admisible. No bloquea la construcción; bloquea solo el encendido productivo.

#### 14. Entrega de la factura al cliente · **A**
**Pregunta original:** el PDF lleva el contenido mínimo que citan la RMF (regla 2.7.1.7) y el CFF (art. 29-A); la regla 2.7.1.33 admite correo, dispositivo portátil o página de descarga, previo acuerdo con el cliente.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** E1 con descarga de XML y PDF e impresión en mostrador; el correo, en una etapa posterior, cuando el negocio dé una cuenta propia (SPEC-FIS-001 F17).
- **Ejemplo:** el cliente pide su factura en mostrador: se imprime o se descarga en la PC.
- **Por qué es prudente:** decisión de producto; no requiere cuenta de correo ni datos del negocio.
- **Alternativa descartada:** correo desde el inicio.
- **Cómo se revierte:** se adelanta la iteración de correo.
- **Qué cambia:** nada.

#### 32. Representación impresa solo con claves · **A**
**Pregunta original:** el PDF muestra las claves del SAT (régimen, uso, forma, unidad) sin su descripción.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** el PDF muestra **clave y descripción** del catálogo vigente cargado (`fis_catalogo_valor`) para régimen, uso, forma y método de pago, unidad y objeto de impuesto.
- **Ejemplo:** «Régimen: 601 — (descripción del catálogo)».
- **Por qué es prudente:** agregar la descripción no quita nada de lo que ya lleva; evita preguntar si la clave sola basta.
- **Alternativa descartada:** solo claves (dejaba la pregunta abierta).
- **Cómo se revierte:** quitar las descripciones es un cambio de plantilla.
- **Qué cambia:** la plantilla del PDF (ficha IT-1365).

#### 33. Ventas hechas a mano mientras el servidor está caído · **B**
**Pregunta original:** el sistema no admite fecha anterior: la venta capturada al volver queda con la fecha y hora de la captura, y la factura se arma desde ella.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** no hay fecha anterior. La venta se captura al volver, con un campo de referencia a la nota de papel en las observaciones, y se factura desde la captura. La nota en papel se conserva. Si la captura cae en un mes distinto al de la nota, el sistema avisa al capturar: «Esta venta se registra en el mes de hoy.»
- **Ejemplo:** nota del 31 de marzo a las 18:00 capturada el 1 de abril: entra a abril, con aviso.
- **Por qué es prudente:** no inventa fechas ni crea un modo de contingencia sin especificación (el modo emergencia espera ADR-015, DEC-093).
- **Alternativa descartada:** permitir fecha anterior.
- **Cómo se revierte:** si el desfase no es admisible, se especifica la captura de contingencia con ADR-015.
- **Qué cambia:** SPEC-POS-001 y SPEC-VEN-001 registran el aviso de cambio de mes (ficha IT-1365).
- **Validación diferida:** que el desfase sea admisible. No bloquea la construcción; bloquea solo el encendido productivo.

### T6. Factura global

#### 15. Periodicidad y manera de emitirla · **B**
**Pregunta original:** la global puede ser diaria, semanal o mensual (RMF, regla 2.7.1.21) y se remite dentro de las 24 horas siguientes al cierre del periodo. Sin periodicidad el sistema no emite global.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** `fis.global_periodicidad` = **`mensual`** al instalar (DEC-245, B7; la mensual es la que recomendó el contador el 6-dic) y `fis.global_automatica` = `false`: el sistema propone la global al cierre del mes y una persona la confirma. Una venta que queda sin amparar después de emitida la global se **lista** y no entra sola al periodo siguiente.
- **Ejemplo:** el 1 de abril el sistema propone la global de marzo; el responsable la emite. Una factura individual de marzo rechazada el 3 de abril aparece en la lista «ventas sin amparar del periodo cerrado».
- **Por qué es prudente:** con mensual no hay semanas que crucen de mes; con confirmación humana nada se emite solo.
- **Alternativa descartada:** diaria o automática.
- **Cómo se revierte:** el parámetro se cambia sin tocar código.
- **Qué cambia:** el valor inicial se fija en la instalación; SPEC-FIS-001 F5 queda respondida.
- **Validación diferida:** el tratamiento de la venta tardía. No bloquea la construcción; bloquea solo el amparo de esas ventas.

#### 16. Datos fijos de la global y partirla en varias · **A**
**Pregunta original:** el sistema usa los valores fijos de la guía de la global: receptor `XAXX010101000`, nombre `PUBLICO EN GENERAL`, código postal igual al de expedición, régimen 616, uso `S01`, tipo ingreso, método `PUE`, exportación `01`; clave `01010101`, unidad `ACT`, descripción `Venta`, cantidad 1 e identificación con el folio de la venta.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** (1) los valores fijos de la guía, en un solo lugar (`Fiscal.Dominio/Armado/ValoresDeLaGlobal.cs`). (2) **Un concepto por tasa y por abono** (DEC-245 B6 y SPEC-FIS-004), como resolvió Ortega. (3) La global se parte solo al pasar `fis.global_maximo_documentos` = 1000, en orden cronológico, y la forma de pago se calcula **por parte** (DEC-354 (3)).
- **Ejemplo:** tres ventas de 116.00, 232.00 y 58.00: un concepto por venta y tasa; total 406.00; forma la del comprobante de 232.00.
- **Por qué es prudente:** son valores de la guía; el concepto por tasa lo decidió Ortega (DEC-245 sobre B6) y la pregunta P-6 al proveedor sigue abierta (`docs/propuestas/fis/respuestas-contador.md:27`), así que se valida en la certificación.
- **Alternativa descartada:** un concepto por venta sin separar tasas.
- **Cómo se revierte:** los valores viven en un solo archivo; el tope se ajusta por parámetro cuando el proveedor confirme el suyo.
- **Qué cambia:** nada en código.

#### 30. Forma de pago de la global con empate o sin pagos · **B**
**Pregunta original:** si los dos comprobantes mayores empatan o no se conocen los pagos, hoy ese periodo no se puede emitir.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** DEC-354 tal como está (forma del comprobante mayor; empate → elige el responsable con `fis.global.elegir_forma_pago`; sin cobros no hay global, 422 `fis.global.sin_cobros`). Con la global partida, la regla se aplica **por parte**. Si una venta a crédito tiene **varios abonos en el periodo con formas distintas**, **no** se suman (eso no se programa, DEC-354 (3 bis)): si ese comprobante resulta el de mayor importe, la global queda «pendiente de elegir forma» y el responsable elige **una de las formas efectivamente usadas** en esos abonos, con bitácora.
- **Ejemplo:** dos comprobantes de 580.00, uno en efectivo y otro por transferencia → el responsable elige `01` o `03`.
- **Por qué es prudente:** nunca hay desempate silencioso ni se usa `99`.
- **Alternativa descartada:** sumar los abonos por clave sin la validación del contador.
- **Cómo se revierte:** si el contador acepta la suma, se programa como DEC-354 (3 bis) ya describe.
- **Qué cambia:** SPEC-FIS-004 §6.4 agrega el caso de varios abonos como empate (CP-FIS-522).
- **Validación diferida:** la medición por clave, el cálculo por parte y la suma de abonos. No bloquea la construcción; bloquea solo el encendido productivo.

### T7. Ventas a crédito y complemento de pago

#### 18. ¿Entra el complemento de pago en la primera entrega? · **A**
**Pregunta original:** la venta a crédito se factura con método `PPD` y forma `99`, y después se emite un complemento por cada pago, a más tardar el día 5 del mes siguiente.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** sí, como iteración propia (IT-1363, «No lanzar» hasta su especificación): `fis.complemento_agrupacion = por_abono`, sin sustitución de un `P` emitido (DEC-356 (1), criterio validado por el contador según Ortega). El sistema avisa sin bloquear cuando se acerca el día 5. Mientras no esté, `fis.facturar_credito` = `false` y las ventas a crédito nominativas se listan como pendientes.
- **Ejemplo:** venta a crédito de 1,160.00; abonos de 400.00 (12-mar) y 760.00 (20-abr): un `P` por abono, con aviso antes del 5-abr y del 5-may.
- **Por qué es prudente:** es lo que decidió Ortega con el criterio del contador.
- **Alternativa descartada:** el modo agrupado, que espera al contador y al proveedor.
- **Cómo se revierte:** el modo es parámetro de empresa.
- **Qué cambia:** deja de bloquear la construcción.

#### 19. Venta a crédito de un cliente sin datos fiscales · **A**
**Pregunta original:** la regla de la global (RMF, 2.7.1.21) distingue a quien acumula por devengado (monto total) de quien lo hace por flujo (solo lo cobrado).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** flujo de efectivo (DEC-353 (0) y (3)): en la global de cada periodo entran solo los importes cobrados; sin complementos en público en general; ningún importe se duplica.
- **Ejemplo:** venta a crédito de 1,160.00 a público en general; abonado 400.00 al cierre del mes → la global del mes incluye 400.00.
- **Por qué es prudente:** el régimen lo confirmó el contador.
- **Alternativa descartada:** el total al vender (devengado).
- **Cómo se revierte:** otro régimen deja el crédito sin habilitar (DEC-353 (5)).
- **Qué cambia:** nada.

### T8. Regularización

#### 17. Un cliente pide factura de una venta que ya está en la global · **A**
**Pregunta original:** el SAT describe dos caminos: cancelar la global con motivo 04 y reemitirla (Esquema de cancelación), o emitir un egreso a la global y la factura nominativa (Guía de la global, caso III).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** DEC-355: la nominativa directa se sigue impidiendo (409 `BR-FIS-002`, CP-FIS-52); la solicitud abre una regularización: cancelar la global con motivo 04, reexpedirla sin la operación, emitir la nominativa y registrar las relaciones. Primera versión: propuesta y registro manual. El egreso, solo con autorización de Ortega y del contador. Los detalles siguen en las preguntas 37 a 41, que **sí** van al contador.
- **Ejemplo:** venta del 10-mar por 580.00 en la global de marzo; el 15-abr pide factura → regularización propuesta, ejecutada por el responsable.
- **Por qué es prudente:** decisión de Ortega; nada se timbra en productivo sin la validación de 37 a 41.
- **Alternativa descartada:** el egreso como camino general.
- **Cómo se revierte:** el camino lo fija DEC-355; un cambio del contador en 37 a 41 lo ajusta.
- **Qué cambia:** nada adicional a DEC-355.

#### 36. Venta de público en general con abonos ya en globales que después pide factura nominativa · **B**
**Pregunta original:** parte de los abonos ya está en una o varias globales timbradas; no deben duplicarse importes (DEC-353).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** DEC-355 (3): se regularizan **todas** las globales afectadas sin excluir dos veces un importe. La pregunta «¿cambia si el periodo cerró o hay saldo?» no se repite aquí: la cubren la 38 (pagos anteriores y saldo) y la 39 (plazos), que siguen con el contador. Mientras tanto, 422 `fis.regularizacion.pendiente_del_contador`.
- **Ejemplo:** venta de 11,600.00 con 3,000.00 en la global de enero y 2,000.00 en la de febrero → se preparan dos regularizaciones; ninguna se autoriza hasta la 38.
- **Por qué es prudente:** no inventa el tratamiento de los pagos.
- **Alternativa descartada:** regularizar solo la última global.
- **Cómo se revierte:** sigue lo que el contador conteste en 37 y 38.
- **Qué cambia:** nada.
- **Validación diferida:** la que piden 37 y 38. No bloquea más de lo que ya bloquean esas dos.

### T9. Devoluciones, notas de crédito y egresos

#### 20. Datos de la nota de crédito por devolución · **B**
**Pregunta original:** el sistema emite un egreso por cada devolución de una venta facturada, con el receptor de la factura y relacionado con su folio fiscal, método `PUE`. Faltan el tipo de relación, el uso y la forma de pago.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla** (solo factura **nominativa**): `fis.egreso_tipo_relacion` = **`01`** (el contador lo respondió el 6-dic, B10, y DEC-245 lo aceptó); `fis.egreso_uso_cfdi` = **`G02`** (el del ejemplo de devolución del SAT que cita SPEC-FIS-001 F13); `fis.egreso_forma_pago` = **`factura`** (la misma forma de la factura). Se fijan al instalar; vacíos, no se emite egreso (`Fiscal.Contratos/DeclaracionFiscal.cs:55-61`). En E1 toda factura individual está cobrada (pregunta 10), así que el caso «factura no pagada» no se da; si llega con el crédito, el egreso de una factura `PPD` con saldo queda «en espera» (`fis.nota_credito.en_espera`, con un motivo nuevo; `EmisionDeNotasDeCredito.cs:27`) y no se emite sin la validación.
- **Ejemplo:** factura de 232.00 pagada con tarjeta; se devuelve una pieza de 58.00 y se reembolsa en efectivo → egreso de 58.00, relación 01, uso `G02`, forma la de la factura.
- **Por qué es prudente:** relación respondida por el contador; uso y forma, los del ejemplo y la regla general que el repositorio cita.
- **Alternativa descartada:** relación 03 o forma del reembolso (válidas, pero se usa una sola).
- **Cómo se revierte:** son tres parámetros de empresa.
- **Qué cambia:** valores iniciales de la instalación. Las relaciones de un egreso a una **global** no se fijan aquí: siguen en la 41.
- **Validación diferida:** uso `G02` y la factura no pagada con crédito. No bloquea la construcción; bloquea solo el encendido productivo.

#### 21. Devolución de una venta que está o estuvo en la global · **A (cubierta por 40A/40B)**
**Pregunta original:** hay dos formas de tratarla: dejar la global igual y emitir un egreso relacionado (camino 1) o emitir la global por el importe neto (camino 2).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** DEC-357: camino 2 antes de la global; camino 1 después, parcial o total; solo público en general; la venta nunca se cancela para simular una devolución. Lo que DEC-357 (9 a) llama «la misma pregunta» sigue en 40A y 40B, que van al contador.
- **Ejemplo:** global de marzo por 406.00; devolución de 116.00 antes del cierre → global de 290.00; después del cierre → global de 406.00 y egreso de 116.00.
- **Por qué es prudente:** no se responde aparte: DEC-357 (9 a) dice que la 40A es la misma pregunta 21, y 40A y 40B van al contador; sin timbrado productivo hasta su respuesta.
- **Alternativa descartada:** F6 («siempre importe completo y egreso»).
- **Cómo se revierte:** según 40A y 40B.
- **Qué cambia:** nada adicional.

#### 40. Devoluciones parciales y totales de ventas en la global · **A (cubierta por 40A/40B)**
**Pregunta original:** una devolución no es una solicitud de factura y no debe cancelar la global ni la venta.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** el principio de DEC-357 (0): la devolución es una operación comercial independiente; no cancela ni reexpide la venta ni la global. El detalle va en 40A y 40B (al contador).
- **Ejemplo:** devolución en abril de una pieza de una venta de marzo: la global de marzo no se toca.
- **Por qué es prudente:** no se responde aparte: el principio es decisión de Ortega y su validación es la de 40A y 40B, que van al contador.
- **Alternativa descartada:** cancelar la global.
- **Cómo se revierte:** no aplica sin cambiar DEC-357.
- **Qué cambia:** nada.

#### 24 bis. Devolución con importe 0.00 · **B**
**Pregunta original:** al repartir centavos, una pieza devuelta puede quedar valiendo 0.00 aunque la pieza sí regrese.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** la devolución se registra completa en VEN, INV y FIN (la pieza regresa); **no se timbra un egreso de 0.00**. El comprobante queda «sin egreso por importe cero» y aparece en la lista de pendientes fiscales para revisión. Nunca se cambia el reparto para forzar un centavo.
- **Ejemplo:** venta con piezas de 0.04 y 0.01; la última devolución queda en 0.00 → inventario +1, sin CFDI.
- **Por qué es prudente:** no emite un comprobante cuyo tratamiento no está validado y no esconde el caso.
- **Alternativa descartada:** emitir nota por 0.00 o mover centavos entre devoluciones.
- **Cómo se revierte:** si el contador pide la nota, se emite desde la lista con el mismo identificador (idempotente).
- **Qué cambia:** SPEC-FIS-001 y SPEC-VEN-003 registran el estado (CP-FIS-523). Es una **excepción diferida a BR-FIS-003** (regla dura 9: la devolución facturada genera nota de crédito), pendiente del contador; no cambia la BR.
- **Validación diferida:** si basta registrar la devolución sin comprobante. No bloquea la construcción; bloquea solo esas devoluciones.

### T10. Cancelación y sustitución

#### 23. Corregir una factura que ya tiene notas de crédito · **A**
**Pregunta original:** una factura con egresos vigentes no se cancela ni se sustituye.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** primero se cancelan las notas, en orden y a mano; después se sustituye la factura. El sistema lo impone (`fis.comprobante.con_relacionados`, `CancelarComprobante.cs:129-131`) y explica por qué. Quién cancela y hasta qué importe, según la matriz de `permisos.md` (SPEC-FIS-001 F14).
- **Ejemplo:** factura de 1,160.00 con dos notas de 116.00: se cancelan las dos y luego se sustituye.
- **Por qué es prudente:** es lo que exige el SAT para comprobantes con relacionados y ya está construido.
- **Alternativa descartada:** cancelar en cascada automática.
- **Cómo se revierte:** otro procedimiento se adapta en el flujo de cancelación.
- **Qué cambia:** nada.

### T11. Redondeo y centavos

#### 24. Método de cálculo y redondeo · **B**
**Pregunta original:** la venta se calcula con todos los decimales; solo el total que se cobra se lleva a centavos, mitad hacia arriba (DEC-142). En el comprobante, los conceptos llevan seis decimales y los totales se redondean una sola vez al final (Guía de llenado, preguntas 37 a 41).
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** el método descrito, ya construido; el reparto de abonos entre conceptos y tasas sigue el mismo criterio (SPEC-FIS-004 §6.3, truncado y mayor residuo). Antes de timbrar se usa la vista previa del proveedor (B5 del 6-dic) y el total del proveedor no puede diferir más de la tolerancia de la 25.
- **Ejemplo:** 3 piezas de 4.015: base 12.045, impuesto 1.9272, total 13.9722 → se cobra 13.97.
- **Por qué es prudente:** es el criterio de la guía; el proveedor confirma (B5) que redondea igual.
- **Alternativa descartada:** redondear cada pieza (13.98).
- **Cómo se revierte:** cambio mayor (cálculo de ventas), solo si el contador lo rechaza.
- **Qué cambia:** nada.
- **Validación diferida:** DEC-142 y DEC-353 (9) piden la validación antes de timbrar en productivo: se hace en la certificación. No bloquea la construcción.

#### 25. Tolerancia de centavos entre el ticket y el comprobante · **B**
**Pregunta original:** la venta redondea una vez el total; el comprobante redondea por separado subtotal, descuento y cada tasa. El total del comprobante siempre es el de la venta: si no coincide, se mueve una fracción de centavo en un solo concepto.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** decisión de Ortega en DEC-245: **$0.01 por comprobante**. `fis.tolerancia_centavos` = 1 (ya es el valor por omisión) y `fis.ajuste_centavos_maximo` = **0.01** (antes recomendado 0.02 por DEC-166, que queda como antecedente). Lo que necesite más de 0.01 no se ajusta: 422 `BR-CAT-006`, la venta queda en «ventas sin comprobante» con ese motivo y nunca se cambia el total.
- **Ejemplo:** ticket 35.85, comprobante sin ajuste 35.84 → se mueve 0.002501 en una línea con descuento y queda 35.85.
- **Por qué es prudente:** es el valor que fijó Ortega (el contador dijo en B5 que la tolerancia la define él, y no dio número: `docs/propuestas/fis/respuestas-contador.md:13`); el exceso se detiene, no se timbra.
- **Consecuencia medida:** la simulación de SPEC-FIS-001 movió una línea hasta 0.0169: con 0.01, esos casos no se facturan en automático. Se cuentan en la certificación; si no son raros, Ortega decide separar el tope de la línea del de la diferencia (no es pregunta nueva al contador).
- **Alternativa descartada:** 0.02 (DEC-166).
- **Cómo se revierte:** son parámetros de empresa.
- **Qué cambia:** valor inicial de `fis.ajuste_centavos_maximo` en SPEC-FIS-001 §5.
- **Validación diferida:** B5 del contador sigue abierta. No bloquea la construcción; bloquea solo el encendido productivo.

#### 26. Reparto de centavos en la global y en las notas de crédito · **B**
**Pregunta original:** en la global, cada venta es un concepto con los importes a centavos del documento; con varias tasas, los centavos se reparten por el mayor residuo. En el egreso se parte del importe devuelto de cada línea, a centavos, y se separan base e impuesto a seis decimales.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** global: mayor residuo, en empate la tasa menor primero. Egreso: importe devuelto por línea a centavos; base e impuesto a seis decimales; si el total no da, el ajuste de la 25. Un solo lugar del código; las pruebas comprueban que la suma de conceptos sea la de los tickets.
- **Ejemplo:** impuestos 10.404444 (16 %) y 3.205555 (8 %), suma 13.61 → 10.40 y 3.21. Egreso de 33.33 al 16 %: base 28.73, impuesto 4.60.
- **Por qué es prudente:** determinista y auditable; el total siempre cuadra.
- **Alternativa descartada:** reparto proporcional sin regla de empate.
- **Cómo se revierte:** se cambia en un solo lugar.
- **Qué cambia:** nada.
- **Validación diferida:** en la certificación. No bloquea la construcción.

### T12. Certificado, proveedor y certificación

#### 27. Custodia y alcance del certificado de sello digital · **A**
**Pregunta original:** el certificado (`.cer`, `.key` y contraseña) es del emisor y firma las facturas; puede ser uno por empresa o uno por sucursal (CFF, art. 29, fracción II); debe ser de sello digital, no la e.firma, y vigente.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** uno por empresa, cargado por el dueño en el panel del proveedor (ya hecho, DEC-245); ningún agente lo recibe ni lo ve. Avisos de vencimiento a 60 (`fis.certificado_alerta_dias`), 30, 15 y 7 días.
- **Ejemplo:** el dueño lo carga en persona; a 30 días del vencimiento el sistema avisa.
- **Por qué es prudente:** es lo que ya ocurrió; uno por empresa simplifica la custodia.
- **Alternativa descartada:** uno por sucursal (no construido).
- **Cómo se revierte:** se especifica por sucursal si se pide.
- **Qué cambia:** nada.

#### 28. Opinión sobre el proveedor de certificación · **A**
**Pregunta original:** el proveedor define el adaptador de timbrado; contrata el negocio.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** CFDI Express (DEC-189), aceptado por el contador el 6-dic (B1), **solo en modo de demostración** (DEC-295). El cambio de proveedor cambia solo el adaptador.
- **Ejemplo:** las pruebas corren contra el proveedor simulado y su ambiente de demostración.
- **Por qué es prudente:** ya respondida; no recomendamos otro.
- **Alternativa descartada:** abrir otra evaluación sin motivo.
- **Cómo se revierte:** nuevo adaptador (SPEC-FIS-002).
- **Qué cambia:** nada.

#### 29. Casos de certificación en el ambiente de pruebas · **A**
**Pregunta original:** antes de liberar, se corre en el ambiente de pruebas del proveedor un conjunto de casos que usted define. Sin ellos no se enciende.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** la lista ampliada (DEC-354/355), que contiene los tres casos que pidió el contador el 6-dic (B3): factura con descuento, con dos tasas, global, egreso, sustitución, cancelación con aceptación, rechazo y silencio, global con empate, global sin cobros, crédito con complemento, regularización 04 y devoluciones después de la global; más las **validaciones diferidas** de este documento. La primera factura real la verifica el contador. Sin orden escrita de Ortega no hay timbrado productivo.
- **Ejemplo:** la corrida se programa con el contador; cada caso queda como prueba fija.
- **Por qué es prudente:** cubre lo que pidió el contador y más.
- **Alternativa descartada:** solo los tres casos de B3.
- **Cómo se revierte:** el contador puede agregar casos.
- **Qué cambia:** la ficha de certificación toma esta lista.

#### 35. Certificado en poder del proveedor de timbrado · **A**
**Pregunta original:** el proveedor elegido no es PAC: recibe los datos, sella él con el certificado del emisor que se le carga y timbra con un PAC autorizado.
**Respuesta concreta** (autorizada por Ortega el 2026-12-30; revisable por el contador antes del timbrado productivo):
- **Regla:** aceptado por el contador el 6-dic (B2): el proveedor guarda el certificado y sella. El sistema no guarda la llave.
- **Ejemplo:** el dueño cargó `.cer`, `.key` y contraseña en el servicio del proveedor.
- **Por qué es prudente:** ya respondida.
- **Alternativa descartada:** sellar en el servidor del negocio.
- **Cómo se revierte:** otra modalidad u otro proveedor (SPEC-FIS-002).
- **Qué cambia:** nada.

---

## 3. Cambios que esto impone a especificaciones y fichas

Se aplican en el PR de **DEC-359** (sin tocar código ni habilitar el timbrado productivo):

| Archivo | Cambio |
|---|---|
| `EXP/00-governance/registro-decisiones.md` | DEC-359 con la lista de respuestas A y B |
| `EXP/08-specifications/administracion/SPEC-FIS-001-facturacion.md` | «Enmienda DEC-359»: F4, F5, F11, F13, F14, F15, F16, F17, F18, F19 y F20 respondidas; valores iniciales de instalación; `fis.ajuste_centavos_maximo` = 0.01; parámetro nuevo `fis.linea_cero_omitir`; estado «sin egreso por importe cero»; PDF con descripciones; alcance de E1; casos CP-FIS-522 a 526 |
| `.../SPEC-FIS-004-global-por-cobros.md` | Nota: varios abonos con formas distintas se tratan como empate (pregunta 30) |
| `.../ventas/SPEC-VEN-003-cancelaciones-devoluciones-anticipos.md` | Nota: devolución con egreso de 0.00 (pregunta 24 bis) |
| `.../pos/SPEC-POS-001-turno-cobro-corte.md` y `.../ventas/SPEC-VEN-001-venta-mostrador.md` | Nota: aviso de cambio de mes en la captura tardía (pregunta 33) |
| `docs/iteraciones/IT-1365.md` (nueva) | Valores iniciales, PDF con descripciones, empate por varios abonos, egreso de 0.00 y aviso de cambio de mes; «No lanzar» en lo que toca la global por cobros hasta IT-1358 |

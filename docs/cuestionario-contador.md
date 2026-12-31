# Cuestionario para el contador: facturación electrónica (CFDI 4.0)

> Versión reducida para enviar: `docs/cuestionario-contador-por-temas.md` (solo las 10 preguntas que requieren al contador); las demás las respondió el coordinador en `docs/cuestionario-respuestas-del-coordinador.md` (autorización de Ortega del 2026-12-30).

Preparado por el dueño del producto. Origen: especificación de facturación (SPEC-FIS-001, §6.1) y registro de decisiones. Ningún dato del negocio ni del cliente forma parte de este documento; todos los números son inventados.

## 1. Introducción

El sistema que se construye emite facturas CFDI 4.0 desde el mostrador: una factura por venta, la factura global del público en general, notas de crédito por devolución, cancelaciones y sustituciones. El sistema **no decide criterios fiscales**: aplica lo que usted confirme y, mientras no haya respuesta expresa, no emite nada dudoso. Se le pide validar la aplicación al caso de las reglas que citamos (las fuentes están indicadas; el sistema las consultó el 3 de diciembre de 2026 y se vuelven a revisar al construir), llenar tablas de claves y definir los puntos que la normativa deja a criterio. Sus respuestas se usan para construir y, después, para encender la facturación en producción. Cada pregunta trae: por qué importa, un ejemplo, lo que proponemos, qué cambia con cada respuesta y un espacio para contestar.

**Cómo leer las marcas:** **[CONSTRUCCIÓN]** la respuesta cambia lo que se programa; conviene tenerla antes. **[ENCENDIDO]** se puede construir sin ella, pero la facturación no se enciende en el negocio hasta recibirla. Quién responde: **C** contador, **N** el negocio (con su opinión), **A** ambos.

**Fuentes citadas:** Anexo 20 del CFDI 4.0 (DOF 13-01-2022); Guía de llenado del CFDI; Guía de llenado del CFDI global; Código Fiscal de la Federación (CFF, reforma de 09-04-2026); Reglamento del CFF (RCFF); Resolución Miscelánea Fiscal 2026 (RMF); Esquema y preguntas frecuentes de cancelación 2026 del SAT.

---

## 2. Preguntas

### A. Régimen y datos del emisor

**1. Régimen fiscal y tipo de persona del emisor** [ENCENDIDO] · C
- **Por qué importa:** el régimen y el RFC del emisor van en cada factura; el catálogo del SAT limita qué usos y regímenes son compatibles entre emisor y receptor.
- **Ejemplo:** el negocio es persona moral con un régimen general; todas sus facturas llevan ese régimen como emisor. Si el negocio tuviera dos regímenes, habría que decidir cuál se usa en cada factura.
- **Proponemos:** un solo régimen y un solo RFC emisor por empresa.
- **Qué cambia:** con un régimen, nada. Con más de uno, hay que definir la regla para elegirlo por venta (no está construida).
- **Respuesta:** Tipo de persona: ______ · Régimen(es): ____________ · ¿Uno solo? ☐ Sí ☐ No: __________

**2. Alcance de la primera entrega** [ENCENDIDO] · C
- **Por qué importa:** la primera entrega solo cubre ventas en pesos mexicanos, sin retenciones, sin impuestos locales, sin comercio exterior y sin carta porte. Si el negocio necesita algo de eso, hay que programarlo aparte.
- **Ejemplo:** una venta en dólares o una venta con retención de ISR no se podría facturar con el sistema.
- **Proponemos:** confirmar que el negocio no opera nada de lo anterior.
- **Qué cambia:** si usted detecta alguno, se agrega a la lista de pendientes y se decide si entra antes de encender.
- **Respuesta:** ☐ Confirmo, ninguno aplica ☐ Aplica: __________________

**3. Lugar de expedición por sucursal** [ENCENDIDO] · C
- **Por qué importa:** el sistema pone como lugar de expedición el código postal de la sucursal que vende, no el de la matriz (Guía de llenado del CFDI, pregunta 17).
- **Ejemplo:** una venta en la sucursal "Centro" con código postal 00001 lleva 00001, aunque la matriz esté en 00002.
- **Proponemos:** el código postal de cada sucursal y su zona horaria (la fecha de la factura se arma en la hora local de la sucursal).
- **Qué cambia:** si usted indica otro criterio, se cambia el dato de origen; el cambio es pequeño.
- **Respuesta:** ☐ De acuerdo ☐ Otro criterio: __________  · Códigos postales: ____________

**4. Datos que se piden al cliente que solicita factura** [ENCENDIDO] · C
- **Por qué importa:** el sistema valida el formato del RFC, que régimen, código postal y uso existan y estén vigentes en el catálogo, y que el uso sea compatible con el régimen y el tipo de persona. Guarda el nombre **como viene en la constancia, en mayúsculas, sin agregar ni quitar el régimen de capital**. Que el nombre y el código postal coincidan con los del SAT solo se sabe al timbrar.
- **Ejemplo:** constancia dice "REFACCIONES DEL NORTE" (persona moral); el sistema captura exactamente eso, no "REFACCIONES DEL NORTE SA DE CV".
- **Proponemos:** esa lista de campos (RFC, nombre, régimen, código postal, uso) y esa forma de guardar el nombre.
- **Qué cambia:** si falta un campo o el nombre debe capturarse de otra forma, se ajusta la pantalla de captura y la validación.
- **Respuesta:** ☐ De acuerdo ☐ Cambios: __________________

**5. Facturar a alguien distinto del cliente de la venta, y a extranjeros** [ENCENDIDO] · A
- **Por qué importa:** para evitar facturar a terceros por error. El RFC genérico del público en general y el de extranjeros se reconocen como genéricos (RMF, regla 2.7.1.23).
- **Ejemplo:** la venta se registró a nombre del cliente A y el cliente B pide la factura: el sistema la rechaza. Si la venta se registró como "público en general", sí se puede facturar a B con sus datos.
- **Proponemos:** solo se factura al cliente de la venta, salvo que la venta sea de "público en general". Extranjeros con RFC genérico: fuera de la primera entrega.
- **Qué cambia:** si se permite cambiar el receptor siempre, se quita la restricción pero queda riesgo de facturar a quien no compró; si hay extranjeros, se agrega un alcance.
- **Respuesta:** ☐ De acuerdo ☐ Permitir cambiar receptor ☐ Hay clientes extranjeros: __________

### B. Impuestos y claves de productos

**6. Impuestos que se venden y su tratamiento** [ENCENDIDO] · C
- **Por qué importa:** cada impuesto del sistema debe corresponder a un impuesto, un tipo de factor (tasa, cuota o exento) y una tasa del catálogo del SAT. Además, para las líneas sin impuesto hay que decir el "objeto de impuesto" (por ejemplo, no objeto o sí objeto sin desglose). Sin esa tabla no se factura.
- **Ejemplo:** una venta con tres líneas: A base 100.00 con tasa 16 % (impuesto 16.00); B base 50.00 con tasa 0 % (impuesto 0.00); C base 30.00 exenta (sin traslado). Total 196.00. El sistema necesita saber, para cada tasa, si va como tasa 16, tasa 0 o exento.
- **Proponemos:** que usted llene la tabla de correspondencias de todos los impuestos que existan en el catálogo del negocio.
- **Qué cambia:** el sistema no factura nada con un impuesto sin correspondencia; no hay valor por omisión.
- **Respuesta:** tabla de la sección 4 (Documento D2).

**7. Claves de producto y de unidad** [ENCENDIDO] · A
- **Por qué importa:** cada concepto necesita clave de producto o servicio y clave de unidad. El sistema **no usa clave genérica de respaldo**: facturar con una clave equivocada obliga a reexpedir (Guía de llenado, pregunta 12).
- **Ejemplo:** el catálogo tiene 12 categorías y unas 8,000 piezas. Se asigna una clave a cada categoría; las 5 piezas que no encajan reciben su clave propia.
- **Proponemos:** clave **por categoría**, y por producto solo en las excepciones. Usted valida; el negocio llena.
- **Qué cambia:** por producto es más exacto y mucho más trabajo; por categoría es rápido pero obliga a revisar las excepciones. Una pieza sin clave no se factura (aparece en una lista de faltantes).
- **Respuesta:** ☐ Por categoría + excepciones ☐ Por producto ☐ Otro: __________

**8. Piezas que el negocio importa por sí mismo** [CONSTRUCCIÓN] · A
- **Por qué importa:** la ley pide, en ventas de primera mano de mercancía importada, el número y la fecha del documento aduanero (CFF, art. 29-A, fracción VIII). Si aplica, el inventario tendría que guardar ese dato por lote, y eso cambia lo que se construye.
- **Ejemplo:** el negocio compra 50 piezas directamente al extranjero y las vende de una en una. Cada factura debería llevar el número y la fecha del pedimento del lote.
- **Proponemos:** dejarlo fuera de la primera entrega si el negocio solo compra a distribuidores nacionales.
- **Qué cambia:** **no** importa: nada. **Sí** importa: se amplía el inventario y se agrega un alcance; hay que decirlo antes de construir la configuración fiscal.
- **Respuesta:** ☒ No importa (contestada por el negocio el 2026-12-03; avísenos si usted sabe de algún caso) ☐ Sí importa: __________

### C. Cobro y formas de pago

**9. Clave de forma de pago para cada forma de cobro** [CONSTRUCCIÓN] · C
- **Por qué importa:** cada forma de la caja (efectivo, transferencia, tarjeta, cheque, saldo a favor, anticipo) debe corresponder a una clave del catálogo del SAT. Hoy la caja trae **una sola «tarjeta»** y el catálogo distingue débito y crédito. Separarlas es un cambio en la caja, por eso la respuesta se necesita antes de construir. Cuando hay varias formas de pago en una venta, la forma de la factura es la que cubrió la mayor parte; si dos tienen el mismo importe mayor, la elige una persona entre las empatadas (Guía de llenado, forma y método de pago).
- **Ejemplo:** venta de 1,000.00 pagada con 600.00 en efectivo y 400.00 con tarjeta: la forma es efectivo. Si fueran 500.00 y 500.00, el cajero elige.
- **Proponemos:** que usted llene la tabla (Documento D3) y que la caja separe tarjeta de débito y de crédito. Saldo a favor y anticipos también necesitan su clave.
- **Qué cambia:** con separación, se modifica la caja (poco trabajo). Sin ella, en cada factura con tarjeta habrá que preguntar cuál fue. Sin tabla no se factura.
- **Respuesta:** ☐ Separar tarjeta ☐ Una sola tarjeta con clave: ______ · Tabla: Documento D3
- **Resuelta por DEC-354, pendiente de validar por el contador** (2026-12-30, decisión de Ortega): se separan tarjeta de débito (`28`) y de crédito (`04`); efectivo `01`, transferencia `03`; las demás formas con la clave del catálogo SAT vigente. Con varias formas, el CFDI lleva la de mayor importe y, en empate, una de las efectivamente usadas; el sistema guarda el detalle de todas. Los cobros anteriores con «tarjeta» se conservan tal cual, sin convertirse a débito ni a crédito; si deciden la forma de una global, se usa la clave ya configurada o, si no es inequívoca, elige el responsable entre `04` y `28`. No se crean claves propias para saldo a favor ni anticipos. **Sigue abierto para usted:** (a) ¿qué clave corresponde al aplicar un saldo a favor? (b) ¿cómo se tratan los anticipos y cómo se refleja la forma real con que se recibieron? (c) ¿la mayor parte se mide por clave SAT?

**10. Venta de contado que se factura antes de cobrarse** [ENCENDIDO] · C
- **Por qué importa:** facturar sin cobro implicaría método de pago "PPD", y con él la obligación de emitir el complemento de pago por cada cobro (ver pregunta 18).
- **Ejemplo:** el cliente aparta una pieza de 580.00, pide su factura hoy y paga mañana.
- **Proponemos:** **primero se cobra, después se factura.** Si no está cobrada completa, el sistema no factura.
- **Qué cambia:** con la propuesta, nada más. Si usted indica que se puede facturar antes, hay que construir también los complementos.
- **Respuesta:** ☐ De acuerdo ☐ Permitir facturar sin cobrar: __________

### D. Factura individual

**11. Mostrar el descuento en la factura** [ENCENDIDO] · A
- **Por qué importa:** el ticket muestra el descuento; la factura puede mostrarlo o presentar solo el precio final. Mostrarlo complica el cuadre de centavos (preguntas 24 y 25).
- **Ejemplo:** una pieza de lista 200.00 con 10 % de descuento: subtotal 200.00, descuento 20.00, base 180.00, impuesto 28.80, total 208.80. Sin mostrar descuento: concepto de 180.00, mismo total.
- **Proponemos:** mostrar el descuento, como el ticket.
- **Qué cambia:** ocultarlo simplifica los cálculos pero el cliente ya no ve lo que se le dio.
- **Respuesta:** ☐ Mostrar ☐ Ocultar

**12. Línea con 100 % de descuento** [ENCENDIDO] · C
- **Por qué importa:** el estándar exige base mayor que cero en el traslado de impuestos. Una pieza regalada tendría base cero.
- **Ejemplo:** se vende una pieza de 100.00 más una de 50.00 con 100 % de descuento: total 116.00. La línea en cero no se puede presentar tal cual.
- **Proponemos:** que usted indique cómo se presenta. Alternativa: facturar la venta sin esa línea, lo cual no cambia el total.
- **Qué cambia:** mientras no haya respuesta, el sistema no factura ventas con esa línea.
- **Respuesta:** ☐ Omitir la línea ☐ Otra forma: __________

**13. Plazos de envío y nueva fecha por corte largo** [ENCENDIDO] · C
- **Por qué importa:** la factura individual se remite a certificar dentro de las 24 horas siguientes a la operación (RCFF, art. 39). El PAC rechaza un comprobante con fecha de más de 72 horas o futura, según el huso del código postal de expedición (RMF, regla 2.7.2.9). El sistema guarda la factura en una cola si no hay internet. Si la cola pasa de 72 horas, **se vuelve a fechar y sellar** (único caso en que cambia el documento), y solo si consta que no se timbró.
- **Ejemplo:** factura armada el lunes a las 09:00; el internet regresa el jueves a las 10:30 (73.5 horas después). Se arma otra vez con fecha y sello nuevos.
- **Proponemos:** avisar a las 12 horas de espera y volver a fechar solo después de 72 horas.
- **Qué cambia:** si no acepta volver a fechar, la factura queda para decisión de una persona.
- **Respuesta:** ☐ De acuerdo ☐ Otro criterio: __________

**14. Entrega de la factura al cliente** [ENCENDIDO] · A
- **Por qué importa:** el PDF lleva el contenido mínimo que cita la RMF (regla 2.7.1.7) y el CFF (art. 29-A). La regla 2.7.1.33 admite correo, dispositivo portátil o página de descarga, previo acuerdo con el cliente. Enviar por correo exige que el negocio dé una cuenta de correo propia.
- **Ejemplo:** el cliente pide la factura en mostrador: se imprime o se descarga el XML y el PDF en la PC.
- **Proponemos:** primera entrega con descarga e impresión; el correo, en una segunda etapa.
- **Qué cambia:** si el correo es indispensable, se adelanta; necesita la cuenta del negocio.
- **Respuesta:** ☐ Descarga e impresión ☐ Correo desde el inicio

### E. Factura global

**15. Periodicidad y manera de emitirla** [ENCENDIDO] · A
- **Por qué importa:** la factura global puede ser diaria, semanal o mensual (RMF, regla 2.7.1.21) y debe remitirse dentro de las 24 horas siguientes al cierre del periodo. Sin periodicidad definida el sistema **no emite global**. Una semana que cruza de mes no tiene tratamiento confirmado.
- **Ejemplo:** la semana del lunes 27 de abril al domingo 3 de mayo de 2026 cruza de mes. Con periodicidad mensual esto no ocurre.
- **Proponemos:** **mensual**, propuesta por el sistema y **confirmada por una persona**. Da todo el mes para pedir factura individual. Diaria reduce ese margen a un día; semanal exige definir la semana que cruza de mes (mientras no se valide, no se ofrece).
- **Qué cambia:** la periodicidad se guarda como parámetro; automática significa que el sistema la emite sola al cerrar el periodo. Una venta que queda sin cubrir después de emitida la global (por ejemplo, una factura individual rechazada el 3 de abril de una venta del 12 de marzo, con la global de marzo ya emitida) **se lista y no se mete sola en el periodo siguiente**; diga cómo desea tratarla.
- **Respuesta:** Periodicidad: ☐ Mensual ☐ Diaria ☐ Semanal · ☐ Manual ☐ Automática · Venta tardía: __________

**16. Datos fijos de la global y partirla en varias** [ENCENDIDO] · C
- **Por qué importa:** el sistema usa los valores fijos de la guía de la global: receptor `XAXX010101000`, nombre `PUBLICO EN GENERAL`, código postal igual al de expedición, régimen 616, uso `S01`, tipo ingreso, método `PUE`, exportación `01`; por cada venta, un concepto con clave `01010101`, unidad `ACT`, descripción `Venta`, cantidad 1 y como identificación el folio de la venta. La forma de pago es la de la venta de mayor importe. Si hay más de 1,000 ventas en el periodo, se parte en varias globales (el máximo se ajusta al límite del PAC).
- **Ejemplo:** tres ventas de contado del día: 116.00, 232.00 y 58.00. La global lleva tres conceptos: base total 350.00, impuesto 56.00, total 406.00; la forma de pago es la de la venta de 232.00.
- **Proponemos:** esos valores y esa partición.
- **Qué cambia:** si algún valor cambia o no se puede partir un periodo, se ajusta (los valores viven en un solo lugar).
- **Respuesta:** ☐ Confirmo valores ☐ Cambios: ________ · ¿Se puede partir un periodo? ☐ Sí ☐ No
- **Actualizada por DEC-354/DEC-355, pendiente de validar** (2026-12-30, aprobada por Ortega). Tres correcciones al texto de arriba, que se conserva:
  - la forma de pago es la del **comprobante** de mayor importe, medido por lo **cobrado** en el periodo, y no «la venta de mayor importe» (DEC-354; SPEC-FIS-004);
  - en la global por cobros hay **un concepto por abono y tasa**, no uno por venta (SPEC-FIS-004);
  - el tope de 1,000 por global depende del proveedor de timbrado y **no está confirmado**.
  - **Preguntas abiertas:**
    - (1) ¿Confirma los valores fijos (receptor genérico, régimen 616, uso `S01`, `PUE`, clave `01010101`, unidad `ACT`)?
    - (2) ¿Se puede partir un periodo, y con qué criterio?
    - (3) Si se parte, ¿la forma de pago se calcula por parte o sobre el periodo completo?
  - **Sugerencia del coordinador:** partir en orden cronológico y calcular la forma por parte, a validar con usted.
  - **Respuesta:** (1) ☐ Confirmo ☐ Cambios: ______ · (2) ☐ Sí, criterio: ______ ☐ No · (3) ☐ Por parte ☐ Periodo completo

**17. Un cliente pide factura de una venta que ya está en la global** [ENCENDIDO] · C
- **Por qué importa:** el SAT describe dos caminos: cancelar la global con motivo 04 y reemitirla (Esquema de cancelación), o emitir un egreso a la global y la factura nominativa (Guía de la global, caso III).
- **Ejemplo:** venta del 10 de marzo por 580.00, incluida en la global de marzo emitida el 1 de abril; el 15 de abril el cliente pide su factura.
- **Proponemos:** en la primera entrega **se impide y se explica**; se ajusta la periodicidad para que sea poco frecuente. Para una etapa posterior se recomienda el segundo camino (no reabre el periodo). Usted elige el camino.
- **Qué cambia:** la elección define lo que se construye después; mientras, el cliente se queda sin factura individual de esa venta.
- **Respuesta:** ☐ Cancelar y reemitir global ☐ Egreso + factura nominativa ☐ Otro: __________
- **Reordenada por DEC-355, pendiente de validar por el contador** (2026-12-30, decisión de Ortega): se sigue impidiendo la factura nominativa directa, pero la solicitud del cliente abre una **regularización controlada**. El procedimiento general es cancelar la global con motivo 04 (pregunta frecuente 10 de cancelación 2026 del SAT), reexpedirla sin esa operación, emitir la nominativa y registrar las relaciones. El egreso a la global queda como **alternativa**, solo cuando fiscalmente corresponda y con autorización de Ortega y suya. En la primera versión el sistema prepara la propuesta y el responsable la ejecuta con el proveedor o en el portal y registra el resultado. Esto sustituye la recomendación anterior de preferir el egreso. Detalle en las preguntas 37 a 41.

### F. Ventas a crédito y complemento de pago

**18. ¿Entra el complemento de pago en la primera entrega?** [CONSTRUCCIÓN] · A
- **Por qué importa:** una venta a crédito se factura con método `PPD` y forma `99`, y después hay que emitir un comprobante de complemento por cada pago, a más tardar el día 5 del mes siguiente (Guía de llenado; CFF, art. 29-A, fracción VII, inciso b; RMF, reglas 2.7.1.29 y 2.7.1.32). El sistema ya registra ventas a crédito y abonos. **No habilita `PPD` sin tener resuelto quién emite los complementos**, porque cada abono crearía una obligación que el sistema no cumpliría.
- **Ejemplo:** venta a crédito de 1,160.00 (base 1,000.00, impuesto 160.00). Abono de 400.00 el 12 de marzo y de 760.00 el 20 de abril: complementos a más tardar el 5 de abril y el 5 de mayo.
- **Proponemos:** **sí, como iteración propia**, si el negocio factura ventas a crédito. El negocio dice qué proporción vende así; usted valida.
- **Qué cambia:** con "sí", se agrega una lectura de abonos desde Finanzas y una iteración de complementos. Con "después", o esas ventas se facturan y complementan fuera del sistema (doble captura y riesgo de olvido), o no se venden a crédito con factura. Mientras no se decida, **no se facturan ventas a crédito** y se listan como pendientes.
- **Respuesta:** ☐ Sí, en la primera entrega ☐ Después ☐ No se factura a crédito
- **Actualizada por DEC-356** (2026-12-30, decisión de Ortega, validada por usted según Ortega): un complemento por abono como modo inicial y sin sustitución de un complemento ya emitido (se cancela y reemite, solo el último vigente). El modo que agrupa varios pagos se agrega cuando usted confirme las disposiciones. Siguen abiertas las demás preguntas de la especificación del complemento.

**19. Venta a crédito de un cliente sin datos fiscales** [ENCENDIDO] · C
- **Por qué importa:** la regla de la global (RMF, 2.7.1.21) distingue a quien acumula ingresos por devengado (monto total) de quien lo hace por flujo (solo lo cobrado). Define si esa venta entra completa a la global.
- **Ejemplo:** venta a crédito de 1,160.00 a un cliente sin RFC; abonado 400.00 al cierre del mes. Con devengado: entra por 1,160.00. Con flujo: entraría 400.00 y haría falta el complemento.
- **Proponemos:** definir con el régimen del emisor. Con devengado, se incluye completa; con flujo, se requiere la pregunta 18 en "sí".
- **Qué cambia:** hasta tener respuesta, estas ventas se listan y no entran a la global.
- **Respuesta:** ☐ Devengado (completa) ☐ Flujo (solo lo cobrado) ☐ Otro: __________

### G. Devoluciones y cancelaciones

**20. Datos de la nota de crédito por devolución** [ENCENDIDO] · C
- **Por qué importa:** el sistema emite un egreso por cada devolución de una venta facturada, con el receptor de la factura y relacionado con su folio fiscal, método `PUE` (Guía de llenado, apéndice 5). Quedan por definir el tipo de relación, el uso y la forma de pago.
- **Ejemplo:** factura de 232.00 pagada con tarjeta; se devuelve una pieza de 58.00 y se reembolsa en efectivo. El egreso ¿lleva la forma de la factura (tarjeta) o la del reembolso (efectivo)? ¿Y si la factura aún no se ha pagado?
- **Proponemos:** relación **01** (nota de crédito), la que usa el SAT en su ejemplo de devolución (Guía de la global, caso I); uso **G02**, el de ese mismo ejemplo; y **la misma forma de la factura**, que es la regla general de la Guía de llenado (como opción admite la del reembolso). La relación **03** (devolución de mercancía sobre facturas o traslados previos) también es válida sobre una factura; elija una de las dos y se usará en todas. Para una factura no pagada, la guía admite «condonación» (clave 15).
- **Qué cambia:** es solo configuración; mientras no se define, se puede probar pero no se enciende.
- **Respuesta:** Relación: ☐ 01 ☐ 03 · Forma: ☐ de la factura ☐ del reembolso · Uso: ______ · Factura no pagada: ______

**21. Devolución de una venta que está o estuvo en la global** [ENCENDIDO] · C
- **Por qué importa:** hay dos formas de tratar la devolución.
- **Ejemplo:** global de marzo por 406.00; se devuelve una venta de 116.00. Camino 1: la global queda en 406.00 y se emite un egreso de 116.00 al público en general relacionado con la global. Camino 2: la global se emite por 290.00.
- **Proponemos:** **camino 1** (Guía de la global, caso I): un solo camino, sin recalcular. El camino 2 ahorra timbres pero agrega un segundo cálculo.
- **Qué cambia:** el camino define el cálculo de la global y de los egresos.
- **Respuesta:** ☐ Camino 1 ☐ Camino 2 ☐ Otro: __________
- **Reordenada por DEC-355, pendiente de validar por el contador** (2026-12-30, decisión de Ortega). Hay tres casos:
  - (A) **antes de la global**, se ajusta la operación antes de generarla (camino 2 para lo ya devuelto);
  - (B) **parcial después de la global**, egreso por el importe, relacionado con la global, y la venta se conserva;
  - (C) **total después de la global**, egreso relacionado con la global, y se conservan la venta y su historial.
  - Nunca se cancela la venta para simular una devolución. Detalle en la pregunta 40.
- **Precisada por DEC-357** (2026-12-30, decisión de Ortega, pendiente de validar por usted): se adopta el **camino 2** solo para lo devuelto **antes** de la global (la global lleva el importe neto y no hay egreso) y el **camino 1** para lo devuelto **después** (egreso relacionado con la global). Solo ventas de público en general; la factura a nombre del cliente sigue con su nota de crédito. Detalle en las preguntas 40A y 40B.

**22. Motivos de cancelación y sustitución** [ENCENDIDO] · C
- **Por qué importa:** el sistema ofrece los motivos así (Esquema de cancelación 2026; RMF, reglas 2.7.1.34, 2.7.1.35 y 2.7.2.9; Guía de llenado, pregunta 42): **01** (con errores y sustituto) solo como «Corregir y sustituir»: primero se timbra el sustituto con relación 04 y después se cancela el original con motivo 01 y el folio del sustituto, por lo que durante ese lapso hay dos vigentes; **02** (con errores sin relación), para un comprobante emitido por error; **03** (no se llevó a cabo), solo para el ingreso de una venta; **04** (nominativa relacionada en una global), no disponible aún. Un comprobante con relacionados vigentes no se cancela hasta cancelar sus relacionados. Fuera de los supuestos de la regla 2.7.1.35 la cancelación requiere la aceptación del receptor, que tiene tres días; si no contesta, se da por aceptada. El comprobante sigue vigente hasta el acuse. El plazo legal (CFF, art. 29-A) se **avisa y no se bloquea**, porque depende del tipo de contribuyente.
- **Ejemplo:** factura de 580.00 con RFC mal capturado. Se timbra una nueva (sustituto) por 580.00, relacionada con la primera; al quedar timbrada se pide cancelar la original con motivo 01.
- **Proponemos:** esos motivos y ese orden.
- **Qué cambia:** cada diferencia que usted marque se ajusta en el flujo de cancelación. Indíquenos el plazo aplicable al negocio para el aviso.
- **Respuesta:** ☐ De acuerdo ☐ Cambios: ____________ · Plazo aplicable: ______
- **Actualizada por DEC-354/DEC-355, pendiente de validar** (2026-12-30, aprobada por Ortega). El motivo **04** deja de estar «no disponible aún»: DEC-355 lo hace el **camino general de regularización** cuando un cliente pide factura de una venta incluida en la global (pregunta 17 y preguntas 37 a 41). Los motivos 01, 02 y 03 siguen como arriba.
  - **Preguntas nuevas:**
    - (1) Plazo aplicable al aviso de cancelación del negocio (sigue abierta).
    - (2) Para el 04, ¿cuál es el plazo para pedirlo y qué pasa si venció? *Sugerencia del coordinador:* pasar a la ruta de egreso, con autorización de Ortega y suya.
    - (3) ¿Se acepta cancelar la global completa y reexpedirla agrupando todas las regularizaciones abiertas del mismo periodo? *Sugerencia del coordinador:* sí, una sola cancelación y reexpedición por periodo.
  - **Respuesta:** (1) Plazo: ______ · (2) Plazo del 04: ______ · Si venció: ☐ Egreso con autorización ☐ Otro: ______ · (3) ☐ Sí ☐ No: ______

**23. Corregir una factura que ya tiene notas de crédito** [ENCENDIDO] · C
- **Por qué importa:** una factura con egresos vigentes no se cancela ni se sustituye.
- **Ejemplo:** factura de 1,160.00 con dos devoluciones de 116.00 cada una. Para sustituirla hay que cancelar antes las dos notas.
- **Proponemos:** cancelar primero las notas, en orden y a mano, y después sustituir la factura. (Quién puede cancelar y hasta qué importe lo define el negocio, no usted.)
- **Qué cambia:** si usted indica otro procedimiento, se adapta; mientras, el sistema lo impide y explica por qué.
- **Respuesta:** ☐ De acuerdo ☐ Otro procedimiento: __________
- **Actualizada por DEC-354/DEC-355, pendiente de validar** (2026-12-30): sin cambios de fondo. Se cancelan primero las notas, en orden y a mano, y después se sustituye la factura; mientras tanto, el sistema lo impide y explica por qué.

### H. Centavos y redondeo

**24. Método de cálculo y redondeo** [ENCENDIDO] · C
- **Por qué importa:** la venta se calcula con todos los decimales, sin redondear por producto ni a pesos; solo el total que se cobra se lleva a centavos, mitad hacia arriba. Esa decisión **la valida usted antes de que se encienda la facturación** (no detiene la construcción). En el comprobante, los conceptos llevan seis decimales y los totales se redondean una sola vez al final (Guía de llenado, preguntas 37 a 41). Si el precio ya incluye impuesto, el descuento del concepto se presenta sin impuesto: descuento × 100 ÷ (100 + suma de tasas).
- **Ejemplo:** 3 piezas con precio de lista sin impuesto de 4.015: base 12.045, impuesto 1.9272, total 13.9722, que se cobra 13.97. Si se redondeara cada pieza (4.015 × 1.16 = 4.6574, que sería 4.66), serían 13.98.
- **Proponemos:** el método descrito.
- **Qué cambia:** si no lo valida, se reconstruye el cálculo de ventas y de totales (cambio mayor).
- **Respuesta:** ☐ Valido ☐ No valido: __________

**25. Tolerancia de centavos entre el ticket y el comprobante** [ENCENDIDO] · C
- **Por qué importa:** la venta redondea una vez el total; el comprobante redondea por separado subtotal, descuento y cada tasa. Con una sola tasa, sin descuentos y con piezas enteras coinciden. Con descuentos, varias tasas o cantidades fraccionarias, entre 24 % y 43 % de las ventas simuladas difieren del ticket, casi siempre un centavo y nunca más de dos. **El total del comprobante siempre es el de la venta**: si no coincide, se mueve una fracción de centavo (a veces algo más de un centavo, con tope de dos) en **un solo** concepto. Primero, lo mismo en el importe y en el descuento de una línea con descuento, sin tocar su base ni su impuesto; si no hay descuentos o no alcanza, en la base de una línea, recalculando su impuesto. En más de un millón de ventas simuladas, todas cuadraron y cumplieron los límites del Anexo 20 por concepto y en los totales. Dejar que difieran descuadra la caja contra las facturas.
- **Ejemplo:** dos líneas, precio sin impuesto 12.35 con 5 % y 21.30 con 10 %, impuesto 16 %. Ticket: 30.9025 + 4.9444 = 35.8469, que se cobra **35.85**. Comprobante sin ajuste: importes 33.65; descuentos 2.7475 (2.75); impuesto 4.9444 (4.94); 33.65 − 2.75 + 4.94 = **35.84**. Ajuste: a la segunda línea se le quitan 0.002501 tanto en el importe (21.30 queda en 21.297499) como en el descuento (2.13 queda en 2.127499); su base sigue en 19.17 y su impuesto en 3.0672. Los importes suman 33.647499 (siguen en 33.65) y los descuentos 2.744999 (bajan a 2.74): 33.65 − 2.74 + 4.94 = **35.85**. En el XML, el valor unitario de esa pieza queda en 21.297499. El subtotal, el descuento y el impuesto del comprobante pueden diferir en centavos de los del ticket; el total, nunca.
- **Proponemos:** tolerancia de **0.02**. Sin valor, el sistema no ajusta y no timbra lo que no cuadre.
- **Qué cambia:** si no acepta mover conceptos, hay que elegir otro método (por ejemplo, que el total del comprobante sea el que resulte y la caja lo acepte); es un cambio mayor del cuadre.
- **Respuesta:** ☐ Acepto, tope 0.02 ☐ Otro tope: ____ ☐ No acepto: __________

**26. Reparto de centavos en la global y en las notas de crédito** [ENCENDIDO] · C
- **Por qué importa:** en la global, cada venta es un concepto con los importes **a centavos** del documento. Con varias tasas, los centavos se reparten entre ellas por el mayor residuo de sus sumas a seis decimales (en empate, la tasa menor primero). En el egreso se parte del importe devuelto de cada línea, a centavos, y de ahí se separan base e impuesto a seis decimales; si el total no da, se aplica el mismo ajuste de la pregunta 25.
- **Ejemplo (global):** una venta con impuesto de 10.404444 a tasa A (16 %) y 3.205555 a tasa B (8 %), suma 13.609999 que se lleva a 13.61. Parte entera: 10.40 + 3.20 = 13.60; falta un centavo y el mayor residuo es el de B, de modo que quedan 10.40 y 3.21. **Ejemplo (egreso):** pieza devuelta de importe 33.33 con 16 %: base 28.732759 e impuesto 4.597241, que en los totales son 28.73 + 4.60 = 33.33.
- **Proponemos:** esos repartos.
- **Qué cambia:** si usted prefiere otro reparto, se cambia en un solo lugar; las pruebas verifican que la suma de conceptos sea la de los tickets.
- **Respuesta:** ☐ De acuerdo ☐ Otro: __________

**24 bis. Devolución con importe 0.00** [ENCENDIDO] · C
- **Por qué importa:** al repartir centavos, una pieza devuelta puede quedar valiendo 0.00 aunque la pieza sí regrese.
- **Ejemplo:** venta con piezas de 0.04 y 0.01; la última devolución puede quedar en 0.00.
- **Preguntamos:** si se debe emitir nota de crédito por 0.00, o basta registrar la devolución sin comprobante.
- **Qué cambia:** la emisión de notas de crédito de esos casos.
- **Respuesta:** ☐ Con nota ☐ Sin comprobante ☐ Otro: __________

### I. Certificado de sello digital y PAC

**27. Custodia y alcance del certificado de sello digital** [ENCENDIDO] · A
- **Por qué importa:** el certificado (archivo `.cer`, archivo `.key` y su contraseña) es del emisor y firma las facturas. La ley permite uno por empresa o uno por sucursal (CFF, art. 29, fracción II). Debe ser de **sello digital**, no la e.firma, y vigente en la fecha de cada comprobante (RMF, regla 2.7.2.9). El sistema lo carga desde una PC de Administración; la contraseña no se guarda y la llave se guarda cifrada; el equipo del proyecto no lo recibe ni lo ve.
- **Ejemplo:** el dueño del negocio o usted lo cargan en persona; el sistema avisa a 60, 30, 15 y 7 días de su vencimiento.
- **Proponemos:** **uno por empresa**, cargado por el dueño o por usted. Uno por sucursal limita el daño si se filtra y cabe después.
- **Qué cambia:** con uno por sucursal, la carga y la alerta se repiten por sucursal (se construye después).
- **Respuesta:** ☐ Uno por empresa ☐ Uno por sucursal · Quién lo carga: __________

**28. Opinión sobre el proveedor de certificación (PAC)** [ENCENDIDO] · A
- **Por qué importa:** el proveedor aún no está elegido; el sistema no inventa ni recomienda ninguno. Contrata el negocio. Ver los criterios en la sección 5.
- **Ejemplo:** el negocio ya emite facturas con un proveedor; ¿conviene continuar con él o cambiar?
- **Proponemos:** que usted indique si el negocio ya tiene un proveedor, si desea continuar con él y si confirma que el proveedor elegido está autorizado y vigente.
- **Actualización (4 de diciembre):** el proveedor ya se eligió (DEC-189, CFDI Express); falta su opinión y la pregunta 35.
- **Qué cambia:** el proveedor define el adaptador de timbrado; el resto del sistema no cambia.
- **Respuesta:** Proveedor actual: __________ · ☐ Continuar ☐ Cambiar · Preferencia: __________

**29. Casos de certificación en el ambiente de pruebas** [ENCENDIDO] · C
- **Por qué importa:** antes de liberar, se corre en el ambiente de pruebas del proveedor un conjunto de casos que usted define. Sin ellos no se enciende.
- **Ejemplo:** casos de factura con descuento, con dos tasas, global, egreso por devolución, sustitución y cancelación con aceptación, rechazo y silencio del receptor.
- **Proponemos:** que usted entregue los casos que quiera ver y presencie la corrida.
- **Qué cambia:** los casos se convierten en pruebas fijas del sistema.
- **Respuesta:** ☐ Entregaré casos ☐ Usar la lista propuesta · Fecha: __________
- **Actualizada por DEC-354/DEC-355, pendiente de validar** (2026-12-30, aprobada por Ortega). **Lista propuesta ampliada.** Marque los casos que quiere ver:
  - ☐ Factura con descuento
  - ☐ Factura con dos tasas
  - ☐ Global
  - ☐ Egreso por devolución
  - ☐ Sustitución
  - ☐ Cancelación con aceptación, rechazo y silencio del receptor
  - ☐ Global con empate de forma de pago resuelto por el responsable (DEC-354)
  - ☐ Global sin cobros rechazada (`fis.global.sin_cobros`)
  - ☐ Venta a crédito nominativa con complemento de pago
  - ☐ Regularización por motivo 04 (DEC-355)
  - ☐ Devolución parcial y total después de la global, con egreso relacionado
  - **Además:**
    - la primera factura real la verifica usted antes de dar por bueno el encendido (lista de liberación, §7);
    - no hay timbrado productivo sin orden escrita de Ortega.
  - **Respuesta:** Fecha de la corrida: __________ · ¿Presenciará la corrida? ☐ Sí ☐ No

---

### J. Preguntas añadidas el 4 de diciembre de 2026

**30. Forma de pago de la global con empate o sin pagos** [CONSTRUCCIÓN] · C
- **Por qué importa:** la forma de la global es la de la venta de mayor importe (pregunta 16). Si dos empatan o no se conocen los pagos, hoy ese periodo no se puede emitir.
- **Ejemplo:** las dos ventas mayores del mes son de 580.00, una en efectivo y otra por transferencia.
- **Proponemos:** que la persona que emite capture la forma entre las empatadas.
- **Qué cambia:** si usted fija una regla (por ejemplo, la venta más antigua), se programa esa en lugar de la captura.
- **Respuesta:** ☐ Captura entre las empatadas ☐ Regla: __________ · Sin pagos conocidos: __________
- **Resuelta por DEC-354, pendiente de validar por el contador** (2026-12-30, decisión de Ortega): la forma de la global es la del comprobante de público en general de mayor importe entre los incluidos (no la suma del periodo); si empatan comprobantes con formas distintas, el responsable elige una de las empatadas y queda registrado quién y cuándo; en emisión automática con empate, la global espera esa elección y no se timbra. Sin operaciones cobradas no se emite global (ni en cero ni con `99`); las ventas a crédito sin abonos quedan fuera hasta cobrarse. En la venta a crédito de público en general, el comprobante participa por lo cobrado en el periodo, no por el total (decisión de Ortega; por ejemplo, venta de 10,000.00 con cobro de enero de 2,000.00: participa con 2,000.00). Si el mayor depende de un saldo a favor, la global espera su criterio y no se timbra. **Sigue abierto para usted:** si con la global partida en varias la regla va por cada parte, y si varios abonos de la misma venta en el periodo se suman como una sola operación (propuesta).

**31. Ventas sin impuestos en la global** [ENCENDIDO] · C
- **Por qué importa:** cada venta es un concepto de la global y lleva un solo objeto de impuesto. Hoy, una venta sin impuestos queda fuera si a alguna línea le falta ese dato o si sus líneas tienen objetos distintos.
- **Ejemplo:** una venta de 150.00 sin impuestos: una línea «no objeto» y otra «sí objeto sin desglose».
- **Proponemos:** dejarla fuera y listarla hasta que usted indique cómo presentarla.
- **Qué cambia:** si debe entrar, hay que definir qué objeto lleva el concepto o si la venta se parte.
- **Respuesta:** ☐ Fuera y listada ☐ Entra así: __________

**32. Representación impresa solo con claves** [ENCENDIDO] · C
- **Por qué importa:** el PDF muestra las claves del SAT (régimen, uso, forma, unidad) sin su descripción.
- **Ejemplo:** aparece «601» sin el nombre del régimen.
- **Proponemos:** confirmar si las claves bastan.
- **Qué cambia:** si no bastan, se agregan las descripciones del catálogo vigente del comprobante.
- **Respuesta:** ☐ Bastan las claves ☐ Agregar descripciones

**33. Ventas hechas a mano mientras el servidor está caído** [ENCENDIDO] · A
- **Por qué importa:** el sistema no admite fecha anterior: la venta capturada al volver queda con la fecha y hora de la captura, y la factura se arma desde ella.
- **Ejemplo:** venta anotada en papel el 31 de marzo a las 18:00 y capturada el 1 de abril: entra al periodo de abril, y el plazo de la factura se cuenta desde la captura.
- **Proponemos:** facturar solo después de capturar y conservar la nota; usted indica qué decir al cliente y si ese desfase es admisible, en especial al cambiar de mes.
- **Qué cambia:** si no es admisible, hace falta un modo de captura de contingencia, que hoy no existe.
- **Respuesta:** ☐ De acuerdo ☐ No admisible: __________

**34. Identificadores fiscales genéricos** [ENCENDIDO] · C
- **Por qué importa:** el sistema permite que varias fichas de cliente compartan un RFC genérico; cualquier otro repetido se trata como duplicado.
- **Ejemplo:** dos clientes capturados con `XAXX010101000` conviven; dos con el mismo RFC inventado no.
- **Proponemos:** reconocer como genéricos solo `XAXX010101000` (nacional) y `XEXX010101000` (extranjeros).
- **Qué cambia:** si hay otro, se agrega a la lista.
- **Respuesta:** ☐ Confirmo esos dos ☐ Otros: __________

**35. Certificado en poder del proveedor de timbrado** [ENCENDIDO] · A
- **Por qué importa:** el proveedor elegido (CFDI Express), según su documentación pública, no es PAC: recibe los datos, **sella él con el certificado de sello digital del emisor que se le carga** y timbra con un PAC autorizado. Esto cambia lo descrito en la pregunta 27 sobre dónde vive la llave.
- **Ejemplo:** el dueño del negocio tendría que cargar `.cer`, `.key` y contraseña en el servicio del proveedor.
- **Proponemos:** que usted y el negocio confirmen si lo aceptan, con qué condiciones y quién lo carga, antes de entregar ningún certificado.
- **Qué cambia:** si no se acepta, hay que elegir otra modalidad u otro proveedor.
- **Respuesta:** ☐ Aceptable ☐ Aceptable con: __________ ☐ No

**36. Venta de público en general con abonos ya en globales que después pide factura nominativa** [ENCENDIDO] · C
- **Por qué importa:** una venta a crédito se trató como de público en general y parte de sus abonos ya está en una o varias facturas globales timbradas. Después, el comprador pide un CFDI nominativo de esa operación y no deben duplicarse importes (DEC-353).
- **Ejemplo:** venta de 11,600.00 con abonos de 3,000.00 y 2,000.00 ya incluidos en las globales de dos meses; el comprador pide factura a su nombre.
- **Camino (a):** cancelar la global o las globales con el motivo 04 y reemitirlas sin esos importes, y emitir la factura nominativa. **Camino (b):** emitir un egreso a la global por los importes ya incluidos y la factura nominativa. ¿Cambia la respuesta si el periodo de la global ya cerró, o si la venta todavía tiene saldo por cobrar?
- **Proponemos:** en la primera entrega, impedirlo y explicarlo (como en la pregunta 17); para después, el egreso más la factura nominativa, que no reabre el periodo.
- **Qué cambia:** decide si se programa la regularización (especificación aparte, pendiente de esta respuesta) y por qué camino.
- **Respuesta:** ☐ Impedir en la primera entrega ☐ (a) Cancelar y reemitir con motivo 04 ☐ (b) Egreso y factura nominativa ☐ Otro: __________
- **Reordenada por DEC-355, pendiente de validar por el contador** (2026-12-30, decisión de Ortega): el camino (a) pasa a procedimiento general y el (b) a alternativa con autorización de Ortega y suya. Se regularizan **todas** las globales afectadas, no solo la última, sin excluir dos veces un importe. El trato de los pagos anteriores (factura nominativa más complementos de pago) queda bloqueado hasta su respuesta y la validación con el PAC. La propuesta de la primera entrega ya no es «egreso para después». Detalle en las preguntas 37 y 38.

### K. Regularización fiscal y devoluciones (DEC-355, añadidas el 30 de diciembre de 2026)

Ortega decidió que, cuando un cliente pide factura de una venta que ya está en una global, el procedimiento general es cancelar la global con motivo 04 y reexpedirla sin esa operación, y emitir la factura nominativa. La primera versión prepara la propuesta y la persona responsable la ejecuta con el proveedor o en el portal. Antes de programar necesitamos su validación en estos cinco puntos. Los importes son inventados.

**37. Regularización con abonos en varias globales** [CONSTRUCCIÓN] · C
- **Por qué importa:** una venta a crédito de público en general puede tener abonos en globales de meses distintos. Si se regulariza solo la última, quedan importes en las anteriores. Si se excluye dos veces un importe, se pierde ingreso.
- **Ejemplo:** venta de 11,600.00; abono de 3,000.00 en la global de enero y de 2,000.00 en la de febrero; el comprador pide factura en marzo.
- **Proponemos:** cancelar con motivo 04 **cada** global afectada y reexpedirla sin el abono de esa venta. Las regularizaciones abiertas de un mismo mes se agrupan en una sola cancelación y reexpedición. Una global reexpedida no se vuelve a cancelar mientras ese grupo siga abierto.
- **Qué cambia:** cuántas cancelaciones se piden y cuándo se agrupan.
- **Respuesta:** ☐ De acuerdo ☐ Solo la global más reciente ☐ Otro: __________
- **Aprobada por Ortega el 2026-12-30** (DEC-356), tal como está; usted la confirma.

**38. Pagos anteriores al emitir después la factura nominativa** [CONSTRUCCIÓN] · C
- **Por qué importa:** si la venta se factura a nombre del cliente después de cobrar parte, hay que decidir cómo quedan los abonos ya cobrados en relación con la nueva factura y sus complementos de pago.
- **Ejemplo:** el mismo caso de la pregunta 37, con 6,600.00 todavía por cobrar.
- **Proponemos:** no proponemos un tratamiento. Pedimos que usted lo defina y que lo validemos con el proveedor de timbrado. Mientras tanto, el sistema prepara la propuesta pero no la autoriza. Como requisito fijo, la factura y sus complementos cuadran al centavo con lo cobrado y con el saldo.
- **Qué cambia:** el tipo de factura nominativa (contado o crédito), qué complementos se emiten y por qué importes.
- **Respuesta:** ____________
- **Aprobada por Ortega el 2026-12-30** (DEC-356), tal como está; usted la confirma.

**39. Cancelación y reexpedición de la global** [CONSTRUCCIÓN] · C
- **Por qué importa:** cancelar una global afecta a todas las ventas del periodo. El orden de los pasos y los plazos deciden si la operación queda bien amparada.
- **Ejemplo:** global de marzo con 120 ventas; una de 580.00 pide factura en abril.
- **Proponemos:** el sistema calcula y muestra los plazos antes de proponer, sin fijar plazos propios; usted nos da los aplicables. Si el plazo del motivo 04 venció, la propuesta pasa al egreso con autorización de Ortega y suya. Mientras se reexpide la global, las demás ventas del periodo quedan retenidas y no se facturan por otro lado. Solo la persona responsable con permiso autoriza, y queda registrado. La regularización se cierra solo con confirmación de la cancelación, de la reexpedición y de la factura nominativa; si un paso falla, queda «incompleta» con alerta.
- **Qué cambia:** el orden de los pasos, qué folio fiscal se relaciona en cada uno y los plazos del aviso.
- **Respuesta:** Orden de los pasos: __________ · Plazo del motivo 04: ______ · Plazo de reexpedición: ______ · Relación: ______
- **Aprobada por Ortega el 2026-12-30** (DEC-356), tal como está; usted la confirma.

**40. Devoluciones parciales y totales de ventas en la global** [CONSTRUCCIÓN] · C
- **Por qué importa:** una devolución no es una solicitud de factura y no debe cancelar la global ni la venta.
- **Ejemplo:** venta de 1,160.00 en la global de marzo; en abril se devuelve una pieza de 232.00 (parcial) o toda la venta (total).
- **Proponemos:** antes de la global, ajustar la operación antes de generarla. Después de la global, un egreso por el importe devuelto, relacionado con la global; se conserva la venta y se registran los movimientos de inventario y de finanzas. Nunca se cancela la venta para simular una devolución.
- **Qué cambia:** el cálculo de la global con devoluciones previas y el egreso posterior.
- **Respuesta:** ☐ De acuerdo ☐ Cambios: ____________
- **Dividida por DEC-357** (2026-12-30, decisión de Ortega; lo anterior se conserva). La devolución es una operación comercial independiente: no es solicitud de factura y no cancela ni reexpide la venta ni la global. Solo ventas de público en general. Fundamento que cita la decisión: art. 29 del CFF y Apéndice 2 de la Guía de llenado del CFDI global.

**40A. Devolución antes de generar la global** [CONSTRUCCIÓN] · C
- **Por qué importa:** define el importe que entra a la global cuando la devolución ocurre antes del cierre del periodo.
- **Ejemplo:** venta de 1,160.00 en marzo; el 20 de marzo se devuelve una pieza de 232.00; la global de marzo se genera el 1 de abril.
- **Proponemos (decisión de Ortega):** se registra la devolución, se ajusta el comprobante de operación, se registran inventario y finanzas, y la global incorpora solo 928.00. No se emite egreso por una operación que no entró a una global, salvo que exista otro CFDI previo que ajustar.
- **Qué cambia:** el cálculo de la global con devoluciones previas.
- **Respuesta:** ☐ De acuerdo ☐ Cambios: ____________

**40B. Devolución después de generar la global** [CONSTRUCCIÓN] · C
- **Por qué importa:** define el egreso relacionado con la global, parcial o total, y su desglose de impuestos.
- **Ejemplo:** la misma venta incluida completa en la global de marzo; en abril se devuelven 232.00 (egreso por 232.00: base 200.00, IVA 32.00) o toda la venta (egreso por 1,160.00). Venta a crédito con 400.00 cobrados en la global de enero, 100.00 en la de febrero y el resto pendiente.
- **Proponemos (decisión de Ortega):** se conservan la venta y la global; egreso por los conceptos e importes devueltos que estaban incluidos, relacionado con la global y con desglose de impuestos. En la venta incorporada por cobros, el egreso no excede lo incorporado y lo pendiente nunca incorporado se ajusta en cuentas por cobrar sin egreso. *Sugerencia del coordinador (la primera parte, por validar con usted; la segunda, aprobada por Ortega):* lo pendiente de incorporar absorbe primero la devolución y solo el excedente lleva egreso (ejemplo: 400.00 incorporados y 760.00 pendientes; devolución de 1,000.00 → egreso de 240.00); y, si toca varias globales, un egreso por cada una, repartido en proporción a lo incorporado (con el centavo sobrante a la de mayor residuo); si la global está en regularización, el egreso espera y nunca se relaciona con una global cancelada.
- **Qué cambia:** el egreso posterior y su relación con una o varias globales.
- **Respuesta:** ☐ De acuerdo ☐ Cambios en el reparto: ____________ ☐ Otro: ____________

**41. Relaciones fiscales y efectos de los egresos** [CONSTRUCCIÓN] · C
- **Por qué importa:** cada camino crea relaciones distintas entre la global original, la cancelada, la reexpedida, la factura nominativa y los egresos.
- **Ejemplo:** global original de marzo (cancelada), global reexpedida de marzo, factura nominativa de abril y, en otro caso, un egreso a la global de marzo.
- **Proponemos:** registrar todas las relaciones y conservar los comprobantes cancelados con su historial. Pedimos que nos indique en qué casos procede el egreso en lugar de la cancelación 04 y qué tipo de relación lleva cada comprobante.
- **Qué cambia:** las relaciones que se registran y cuándo se ofrece el egreso.
- **Respuesta:** Casos del egreso: __________ · Relaciones: __________
- **Sugerencia aprobada por Ortega el 2026-12-30** (DEC-356): el egreso en lugar de la cancelación 04 solo con autorización de Ortega y suya; no se programa nada de las relaciones hasta su respuesta.
- **Propuesta cerrada por Ortega; usted la confirma** (DEC-358, 2026-12-30; lo anterior se conserva). Sin timbrado productivo hasta su confirmación y la validación con el SAT y el proveedor.
  - Ningún comprobante se modifica; se conservan XML, folio fiscal, estados, fechas y relaciones de los cancelados.
  - Un egreso nuevo va al comprobante **vigente** donde quedó la operación: a la global reexpedida si siguió en ella, o a la factura a nombre del cliente si salió de la global. Nunca a un folio fiscal cancelado, y el sistema, no la persona, elige el comprobante.
  - Un egreso emitido antes de cancelar la global es una inconsistencia que se regulariza: antes de proponer el motivo 04 se listan los egresos relacionados y su cancelación y reemisión se agregan como pasos, con autorización de Ortega y suya. *Por validar con usted.*
  - El motivo de cancelación 04 no es el tipo de relación 04. La relación 04 en la global reexpedida, «cuando corresponda»; las relaciones 01 y 03 de un egreso a una global, «cuando aplique». *Por validar con usted, contra el Anexo 20, el Apéndice 2 de la Guía de llenado del CFDI global y el proveedor.*
  - Los pasos de factura a crédito y complementos por cobros anteriores siguen pendientes de usted (pregunta 38).
  - El descuento posterior por egreso (relación 01 al comprobante vigente) es de una segunda versión; en la primera, la factura a nombre del cliente ya facturada completa no admite descuento (DEC-356).
  - **Respuesta:** ☐ Confirmo ☐ Cambios: ____________

---

## 3. Qué bloquea qué

**Bloquean la construcción** (conviene la respuesta antes de programar lo que cambian):

| # | Pregunta | Qué se programa distinto |
|---|---|---|
| 8 | Piezas importadas por el negocio | El inventario guardaría número y fecha del documento aduanero por lote |
| 9 | Formas de pago y tarjeta débito/crédito | Cambio en la caja |
| 18 | Complemento de pago | Lectura de abonos desde Finanzas y una iteración nueva de complementos |
| 30 | Forma de pago de la global con empate | Captura o regla al emitir la global |
| 37 a 41 (40A y 40B) | Regularización fiscal y devoluciones (DEC-355, DEC-357) | Propuesta de regularización, agrupación por periodo, plazos y devoluciones |

**Solo bloquean el encendido** (la facturación no se activa en el negocio sin ellas): 1 a 7, 10 a 17, 19 a 29 y 31 a 36. Entre ellas, sin las 4 (datos del receptor), 6, 7 y 9 (tablas) no se puede facturar nada, y sin la 24 (validación del redondeo) no se factura nada. La 24 y la 25 conviene contestarlas pronto: la construcción avanza con lo propuesto y, si no se acepta, hay que rehacer el cálculo.

La construcción avanza contra un proveedor simulado y no necesita elegir PAC ni contar con las respuestas de encendido.

---

## 4. Documentos e información que se le piden

| Id | Documento o dato | Para qué | Cuándo |
|---|---|---|---|
| D1 | Constancia de situación fiscal del emisor (RFC, nombre, régimen, código postal) | Emisor y régimen (preguntas 1 y 3) | Antes de encender |
| D2 | Tabla de impuestos: por cada impuesto del negocio, impuesto del SAT, tipo de factor, tasa u objeto de impuesto | Pregunta 6 | Antes de encender |
| D3 | Tabla de formas de pago: cada forma de la caja, saldo a favor y anticipo, con su clave del SAT | Pregunta 9 | Antes de construir la caja |
| D4 | Validación de la clave de producto y de unidad por categoría (la lista la llena el negocio) | Pregunta 7 | Antes de encender |
| D5 | Código postal y zona horaria de cada sucursal | Pregunta 3 | Antes de encender |
| D6 | Certificado de sello digital: archivo `.cer`, archivo `.key` y contraseña | Pregunta 27 | **Solo en persona y al cargarlo.** No por correo ni chat. Nunca va al repositorio |
| D7 | Casos para la certificación en el ambiente de pruebas | Pregunta 29 | Antes de liberar |
| D8 | Respuestas de este cuestionario | Todas | Las de construcción, cuanto antes |

El repositorio del proyecto es público: no se enviarán ni se guardarán certificados, XML reales ni datos del negocio.

---

## 5. Criterios para elegir el PAC

Sin recomendar ninguno. Lo elige el dueño del producto con el contador; contrata el negocio.

**Lo que el diseño necesita (si falta, cambia el adaptador, no el modelo):**
1. Que **busque un timbrado por una referencia propia**. Sin esto, un corte de más de 72 horas puede exigir revisión a mano.
2. Que reciba el XML **ya sellado** por el emisor (la llave no sale de la sucursal). Si exige sellar él, cambia dónde vive la llave.
3. Que tenga **ambiente de pruebas** para la certificación.
4. Que **cancele con motivo y folio del sustituto** y devuelva acuses.
5. Que permita **consultar estado por folio fiscal** y **descargar XML y acuse**.
6. Que ante un documento ya certificado conteste que ya existe, en lugar de duplicarlo.
7. Que distinga una cuenta sin timbres, credenciales inválidas o cuenta suspendida de un rechazo del comprobante (para detener la cola sin descartar facturas).
8. Su tamaño máximo de XML y cuántos conceptos admite una global (para partirla).
9. Si ofrece consulta de receptor.

**Lo que decide el negocio con el contador:** costo por timbre y vigencia de los paquetes; soporte y tiempos de respuesta; comportamiento ante caídas prolongadas; autorización vigente del proveedor ante el SAT; condiciones para llevarse sus comprobantes si se cambia de proveedor; y quién administra la cuenta y las credenciales.

---

## 6. Tabla de respuestas rápidas

Marque con una cruz o escriba la respuesta. Los espacios de detalle están en cada pregunta. M: marca (**K** construcción, **E** encendido). Responde: C contador, N negocio, A ambos.

| # | Tema | Pregunta corta | M | Quién | Proponemos | Su respuesta |
|---|---|---|---|---|---|---|
| 1 | Emisor | Régimen y tipo de persona | E | C | Uno solo | |
| 2 | Emisor | Solo pesos y sin retenciones, locales, comercio exterior ni carta porte | E | C | Confirmar | |
| 3 | Emisor | Lugar de expedición = código postal de la sucursal | E | C | Sí | |
| 4 | Receptor | Campos que se piden y nombre como en la constancia | E | C | Esa lista | |
| 5 | Receptor | Facturar a otro distinto del cliente; extranjeros | E | A | Solo "público en general" | |
| 6 | Impuestos | Tabla de impuestos y objeto de impuesto | E | C | Usted la llena | |
| 7 | Claves | Producto y unidad por categoría | E | A | Categoría + excepciones | |
| 8 | Importación | ¿Vende piezas que importa? | K | A | Fuera de la primera entrega | **No** (contestada) |
| 9 | Pago | Clave por forma; tarjeta débito/crédito | K | C | Separar y llenar tabla | |
| 10 | Pago | Facturar de contado antes de cobrar | E | C | No: primero se cobra | |
| 11 | Individual | Mostrar el descuento | E | A | Mostrar | |
| 12 | Individual | Línea con 100 % de descuento | E | C | Omitir la línea | |
| 13 | Individual | Plazos de 24 y 72 horas; volver a fechar | E | C | Volver a fechar tras 72 h | |
| 14 | Individual | Entrega: descarga e impresión o correo | E | A | Descarga e impresión | |
| 15 | Global | Periodicidad, manual o automática, ventas tardías | E | A | Mensual, con confirmación | |
| 16 | Global | Valores fijos y partirla | E | C | Confirmar | |
| 17 | Global | Venta ya incluida que pide factura | E | C | Impedir; elegir camino (reordenada por DEC-355: cancelar 04 y reexpedir) | |
| 18 | Crédito | Complemento de pago en la primera entrega | K | A | Sí, como iteración propia | |
| 19 | Crédito | Crédito a cliente sin datos fiscales (devengado/flujo) | E | C | Según su régimen | |
| 20 | Devoluciones | Relación, forma y uso de la nota de crédito | E | C | Relación 01, uso G02, forma de la factura | |
| 21 | Devoluciones | Devolución de venta en la global | E | C | Egreso relacionado (camino 1; reordenada por DEC-355: casos A, B y C) | |
| 22 | Cancelación | Motivos, sustitución y plazo | E | C | Los descritos | |
| 23 | Cancelación | Factura con notas de crédito | E | C | Cancelar notas, luego sustituir | |
| 24 | Redondeo | Método de cálculo y redondeo | E | C | Validar | |
| 25 | Redondeo | Tolerancia de centavos | E | C | 0.02 | |
| 26 | Redondeo | Reparto de centavos (global y egreso) | E | C | Mayor residuo | |
| 27 | Certificado | Uno por empresa o por sucursal; quién lo carga | E | A | Uno por empresa | |
| 28 | PAC | Proveedor actual y preferencia | E | A | Elegir con la sección 5 | |
| 29 | PAC | Casos de certificación | E | C | Usted los define | |
| 30 | Global | Forma de pago con empate o sin pagos | K | C | Capturarla entre las empatadas | |
| 31 | Global | Venta sin impuestos con objeto faltante o distinto | E | C | Fuera y listada | |
| 32 | Impresión | Claves sin descripciones | E | C | Confirmar si bastan | |
| 33 | Contingencia | Ventas a mano capturadas después | E | A | Facturar tras capturar | |
| 34 | Receptor | Identificadores genéricos | E | C | Nacional y extranjeros | |
| 35 | Certificado | El proveedor sella con el certificado del emisor | E | A | Confirmar antes de entregarlo | |
| 36 | Global | Venta de público en general con abonos en globales que pide factura nominativa | E | C | Impedir ahora; después egreso y nominativa (reordenada por DEC-355: cancelar 04 y reexpedir) | |
| 37 | Regularización | Abonos en varias globales | K | C | Cancelar y reexpedir cada una, agrupando por periodo (aprobada por Ortega) | |
| 38 | Regularización | Pagos anteriores al emitir la nominativa | K | C | Usted lo define; bloqueado mientras (aprobada por Ortega) | |
| 39 | Regularización | Cancelación y reexpedición, orden y plazos | K | C | Plazos suyos; egreso si venció el 04 (aprobada por Ortega) | |
| 40 | Devoluciones | Parcial y total con la global (dividida en 40A y 40B por DEC-357) | K | C | Ajuste antes; egreso relacionado después | |
| 40A | Devoluciones | Devolución antes de generar la global | K | C | Global por el importe neto, sin egreso | |
| 40B | Devoluciones | Devolución después de la global (parcial, total, por cobros) | K | C | Egreso por lo incluido, relacionado; reparto entre globales | |
| 41 | Regularización | Relaciones y casos del egreso | K | C | Registrar todas; usted dice cuándo egreso (propuesta cerrada por Ortega, DEC-358: usted confirma) | |

---

## Hoja interna del equipo (retirar antes de enviar)

Equivalencias con la especificación de facturación (§6.1, punto 20), para dar seguimiento: 1 y 2 (alcance de E1, punto 1 y §7); 3 (S3 pregunta 17); 4 (§6, receptores y §7); 5 F15; 6 F12; 7 F11; 8 F20; 9 F10; 10 F4; 11 F18; 12 F19; 13 (reglas 1 a 3 del punto 2 y T10); 14 F17 y C4; 15 F5; 16 T8 y punto 12; 17 F7; 18 F3 y C5; 19 F9; 20 F13; 21 F6; 22 punto 13 y §12 punto 2; 23 F14; 24 DEC-142 (sustituye a DEC-131, punto 5, y a la espera de DEC-136); 25 F8; 26 puntos 10 y 12 de la especificación; 27 F16; 28 F2 y DP-15; 29 §6.1 punto 18 y checklist de liberación. 30 a 32, precisiones C1 a C3 de `docs/precisiones-pendientes-2026-12-03.md`; 33, P-9 de `docs/procedimiento-caida-del-servidor.md`; 34, DEC-115 punto 8; 35, DEC-189; 36, DEC-353 punto 12; 37 a 41, DEC-355 punto 7 (F7, F6 y SPEC-FIS-001 «Enmienda DEC-355»). F1 (construir antes de elegir PAC) y los límites de importe de F14 las decide el dueño del producto, no el contador.

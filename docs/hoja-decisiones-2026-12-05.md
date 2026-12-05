# Hoja de decisiones del dueño (2026-12-05)

Reúne lo que a esta fecha espera al dueño del producto, contra `origin/main` (`b39edb4d`). Nada aquí rige hasta que él
decida; después se registra en `refaccionarias-platform/docs/00-governance/registro-decisiones.md`. Se descartó lo que ya
tiene decisión registrada (hasta DEC-218). Ordenada por lo que más destraba.

«Recomendación (hoja)» marca las que se proponen aquí porque la fuente no traía una.

## 1. Caja y E1

### H-01. Motivo para revertir un abono (`reversaAbono`)
**Decidido: DEC-224.**
Sin al menos un motivo de tipo `reversaAbono` la pantalla no deja revertir; `reversaSaldoInicial` está igual.
¿Cómo se cargan?
- **Opciones:** A) sin semilla: el negocio entrega los motivos y se dan de alta antes de la primera prueba · B) semilla genérica provisional, editable · C) dejarlo para después, sin reversas.
- **Recomendación:** A, como ya dicen N5 y P-SI-7 de SPEC-FIN-001; entregarlos junto con H-05. Es dato del negocio.
- **Bloquea:** toda reversa de abono y de saldo inicial en un ambiente real.
- Origen: acta OLA-POS-NOCHE (C5); acta POS-H8 (observación 6 de la reversa).

### H-02. DEC-216, DEC-217 y DEC-218, tomadas bajo DEC-215: ¿ratificar o revertir?
**Decidido: DEC-224.**
DEC-216: dañadas dentro de la tolerancia y del exceso. DEC-217: la autorización de recibir de más queda ligada al
almacén de destino. DEC-218: «desde D» a las 00:00 y «hasta D» todo el día, en la hora del equipo.
- **Opciones:** A) ratificar las tres · B) revertir alguna (216: indicar cuál lectura; 217: quitar el almacén de la huella; 218: volver a mandar la fecha sin hora). También se ratifica o no el cierre de SC-026, anotado «bajo DEC-215».
- **Recomendación (hoja):** A. Están integradas y revisadas. Consecuencias: las autorizaciones aprobadas y sin usar se piden de nuevo (217); las reglas de descuento anteriores se recapturan si su último día debía contar, y se supone el equipo en la zona de la sucursal (218).
- **Bloquea:** dar por firme lo de compras y vigencias; revertir cuesta más cuanto más se construya encima. DEC-215 vence hoy a las 8:00.
- Origen: acta OLA-POS-NOCHE, «Decide el dueño».

### H-03. Segundo abono del mismo cliente con otro sin respuesta
**Decidido: DEC-224.**
Desde otra pestaña se aceptó un segundo abono mientras el primero no tenía respuesta. IT-320 solo agrega el aviso.
¿Se bloquea?
- **Opciones:** A) solo aviso (IT-320) · B) bloquear en el mismo navegador otro abono de ese cliente hasta resolver el pendiente · C) bloquear en el servidor, también entre equipos (requiere diseño) · y, aparte, si Venta sigue con aviso sin bloqueo.
- **Recomendación (hoja):** B para el abono, por el riesgo de cobrar dos veces (mismo criterio que D-03, DEC-195); Venta queda con aviso, para no detener el mostrador. B no cubre otra PC. Cerrada la pestaña dueña, el bloqueo puede durar hasta 3 minutos (H2 del acta).
- **Bloquea:** cerrar H1 de las pruebas en vivo del POS; con B o C hace falta enmienda e iteración compleja.
- Origen: acta POS-vivo-pendientes (H1, casos A3, A6, A8); ficha IT-320.

### H-04. Alcance de la bitácora entre sucursales
**Decidido: DEC-220 (2026-12-05).**
Quien tiene `core.bitacora.consultar` solo en la sucursal A ve también las entradas de la B, y los campos de costo se
evalúan con los permisos de la sucursal de la sesión. ¿La bitácora es de sucursal o de empresa?
- **Opciones:** A) de sucursal: solo las sucursales donde tiene el permiso; las entradas sin sucursal siguen visibles; costos evaluados según la sucursal de cada entrada · B) de empresa: ve todas, pero los costos se evalúan por sucursal de la entrada · C) dejarla como está.
- **Recomendación (hoja):** A: es la corrección mínima de la auditoría, sigue BR-CORE-001 y coincide con el reporte de excepciones.
- **Bloquea:** corregir H1 de la auditoría de aislamiento; conviene antes de la segunda sucursal.
- Origen: acta AUDITORIA-aislamiento-rep-fin (H1); precisa SPEC-CORE-002 §5.1.

### H-05. Datos de operación de caja (D-C; CL-03)
**Conducta provisional: DEC-224. El dato o la opinión siguen pendientes.**
¿Puede entregar, fuera del repositorio, motivos, formas de pago reales (y cuáles piden referencia), tolerancia de caja
y tope de retiro?
- **Opciones:** entregar antes de la primera prueba · probar con datos ficticios y entregar después.
- **Recomendación:** sin recomendación; son datos del negocio.
- **Bloquea:** la primera prueba con el negocio y H-01.

### H-06. Datos del comprobante (D-A; CL-10)
**Conducta provisional: DEC-224. El dato o la opinión siguen pendientes.**
¿Puede entregar, fuera del repositorio, nombre comercial, leyendas, pie, datos fiscales y logotipo? Incluye la leyenda
del PDF de cotización con vehículo (CP-VEN-54, SPEC-VEN-002 V3).
- **Opciones:** entregar · posponer.
- **Recomendación:** sin recomendación; son datos del negocio.
- **Bloquea:** imprimir a clientes.

### H-07. Prueba de impresora, lector y cajón (D-B; D-08, CL-11)
**La prueba la hace el dueño (DEC-223); fuera de pendientes.**
¿Qué día se prueban en la PC con Windows, y qué modelo y conexión tienen el lector y el cajón?
- **Opciones:** fijar fecha y modelos · posponer.
- **Recomendación:** impresora por USB y cajón conectado a ella; la apertura del cajón se diseña después (DEC-136). La fecha y los modelos son del dueño.
- **Bloquea:** apertura del cajón, impresión real (C6) y la condición de equipo del POS.

## 2. Taller (E2)

Nada de esta sección levanta DEC-182.

### H-08. BR-TAL cortas frente a lo aprobado (P-5)
**Decidido: DEC-224.**
¿Se ajustan BR-TAL-011, 012, 013 y 015 como propone el cotejo? ¿Pasan a CONFIRMADO las BR-TAL marcadas PROPUESTO que
la especificación aprobada ya aplica?
- **Opciones:** A) ajustar las cuatro y confirmar las aplicadas, salvo BR-TAL-016 (V1) · B) solo ajustar · C) dejar igual.
- **Recomendación:** A.
- **Bloquea:** OC-06 (que además sigue detenida por H-17).

### H-09. Historias del taller (P-6)
**Decidido: DEC-224.**
¿La aprobación de las historias se sigue de haber aprobado su especificación?
- **Opciones:** A) sí, con constancia en la solicitud de cambio · B) aprobarlas una por una.
- **Recomendación:** A.
- **Bloquea:** la solicitud de cambio y C-13 (encabezados de historias).

### H-10. Solicitud de cambio documental del taller (C-8, C-14, C-15, C-16)
**Decidido: DEC-224.**
¿Aprueba cancelar «con motivo; quien no puede cancelar solo, además con autorización» (C-8, D5) y las tres precisiones
de SPEC-TAL-005 (complementarios enviados; primera llegada a lista de entrega; total rechazado por hallazgo)?
- **Opciones:** A) aprobar con las redacciones del cotejo §1 · B) aprobar solo C-8 · C) no cambiar.
- **Recomendación:** A. C-17 y H-1, H-6 y H-7 del cotejo los resuelve el coordinador.
- **Bloquea:** dejar sin contradicciones requisitos, criterios e indicadores antes de programar.

### H-11. Equivalente «que cuesta igual o menos» (P-1)
**Decidido: DEC-224.**
¿Se compara lo que paga el cliente, con impuestos? Si hay autorización interna de margen o descuento, ¿se le vuelve a
llamar, como dice hoy la especificación?
- **Opciones:** A) comparar importe con impuestos de la cantidad sustituida; con excepción interna no hereda · B) comparar precio unitario, como hoy · C) heredar aunque haya excepción interna.
- **Recomendación:** A.
- **Bloquea:** OC-14.

### H-12. Trabajo en cero desde el presupuesto (P-2)
**Decidido: DEC-224.**
Cortesía de mano de obra o retrabajo por garantía: ¿se permite renglón en cero, y quién lo autoriza?
- **Opciones:** A) descuento hasta el total sobre el renglón de lista, con las autorizaciones de precio mínimo y descuento ya definidas · B) permiso nuevo · C) no permitirlo.
- **Recomendación:** A; falta comprobar que VEN admita 100 %.
- **Bloquea:** OC-09.

### H-13. Firma del presupuesto en teléfono (P-4)
**Decidido: DEC-224.**
¿La autorización del cliente se puede firmar en teléfono?
- **Opciones:** A) sí, solo la vista de autorización; el editor sigue en consulta (amplía D8) · B) no.
- **Recomendación:** A.
- **Bloquea:** OC-23.

### H-14. Anticipos a órdenes canceladas o cerradas (P-3)
**Decidido: DEC-224.**
VEN no conoce la orden. ¿Basta con que la búsqueda de órdenes para anticipo ofrezca solo las abiertas?
- **Opciones:** A) sí en E2; la carrera restante se resuelve devolviendo el anticipo en caja · B) exigir validación en el servidor (nuevo contrato).
- **Recomendación:** A; no impide una llamada directa a la API.
- **Bloquea:** OC-26.

### H-15. Borrado de borradores de recepción (P-7)
**Decidido: DEC-224.**
Llevan datos personales. ¿Confirma 30 días para borrarlos?
- **Opciones:** A) 30 días · B) otro plazo, que usted indique.
- **Recomendación:** A.
- **Bloquea:** OC-07.

### H-16. Propietarios anteriores en el expediente (P-8)
**Decidido: DEC-224.**
El expediente muestra órdenes de propietarios anteriores con el cliente. ¿Se ve ese nombre?
- **Opciones:** A) ocultarlo hasta tener opinión legal · B) mostrarlo.
- **Recomendación:** A, provisional; la decisión definitiva pide asesoría legal.
- **Bloquea:** OC-20.

### H-17. Levantar DEC-182 (P-10)
**Resuelto: DEC-222 (D-4).**
¿Se autoriza programar el módulo `tal` y sus pantallas?
- **Opciones:** levantar · mantener.
- **Recomendación:** sin recomendación; no se pide aquí.
- **Bloquea:** OC-06 y lo que sigue.

### H-18. Aviso de privacidad y plazo de conservación (P-9; D7)
**Conducta provisional: DEC-224. El dato o la opinión siguen pendientes.**
¿Aviso de privacidad o consentimiento, y cuánto tiempo se conserva?
- **Opciones:** las que dé la asesoría legal.
- **Recomendación:** sin recomendación; el plazo no se inventa.
- **Bloquea:** la puesta en marcha del taller.

Aparte, esperan respuesta del cliente (`docs/cuestionario-taller.md`): la 7 (quién paga) antes de OC-09; la 11
(vigencia) antes de la primera prueba; la 6 (citas) detiene OC-21.

## 3. Compras, ventas y módulos apagados

### H-19. Recepción corregida a cero y `ultimoCosto`
**Decidido: DEC-224.**
Si una corrección deja una recepción en cero, el último costo por proveedor todavía la toma. ¿Debe saltarse?
- **Opciones:** A) saltarla y tomar la recepción anterior con cantidad vigente (sin ninguna, sin último costo) · B) dejarla.
- **Recomendación (hoja):** A: no llegó mercancía con ese costo. Complementa C-04 de DEC-213.
- **Bloquea:** esa corrección en COM.
- Origen: hallazgos de compras, «Aparte», 1.

### H-20. Proveedor bloqueado después de la compra
**Decidido: DEC-224.**
La recepción se admite; la especificación solo valida al comprar. ¿Se mantiene?
- **Opciones:** A) admitir, y anotarlo en la especificación · B) admitir con aviso · C) exigir autorización o rechazar.
- **Recomendación (hoja):** A: la compra ya estaba comprometida y la mercancía puede estar en el andén.
- **Bloquea:** cerrar el hallazgo; con B o C, iteración en COM.
- Origen: hallazgos de compras, «Aparte», 2.

### H-21. Faltante en venta: «traspaso o anticipo» (FR-VEN-006)
**Decidido: DEC-224.**
SPEC-VEN-001 solo contempla vender lo disponible, quitar o autorizar negativo. ¿Se ofrece traspaso o anticipo desde el
faltante en E1?
- **Opciones:** A) no en E1, dejándolo en una solicitud de cambio · B) programarlo en E1 (iteración compleja).
- **Recomendación (hoja):** A.
- **Bloquea:** cerrar la diferencia entre requisito y especificación para la aceptación de E1.
- Origen: hallazgos E1-sin-prueba, P7. En P9 el coordinador solo debe confirmar que en E1 ningún flujo crea reservas y decirlo en el guion.

### H-22. Pantallas con módulo apagado (D-E; C2-e)
**Decidido: DEC-224.**
¿Aprueba hacer el inventario de pantallas y su propuesta, sin programar todavía?
- **Opciones:** A) sí, con C2-a a C2-d integradas · B) no por ahora.
- **Recomendación:** A.
- **Bloquea:** C2-e.

### H-23. Consulta de saldos iniciales con módulo apagado (P1 de la lista C2)
**Decidido: DEC-224.**
`GET /fin/saldos-iniciales*` nació después de la lista aprobada (DEC-212, N-13) y queda negado. ¿Se marca como lectura
histórica?
- **Opciones:** A) sí, con los mismos permisos · B) sigue negado.
- **Recomendación (hoja):** A, igual que las demás consultas de cartera.
- **Bloquea:** ver los saldos iniciales con FIN apagado.
- Origen: fichas IT-260 y su revisión.

### H-24. «Público en general» creado sin sesión (D-F)
**Decidido: DEC-224.**
Queda en bitácora sin evento cuando se crea con comandos del servidor. ¿Se acepta como excepción anotada?
- **Opciones:** A) sí; las rutas con sesión sí publican el evento · B) exigir evento.
- **Recomendación:** A.
- **Bloquea:** cerrar la pregunta 35 de huecos del POS.

## 4. Contador, negocio y aceptación

### H-25. Nota de crédito (D-D; contador, CO-20 y CO-21)
**Conducta provisional: DEC-224. El dato o la opinión siguen pendientes.**
¿Confirma el contador relación 01, uso G02 y la forma de pago de la factura, y que devolver una venta de la global
genere un egreso relacionado con la global?
- **Opciones:** confirmar · indicar otros valores.
- **Recomendación:** sin recomendación aquí; es fiscal.
- **Bloquea:** emitir notas de crédito (DEC-098).

### H-26. Condiciones de devolución (BR-VEN-010; DP-20)
**Conducta provisional: DEC-224. El dato o la opinión siguen pendientes.**
¿Qué condiciones del producto, excepciones y formas de reembolso aplican?
- **Opciones:** las defina el negocio.
- **Recomendación:** sin recomendación; dato del negocio.
- **Bloquea:** confirmar la regla; no se programa. El plazo ya es parámetro.

### H-27. Aceptación de la ola nocturna del POS
**Aceptada y aprobada por el dueño: DEC-223.**
El acta la da por aprobada por trazabilidad, con condiciones C1 a C8. ¿La acepta?
- **Opciones:** aceptar · aceptar con condiciones · probar antes con el guion de 10 minutos del acta.
- **Recomendación:** sin recomendación; la aceptación final es humana.
- **Bloquea:** el cierre de la ola.

## Texto de aceptación (para copiar)

Cubre solo H-02, H-03, H-04, H-08 a H-16 y H-19 a H-24. Para cambiar alguno, sustituya su letra antes de enviar.

> Decido sobre la hoja de decisiones del 2026-12-05 (`docs/hoja-decisiones-2026-12-05.md`): H-02 A (ratifico DEC-216,
> DEC-217, DEC-218 y el cierre de SC-026), H-03 B, H-04 A, H-08 A, H-09 A, H-10 A, H-11 A, H-12 A, H-13 A, H-14 A,
> H-15 A, H-16 A (provisional, hasta la opinión legal), H-19 A, H-20 A, H-21 A, H-22 A, H-23 A y H-24 A. Regístralo como
> decisión. No acepto con esto ningún otro punto.

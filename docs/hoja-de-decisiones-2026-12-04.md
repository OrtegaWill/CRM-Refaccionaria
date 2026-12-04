# Hoja de decisiones (2026-12-04)

Reúne las preguntas abiertas de `huecos-pos-2026-12-03.md` (h1 a h31), `precisiones-pendientes-2026-12-03.md` (PD1 a PD7, C1 a C3), `procedimiento-caida-del-servidor.md` (P-1 a P-13), las actas `aceptacion/OLA-*.md` y los borradores de `borradores/` (importación: IMP-P1 a P16; fila: fichas A, B y C). No decide nada: lo que se acepte se registra en el registro de decisiones.

**El repositorio es público.** Nombres, importes, precios, listas, claves y demás datos del negocio no se escriben aquí ni en ningún archivo del repositorio (DEC-126, DEC-128, DEC-134): se entregan fuera y en esta hoja solo se contesta «sí» o «no».

**Urgencia:** **PROD** bloquea la salida a producción (o el encendido de esa función) · **PROG** bloquea programación · **ESP** puede esperar. La marca **(BR)** señala las de bajo riesgo, incluidas en el texto en bloque del final.

---

## 1. Decide el dueño del producto

### 1.1 Bloquean la salida a producción

**D-01. Corrección a la baja de una recepción con piezas reservadas** (h26; auditoría de inventario, 2). ¿Rechazarla si deja una reserva sin respaldo, salvo autorización registrada?
Recomendación: sí.
Respuesta D-01: ☒ Sí ☐ No — DEC-195: se rechaza; para seguir se liberan primero las reservas

**D-02. Dos conteos cerrados del mismo producto aplican la diferencia dos veces** (h27; auditoría de inventario, 3). ¿Impedir cerrar un conteo de un producto que tenga otro cerrado sin autorizar?
Recomendación: sí.
Respuesta D-02: Respondida en los términos de DEC-195: no permitir abrir otro conteo del producto con uno pendiente de autorizar y rechazar la autorización si otro conteo ya lo ajustó

**D-03. Navegador sin espacio para el diario de cobros** (h9). ¿Bloquear el cobro en efectivo y dinero hasta liberar espacio, en lugar de avisar y permitir?
Recomendación: sí; el riesgo es cobrar dos veces.
Respuesta D-03: ☒ Sí ☐ No — DEC-195: bloquear el cobro en efectivo y dinero cuando el navegador no tenga espacio

**D-04. Autorizar la devolución de un anticipo** (h2). Hoy solo el Administrador de empresa. ¿Dar `ven.anticipo.autorizar` también a gerente y supervisor?
Recomendación: sí (la devolución sigue exigiendo otra persona).
Respuesta D-04: ☒ Sí ☐ No — DEC-204

**D-05. Banderas apagadas en producción** (h10; acta POS). ¿Encender `anticipos` ya que la demostración de cierre pasó, y mantener `fis` apagada hasta tener adaptador, valores del contador y certificación?
Recomendación: sí; `anticipos`, después de contestar D-04. `fis` apagada ya está fijado por DEC-167 y DEC-189.
Respuesta D-05: ☒ Sí ☐ No — DEC-204

**D-06. Factura a quien la pide en una venta a «público en general»** (PD2; SPEC-FIS-001, F15). Hoy responde 422. ¿Construir el reconocimiento antes de encender `fis`?
Recomendación: sí (ya existen los identificadores genéricos, IT-143).
Respuesta D-06: ☒ Sí ☐ No — DEC-204

**D-07. Segundo rechazo por fecha después de un envío incierto** (PD5). ¿Exigir al proveedor que su rechazo sea definitivo y, mientras no conste, dejar ese caso con atención en lugar de liberar la venta?
Recomendación: sí.
Respuesta D-07: ☒ Sí ☐ No — DEC-204

**D-08. Prueba del equipo real** (h7; acta POS, C5). ¿Se prueban impresora, lector y cajón en la PC con Windows antes de abrir? (La impresora y su conexión USB ya están en DEC-136 y DEC-142.)
Recomendación: sí; anotar la fecha.
Respuesta D-08: ☐ Sí ☐ No · Fecha: ______

**D-09. Aceptación de las olas** (actas OLA). La aceptación es también del representante del cliente y ningún agente la firma. Se contesta una por una; no entra en el texto en bloque.

| Id | Ola | Recomendación | Respuesta |
|---|---|---|---|
| D-09a | IT-023 a IT-027 (condiciones C1 a C6 cerradas; H1 a H7 en IT-034 y siguientes) | Aceptar después del ensayo en la PC con Windows | ☒ Sí ☐ No (Ortega, DEC-203; falta el cliente) |
| D-09b | POS | Aceptar al cerrar C5 (equipo real) | ☒ Sí ☐ No (Ortega, DEC-203; falta el cliente) |
| D-09c | FIS (primera entrega, contra simulador) | Aceptar con condiciones; no equivale a encender | ☒ Sí ☐ No (Ortega, DEC-203; falta el cliente) |
| D-09d | CAT, TER y VEN | Aceptar al cerrar C1 a C6 y con datos reales (D6 del acta) | ☒ Sí ☐ No (Ortega, DEC-203; falta el cliente) |
| D-09e | INV, COM, FIN y CORE | Aceptar al cerrar sus condiciones C1 a C4 | ☒ Sí ☐ No (Ortega, DEC-203; falta el cliente) |

### 1.2 Bloquean programación

**D-10. Saldos iniciales de cartera** (acta INV/COM/FIN/CORE, Q4 y P3; fila, ficha B; IMP-P15; lista de liberación 8.4). ¿El sistema arranca con la cartera migrada, por una enmienda a SPEC-FIN-001 posterior a la importación de terceros y con la misma clave externa?
Recomendación: sí.
Respuesta D-10: ☒ Sí ☐ No — DEC-204

Detalle de la enmienda (recomendaciones propuestas en esta hoja; la ficha B no traía):

| Id | Pregunta | Recomendación | Respuesta |
|---|---|---|---|
| D-10a | ¿Un saldo por cada documento anterior, y no uno global por cliente? | Sí: conserva vencimiento y abonos | ☒ Sí ☐ No (DEC-204) |
| D-10b | ¿Se conservan la fecha y el vencimiento originales? | Sí | ☒ Sí ☐ No (DEC-204) |
| D-10c | ¿Se cargan también los saldos a favor? | Sí, aparte de lo que se debe | ☒ Sí ☐ No (DEC-204) |
| D-10d | Cliente sin línea o que excede el límite: ¿se carga el saldo y se detiene el crédito nuevo? | Sí | ☒ Sí ☐ No (DEC-204) |
| D-10e | ¿Sin sobrescritura al recargar, y corrección solo por reversa con motivo? | Sí | ☒ Sí ☐ No (DEC-204) |
| D-10f | ¿Permiso propio, solo Administrador de empresa, con simulación y total conciliado contra el archivo? | Sí | ☒ Sí ☐ No (DEC-204) |

**D-11. Importación de clientes y proveedores** (h28; `borradores/importacion-de-terceros.md`; IMP-P16). ¿Se aprueba como adición a SPEC-TER-001 para E1, con las respuestas de la tabla? El formato CSV ya está decidido (DEC-128).
Recomendación: sí.
Respuesta D-11: ☒ Sí ☐ No — DEC-204

| Id | Pregunta | Recomendación | Respuesta |
|---|---|---|---|
| IMP-P1 | ¿Importa solo quien tenga el permiso propio `ter.tercero.importar` (Administrador de empresa)? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P2 | ¿Los prospectos quedan fuera de E1? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P3 | ¿`clave_externa` obligatoria en el archivo (con prefijo si chocan numeraciones)? | Sí (ver CL-13) | ☒ Sí ☐ No (DEC-204) |
| IMP-P4 | ¿Se aceptan fichas sin tipo de persona, marcadas `incompleto`? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P5 | ¿El vendedor asignado queda fuera de la importación? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P6 | ¿El consentimiento no se importa y queda en falso? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P7 | ¿Una celda vacía no borra el dato? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P8 | ¿Simulación previa siempre obligatoria? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P9 | ¿Se actualiza la ficha manual que coincide por identificador fiscal y se le asigna la clave? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P10 | ¿Nombre parecido o teléfono igual solo advierte? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P11 | ¿Basta un contacto y una dirección por fila? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P13 | ¿No se conserva el archivo cargado? | Sí | ☒ Sí ☐ No (DEC-204) |
| IMP-P14 | ¿Se mantienen los cortes de 5,000 y 50,000 filas y se mide? (la cifra real, fuera del repositorio) | Sí | ☒ Sí ☐ No (DEC-204) |

**D-12. Módulo deshabilitado y lectura histórica** (h18 y h21). CP-TER-52, US-TER-004 y UC-TER-04 piden la sección «solo de lectura»; SPEC-TER-001 dice que no aporta sección. ¿Prevalece que la lectura histórica permanece, como en la arquitectura modular? (Corregir de paso que TER exige CAT, DEC-115.)
Recomendación: sí. CP-TER-52 está detenido por esto (IT-124).
Respuesta D-12: ☒ Sí ☐ No — DEC-204

**D-13. Vehículo de la búsqueda hasta la cotización** (h23; BR-AUT-008, regla confirmada y hoy sin cumplir). ¿Se programa ese flujo en E1?
Recomendación: sí.
Respuesta D-13: ☒ Sí ☐ No — DEC-204

**D-14. Nota de crédito rechazada o descartada** (h30; acta FIS, D1). ¿Ruta de reintento con permiso, sin repetición automática?
Recomendación: sí.
Respuesta D-14: ☒ Sí ☐ No — DEC-195, según las recomendaciones de su borrador

**D-15. Adaptador del proveedor de timbrado** (acta FIS, iteración H; DEC-189 deja por confirmar el sitio y la custodia del certificado). ¿Se redacta la especificación de la iteración H, y no se carga ningún certificado hasta confirmar sitio y custodia con el contador (CO-35)?
Recomendación: sí.
Respuesta D-15: ☒ Sí ☐ No — DEC-204

**D-16. Atajos de teclado (BR)** (h6; acta POS, C6; FR-POS-009). ¿F4 para consultar precio, y cotizar y facturar fuera de las teclas reservadas?
Recomendación: sí.
Respuesta D-16: ☒ Sí ☐ No — DEC-194

### 1.3 Pueden esperar

**D-17. Criterio AC-VEN-01** (acta CAT/TER/VEN, D1). Usa una promoción y las promociones son V1. ¿Reescribirlo para E1 (cliente contra manual) con solicitud de cambio? Conviene antes de D-09d.
Recomendación: sí.
Respuesta D-17: ☒ Sí ☐ No — DEC-204

**D-18. Desempate de descuentos y fórmula del margen** (acta CAT/TER/VEN, D2; SPEC-VEN-001, N3). ¿Se confirman las propuestas ya programadas?
Recomendación: sí.
Respuesta D-18: ☒ Sí ☐ No — DEC-204

**D-19. Reglas implementadas que siguen PROPUESTO** (h25; acta INV, Q3): BR-CORE-011, BR-CORE-012, BR-INV-009, BR-COM-002, BR-COM-003, BR-FIN-003, BR-FIN-004, BR-VEN-012 y BR-VEN-013. ¿Se confirman?
Recomendación: sí.
Respuesta D-19: ☒ Sí ☐ No — DEC-204

**D-20. Parámetros a nivel organización** (h20; auditoría de aislamiento, 2). ¿Exigir alcance de organización para cambiarlos?
Recomendación: sí.
Respuesta D-20: ☒ Sí ☐ No — DEC-204

**D-21. Autorización al sustituir una factura** (h17; aprobado por delegación, DEC-190). ¿Se confirma que sustituir pide autorización cuando el total pasa el límite de cancelación del rol?
Recomendación: sí.
Respuesta D-21: ☒ Sí ☐ No — DEC-204

**D-22. Aviso de la factura global por plazo** (h8). ¿Sigue usando el mismo parámetro que la alerta de la cola en E1 y se separa cuando el contador fije el plazo?
Recomendación: sí.
Respuesta D-22: ☒ Sí ☐ No — DEC-204

**D-23. Instalación sobre una base con datos** (PD7). ¿Negarse si son de otra aplicación u otra sucursal; si son de la misma, exigir confirmación expresa y anotarlo en SPEC-INS-001? Mientras, se usa el MySQL del instalador.
Recomendación: sí.
Respuesta D-23: ☒ Sí ☐ No — DEC-204

**D-24. FR-COM-010 (BR)** (acta INV, Q1). ¿«Margen sugerido e importación de listas de proveedor» pasa a V1 con solicitud de cambio?
Recomendación: sí.
Respuesta D-24: ☒ Sí ☐ No — DEC-194

**D-25. FR-FIN-005 (BR)** (acta INV, Q2). ¿La antigüedad de saldos por rangos queda en V1?
Recomendación: sí.
Respuesta D-25: ☒ Sí ☐ No — DEC-194

**D-26. Correo de facturas (BR)** (acta FIS; F17). ¿Descargar e imprimir en E1 y correo como iteración posterior? El contador opina en CO-14.
Recomendación: sí.
Respuesta D-26: ☒ Sí ☐ No — DEC-194

**D-27. Cambio de propietario de unidad (BR)** (acta CAT/TER/VEN, C4). Está construido y DEC-116 lo deja en E2. ¿Se acepta el adelanto y se registra con solicitud de cambio?
Recomendación: sí.
Respuesta D-27: ☒ Sí ☐ No — DEC-194

**D-28. AC-POS-03 con dos sentidos (BR)** (h12). ¿Queda el de criterios de aceptación y se renombra el de historias?
Recomendación: sí.
Respuesta D-28: ☒ Sí ☐ No — DEC-194

**D-29. Aviso de certificado por vencer (BR)** (h13). ¿Se deja continuo desde el umbral y se ajusta el texto de la especificación?
Recomendación: sí.
Respuesta D-29: ☒ Sí ☐ No — DEC-194

**D-30. `verificar` exige la versión del comprobante (BR)** (h19; DEC-190). ¿Se confirma y se escribe en la especificación?
Recomendación: sí.
Respuesta D-30: ☒ Sí ☐ No — DEC-194

**D-31. `verificar-datos` con módulos sin revisar (BR)** (h22; IT-137 amplió la cobertura y no cambió el veredicto). ¿Debe decir «parcial» mientras quede alguno «no revisado»?
Recomendación: sí.
Respuesta D-31: ☒ Sí ☐ No — DEC-194

**D-32. BR-CORE-007 (BR)** (h31; IT-144 la cubre en parte). ¿Se precisa la regla: instante universal más zona de la sucursal bastan, y la versión es la del contrato del evento, antes de construir el central?
Recomendación: sí.
Respuesta D-32: ☒ Sí ☐ No — DEC-194

**D-33. `Pos.Contratos.ITurnos` (BR)** (h11; acta POS, C6). ¿Se construye cuando un módulo lo necesite y se anota así en la especificación?
Recomendación: sí.
Respuesta D-33: ☒ Sí ☐ No — DEC-194

**D-34. Mediciones con volumen (BR)** (h14 y h16; acta FIS, D2). ¿Medir la sección «Ventas y devoluciones» de la ficha y la revisión diaria de devoluciones, y optimizar antes de abrir o de encender `fis` si hace falta?
Recomendación: sí.
Respuesta D-34: ☒ Sí ☐ No — DEC-194

---

## 2. Decide o confirma el contador

El texto completo, con ejemplos y alternativas, está en `docs/cuestionario-contador.md`; **CO-n es su pregunta n**. Aquí van para contestar rápido. La 8 ya está resuelta (DEC-168). No entran en el texto en bloque: lo fiscal pide respuesta expresa (DEC-098).

### 2.1 Bloquean programación

| Id | ¿Se acepta lo siguiente? (recomendación) | Respuesta |
|---|---|---|
| CO-9 | Separar tarjeta de débito y crédito y entregar la tabla de claves por forma de cobro | ☐ Sí ☐ No |
| CO-18 | Complemento de pago en E1, como iteración propia, si se factura a crédito | ☐ Sí ☐ No |
| CO-30 | En la global, con empate o sin pagos, que una persona capture la forma entre las empatadas | ☐ Sí ☐ No |

### 2.2 Bloquean la salida a producción de la facturación

| Id | ¿Se acepta lo siguiente? (recomendación) | Respuesta |
|---|---|---|
| CO-1 | Un solo régimen y un solo RFC emisor por empresa | ☐ Sí ☐ No |
| CO-2 | E1 solo en pesos, sin retenciones, impuestos locales, comercio exterior ni carta porte | ☐ Sí ☐ No |
| CO-3 | Lugar de expedición: código postal de la sucursal | ☐ Sí ☐ No |
| CO-4 | Esos campos del receptor y el nombre como en la constancia | ☐ Sí ☐ No |
| CO-5 | Facturar solo al cliente de la venta, salvo «público en general»; extranjeros fuera | ☐ Sí ☐ No |
| CO-6 | El contador llena la tabla de impuestos y objeto de impuesto | ☐ Sí ☐ No |
| CO-7 | Claves por categoría, y por producto en las excepciones | ☐ Sí ☐ No |
| CO-10 | Primero se cobra, después se factura | ☐ Sí ☐ No |
| CO-11 | Mostrar el descuento | ☐ Sí ☐ No |
| CO-12 | Omitir la línea con 100 % de descuento | ☐ Sí ☐ No |
| CO-13 | Avisar a las 12 horas y volver a fechar solo después de 72 | ☐ Sí ☐ No |
| CO-15 | Global mensual, confirmada por una persona (la emisión automática no está hecha, PD4) | ☐ Sí ☐ No |
| CO-16 | Los valores fijos de la global y partirla si hace falta | ☐ Sí ☐ No |
| CO-17 | Impedir en E1 facturar una venta ya incluida en la global, y elegir el camino posterior | ☐ Sí ☐ No |
| CO-19 | Crédito sin datos fiscales: definir devengado o flujo según el régimen | ☐ Sí ☐ No |
| CO-20 | Nota de crédito: relación 01, uso G02, forma de la factura | ☐ Sí ☐ No |
| CO-21 | Devolución de venta en la global: egreso relacionado con la global (camino 1) | ☐ Sí ☐ No |
| CO-22 | Los motivos de cancelación y el orden de la sustitución | ☐ Sí ☐ No |
| CO-23 | Con notas de crédito: cancelarlas primero y luego sustituir | ☐ Sí ☐ No |
| CO-24 | El método de redondeo (DEC-142) | ☐ Sí ☐ No |
| CO-24 bis | Definir si una devolución de 0.00 lleva nota de crédito (sin propuesta; DEC-179) | ☐ Con nota ☐ Sin comprobante |
| CO-25 | Tolerancia de 0.02 (DEC-166, propuesta) | ☐ Sí ☐ No |
| CO-26 | El reparto de centavos de la global y del egreso | ☐ Sí ☐ No |
| CO-27 | Un certificado por empresa, cargado por el dueño o el contador | ☐ Sí ☐ No |
| CO-28 | El proveedor elegido (DEC-189) es aceptable y está en regla para el negocio | ☐ Sí ☐ No |
| CO-29 | El contador entrega los casos de certificación | ☐ Sí ☐ No |
| CO-31 | Dejar fuera de la global la venta sin impuestos cuando falta el objeto de impuesto o difiere entre líneas | ☐ Sí ☐ No |
| CO-33 | Lo vendido a mano durante una caída se factura solo después de capturado, con el trato que indique el contador (P-9) | ☐ Sí ☐ No |
| CO-34 | Los identificadores genéricos reconocidos son el nacional y el de extranjeros | ☐ Sí ☐ No |
| CO-35 | Es aceptable que el proveedor reciba el certificado y selle por el emisor | ☐ Sí ☐ No |

### 2.3 Pueden esperar

| Id | ¿Se acepta lo siguiente? (recomendación) | Respuesta |
|---|---|---|
| CO-14 | Entrega por descarga e impresión; correo después | ☐ Sí ☐ No |
| CO-32 | Bastan las claves, sin descripciones, en la representación impresa | ☐ Sí ☐ No |

---

## 3. Decide o entrega el cliente (el negocio)

Los datos se entregan fuera del repositorio. Aprobados los contratos, faltan los datos (DEC-133).

### 3.1 Bloquean la salida a producción

| Id | ¿Se hace o entrega? | Recomendación | Origen | Respuesta |
|---|---|---|---|---|
| CL-01 | Fuente del catálogo real y plantilla de captura | Entregarla primero: bloquea la demo con datos reales. Se convierte al formato de DEC-156 | acta CAT, D6 | ☐ Sí ☐ No |
| CL-02 | Listas de precios, márgenes mínimos y topes de descuento por puesto | Entregarlos; sin tope, todo descuento pide autorización | acta CAT, D3 | ☐ Sí ☐ No |
| CL-03 | Motivos, formas de pago reales (y cuáles piden referencia), tolerancia de caja y tope de retiro | Entregarlos antes de la primera prueba | h4 | ☐ Sí ☐ No |
| CL-04 | Días de vigencia de la cotización | Fijarlos: sin el dato no se puede cotizar | acta CAT, D4 | ☐ Sí ☐ No |
| CL-05 | Política de devoluciones: confirmar el plazo hoy configurado (14 días, DEC-133) y decir qué piezas no se aceptan | Confirmar y listar excepciones (eléctricas, instaladas) | acta CAT, D5 | ☐ Sí ☐ No |
| CL-06 | Almacenes y ubicaciones; existencia de apertura con costo; mínimos y máximos | Entregarlos con conteo físico | acta INV, D1 a D3 | ☐ Sí ☐ No |
| CL-07 | Parámetros de negativo, tolerancia de recepción, días de gracia y límites de ajuste por rol | Negativo apagado salvo necesidad expresa; el resto lo fija el negocio | acta INV, D4 | ☐ Sí ☐ No |
| CL-08 | Proveedores con código y costo por producto | Entregarlos | acta INV, D5 | ☐ Sí ☐ No |
| CL-09 | Límites de crédito y saldos iniciales por documento | Entregarlos junto con D-10 | actas CAT (D5) e INV (Q4) | ☐ Sí ☐ No |
| CL-10 | Nombre comercial, leyendas, pie, datos fiscales y logotipo del comprobante | Entregarlos antes de imprimir a clientes | h5 | ☐ Sí ☐ No |
| CL-11 | Modelo y conexión del lector y del cajón (la impresora: DEC-136 y DEC-142) | Informarlos y prestarlos para la prueba | h7 | ☐ Sí ☐ No |
| CL-12 | Disco o equipo destino del respaldo y quién guarda la clave de recuperación (frecuencia: DEC-121) | Disco externo o recurso de red; clave fuera del servidor, con dos responsables | acta IT-023 a 027 | ☐ Sí ☐ No |

### 3.2 Bloquean programación o la carga inicial

| Id | ¿Se hace o entrega? | Recomendación | Origen | Respuesta |
|---|---|---|---|---|
| CL-13 | ¿Tiene número propio de cliente y de proveedor, y cuántos hay? | Entregar la numeración y la cifra fuera del repositorio | IMP-P3, IMP-P14 | ☐ Sí ☐ No |
| CL-14 | Tipos de unidad y clasificaciones de clientes reales | Entregarlos antes de la carga | acta IT-023 a 027 | ☐ Sí ☐ No |

### 3.3 Procedimiento ante la caída del servidor (bloquea la salida a producción: lista de liberación 9.3)

Las recomendaciones son propuestas de esta hoja; el borrador no las traía. Nombres, minutos y plazos los fija el negocio.

| Id | ¿Se acepta lo siguiente? | Respuesta |
|---|---|---|
| P-1 | Nombrar responsable, suplente y contacto de soporte | ☐ Sí ☐ No |
| P-2 | Fijar los minutos de espera antes de vender a mano | ☐ Sí ☐ No |
| P-3 | Autorizar la venta manual en notas numeradas | ☐ Sí ☐ No |
| P-4 | Usar lista de precios impresa y fechada; sin precio o sin poder confirmar existencia o compatibilidad, no se vende | ☐ Sí ☐ No |
| P-5 | Sin descuentos en venta manual, salvo firma del responsable | ☐ Sí ☐ No |
| P-6 | Sin crédito, abonos, devoluciones ni cancelaciones sin sistema | ☐ Sí ☐ No |
| P-7 | Aceptar la pérdida máxima de un día (ya fijada, DEC-121) y la meta provisional de 4 horas, con equipo de reemplazo identificado | ☐ Sí ☐ No |
| P-8 | El responsable reconstruye lo perdido con comprobantes impresos, vales y notas | ☐ Sí ☐ No |
| P-9 | Al cliente que pide factura se le toman sus datos y se le factura después (confirmar con CO-33) | ☐ Sí ☐ No |
| P-10 | Cada cajero captura lo suyo en el turno abierto al volver, anotando la fecha real; la diferencia se explica con las notas | ☐ Sí ☐ No |
| P-11 | Se respeta el precio cobrado en la nota, con la autorización que pida el sistema | ☐ Sí ☐ No |
| P-12 | El responsable resuelve las capturas rechazadas, sin ajustes forzados | ☐ Sí ☐ No |
| P-13 | Fijar plazo de captura, conservación y formato de la nota | ☐ Sí ☐ No |

---

## 4. Descartadas: ya resueltas

### 4.1 Por una decisión

| Pregunta | Resuelta por |
|---|---|
| h1: ¿quien cobra recibe y aplica anticipos? | DEC-159, confirmada por DEC-163: la matriz da `ven.anticipo.recibir` (que cubre aplicar) a gerente, supervisor y cajero |
| h3: retención por desistimiento | DEC-133 (SPEC-VEN-003, N7: solo se devuelve) |
| PD1: anticipo sin cambio | DEC-188 |
| Elección del proveedor de timbrado (acta FIS, iteración H; CO-28) | DEC-189 (quedan abiertos la especificación, D-15, y el certificado, CO-35; h15 sigue en CO-20 y CO-21) |
| CO-8: piezas importadas | DEC-168 |
| h29 e IMP-P12: quién aporta los identificadores genéricos | DEC-115, punto 8; construido en IT-143 (la lista la confirma el contador, CO-34) |
| Acta IT-023 a 027: la PC de Taller ve clientes y catálogo | DEC-124 y DEC-128 |
| Acta IT-023 a 027: ¿CSV o Excel? | DEC-128 (solo CSV) |
| Acta IT-023 a 027 y P-7: frecuencia y pérdida máxima del respaldo | DEC-121 |
| h7: modelo y conexión de la impresora | DEC-136 y DEC-142 |
| Redondeo de la venta (acta CAT, D7) | DEC-142; la validación del contador queda en CO-24 |

### 4.2 Por trabajo ya hecho (sin decisión nueva)

IT-142, IT-143 e IT-145 a IT-149 estaban sin integrar en `main` al escribir esta hoja.

| Pregunta | Estado |
|---|---|
| h24: la factura en el historial del cliente | IT-136 |
| PD3: facturar sin vista previa | IT-132 (e IT-148) |
| PD4: aviso de 24 horas de la global | Hecho en IT-092; la emisión a mano se consulta en CO-15 |
| PD6: anticipos sin comprobante | IT-100 e IT-101 |
| Precisiones C2: objeto de impuesto en la global | Corregido en IT-092; queda la consulta CO-31 |
| Auditoría de dinero H1 y de inventario 1 y 4 a 7 | IT-145 e IT-142 |
| Fila, fichas A y C (sugerencia de compra; tarea fallida) | IT-146 e IT-147, con contrato del coordinador |
| Acta FIS, C5 y prioridad de C4 | C5 en IT-138; la demostración (C4) está en la fila del coordinador |

No se incluyen las precisiones técnicas T1 a T30, que resuelve el coordinador, ni las condiciones programables o documentales de las actas.

---

## 5. Texto para copiar: aceptar en bloque lo de bajo riesgo

Solo incluye lo marcado **(BR)**: documentación, alcance que se difiere, teclado y mediciones. Quedan fuera dinero, inventario, seguridad, fiscal, datos reales, procedimientos del negocio y la aceptación de olas.

```text
Acepto las recomendaciones de la hoja de decisiones del 2026-12-04 en estos puntos: D-16, D-24, D-25, D-26, D-27, D-28, D-29, D-30, D-31, D-32, D-33 y D-34. Es decir: F4 para consultar precio, con cotizar y facturar fuera de las teclas reservadas; FR-COM-010 y la antigüedad de FR-FIN-005 pasan a V1; en E1 las facturas se descargan e imprimen y el correo queda para después; acepto el adelanto del cambio de propietario de unidad; queda el AC-POS-03 de criterios de aceptación y se renombra el otro; el aviso de certificado queda continuo y se ajusta la especificación; confirmo que «verificar» exija la versión del comprobante; «verificar-datos» debe decir «parcial» mientras haya módulos sin revisar; se precisa BR-CORE-007 (instante universal, zona de la sucursal y versión del contrato del evento); ITurnos se construye cuando tenga consumidor; y se miden con volumen la ficha del cliente y la revisión diaria de devoluciones. Regístralo como decisión, con las solicitudes de cambio que correspondan. No acepto con esto ningún otro punto ni ninguna ola.
```

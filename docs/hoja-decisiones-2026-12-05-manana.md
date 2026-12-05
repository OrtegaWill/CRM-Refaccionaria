# Hoja de decisiones del dueño (2026-12-05, mañana)

**Resuelta: DEC-219 (H-28 a H-48).**

Continúa `docs/hoja-decisiones-2026-12-05.md` desde H-28 y no repite H-01 a H-27, que siguen abiertas. Fuentes: los
hallazgos del 2026-12-05 en `docs/hallazgos/`, las fichas y revisiones IT-302, IT-304, IT-327, IT-328, IT-330 e IT-331
(en sus ramas), SPEC-AUT-001 y, para H-39 a H-44, la cobertura de requisitos de E1. Elaborada por lectura de documentos, sin compilar. El estado de las ramas puede haber
cambiado. Nada aquí rige hasta que se decida y se registre en
`refaccionarias-platform/docs/00-governance/registro-decisiones.md`.

«Recomendación (mía)» marca las que propone esta hoja porque la fuente no traía una.

## 1. Decisiones suyas

### H-28. El vendedor no puede agregar el rol de cliente a un proveedor (AC-TER-01)
**Qué pasa:** el criterio de aceptación pide que, si un vendedor intenta dar de alta como cliente a quien ya es
proveedor, el sistema le muestre la ficha y le deje agregar el rol. Hoy responde «permiso denegado»: agregar un rol
exige el permiso de editar terceros. La matriz (`permisos.md` §3.1) da al vendedor ese permiso solo limitado (datos de
contacto, sin condiciones ni crédito) y el programa no se lo da. La prueba quedó omitida y el criterio no cuenta como
aceptado.
- **Opciones:** A) agregar el rol «cliente» se permite con el permiso de crear terceros, que el vendedor ya tiene; los demás roles y quitar roles siguen exigiendo editar · B) dar al vendedor el permiso completo de editar (abre también las demás rutas de editar, como roles y clasificaciones; es más que lo que dice la matriz) · C) cambiar el criterio: el vendedor ve la ficha y otra persona agrega el rol.
- **Recomendación (mía):** A: cumple el criterio sin abrir la edición.
- **Si no se decide:** AC-TER-01 sigue sin verificar y E1 no se puede aceptar completa.
- Origen: ficha y revisión IT-327.

### H-29. El permiso limitado de editar terceros no existe en el programa
**Qué pasa:** la matriz dice que vendedor, comprador y asesor editan datos de contacto de un tercero («L»), pero no
tienen el permiso: no pueden corregir ni un teléfono.
- **Opciones:** A) programar el permiso limitado (solo contactos y direcciones; sin condiciones, crédito, roles ni estado) · B) dejarlo fuera de E1 y anotarlo en `permisos.md`.
- **Recomendación (mía):** A, como iteración aparte; antes hay que precisar en la especificación qué campos entran.
- **Si no se decide:** esos roles dependen de un supervisor o administrativo para actualizar contactos, y la matriz sigue sin coincidir con el programa.
- Origen: revisión IT-327.

### H-30. Cerrar sesiones de otros y cerrar el acceso al cerrar turno
**Qué pasa:** un requisito confirmado (FR-CORE-006) pide que un administrador pueda cerrar la sesión de otra persona a
distancia, y DEC-085 dice que el acceso también termina al cerrar el turno. Ninguna especificación aprobada define cómo,
así que no se ha programado.
- **Opciones:** A) especificarlo y programarlo dentro de E1 · B) declararlo fuera de E1 con una solicitud de cambio; mientras tanto el acceso vence a las 10 horas, al cerrar sesión, y desactivando al usuario o revocando la PC.
- **Recomendación (mía):** B. Antes de A hay que definir qué es «cerrar el turno» para quien no opera caja.
- **Si no se decide:** queda un requisito confirmado de E1 sin construir ni excluido.
- Origen: hallazgos de sesiones y terminales, observación 2.

### H-31. Lectura del escáner directamente en «Cantidad»
**Qué pasa:** si el cursor está en «Cantidad» y se lee un código sin haber tecleado antes, el código puede entrar como
cantidad. IT-328 devuelve el foco a la búsqueda después de capturar, pero no cubre este caso.
- **Opciones:** A) dejarlo así; el vendedor lo ve y lo corrige · B) no aceptar como cantidad un número entero de 8 dígitos o más: avisar y dejar el texto seleccionado.
- **Recomendación (mía):** B. El umbral de 8 es una propuesta, no un dato del negocio; no detecta códigos más cortos.
- **Si no se decide:** sigue el riesgo de una línea con cantidad enorme, sobre todo si se permite vender en negativo con autorización.
- Origen: ficha y revisión IT-328.

### H-32. «1.250» en la importación de catálogo
**Qué pasa:** IT-302 ya rechaza `12,50` y `1,250.00`. En cambio `1.250` se lee como uno con veinticinco, correcto según
la regla de punto decimal. Quien quiso escribir mil doscientos cincuenta con punto de millares cargaría un precio mil
veces menor.
- **Opciones:** A) dejarlo: el punto siempre es decimal · B) en columnas de precio, error de fila si se escriben más de dos cifras después del punto, aunque sean ceros; el costo, que admite cuatro, no cambia.
- **Recomendación (mía):** B. Costo posible: archivos exportados con tres decimales en precio habría que corregirlos.
- **Si no se decide:** rige A y la simulación muestra 1.25 sin avisar.
- Origen: revisión IT-302, menor 3.

### H-33. Filas nuevas de un paquete de compatibilidad visibles antes de activarlo
**Qué pasa:** al cargar un paquete, las marcas, modelos, configuraciones, tipos y partes nuevas se crean de inmediato,
se ven antes de activar y descartar el paquete no las retira. Si una parte quedó con el tipo equivocado, el paquete
corregido se rechaza mientras no declare el tipo ya guardado.
- **Opciones:** A) aceptarlo en E1 y anotarlo en la especificación · B) ocultarlas hasta activar y retirarlas al descartar (iteración compleja, posiblemente con migración).
- **Recomendación (mía):** A para E1, dejando B anotada; una parte mal cargada habría que corregirla aparte.
- **Si no se decide:** la especificación conserva el pendiente y sus frases «lo cargado es invisible» no se pueden dar por cumplidas.
- Origen: SPEC-AUT-001 (apartado de DEC-213, C-01); revisión IT-303, observación 1.

## 2. Puntos técnicos que la fuente asigna al coordinador

No requieren respuesta suya. Se listan por si quiere decidirlos; si no, los resuelve el coordinador.

### H-34. Reenviar una venta o compra con clave nueva responde éxito, y el texto pide rechazo (H1 de idempotencia)
**Qué pasa:** en venta, cobro en caja, compra, recepción, corrección y devolución a proveedor, si llega otra vez el
mismo identificador con el mismo contenido pero otra clave, se devuelve lo guardado. Los documentos dicen que debe
rechazarse (409). No se duplica nada.
- **Opciones:** A) ajustar los documentos: mismo contenido devuelve lo guardado, contenido distinto se rechaza · B) cambiar el programa y las pruebas para rechazar siempre.
- **Recomendación:** A (la del hallazgo).
- **Si no se decide:** documentos y programa siguen contradiciéndose y la aceptación no tiene un criterio único.
- Origen: hallazgos de idempotencia, H1. En el mismo cambio conviene resolver «`Idempotency-Key` obligatorio» frente a «aceptado» (`catalogo-api.md:20`).

### H-35. Qué permiso se pide para consultar almacenes y ubicaciones
**Qué pasa:** la especificación de inventarios pide el permiso de administrar sucursal; el catálogo de la API y el
programa piden el de consultar existencias.
- **Opciones:** A) corregir la especificación · B) restringir el programa a administradores.
- **Recomendación:** A (la que sugiere el hallazgo).
- **Si no se decide:** queda la contradicción; el comportamiento no cambia.
- Origen: hallazgos de permisos y bitácora, observación 1.

### H-36. «Ver solo mis ventas»
**Qué pasa:** la especificación de venta dice que quien tiene consulta de alcance propio ve solo sus ventas, pero la
matriz usa para eso otro código de permiso que la lista de ventas no reconoce. Quien solo tenga ese permiso recibe un
rechazo; si además puede vender, funciona como se espera.
- **Opciones:** A) corregir la redacción de la especificación · B) hacer que la lista reconozca el permiso propio y filtre.
- **Recomendación (mía):** A si ningún rol sembrado tiene el permiso propio sin el de vender (no lo comprobé); si alguno lo tiene, B.
- **Si no se decide:** queda la diferencia documental y ese rol hipotético no puede listar.
- Origen: hallazgos de permisos y bitácora, observación 2.

### H-37. Surtir dos veces con reservas distintas
**Qué pasa:** al repetir el surtido de una reserva usando otra reserva del mismo producto, almacén y cantidad, se
devuelve el movimiento anterior: la segunda reserva sigue activa y quien llama cree que surtió. Hoy ningún flujo en
producción lo usa; el taller lo usaría.
- **Opciones:** A) guardar la reserva en el movimiento (columna y migración) y distinguirlas · B) dejarlo anotado.
- **Recomendación (mía):** A, antes de programar el consumo del taller.
- **Si no se decide:** queda como limitación escrita en el LEEME de inventarios y riesgo para E2.
- Origen: revisión IT-304.

### H-38. Código ajeno leído al recibir un traspaso
**Qué pasa:** si se lee un código que no pertenece al traspaso, queda a la vista, no suma nada y se puede confirmar la
recepción. En compras, en cambio, sí bloquea.
- **Opciones:** A) dejarlo como está; la diferencia física se registra como faltante o daño · B) bloquear la confirmación hasta descartar el código, como en compras.
- **Recomendación (mía):** A; el revisor lo da por aceptable y la especificación no pide bloquear.
- **Si no se decide:** rige A, con distinto trato en las dos pantallas.
- Origen: revisión IT-330.

## 3. No es decisión suya: trabajo programable

| Punto | Qué pasa | Qué sigue | Mientras tanto |
|---|---|---|---|
| Cierre de sesión con un cambio masivo sin respuesta (IT-331) | El cierre de sesión no avisa que el cambio de precios pudo aplicarse; si al volver se aplica de nuevo, el ajuste se suma dos veces | Que el cierre de sesión pregunte (opción recomendada por la revisión como iteración posterior, frente a dejarlo) | Lo mitigan la relectura de la tabla y la simulación |
| Contacto y dirección tras un fallo de red (IT-331) | Se puede cerrar el diálogo y se pierde la clave de repetición | Iteración chica | Revisar la lista antes de recapturar |
| Saldo a favor sin salida (IT-328, T3; revisión FALLA, ciclo 1) | Sin respuesta del servidor el diálogo no se puede cerrar sin recargar | Corregir en el ciclo 2; los otros diálogos cierran con confirmación | IT-328 no se fusiona así |
| Historial de concepto sin permiso de costo (IT-302, H9) | Funciona, pero cada página recorre toda la bitácora del concepto; la vuelta de más de 500 registros no está probada | Iteración aparte: pasar el filtro a la consulta de CORE y probarlo | Lento solo con historiales largos |
| Código de una PC pendiente revocada (sesiones, observación 1) | No se puede usar, pero figura sin usar; DEC-112 ya dice que revocar lo invalida | Anular el código al revocar y probarlo | Sin riesgo de activación |
| Simulación de importación (IT-302) | No avisa el cambio de unidad | Iteración tras IT-302 | Revisar unidades en el archivo |
| Recorridos AC-TER-01 (IT-327) | Las aserciones posteriores al rechazo nunca han corrido | Quitar la omisión y correrla al resolver H-28 | Criterio sin verificar |

## 4. Requisitos de E1 a medias (decisiones suyas)

Salen de `docs/aceptacion/COBERTURA-FR-E1-2026-12-05.md` (`main` en `2b5e2430`; cotejo por palabras clave y rutas, sin
ejecutar la aplicación). El cotejo dice que ninguna de las seis bloquea por sí sola el criterio de E1 («vender, facturar
y cuadrar inventario solo con el sistema»). **La que podría impedir cerrar E1 es H-40**, porque toca cuadrar inventario.
Si bloquea o no, lo decide usted.

### H-39. No se puede consultar el historial de accesos (FR-CORE-006)
**Qué pasa:** el programa tiene preparada la consulta de los accesos de un usuario, pero nadie puede verla: no hay ruta ni
pantalla. La especificación de núcleo no define esa ruta. El cierre remoto de sesiones del mismo requisito va en H-30.
- **Opciones:** A) enmienda corta a SPEC-CORE-001 y programar ruta y pantalla en E1 (el cotejo lo estima simple una vez enmendada) · B) declararlo fuera de E1 con una solicitud de cambio.
- **Recomendación (mía):** A; la enmienda debe decir qué permiso lo ve.
- **Si no se decide:** parte de un requisito confirmado de E1 queda sin construir ni excluir.
- Origen: cobertura E1, fila FR-CORE-006.

### H-40. Una diferencia de inventario no se ve en pantalla (FR-INV-005). Podría impedir cerrar E1
**Qué pasa:** cada día el sistema compara el saldo con la suma de movimientos y guarda el resultado, pero la diferencia
solo queda avisada en el registro del servidor. La especificación dice que un administrador recalcula el saldo, y no hay
ruta ni pantalla para ver el resultado ni para recalcular (duda T7 de SPEC-INV-001).
- **Opciones:** A) resolver T7 en la especificación y programar en E1 la consulta y el recálculo, con permiso y bitácora, sin editar movimientos (iteración compleja) · B) en E1 solo la consulta en pantalla; el recálculo después, con solicitud de cambio · C) dejarlo así y asignar a alguien que revise el registro del servidor, anotándolo en el acta.
- **Recomendación (mía):** A.
- **Si no se decide:** quien opera no se entera de una diferencia ni puede corregir el saldo desde el sistema; está en duda que E1 pueda «cuadrar inventario solo con el sistema».
- Origen: cobertura E1, fila FR-INV-005; SPEC-INV-001 §6 y §9, duda T7.

### H-41. La alerta de existencia bajo el mínimo no llega a nadie (FR-INV-008)
**Qué pasa:** al cruzar el mínimo el sistema genera el aviso interno, pero ningún módulo lo recibe. Solo se ve si alguien
consulta el reporte «por agotarse» o la sugerencia de resurtido. SPEC-INV-002 dice que compras y CRM lo consumen, y sus
especificaciones no definen cómo ni en qué pantalla.
- **Opciones:** A) anotar en la especificación que en E1 basta el reporte y la sugerencia · B) especificar y programar en E1 un aviso en pantalla (hay que definir quién lo ve y dónde).
- **Recomendación (mía):** A, con alguien encargado de revisar el reporte.
- **Si no se decide:** el requisito pide alerta y no la hay; queda sin cumplir ni excluir.
- Origen: cobertura E1, fila FR-INV-008.

### H-42. No hay lista de productos de baja rotación (FR-INV-015)
**Qué pasa:** existe la lista de productos sin movimiento, no la de baja rotación. SPEC-INV-002 no define qué es «baja
rotación» (duda N6).
- **Opciones:** A) declararlo V1 con una solicitud de cambio; en E1 queda «sin movimiento» · B) que el negocio defina qué es baja rotación, especificarlo y programarlo en E1.
- **Recomendación (mía):** A; la definición es un dato del negocio y no la propongo.
- **Si no se decide:** queda parte de un requisito confirmado de E1 sin construir ni excluir.
- Origen: cobertura E1, fila FR-INV-015; SPEC-INV-002, duda N6.

### H-43. La cotización se imprime, pero el sistema no la envía (FR-VEN-001)
**Qué pasa:** el requisito dice «imprimir o enviar». Hay «Descargar PDF»; no hay envío por correo ni mensajería, y
SPEC-VEN-002 no lo menciona.
- **Opciones:** A) en E1 basta descargar el PDF y mandarlo a mano; anotarlo en la especificación · B) envío desde el sistema (requiere especificación y definir el medio).
- **Recomendación (mía):** A.
- **Si no se decide:** queda abierto si el requisito está cumplido.
- Origen: cobertura E1, fila FR-VEN-001.

### H-44. El cambio por otro producto se hace en dos pasos (FR-VEN-010)
**Qué pasa:** se hace una devolución con saldo a favor y luego una venta nueva que lo aplica. El cotejo dice que la
especificación no lo define; al revisar para esta hoja, SPEC-VEN-003 sí dice que el cambio no es una operación aparte,
sino esos dos pasos en el mismo acto de la terminal. La ruta y el botón para aplicar el saldo aparecen en el código (no se
ejecutó). El saldo a favor exige cliente identificado y el módulo de finanzas; «público en general» solo tiene reembolso.
Las condiciones de devolución siguen en H-26 (DP-20).
- **Opciones:** A) dar por cumplido el cambio con esos dos pasos y anotarlo en el acta y en la cobertura · B) pedir una sola operación de cambio (solicitud de cambio a SPEC-VEN-003; iteración compleja).
- **Recomendación (mía):** A, sujeta a probarlo en el recorrido de aceptación.
- **Si no se decide:** la fila sigue como «a medias» aunque la especificación aprobada describa los dos pasos.
- Origen: cobertura E1, fila FR-VEN-010; SPEC-VEN-003, «Resolución».

### H-45. Revertir un abono después de devolver toda la venta (dinero, defecto alto)

- **Qué pasa:** venta a crédito, abono de 500, devolución total que deja saldo a favor y luego reversa de ese abono: el cliente queda debiendo 500 y además con 500 a favor.
- **Opciones:** A) rechazar la reversa mientras exista una devolución que convirtió ese abono en saldo a favor, y decir por qué. B) permitirla y compensar automáticamente el saldo a favor; si ya se usó o se reembolsó, rechazarla.
- **Recomendación (mía, sin fuente en la especificación):** A, es la más conservadora.
- **Si no se decide:** el defecto sigue y no se programa. Debe corregirse antes de operar con dinero real.
- Origen: `docs/hallazgos/2026-12-05-anticipos.md`, A1.

### H-46. Conteo físico: una venta después de contar sale como sobrante (inventario, defecto alto)

- **Qué pasa:** hay 10; a las 9 se cuentan 10; a las 10 se venden 2; a las 11 se cierra. El sistema calcula +2 y al autorizar queda en 10 con 8 en el anaquel. Con una entrada sale un faltante falso. El programa cumple la especificación: lo que está mal es la regla.
- **Opciones:** A) cambiar SPEC-INV-002 para contar solo los movimientos entre la apertura y la captura de cada línea (y precisar el caso del producto agregado durante la captura). B) dejar la regla y exigir en el procedimiento que no se venda lo que se está contando.
- **Recomendación (mía):** A.
- **Si no se decide:** el defecto sigue; un conteo con la tienda abierta puede dejar existencias equivocadas.
- Origen: `docs/hallazgos/2026-12-05-conteos.md`, C-1.

### H-47. Precio convenido sin precio en lista: ¿con o sin impuesto? (antes del taller)

- **Qué pasa:** una línea con precio convenido (por ejemplo, mano de obra) que no tiene precio en lista toma la forma de la empresa, aunque el resto del documento use la otra. IT-342 deja esas líneas fuera de su rechazo; hoy ningún módulo las envía.
- **Opciones:** A) el precio convenido toma la forma de la lista del documento. B) toma siempre la forma de la empresa y se rechaza el documento mezclado. C) quien envía el precio convenido declara su forma.
- **Recomendación (mía):** C, porque el importe no cambia de significado sin que nadie lo diga.
- **Si no se decide:** nada se bloquea en la primera entrega; debe resolverse antes de programar el taller.
- Origen: `docs/iteraciones/IT-342-revision.md` (rama de IT-342).

### H-48. La autorización de crédito excedido no queda ligada al cliente (dinero, defecto alto)

- **Qué pasa:** se aprueba el excedente para un cliente; si antes de confirmar se cambia a otro, con la misma venta e importe, la aprobación se usa y la deuda queda al segundo. Confirmado con prueba (IT-353, detenida).
- **Opciones:** A) el identificador de documento de la autorización pasa a ser una huella de venta y cliente (como en DEC-147); cambia solo finanzas y precisa SPEC-FIN-001 (línea 78) y SPEC-VEN-001 §6.1. B) huella opcional en la petición de autorización del núcleo, con migración.
- **Recomendación (del programador y mía):** A.
- **Si no se decide:** no se corrige. Debe resolverse antes de operar con crédito real.
- Origen: `docs/hallazgos/2026-12-05-autorizaciones.md` A-1; ficha IT-353 (rama `iter/IT-353-autorizacion-cliente`).

## Texto de aceptación (para copiar)

Cubre solo H-28 a H-48; H-01 a H-27 se responden con la hoja anterior. Para cambiar alguno, sustituya su letra antes de
enviar. Si prefiere dejar los técnicos al coordinador, borre H-34 a H-38.

> Decido sobre la hoja de decisiones del 2026-12-05, mañana (`docs/hoja-decisiones-2026-12-05-manana.md`): H-28 A,
> H-29 A, H-30 B, H-31 B, H-32 B, H-33 A (para E1), H-34 A, H-35 A, H-36 A (B si algún rol sembrado tiene la consulta
> propia sin el permiso de vender), H-37 A, H-38 A, H-39 A, H-40 A, H-41 A, H-42 A, H-43 A, H-44 A, H-45 A, H-46 A, H-47 C y H-48 A. Regístralo como
> decisión. No acepto con esto ningún otro punto.

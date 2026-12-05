# Ola nocturna del POS (PR 144 a 162, 4 al 5 de diciembre) — Reporte del aprobador

- **Fecha:** 2026-12-05, 03:04 a 03:30 (CST). **Versión:** `origin/main` en `0249d814`, worktree `/root/wt/demo-noche`, sin cambios ni commits.
- **Posterior al reporte:** el dueño del producto aceptó y aprobó la ola el 2026-12-05 (DEC-223). La aceptación del cliente de validación sigue pendiente.
- **Veredicto interno: APROBADA POR TRAZABILIDAD, CON CONDICIONES.** **No es aceptación:** la aceptación final sigue pendiente de Ortega y del representante del cliente de validación. Este reporte no firma por ninguno.
- **Método:** fichas y revisiones (`docs/iteraciones/`), matriz (`09-testing/matriz-trazabilidad.md`, «Verificación de IT-243 a IT-286»), actas `OLA-POS-2-2026-12-04.md`, `OLA-POS-2-demo-2026-12-04.md` y `POS-H8-vivo-2026-12-05.md`, y la CI de los 19 PR (todos con sus comprobaciones en verde, Linux y Windows). Una demo corta con datos ficticios solo de lo que no se había visto en vivo.

## Qué queda aprobado por trazabilidad

| Tema | Iteraciones | Especificación y prueba | Demo en vivo |
|---|---|---|---|
| Límite de 30 s y sonda de la clave en caja, venta, abono y reversa (DEC-214) | IT-251, 267, 273, 285 | SPEC-CORE-002 §5.1; `SondaDeClaveSinCuerpoPruebas.cs`, `sonda-de-clave.spec.ts`, `llamar-api.spec.ts`; revisiones PASA (IT-285 con DEC-170) | Acta H8 (casos A a G) y esta demo (paso 4) |
| Reversa de abono desde la pantalla | IT-283 | BR-FIN-003, BR-CORE-002; `ReversaDeAbonoPorCajaPruebas.cs`; PASA (DEC-170) | Acta H8, complemento R1 a R6 |
| Venta no presenta como venta lo recuperado de un abono o una reversa | IT-284 | `venta-mostrador.spec.ts`, `envio-sin-respuesta.spec.ts`; PASA | Esta demo (paso 4) |
| Hora del comprobante y fechas por día del equipo (DEC-218) | IT-278, 280, 282 | BR-VEN-007, BR-CORE-007; `comprobante.spec.ts`, `estado-cuenta.spec.ts`, `regla-formulario.spec.ts`, `kardex.spec.ts`; PASA | Esta demo (pasos 1 a 3) |
| Saldos iniciales en cartera, abono y reportes | IT-263, 277, 281 | SPEC-FIN-001 §14; `consultas-fin.spec.ts`, `ReportesDeCajaYCarteraPruebas.cs`, `SaldosInicialesPruebas.cs`; PASA | Solo pruebas |
| Compras: dañadas, último costo y almacén en la autorización (DEC-216, DEC-217) | IT-259, 271, 279 | BR-COM-002, BR-CORE-004, FR-COM-001; `DanadosYUltimoCostoPruebas.cs`, `compra-detalle.spec.ts`; PASA (DEC-170) | Solo pruebas |
| Consulta histórica con el módulo apagado (DEC-212, D-12) | IT-252, 260, 261, 262 | `LecturaHistorica*Pruebas.cs` en 9 módulos, con la lista exacta de rutas aprobadas; PASA | Solo pruebas |
| Lo demás de la ola (SYN límites, INV almacén con negativos, CAT bitácora, instalador, FIS volumen) | IT-245, 246, 248, 258, 270, 286 | Filas de la matriz IT-289; PASA | Solo pruebas |

Alcance: cada PR corresponde a su ficha; no se halló funcionalidad fuera de especificación. Las desviaciones de negocio pasaron por DEC-216 a DEC-218 (bajo la delegación DEC-215), no por solicitud de cambio: ver «Decide el dueño».

## Demo corta (servidor Release, puerto 18971, base propia `demo_noche_vivo` en `plataforma-mysql-pruebas`, Chromium con zona `America/Mexico_City`)

| Paso | Resultado | Evidencia |
|---|---|---|
| 1. Hora del comprobante impreso | **Pasa** | Cobro a las 03:15:49 locales: el comprobante dice «Fecha: 2026-12-05 03:15» (antes salía la hora UTC, +6 h). Original con `copia=false` |
| 2. Estado de cuenta | **Pasa** | Tres ventas a crédito y abonos de 100, 40 y 25 con fecha 2026-12-05 (día local; en UTC ya era el mismo día, sin cruce). Saldo 183.00 y, tras la reversa de 25, 208.00 con el renglón «Reversa de abono»; vencen 2027-01-04 (30 días) |
| 3. Vigencia «hasta» incluye el día | **Pasa** | Regla ficticia de 10 % «desde 2026-12-05 hasta 2026-12-05»: la pantalla manda `06:00:00Z` a `2026-12-06T05:59:59.999Z`, se guarda así y a las 03:24 locales la venta aplica el 10 % (total 104.40) |
| 4a. Reversa que no llega | **Pasa con observación** | Aviso a los **31 s** (plazo nuevo). Tras recargar, Abonos dice «Hay una reversa de abono de la que no se sabe si quedó registrada…». Al abrir «Revertir»: sonda `POST /pos/reembolsos` sin cuerpo, 400, y «La reversa anterior no quedó registrada: no se devolvió dinero. Puedes revertir el abono». Venta ya no habla de ella; el corte no queda bloqueado |
| 4b. Reversa que llega | **Pasa** | Servidor responde 201 y se corta. Tras recargar, el abono sale «Revertido» y un solo pago de −25.00; el aviso de Abonos desaparece en la siguiente visita; Venta sin «folio .»; corte no bloqueado |

Base al terminar: 1 reversa (201) y 1 sonda (400) en `core_idempotencia`; ningún duplicado ni 5xx.

## Condiciones (no son hechos aceptados)

| # | Qué | Costo o riesgo | Quién |
|---|---|---|---|
| C1 | El panel de la reversa sin respuesta todavía dice «No sabemos si el **cobro** quedó registrado… No vuelvas a **cobrar**» (pendiente ya anotado en IT-285) | Confunde al cajero; iteración chica de textos | Coordinador |
| C2 | En 4b, la primera vista de Abonos tras recargar muestra a la vez «Revertido» y el aviso de reversa sin confirmar, y ese abono ya no tiene «Revertir» para resolverlo; se aclara solo al volver a entrar | Menor; mismo paquete de C1 | Coordinador |
| C3 | Matriz: la fila de la sonda dice que IT-285 no está en `main`; ya está (PR 162). Encabezado de la ficha IT-251 sin actualizar | Documental | Coordinador |
| C4 | Sigue fuera de `main`: IT-288 (repetir la reversa de una carga sin partidas vivas, T2 de IT-281), IT-287 (N-11), IT-268 (aviso de vencimiento) e IT-257 | No bloquean la caja; se aceptan aparte | Coordinador |
| C5 | Sin semilla del motivo `reversaAbono` (N5): sin alta manual no se puede revertir | Dato del negocio | Ortega |
| C6 | Sin probar en vivo: impresión en papel e impresora real, las 24 h y la espera de autorización (C2/C3 de H8), otra persona u otra pestaña | Solo pruebas automáticas | Coordinador |
| C7 | En la regla de descuento, buscar por código `BAL-001` no listó la pieza; por nombre sí (no concluyente, una sola corrida) | Revisar antes de la demo con el cliente | Coordinador |
| C8 | Pruebas de volumen (IT-286, IT-173) no corren en la CI | Medición local solamente | Coordinador |

## Decide el dueño (ratificar o revertir)

1. **DEC-215:** la delegación vence hoy a las 8:00. Revisar las aprobaciones anotadas «bajo DEC-215».
2. **DEC-216:** la tolerancia de recepción también cubre el exceso con dañadas; el exceso incluye dañadas; cuentan las dañadas anotadas antes del cambio.
3. **DEC-217:** la autorización de recibir de más queda ligada también al almacén de destino; las ya aprobadas y sin usar se piden de nuevo.
4. **DEC-218:** «desde D» a las 00:00 y «hasta D» todo el día, en la hora del equipo (supuesto: el equipo está en la zona de la sucursal). Las reglas guardadas antes conservan su hora y se recapturan si su último día debía contar.

## Guion de prueba para el dueño (10 minutos, datos ficticios)

1. Abrir turno con 500. Vender una pieza de contado e imprimir: la hora del comprobante es la del reloj de la PC.
2. Vender tres piezas a crédito a un cliente con línea y abonar 100, 40 y 25. Crédito, Estado de cuenta: fechas de hoy y saldo 183.
3. Ventas, Reglas de descuento: regla del 10 % con «desde» y «hasta» de hoy. Vender la pieza: aplica el 10 %. Mañana ya no debe aplicar.
4. Revertir el abono de 40 y desconectar el cable de red antes de autorizar: a los 30 s avisa. Reconectar y recargar: Abonos avisa; al abrir «Revertir» dice si quedó o no. Repetirla: una sola reversa en el estado de cuenta.
5. Cerrar el turno: el efectivo esperado cuadra con fondo + ventas de contado + abonos − reversas.

## Evidencia y limpieza

Guiones `noche.mjs`, `orquestador.mjs`, `caso.sh`; resultados `pw/resultado-noche-r1.json` a `r5.json` (las corridas r1 y r2 fallaron por el guion, que no cerraba el diálogo de cobro; r3 a r5 completas), capturas en `fotos/` y bitácoras, en `/tmp/claude-0/s/109328102040/scratchpad/demo-noche/` (temporal; el coordinador decide si se conservan).

Limpieza: sin procesos ni contenedores propios. Base `demo_noche_vivo` y sus dos cuentas borradas; copia compilada de la aplicación borrada. `plataforma-mysql-pruebas` no se reinició.

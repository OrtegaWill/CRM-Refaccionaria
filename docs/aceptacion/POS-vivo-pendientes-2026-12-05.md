# POS — Pendientes en vivo (C6 y C7 de la ola nocturna; no probados de H8)

- **Fecha:** 2026-12-05, 04:47 a 05:38 (CST). **Versión:** `origin/main` en `f6ca9d86` (sin IT-291 / PR 167), worktree `/root/wt/demo-pos-c`, sin cambios de código ni commits.
- **Quién:** un agente. **No es aceptación:** la aceptación final sigue pendiente de Ortega y del representante del cliente de validación. Este documento no firma por nadie.
- **Entorno:** servidor en Release (puerto propio 18983), base propia `demo_posc_vivo` y dos cuentas propias en `plataforma-mysql-pruebas`, aplicación compilada con las banderas del recorrido, Chromium (Playwright 1.56), datos ficticios de `sembrar.mjs` más un motivo ficticio de reversa de abono.
- **«Sin respuesta»:** el navegador retiene el primer `POST` con cuerpo. «Llega»: el servidor lo procesa y la respuesta no se entrega. «No llega»: nunca sale.

## Resumen

| Caso | Resultado |
|---|---|
| (a) Otra persona en el mismo navegador | **Pasa** |
| (a) Otra pestaña de la misma persona | **Pasa lo de la clave, con dos hallazgos** (H1 y H2) |
| (b) Autorización (428) tras respuesta perdida o durante la espera | **Pasa con observaciones** |
| (c) C7, regla de descuento | **Falla confirmada** con Enter inmediato |
| 24 h | **Pasa, solo simulado** en el navegador |

## (a) Otra persona y otra pestaña

| Caso | Observado |
|---|---|
| A4. Cobro de venta que no llega; entra `cajero2` | No ve aviso (Venta solo pide abrir turno), no consulta ni sondea y la anotación sigue. Al volver `cajero1`: consulta 404, sonda 400, «El cobro anterior no quedó registrado» |
| A5. Abono de 15 que llega; entra `cajero2` | No ve nada en Abonos y no consulta. `cajero1`: aviso «Envío sin confirmar»; al abrir «Registrar abono», consulta del pago 200 y «Abono registrado» con su folio |
| A1, A2. Cobro de venta en vuelo (no llega / llega) y segunda pestaña | La segunda no consulta ni sondea; el corte queda bloqueado en ella |
| A7. Se cierra la pestaña dueña (no llega) | Recién cerrada: «Otra pestaña tiene un cobro en curso. Termínalo allá…», aunque ya no existe. Pasados los 3 minutos: consulta 404, sonda 400, «no quedó registrado» |
| A8. Venta sin respuesta en la pestaña 1; la pestaña 2 vende | La 2 muestra el aviso pero **deja cobrar** (S1V-000008, 201). La 1, tras recargar: sonda 400, «no quedó registrado» |
| A3. Abono en vuelo y segunda pestaña | La lista avisa «Hay un abono del que no se sabe… Abre «Registrar abono» para consultarlo antes de cobrar otro». El formulario **no muestra aviso ni consulta**, con «Cobrar abono» habilitado, también recién cerrada la pestaña 1. Corte bloqueado |
| A6. Igual, abono de 12 que llega; la pestaña 2 registra otro de 12 | **Aceptado:** dos abonos de 12.00 del mismo cliente (S1A-000006 y S1A-000007). El primero se reconoció después (A5, pasados los 3 minutos) |
| B3 (parte). Reversa esperando autorización; segunda pestaña | «La reversa de este abono está en curso en otra pestaña», botón deshabilitado; Venta avisa de la otra pestaña, corte bloqueado y sin sonda |

## (b) Espera de autorización (428), con reversa de abono

| Caso | Observado |
|---|---|
| B1. Se pierde la respuesta 428; «Consultar» | Consulta 404, sonda 400, «La reversa no quedó registrada». Al revertir de nuevo, 428, autorización y 201 |
| B2. Se pierde el 428; «Reintentar con los mismos datos» | Vuelve el diálogo, se autoriza, 201 |
| B3. Diálogo abierto unos 70 s | No vence el plazo de 30 s y no hay sonda; al autorizar, 201 |
| B4. Recarga con el diálogo abierto | Aviso en Abonos; al reabrir: consulta 404, sonda 400, «La reversa anterior no quedó registrada». Al repetir, 428 con **la misma solicitud**, autorización y 201 |
| B5. «Esperar a otra persona» | El panel explica que la solicitud queda pendiente; la anotación se borra y el corte no queda bloqueado. La solicitud queda `pendiente`. No se probó aprobarla desde la bandeja y volver a guardar |

Antes de los casos D, en la base: 4 reversas (201), ningún pago compensado dos veces, 4 autorizaciones `usada` y 1 `pendiente` (la de B5). Saldo final del estado de cuenta del cliente ficticio: 395.00 (464 de cargos menos 69 de abonos vigentes).

## (c) C7: regla de descuento, «Buscar producto»

| Variante | Petición al catálogo | Lista |
|---|---|---|
| `BAL-001` sin Enter | Sí | La pieza |
| `BAL-001`, esperar 900 ms y Enter | Sí | La pieza |
| `BAL-001` y Enter inmediato (dos veces) | **Ninguna** | **Vacía**; un segundo Enter tampoco |
| `BAL-001` tecleado como escáner y Enter | **Ninguna** | **Vacía** |
| `Balata` y Enter inmediato | **Ninguna** | **Vacía** |

No depende del código: es el Enter antes de los 250 ms. Coincide con el diagnóstico de IT-291. **Falta repetirlo con el PR 167.**

## 24 horas (simulado)

Sin tocar código: con la sesión cerrada se restaron horas a `enviadoEn` y `latido` de la anotación en `localStorage`. La clave del servidor **no** se hizo caducar.

| Caso | Observado |
|---|---|
| 25 h, no llega | Consulta 404, **sin sonda**, «El cobro anterior no quedó registrado» |
| 25 h, llega | Consulta 200, «sí quedó registrado (folio S1V-000007). No se cobró de nuevo» |
| 23 h, no llega (control) | Consulta 404 y sonda 400 |

## Hallazgos para el coordinador (no se corrigió nada)

1. **H1 (dinero):** desde una segunda pestaña se puede registrar otro abono del mismo cliente mientras el primero no tiene respuesta; el formulario no avisa (A3, A6). En venta hay aviso pero se puede cobrar (A8). El bloqueo es por documento; falta decidir si eso basta.
2. **H2:** cerrada la pestaña dueña, la otra sigue diciendo hasta 3 minutos que hay un cobro «en curso» allá (A7) y no ofrece consultarlo; en Abonos, el texto manda abrir un formulario que en ese lapso no consulta.
3. **Menor:** tras una respuesta 428 perdida queda en el panel «No hay conexión con el servidor» junto al «no quedó registrada» o detrás del diálogo de autorización (B1, B2).
4. **C7:** abierto en `main` hasta fusionar IT-291.

## Sin cubrir

Impresión en papel e impresora real (resto de C6); caducidad real de la clave en el servidor y los 7 días del diario; aprobación desde la bandeja (B5); respuesta 500 con el original retenido durante la sonda; otra persona con una venta que sí llegó.

## Incidencias y evidencia

- A las 05:32 `plataforma-mysql-pruebas` aparecía recién reiniciado («Up 44 seconds»), **no por esta prueba**; una corrida falló al iniciar sesión (500 sin conexión a MySQL) y se repitió completa.
- Otras corridas fallidas fueron del guion. Cada corrida usa un navegador nuevo. En D1 a D3 de la corrida r6 el guion salía de Venta antes de leer el aviso; D1 y D2 se repitieron en r7.
- Guiones (`posc.mjs`, `orquestador.mjs`, `caso.sh`, `ver.py`), resultados `pw/resultado-posc-r1.json` a `r7.json`, capturas en `fotos/` y bitácoras, en `/tmp/claude-0/s/109328102040/scratchpad/demo-pos-c/` (temporal).
- **Limpieza:** servidor y contenedor propios detenidos; base y cuentas `demo_posc_*` borradas; lo compilado, borrado. `plataforma-mysql-pruebas` no se reinició ni se detuvo.

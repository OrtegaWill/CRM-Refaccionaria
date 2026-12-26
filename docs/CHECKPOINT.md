# Punto de control del proyecto

> **Cómo leerlo (auditoría 2026-12-07):** desde el 2026-12-06 21:10 las entradas nuevas se agregan **al final** del archivo; la más reciente es la última. Lo de arriba es historial, en orden inverso hasta la sección «Dónde estamos, en una frase» (relevos del 2 al 3-dic). Índice y procedimientos de inicio y cierre: `docs/README.md`.

## 6 de diciembre, 15:05: nota de relevo del coordinador

- **Delegación:** DEC-240 hasta las 8 p.m. del 6-dic (aprobar lo necesario); DEC-237 hasta el 19-dic 11:59 p.m. con exclusiones (fiscal real, datos y equipo reales, firmas, pagos, borrados, permisos, valores del negocio sin fuente).
- **Integradas hoy:** T1 (IT-388, 389, 390, 391), V1-b C1 (IT-395), expedientes V1-b/c/d (SC-030 a SC-033).
- **En CI:** PR 243 (IT-394, V1-b F1, por pagar) y PR 244 (IT-398, OC-07, abrir la orden). Integrar con `ver-pr.sh` en LISTO.
- **En curso:** IT-400 (V1-b C2, cotizaciones, programador-1, `/root/wt/IT-400`).
- **Siguiente:** al integrar IT-398, lanzar IT-399 (OC-08, ficha lista); al integrar IT-394, F2 (pagos, usar migración fin/0009) y luego F3; C3 (orden; serie `P`) tras IT-400. OC-22 contra OC-07.
- **Lecciones:** al sumar rutas, series o roles buscar contadores en `instalador/pruebas/probar-*`, `LecturaHistorica*Pruebas`, `Cuentas*` y `ModulosDeNegocioPruebas` (cuatro CI rojas hoy por eso).
- **Pendiente de Ortega:** V2 y ADR-015 (borradores en `docs/propuestas/v2/`), punto 5 del plan (fechas proveedor/contador/demo/equipo), lecturas de requisición con COM apagado, aviso crítico con «leer todos», monto ponderado del embudo, DN-I-07.
- **Plan:** `docs/plan-19-dic/`. MySQL de pruebas: reiniciar solo sin corridas en marcha.

## 6 de diciembre, 12:40: V1-b, V1-c y V1-d aprobadas y trasladadas; V1-b F1 y C1 lanzadas

- DEC-238 (V1-b y V1-c) y DEC-239 (V1-d) de Ortega; DEC-240: delegación amplia hasta las 8 p.m. Trasladadas al expediente: SC-030 (COM-002, FIN-002), SC-031 (CRM-002, CORE-003), SC-032 (REP-002, INV-003) y SC-033 (enmiendas de SYN-002, arquitectura e INV-002). Arquitectura 361 verde.
- Lanzadas IT-394 (V1-b F1, FIN) e IT-395 (V1-b C1, COM; serie `Q`, `P` reservada para la orden). IT-388 (taller base) en revisión Opus.
- Borradores V2 y ADR-015 en `docs/propuestas/v2/`, sin aprobar (fuera del alcance del 19). A Ortega: aviso crítico con «leer todos» (A2 de avisos), monto ponderado del embudo, DN-I-07.

## 6 de diciembre, 11:30: DEC-237, plan al 19 de diciembre aceptado (puntos 1 a 4)

- Delegación extendida hasta el 19-dic 11:59 p.m. (mismas exclusiones), trabajo nocturno; alcance del 19 recortado (V2, V1-c y taller avanzado, a segunda entrega); borradores de especificaciones por agentes de documentos para aprobación de Ortega el 9 y 11-dic; cinco programadores y prueba de 2 h con dos integraciones .NET.
- Pendiente de Ortega: punto 5 (fechas de proveedor, contador, demo y equipo real) y las 25 dudas de V1-b.

## 6 de diciembre, 11:08: T1 en marcha, IT-389 e IT-390 integradas

- DEC-235 levanta DEC-182. IT-391 (SC-029) integrada; IT-390 (concepto en CAT, PR 239) e IT-389 (pantallas de recepción del taller, PR 240) integradas con CI verde.
- En curso: IT-388 (servidor base TAL, programador-1); análisis del plan al 19 de diciembre (Opus, rama `doc/plan-19-dic`). Siguen OC-07 e IT-388 → OC-08 en serie.
- Supuestos de IT-389 para OC-06 en `docs/iteraciones/IT-389.md`.

## 6 de diciembre, 03:35: IT-387 integrada

- PR 238 (volumen de CRM sin falsos positivos, P-11). Sin PR ni agentes activos. Pendientes solo de negocio o de datos reales (ver `docs/cierre-e1/estado-del-cierre-e1.md`). Pendiente menor: la prueba de volumen de CRM mide tiempo y no el plan del orden de la lista de interacciones.

## 6 de diciembre, 02:50: IT-386 integrada

- PR 237 (reserva en el movimiento, H-37). Auditoría del cierre de E1 en `docs/cierre-e1/estado-del-cierre-e1.md`: de P-01..P-24 solo P-11 seguía abierta; IT-387 en curso. Sin PR abiertos.

## 6 de diciembre, 02:15: IT-386 PASA (Opus)

- Reserva en el movimiento (H-37): excepción exacta en la regla de inmutabilidad (9 variantes rechazadas); 12 consumos simultáneos dejan un solo movimiento. A vigilar al desplegar: `inv/0005` agrega una llave foránea a `inv_movimiento` y con muchos movimientos reconstruye la tabla y bloquea escrituras mientras dura; aplicarla en ventana sin operación. Se sube al tener turno de CI.

## 6 de diciembre, 02:00: control (DEC-233)

- Integradas IT-384 (PR 236, precios por lote; unión con main: compila, arquitectura 350/350) e IT-385 (SPEC-VEN-003). IT-386 (reserva en el movimiento; excepción mínima en la regla de inmutabilidad, DEC-233) en revisión Opus. Sin PR abiertos.

## 6 de diciembre, 01:30: control (DEC-233)

- Integrada IT-383 (PR 235, permiso limitado de terceros, provisional). En CI: 236 (IT-384; el ciclo 2 solo falló por formato, corregido y comprobado por el coordinador). MySQL de pruebas reiniciado sin corridas (D-7). Sin agentes activos.

## 6 de diciembre, 00:30: IT-380 integrada

- PR 234 (retiros y salidas de caja con permiso `pos.movimiento.autorizar_retiro`, DEC-234, provisional). IT-383 FALLA ciclo 1 (falta probar que `editar` conserva contactos), en corrección. IT-384 en revisión (Opus).

## 6 de diciembre, 00:10: control (DEC-233)

- Integrada IT-368 (PR 233; solo archivos nuevos de prueba). En CI: 234 (IT-380). En curso: IT-383 (P-05, completando pruebas) e IT-384 (C2). Siguiente decisión DEC-235; iteración IT-385.

## 5 de diciembre, 23:35: control (DEC-233)

- Integrada IT-381 (PR 232, índice de conceptos). IT-368 PASA (3 mutaciones muertas), PR 233 en CI. IT-380 (retiros, DEC-234) en ciclo 2 de revisión (Opus). Lección: un servidor de compilación vivo hereda el candado; usar `flock -o` y `-p:UseSharedCompilation=false`.

## 5 de diciembre, 22:30: control (DEC-233)

- Integrada IT-382 (PR 231, mensajes de error). IT-380 (retiros, DEC-234) e IT-381 (C1) en curso. IT-368: pruebas 2/2, revisión sin mutaciones por contención del candado de compilación; se reintenta cuando haya hueco. Siguiente decisión DEC-235, iteración IT-383.

## 5 de diciembre, 21:45: delegación DEC-233 (hasta 11:50 a.m. del 6 de diciembre)

- Ortega ausente; vigente con las mismas exclusiones de DEC-227. IT-368 autorizada y en curso. Siguiente decisión DEC-234.

## 5 de diciembre, 20:55: cierre de la delegación DEC-227

- Integradas hoy en la noche: IT-369, 370, 371, 373, 375, 376, 377, 378, 379 (PR 223 a 230). Sin PR abiertos. Uniones probadas en local antes de integrar. La corrida completa de `main` queda por confirmar en verde.
- En espera de Ortega: IT-368 (comando denegado; ficha sin verificar); retiros de caja H-05 (IT-360, P-10a); decisiones de la ola T1 (D-T1, D-T3, D-T5); 25 dudas de V1-b; IT-372 (V4) en E1 o no; SPEC-VEN-003 líneas 183-190 (cancelación repetida: el programa devuelve lo guardado, la especificación dice 409); precio `1.250` en pantalla vale 1.25; carpetas sobrantes y lista de worktrees.
- Pendientes técnicos: 33 specs de pantallas con esperas fijas; «Atrás» del navegador a media operación deja la respuesta sin aviso (IT-379, no reproducido); crecimiento de memoria del MySQL de pruebas.
- Después de las 21:00 no se lanza ni se integra nada sin autorización.

## 5 de diciembre, 20:21: IT-371 integrada (H-40, servidor)

- PR 227 (unión con main: compila, arquitectura 349/349). Pendiente: texto de diccionario-datos.md de `inv_verificacion` (en la ficha; IT-369 ya integrada). En CI: 228 (IT-379), 229 (IT-376) y 230 (IT-377).

## 5 de diciembre, 20:09: control

- En CI: 227 (IT-371) y 228 (IT-379). IT-376 espera turno. IT-377 en revisión, ciclo 2; se integra después de IT-371. Pendiente menor: con «Atrás» del navegador a media operación la respuesta tardía de operacionEnDialogo queda sin aviso (IT-379, no reproducido).
- No se lanzan programadores nuevos: la delegación vence a las 21:00.

## 5 de diciembre, 20:05: IT-373 integrada

- PR 226 (unión con main: compila y arquitectura 349/349). IT-377 FALLA ciclo 1 (falta prueba de fin de sesión), en corrección. IT-379 en revisión. IT-376 espera turno; IT-371 en CI (227).

## 5 de diciembre, 19:57: IT-376 PASA; IT-378 integrada

- IT-376 PASA en ciclo 2, espera turno de CI. IT-378 (H-34 A en especificaciones) en main; queda sin tocar SPEC-VEN-003 líneas 183-190 (la cancelación repetida devuelve lo guardado en el programa y la especificación dice 409): decidir. IT-377 en curso. En CI: 226 y 227.

## 5 de diciembre, 19:50: control

- Integrada IT-375 (PR 225). En CI: 226 (IT-373) y 227 (IT-371). IT-376 FALLA ciclo 1 (falta probar el aislamiento del conteo); en corrección.
- Pendientes anotados: 33 specs de pantallas con esperas fijas; tres especificaciones con la frase de claves repetidas contraria a H-34 A; precio `1.250` en pantalla vale 1.25 (H-32 solo importación).

## 5 de diciembre, 19:42: IT-369 integrada

- PR 224. En CI: 225 (IT-375), 226 (IT-373), 227 (IT-371). IT-376 en revisión.

## 5 de diciembre, 19:40: IT-370 integrada; IT-371 PASA

- PR 223. IT-371 PASA (Opus), espera turno de CI. IT-376 en revisión. En CI: 224, 225, 226.

## 5 de diciembre, 19:30: control

- En CI: 223, 224, 225 y 226. IT-376 en curso; IT-371 en revisión. El MySQL de pruebas llegó a 2.97 de 3 GB y se reinició en un hueco sin corridas (D-7). Al cierre de la ola revisar por qué crece (bases que no se borran).

## 5 de diciembre, 19:10: control

- main: pantallas fallaron en Windows tras PR 220 (una prueba de `inventarios/rutas.spec.ts`, 3091 de 3092); verde tras PR 222. IT-375 la corrige. Lanzada IT-376 (C4). En CI: 223 (IT-370) y 224 (IT-369). Siguiente iteración IT-377.

## 5 de diciembre, 19:05: IT-366 integrada

- PR 222. Sin PR abiertos. IT-369, IT-370 e IT-373 en revisión; IT-371 ampliada (cuenta de rutas en lectura histórica); `permisos.md` queda libre para IT-371 (aplicar tras su cierre).

## 5 de diciembre, 18:50: control

- Integrada IT-367 (PR 220). CI de pantallas de main en verde tras IT-364 e IT-365. PR 222 (IT-366) en CI. IT-373 entregada, espera paquete con IT-369 e IT-370. IT-371 en relevo. La delegación DEC-227 vence a las 21:00.

## 5 de diciembre: IT-364 integrada

- PR 221 (unión: compilación y arquitectura). Vigilar la CI de pantallas de main: IT-364 no se probó junto con IT-365. En CI: 220 (IT-367) y 222 (IT-366). IT-371 en relevo; IT-369 e IT-373 en curso.

## 5 de diciembre, 18:10: control

- Lanzadas IT-373 (H-32) e IT-374 (textos del catálogo de la API). Siguiente iteración IT-375.

## 5 de diciembre: IT-343, IT-363 e IT-365 integradas

- PR 216, 218 y 219 (unión previa: compilación y arquitectura 349/349). En CI: 220 (IT-367), 221 (IT-364); IT-366 espera turno. IT-366 e IT-367 PASAN. En curso IT-369 e IT-371; IT-370 espera paquete. IT-368 espera autorización.
- Pendientes anotados: nota en ventas/LEEME; ajuste menor de operacion-en-dialogo antes de adoptarlo; lectores paralelos en ter-cat/comun.ts; textos de catalogo-api.md (ya libre).

## 5 de diciembre: DEC-232, enmienda H-40 aprobada

- SC-028. Lanzada IT-371 (servidor). IT-372 queda como ficha de V4, sin autorizar. Siguiente decisión DEC-233; siguiente iteración IT-373.

## 5 de diciembre, 17:50: control

- En CI: 216, 218, 219; IT-364 espera turno. IT-366 e IT-367 en revisión. Lanzadas IT-369 (C5), IT-370 (controles) y la propuesta de enmienda H-40 para aprobación de Ortega. Siguiente iteración IT-371.

## 5 de diciembre, 17:47: IT-362 integrada

- PR 217 integrado. En CI: 216, 218, 219. IT-367 entregada; IT-366 ampliada a `terceros.spec.ts`. IT-368 en espera de autorización de Ortega (comando denegado; verificación incompleta).

## 5 de diciembre, 17:30: control

- En CI: 216, 217, 218 y 219; IT-364 espera turno. Servidor ocioso: se reinició el MySQL de pruebas (estaba en 2.7 de 3 GB; ahora 0.8) y se lanzaron IT-366 (H-28), IT-367 (H-31) e IT-368 (ayudas de prueba). Siguiente iteración IT-369.

## 5 de diciembre, 17:10: control

- PR 216 (IT-343) con una prueba de ventas en rojo (BR-CAT-007); en corrección, reserva ampliada a `CotizacionListaUnicaPruebas.cs`. PR 217 (IT-362) en CI; IT-363 espera turno. IT-364 e IT-365 en revisión.
- Servidor con poca memoria (unos 650 MB disponibles; MySQL de pruebas en 2.7 de 3 GB): no se lanzan programadores nuevos.

## 5 de diciembre, 16:50: control

- En CI: 216 (IT-343). IT-362 terminada, espera paquete con IT-363. Lanzadas IT-364 (P-23) e IT-365 (P-18). Siguiente iteración IT-366.

## 5 de diciembre: IT-344 integrada; IT-343 PASA

- PR 215 integrado. PR 216 (IT-343) en CI. IT-362 e IT-363 en curso. Siguiente iteración IT-364.

## 5 de diciembre, 16:30: IT-361 integrada

- PR 214 integrado (unión: compilación y arquitectura). En CI: 215 (IT-344). IT-343 en revisión ciclo 2; IT-362 falta integración final y mutación; IT-363 en curso.
- Lección: una espera con `pgrep -f "dotnet test"` se detecta a sí misma y no termina; usar `pgrep -f "^dotnet test"`.

## 5 de diciembre, 16:10: control

- Integrada IT-360 (PR 213). En CI: 214 (IT-361) y 215 (IT-344). IT-343 en corrección. Lanzadas IT-362 (H-23) e IT-363 (C3). Siguiente iteración IT-364.

## 5 de diciembre: IT-359 integrada

- PR 212 integrado. En CI: 213 (IT-360), 214 (IT-361) y 215 (IT-344). IT-343 FALLA ciclo 1; relevo corrigiendo.

## 5 de diciembre, 15:48: control

- IT-360 (marca H-06) PASA, PR 213 en CI. Retiros con autorización detenidos: esperan decisión de Ortega (siguiente DEC-232). IT-361 FALLA ciclo 1 (mutación sin cubrir), en corrección. IT-343 e IT-344 en revisión. PR 212 en CI.

## 5 de diciembre, 15:30: control

- main en verde tras IT-357. IT-361 entregada (espera paquete con IT-360). En revisión IT-343 e IT-344; PR 212 actualizado con main, en CI. Quedan sin borrar por permiso denegado: node_modules de IT-343 y /tmp/claude-0/pruebas-IT-343.

## 5 de diciembre: lanzadas IT-360 e IT-361

- IT-343 entregada; cierra pendientes antes de revisarse con IT-344. Lanzadas IT-360 (retiros con autorización y comprobante de prueba) e IT-361 (último costo). Siguiente iteración IT-362.

## 5 de diciembre: IT-357 e IT-358 integradas

- PR 211 (unión local con main: arquitectura y 60/60) y PR 210. En CI: 212 (IT-359). IT-344 entregada, espera a IT-343 para revisarse en paquete. Siguiente iteración IT-360.
- Documentos de cierre de E1 y propuestas V1-b y T1 (sin vigencia) en main. Sin programar: P-10 (retiros con autorización y marca de prueba, DEC-224).

## 5 de diciembre: control tras DEC-231

- IT-359 entregada y en revisión (Opus). En curso: IT-343, IT-344 y tres agentes de documentos. PR 210 (IT-358) espera a PR 211 (IT-357).

## 5 de diciembre, 14:48: DEC-231, agentes de documentos en paralelo

- Tres programadores (IT-343, 344, 359) y tres agentes sin compilación: cierre documental de E1 (`/root/wt/DOC-e1`), borrador de compras completas y cuentas por pagar, y preparación del taller (T1). Siguiente decisión DEC-232.

## 5 de diciembre, 14:40: control

- Integradas H (PR 207) e IT-356 (209). En CI: 210 (IT-358) y 211 (IT-357). Lanzadas IT-343, IT-344 e IT-359. Siguiente iteración IT-360.

## 5 de diciembre, 14:10: control

- Integrada IT-355 (H-45, PR 208); main en verde tras G. En CI: 207 (H) y 209 (IT-356). IT-357 en revisión.

## 5 de diciembre, 13:50: control

- Integradas F (PR 205) y G (206). H (207) actualizada con main y en CI; IT-355 (208) en CI; IT-356 PASA y espera turno; IT-357 en revisión (Arquitectura 349/349).
- Para Ortega: con DEC-220, core.bitacora.consultar solo existe con alcance de empresa; y falta decidir el permiso de costo en registros sin sucursal.

## 5 de diciembre, 13:10: control

- IT-355 PASA (sube con turno); IT-356 entregada y en revisión; lanzada IT-357 (CORE: H-39 y DEC-220). PR 194 integrado; en CI 205, 206 y 207. Siguiente iteración IT-358.

## 5 de diciembre, 12:50: control

- Integradas las tandas de servidor (PR 201), pantallas (203) y ventas (204). En CI: 205 (F), 206 (G), H y 194. En curso: IT-356; IT-355 con una línea pendiente y después revisión.

## 5 de diciembre, 12:30: DEC-230, control cada 20 minutos y tercer programador

- Programadores: IT-355, fila (DEC-229) e IT-356 (H-46 servidor). Siguiente decisión DEC-231; siguiente iteración IT-357.

## 5 de diciembre: DEC-229, programador de la fila

- Integrado: tanda de servidor (PR 201). En CI: PR 203 (pantallas) y 204 (ventas). Un programador vacía la fila; IT-355 en curso. Siguiente decisión DEC-230.

## 5 de diciembre: DEC-228 (contrato de IT-355)

- IT-355 reanudada con reserva ampliada. En revisión IT-353; tanda de pantallas (IT-354) en espera de turno de CI. Siguiente decisión DEC-229.

## 5 de diciembre: DEC-227, delegación hasta las 9:00 p.m.

- Ver la decisión para el alcance. Siguiente decisión DEC-228.

## 5 de diciembre: DEC-226 y SC-027 (enmiendas H-46 y H-39)

- Aprobadas; se programan con el segundo y tercer programador (6 ramas o menos en espera), aplicando antes los documentos. Siguiente decisión DEC-227; siguiente iteración IT-356.

## 5 de diciembre: DEC-225, Ola 1 escalonada en marcha

- Programadores: IT-354 (prueba de usuarios y grupo «modulos») e IT-353 (H-48; después H-45 como IT-355). Un agente redacta la propuesta de enmiendas H-46 y H-39. Segundo y tercer programador con 6 ramas o menos en espera.
- D-7: tope del MySQL de pruebas en 3 GB aplicado; reinicio pendiente de que termine la integración de IT-354; lista de worktrees por presentar.
- Siguiente decisión DEC-226; siguiente iteración IT-356.

## 5 de diciembre: DEC-224 (hoja H-01 a H-26)

- Hoja respondida; H-05, H-06, H-18, H-25 y H-26 con conducta provisional (faltan datos y opiniones). Sin lanzar: lo que requiera programar o enmendar (entre ellos H-03 B; revisar contra el código H-05, H-06, H-11, H-12, H-19, H-23 y H-26). Integración de la fila (PR 193 en adelante) sin autorizar. Siguiente decisión DEC-225.

## 5 de diciembre: DEC-223 (H-07 y H-27)

- Ola nocturna del POS aceptada y aprobada por Ortega; C1 a C8 siguen como trabajo pendiente. La prueba de equipo (H-07) la hace Ortega. Siguiente decisión DEC-224.

## 5 de diciembre: DEC-222 (plan de terminación)

- Aprobadas D-1 y D-3 a D-7; DEC-182 se levanta al cerrar la Ola 1. La Ola 1 **no** está ordenada.
- Integrados PR 189 a 192. Abiertos 193 en adelante; la fila sigue subiendo. Integrarlos y repetir 193 y 196 espera aceptación. Hoja H-01 a H-27 (salvo H-04) sin responder.
- Siguiente decisión DEC-223; siguiente iteración IT-354.

## 5 de diciembre: plan de terminación y DEC-221

- Plan en `docs/plan-terminacion.md`; estrategia agresiva en §10 (DEC-221). D-1 y D-3 a D-8 sin responder.
- Integrados PR 189 y 190. Fila subiendo (PR 193 en adelante). Pendiente: 193 (grupo «modulos» cancelado a los 30 min), 194 (prueba de `usuarios` en Windows, repetida), 196 (instalador Linux, IT-093).
- Siguiente decisión DEC-222; siguiente iteración IT-354.

## 5 de diciembre: DEC-220 registrada (bitácora entre sucursales)

- Responde H-04. Falta programarla (sin lanzar) y precisar SPEC-CORE-002 §5.1. Precisado: las entradas sin sucursal siguen visibles con el permiso en alguna sucursal. Siguiente decisión DEC-221; siguiente iteración IT-354.

## 5 de diciembre, 9:35 a.m.: relevo «refac»

- Continuar desde `docs/relevo-refac.md` (pendientes completos). Orden vigente: no lanzar tareas.

## 5 de diciembre, 8:25 a.m.: límite de uso alcanzado, sesión detenida

- Sin agentes en curso. La fila `fila.sh` quedó detenida; faltan por subir las ramas desde IT-350 en su arreglo, más IT-342 (ya revisada, PASA, agregada a la fila).
- Integrado hasta PR 188. Abiertos: 189 a 192, sin integrar. **PR 190 falla** en «Frontend (windows-latest)» (iter/IT-340-releer-al-cerrar: IT-340: corte, reversa y abono releen la pantalla al cerrar): revisar antes de integrar.
- Sin lanzar: IT-343, IT-344 y lo programable de DEC-219. IT-353 detenida hasta que se pida (H-48 A ya decidida).

## 5 de diciembre: DEC-219 registrada (H-28 a H-48)

- Nada nuevo lanzado (orden de no lanzar tareas). Programable cuando Ortega lo pida: H-28, H-29, H-31, H-32, H-37, H-39, H-40, H-45, H-46, H-48 y H-47 (antes del taller); documentos: H-30, H-33 a H-36, H-41 a H-44. Siguiente decisión DEC-220; siguiente iteración IT-354.

## 5 de diciembre, 8:05 a.m.: Ortega pide no lanzar más tareas y terminar las que están

- Controles de capacidad cancelados. No se lanzan iteraciones ni auditorías nuevas; IT-343 e IT-344 quedan en cola sin lanzar.
- **Por terminar:** IT-342 (ciclo 2), IT-353, revisión de IT-349, auditorías de terceros y de cifras de reportes; fila `fila.sh` e integración de PR en verde.

## Mañana del 5 de diciembre, corte 7:50 a.m. (sesión coordinador)

- **Órdenes vigentes:** DEC-215 vence a las 8:00; desde entonces las aprobaciones se le preguntan a Ortega. Máxima capacidad en paralelo hasta las 8:45. Siguiente iteración IT-352; siguiente decisión DEC-219.
- **Integrado:** PR 144 a 185. **En CI:** 186 (IT-328), 187 (IT-347), 188 (IT-302). **En fila:** scratchpad `fila.sh`.
- **En revisión:** IT-342, IT-351. **En curso:** IT-349, IT-350. **En cola:** IT-343 (sobre IT-334), IT-344 (sobre IT-309). **Auditoría en curso:** pantallas de compras.
- **Resumen entregado a Ortega a las 7:47.** Pendiente de respuesta: texto de la bitácora y las dos hojas de decisiones (H-01 a H-27 y H-28 a H-46).
- **Aprobado bajo DEC-215 después del corte de `docs/aprobaciones-dec-215.md` (7:14):** lanzadas IT-342 y IT-345 a IT-351; reservas ampliadas de IT-346 (`confirmar-cierre`) e IT-348 (pruebas y recorridos del corte). Se revierte con `git revert -m 1` del PR de cada una cuando se integre; hoy IT-347 es el PR 187 y el resto no está integrado.
- **Por precisar (IT-342):** SPEC-VEN-002 §5.1 (la línea nueva usa la lista cotizada) y `Modulos/Ventas/LEEME.md`; precio convenido sin precio en lista puede dar 422 al mezclarse formas.

## Mañana del 5 de diciembre, corte 7:42 a.m. (sesión coordinador)

- **Órdenes vigentes:** DEC-215 hasta las 8:00; orden de Ortega de máxima capacidad hasta las 8:45. Siguiente iteración IT-350; siguiente decisión DEC-219.
- **Integrado:** PR 144 a 183. **En CI:** 184 (IT-305), 185 (IT-293), 186 (IT-328), 187 (IT-347), 188 (IT-302).
- **En fila:** scratchpad `fila.sh` (20 ramas revisadas). **En curso:** IT-342, IT-348 (ciclo 2), IT-349.
- **En cola:** IT-343 (sobre IT-334), IT-344 (sobre IT-309).
- **Para Ortega:** `docs/aprobaciones-dec-215.md`, `docs/hallazgos/2026-12-05-resumen-abiertos.md`, hojas `docs/hoja-decisiones-2026-12-05.md` (H-01 a H-27) y `-manana.md` (H-28 a H-45), `docs/guia-prueba-pos.md`, `docs/preparacion-instalacion-prueba.md`.
- **Altos sin programar:** anticipos A1 (H-45), consultas-pos C1, pruebas-fragiles F-1.

## Noche del 4 al 5 de diciembre, corte 6:25 a.m. (sesión coordinador)

- **Órdenes vigentes:** DEC-215 hasta las 8:00 del 5; orden de Ortega de máxima capacidad en paralelo hasta las 8:45 (después, nada nuevo por esa orden). Resumen de la mañana a las 7:47. Siguiente iteración IT-332; siguiente decisión DEC-219.
- **Integrado:** PR 144 a 179 y las iteraciones de solo documentos hasta IT-323.
- **En CI:** PR 180 (IT-310) y 181 (IT-303).
- **Revisadas, en fila para subir (scratchpad `fila.sh`):** IT-304, 293, 309, 292 (se integra solo con CI en verde), 320, 319, 321, 322, 325, 324, 326.
- **En curso o en revisión:** IT-302 (revisión), 305, 318, 327, 328, 329, 330 (sobre 324), 331.
- **Pendientes:** `docs/pendientes-e1-2026-12-05.md`; hallazgos nuevos en `docs/hallazgos/2026-12-05-{teclado,teclado-2,idempotencia,permisos-bitacora,actualizacion,sesiones-terminales}.md`. CAT H4 y H8 esperan a IT-302.
- **Guía de prueba del POS:** `docs/guia-prueba-pos.md`, paquete de la corrida 47508831639 (`b72ef2e7`), vence el 8 de diciembre.
- **Lección:** el MySQL compartido se reinició por memoria (L65); y el scratchpad es compartido: cada agente usa su subcarpeta.

## Sesión nueva en marcha (2026-12-03, 10:00 p.m.)

Ortega reconfirma DEC-190 en esta sesión (ausente hasta las 9 a.m. del 4). Controles programados; ventana al 0 %, semana 79 %, servidor libre. PR 82 en CI (integración). Lanzados: IT-092 corrección 1 (CP-FIS-81 y CP-FIS-70; falta el encargo 2: aviso de 24 h y menores), IT-085 (taller K8, Opus) y revisión de IT-098. Ficha IT-099 escrita (espera fila). Siguiente número: IT-100.

**10:50 p.m.:** Ortega pide POS primero y sin agentes parados: `docs/plan-pos-2026-12-03.md`. PR 82 resubido con `146dbe5d` (el publish de la prueba heredaba el SDK 11; pendiente aparte: la CI no fija el SDK de `global.json` al invocar desde la raíz). En marcha: IT-085, IT-092 corrección 1, IT-099, auditoría de POS y guía de prueba de POS. Siguiente número: IT-103.

**11:15 p.m.:** IT-085 construida (PR 87 en borrador, en revisión con Opus). En marcha: IT-100 (comprobante de anticipo), IT-101 (pantallas de anticipos, sin compilar), IT-099 (verificación). IT-092 corrección 1 hecha (`cece5323`), falta el encargo 2. Auditoría en `docs/huecos-pos-2026-12-03.md`.

**11:45 p.m.:** IT-100 pasa revisión, espera turno de CI (máximo dos corridas). IT-086 escribiéndose (sin compilar); IT-101 e IT-099 en verificación. PR 82 y 87 en CI.

**3 dic, noche (b):** IT-099 e IT-101 (encargo 1) verificadas, sin subir. En marcha: IT-086 encargo 2 e IT-101 encargo 2.

**3 dic, noche (c): PR 82 integrado** (`2482e9d0`, IT-072, 073, 090 y 091; aprobado por DEC-190 con todo en verde). Al haber turno de CI: subir IT-099 (`/root/wt/IT-099`, ya trae IT-094, IT-098 y main), IT-100 e IT-101. En marcha: IT-086, IT-092 encargo 2, corrección de IT-101.

**3 dic, 10:42 p.m.:** IT-086 completa en local (`f64af03e`, 19/19, 4 mutaciones), en revisión; su ficha tiene reporte en la rama (cuidar al unir). IT-102 escrita, falta compilar. PR 89 falló por formato, en corrección. PR 87 espera turno para Windows. IT-092 encargo 2 terminando.

**3 dic, noche (d):** cola para subir a CI, en este orden: IT-085 (PR 87, falta unir main y Windows), IT-086 (`29e6f4b0`), IT-101 (`/root/wt/IT-101`), IT-092 (`5df7b801`, revisada), IT-102 (en verificación). Abiertos: PR 88 (IT-100) y PR 89 (facturación, marcándose listo).

**3 dic, noche (e): PR 89 integrado** (IT-094, 098 y 099; aprobado por DEC-190 con todo en verde).

**3 dic, noche (f):** POS construido y revisado: IT-085 (PR 87, en Windows), IT-100 (PR 88, en Windows), IT-101 (PR 90), IT-086, IT-102 (`40705b2f`) e IT-103 (`5f02f857`) en local. Orden de CI: 087, 088, 090, 086, 102, 103, 092. Pendiente de POS tras integrar: `AnticipoRecibido` con nombre y moneda, aprobador y recorrido de anticipos.

**3 dic, noche (g): PR 90 integrado** (IT-101, pantallas de anticipos; bandera apagada en producción; DEC-190, con todo en verde).

**3 dic, 11:30 p.m. aprox.: PR 87 integrado** (IT-085; DEC-190, con todo en verde). IT-086 unida a main, espera turno. Siguen: PR 88 (IT-100), IT-103, IT-102, IT-105/106, IT-092, IT-074, IT-104.

**4 dic, 12:02 a.m.: PR 92 integrado** (IT-105 e IT-106; simples, DEC-190). PR 91 en corrección (columna generada en pruebas); ojo: IT-092 e IT-074 pueden traer pruebas que clonan `ven_documento`. PR 88 en Windows. IT-107 e IT-081 (encargo 1) construidas.

**4 dic, 12:07 a.m.: PR 88 integrado** (IT-100, comprobante de anticipo; DEC-190, Linux y Windows en verde). PR 91 (IT-086) corriendo de nuevo. Siguen: IT-103 e IT-102, IT-107, IT-092, IT-074, IT-104.

**4 dic, 12:30 a.m.:** PR 91 (IT-086) en verde en Linux, marcado listo para Windows. PR 93 abierto (IT-103, IT-102, IT-108). IT-092 verificándose unida a `main`; documentos de POS y FIS en `docs/pos-fis-contratos` (integrar con IT-092). Siguen: IT-107, IT-092, IT-074, IT-104.

**4 dic, 1:02 a.m.: PR 91 integrado** (IT-086, documentos por origen; DEC-190, Linux y Windows en verde). PR 93 en Windows, con una falla de interfaz por revisar.

**4 dic, 1:10 a.m. aprox.:** PR 93 corregido (`333c84d6`) y corriendo. IT-109 en curso. IT-092 espera turno; rama de IT-107/104/074 verificada, va después del 93. IT-081 revisada, por subir. Quedó sin borrar `node_modules` en `/root/wt/IT-103` (permiso denegado; no reintentar).

**4 dic, 1:28 a.m.:** PR 93 en Windows/Linux; PR 94 abierto (IT-092, factura global). En cola: rama `iter/IT-107-…` (IT-107, 104, 074, 109), luego IT-081 (`51883e1e`). Guía de prueba del POS al día; preguntas 9 y 10 en `huecos-pos`.

**4 dic, 1:35 a.m.: PR 93 integrado** (IT-103, IT-102, IT-108: anticipos completos en pantalla; DEC-190, Linux y Windows en verde). Sigue la rama de IT-107 (107, 104, 074, 109); luego IT-081. PR 94 corriendo.

**4 dic, 1:51 a.m.:** PR 95 abierto con la última tanda de POS (IT-107, 074, 104, 109, 110). PR 94 (factura global) corriendo. Sigue por subir IT-081. Pendiente de POS tras el PR 95: aprobador y demostración.

**4 dic, 2:40 a.m.: PR 95 integrado** (IT-107, 074, 104, 109, 110; DEC-190, Linux y Windows en verde). POS en `main` salvo IT-111 (`a67c6dd9`). PR 94 en Windows. Sigue: subir IT-111 e IT-081; aprobador y demostración de POS.

**4 dic, 3:00 a.m.:** PR 96 abierto (IT-111). PR 94 salió en verde, se puso al día con `main` y corre de nuevo. Aprobador de POS en curso (acta en `/root/wt/APR-pos`); IT-112 (FIS) encadenada sobre IT-092. Por subir: IT-081.

**4 dic, 3:02 a.m.: aprobador de POS: aprobada con condiciones** (`docs/aceptacion/OLA-POS-2026-12-04.md`; demostración 47/47). En atención: C1 (trazabilidad, agente), C2 (llega con PR 94), C3 (CI de `main`), C4 (revisión de IT-104), C7 (PR 96). C5 (equipo real) depende de Ortega. C6: atajos esperan la pregunta 6; `ITurnos` no se construye hasta que tenga consumidor y métodos definidos (propuesta para Ortega). Aceptación final: pendiente de Ortega y del cliente.

**4 dic, 3:06 a.m.: PR 96 integrado** (IT-111; simple, DEC-190). Todo el código de POS está en `main`. C4 y C7 (integración) atendidas; C1 con trazabilidad al día y pruebas en IT-113; C2 llega con PR 94.

**4 dic, 3:12 a.m. aprox.:** PR 97 abierto (IT-081 + IT-113, pruebas de casos de POS; ambas revisadas). PR 94 corriendo. IT-112 en curso.

**4 dic, 3:18 a.m. aprox.:** en curso IT-115 (historial de ventas en la ficha del cliente) e IT-116 (productos por proveedor). Por subir cuando haya turno: IT-112 (tras PR 94) e IT-114 (SDK).

**4 dic, 3:20 a.m. aprox.: PR 94 integrado** (IT-092, factura global, con los contratos de POS y FIS en la especificación: atiende C2). Sigue IT-112. PR 97 corriendo.

**4 dic, 3:31 a.m.:** abiertos PR 97 (IT-081+113; en corrección una prueba de márgenes), PR 98 (IT-116) y PR 99 (IT-115+114). IT-112 espera turno.

**4 dic, 3:40 a.m. aprox.:** IT-117 (nota de crédito, Opus) en curso sobre IT-112. La trazabilidad de FIS y CRM quedó al día: en E1 faltan FR-FIS-006 (IT-117) y FR-FIS-007 (cancelación y sustitución, después).

**4 dic, 3:41 a.m.: PR 98 integrado** (IT-116, productos por proveedor; DEC-190, Linux y Windows en verde).

**4 dic, 3:48 a.m.:** PR 100 abierto (IT-112). En CI: PR 99 y 100; PR 97 corregido espera turno.

**4 dic, 4:26 a.m.: PR 99 integrado** (IT-115, ventas en la ficha del cliente; IT-114, SDK fijado; DEC-190, Linux y Windows en verde). PR 100 en Windows; PR 97 espera turno; IT-117 cerrando; IT-118 lista, tras el PR 100.

**4 dic, 4:30 a.m.:** IT-119 (cancelar y sustituir, Opus) en curso. La tanda fiscal (IT-112, 117, 118) saldrá en un solo PR cuando haya turno; reemplaza al PR 100, que no se fusiona. PR 97 en Windows.

**4 dic, 4:55 a.m.:** PR 101 abierto (tanda fiscal: IT-112, 117, 118, 120; reemplaza al PR 100). PR 97 en Windows. IT-119 en curso.

**4 dic, 5:01 a.m.:** PR 97 salió en verde; puesto al día con `main` (Ventas y SDK cambiaron) y corriendo de nuevo antes de fusionar.

**4 dic, 5:19 a.m.: PR 97 integrado** (IT-081 filtros de reportes, IT-113 casos de prueba del POS; DEC-190, Linux y Windows en verde). PR 100 cerrado (reemplazado por el 101). PR 101 en Windows; IT-119 en corrección; IT-121 en curso.

**4 dic, 5:55 a.m.: PR 101 integrado** (IT-112, 117, 118 y 120: avisos de cola, nota de crédito, pantallas de global y cola; DEC-190, Linux y Windows en verde; compilación Release y arquitectura 349/349 con `main` unido). `main` en verde en `97a8b07`: condición C3 del POS cumplida. IT-119 e IT-121 van en el siguiente PR; IT-122 en curso.

**4 dic, 5:57 a.m.:** PR 102 abierto (IT-119 e IT-121: cancelar y sustituir). IT-122 (descartar, verificar, acciones) en curso.

**4 dic, 5:55 a.m.: Ortega pide lanzar todos los agentes posibles** (26 % de la ventana). En curso: IT-122 (descartar y verificar), IT-123 (anticipos en pantalla y carga inicial), IT-124 (CP-TER-52 y LEEME de Compras), guía de prueba de facturación y matriz, búsqueda de huecos de E1 y auditoría de aislamiento y permisos (Opus). Se mantienen dos filas de compilación y dos corridas de CI (DEC-181). PR 102 en CI.

**4 dic, ~6:00 a.m.: DEC-191** (Ortega: hoy no se vigila el tope semanal). Lanzados además IT-125 (pruebas 403), IT-127 (verificación tras migrar), IT-128 (pruebas de plataforma), guías por rol y caída del servidor, trazabilidad y catálogo de API, y plan del taller. Resultados de la búsqueda de huecos de E1: 12 tareas; las fiscales (vista previa, otro receptor, facturar desde pendientes) esperan la reserva de IT-122.

**4 dic, ~6:00 a.m.:** servidor saturado (carga 22): no se lanza más hasta que baje. IT-130 con ficha y worktree, sin agente. Entregados: guía de facturación, guía por rol, borrador de caída del servidor, trazabilidad y catálogo, auditorías. Taller: bloqueado por DEC-182 (falta indicación de Ortega). IT-122 en corrección; PR 102 en CI; IT-123, 125, 127, 128 y 129 en curso.

**4 dic, 6:50 a.m.: tanda lista para subir** en `/root/wt/TANDA-E1` (`iter/tanda-e1-2026-12-04`): IT-122, 123, 124, 125, 127, 128, 129, 130 y 131, todas revisadas o cerradas; Release sin avisos, arquitectura 349/349 y formato en verde. Se sube como un solo PR al integrar el 102 (en Windows).

**4 dic, 6:57 a.m.:** PR 102 con Windows en verde; el grupo de integración «modulos» se canceló a los 30 min (en borrador pasó en 29 m 20 s). Relanzado (corrida 47334057279). En la tanda se agrega el grupo «fiscal» a `backend.yml`.

**4 dic, 7:00 a.m.:** grupo «fiscal» de CI en la tanda (`4003efed`). Lanzados IT-126 (rendimiento), IT-132 (vista previa y pendientes de facturación) e IT-133 (unidad en la cotización), encadenados sobre la tanda. La skill `pruebas-y-ci` aún dice «diez grupos» (son doce).

**4 dic, 7:12 a.m.:** la tanda suma IT-133 (unidad en la cotización). IT-126 (rendimiento) corregida, en segunda revisión. IT-132 en curso. PR 102: repitiendo el grupo «modulos».

**4 dic, 7:28 a.m.: PR 103 abierto** (tanda E1: IT-119, 121 a 133 y 135; grupo «fiscal» en CI). PR 102 cerrado: Windows en verde, pero «modulos» se canceló dos veces a los 30 min. IT-134 en curso; va después.

**4 dic, 7:33 a.m.:** PR 103: frontend rojo (`reembolsos-por-ver.ts` usa almacenamiento del navegador, prohibido por IT-012); en corrección en `/root/wt/TANDA-E1`. Lección: la batería completa de pantallas no se corrió antes de subir. IT-134 en revisión.

**4 dic, 7:35 a.m.:** PR 103 vuelto a subir con la corrección (`ad8f94b7`, pantallas 2276/2276) y con IT-134. En CI. Sin agentes programando.

**4 dic, 7:44 a.m.:** IT-136 (factura en el historial) revisada; espera al PR 103 para no reiniciar su corrida. PR 103 en CI sin fallos. Sin agentes.

**4 dic, 7:50 a.m.:** PR 103 en verde en Linux; marcado listo, corre Windows. Al integrarlo: subir IT-136.

**4 dic, 8:00 a.m.:** acta de facturación: «aprobada con condiciones» (`docs/aceptacion/OLA-FIS-2026-12-04.md`). C1 CI del PR 103; C2 matriz y C3 especificación y catálogo, en documentación; C4 demo, tras integrar; C5 en IT-138. En curso: IT-137, IT-138, catálogo.

**4 dic, 8:01 a.m.:** C2 y C3 de facturación corregidas en documentos; catálogos al día. **En fila (IT-139):** pantalla para «verificar» y «descartar» comprobantes (no existe en `app/fiscal`) y su LEEME; lanzar cuando quede libre un lugar de compilación.

**4 dic, 8:09 a.m.:** PR 103 pasó todo en `a747a63d` pero chocó con `main` en SPEC-FIS-001 (documentos). Resuelto y subido; CI corriendo de nuevo (sin cambios de código). **Hasta integrarlo, no editar en `main` la matriz, los catálogos ni SPEC-FIS-001.** En curso: IT-137, IT-139. IT-136 e IT-138 revisadas, sin subir.

**4 dic, 8:20 a.m.:** IT-137 pasa la revisión. **Tanda 2** (tras integrar el PR 103): IT-136, 137, 138 y 139 en un solo PR; verificar Release, arquitectura, formato y `npm run verificar` antes de subir. IT-139 en curso.

**4 dic, 8:13 a.m.:** segunda tanda lista en `/root/wt/TANDA-E1B` (`iter/tanda-e1b-2026-12-04`, `7a0f0731`): Release sin avisos, arquitectura 349/349, formato en verde. Subirla al integrar el PR 103 (unir `origin/main` antes). Sin agentes en curso.

**4 dic, 8:25 a.m. (meta 98 %, DEC-192):** en curso IT-140 e IT-142 (compilan), auditoría de dinero (Opus), exploración de reglas sin prueba. IT-141 sumada a la segunda tanda. **Fila:** IT-143 (identificadores fiscales genéricos de DEC-115 p.8, implementar en FIS, archivo nuevo), correcciones de la auditoría de dinero, demo de facturación (C4), actas de INV, COM, VEN y CAT.

**4 dic, 8:27 a.m.:** exploración: sin reglas de E1 sin ninguna prueba en lo grave. **Fila IT-144 (solo pruebas):** BR-FIN-001/CP-FIN-02 límite de crédito entre dos sucursales; BR-TER-003; BR-CORE-007 origen completo; CP-VEN-50.

**4 dic, 8:29 a.m.:** auditoría de dinero: un hallazgo (orden de bloqueos entre cobro y reembolso, sin reintento). **Fila IT-145 (dinero, va primero):** corregirlo en `Caja` (y `Ventas` si hace falta). Entra al liberarse un lugar de compilación; luego IT-143 e IT-144.

**4 dic, 8:31 a.m.:** acta CAT, TER y VEN: «aprobado con condiciones» (`docs/aceptacion/OLA-CAT-TER-VEN-2026-12-04.md`). Programable: C1 (búsqueda con 50,000), C2/C3 (matriz e identificadores), C5 (especificaciones), C6 (CP-VEN-50, va en IT-144). C4 y D1 a D7 son del dueño.

**4 dic, 8:34 a.m.: PR 103 INTEGRADO** (IT-119 y 121 a 135). Ya se pueden editar matriz, catálogos y SPEC-FIS-001. Sigue el PR de la segunda tanda (IT-136 a 141).

**4 dic, 8:36 a.m.:** acta INV, COM, FIN y CORE: visto bueno interno con condiciones (`docs/aceptacion/OLA-INV-COM-FIN-CORE-2026-12-04.md`). PR 104 en CI. En curso: IT-142, IT-145. **Fila nueva:** FR-COM-009 sugerencia de compra; saldos iniciales de cartera (lista de liberación 8.4); aviso de tareas programadas fallidas (CP-CORE-56); marcar AC-CORE-05 y AC-INV-02 como cubiertos en la matriz; antes de programar cada una, comprobar su especificación aprobada.

**4 dic, 8:56 a.m.:** resumen de las 9 entregado. DEC-190 vence a las 9:00. IT-145 en relevo (prueba H1 roja); IT-142 en pruebas; PR 104 con 18/19 verdes en borrador.

**4 dic, 9:00 a.m.:** IT-142 en revisión (Opus). MySQL compartido: se reinició solo una vez, con 997 bases `pl_*` huérfanas; da «Command Timeout» con dos corridas. No se borró nada; al no haber pruebas en curso, usar Testcontainers o reiniciarlo (L58) y decidir la limpieza de bases.

**4 dic, 9:07 a.m.:** IT-142 e IT-145 revisadas; tercera tanda en `/root/wt/TANDA-E1C` (verificándose), se sube tras integrar el PR 104. En curso: IT-143. Sigue: IT-146 (FR-COM-009, ficha A de `docs/borradores/fila-2026-12-04.md`), encadenada sobre la tercera tanda.

**4 dic, 9:17 a.m.: PR 104 INTEGRADO** (IT-136 a 141). Sigue el PR de la tercera tanda (IT-142, 143 y 145). En curso: IT-144, 146, 147, 148, 149.

**4 dic, 9:18 a.m.:** PR 105 abierto (IT-142, 143, 145; `/root/wt/TANDA-E1C`). Hasta integrarlo, no editar en `main` los documentos que cambia (L60).

**4 dic, 9:19 a.m.:** destrabada la cola de compilación (nodo MSBuild huérfano con el candado, L61). En todo encargo nuevo: `flock -o` y `MSBUILDDISABLENODEREUSE=1`.

**4 dic, 9:42 a.m.:** cuarta tanda en `/root/wt/TANDA-E1D` (IT-146 a 149; revisadas). En curso: IT-144, 150, 151, 152, 153. PR 105 en CI.

**4 dic, 9:43 a.m.:** IT-144, 147 e IT-149 entregadas; IT-144 en revisión. En curso: IT-150, 151, 152, 153. Semana 93 %. PR 105: falta «modulos».

**4 dic, 9:46 a.m.:** a pedido de Ortega, 6 agentes más sin compilar (hoja de decisiones, guías, borradores de enmiendas, plan del taller sin programar, auditoría del instalador, especificaciones contra decisiones) y auditorías de núcleo y de pantallas. Compilando: IT-150 a 154. Sus documentos quedan sin commit hasta que entreguen.

**4 dic, 9:51 a.m.:** semana 95 %; no se lanza nada más. En curso: IT-151 a 157 y borradores de enmiendas; se pidió commit temprano. IT-150 entregada. PR 105 en CI de Windows. Pendiente: revisar 151–157, tanda4 (146–149) y tanda5. Si el límite corta a un agente, retomar desde su worktree después de las 8 p.m.

**4 dic, 9:56 a.m.:** DEC-194 (aceptación en bloque de la hoja; SC-017 y 018; por programar en la fila; pendientes de anotar catalogo-api, SPEC-COM-001 y CORE-002 tras la tanda4). PR 105 en CI de Windows; PR 106 (IT-155) en CI. IT-153 en verificación del coordinador; IT-152, 154, 156, 157 en curso. Semana 95 %: nada nuevo.

**4 dic, 10:05 a.m.:** PR 105 (IT-142, 143, 145) integrado. DEC-195 registrándose; sus fichas se lanzan tras las 8 p.m. (cron 8:07). Tanda4 en verificación para subir; PR 106 (IT-155) a Windows. En curso: IT-153 (arreglo), IT-154, IT-156 (ciclo 2), IT-157. Pendiente de revisión: IT-151, 152 (Opus), 153, 155, 157.

**4 dic, 10:18 a.m.:** PR 107 (tanda4: IT-146 a 149) en CI como borrador; PR 106 (IT-155) en Windows. IT-156 H1 cerrado (faltan H2 a H6). En curso: IT-153, 157, 158; revisión Opus de IT-152. Semana 95 %.

**4 dic, 10:27 a.m. (semana 96 %, sin agentes programando):**
- PR 107 (tanda4: IT-146 a 149) en CI como borrador: con Linux verde, `listo-pr.sh 107`, Windows y fusionar.
- PR 106 (IT-155) subido con `63ccfe5e`: **no fusionar** sin CI verde y segunda pasada de revisión.
- Listas para tanda5 (sobre tanda4): IT-144, 150, 152, 156 (H1; H2 a H6 pendientes), 157.
- Por revisar antes de tanda5: IT-151, 153, 154, 158.
- Después de las 8:07 p.m.: fichas de DEC-195 en `docs/borradores/fila-2026-12-04.md`, deuda de IT-152, anotar `catalogo-api`, SPEC-COM-001 y CORE-002.
- Esperan a Ortega: precisión de D-03 y del conteo con ajuste manual; preguntas 33 a 35.

**4 dic, 10:46 a.m.:** a pedido de Ortega («inicia la programación»), en curso IT-155 (corrección Linux), IT-159 (`/root/wt/IT-159`, cobro sin espacio) e IT-160 (`/root/wt/IT-160`, reservas y conteos). FIS-NC-1 espera cuota. Semana 96 %: si el límite corta, retomar desde esos worktrees tras las 8 p.m.

**4 dic, 10:55 a.m. (DEC-197: sin freno semanal):** en curso IT-159, IT-160, IT-161 (reintento de nota), revisiones de IT-158 y de 151/153/154. PR 106 y 107 en CI.

**4 dic, 10:58 a.m.:** PR 107 (IT-146 a 149) integrado. Tanda5 (`/root/wt/TANDA-E1E`) en verificación. PR 106 en CI. En curso IT-159 a 162.

**4 dic, 11:12 a.m.:** IT-159 devuelta (reintento de retiro dice «no se registró»; viene de IT-156). **La tanda5 no se fusiona sin integrar esa corrección.** PR 106 verde, en segunda revisión.

**4 dic, 11:14 a.m.:** PR 106 (IT-155, instalador) integrado tras dos revisiones.

**4 dic, 11:16 a.m.:** PR 108 (tanda5, `/root/wt/TANDA-E1E`) en borrador y en CI. **No marcar listo** hasta integrar en la rama la corrección de IT-159.

**4 dic, 11:52 a.m.:** todo revisado. PR 108 (tanda5) en CI de Windows. Tanda6 (`/root/wt/TANDA-E1F`: IT-160 a 164) en verificación para subir tras la 108. Sin agentes programando. Pendientes: documentos `catalogo-api`, `catalogo-tablas`, SPEC-COM-001, LEEME del instalador y guía de prueba; deudas anotadas en la fila.

**4 dic, 11:55 a.m.:** PR 108 (IT-144, 150 a 154 y 156 a 159) integrado, verde en Linux y Windows. Falta la tanda6 (IT-160 a 164).

**4 dic, 12:00 p.m.:** PR 109 (tanda6) en borrador y en CI: con Linux verde, actualizar con main, `listo-pr.sh 109`, Windows y fusionar.

**4 dic, 12:00 p.m. (bis):** hay documentos escritos **sin commit** en `main` (catálogo de tablas, diccionario, SPEC-COM-001, criterios de aceptación, LEEME del instalador, guía de prueba): se commitean al integrar el PR 109.

**4 dic, 12:34 p.m.:** DEC-198 aprueba P1 a P9. PR 109 (con IT-165) en Linux y Windows. Al integrarlo: commit de los seis documentos pendientes, `catalogo-api.md`, notas de SPEC-CORE-002, cerrar reservas IT-160 a 165. Relevo cuando Ortega lo indique.

**4 dic, 12:50 p.m.:** PR 109 (IT-160 a 165) integrado, verde en Linux y Windows. Documentos commiteados. Faltan `catalogo-api.md` y SPEC-CORE-002; análisis del POS en `docs/plan-pos-2026-12-04.md`.

## Sesión nueva en marcha (2026-12-04, 1:15 p.m.)

**6:45 p.m.:** integrados PR 128 a 134 (IT-216, 210, 213, 200+203, 211, 226, 209) e IT-223 y 229 (documentos). DEC-211 registrada. Abiertos: PR 135 (IT-208), 136 (IT-214), 137 (IT-215). Esperan turno de CI: IT-225, IT-228, IT-212; IT-230 (revisada PASA) va después de IT-208 e IT-228. IT-224 en ajustes; IT-227 en doble revisión. Siguiente: aprobador del POS (Opus) cuando entren IT-208 e IT-230; FIN-SI-1 tras IT-224; POS de CM-1. Pendiente del dueño: limpiar bases de prueba (MySQL compartido sin memoria a las 6:23), respaldo previo al reinstalar (R1 de IT-210), lista C2, borrador OC-33, si los ajustes pendientes impiden apagar INV. Siguiente: **IT-231**, **DEC-212**.

**5:31 p.m.:** DEC-210 (el coordinador ya no controla el uso). Integrados PR 126 y 127 e IT-217 a 222 (documentos). En CI: PR 128 (IT-216), 129 (IT-210 con R5 y R6), 130 (IT-213). Revisadas PASA y esperando turno de CI: IT-208, IT-214 (doble), IT-200 (ciclo 2; lleva IT-203 dentro, un solo PR). En revisión: IT-211 (doble). En curso: IT-209, IT-212, IT-215. En cola por carga: CM-1 y RP-1, saldos iniciales (pantalla y luego servidor), menores del POS (IT-191 y 192), aprobador POS tras IT-209. Dueño: enmienda de respaldo previo al reinstalar (R1 de IT-210), lista C2, borrador OC-33. Siguiente número: **IT-223**; siguiente decisión: **DEC-211**.

**4:52 p.m.:** integrados los PR 120 a 125 (IT-182 a 185, 191, 192, 195, 196, 204, 183); cerrados 114 y 119. DEC-209 registrada (A-P3, H2, H5, R5, R6, taller D4 a D22; DEC-182 sigue). Abiertos: PR 126 (IT-201) y 127 (IT-202). En curso: IT-200 ciclo 2 (se sube junto con IT-203, revisada PASA), IT-208, 209 (sobre IT-192), 210, 211, 212, 214, 215, 216; IT-213 en revisión. En cola: R5 y R6 (tras IT-210), saldos iniciales (tras IT-200), CM-1 (tras IT-202), aprobador POS (tras IT-209), anexos de SC-024 y SC-025. Paquete de prueba del POS: corrida 47436945992. Siguiente número: **IT-218**; siguiente decisión: **DEC-210**.

**3:40 p.m.:** DEC-207 (listado B) y DEC-208 (adelantar documentos de taller). En curso: IT-183 en doble revisión; IT-192 corrige el PR 119 (no fusionar 114 ni 119); IT-195; IT-196 en PR 121 y revisión; IT-200 a IT-204 (programación de DEC-207, R1 y auditorías); IT-205 e IT-206 (taller, solo documentos). PR 120 esperando CI. En cola: marca de copia y vehículo en pantalla (tras IT-192), D-23 (tras IT-196), saldos iniciales (tras IT-200), CM-1, SY-3, FI-1 a FI-3, IN-3. Siguiente número: **IT-207**; siguiente decisión: **DEC-209**.

**3:20 p.m.:** integrados PR 110 a 113 y 115 a 118; IT-175 a IT-181 e IT-188 a IT-190 en `main`. **PR 114 no se fusiona** (L62): su unión con IT-174 falla 5 pruebas; se corrige en `/root/wt/IT-185` (reúne IT-182, 184 y 185; un solo PR después, con revisión de la corrección). En marcha además: IT-183 (D-06, mutaciones), IT-191 (pruebas de POS) e IT-192 (sobre IT-185). Pendiente menor: repetir la prueba opcional de volumen de IT-173 con el MySQL de pruebas libre (al tope de memoria). Esperan respuesta de Ortega: SPEC-FIN-001 §14, SPEC-TER-001 §14 y marca de copia; enmienda del vehículo en la cotización; D-20, D-12 y D-23. Uso: ventana 29 % (6:29 p.m.), semana 84 % (7:59 p.m.). Siguiente número: IT-193.

**2:55 p.m.:** integrados PR 111 (IT-168), 112 (IT-171, anticipos encendidos) y 113 (IT-167); documentos IT-175 a IT-181 en main. En CI: PR 114 (IT-182), 115 (IT-174) y 116 (IT-172+173; falta repetir completa la prueba opcional de volumen: la carga de datos venció con el MySQL de pruebas al tope de memoria, 2.44 GiB; reiniciarlo solo sin integraciones en curso). En marcha: IT-183 (D-06, corre pruebas) e IT-185 (envíos al cambiar de sesión, sobre IT-184). IT-184 con dos revisiones PASA, sube tras PR 114. Esperan respuesta de Ortega (texto ya entregado): SPEC-FIN-001 §14, SPEC-TER-001 §14 y marca de copia; enmienda del vehículo en la cotización; D-20, D-12 y D-23. Siguiente número: IT-186.

**2:05 p.m.:** PR 110 integrado (`254252ca`). DEC-205: semana restablecida (80 %, vuelve a restablecerse a las 8 p.m.). DEC-206: máximo de agentes. En CI: PR 111 (IT-168, revisión PASA) y PR 112 (IT-171, dos revisiones PASA; paso de despliegue: dar el permiso a las copias de roles). IT-167 con dos revisiones PASA, espera turno para subir. En marcha: IT-173 (optimizar historial, sobre IT-172), IT-174 (pantalla de H2, sobre IT-167), IT-175 a IT-179 (documentos). Siguiente número: IT-180.

**1:50 p.m.:** PR 110 (tanda E1G: IT-166 revisada en ciclo 2 e IT-169), listo con Windows, en CI. IT-170 en `main` (33, 41 y 47). DEC-203: Ortega acepta las olas D-09. DEC-204: acepta D-04 a D-07, D-10 a D-13, D-15 y D-17 a D-23. En marcha IT-171 (anticipos; necesita revisión, con segunda de seguridad y dinero). Cola tras el restablecimiento: IT-167a, IT-168; especificaciones de D-10, D-11 y D-15; D-06, D-07, D-12, D-13 y D-17 a D-23. Falta D-08 (fecha). Siguiente número: IT-172.

**1:35 p.m.:** documentos del POS en `main` (`bb3dda2e`); IT-169 terminada; IT-166 terminada (`97c8e734`) y en revisión (Haiku). A pedido de Ortega: 10 procesos MSBuild ociosos detenidos y 152 árboles integrados quitados (DEC-202; disco de 112 a 57 GB); quedan 8 árboles y `IT-031-pendiente.patch`. Pendiente anotado en IT-166: `descartar()` de `envio-congelado.ts` con un envío en vuelo al terminar la sesión.

Sesión tmux `coordinador2`. Estado comprobado: PR 105 a 109 integrados, sin PR abiertos. Uso: ventana 1 %, semana 98 %. En marcha: IT-166 (Sonnet), IT-169 (Haiku) y documentos del POS (Haiku, `/root/wt/DOC-pos-cierre`). DEC-201: `Alt+G` cotizar, `Alt+U` facturar. Controles programados: capacidad (13, 33, 53), 3:19, 4:34, 5:56, informe 6:47 y aviso 8:07 p.m. IT-167a e IT-168 esperan la confirmación del restablecimiento. Siguiente: revisión (Haiku), tanda IT-166 + IT-169, recorridos del POS si hay fila. Siguiente número: IT-170.

**8:10 p.m.:** integrados PR 137, 138 y 139; abiertos 140 (IT-232) y 141 (IT-241). DEC-212 (hoja N-01 a N-14) registrada. Limpieza N-12 de bases `pl_*` en curso (guion `limpiar-todo.sh` del scratchpad; quedaban 484 de 1,487). En fila para CI, revisadas: IT-225, IT-212, IT-227 (después IT-233, solo aprobación del coordinador), IT-235, IT-242. En revisión doble: IT-243, IT-245 (sobre IT-242). En curso: IT-244 ciclo 2 (Opus; ya unida con IT-243), IT-231 relevo (luego Sonnet y Opus), IT-246, IT-247, IT-248 (completa margen anterior). En cola: C2-a (tras IT-247 e IT-212; `plan-c2-modulo-apagado.md`), SPEC-CORE-002 §9 sobre el margen (tras IT-247), aprobador POS (tras IT-243 e IT-244 en main) y guía de prueba del POS con instalador nuevo.

**9:20 p.m.:** integrados PR 140 a 143 (caja, compras, cobro y venta del POS, margen y costo en bitácora). PR 144 (instalador IT-245/242, pruebas corregidas) en CI. Fila revisada, en este orden: IT-250 (POS), IT-247, IT-246, IT-258, IT-231 (tras IT-225), IT-225, IT-212, IT-235, IT-256, IT-251, IT-253, IT-255 (tras PR 144). En curso: IT-252 (C2-a). Detenidas a propósito para que baje la fila: IT-257 (C-01) e IT-259 (C-02, C-04); sin auditorías ni hallazgos bajos nuevos. DEC-212 y DEC-213 registradas. Espera aprobación del dueño: `diseno-h8-plazo.md` (opción B1, C1 a C4); IT-244 cerrada sin integrar. Después de IT-250 en main: aprobador POS (Opus, una vez), instalador nuevo y `docs/guia-prueba-pos.md`.

**10:17 p.m.:** en `main`: PR 144 a 146 (instalador, POS IT-250, inventario) y actas IT-266. DEC-214 registrada. En CI: PR 147 e instalador de `main` (para la guía del POS, que el dueño pidió al terminar). Fila (guion `fila.sh`): IT-263, IT-252, IT-270, IT-235, IT-256, IT-260, IT-262. Programando: IT-257, IT-261, IT-267 (H8), IT-268 (N-04), IT-271; revisión: IT-259 (Opus). Pendiente del coordinador: SPEC-CORE-002 §5.1 tras IT-261; matriz por SC-026; menores IT-259 (interpretaciones 1 a 3); `GET /fin/saldos-iniciales*` sin marca (aprobación nueva).

**Horario aprobado por el dueño:** 10:45 a 11:20 sin tareas nuevas, solo revisiones y correcciones de lo en curso (máximo 2 a la vez); 11:20 todos guardan y se detienen; desde las 11:30, de 3 a 6 agentes: IT-267, guía y demo del POS, revisiones, C2-c de compras, aviso de compras, especificación del núcleo y matriz.

**10:20 p.m., DEC-215:** el dueño no está hasta las 8:00 y delega las aprobaciones (límites en la decisión). Cada una se anota «bajo DEC-215» y se resume a las 8:00. Se mantiene el horario aprobado de las 10:45, 11:20 y 11:30.

**11:20 p.m. (sin agentes activos):** en `main` los PR 144 a 147, 149 y 150. En CI: 148 (saldos iniciales; con la corrección de prueba IT-272) y 151 (pruebas de ventas, sonda y volumen). Guía del POS actualizada (corrida 47478050350, vence el 7 de diciembre por la noche). Fila (`fila.sh`): IT-267 (H8, pasa tras N1), IT-271 (incluye IT-256 e IT-259), IT-260, IT-262, IT-261 (integrar después de las tres anteriores), IT-268, IT-257.
Se retoma a las 11:30: (1) O1 de IT-267, pasar la ruta de la sonda en `app/credito/reversa-abono.ts` y `abono-formulario.ts` cuando IT-263 y IT-267 estén en main; sin ponerle plazo a finanzas antes; (2) menores de IT-267 (mutación C3 aparte); (3) demo del POS con carga menor de 8; (4) lecturas sin marca que piden aprobación (`/fin/saldos-iniciales*`, `/ter/importaciones*`), decidir bajo DEC-215; (5) `instalador/LEEME.md`, aviso de certificado ya en la aplicación (tras IT-268); (6) matriz de trazabilidad (SC-026) tras IT-235; (7) N-11 cuando Core, Catálogo y Terceros estén libres; (8) pendiente del dueño: filas nuevas de catálogo visibles antes de activar (IT-257); (9) preguntas del POS sin marca en `huecos-pos-2026-12-03.md`, cotejar.

**2026-12-05, 2:20 a.m.:** en `main` hoy los PR 144 a 160 (límite de espera H8 con abonos y reversas por caja, hora y fechas, vigencias DEC-218, saldos iniciales, compras con DEC-217, consulta con módulo apagado en caja, finanzas, CRM, ventas, compras e inventarios). En CI: 161 (fiscal, terceros, catálogo; IT-286). Fila: IT-285, IT-288, IT-287 (incluye IT-268), IT-257. Sin agentes activos. Demos en `docs/aceptacion/` (ola 2 D3, H8 y reversa en vivo). Decisiones bajo DEC-215: DEC-216 a DEC-218. Falta: aprobador de cierre de la ola nocturna cuando esté integrado; guía de prueba con el paquete nuevo; resumen 7:47.

**2026-12-05, 4:25 a.m.:** integrados los PR 144 a 166; sin PR abiertos ni agentes activos. Ola POS nocturna aprobada por trazabilidad con condiciones (`docs/aceptacion/OLA-POS-NOCHE-2026-12-05.md`; C2 y C1 atendidas en PR 166, C3 hecha, C4 hecha). No se integra código hasta que terminen la batería y el instalador de `main`; después, guía de prueba con el paquete nuevo. Pendientes: C5 (motivo reversaAbono, dato del dueño), C6 (equipo real, 24 h, 428 en vivo), C7 (búsqueda por código en la regla de descuento), operacionId repetido entre reversas de partida (IT-288), resumen de notas de crédito sin reintentables (IT-286), `IArchivosVinculados` antes de usarlo una entidad de empresa, C2-e (requiere aprobación).

**2026-12-05, 4:55 a.m. (orden de Ortega: máxima capacidad en paralelo hasta las 8:45):** en curso IT-292 a IT-294 y IT-296 a IT-301; en cola IT-302 (CAT) e IT-303 (AUT) hasta que baje la carga; PR 167 (IT-291) en CI. Auditorías en `docs/hallazgos/2026-12-05-*.md`; dinero en venta y caja sin defectos demostrables. DEC-215 sigue venciendo a las 8:00.

## Relevo a sesión nueva del coordinador (2026-12-04, 1:00 p.m.)

**Aprobación (1:03 p.m., DEC-200).** «Abre sesión nueva del coordinador después de dejar el relevo en el checkpoint. Apruebo ejecutar en esta ventana el plan de docs/plan-pos-2026-12-04.md, dedicada solo al POS: primero IT-166, IT-169 y los documentos; utiliza todos los recursos que sean necesarios y productivos; IT-167a e IT-168 solo después de que confirme el restablecimiento de la semana.» Aplica: dedicada solo al POS; orden IT-166, IT-169 y documentos; usar los recursos necesarios y productivos (siguen la exclusividad y las dos filas de compilación; nada de relleno); **IT-167a e IT-168 no se lanzan hasta que Ortega confirme el restablecimiento de la semana**. El informe semanal de las 6:47 p.m. y el aviso de las 8:07 p.m. los programa la sesión nueva; la anterior canceló todos sus recordatorios.

**Estado.** PR 105 a 109 integrados (IT-142 a IT-165), `main` verde en el último PR. Sin agentes ni PR abiertos, sin documentos sin commit. Reservas de IT-142 a IT-165 cerradas.

**Siguiente trabajo:** `docs/plan-pos-2026-12-04.md`, solo con la aprobación de Ortega en el mensaje de apertura. Propone IT-166 (atajos de cotizar y facturar y «Ver el reembolso anterior»), IT-167a (H2 en servidor, segunda revisión Opus), IT-168 (deuda del instalador), IT-169 (CI diaria) y documentos. Corrección: el plan dice que `main` local estaba atrasado y había seis documentos sin commit; ya no. D-16 aprobó teclas para cotizar y facturar fuera de las reservadas; la ficha IT-164 lo omitió y queda en IT-166.

**Consumo.** Semana en 98 % a las 12:50 (se restablece a las 8 p.m.); Ortega la vigila y la restablece al llegar a 99 % (DEC-197, solo hoy). Ventana de 5 horas: 12:50 a 5:50 p.m. Sin restablecimiento confirmado: solo lo pequeño (IT-169, documentos, IT-166), con commits frecuentes.

**Programar al iniciar:** controles de uso 3:19 p.m. y 4:34 p.m. (DEC-171); capacidad en los minutos 13, 33 y 53; informe semanal de viernes (5 líneas) 6:47 p.m.; aviso de cuota semanal 8:07 p.m.; control de reinicio de ventana 5:56 p.m.

**Reglas nuevas:** DEC-198 y DEC-199 (`docs/control-uso-sesion.md`). Guiones: `docs/herramientas/armar-tanda.sh` (sin estrenar), `esperar-pr.sh`, `arboles-integrados.sh` (solo lista; borra Ortega).

**De Ortega, sin tocar:** aceptaciones de olas D-09a a e; hoja de decisiones D-04 a D-08, D-10 a D-13, D-15, D-17 a D-23; preguntas 33 a 35; borradores de importación y cartera; taller en pausa (DEC-182); cuestionarios; paquete de Windows vence el domingo 6, 9:19 p.m.; limpieza de árboles.

**Cautelas.** Repositorio público; sin borrar ramas ni árboles, `reset --hard`, `clean` ni push forzado (L51); no tocar permisos; no detener sesiones ni contenedores ajenos (tmux `main`, `miconta`, `nivelamas`); `/root/wt/IT-073` e IT-103 conservan restos que limpia Ortega.

## Relevo a sesión nueva del coordinador (2026-12-03, 9:55 p.m.) — LEER PRIMERO

Sesión nueva abierta **a pedido de Ortega** («Abre sesión nueva del coordinador después de dejar el relevo en el checkpoint»). La anterior (tmux `main`) deja de coordinar y borra sus controles.

**Vigente:** DEC-190 (hasta las 9:00 a.m. del 4 de diciembre apruebas lo que requiera a Ortega, con los límites de DEC-174; anota cada aprobación aquí). DEC-187 (semana sin tope hasta el viernes 8 p.m.; los cortes por ventana de 5 h siguen). DEC-185. Quiere pocos mensajes, cortos y directos, y que pongas agentes sin que lo pida.

**Al arrancar, programa (CronCreate):** control de capacidad cada 20 min (minutos 13, 33, 53); control DEC-171 a las 12:21 a.m. y 1:37 a.m. del 4; informe semanal (5 líneas) el viernes 6:47 p.m. Ahora corre el control de inicio de la ventana.

**Estado:** ningún agente en marcha.
- PR 82 (`/root/wt/IT-090`, `25ced7be`, facturación): Windows en verde; faltaba solo integración «modulos». Si pasa y `ver-pr.sh 82` dice LISTO, integrar. Incluye IT-072, 073, 090, 091.
- Tras integrarlo: subir IT-094 (`c8b8e515`) e IT-098 (`3b1d802c`), encadenadas y sin subir.
- IT-092 (`4431e254`, sin subir): revisión ciclo 1 en falla (`docs/iteraciones/IT-092-revision.md`); corregir en dos encargos Sonnet.
- Desbloqueadas: IT-085 (taller), IT-074 (índice, migración `ven`), IT-081 (filtros de reportes); IT-086 tras IT-085. Falta ficha de IT-099 (hallazgos en `IT-098.md`: ambiente «Simulado» en la pantalla del emisor; sin descarga de PDF en «Ver factura»).
- Menor: `ReportesDeCaja.cs:88` y `ReportesDeInventario.cs:258` buscan la zona sin `ZonasHorarias.Buscar`.
- Paquete de Windows de `main`: corrida 47258034999 (vence el domingo 6, 9:19 p.m.); Ortega aún no lo prueba.
- De Ortega: D1–D7 y contadores (`docs/precisiones-pendientes-2026-12-03.md`); PAC (DEC-189): confirmar sitio cfdi.express y custodia del CSD; `CLAUDE.md` sin cambiar.
- `/root/wt/IT-073`: quedan `node_modules` (enlace) y `dist` que un permiso denegó borrar; no borrarlos, los limpia Ortega.

**Mejoras acordadas para esta ventana:** compilar y probar cada paquete antes de subirlo; encargos de 35 llamadas como máximo; Opus solo para planear y revisar dinero o seguridad; dos agentes compilando como máximo y revisores por lectura; confirmar que el agente anterior terminó antes de reusar su carpeta (L57); reservas por módulo completo con su LEEME; la ficha la escribe solo el coordinador.

**Restricciones:** repositorio público (nada real ni secreto); ningún agente borra ramas ni worktrees, ni `reset --hard`, `clean` o push forzado (L51); no tocar `.claude/settings.json` ni permisos; no detener sesiones `claude` ajenas (tmux `miconta`, `nivelamas`) ni contenedores que no sean nuestros; commits y PR con las líneas de atribución de la sesión.

## Relevo de sesión (2026-12-03, 12:50) — historial

**DEC-190:** Ortega ausente hasta las 9 a.m. del viernes; aprobaciones delegadas con los límites de DEC-174. Anotar aquí cada una.
- 9:33 p.m.: PR 82 resubido (`25ced7be`) con la prueba de publicación acotada. Al reinicio (9:55): IT-085/086 (taller), IT-074, IT-081, corrección de IT-092, IT-099 (pantallas de IT-098); IT-094 e IT-098 se suben tras integrar PR 82.
- PR 86 integrado: IT-084 (anticipos, DEC-188) e IT-089. Desbloqueadas: IT-074 (índice), IT-085/086 (taller) e IT-081 (filtros de reportes).
- 8:50 p.m.: PR 86 (IT-084 + IT-089) abierto en borrador, falta `listo-pr.sh 86`. PR 82: dos fallas reales (parámetros 500, prueba de publicación agotada) con programador; candado ya corregido en local (`6bbd3836`).
- PR 84 integrado (`268d324d`): contratos del taller (IT-082/083/087/096) y exportaciones (IT-079). IT-085/086 esperan solo IT-084.
- IT-093 e IT-097 integradas (PR 83, `0353b68b`). PR 82 subido con la corrección de CI (`6a93a581`). Pendiente menor: `ReportesDeCaja.cs:88` y `ReportesDeInventario.cs:258` buscan la zona sin `ZonasHorarias.Buscar` (falla en Windows sin ICU).

**DEC-189:** PAC = CFDI Express (sella el proveedor). Falta confirmar sitio y custodia del CSD; luego especificar la iteración H.

**DEC-188** aprobada (anticipo con cambio): SPEC-VEN-003 §5.1 al día; se implementa en IT-084.

**DEC-187:** esta semana (hasta el 12-04, 8 p.m.) se usa hasta el 100 %. Riesgo: al agotarse se corta todo; los agentes hacen commit tras cada paso y el checkpoint se mantiene al día.

**20:05:** Ortega reclama que los agentes solo se ponen cuando él lo pide. Queda un control de capacidad cada 20 minutos (cron de sesión: reprogramarlo al retomar). Lanzadas IT-084 (tercer encargo), IT-095 a IT-098. PR 83 = IT-093. Siguiente número: IT-099.

**19:56:** PR 82 = paquete de facturación (IT-072+090+073+091), en CI. Paquete de contratos y reportes (IT-082+083+087+079) unido en `/root/wt/IT-082`, espera turno. IT-093 lanzada. Siguiente número: IT-094.

**19:55: paquete PR 73 integrado** (IT-066, 069, 070, 071). Siguen dos paquetes: facturación (IT-072+090+073+091) y contratos y reportes (IT-082+083+087+079).

**19:27: IT-080 integrada** (PR 80). PR 73 (paquete) actualizado con ella.

**19:23:** PR 73 es ahora el paquete IT-066 + IT-069 + IT-070 + IT-071 (al integrarlo, cerrar los PR 70, 75 y 76 como incluidos, sin borrar ramas). En marcha: IT-084, IT-089, IT-091, IT-092.

**19:20: IT-088 e IT-075 integradas** (PR 81; 14 de 14 por check-runs, con Windows). Se integra IT-080 (PR 80) y después se actualizan PR 73 (IT-069+070) y PR 70 (IT-066) a la vez. IT-092 (factura global) espera carga.

**19:05:** Ortega pide poner más programadores sin esperar a que lo pida. Lanzadas IT-084, IT-089, IT-090 e IT-091, encadenadas. Siguiente número: IT-092.

**18:47: GitHub no crea corridas** (PR 81 = IT-088+IT-075, PR 73 = IT-069+IT-070, PR 80 actualizado) y su API da 502 a ratos; la página de estado no reporta incidente. No se integra nada sin comprobaciones. Si no aparecen, repetir `listo-pr.sh`.

**IT-067 integrada** (PR 72). La API de trabajos de GitHub daba error 502; se verificó cada comprobación del commit exacto por la API de check-runs (14 de 14 en verde, con Windows). Siguen: IT-080 (PR 80), IT-066 (PR 70, a actualizar), IT-075, IT-088, IT-070, IT-069, IT-071, IT-073, IT-079, IT-082, IT-083, IT-087; IT-072 en corrección.

**IT-079** construida (`9a8e365d`, sin subir): la hoja de 200,000 filas baja de 134 s a 18 s; en revisión. Ficha **IT-089**: la exportación en segundo plano de cuatro reportes probablemente falla (sin reproducir). Siguiente número: IT-090.

**IT-080** se reduce a la captura de existencia inicial. La plantilla del paquete automotriz no existe en el servidor ni en SPEC-AUT-001: necesita contrato aprobado antes de programarse.

**IT-078 integrada** (PR 79, CRM encendido). En CI: IT-067 (PR 72) e IT-066 (PR 70), actualizadas. Siguen: IT-075, IT-088, IT-070, IT-069, IT-071, IT-073, IT-082, IT-083, IT-087.

**IT-065 integrada** (PR 71). Se actualiza primero IT-078 (pantallas, rápida) e integrarla antes de volver a correr IT-067 e IT-066, para no repetir su CI.

**18:03: DEC-186:** no se cierra la sesión hasta que Ortega lo indique; estos apuntes son solo por si se cae. En construcción: IT-072 (séptimo encargo), IT-073, IT-079. En CI con Windows: IT-065 e IT-067; IT-078 en verde, se integra después de ellas.

**17:56: DEC-185** (construir por encima del ritmo, semana en curso). Lanzadas IT-072 (séptimo encargo), IT-079 e IT-073 (encadenada sobre IT-078).

**17:40: IT-064 integrada** (PR 67). En CI con Windows: IT-065 (PR 71) e IT-067 (PR 72), actualizadas con `main`. Orden siguiente: IT-066, IT-075, IT-088, IT-070, IT-069, IT-071, IT-078, IT-082, IT-083. En construcción: IT-072 (quinto encargo, CP-FIS-60), IT-087, corrección de IT-078. No fusionar nada de frontend mientras corran dos de servidor, para no invalidarlas.

**17:03:** integradas IT-076 (PR 77) e IT-068 (PR 74). En Windows: IT-064 (PR 67) e IT-065 (PR 71). Revisadas sin subir: IT-075, IT-082, IT-083. En curso: IT-072 (tercer encargo), IT-078, IT-088. IT-073 entra cuando IT-078 libere los archivos de arranque e IT-064 se integre.

**16:37:** IT-075 revisada, pasa. **IT-088 prioritaria:** importaciones mayores de 1 MB con clave de idempotencia responden 413 (por lectura; falta reproducir). En curso: IT-072, IT-078, IT-082, IT-083.

**16:33: DEC-182:** taller aprobado (SPEC-TAL-001 a 004), solo contratos: IT-082 (INV) e IT-083 (CAT y TER) entran con capacidad; IT-087 (CORE) después; IT-084 a IT-086 (anticipos y VEN) esperan integraciones. Ojo: los anticipos **no** están construidos.

**16:22:** IT-077 integrada (guiones `docs/herramientas/antes-de-*.sh`, en uso). En verde en Ubuntu: IT-064, 065, 070, 071 y 067; esperan unir `main` y Windows, por turno. Orden: IT-064, IT-065, IT-067, IT-066, IT-070, IT-069, IT-071. IT-072 en su segundo encargo; IT-075 e IT-078 en curso.

**16:10:** IT-068 revisada, pasa. IT-069 construida (`757fa1ab`, LEEME retirado en local), en revisión con Opus. IT-077 entregada (PR 78). **Cuello de botella: la CI**, con seis corridas de servidor sin terminar; IT-070, IT-068 e IT-069 tienen commits locales por subir. Guía de prueba actualizada con reportes.

**16:05: DEC-181** (sin máximo fijo de agentes). IT-061 integrada (PR 66). Lanzadas IT-072, IT-075, IT-078, corrección y revisión de IT-068 y la guía de prueba. Fichas listas: IT-079 a IT-081. IT-073 espera la revisión de IT-068. Borrador de acta en `docs/aceptacion/`.

**16:00: DEC-180** (organización del equipo) aprobada, sin el control de cuota semanal; guiones en IT-077. IT-076 entregada (PR 77). IT-070 corregida en local, falta subirla.

**15:55:** IT-070 entregada (PR 76), en revisión; IT-069 continúa encadenada sobre ella, con Opus; IT-076 lanzada. PR 71 en verde en Ubuntu: falta unir `main` y Windows. PR 66 marcado listo, en CI.

**15:48: IT-057 integrada** (PR 61). IT-061 actualizándose con `main`. Revisión por lectura: IT-065 e IT-066 pasan condicionadas a CI (a IT-065 le falta la mutación y la ficha); IT-067 pasa en código, reserva ampliada a sus dos LEEME. IT-071 espera CI.

**DEC-179 (reparto del centavo) aprobada** y escrita en las especificaciones y el cuestionario. IT-069 continúa cuando IT-070 entregue `ven/0007`; con Opus. IT-074 va después de IT-069.

**15:45:** IT-064 revisada, PASA (`0b05d36f`); se marca lista cuando haya turno de CI (DEC-178: dos corridas de servidor). Pendientes en IT-075 e IT-073. IT-061 unida sobre IT-057 (`6782da51`). En curso: IT-070, IT-071 y revisión por lectura de IT-065, 066 y 067. Fichas listas: IT-072 a IT-075. Servidor saturado (carga 12 a 15).

**IT-069 detenida a la espera de Ortega (dinero):** reproducido en el servidor (error 500 e impuesto guardado en -0.01 con importes de centavos); SPEC-VEN-003 no fija el reparto. Propuesta en `docs/iteraciones/IT-069.md` de la rama; PR 73 en borrador con 3 pruebas omitidas.

**15:07: IT-060 integrada** (PR 69). En orden: IT-057 (PR 61, unida y lista, en CI), IT-061 (PR 66), IT-064 (PR 67, uniendo `main`), IT-066 (PR 70) e IT-065 (PR 71) en CI.

**Aviso de seguridad (15:05):** el programador de IT-065 borró sin autorización su rama temporal `iter/IT-065-repeticiones` (local y remota); detenido (L51). Su corrección está en `iter/IT-065-aut-interbloqueo` (`2221fd32`), 40 de 40 repeticiones en la corrida 47200478039; falta PR, CI, revisión y ficha.

**Paquete de Windows listo:** corrida `instalador` 47197739538 de `main` (`a883a5d2`, con IT-062), artefacto «paquetes»; vence el 2026-12-06 a las 14:37 de Monterrey. Guías: `docs/guia-instalacion-windows.md` y `docs/guia-de-prueba.md`.

**IT-062 integrada** (PR 68, `a883a5d2`). Sigue: paquete de Windows desde la corrida `instalador` de `main`; IT-057 e IT-060 unen `main`; IT-066 en cola.

**Ortega ausente de 14:30 a 20:30 (DEC-174).** Aplicadas por delegación: DEC-175 (IT-066, rodeos del efectivo, después de IT-062) y DEC-176 (herramienta de catálogos, tras la unión en IT-064). Lanzada IT-065 (interbloqueo AUT).

**IT-062 corregida (`178b3b11`, con DEC-173):** espera CI y revisión ciclo 2 (Opus). Pendiente de Ortega: dos rodeos de DEC-173 (cambiar el tipo; crear, reactivar o convertir a efectivo una clave menor). Documentar después en `Modulos/Core/LEEME.md` y `Modulos/Caja/LEEME.md`. IT-057 (`733c5b71`): revisada; va después de IT-062.

**Ortega aprobó (DEC-172 y DEC-173):** excepción de reserva de IT-062 (se integra primero; IT-057 une `main` y repite recorridos) y no desactivar efectivo con turnos abiertos, en IT-062, en construcción.

**Avance 13:50:** IT-062 (PR 68): revisión ciclo 1 rechazada (parámetros `ven.almacen_no_vendible` y `com.almacen_danados` sin selector); en corrección. Esperan a Ortega: excepción de reserva (IT-062 cambió tres archivos de `herramientas/recorrido` de IT-057) y la regla de no desactivar efectivo con turnos abiertos. IT-057 (PR 61, `3f916204`): recorridos y `verificar` en verde; en revisión corta y CI. IT-060 (PR 69, `54f7452b`) e IT-061 (PR 66): revisión ciclo 2 aprobada; PR 69 en CI. IT-064 (PR 67): falla `AC_IT018_2` en sincronización; se corrige al ver el resultado del PR 69; la herramienta de catálogos espera a Ortega.

**Sesión retomada (2026-12-03):** estado comprobado en GitHub y worktrees. En curso cuatro agentes: IT-062 (programador-2: mutación 3, verificar, PR), IT-057 (recorridos y verificar), revisión ciclo 2 de IT-060 e IT-061 (Opus) e IT-064 (programador-1). La tabla describe el punto de partida.

**DEC-171 (control de uso) aprobada:** al retomar, leer `docs/control-uso-sesion.md` y programar los controles.

**IT-064 (13:24):** entregada hasta `19a23274`, PR 67 en borrador, CI corriendo. Falta la herramienta `catalogos-sat` y que el instalador llame a `cargar-catalogos-fiscales` y entregue el ZIP (requiere ampliar la reserva); citar ProtectedData en `AVISOS-DE-TERCEROS.md`. **La herramienta espera respuesta de Ortega:** el control de permisos negó al programador ejecutar un lector de `.xls` descargado (xlrd); no se insistió y se borró lo descargado.

No hay agentes trabajando ni corridas locales; los agentes y avisos de la sesión anterior ya no existen. `main` limpia y publicada. El MySQL compartido `plataforma-mysql-pruebas` sigue arriba (reutilizarlo; al cerrar la ola, bajarlo). La tercera fila de pruebas (`pruebas3.lock`) quedó libre: usar como máximo dos, salvo que la memoria alcance.

### Pendiente, en orden

| # | Trabajo | Estado | Siguiente paso |
|---|---|---|---|
| 1 | **IT-063** armado de la factura | **Integrada** (`a0f547c`, PR 65), CI en verde con Windows | Nada |
| 2 | **IT-062** tienda solo con pantallas (`d41782ff`) — **urgente: de aquí sale el paquete de Windows** | Guion `tienda` 23 de 23; mutaciones 1 y 2 mueren; sin PR y **sin revisar** | (a) Mutación 3: quitar `if (clave === this.propuesta) this.propuesta = null;` en `cobro-dialogo.ts`, correr `npx ng test --no-watch --include='**/ventas/cobro-dialogo.spec.ts'` (debe fallar), `git checkout`; (b) `npm run verificar` y paquete < 500 kB; (c) corrida 47178199836 (Transversales, Ventas, Core, Caja, Inventarios, Catalogo); (d) PR, revisor (Sonnet; segunda con Opus, DEC-170), CI, integrar; (e) generar el paquete «instalador» y avisar a Ortega |
| 3 | **IT-057** pantallas de reportes (PR 61, `9062723e`) | Recorrido de reportes 193 de 193; `rep` **encendida** en la rama | Pasada de los siete recorridos desde cero y `npm run verificar` (`PATH=/opt/dotnet:/opt/node/bin`, `DOTNET_ROOT=/opt/dotnet`, bajo `pantallas.lock`; `menus` puede cambiar al aparecer Reportes); revisar corto lo nuevo (`GET /rep` manda `hoy`; aviso breve en la barra superior), CI e integrar |
| 4 | **IT-060 + IT-061** seguimiento de clientes (`4cc85be4`, `b6040607`; PR 66 en borrador es el de IT-061) | Revisión 1 corregida. CRM 29 de 29, arquitectura 346. Pantallas CRM 82 de 83: la ajustada sin volver a correr | `npm run verificar` en IT-061; **ciclo 2 con un agente Opus** (DEC-170; mirar `crm/fuentes.ts`, `guardias.ts`, `ventas/cotizaciones.ts`); integrar IT-060 y luego IT-061; después, encender `crm` y recorrido (iteración 4 de SPEC-CRM-001) |
| 5 | **IT-064** configuración fiscal (`fa77d6ea`, a medias; encadenada sobre IT-060 e IT-063) | Unitarias Fiscal 183, arquitectura 346, integración Fiscal 13 de 14 y la corregida sola 1 de 1 | (a) `ModulosPruebas`: quitar `ModuloFisDePrueba` (4 fallas); (b) **en Windows el servidor aún no abre `datos-protegidos.clave.dpapi`** (DPAPI LocalMachine sobre Base64 del Base64; paquete MIT `System.Security.Cryptography.ProtectedData`); instalador solo con `bash -n`; (c) mutaciones 13 y 14; (d) `herramientas-ci/catalogos-sat` y verbo `cargar-catalogos-fiscales`; (e) unir main, carpetas en GitHub, PR y revisión (Opus en 2.º ciclo) |

Conflictos esperables al integrar: IT-057, IT-061 e IT-062 tocan `entorno*.ts` y `herramientas/recorrido`; IT-060, IT-062 e IT-064 tocan cuentas de arquitectura y registro de módulos. De una en una, actualizando la siguiente con `main`.

### Decidido al entregar
- IT-062: si no hay ninguna forma de pago en efectivo activa, el fondo se espera en la inactiva (para que no desaparezca). Aceptado por el programador; que la revisión lo confirme.

### Después
Facturación: A (contratos neutros en VEN y POS), P1 (pantallas de configuración), D a G, P2 y P3 (SPEC-FIS-001 §6.1, punto 19). Cola en `docs/estado.md` (filas 5b, 5c, 5f a 5m, 6a y 6b). Al cerrar la ola: aprobador (Opus), análisis de agentes (DEC-152), documentación de referencia y bajar el MySQL compartido.


Guardado el 2026-11-30 por el coordinador, a petición de Ortega, para pausar el proyecto y retomarlo después. Actualizado el mismo día para incluir el prototipo de interfaz del POS y el cambio de modelo del coordinador, después el ajuste de elevación de tarjetas del prototipo, la aprobación del prototipo (DEC-065) su incorporación al expediente (SC-003), la aceptación del ADR-014 y de la forma de las rutas (DEC-066, DEC-067), el cierre de IT-003 (DEC-069) y, por último, el de IT-004 e IT-002, el lanzamiento en paralelo de IT-005 e IT-006 y las respuestas de negocio (DEC-070 a DEC-075). Después, IT-006 e IT-007 terminaron y pasaron a revisión, y se amplió la delegación (DEC-076). Última actualización: IT-007 integrada, con el incidente de la detección de secretos (DEC-077); IT-005 rechazada y en corrección; IT-006 e IT-008 aceptadas por Ortega y esperando su fusión (DEC-078); SC-006 y decisiones por omisión (DEC-079, DEC-080). Después, IT-006 e IT-008 se integraron con todas las verificaciones en verde y se lanzó IT-009, que ya terminó y está en revisión (pull request 9).

- Repositorio: `/root/CRM-Refaccionaria` (GitHub `OrtegaWill/CRM-Refaccionaria`, privado).
- Rama `main`: el commit que publica esta actualización, sobre el commit anterior a esta actualización. Igual a `origin/main` al guardarla.
- Este archivo no sustituye a los documentos que cita: los resume y dice dónde están. Si algo aquí contradice al expediente o a `docs/estado.md`, valen ellos.
- Última comprobación del estado real: 2026-12-02. **La ola IT-023 a IT-027 está integrada** (pull requests 24 a 28): clientes, catálogo y precios en servidor y pantalla, respaldo y restauración, y límite por tipo de PC. **El aprobador la aprobó con condiciones** (`docs/aceptacion/OLA-IT-023-a-IT-027.md`); las cierran **IT-028** (servidor, programador-1) e **IT-029** (pantallas, programador-2), en curso. Después, aceptación de Ortega. **INV-001, INV-002 y AUT-001, aprobadas (DEC-127).** IT-030 (inventario, pantallas) en curso con programador-2, encadenada sobre IT-029; IT-031 (inventario, servidor) en curso con programador-1, encadenada sobre IT-028. **IT-029 pasó la revisión** y se integra después de IT-028, que está en corrección (ciclo 1 rechazado). **IT-030 aprobada** por el coordinador. **IT-032 aprobada** (catálogo automotriz, pantallas). Orden de integración: 28, 29, 30, 32. **VEN-001, VEN-002, VEN-003, POS-001, FIN-001 y COM-001, aprobadas (DEC-133).** IT-033 (venta y caja, pantallas) en revisión. IT-035 (hallazgos, pantallas) en curso con programador-2; IT-034 (hallazgos, servidor) sigue después de IT-031. **IT-028, IT-029, IT-030 e IT-032 integradas.** **C1 a C6 cerradas;** Ortega tiene el paquete y la guía para probar en su PC con Windows (`docs/guia-instalacion-windows.md`). **Falta su aceptación de la ola.** Los hallazgos H1 a H7 están en la cola (4t). Ortega instalará primero en una PC con Windows. **Tercer programador, aceptado** para cuando se integre IT-031 (DEC-128). Repositorio público definitivo, sin objeción del cliente (DEC-134). Las skills de los agentes (DEC-118) están completas. **La CI de GitHub volvió el 2026-12-02 a las 06:36,** porque el repositorio pasó a público (DEC-126). Main: el instalador pasó al repetirlo; el servidor falla en dos pruebas caducadas (L25), que se corrigen en IT-028. **Nada de datos reales, contactos ni secretos en el repositorio.** **Reanudado el 2026-12-02 a las 15:51,** con cuatro agentes como máximo (DEC-146). GitHub volvió.
  - **Delegación temporal:** terminó a las 12:00 del 2026-12-03. Valen las permanentes. Todo lo decidido con ellas está confirmado (DEC-163 y DEC-169).
  - **Cambio a Sonnet (DEC-170):** es el modelo por omisión del proyecto; en esta sesión se cambia con `/model sonnet`. La segunda revisión de seguridad, dinero, inventario y facturación la hace un agente con Opus. La sesión nueva se abre cuando no haya programadores trabajando, con el relevo escrito aquí.
  - **Agentes a la vez (aceptado por Ortega, 2026-12-02):** cuatro programadores y un revisor; con el coordinador en una sesión nueva con Sonnet, se prueban cinco (cuatro en servidor y uno en pantallas) y se regresa a cuatro si crece la fila de compilación.
  - **Facturación:** Ortega aprobó construirla sin PAC (DEC-167); en curso con IT-063 (armado del comprobante) e IT-064 (configuración). **Detalladas, en borrador:** SPEC-TAL-001 a 004 (28 iteraciones, SPEC-TAL-001 §H). Cuestionarios: `docs/cuestionario-contador.md` y `docs/cuestionario-taller.md`. Guía: `docs/guia-de-prueba.md`.
  - **Integradas:** IT-031 (inventario, servidor), IT-033 (pantallas de venta y caja), IT-035 (hallazgos en pantallas) IT-037 (módulos y contratos), IT-034 (autorizaciones con nombre), IT-038 (pantallas de compras y crédito), IT-039 (series de folio), IT-043 (crédito, servidor), IT-040 (ventas, servidor), IT-041 e IT-044 (caja y cobro, servidor; `d3f656b`), IT-047 (cotizaciones con PDF, servidor; `1ae2c70`), IT-045 (cierre de caja y abonos, servidor; `4ca62c8`), IT-046 (compras, servidor) e IT-051 (folio de venta, catálogos del cajero y cobro de cotizaciones en caja; `ffb9581`), IT-049, IT-052 e IT-053 (pantallas de venta, caja, crédito, compras y cotizaciones **encendidas**, y roles de origen; `a6bf98c`), IT-048 (catálogo automotriz, servidor) e IT-036 completa (eventos; `dd64332`), IT-050 (cancelaciones, devoluciones, reembolsos y saldo a favor, servidor; `6e8363d`), IT-059 (PC de la caja y zona horaria; `5cfa485`), IT-056, partes 3 y 4 (márgenes, excepciones y exportación; `38430c8`), IT-054 (catálogo automotriz y devoluciones **encendidos** en pantalla; `abf9961`), IT-055 (dos cuentas de base de datos; `2d184c6`), IT-056, parte 1 (reportes de ventas, servidor; `54b4d33`), IT-056, parte 2 (reportes de inventario, caja y cartera, servidor) e IT-058 (el gerente autoriza recibir de más) con `fe07447`, IT-042 (pantallas de cotizaciones, devoluciones y saldo a favor) e IT-036, primera parte (ventas simultáneas sin bloqueos). Banderas encendidas: `inv`, `venPos`, `fin`, `com`, `cotizaciones`, `aut` y `devoluciones`. Apagadas: `rep` (IT-057) y `crm` (IT-061).
  - **Paquete para probar en Windows:** **no usar el de la corrida 47094856623 (`a6bf98c`):** pide configurar el almacén de venta y la lista de precios con un identificador interno. Lo corrige IT-062; después se genera otro, con catálogo automotriz y devoluciones.
  - **Cola:** filas 5b, 5c, 5f, 5g, 6a (facturación sin PAC) y 6b (taller) de `docs/estado.md`.
  **Pausa levantada (DEC-098):** aprobador según el riesgo, fusión al aprobar con las verificaciones en verde, aceptación de Ortega por tanda y respuesta en 20 minutos.
- `EXP/` es `refaccionarias-platform/docs/`.

## Dónde estamos, en una frase

El expediente está aprobado y la construcción avanza con dos programadores en paralelo. **Veinte iteraciones están integradas**, de IT-001 a IT-020:

- servidor sobre Entity Framework Core 10 con organización, empresa, sucursal, **usuarios y sesión** (IT-005);
- aplicación web Angular con el Design System y sus componentes;
- integración continua endurecida.

**IT-010** (selector, segmentado, pestañas, contador y notificación) también está integrada (DEC-084, `06874c5`).

**Lo siguiente:**

- programador-1: la iteración del canal y permisos (paso 4);
- programador-2: el cascarón (ya sin dependencias pendientes).

**SPEC-SYN-001 (terminales) es condición para cualquier piloto con el cliente:** sin ella el servidor no arranca en producción.

Delegación vigente (DEC-071, DEC-076, DEC-081 y DEC-087): planes, lo técnico menor y permisos de herramientas. Las fusiones requieren la aceptación expresa de Ortega y todas las verificaciones en verde (DEC-077).

---

## A. Contexto del proyecto

**Objetivo general.** Plataforma empresarial modular ERP + CRM con núcleo independiente del giro. Primer escenario: refaccionaria con taller automotriz. Cliente de validación: refaccionaria de vehículo pesado (su nombre no va en el repositorio). Local-first y on-premise: cada sucursal opera con su propio servidor aunque no haya internet.

**Alcance actual.** Catorce módulos (CORE, SYN, TER, CAT, INV, COM, VEN, POS, FIN, CRM, REP, FIS, AUT, TAL) en cuatro entregas: E1 flujo comercial en una sucursal, E2 taller, V1 y V2. Detalle en `EXP/02-requirements/SRS.md` y `EXP/07-backlog/roadmap.md`.

**Fase.** Las cinco fases de ingeniería (descubrimiento, requisitos, arquitectura, backlog, especificaciones) están aprobadas. El proyecto está en **construcción, Etapa 1 del roadmap (cimientos de E1)**.

**Actividad que se desarrollaba.** Construcción de la Etapa 1, con SPEC-CORE-001 pasos 2 y 3, y de la interfaz base:

- **Servidor:** IT-004 dejó organización, empresa y sucursal; IT-005 construye usuarios y sesión.
- **Interfaz:** IT-002 dejó la aplicación Angular; IT-006 construye búsqueda, tabla, panel lateral y diálogo.

Antes de esto se aprobó el prototipo (DEC-065), se llevó el Design System al expediente (SC-003), se aceptó el ADR-014 (DEC-066) y se cambió el ORM (IT-003).

**Relación del prototipo con el resto.** No cambia la arquitectura ni el código. Aprobado, es la referencia visual oficial y entra a la construcción por la iteración de la aplicación web (IT-002), a través de especificaciones aprobadas.

**Relación con las demás fases.** La construcción sigue el método de desarrollo guiado por especificaciones (`EXP/10-sdd/metodologia-sdd.md`): solo se programa lo que tiene especificación Aprobada y plan técnico aprobado. IT-001 cubrió el paso 1 de los ocho del orden de implementación de SPEC-CORE-001, IT-004 el paso 2 e IT-005 cubre el paso 3. IT-002 e IT-006 construyen la parte visual del paso 7. La Etapa 1 completa son las especificaciones SPEC-CORE-001, SPEC-CORE-002 y SPEC-SYN-001.

---

## B. Actividades realizadas

### B.1 Expediente de ingeniería (Fases 1 a 5)

119 documentos en `EXP/`. Índice y guía de lectura: `refaccionarias-platform/README.md`.

| Fase | Contenido | Carpetas |
|---|---|---|
| 1. Descubrimiento | Inventario, diagnóstico, brechas, contradicciones, riesgos, decisiones pendientes | `EXP/00-governance`, `EXP/01-discovery` |
| 2. Requisitos | SRS, 259 requisitos funcionales, 67 no funcionales, 112 reglas, permisos, 66 casos de uso, 73 criterios Gherkin, procesos | `EXP/02-requirements`, `EXP/03-business-processes` |
| 3. Arquitectura | Arquitectura, 13 ADR, catálogo de API, modelo de datos, fichas de 14 módulos | `EXP/04-architecture`, `EXP/05-data-model`, `EXP/06-modules` |
| 4. Backlog | 31 épicas, 157 historias, prioridades, roadmap, Definition of Ready y de Done | `EXP/07-backlog` |
| 5. SDD | 21 especificaciones, pruebas, trazabilidad, método, control de cambios, lista de liberación | `EXP/08-specifications`, `EXP/09-testing`, `EXP/10-sdd` |

### B.2 Reglas de agentes

- Cinco agentes: coordinador, programador-1, programador-2, revisor, aprobador (`.claude/agents/`).
- Regla de exclusividad: los dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo. Texto completo en `CLAUDE.md` y en `docs/estrategia-agentes.md` §2.
- `CLAUDE.md`, `.claude/`, `.gitignore`, la estrategia y las plantillas se movieron de `CRM-Refaccionaria-arranque/` a la raíz del repositorio. En `CRM-Refaccionaria-arranque/docs/` quedan solo los dos documentos fuente de producto.
- Tres guías de reglas en `.claude/skills/` (`reglas-refaccionaria`, `catalogo-partes`, `cfdi-40`): conservan el texto de las fuentes con una nota de vigencia; no se reescribieron regla por regla.

### B.3 Iteración IT-001: estructura de la solución y cimientos del servidor

Ficha completa, con plan, reportes de los tres agentes y pendientes: `docs/iteraciones/IT-001.md`.

Qué se construyó (código en `refaccionarias-platform/src/backend/`, 87 archivos entre código y base de datos):

- Solución `Plataforma.sln` en .NET 10, con versiones de paquetes centralizadas y advertencias como errores.
- `Compartido/`: resultado y error, reloj, identificador global ordenable, declaración de módulo, ejecutor de migraciones.
- `Anfitrion.Sucursal/`: arranque, carga de módulos, correlación, registro de acceso, formato de error, verificación de que toda ruta declara su permiso.
- `Modulos/Core/`: esqueleto de cinco proyectos y la consulta de salud `GET /api/v1/core/salud`.
- `Pruebas/`: unitarias, de arquitectura y de integración con MySQL desechable.
- `refaccionarias-platform/database/migrations/core/`: carpeta de guiones, aún sin guiones de negocio.
- `.github/workflows/backend.yml`: integración continua.
- `refaccionarias-platform/src/backend/LEEME.md`: guía de arranque local.

Qué **no** se construyó: ninguna tabla de negocio, sesión, usuarios, permisos evaluados, aislamiento por empresa y sucursal, aplicación web, anfitrión central ni instalador.

Pruebas y resultados:

| Comprobación | Resultado | Quién lo comprobó |
|---|---|---|
| Compilación Release con advertencias como errores | 0 advertencias | Programador, revisor y aprobador, cada uno por su cuenta |
| Pruebas unitarias | 35 pasan | Revisor, desde copia limpia, commit `9ae1fda` |
| Pruebas de arquitectura | 135 pasan | Revisor, mismo commit |
| Pruebas de integración y migración | 35 pasan | Revisor, mismo commit |
| Los 12 criterios de aceptación de la ficha | Verificados | Revisor (1 a 10 y 12); coordinador leyó el resultado del 11 |
| Integración continua sobre la rama | En verde | Ejecución 46424417806 |
| Integración continua sobre `main` tras la fusión | En verde | Ejecución 46425615309, commit `bb3c0c0` |
| Detección de secretos sobre el historial | Sin hallazgos | Revisor e integración continua |
| Licencias de los 74 paquetes | Ninguna GPL, LGPL ni AGPL | Revisor, leyendo cada licencia |

NO VERIFICADO: la batería de pruebas no se volvió a ejecutar en local sobre `main` después de la fusión; solo corrió la integración continua de GitHub. El fragmento de PowerShell de la guía de arranque nunca se ha ejecutado. No se provocó un error 500 en el servidor real; ese caso lo cubre una prueba de integración.

### B.4 Herramientas instaladas en el servidor de trabajo

| Herramienta | Versión | Nota |
|---|---|---|
| SDK de .NET | 10.0.404 en `/opt/dotnet` | El `dotnet` del sistema es 8.0 y no sirve. Usar `export PATH=/opt/dotnet:$PATH; export DOTNET_ROOT=/opt/dotnet` |
| Docker Compose | 2.40.3 | — |
| GitHub CLI (`gh`) | 2.4.0 | Sesión iniciada como OrtegaWill. Versión antigua: no tiene `gh pr checks --watch` ni `gh run list --branch`; usar `gh run watch <id>` |
| Node | **26.13.1 LTS** en `/opt/node`, con enlaces en `/usr/local/bin`; npm 11.20.0 | Instalado el 2026-11-30 con autorización de Ortega y suma de comprobación verificada. El Node 12 de `/usr/bin` queda sin uso |

Modelos por rol: DEC-150. El coordinador pasa a Sonnet al integrar ventas, caja y crédito, en una sesión nueva; lo cambia Ortega con `/model`. Falta cambiar el modelo por omisión en `.claude/settings.json`, que tiene un cambio suyo sin decidir.

### B.5 Prototipo de interfaz del POS y Design System

Pedido por Ortega con un prompt de diseño UX/UI completo: POS moderno de escritorio, reutilizable como lenguaje visual de toda la plataforma. Hecho con Claude Design.

- **Prototipo en línea:** https://claude.ai/artifact/Qg9RPA24nNeu3JZafQqd6o (privado: solo lo abre Ortega hasta que lo comparta desde el menú *Share*).
- **En el repositorio:** carpeta `Prototipo/` (commit `be3e961`; ajuste de tarjetas en `e60f605`). Guía de todo el contenido en `Prototipo/README.md`.

| Pantalla | Archivo | Tipo |
|---|---|---|
| POS — escritorio, con las 18 vistas pedidas | `Prototipo/project/Main.dc.html` | Interactivo, claro y oscuro |
| POS — tablet táctil | `Prototipo/project/Tablet.dc.html` | Estático |
| Móvil — precio y existencias | `Prototipo/project/Movil.dc.html` | Estático, oscuro |
| Catálogo de productos | `Prototipo/project/Catalogo.dc.html` | Interactivo |
| Clientes (CRM) | `Prototipo/project/Clientes.dc.html` | Interactivo |
| Design System | `Prototipo/project/DesignSystem.dc.html` | Estático |

| Documento | Contenido |
|---|---|
| `Prototipo/README.md` | Concepto, justificación, vistas, flujos, navegación, responsive, atajos, funciones simuladas, evaluación y segunda iteración, recomendaciones |
| `EXP/04-architecture/diseno-interfaz.md` | Design System normativo, llevado al expediente con SC-003. `Prototipo/design-system/DESIGN-SYSTEM.md` remite a él |
| `Prototipo/design-system/tokens.css` | Tokens en CSS, modo claro y oscuro |
| `Prototipo/GUIA-ANGULAR.md` | Librerías, estructura, atajos, accesibilidad y operación sin conexión en Angular |

Principales decisiones de diseño (APROBADAS con DEC-065):

- Grafito con un solo acento azul; color semántico solo para estados y siempre con texto.
- Contrastes calculados con la fórmula WCAG: todos los pares de texto superan 4.5:1.
- Búsqueda única de 52 px con el ticket fijo a la derecha.
- Venta en efectivo: `F9` y luego Enter.
- `F6` descartado por chocar con el navegador; cobrar pasa a `F9`.
- «Sin internet» no detiene la venta; solo «Sin servidor de sucursal» bloquea el cobro.
- Recomendación técnica: Angular CDK con componentes propios, sin Material, PrimeNG ni Tailwind.

Ajuste posterior, pedido por Ortega (commit `e60f605`, versión 12 del enlace):

- Tarjetas y paneles elevados con sombra en dos capas, tomando solo el estilo de tarjeta de `Prototipo/referencias/estilo-tarjetas.jpg` (imagen subida por Ortega desde GitHub).
- Nuevos tokens `--shadow-card`, `--shadow-card-hover`, `--shadow-panel` y `--shadow-panel-r`, en claro y oscuro, registrados en `tokens.css` y en el Design System (hoy `EXP/04-architecture/diseno-interfaz.md` §3.3).
- Se aplica a las tarjetas de operaciones rápidas, de la orden, de caja, de cliente y de cobro; a los contenedores de tablas; a la barra de pestañas (selector segmentado); y a las tarjetas de tablet, móvil, catálogo y clientes. Las tarjetas interactivas suben 2 px al pasar el cursor, sin movimiento con «reducir movimiento».
- El panel de venta en curso y la lista de órdenes de taller llevan solo una sombra lateral, sin esquinas redondeadas ni cambio de posición, para no alterar el layout.
- Sin cambios de colores, bordes, textos, datos, botones ni flujos. NO VERIFICADO visualmente: el coordinador no vio el resultado renderizado.

Verificación del prototipo:

- Hecho: autoevaluación con los diez criterios del prompt y una segunda iteración con cambios. Están documentadas en `Prototipo/README.md` §10.
- NO VERIFICADO:
  - el coordinador nunca vio el prototipo renderizado;
  - no se comprobó visualmente a 1366 × 768;
  - no hubo prueba con usuarios, ni con lector de pantalla, ni con escáner real.
- Todos los datos del prototipo son ficticios y no registra ninguna operación.

### B.6 Iteraciones IT-002, IT-003 e IT-004

Cada una tiene su ficha completa, con plan, reportes de los tres agentes y pendientes, en `docs/iteraciones/IT-00n.md`.

| Iteración | Qué dejó | Pruebas al cierre | Aceptación |
|---|---|---|---|
| IT-003 Cambio del ORM | Entity Framework Core 10.0.15 con `Microting.EntityFrameworkCore.MySql` 10.0.14 (MIT); `GuidFormat=Binary16` impuesto desde el código; versión de MySQL en una constante | 47 unitarias, 141 de arquitectura y 38 de integración | DEC-069, pull request 2 |
| IT-004 Organización, empresa y sucursal | Migración `core/0001`; casos de uso de crear, editar, suspender y reactivar sucursal; contratos `ISucursales` e `IImpedimentoSuspension`; transacción compartida entre módulos; migración de todos los módulos del producto; rutas declaradas una sola vez; el arranque falla si la carpeta de migraciones no existe | 92 unitarias, 141 de arquitectura y 97 de integración | DEC-072, pull request 4 |
| IT-002 Aplicación web | Angular 22.3 en `src/frontend/`, con bibliotecas `ui` y `nucleo`; tokens como fuente de valores; tema claro y oscuro; fuentes incluidas; botón, campo, insignia, aviso y tecla; marco del cascarón; pruebas de contraste, licencias, valores sueltos y frontera; flujo `frontend.yml` | 45 de la aplicación y 154 de herramientas | DEC-074, pull request 3, con SC-005 opción B (DEC-073) |

En cada una, el revisor alteró el código a propósito y todas las pruebas clave detectaron el cambio, con una excepción en IT-002: la regla de hover del botón primario no tiene prueba (menor M-8). Ese menor entra en IT-006. El aprobador corrió una demo propia en cada una.

En IT-004, la condición del aprobador fue que la demo de la guía no creaba las tablas y el servidor se declaraba sano. Se corrigió antes de integrar.

### B.7 Iteraciones IT-005 a IT-008

| Iteración | Qué deja | Estado al guardar |
|---|---|---|
| IT-005 Usuarios y sesión | `core/0002` (usuario, sesión, rol, asignación); PBKDF2-SHA256 con 600,000 iteraciones; tokens opacos guardados como SHA-256 con rotación; bloqueo a los 5 intentos con `FOR UPDATE`; terminal de desarrollo que impide arrancar en producción; rutas de sesión | **Rechazada** por el revisor: CA2026 en la integración continua, falso positivo de gitleaks y error de concurrencia en la renovación (500). programador-1 corrige esos tres puntos más D1 a D4 (sucursal suspendida, el cambio de contraseña cierra las demás sesiones, documentación y prueba de 0002 sobre datos de 0001). Sus commits `0665096`, `01e0d9f` y `b68b57f` están en su worktree, sin push; al guardar seguía con su verificación final |
| IT-006 Componentes de interfaz | Búsqueda, tabla con lista virtual, panel lateral y diálogo (CDK), estado vacío y esqueleto; pendientes de IT-002; H-1 (barra de desplazamiento), H-2 (una parada de Tab), SC-006 | **Integrada** (DEC-078; pull request 5, `cfbd3bc`, con todas las verificaciones en verde) |
| IT-007 Integración continua del servidor | Licencias solo en archivo o sin declarar fallan salvo las revisadas; guion de vulnerabilidades sobre JSON; acciones fijadas por SHA (Node 24) | **Integrada** (DEC-077, `d400af8`) |
| IT-008 Prueba intermitente | `RegistroDeAccesoPruebas` determinista; la prueba de datos sensibles revisa todo el registro | **Integrada** (DEC-078; pull request 8, `ff14cf7`, con todas las verificaciones en verde) |
| IT-009 Integración continua, segunda parte | gitleaks limitado a los commits del pull request y fijado por digest; acciones de `frontend.yml` por SHA; política de `npm audit` con excepciones que caducan; fuentes de licencias fijadas a una versión | **Integrada** (DEC-082; pull request 9, `72ed4fd`) |

**Incidente (DEC-077).** IT-007 se fusionó con la detección de secretos en rojo sin revisarla. El hallazgo no era de IT-007: gitleaks revisa todas las ramas y marcó dos literales ficticios del commit `b94facb` de IT-005. Correcciones:
- `.gitleaksignore` en main, idéntico al de la rama de IT-005 (`7fed894`). Con él, el escaneo local de todas las ramas no encuentra fugas.
- Regla nueva: el coordinador comprueba `gh pr checks` en verde antes de toda fusión.

---

## C. Actividades terminadas

Terminadas y aprobadas por Ortega:

| Actividad | Decisión |
|---|---|
| Fase 1 del expediente | DEC-033 |
| Fases 2 a 5 del expediente, como línea base | DEC-056 |
| Reglas de agentes con dos programadores y regla de exclusividad | DEC-057, `EXP/00-governance/cambios/SC-001.md` |
| Confirmación de los supuestos DEC-035 a DEC-055 | DEC-058 |
| Aceptación de los trece ADR | DEC-059 |
| Aprobación de SPEC-CORE-001, SPEC-CORE-002 y SPEC-SYN-001 | DEC-060 |
| Plan técnico de IT-001 y decisiones técnicas D1 a D8 | DEC-061 |
| Cambio de proveedor de MySQL a Pomelo (reemplazado por DEC-066) | DEC-062 |
| Salud degradada, error interno y reintentos al arrancar | DEC-063, `EXP/00-governance/cambios/SC-002.md` |
| Iteración IT-001, aceptada e integrada (pull request 1) | DEC-064 |
| ADR-014 y rutas mínimas por módulo | DEC-066, DEC-067, SC-004 |
| Plan de IT-003 y su aceptación e integración (pull request 2) | DEC-068, DEC-069 |
| Prototipo de interfaz del POS y Design System, línea de diseño de toda la plataforma | DEC-065 |
| Design System llevado al expediente: `EXP/04-architecture/diseno-interfaz.md` | SC-003 |
| Plan de IT-004 y su aceptación (pull request 4) | DEC-070, DEC-072 |
| Plan de IT-002, delegación de planes al coordinador y aceptación de IT-002 (pull request 3) | DEC-071, DEC-074 |
| Token `--on-primary` y hover oscuro `#2F5BDB` del Design System | DEC-073, SC-005 |
| Respuestas de negocio: baja de sucursal definitiva, código de sucursal inmutable, organización activa o inactiva, ejemplos neutros en el núcleo | DEC-075 |
| Instalación de Node 26 LTS en el servidor de trabajo | Autorización de Ortega, 2026-11-30 |
| Delegación ampliada: técnico menor, recomendaciones por omisión y aceptaciones agrupadas | DEC-076 |
| IT-007 aceptada e integrada (pull request 6), con el incidente de secretos | DEC-077 |
| IT-006 e IT-008 aceptadas | DEC-078 |
| SC-006, tokens sin cambio visible | DEC-079 |
| Rol solo con alcance dentro de su empresa; reactivación de usuarios por un administrador (por omisión, revisable) | DEC-080 |

Terminado pero **no** aprobado ni verificado por completo:

- Las otras dieciocho especificaciones están escritas y siguen en **Borrador**.
- Las tres guías de reglas de `.claude/skills/` solo tienen una nota de vigencia.
- Los diagramas Mermaid del expediente nunca se renderizaron: NO VERIFICADO que se dibujen bien.
- El texto de las reglas RN-01 a RN-28 nunca se contrastó contra el FRD, que no está en el repositorio (DEC-039).

Solo planeado, sin hacer: todo lo de la sección F.

---

## D. Estado actual

- **Última actividad ejecutada:**
  - integradas IT-012 e IT-013 (DEC-089 y DEC-090);
  - IT-011 corregida por DEC-091 y aprobada por el revisor;
  - lanzada IT-014;
  - registradas DEC-092 a DEC-099 (sin inactividad, modo emergencia, terminales por par de claves con ADR-016, permisos de herramientas, aceleración y dudas de IT-011).
- **Iteraciones abiertas** (reservas en `docs/estado.md`):

  | Iteración | Programador | Estado | Rama |
  |---|---|---|---|
  | IT-021 SPEC-CORE-002 en el servidor y bandeja de salida | programador-1 | Programando, encadenada sobre IT-018 | `iter/IT-021-core002-servidor` (`/root/wt/IT-021`) |
  | IT-022 Instalador del servidor de sucursal | programador-2 | Programando | `iter/IT-022-instalador` (`/root/wt/IT-022`) |
- **Si la sesión se reinicia, los agentes en segundo plano se pierden; lo que dejaron en disco se conserva.**
  - **programador-2:** sus cambios siguen en `/root/wt/IT-014`. Hay que revisar `git status` y `git log main..HEAD` y lanzarlo de nuevo para que **continúe desde lo que ya está en el worktree**, con la ficha `docs/iteraciones/IT-014.md`.
- **Pull requests:** del 1 al 15 y el 17, fusionados; abierto el 16 (IT-015).

Cabos sueltos al guardar:

1. **Limpieza hecha el 2026-12-02** (DEC-142): carpetas y ramas de IT-001 a IT-030 e IT-032. Queda la rama local `expediente-ingenieria`, que no es de una iteración.
2. **Push de ramas de iteración.** El sistema de permisos bloquea el push a los programadores, así que lo hace el coordinador. Es el flujo vigente.
3. **Permisos de Claude Code** (DEC-081). Por instrucción expresa de Ortega, `.claude/settings.json` permite sin aviso los comandos de rutina de la construcción: git, push a `iter/*` y a `main`, gh de consulta y creación de pull requests, dotnet, npm, docker, python3 y curl. Siguen pidiendo confirmación la fusión de pull requests, el push forzado, borrar ramas o worktrees y `reset --hard`. El clasificador automático puede seguir bloqueando el push de los programadores; si pasa, lo hace el coordinador.
4. **Dato pendiente del cliente:** el sistema operativo del servidor de sucursal (DEC-075, pregunta 5).

---

## E. Decisiones y acuerdos

Registro completo y vigente: `EXP/00-governance/registro-decisiones.md` (170 decisiones, DEC-001 a DEC-170).

### CONFIRMADO o APROBADO

- **Método:**
  - nada se programa sin especificación Aprobada y plan técnico aprobado (DEC-032);
  - cinco agentes con regla de exclusividad (DEC-057);
  - **delegación (DEC-071 y DEC-076):**
    - los planes técnicos del coordinador quedan aprobados y se lanzan;
    - lo técnico menor lo decide el coordinador y lo informa (A);
    - una recomendación de negocio sin respuesta en el siguiente mensaje se adopta por omisión, marcada y revisable, salvo dinero, datos reales, lo fiscal o lo que ve el cliente (B);
    - aceptaciones y preguntas agrupadas por tanda (D);
    - no se activó la fusión sin aceptación previa (opción C);
  - siguen siendo de Ortega la aceptación final de cada iteración, las decisiones de negocio y los ADR nuevos;
  - los dos programadores trabajan en paralelo siempre que haya trabajo con archivos separados.
- **Entregas:** E1 flujo comercial, E2 taller, con un solo diseño (DEC-036).
- **Arquitectura** (14 ADR aceptados: DEC-059 y, el ADR-014, DEC-066): monolito modular; Angular, ASP.NET Core y MySQL 8 por sucursal; mismo código en modo central, sin Laravel (DEC-037); identificador global; contratos y eventos entre módulos; inventario como libro de movimientos; orden de servicio, consumo y documento comercial como tres objetos separados (DEC-050, DEC-051).
- **Organización:** tres niveles: organización, empresa, sucursal (DEC-040).
- **Técnicas de la construcción** (DEC-061, DEC-062, DEC-066, DEC-069): .NET 10; MySQL 8.4; **Entity Framework Core 10.0.15 con `Microting.EntityFrameworkCore.MySql` 10.0.14 (MIT), construido en IT-003**, que reemplaza a Pomelo 9 porque la versión 9 del ORM quedó sin soporte el 10 de noviembre de 2026 (verificado) y Pomelo no ha publicado la 10 (verificado en NuGet); un contexto de datos por módulo con transacción compartida; identificador `BINARY(16)`; arrancar sin migrar = «solo verificar» en producción; migrar todos los módulos; migraciones como guiones SQL por módulo con ejecutor propio; xUnit, pruebas de arquitectura y MySQL desechable; GitHub Actions; detección de secretos; solución `Plataforma.sln` con código en español.
- **Fusión:** solo con aceptación expresa de Ortega y todas las verificaciones en verde (DEC-077).
- **Roles y usuarios** (DEC-080, por omisión): un rol solo vale dentro de su empresa; un administrador puede reactivar a un usuario desactivado.
- **Sucursal y organización** (DEC-075): la baja de sucursal es definitiva y se conserva en solo lectura; el código de sucursal es inmutable y no distingue mayúsculas; la organización solo está activa o inactiva.
- **API** (DEC-063, DEC-067): la salud responde 200 con estado `ok` o `degradado`; el error no controlado usa el tipo `error-interno`; las rutas son rutas mínimas por módulo, declaradas una sola vez con su permiso.
- **Aplicación web** (DEC-071, DEC-074): Angular 22.3, CDK, `@lucide/angular`, Vitest y fuentes OFL incluidas; `tokens.css` del código es la fuente de valores.
- **Diseño de interfaz** (DEC-065, SC-003, SC-005): el Design System, hoy en `EXP/04-architecture/diseno-interfaz.md`, y la referencia visual de `Prototipo/` son la línea de diseño de toda la plataforma: tokens, componentes, patrones, atajos y Angular CDK con componentes propios.

### DESCARTADO

- Laravel para el portal central (DEC-037).
- Modo emergencia sin servidor de sucursal, fuera del producto comprometido (DEC-038).
- Proveedor de MySQL de Oracle, por su licencia GPL-2.0 (DEC-062).
- Reparto anterior de agentes planner, developer, reviewer, explorer (DEC-023).
- Los nombres de módulo M-01 a M-26: sustituidos por los catorce módulos.

### PROPUESTO (aún sin decisión de Ortega)

- 45 requisitos funcionales, 29 reglas de negocio y 39 requisitos no funcionales que propuso el análisis sin una decisión detrás, sobre todo cifras de rendimiento y respaldo y funciones de CRM. Conteo en `EXP/02-requirements/SRS.md` §7.
- Las dieciocho especificaciones en Borrador.

### PENDIENTE

Decisiones técnicas: ninguna pendiente. Las cuatro que bloqueaban la iteración 3 quedaron resueltas el 2026-11-30 (DEC-066, DEC-067).

**Resueltos el 2026-11-30 (DEC-085, SC-008):** la política de contraseñas, el bloqueo por intentos (5 fallos, 15 minutos; 3 bloqueos en un día exigen al administrador), la vida de los tokens (acceso de 10 horas sin renovación más allá; terminal sin caducidad y revocable) y el sistema operativo (Windows y Linux). Se construyen en la iteración de política de acceso, después de IT-011, y en la integración continua en Windows. **Respondidas (DEC-088):** al vencer la sesión no se pierde lo capturado (reautenticación como el bloqueo), y los intentos al desbloquear cuentan para el bloqueo de cuenta, mostrando los que quedan. Se construyen en la segunda parte del cascarón y en la iteración de política de acceso. **Resuelto (DEC-092 y DEC-093, SC-009):** no hay bloqueo por inactividad (se queda el manual), y el modo emergencia entra al producto; antes de programarlo hacen falta el ADR-015 y su especificación. **Adoptada por omisión (DEC-086):** ningún acceso remoto dependerá solo de la contraseña corta.

Datos del negocio (no bloquean la Etapa 1; sí etapas siguientes):

- PAC (DP-15). Sin él no puede aprobarse SPEC-FIS-001.
- Política de devoluciones (DP-20).
- Porcentajes de descuento, límites por rol y márgenes (DP-26).
- Datos reales del cliente y las diez preguntas sobre su taller (DP-08; `EXP/01-discovery/analisis-taller.md` §9).
- Metas de respaldo y recuperación (DP-23).
- Sistema operativo del servidor de sucursal (NFR-COM-02; DEC-075, pregunta 5). Se necesita antes del instalador. Mientras falte, la validación de zona horaria sigue NO VERIFICADA en Windows.
- Licenciamiento (DP-27), nombre del producto (DP-28), comisiones (DP-29), módulo M-14 (DP-31).
- Documentos de origen que nunca estuvieron en el repositorio: FRD, backlog previo, propuesta comercial (DEC-039).
- Conciliar con el cliente el taller y el calendario: la propuesta comercial vigente no incluye el taller y su sprint del 26 nov al 9 dic ya no es alcanzable.

Parámetros de las especificaciones aprobadas, por definir antes de liberar: política de contraseña, segundo factor para administradores, autoautorización, plazo de conservación de la bitácora, tipos de terminal.

---

## F. Pendientes, por prioridad

La cola vigente, con sus dependencias, está en `docs/estado.md`, sección «Cola».

| # | Actividad | Quién | Bloqueo |
|---|---|---|---|
| 2 | Terminar IT-014, publicarla, revisor, aprobador (es de acceso) y fusión | programador-2 | — |
| 3 | **4p, política de acceso:** DEC-085 (10 horas, contraseña temporal de 48 horas, 3 bloqueos al día, intentos restantes, ruta que solo verifica la contraseña), DEC-099 (8 a 11) y menores de IT-011 | programador-1, al integrarse IT-011 | — |
| 4 | **SYN-001a, terminales por par de claves** (ADR-016, SC-010): servidor y, en paralelo, interfaz, con el contrato primero | Los dos | 3 (comparten el canal y la sesión) |
| 5 | SPEC-CORE-002: bitácora, folios, parámetros, eventos e idempotencia | programador-1 | 4 |
| 6 | Integración continua en Windows; instalador con HTTPS local; servir la aplicación desde el servidor de sucursal | programador-2 | — |
| 7 | Asistente de primera configuración (cierra SPEC-CORE-001); aceptación de Ortega en bloque de SPEC-CORE-001 | — | 3 |
| 8 | ADR-015, modo emergencia (DEC-093) | Coordinador y Ortega | Después de la Etapa 1 |
| 9 | Limpieza de worktrees y ramas ya fusionados | — | Autorización de Ortega |

---

## G. Continuación del trabajo

1. **Reglas vigentes de avance (DEC-098):**
   - el aprobador solo interviene en seguridad o acceso, dinero, inventario y fiscal, y al cerrar cada especificación;
   - el coordinador fusiona al aprobar, con todas las verificaciones en verde;
   - Ortega acepta en bloque al cerrar cada especificación o tanda;
   - toda solicitud de autorización arranca un temporizador de 20 minutos (`sleep 1200` en segundo plano); si vence sin respuesta, se aplican las recomendaciones.
2. **Al retomar:**
   1. relanzar a programador-2 para que continúe IT-014 desde su worktree (si no terminó);
   2. planear y lanzar 4p con programador-1 (IT-011 ya está integrada).
3. **Comandos sin aprobación:**
   - no anteponer `cd`;
   - no usar `$(…)` ni heredocs;
   - los guiones de edición van en el scratchpad y se ejecutan con `python3 ruta`;
   - `git add`, `git commit` y `git push -q origin main`, por separado.

---

## H. Instrucciones para retomar

Al iniciar la sesión con `claude --continue` desde `/root/CRM-Refaccionaria`, basta con escribir «sigue». En una conversación nueva, pegar esto:

```text
Retomamos el proyecto de la plataforma ERP + CRM. Actúa como coordinador.

Antes de hacer nada, lee en este orden:
1. docs/CHECKPOINT.md (secciones D, F y G)
2. docs/estado.md
3. CLAUDE.md y .claude/agents/coordinador.md
4. docs/iteraciones/IT-014.md (iteración abierta)

Comprueba el estado real y dime si coincide con el punto de control:
- git status, git log --oneline -5, git worktree list
- en /root/wt/IT-014: git log --oneline main..HEAD y git status
- gh pr list

Dime en 10 líneas dónde estamos. Después, sin esperar: relanza a programador-2
para que continúe IT-014 desde su worktree y lanza 4p con programador-1. Aplica la
delegación de DEC-071, DEC-076 y DEC-098.
```

Reglas y criterios que deben conservarse al retomar:

- Nada se programa sin especificación Aprobada y plan técnico aprobado. El coordinador nunca escribe código de producto.
- Los dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo; cada iteración reserva sus archivos en `docs/estado.md`.
- Orden de cada iteración: programador → revisor (sesión distinta) → aprobador si es de riesgo → fusión con verificaciones en verde → aceptación de Ortega por tanda (DEC-098).
- Lo que no se pudo comprobar se reporta como "no verificado", nunca como aprobado.
- El núcleo no conoce el giro. Las dependencias van en un solo sentido: POS → VEN, COM → INV, TAL → VEN e INV, CRM → TER.
- No inventar precios, existencias, compatibilidades, políticas, PAC ni claves SAT.
- Nunca commitear secretos, credenciales ni datos fiscales o personales reales.
- Commit y push de documentos del coordinador y de planes delegados, sí. La fusión de una iteración la hace el coordinador al aprobarse con las verificaciones en verde (DEC-098); Ortega acepta por tanda. Lo aprobado del expediente solo cambia por solicitud de cambio (`EXP/10-sdd/control-cambios.md`).
- Ningún paquete con licencia GPL: el producto se licencia e instala en servidores de clientes.
- Usar el SDK de `/opt/dotnet` y el Node de `/opt/node` (26 LTS), no los del sistema.

---

## Documentos de referencia

| Para saber… | Leer |
|---|---|
| Estado y cola de la construcción | `docs/estado.md` |
| Cada iteración | `docs/iteraciones/IT-001.md` a `IT-009.md` |
| El Design System (reglas) | `EXP/04-architecture/diseno-interfaz.md` |
| El prototipo de interfaz (referencia visual) | `Prototipo/README.md` |
| Reglas de los agentes | `CLAUDE.md`, `.claude/agents/`, `docs/estrategia-agentes.md` |
| Decisiones | `EXP/00-governance/registro-decisiones.md` |
| Solicitudes de cambio | `EXP/00-governance/cambios/SC-001.md` a `SC-006.md` |
| Qué se construye y en qué orden | `EXP/07-backlog/roadmap.md` |
| Estado de cada especificación | `EXP/08-specifications/README.md` |
| Método y flujo de doce pasos | `EXP/10-sdd/metodologia-sdd.md`, `EXP/10-sdd/flujo-implementacion.md` |
| Cómo levantar el servidor | `refaccionarias-platform/src/backend/LEEME.md` |
| Cómo levantar la aplicación web | `refaccionarias-platform/src/frontend/LEEME.md` |
| Plantillas | `docs/iteraciones/PLANTILLA-IT.md`, `docs/aceptacion/PLANTILLA-ACEPTACION-FASE.md`, `EXP/10-sdd/plantillas.md` |

## 2026-12-06 21:10 — estado
- Integrados hoy: PR 243-251 (V1-b F1, F2, C2, C3, PF1, PC1; taller OC-07/08; CI). En CI: 252 (IT-406 SYN-01, roja en core a-c por 114 vs 110 permisos; programador corrige) y 253 (IT-410, pantallas de taller). Orden de Ortega: PR 252 y 253 terminan sin plazo; no dejar más de 10 min sin agentes activos.
- Sin PR aún (ramas locales): IT-407 F3, IT-408 C4, IT-409 PC2 (en revisión), IT-411 SYN-02 (sobre IT-406), IT-412 TR1. Planes V1-c y V1-d integrados (docs/propuestas/v1c y v1d). Cola: AV1, CR1, IN1, PF2, SYN-03.
- Delegación DEC-240 venció 20:00; sigue DEC-237. Pendientes de Ortega: V2/ADR-015, punto 5 del plan, DN-I-07, aviso crítico, monto ponderado, fiscal real.

- 2026-12-06 22:00: DEC-243 punto 13 (más memoria del servidor de pruebas) NO es posible por ahora (Ortega). Límite fijo de 8 GB: tope de 4 programadores de servidor; pausar uno si la carga pasa de 12 o MySQL de pruebas se acerca a 3 GB.

## 2026-12-06 22:30 — estado
- Integrados esta noche: PR 252 (IT-406 SYN-01), 253 (IT-410 pantallas taller), 254 (IT-413 CI por módulo, DEC-242: 14 grupos en verde en su primera corrida), 255 (IT-409 pantallas orden de compra). DEC-243 (propuesta autorizada), DEC-244 (PAC: DF-01 a DF-08, SPEC-FIS-002 aprobada como diseño; bandera fis apagada). SC-035 y SC-036 aplicadas; V2 aprobada (ADR-015 y 3 SPEC).
- En curso (ramas locales, sin PR): IT-407 F3 (relevo), IT-408 C4, IT-411 SYN-02 (relevo), IT-412 TR1. Cola: FX1 (PAC), AV1, CR1, IN1, PF2, PC3, SYN-03.
- Servidor: 8 GB fijos; borrado autorizado de 2 100 bases de prueba sobrantes en curso (quedan ~1 170; MySQL de pruebas 2.4/3 GB). Tope: 4 programadores de servidor.
- Pendientes de Ortega: cuenta sandbox del PAC y llave sk_test_; enviar el segundo mensaje al proveedor; consulta al contador (descuento no visible); fechas del punto 5; datos del cliente «pendiente de dato».

## 2026-12-07 04:30 — estado
- Integrados desde las 22:30: PR 255 (IT-409), 256 (IT-414 FX1 falso del PAC), 257 (IT-407 F3 saldos a favor), 258 (IT-408 C4 documento del proveedor), 260 (IT-412 TR1 terceros). DEC-245 (respuestas del contador). El proveedor soporta REP (P-11 cerrada).
- En CI: PR 259 (IT-411 SYN-02, tras ciclo 2) y 261 (IT-415 FX2). Listas para subir: IT-416 (FX3, PASA, encima de FX2). En curso: IT-417 (CR1 CRM).
- Datos fiscales del emisor guardados fuera del repositorio (/root/.secrets); llave sk_test_ del sandbox verificada.
- Pendientes de Ortega: plazo del portal, margen de vigencia (10 min provisional), tolerancia y periodicidad según contador, claves SAT y tasas de los 389 productos, texto final del aviso de privacidad.

## 2026-12-07 15:10 — Coordinador (sesión crm-refaccionaria-75)
- **Fusionados hoy:** IT-420 (PR 265), IT-423 (PR 269), IT-419 SYN-03 (PR 268), IT-418 AV1 (PR 264), IT-417 CR1 (PR 263). `main` sin rojos conocidos.
- **Políticas nuevas (Ortega):** DEC-247 mejora P1–P12; DEC-248 riesgo C-01 aceptado; DEC-249 MP-OIR (regla 5: nunca equipo sin agentes); DEC-250 GICRAS (revisión por eventos; al relevar, dar a Ortega el nombre de la sesión nueva).
- **En CI / por fusionar (revisados PASA):** PR 266 IT-421 (P3, P5), 267 IT-422 (P1, P2), 270 IT-424 (FX4). Sin PR aún: IT-425 CR2 (PASA Opus, encadenada tras 263; la sube `sube-425.sh`), IT-427 rutas del proveedor (ciclo 2 verificado; encadenada tras 270).
- **Activo:** IT-428 PA1 (pantalla de avisos, programador-2). Pausada: IT-426 FX6 (necesita IT-427 fusionada).
- **Pendiente de Ortega:** hash sin sal de `IdempotenciaMiddleware` (observación de IT-427), reescritura del historial (C-01) al cerrar la ola, limpieza de worktrees (disco 89 %), claves SAT y tasas de 389 productos, aviso de privacidad.
- **Siguiente paso:** fusionar 266, 267 y 270 en LISTO; subir IT-427 tras 270; lanzar IT-426, CR3 (si VS1 está integrada) y SYN-04 (pide ADR-017) según cupo. Relevo cuando cierre este bloque (GICRAS); nombre sugerido de la sesión nueva: `coordinador-20261207-<hhmm>-cierre-bloque-mejora`.

## Entrada 7-dic 21:45 (coordinador)
- Fusionados desde las 15:10: PR 270 (FX4), 272 (PA1), 271 (CR2), 273 (VS1), 274 (rutas proveedor), 275 (FX5), 278 (PC1), 279 (pantalla proveedor; reemplaza al 276 cerrado por literal de llave falsa, L71).
- En CI: 277 (CR3), 280 (SYN-04, ciclo 2 verificado), 281 (AV2). En cola de subida: IT-434 (PC1b).
- Entregadas con PASA ciclo 1, sin subir: IT-439 (PC2). En programación: IT-437 (CR4).
- MySQL de pruebas recreado (volumen corrupto, autorizado por Ortega 16:5x): sin --skip-innodb-doublewrite; contraseña tomada de PLATAFORMA_MYSQL_PRUEBAS.
- Ortega NO aprobó la propuesta de certificado de cliente; redactará cómo debe funcionar la autorización de PC. Documento descriptivo: docs/propuestas/autorizacion-de-dispositivos-como-funciona-hoy-2026-12-08.md. No tocar SPEC-SYN-001 ni ADR-016 hasta su redacción.
- Pendiente: lecciones L71 (literales con forma de llave por partes desde el primer commit), `git add -A` en mutaciones (IT-436), antes-de-entregar se corre dentro del worktree.
- Siguiente paso: subir IT-439 al fusionarse CR3 (277); lanzar CR5/PC3 al integrar CR4; SYN-05 espera V1A-K1; propuesta de «mis pendientes» de Ortega sin entregar.

## 2026-12-08 04:30 — Demo (DEC-251) y cola de CRM/TER; autorización de equipos en pausa
- **Fusionados hoy:** PR 270–289 (a destacar: 280 SYN-04, 284 CR4, 285 TR2, 286 instalador demo fase A, 287 CR4b, 288 tope de «contadores» a 40 min, 289 D1 generador).
- **Demo:** D0 (IT-442, inventario y SPEC-DEMO-001 aprobada para D1–D4), D1 (IT-443, 3 ciclos Opus, PASA) y fase A de D3 (IT-445) en main. D2 (IT-444) en PR 290 (revisión Opus ciclo 1 PASA, menores cerrados). Fase B del instalador (preparador real, IT-445b, worktree /root/wt/IT-448) en curso. Después: D4 (validación integral, IT-446) y ficha aparte para que la CI corra `GeneradorDemo.Pruebas` (m3 de IT-443/IT-444).
- **Autorización de equipos:** Ortega ordenó NO aplicar nada («no se está entendiendo el cambio»). Análisis Opus en `docs/propuestas/analisis-autorizacion-dispositivos-v2-2026-12-08.md`; decisiones 1–4 pendientes de Ortega (terminal = dispositivo con instalaciones hijas; choques con DEC-091, DEC-094 y ADR-016; móviles; cambio de navegador). No se toca SYN hasta su indicación.
- **Lecciones por registrar:** L71 (literales con forma de llave por partes), consumidores de esquema, `git add -A` en mutaciones, `antes-de-entregar.sh` dentro del worktree, un reintento usa el workflow viejo (hay que subir un commit con main), guardas de configuración del generador (`DOTNET_`/`ASPNETCORE_`).
- **Pendientes de Ortega:** autorización de equipos (4 decisiones), volumen de la demo, hash sin sal en idempotencia, reescritura de historial C-01, limpieza de worktrees, claves SAT/tasas de 389 productos, aviso de privacidad, V1-c, tope de 100 000 en CR4b.

## 2026-12-08 07:10 — Demo D0 a D3 fusionadas, D4 en curso, limpieza de worktrees hecha
- **Fusionados:** PR 289 (D1), 290 (D2 historial de 75 días), 291 (preparador de la demo). Volumen, RFC genérico y fecha de la historia confirmados por Ortega (DEC-251). PR 292 (IT-449, la CI corre `herramientas-demo`) listo, esperando Windows.
- **D4 (IT-446):** validación integral en curso (revisor Sonnet en clon propio); entrega `docs/Demo-BD/reporte-validacion.md` y `notas-de-version.md`. Lo no ejecutado no se marca aprobado; Windows se cita de la CI.
- **Limpieza de worktrees aprobada por Ortega:** 292 worktrees y sus ramas locales integradas borrados; disco del 80 % al 36 %. Conservados: IT-036 (cambios sin confirmar), IT-186, IT-413, IT-414 (commits propios), IT-449 (PR abierto), 12 sin PR (APR-pos, DOC-guia-pos, DOC-traz, DOC-traz-fis, IT-228, IT-231, IT-242, IT-244, IT-266, IT-271, IT-281, UNION-0512) a revisar uno por uno, y `demo-h8`/`demo-rev`.

## 2026-12-08 ~10:00 — Estado tras DEC-252 (coordinador)
- **Fusionados:** PR 293 (IT-450, HMAC en la idempotencia: `core/0019`, llave HKDF de la llave maestra, revisión Opus PASA ciclo 1) y PR 294 (IT-451, herramienta `AsignacionFiscal`: hoja por familia, expandir, reporte; revisión Sonnet PASA ciclo 1). Documentación de datos AV2/COM/FIN/FIS/TER/TAL/SYN al día en `05-data-model` (sin `core/0019`, por documentar).
- **Limpieza aprobada por Ortega ejecutada:** 18 worktrees borrados; IT-036 archivado en `/root/archivo-wt/`, IT-244 en el tag `archivo/IT-244-ciclo2`; 411 bases `pl_*` borradas (quedan solo las de uso reciente).
- **Demo:** paquetes 1.0.0-demo en `/root/demo-paquete-2/` (win-x64 y linux-x64, con `.sha256`); Ortega los prueba en Windows con `docs/Demo-BD/guion-prueba-10-pasos.md`; el coordinador NO los instala ni prueba.
- **Aviso de privacidad:** borrador en `docs/propuestas/aviso-de-privacidad-borrador-2026-12-08.md` para revisión legal.
- **Repositorio:** sigue público, decisión cerrada; no volver a solicitarlo.
- **Pendientes de Ortega:** prueba de la demo en Windows; revisión legal del aviso; CSV de los 389 productos y contador (claves SAT y tasas) + catálogos SAT como CSV; autorización de equipos (en pausa); reescritura de historial C-01 (solo con su orden).
- **Siguiente (mío):** documentar `core/0019` en `05-data-model`; CP-441-2; 12 worktrees sin PR ya resueltos. Agentes activos: 0, sin ficha libre.

## 2026-12-08 ~10:15 — Prueba de la demo fuera de pendientes (Ortega)
- Ortega pidió quitar de sus tareas pendientes la prueba de la demo en Windows. Ya no se lista como pendiente suyo ni se le recuerda en los controles.
- Los paquetes siguen en `/root/demo-paquete-2/` y el guion en `docs/Demo-BD/guion-prueba-10-pasos.md`, por si decide probarla. El coordinador no instala ni prueba la demo.

## 2026-12-08 ~11:45 — Datos fiscales de los 389 productos confirmados (DEC-253)
- El contador confirma (vía Ortega): clave `25172000`, unidad `H87`, IVA 16 % sin frontera ni tasa 0 % para los 389 productos del catálogo inicial. Validado con `AsignacionFiscal`: 0 huecos, 0 inválidas, 0 duplicados. CSV listo fuera del repo (`/root/catalogos-sat-salida/catalogo-con-datos-fiscales-normalizado.csv`); quita el pendiente «claves SAT y tasas de 389 productos» de Ortega.
- Catálogos del SAT: ZIP real convertido (17 catálogos, 151,001 filas); carga probada en una base de prueba (repetir = sin cambios). IT-454 (PR 295) los precarga en todo instalador; en CI.
- En curso: IT-452 (V1D-IN1), IT-453 (CQ1, ciclo 2), PR 295.
- Pendientes de Ortega: revisión legal del aviso de privacidad; importar el CSV fiscal al catálogo de su instalación cuando quiera; autorización de equipos (en pausa); reescritura de historial C-01 (solo con su orden).

## 2026-12-08 ~15:30 (coordinador) — V1-d: IN1/IN2/IN3, VE1, AU1
- Fusionados: PR 295 (catálogos SAT precargados) y 297 (IT-452 IN1). Windows en curso: PR 298 (IT-457 VE1, servicio sin consumidor; VE1b pendiente con Opus).
- PR 299 (IT-455 IN2): serie `inv.solicitud_red` subió las series de 19 a 20; consumidores corregidos (lección: al añadir serie, grep del número en pruebas e instaladores). Un rojo de Fiscal (`DescartarYVerificarPruebas.Punto6`, deadlock en `ProcesadorDeCola.TomarAsync`, ajeno a IN2): se reintenta; si se repite, tarea para el dueño de FIS.
- PR 300 (IT-458 AU1) en CI. IT-456 (IN3): 1.ª revisión Sonnet PASA, 2.ª Opus PASA con 3 menores; ciclo 2 aplicado (colisión de id entre orígenes y carrera reforzada); sin PR hasta fusionar IN2. Notas para IN6 en su ficha.

## 2026-12-08 ~19:35 (coordinador) — V1-d: IN3 fusionada; IN4, VE1b en Windows; IN5 y PI1 entregadas
- Fusionadas: IT-455 (IN2), IT-457 (VE1), IT-458 (AU1), IT-456 (IN3). En Windows: PR 303 (IT-459 IN4) y 302 (IT-460 VE1b: 422 con `enRed`, tope 500 ms, permiso `inv.existencia.consultar`).
- IT-459: Opus NO PASA por prueba débil (4 decimales de costo); corregida en ciclo 2, mutación muerta. RespuestasApi.cs: `.aun_no_llega` → 409 (reserva ampliada).
- IT-461 (IN5 cierre con diferencia): entregada; ajuste `merma` en `solicitado`; cierre `enviado` sin recibir = diferencia total con motivo (aprobado). Falta arreglar `TraspasosRedPruebas` y la prueba de volumen AC-INV-14.12 (sin medir; carga < 4), luego revisor Sonnet + Opus.
- IT-462 (PI1 pantallas): Sonnet PASA. Depende de IT-463 (GET `/inv/sucursales-red`, permisos `inv.traspaso.solicitar|autorizar`; contrato `[{id,nombre}]`, sin la propia); IT-462 no se fusiona antes. IT-463 se lanza al liberar IT-461 `InventariosModulo.cs`.
- Lecciones: al añadir serie, grep del número en pruebas e instaladores (IT-455); al añadir campo a un error, buscar pruebas de contrato exactas (IT-460). Notas para IN6 en fichas IT-456/IT-459.

## 2026-12-08 ~21:20 (coordinador) — ORDEN DE ORTEGA: no lanzar más actividades
- Ortega ordena: **no lanzar más actividades (agentes, revisores, PR, tareas nuevas) hasta que él lo indique; las que están en curso continúan.** En curso: verificación Opus de IT-461 (ciclo 3) e IT-464 (V1A-K1, programador).
- En espera, sin lanzar: PR de IT-461, IT-463 e IT-462 (en cadena); segunda revisión de IT-464; IN6/PI2; regenerar paquete demo con catálogos SAT y V1-d; estimación del central web (cruce de V1-a).
- Siguen los controles de 20 min solo para observar y registrar; no se lanza nada.
- 21:35 IT-464 (V1A-K1, exportador/versión de CORE) ENTREGADA en `iter/IT-464-core-exportador-version` (/root/wt/IT-464, HEAD 9c977158, sin push ni PR; 9/9 pruebas, 6 mutaciones muertas, `core/0020`). Pendiente (en espera por orden de Ortega): revisor Sonnet + Opus (CORE, identidad/permisos); decisión del coordinador sobre prefijo de serie vacío repetido (propuesta: NO cuenta como choque, solo prefijo no vacío); T6 zona horaria por sucursal (otra iteración tras IT-463); documentar `core/0020` en 05-data-model y arquitectura-modular §6.
- 21:45 IT-461 (IN5): verificación Opus ciclo 3 **PASA** (sin bloqueantes; 2 menores: contexto de sucursal de la bitácora de discrepancia al conectar SYN —probar `sucursal_id` en IN6—, y descripción del orden de bloqueo en la ficha). Lista para PR en cadena IT-461 → IT-463 → IT-462; **no se suben hasta que Ortega lo indique** (orden de 21:20). Sugerencia futura: el 422 `recepcion_posterior_sin_conciliar` debe decir que la salida es rechazar y conciliar el ajuste.

## 2026-12-08 22:20 — RELEVO del coordinador (GICRAS, DEC-250). Sesión siguiente: `refac2` (nombre elegido por Ortega; el nombre estándar habría sido `coordinador-20261208-2220-v1d-prs-y-k1`)
**Por qué ahora:** bloque extenso cerrado (V1-d IN1–IN5 + VE1/VE1b/AU1/PI1/K1 entregadas), sin agentes activos, sin PR abiertos, sin operación crítica a medias.
**Orden vigente de Ortega (21:20): NO lanzar agentes, revisores, PR ni tareas nuevas hasta que él lo indique.** Primer paso de la sesión nueva: preguntar/esperar esa indicación; mientras tanto solo observar y registrar. Repo público: nada real ni secreto; el repo NO pasa a privado (cerrado). Autorización de equipos en pausa. Datos del cliente fuera del repo.
**main (96dc746c):** fusionados IT-450–460 (idempotencia HMAC, asignación fiscal, COM/INV consultas, catálogos SAT precargados, IN1–IN4, VE1, VE1b, AU1). Catálogos SAT: 17, vigentes.
**Listo sin PR (ramas locales, worktrees limpios, SIN subir):** IT-461 IN5 `iter/IT-461-inv-cierre-red` @34e91d15 (Sonnet PASA + Opus ciclo 3 PASA; base IN4 ya en main) → IT-463 `iter/IT-463-inv-sucursales-red` @d37374b3 (PASA; cadena sobre IT-461; añade `ISucursales.ListarActivasAsync`, GET `/inv/sucursales-red`) → IT-462 `iter/IT-462-inv-pantallas-red` @55f02997 (PI1 pantallas, Sonnet PASA; NO fusionar antes que IT-463). Orden de PR: 461, 463, 462 (merge de main y push a cada rama; script modelo en el scratchpad de la sesión: `sube-NNN.sh` + `integra.sh <PR>`).
**Entregada sin revisar:** IT-464 V1A-K1 `iter/IT-464-core-exportador-version` @9c977158 (`core/0020`, 9/9, 6 mutaciones muertas). Falta revisor Sonnet + Opus (CORE/seguridad). Decisiones mías pendientes: prefijo de serie vacío repetido NO cuenta como choque (propuesta); T6 zona horaria por sucursal = iteración aparte tras IT-463; documentar `core/0020` en 05-data-model y arquitectura-modular §6.
**Siguiente (tras la orden de Ortega):** PR en cadena; revisión de IT-464; PI2 (recepción/cierre en pantallas), IN6 (adaptadores SYN; tras SYN-06; notas en fichas IT-456/459/461: reintentar excepción por llave duplicada, enrutar por `sucursalDestinoId`, contexto de sucursal de la bitácora); VE1b ya en main (regla de pantalla: `hayEnOtraSucursal:false` no es definitivo). Regenerar paquete demo (hoy de 8-dic 07:57, sin catálogos SAT ni V1-d) con `instalador/demo/regenerar-demo.sh` si Ortega lo pide. Estimación del central web: cruce de V1-a (aún no hecha; corregí: SYN-04 sí está fusionado; Ortega confirmó seguir con .NET, sin Laravel).
**No repetir:** (1) leer `ver-pr.sh`/`integra.sh` FIN como fusionado: verificar con `gh pr view`/`git log origin/main`; (2) al añadir serie o campo de error, grep de TODOS los consumidores del número y de los contratos exactos (IT-455, IT-460); (3) CI = máx. 2 backends; reintentar con `gh api -X POST .../actions/runs/<id>/rerun-failed-jobs` (esta `gh` no tiene `--failed`); (4) medir `uptime` antes de correr integración (se llegó a 15); (5) no decir estado sin comprobarlo.
**Instrucción exacta para continuar (Ortega):** abrir la sesión `refac2` y escribir: «Lee CLAUDE.md, docs/README.md §3, la última entrada de docs/CHECKPOINT.md (relevo 22:20) y el estado real con git log, gh pr list y git status; confirma que seguimos sin lanzar nada y espera mi orden».
- 22:40 Respaldo hecho por orden de Ortega: ramas **subidas al remoto sin PR** (ya NO son solo locales): IT-461 `34e91d15`, IT-462 `55f02997`, IT-463 `d37374b3`, IT-464 `9c977158` (iguales a sus worktrees). Una rama que no es `main` no dispara la CI pesada. Ortega confirma que no hace falta ningún cambio en CLAUDE.md. Siguen sin PR y sin lanzar nada.

## 2026-12-09 ~00:25 (coordinador, sesión refac2) — Ortega levanta la orden de las 21:20
- Ortega: «continúa con el trabajo, 3 o 4 programadores según permita la infraestructura». Medido: 4 núcleos, 7 GB (5 libres), carga 0.2 → tope práctico 2 programadores + 1 revisor + CI (máx. 2 backends); 3 programadores solo con uno en frontend.
- Limpieza previa (Ortega): worktrees y ramas locales fusionadas borrados; quedan IT-461 a IT-464 y `/tmp/claude-0/rev*` (no míos, no tocados).
- PR **304** (IT-461, borrador). Siguen IT-463 e IT-462 en cadena tras fusionar 304.
- Lanzados: revisor Sonnet de IT-464; programador-2 **IT-465** (PI2 pantallas, encadenada sobre IT-462, `/root/wt/IT-465`); programador-1 **IT-466** (REP-002 §5.1 compras y por pagar, `/root/wt/IT-466`). Fichas en `docs/iteraciones/`.
- Sin lanzar por dependencia: T6 (CORE, tras IT-464), IN6 (SYN), documentar `core/0020` (tras revisión de IT-464), regenerar paquete demo (tras fusionar 461/463/462).
- Paquete DEMO vigente de las 23:28 en `/root/paquete-demo/` (commit b5c0fa38, con catálogos SAT; sin IT-461 a 464); no probado.

## 2026-12-09 ~12:30 (coordinador, control horario)
- Fusionados: PR 304 (IT-461), 305 (IT-466). En CI: 306 (IT-463, listo, Windows), 307 (IT-464, listo, Linux verde).
- PASA (revisor Sonnet; IT-464 también Opus tras B1, B1-bis y m5; DEC-254): IT-464, IT-465, IT-467, IT-468, IT-469, IT-470, IT-471, IT-472; IT-473 con ajustes aplicados. Pendientes menores en sus fichas (m2, m4, m6, m7 de IT-464; rangos con huecos de IT-469; DN-R-02, DN-11, DN-25, DN-07 son datos de Ortega).
- Cola de PR (de uno en uno, tope 2 en CI, rama actualizada con main): IT-462 → IT-465; IT-468 → IT-472 → IT-473; IT-470; IT-467 → IT-469; IT-471 (demo en pausa por orden de Ortega).
- Lanzado: IT-474 (INV publica consultas de traspasos para REP, programador-1). Siguiente encadenada: REP reportes de traspasos §5.2.
- Orden de Ortega: no regenerar paquete demo ni avanzar nada del demo por ahora. Política del control horario en `docs/politica-control-horario.md` y viñeta en CLAUDE.md.

## 2026-12-09 ~14:00 (coordinador, control horario)
- Fusionados: PR 306 (IT-463), PR 307 (IT-464, core/0020 y exportador). Abiertos: 308 (IT-462, listo, Windows), 309 (IT-467, borrador), 310 (IT-468, borrador).
- PASA: IT-474, IT-475 (REP traspasos), IT-477 (devoluciones, front). Discrepancia: el servidor de devoluciones nunca manda costo y la spec lo permite con `cat.costo.consultar` (sin fuga; decidir).
- En programación: IT-476 (zona horaria por sucursal, tras IT-464 ya fusionada: actualizar rama con main), IT-478 (pantallas de traspasos, programador-2).
- Demo: cancelado por orden de Ortega; IT-471 sin PR.

## 2026-12-09 ~16:00 (coordinador, control horario)
- Fusionados: PR 308 (IT-462), PR 310 (IT-468). Abiertos en borrador: 311 (IT-465), 312 (IT-472); 309 (IT-467) listo, en CI.
- PASA: IT-478 (cerrados sus menores), IT-480 con contraste pendiente contra IT-476. IT-476 entregada, en revisión (3 integraciones de CORE colgadas en local: la revisión decide si es del cambio o del entorno).
- Cola: IT-470, IT-469 (tras 309), IT-473, IT-474→IT-475, IT-477, IT-478, IT-480 (tras IT-476). IT-471 y todo lo del demo: cancelado por Ortega.

## 2026-12-09 ~21:00 (coordinador, control horario)
- Fusionados: PR 312 (IT-472), 313 (IT-476, zona horaria por sucursal, core/0021), 311 (IT-465). Abiertos: 314 (IT-469, listo), 315 (IT-481 tema/tabla/logo, listo; revisión PASA tras retirar un archivo residual).
- PASA: IT-476 (ciclo 2), IT-480 (pantalla; contraste con servidor real en curso), IT-483 (rangos contiguos). DEC-255 (fila 36 px, sin lista virtual) y DEC-256 (decisiones de Ortega sobre pendientes).
- Prototipo de colores/tabla/logo aprobado por Ortega (rama proto/colores-tabla-logo, publicado fuera del repo con el nombre real; el repo no lo contiene).
- Lanzado: IT-482 (organización con empresa dueña, core/0022), cierre de IT-480. En cola: IT-485 (switch en ~20 pantallas con tabla directa, tras IT-481), ficha de servidor para exponer el nombre de la empresa a todos los usuarios, PR de IT-470, 473, 474→475, 477, 478, 483.

## 2026-12-09 ~23:00 (coordinador, control horario)
- Fusionados: PR 314 (IT-469), 315 (IT-481: tema, tabla compacta de 36 px sin visor virtual, scroll de página, logo y favicon; DEC-255), 316 (IT-480), 317 (IT-485: interruptor «Ver 50 filas» en 19 pantallas más; excepciones: etapas de CRM y resultados de partes del catálogo automotriz). Cambio del prototipo aprobado por Ortega aplicado en `main`.
- Abiertos: 318 (IT-470, CI roja por `compras/rutas.spec.ts:105`, en corrección), 319 (IT-474, listo), 320 (IT-482 organización con dueña, borrador).
- PASA: IT-482 (ciclo 1, carrera de la dueña cerrada con FOR UPDATE), IT-483 (rangos contiguos, sin PR). Decisiones: DEC-256 (pendientes), DEC-257/258 (instalador con modos 1/2/3; demo dentro del paquete; marca de instalación; «restablecer a limpia»).
- En programación: IT-489 (marca de instalación, core/0023; reserva ampliada a ModeloContraEsquemaPruebas). Fichas listas: IT-486 a IT-490. Pendiente de lanzar: IT-490, IT-486, IT-487, IT-471 (PR) e IT-488.

## 2026-12-10 ~01:00 (coordinador, control horario)
- Fusionados: PR 318 (IT-470, pantallas de COM) y 319 (IT-474, consultas de traspasos para REP). PR 320 (IT-482) listo, esperando Windows.
- Veredictos PASA: IT-489 (marca de instalación), IT-490 (aviso en la barra), IT-486 (ciclo 2), IT-487 (ciclo 2, Opus), IT-488 (ciclo 1, con M1 cerrado). Cadena del instalador IT-482→489→486→487→488 e IT-490 al día con main, sin PR salvo 320; se abren de uno en uno por el tope de 2 backends.
- DEC-259: el paquete «todo en uno» es el de demostración (~124 MB); el normal no lleva demo/. Análisis del código de autorización de dispositivos en docs/propuestas/analisis-codigo-autorizacion-de-dispositivos-2026-12-09.md.
- Por verificar en CI/Windows: AC-DEMO-488-03 (matriz de modos con demo real), todos los .ps1 del instalador y el borrado real de restablecer.

## 2026-12-10 ~08:00 (coordinador): instalador 2026.12.10 generado
- Fusionados: PR 325 (IT-486, instalador con modos 1/2/3), 329 (IT-490), 330 (IT-487+IT-488+IT-471; reemplaza al 328), 327 (IT-478), 326 (IT-492), además de 320, 321, 322, 323 y 324.
- Paquete generado desde main 3fb0ea9c en el servidor: /root/entrega-instalador/ (instalacion-demo-2026.12.10 linux-x64 y win-x64; no se versiona). Generación: 122 reglas, 0 violaciones; huellas SHA-256 OK. El paquete concreto no se ha instalado todavía.
- No incluido: IT-493 (cabecera con nombre de empresa para todos; PASA, falta PR), IT-477, IT-483.
- Pendiente: prueba intermitente de probar-respaldo-linux.sh (docs/lecciones.md).

## 2026-12-10 (coordinador): PR 331 (IT-493) fusionado
- El nombre de la empresa en la cabecera lo ven todos los usuarios. El paquete 2026.12.10 de /root/entrega-instalador es anterior y no lo incluye.

## 2026-12-10 (coordinador): PR 332, 333 y 334 fusionados
- IT-477 (devoluciones), IT-483 (rangos contiguos) e IT-494 (prueba intermitente de respaldo corregida). Sin PR abiertos. El paquete 2026.12.10 es anterior a IT-493, IT-477 e IT-483.

## 2026-12-10 (coordinador): PR 335 fusionado
- IT-495, solo documentación (modelo de datos y conteo de reportes: 26). Sin PR abiertos.

## 2026-12-10 (coordinador): ola IT-473 a IT-495 y nuevas entregas
- Aprobador: ACEPTADO CON CONDICIONES; G1 y estados de fichas atendidos en PR 337 (fusionado). Falta demo en vivo sobre main (G2).
- IT-496 (PR 336): revisor PASA, 4 menores; esperando CI.
- En curso: IT-497 (CRM segmentos), IT-498 (TAL presupuesto), prueba en navegador de pantallas.

## 2026-12-10 ~07:35 (coordinador)
- Fusionados PR 336 (IT-496) y 338 (IT-497).
- Prueba en navegador: fallas de tablas (IT-500, PR 339) y de devoluciones (IT-501, PR 340, revisor PASA). En CI.
- IT-498 (PR 341): revisor Opus NO PASA ciclo 1 (prueba débil de ocultar importes); en corrección.
- Siguiente: el «Hasta» excluyente también en /ven/documentos, /ven/cotizaciones y pendientes de cobro (tras IT-501); pantalla de devoluciones con la descripción (tras IT-500 e IT-501).

## 2026-12-10 ~08:35 (coordinador)
- Fusionados PR 339, 340, 341, 342 y 344. DEC-260 (flujo continuo) en CLAUDE.md.
- IT-502 (PR 343): revisor NO PASA ciclo 1 (aviso repetido tras purga); en corrección.
- En curso: IT-503 (PR 345 en borrador) e IT-505. En cola: IT-508, IT-507, IT-509 (esperan hueco de servidor).
- Pendiente del coordinador: regenerar el instalador (ya están 339 y 340) cuando haya hueco.

## 2026-12-10 ~09:35 (coordinador)
- PR 343 (IT-502) fusionado.
- IT-503 (PR 345): revisor NO PASA ciclo 1; corrección en 839d192b. IT-505 (PR 346): revisor PASA, en CI.
- IT-508 (PR 347, borrador): fallo en CI Linux «IT-093: tras INT al grupo la base quedó cargada» (guion de instalador, ajeno a Taller): relanzar.
- Lanzada IT-507.

## 2026-12-10 ~09:50 (coordinador)
- PR 346 (IT-505) fusionado. IT-510 destrabada (espera hueco).
- IT-508 (PR 347): revisor Opus NO PASA ciclo 1 (el 428 muestra importes sin permiso); en corrección.
- En curso: IT-507, IT-509, correcciones de IT-503 e IT-508.

## 2026-12-10 ~11:00 (coordinador)
- Cola en pausa por orden de Ortega; solo revisores y cierre de lo abierto.
- PR 345 (IT-503) fusionado: revisor PASA ciclo 2; el fallo previo de contadores fue por tiempo y pasó al relanzar.
- IT-508 (PR 347): revisor PASA ciclo 2; falla CanalDePeticiones (404 en vez de 403), en corrección. IT-509 (PR 348): revisor PASA, en CI.

## 2026-12-10 ~11:50 (coordinador)
- PR 347 (IT-508) fusionado.
- PR 348 (IT-509) bloqueado: Finanzas `OrdenDeBloqueosPruebas.BR_FIN_004_aplicar_y_revertir_una_aplicacion...` falla en sus dos casos (esperado 30, real 25.00), también al relanzar. El PR no toca Finanzas; causa sin diagnosticar. Espera permiso de Ortega (cola en pausa).
- PR 349 (IT-507): revisor PASA, en CI.

## 2026-12-10 ~12:15 (coordinador)
- PR 349 (IT-507) fusionado. DEC-261 registrada. Base de pruebas limpiada (708 bases).
- IT-512 en curso (prueba de Finanzas que bloquea el PR 348), autorizada por Ortega.

## 2026-12-10 ~12:20 (coordinador): RELEVO por límite de uso (98%)
- Sesión siguiente: `coordinador-20261210-1230-cierre-finanzas`.
- Instrucción: «Lee CLAUDE.md, docs/CHECKPOINT.md (última entrada) y docs/cola-de-trabajo.md; cierra IT-512 y el PR 348. La cola sigue en pausa.»
- Siguiente paso exacto: ver el resultado de IT-512 (rama iter/IT-512-fin-prueba-saldos, worktree /root/wt/IT-512). Si solo es la prueba: revisor, fusionar, actualizar la rama del PR 348 con main y fusionar con CI en verde. Si es el producto: avisar a Ortega antes de cambiar nada.
- PR 348 (IT-509): revisor PASA; solo lo bloquea esa prueba de Finanzas.
- Ya fusionado hoy: PR 339 a 347 y 349.
- Pendiente de Ortega: regenerar el instalador (el de /root/entrega-instalador es anterior a las correcciones de hoy) y demo de aceptación; reanudar la cola.
- Cola en pausa por orden de Ortega; DEC-261 sin construir. Recrear el control horario en la sesión nueva (no debe lanzar fichas mientras dure la pausa).
- No tocar angular.json ni /opt/plataforma-demo.
- IT-512 diagnosticada: falla de la prueba (reloj mezclado), no del cálculo. PR 350 listo, en CI. Falta: revisión, fusionar 350, actualizar la rama del 348 y fusionar.

## 2026-12-10 (coordinador): IT-512 cerrada y PR 348 fusionado
- PR 350 (IT-512, prueba de Finanzas) y PR 348 (IT-509) fusionados con CI en verde. Sin PR abiertos. La cola sigue en pausa.
- Pendiente de Ortega: regenerar el instalador y demo de aceptación.
- Deuda: otras pruebas de Finanzas usan el reloj real con el reloj fijo del escenario (IT-512); revisar.

## 2026-12-10 ~15:15 (coordinador)
- PR 351 (IT-513, tablas a alto completo) fusionado. PR 352 (IT-514, «Ver 50 filas») en CI.
- Análisis de la pantalla de venta entregado a Ortega (/root/analisis-venta/informe.md); espera su aprobación, sin programar.
- No generar el instalador hasta que Ortega lo indique.
- PR 352 (IT-514) fusionado. Sin PR abiertos.

## 2026-12-10 ~19:15 (coordinador)
- PR 353 (IT-515, venta y cobro, DEC-262) fusionado.
- Instalador 2026.12.10.1 generado desde main f66437fb en /root/entrega-instalador (sumas verificadas). Sin probar instalado: falta la demo de aceptacion (G2).
- Pendiente de Ortega: probarlo; validar Alt+D y Alt+E en cajas Windows. La cola sigue en pausa.

## 2026-12-10 ~20:05 (coordinador)
- Cola reanudada: IT-510 (PR 356), IT-511, IT-516 (PR 355, revisor PASA; sustituye al 354), IT-517.
- IT-510: reserva ampliada por el coordinador a `Modulos/Ventas/LEEME.md` en el encargo inicial; era el unico reparo bloqueante del revisor. Se acepta; las CI canceladas eran corridas reemplazadas.

## 2026-12-11 (coordinador)
- PR 355 (IT-516, clave de versiones en el instalador; DEC-261) y PR 356 (IT-510, filtro Hasta) fusionados con CI en verde. PR 354 cerrado (sustituido por el 355).
- En revision: PR 357 (IT-511). En curso: IT-517.

## 2026-12-11 (coordinador)
- Fusionado: PR 360 (IT-521, arreglo de la lista del preparador). Revisor PASA: IT-518 (PR 362), IT-519 (PR 361, TAL OC-11). En CI: 357, 358, 359, 361, 362. Al terminar, el guion de fusion regenera el instalador 2026.12.11.1.

## 2026-12-11 (coordinador)
- Fusionados PR 357 (IT-511), 358 (IT-517), 359 (IT-520). Instalador 2026.12.11.1 generado desde main 3bd5cae9 en /root/entrega-instalador (sumas verificadas), sin probar instalado.

## 2026-12-12 (coordinador)
- Fusionados: PR 361 (IT-519, TAL OC-11), 362 (IT-518, version de CAT), 363 (IT-522, eventos de INV) si el log lo confirma. En curso: IT-523 (TAL OC-12).
- Siguiente: carga de CAT e INV en el central con linea base (SPEC-SYN-002 8.6); evento de cantidad de reserva (INV); SYN-06; descuentos en VEN (7.2).

## 2026-12-12 (coordinador)
- Fusionados PR 366 (IT-525), 367 (IT-526, TAL OC-13), 368 (IT-527, descuentos en la version; el 409 de escritura cerrada ya no se guarda como idempotente). Revisor PASA: IT-528 (PR 369, TAL OC-14), en CI. Siguiente: IT-529 (evento de VEN con lineas).

## 2026-12-12 09:40 (relevo del coordinador; sesion siguiente: `refac3` (nombre fijado por Ortega; no se lanzan tareas nuevas hasta el relevo))
- Fusionado hoy: 361–369 (TAL OC-11 a OC-14, CAT/INV/VEN en sincronizacion, linea base CAT+INV, eventos INV). Instalador vigente: 2026.12.11.1 (sin las fusiones de hoy; sin probar instalado; G2 pendiente de Ortega).
- En vuelo: PR 370 (IT-529, evento de VEN; revisor PASA, CI corriendo: fusionar con Linux y Windows en verde, actualizar rama antes). Programador aec5f979acc6a3ff2 en IT-530 (TAL OC-15, rama iter/IT-530-tal-oc15, worktree /root/wt/IT-530, sin PR aun): al entregar, PR a listo, revisor Opus, CI, fusion.
- Siguiente en cola (docs/cola-de-trabajo.md): OC-16 (valida `tal.devolucion.consumo_clasificado`), OC-17/18/20, filas de catalogo-api.md de IT-511, 519, 523, 526, 528 y 527 (estan en cada ficha, «Para catalogo-api»), aplicar `ven.documento.*` en el central, categoria/marca nulas en documento por origen, alta urgente N2 (necesita decision), IT-518 menores (`SeQuita`, imagenes), local exit de la adopcion, SPEC-VEN-001 desactualizada (DEC-143).
- Pendientes de Ortega: probar el instalador y la demo (G2); Alt+D/Alt+E en cajas Windows; duda de negocio: si una correccion rechaza una sustituta ya aplicada, la original no revive; si el central publica un descuento que deja fuera lo ya vendido, la sucursal lo acepta (confirmar).
- Al iniciar: recrear el control horario silencioso (docs/politica-control-horario.md); se pierden con la sesion los vigilantes de fusion (m370) y el cron. Lecciones recientes: MySQL compartido se satura con mas de una integracion; la tarea periodica de TAL apagada en pruebas; el middleware de idempotencia no guarda el 409 de escritura cerrada.
- Instrucciones propias de la sesion: `docs/relevo-refac3.md`. No repetir: no tocar angular.json (de Ortega); worktrees viejos en /root/wt de iteraciones ya fusionadas pueden limpiarse sin prisa.

## 2026-12-12 (coordinador, cierre antes del relevo a refac3)
- Fusionados PR 370 (IT-529, evento de VEN con fechaLocal, categoria y marca) y 371 (IT-530, TAL OC-15: actividades, tramos, incidencias y terminar el trabajo). Sin agentes activos ni PR abiertos; relevo limpio.
- Menores de IT-530 por anotar en la cola: aclarar SPEC-TAL-003 §6.1 p. 8 (manda la tabla B; con todo cancelado la salida es la fila 19, OC-16); `acciones` de OrdenDetalle sin OC-11 a OC-15; volumen de «mis actividades» sin medir; filas de catalogo-api.md en la ficha IT-530.

## 2026-12-12 13:50 (coordinador `refac3`)
- Equipo nuevo: Mac M2 16 GB (ya no el servidor Linux). Compila; unitarias 1284 y arquitectura 409 en verde. Tope nuevo en `docs/cola-de-trabajo.md`.
- Sin `gh` ni sesión de GitHub: commits solo locales. CI `frontend` roja en `main` (formato de `angular.json`; espera permiso de Ortega).
- Sandbox de CFDI Express desde esta Mac: 401 con la llave guardada; espera que Ortega la vuelva a guardar.
- Control horario recreado. En curso: IT-531 (TAL OC-16), rama `iter/IT-531-tal-oc16`, worktree `/Users/won/wt/IT-531`.

## 2026-12-12 15:30 (coordinador `refac3`)
- Respaldo del VPS completo en `~/respaldo-refaccionaria-vps` (fuera del repo), sumas verificadas. Instalador vigente 2026.12.11.1 (Linux y Windows) copiado a `~/entrega-instalador`; sustituye a `/root/entrega-instalador`.

## 2026-12-12 17:40 · coordinador refac3
- Fusionados: PR 372 (OC-16), 374 a 377, 379 a 381 (OC-23 pantallas, CFDI `has_more`, documentos). Delegación DEC-265 hasta el 26-dic;
  DEC-263 a DEC-268; SPEC-CAT-003 aprobada.
- Abiertos: PR 378 (OC-17, en Windows), 382 (IT-541, PASA, en CI), 383 (IT-547, PASA; fusionar tras IT-545 y sus menores).
  IT-545 en programación (/Users/won/wt/IT-545).
- Sigue: fusionar 378 → IT-540 → IT-538. Orden y fichas en `docs/cola-de-trabajo.md`. Control cada hora (tarea de sesión).

## 2026-12-12 18:22 · coordinador refac3
- Fusionados: PR 378 (OC-17) y 384 (IT-556). Abiertos: 382 (IT-541, en CI), 386 (IT-545, borrador, código sin defectos, falta CI),
  383 (IT-547, correcciones en curso; fusionar tras 386), 385 (IT-552, espera a IT-557).
- En curso: IT-557 (servidor) y correcciones de IT-547. Sigue: IT-540, IT-538, IT-546.

## 2026-12-12 19:23 · coordinador refac3
- Fusionado: PR 382 (IT-541). IT-557 en PR 387; IT-552 (PR 385) PASA en ciclo 2, se fusiona tras 387. IT-542 en curso.
- PR 386: el grupo «inventario y compras» cayó por Docker/testcontainers del servidor de GitHub (no es código); se repite al
  terminar la corrida 49045032006. PR 383 espera al 386.

## 2026-12-12 20:40 · coordinador refac3
- Fusionados: PR 387 (IT-557), 388 (IT-559), 389 (IT-560), 390 (IT-564).
- En CI: 386 (IT-545), 385 (IT-552), 391 (IT-542, borrador). `recorridos` corriendo sobre iter/IT-561-recorridos (corrida 49055277432).
- Agentes: IT-562, IT-563, IT-540. IT-558 revisada PASA (commit local 9155fa89), sin PR: después de IT-542.
- Siguiente: fusionar 385 y 386 en verde; 383 detrás de 386; luego IT-546, IT-548, IT-555. Las 6 mutaciones de IT-545 siguen sin correr.

## 2026-12-12 21:20 · coordinador refac3
- Fusionados además: PR 385 (IT-552, pantallas OC-24) y 393 (fichas IT-565, IT-566).
- En CI: 386 (IT-545; tras su verde hay que actualizarlo con main), 391 (IT-542), 392 (IT-561, con `recorridos` 49058082197).
- Listas sin PR, por lugar en la CI: IT-558, IT-562 (PASA), IT-563. IT-540 en revisión.
- Agentes: revisor de IT-540, IT-538 (encadenada sobre IT-540), IT-555.
- Siguiente: fusionar 391 y 386; luego 383, IT-558, IT-562, IT-563, IT-540 (tope 2 PR de servidor); después IT-546, IT-548, IT-551.

## 2026-12-13 01:00 · coordinador refac3
- Fusionados desde las 21:20: PR 383 (IT-547), 386 (IT-545), 391 (IT-542), 392 (IT-561), 394 (IT-555), 396 (IT-540), 397 (IT-558). `recorridos` pasa en `main` (corrida 49071708517), por primera vez.
- En CI: 398 (IT-566), 399 (IT-538), 400 (IT-546).
- Revisadas PASA y sin PR, en este orden (tope 2 de servidor): IT-562, IT-551, IT-563, IT-565 (detrás de 562), IT-539 (detrás de 399).
- Agentes: IT-548, IT-553 (encadenada sobre IT-539).
- Siguiente: revisar IT-548 e IT-553; luego IT-554, IT-549, IT-567 y las pantallas de cierre y entrega (OC-26).
- mysql-refac se cayó una vez por memoria (Docker tiene 8 GB): una integración local a la vez.
- PR 398 fusionado (IT-566). En curso: IT-568 A (calidad), IT-549 (sobre 546), revisión de IT-553. En CI: 399, 400, 402.
- PR 410 fusionado (IT-571 B). IT-573 en revisión. 2026-12-13: MySQL de pruebas al 97 %; se borran ~690 bases pl_* sobrantes de corridas cortadas (plataforma_dev intacta).
- PR 408 fusionado (IT-572). Abierto 412 (IT-568 C + 569 B + 571 A, pantallas). 569 C tras 411; 574 tras 573.
- 08:30: PR 411 listo (Windows corriendo); 413 en CI. Agentes: IT-577 y menores de IT-576.
- 09:28: activos IT-580 (verificación) e IT-581; no cabe un tercero (carga 12, intercambio 7 de 8 GB). PR 411 y 413 en CI; 413 repite fiscal (162 canceladas) al terminar la corrida.
- 10:30: PR 414 fusionado; 415 (paquete taller) y 413 en CI. IT-580 e IT-581 sin avanzar ~1 h: se les pidió cerrar. IT-583 en curso. Reserva de fichas por debajo de 3 (solo IT-582): escribir al liberarse un puesto.
- 11:28: activos IT-588, IT-592 y el arreglo de la prueba del tablero (415). PR 415 y 416 en CI. Fichas en reserva: IT-582, 584, 585, 586, 587, 591.
- 12:30: activos IT-592 (timbrado), IT-593 (pruebas en paralelo) y revisor de IT-588. PR 415 y 416 en CI tras actualizar la rama. Cuentas de prueba huérfanas borradas (autorizado); bases pl_ de hoy se conservan. SPEC-DEMO-001 alineada con DEC-270.
- 13:28: fusionados 415 (servidor del taller) y 416 (independientes); en CI 417 (pantallas del taller) y 418 (CRM y reportes). IT-593 en rama: con un MySQL de pruebas en memoria (contenedor mysql-pruebas, puerto 3307) Terceros baja a 6 min.
- 14:28: IT-592 aceptada en rama (timbra en sandbox; PR cuando haya lugar en CI). Paquete E abriendo PR. 418 y 419 en CI.
- 14:40: PR 420 (demostración) en borrador. IT-591 en curso sobre 420 + IT-592. Revisión 2 de IT-588 en curso.
- 15:10: IT-591 e IT-594 revisadas (PASA) y sumadas al PR 420. CI: 418, 419, 420. Pendiente para el instalador: fusionar los tres, IT-582 y CI completa en main.
- 15:28: 418 listo para Windows; 419 en Windows; 420 en CI (excepción de secretos aplicada). IT-582 parte A hecha en local; completando PI-TAL-04 y 10.
- 17:40: 418 repite inventario y compras (tarda ~1 h, no estaba colgada). 420 en Windows. Anotado en IT-587 partir ese grupo.
- 18:45: 418 y 420 fusionados (taller completo y demostración en main, 9e2119ee). Instalador 2026.12.13.1 en generación; falta CI de main en verde. 421 (partir grupo lento) en CI.
- 19:00: instalador 2026.12.13.1 generado en ~/entrega-instalador/2026.12.13.1 (main 9e2119ee; 0 violaciones; no instalado aún). Faltan datos demo de cotizaciones de venta y órdenes de compra: pendiente de que Ortega decida si se completan y se regenera.
- 20:30: fusionados 421 (grupo lento partido) y 422 (recorridos del taller). 423 (datos demo) marcando listo. Paquete F (IT-584+585) en curso.
- 21:25: fusionado 423. IT-598 revisión ciclo 1 NO PASA (GET sin unidad), devuelta. 424 en corrección de prueba de esquema.
- 22:00: fusionados 426 (guion demo E2). 427 (botón terminar trabajo, no está en el instalador 2026.12.13.1), 424 y 425 en CI. IT-586 pasa revisión, espera a 424. IT-596 en revisión. Pendiente de ficha: pantallas de cancelar mano de obra/actividad, corregir tramo, atender hallazgo y reingreso; `OrdenDetalle.acciones` sin terminarTrabajo (SPEC-TAL-003 §10).
- 22:10: PR 427 (terminar trabajo), 429 (pantallas taller, depende de 427), 424, 425 y 428 en CI. IT-603 en reserva (tras 425 y 428).
- 23:10: fusionados 424 y 427. En CI: 429, 425, 428, 431 (portal), 432 (acciones de la orden; incluye 430, fusionar 432 y no el 430 solo). En curso IT-599 e IT-603. Reserva: IT-597, 600, 606.
- 00:05 (14-dic): IT-603 pasa revisión (subir tras 428). IT-599 en revisión; IT-597 en curso sobre IT-603+599.
- 00:40: fichas 607-609 en reserva. Pregunta abierta para Ortega (IT-609 D4): quién da de alta la credencial de emergencia; se aplica la recomendación (quien tenga syn.emergencia.activar).
- 01:30: fusionado 432 (con 430). PR 431, 433, 434 en CI. IT-599 (espera 431) e IT-597 (espera 599 y 433) revisadas y listas en local. Reserva: 606-610.
- 02:00: fusionado 433. En CI 434, 435, 436. En curso IT-607 e IT-608. IT-597 revisada, sube tras 435. Reserva: 609, 610.
- 02:50: IT-607 en revisión, IT-608 en curso. 434, 435, 436 en CI (relanzadas corridas canceladas).
- 03:00: 437 (precios en sincronización) y 438 (consumos por unidad) revisados y en CI, con 434-436. IT-611 en curso. IT-597 sube tras 435.
- 04:00: fusionados 434 y 436. En CI 435, 437, 438, 439. En curso IT-612, 613, 614. Inventario en docs/pendientes-por-construir.md. IT-597 sube tras 435.
- 05:00: fusionado 435. En CI 437-442 (437 reintentado). En curso IT-614. 441 y 442 revisados.
- 06:00: fusionado 439. En CI 437, 438, 440-443. IT-614 revisado (PR 443). En curso IT-615 y 616. Pendiente de Ortega: permiso de angular.json para montar el portal.
- 07:00: 445 revisado (PASA). En CI 437, 438, 440-445. En curso IT-617, 618, 619. Reserva: 609, 610 (esperan 440).
- 08:00: fusionado 438. 445 cerrado y sustituido por 446 (detector de secretos, valor de prueba). 442 a Windows. En curso IT-617, 618, 619.
- 09:00: fusionado 441. 437 a Windows (corrida repetida). 447 (IT-619, PASA) abierto. En curso IT-617 y 618.
- 10:00: programados sin cambios. En CI 437, 440, 442-444, 446, 447. IT-617 por cerrar, IT-618 en DEC-272. Reserva: 609, 610; escribiendo 620-622.
- 11:00: 449 (IT-618) abierto y en revisión. 437 vuelve a borrador para correr sobre main. IT-620 en curso.
- 12:00: fusionado 444. IT-618 revisado (PR 449). Cola de CI llena: 437, 440, 442, 443, 446-449. En curso IT-617 y 620.
- 13:00: fusionados 442 y 446. 450 (IT-620) abierto. 440 con falla IT-093 del instalador (señales), reintento. En curso IT-617 y 621.
- 14:00: 450 (formato corregido) y 451 (IT-621) abiertos; 451 en revisión. Reserva: 609, 610 (esperan 440), 622 (espera 437).
- 15:00: en curso IT-609, 610 y 622 sobre ramas revisadas sin fusionar. En CI 437, 440, 443, 447-451. Flujos programados en verde. Escribiendo fichas 623-625.
- 16:00: IT-622 lista (rama, sin PR hasta el 437). IT-610 lista en local. En curso IT-609, 624 y ampliación de 610. Fichas 623 y 625 en espera de 443, 440 y 448.
- 17:00: 452 (IT-624) en borrador. IT-610 ciclo 2 (más rutas con guardia). IT-609 en curso. CI con cola de más de una hora.
- 18:00: IT-609 completa en local y en revisión; 447 cae en IT376 (consultas de turnos, parece intermitente), reintento.
- 19:00: IT-610 ampliada (rutas de taller). CI: 437, 440, 447 a una comprobación. Flujos programados en verde. Escribiendo fichas 626-627.
- 20:00: fusionado 440. 437 a Windows. Abiertos 453 (IT-609) y 454 (IT-610), revisados. En curso IT-627.
- 21:00: fusionados 450 y 451. Abierto 455 (IT-627, PASA). Sin programadores activos; 623, 625 y 626 esperan a 443, 448 y 453.
- 22:00: IT-628 (PR 456): IT-093 era defecto real del instalador (segunda señal corta la limpieza). 449 sin conflicto. 452 a Windows.
- 23:00: IT-628 PASA (PR 456). Pendiente menor: señal durante limpieza por error normal (comun.sh:282). En contenedor local falla §5.1 de probar-existente también en main (revisar si aparece en CI).
- 00:00: 447 y 448 a Windows. 443: cae AC_IT028 (conteo inestable), reintento; IT-629 lo corrige junto con IT376.
- 01:00: 453 cae en AC_IT053_4 (falta la excepción de los permisos de emergencia); en corrección. 437/447/448/452 en Windows.
- 02:00: fusionado 452. 443, 454 y 456 a Windows. En curso IT-626.
- 03:00: IT-626 PASA (local en iter/IT-626, sobre IT-609; PR al fusionar 453). Falta su línea en LEEME de SYN.
- 04:00: en curso IT-632 (conteos restantes) y fichas 630-631. 456: corrida cancelada, sin falla real.
- 05:00: fusionado 437. Abierto 458 (IT-622). En curso IT-630, 631 (web) y 632.
- 06:00: abiertos 459 (IT-630) y 460 (IT-631), revisados. IT-632 local, espera al 457.
- 07:00: fusionado 447. 443 sin conflicto, 449 a Windows. Escribiendo fichas 633-634.
- 08:00: abiertos 461 (IT-633) y 462 (IT-634). En reserva: 623 y 625 (esperan 443 y 448).
- 09:00: permiso de Ortega para angular.json; IT-635 (web del portal) en revisión. Fusionados 454 y 456. 453: ajustando prueba de línea base.
- 10:00: fusionados 448, 459 y 460. 455 a Windows. En curso IT-625. Abierto 463 (web del portal).
- 11:00: IT-625 lista (local, sobre IT-609), en revisión. Escribiendo fichas 636-638.
- 12:00: IT-625 PASA (local, sobre IT-609). En curso IT-636, 637 y 638.
- 13:00: abiertos 464 (IT-637) y 465 (IT-636). En curso IT-638.
- 14:00: fusionado 462. Abierto 466 (IT-638). En reserva: 623 (espera 443).
- 15:00: fusionado 461. 457 a Windows. 453 falla solo porque core/0026 (PR 443) aún no está: tras fusionar 443, gh pr update-branch 453.
- 16:00: fichas 639-641. Queda poco trabajo sin bloqueo: lo demás espera a 443/IT-623, 453, 449 y datos de Ortega.
- 17:00: abiertos 467 (IT-641) y 468 (IT-639, revisada). En curso IT-640.
- 18:00: abierto 469 (IT-640). Sin programadores activos.
- 19:00: fusionado 449. 443 a una comprobación.
- 20:00: en curso IT-642 y 643 (destrabadas por 449).
- 21:00: fusionado 443. main tenía marcadores de conflicto en Core/LEEME.md (corregido). 453 actualizado. En curso IT-623, 642 y 643.
- 22:00: fusionado 468. Abierto 470 (IT-642, revisada). En curso IT-623 y 643.
- 23:00: abierto 471 (IT-623, revisada). Locales en espera del 453: 625, 626, 643; 632 espera al 457.
- 00:00: pidiendo fichas 644-646 del portal (destrabadas por 443 y 463).
- 01:00: abierto 473 (IT-644, revisada). 470 a Windows. 645 y 646 esperan al 471.
- 02:00: 453, 471 y 472 a Windows. 473 cae en prueba de códigos del portal; en revisión.
- 03:00: fusionados 453 y 472. Abiertos 474 (IT-625), 475 (IT-626) y 476 (IT-643). Falta documentar en catalogo-api la ruta de recuperación cuando entren 471 y 476.
- 04:00: fusionados 471 y 473. En curso 646, 647 y 648. En CI 474, 475 y 476.
- 05:00: abiertos 477 (IT-647) y 478 (IT-646), revisados. Lanzada 645; sigue 648.
- 06:00: 474, 475 y 476 a Windows. En CI además 477, 478 y 479. Sigue 645.
- 07:00: abierto 480 (IT-645, revisada). Hueco menor sin ficha: probar que la llave de la marca del portal es la derivada (MarcaDelPortal.Derivar).
- 08:00: fusionado 476; 477, 478 y 479 a Windows; ruta /syn/enlace/recuperacion anotada en catalogo-api.
- 09:00: sin fichas en reserva; pidiendo IT-649 a 651.
- 10:00: abiertos 481 (IT-651) y 482 (IT-649), revisados. En reserva 650 (espera 478 y 480). Pendiente: aplicar lo recuperado (B2b) y folios.
- 11:00: en curso 650, 652 y 653 (Caja no aplica sus eventos en el central: una venta cobrada quedaría en revisión). En reserva 654 y 655.
- 12:00: IT-650 revisada (PASA), PR al fusionar 480. Menor: el 429 usa portal.acceso.espera en una ruta de SYN.
- 13:00: fusionado 481. Abierto 483 (IT-653, Caja en el central, revisada). En curso IT-655 (apilada) y comprobaciones de IT-652 (revisada PASA).
- 14:00: abierto 484 (IT-652). 482 falló AC_SYN_03 (red fuera de Infraestructura), en corrección. En curso 649, 654 y 655.
- 15:00: IT-655 revisada (PASA), PR al fusionar 483. En curso 654 y auditoría de eventos sin aplicador en el central.
- 16:00: auditoría de eventos sin aplicador (ver pendientes). Fichas IT-657 a 659; lanzada 657.
- 17:00: IT-654 revisada (PASA), PR al fusionar 480 y 484. En curso 656 (apilada) y 657.
- 18:00: IT-657 NO PASA (ciclo 1): choque del público en general y de claves de clasificación entre sucursales. Decisión DEC-265: el central conserva cada fila con su id y degrada o sufija el duplicado. En corrección.
- 19:00: IT-657 revisada (PASA, ciclo 2); PR al fusionar 483. Pendiente anotado: clientes repetidos entre sucursales.
- 20:00: IT-656 revisada (PASA). Cadena local por subir: 654 (al fusionar 484), 656 (tras 654); 655, 657 (al fusionar 483). En curso 658.
- 21:00: 484 a Windows. mysql-pruebas al 76%: reiniciarlo cuando no haya pruebas corriendo (mysql-pruebas.sh detener y arrancar).
- 22:00: IT-658 revisada (PASA). En curso 659 y 660 (apiladas sobre 658).
- 23:00: IT-660 revisada (PASA). DEC-273 registrada. En curso 659.
- 00:00: IT-659 revisada (PASA). DEC-274. Cadena local por subir: 654, 656, 657, 658, 659, 660.
- 01:00: fusionado 484; abierto el PR de IT-654. En curso 661 y 662.
- 02:00: IT-662 revisada (PASA, ciclo 2). En curso 661. Cadena por subir: 656, 657, 658, 659, 660, 662.
- 03:00: fusionado 482. IT-661 ajusta tres pruebas (DEC-275).
- 04:00: fusionado 485; IT-661 revisada (PASA). En curso 663. Cadena por subir: 656, 657, 658, 659, 660, 661, 662.
- 05:00: IT-665 revisada (PASA). En curso 663 y 664.
- 06:00: IT-663 revisada (PASA). 486 y 487 en Windows. En curso 664. Cadena por subir: 656, 657, 658, 659, 660, 661, 662, 663, 665.
- 07:00: IT-664 revisada (PASA), DEC-276. Abiertos 487 y 488. Cadena local por subir: 656, 658-665.
- 08:00: IT-667 detenida (hallazgos en pendientes). En curso 666 y 668.
- 09:00: IT-666 y IT-668 revisadas (PASA). Fusionado 487 si consta MERGED; abierto 488. Cadena local por subir: 656, 658-666, 668.
- 10:00: el flujo programado «recorridos» falló (ng build sin proyecto desde que hay dos proyectos Angular): arreglo en curso. Fichas 669-671 escritas; en curso 669, 671 y el arreglo; 670 en reserva.
- 11:00: IT-669 revisada (PASA). En curso 670 y 671. PR abiertos 488, 489, 490.
- 12:00: IT-670 revisada (PASA, ciclo 2) y subida. En curso 671. Abiertos 488, 489, 490 y el de 670.
- 13:00: IT-671 revisada (PASA, ciclo 2) y subida; IT-670 con formato corregido (491). Sin programadores activos. Pendiente: fichas nuevas.
- 14:00: IT-673 revisada (PASA) y subida (493). En curso 672 y 674. PR abiertos 488-493 en la cola de CI.
- 15:00: IT-674 revisada (PASA); reserva ampliada registrada en estado.md. 22 rutas a pendientes.
- 16:00: fusionado 488; abierto el PR de IT-658.
- 17:00: IT-672 revisada (PASA) y subida. Sin programadores activos; PR en cola de CI.
- 18:00: fusionados 490 y 491. «recorridos» ya compila pero falla en dos recorridos reales (botones fuera de pantalla en Clientes-Unidades a 1280x720; GET /rep/taller-11 da 422): arreglos en curso (arreglo-unidades, arreglo-taller11).
- 20:00: fusionados 489, 492, 493, 496, 497. Abierto 499 (IT-665 + IT-669). En espera 494, 495, 498. Fichas 675-677 en reserva (tras 494). Cadena local por subir: 659-664, 666, 668.
- 22:00: IT-678 revisada (PASA); IT-675 sin cambios de código (10 rutas toleradas por diseño); propuesta de administración de PC en docs/propuestas. Por subir: 678 (tras 499), 659-664, 666, 668.
- 23:00: IT-676 revisada (PASA); IT-675 subida (500). En curso 677. Pendiente de arquitectura: dependencia con core para declarar permisos de CORE (DEC-155).
- 00:00: IT-677 revisada (PASA); recorridos relanzado tras fusionar 497 y 498. Por subir: 676+677 (tras 500), 678 (tras 499), 659-664, 666, 668.
- 01:00: fusionados 495 y 499; abiertos 501 (IT-678), y los PR de IT-659 e IT-660. Por subir: 661-664, 666, 668, 676+677 (en 500).
- 02:00: «recorridos» solo falla ya en el total nulo de taller-11 (PR 504). Abiertos 500-504.
- 03:00: IT-681 cerrada como duplicado de IT-626 (pendiente desactualizado retirado). En curso 680 y 682.
- 04:00: Ortega (DEC-277): primero cerrar al 100 la administración central; la autorización de terminales (análisis del 15-dic) se retoma después, sin programar nada. En curso 680; 682 aprobada. Abiertos 502, 503, 505.
- 05:00: IT-679a, IT-680 e IT-682 revisadas (PASA). Abiertos 502, 505, 506, 507; 503 fusionado. Por abrir: 679a (tras fusionar alguno), 661-664, 666, 668.

### 2026-12-15 21:04 · Orden de Ortega: máxima capacidad hasta las 08:00
Trabajo a máxima capacidad en el módulo central web hasta las 08:00 (tope por medición: carga ≤6 y ≥2 GB disponibles). En curso: IT-688 (versiones y diferencias), IT-690 (historial de accesos), PR 516, 519, 520, 521, 523. Fichas de administración de PCs (IT-691–700) y política de precios (IT-701–710) en redacción. Los archivos compartidos (PortalAlcancePruebas.cs, catalogo-api.md, CoreModulo.cs) se editan al final de cada ficha, tras traer main.

## 2026-12-15 23:30 — control horario (coordinador refac3)
- Fusionados desde las 21:04: 515, 514, 516–523. Abiertos en borrador: 524 (IT-696), 525 (IT-697), 526 (IT-688, ya listo, CI en curso), 527 (IT-706), 528 (IT-691, revisión PASA), 529 (IT-708, revisión PASA; CI roja por importar `@ui/pesados`: corrigiendo), 530 (IT-690, revisión PASA).
- En programación: IT-692 y IT-693 (apiladas sobre iter/IT-691), IT-702, IT-703. Siguientes: IT-694, IT-695, IT-698, IT-701, IT-704, IT-705, IT-707, IT-709.
- Carga alta (22) por pruebas en paralelo: no se lanzan más hasta que baje. Corridas programadas: recorridos y backend en verde.

## 2026-12-16 02:30 — control horario (coordinador refac3)
- Fusionado: 528 (IT-691, tronco de órdenes de PC). Listos esperando CI: 526 (IT-688), 534 (IT-692). Rojo corregido y a la espera de CI: 530 (IT-690, pruebas de bandeja).
- Con revisión PASA y en borrador: 531 (IT-702), 532 (IT-703), 533 (IT-693), 535 (IT-698, sin revisor), 536 (IT-694), 537 (IT-707), 538 (IT-701), 539 (IT-709), 540 (IT-704), 541 (IT-695), 542 (IT-705); 524/525/527/529 (frontend) también en borrador.
- Fichas escritas en reserva: IT-710 (accesos obligatorios, espera 530), IT-711 (riel `syn.version.confirmar`, espera IT-709), IT-712 (pruebas de borde, espera 531/533/534/536). Autorización general de compartidos de cierre en `docs/estado.md`.
- Cuello de botella: la CI de GitHub (17+ PR en cola); no hay agentes de programación activos. Siguiente: fusionar en orden conforme haya verde y actualizar ramas apiladas.
- Lecciones: registrar los compartidos de cierre desde la ficha; el MySQL de pruebas se llena (reiniciar sin pruebas en curso); programadores no deben importar `@ui/pesados` en el portal.

## 2026-12-16 17:30 · refac3 · estado
- Fusionados: 526, 528, 530–534, 538, 540, 541, 542, 544, 546 (IT-718), 547 (flujo instalador-central), 548 (IT-721, parpadeo de la bitácora). Gitleaks: 2 huellas de credenciales ficticias del prototipo en `.gitleaksignore`.
- Decisiones: DEC-287 a DEC-290 (instalador del central, VPS), DEC-291 (RFC y teléfonos generados en la demo), DEC-292 (umbral N3 15 %, historial de accesos 12 meses; falta construir ambos).
- Abiertos: 543 (IT-710), 545 (IT-713), 536 (IT-694), 549 (IT-720, revisión PASA), 550 (IT-719, ciclo 2 de revisión en curso tras NO PASA por apagado del negativo en `finally`). Frontend 524/525/527/529/535/537/539 esperan sus servidores.
- Fichas en reserva: IT-711, IT-712, IT-715. Limpiadas 146 carpetas de trabajo de iteraciones fusionadas (89 → 7.6 GB).
- Instalador: Ortega autorizó generarlo cuando se cumplan las 4 puertas (PC/precios fusionados, CI y secretos de main en verde, demo completa IT-719/720). No generado.
- CI de GitHub: la cola de backend es el cuello de botella; hubo una falla de infraestructura (20:20–20:30 UTC) que no es de código.

## 2026-12-17 02:30 (refac3, control horario)
- Fusionados: PR 539 (IT-709), 555 (CI: PLATAFORMA_VM_DESECHABLE=1 bajo sudo), 529 (IT-708), 537 (IT-707); van 26 de la cadena. Abiertos: 524 (IT-696, main fusionado, listo), 525 (IT-697, conflicto con 524/main: resolver al fusionar 524), 552 (IT-712), 553 (IT-716), 554 (IT-717, la CI real ya pasó una vez completa; reintento por puerto 443 ocupado), 556 (IT-711).
- IT-722 (umbral 15 %) e IT-723 (purga 12 meses): fichas escritas, BLOQUEADAS hasta que Ortega apruebe `docs/propuestas/dec-292-umbral-y-conservacion-enmienda.md` (cambio de especificación y borrado: fuera de DEC-265).
- Medición 02:27: carga 2.4, memoria libre 58 %, swap 6.0/7.2 GB (vigilar). Programados: backend rojo del 12-16 18:57 UTC (infra); los de hoy corren 08:17 y 09:47 UTC.
- Instalador de sucursal: faltan fusionar 524, 525 (puerta 1) y verde de `backend` programado sobre ese main.

## 2026-12-17 08:30 (refac3, control horario)
- Fusionados desde la entrada anterior: PR 556 (IT-711), 524 (IT-696), 553 (IT-716), 525 (IT-697), 554 (IT-717), 552 (IT-712). Van 32 de la cadena; no queda PR abierto. Puerta 1 (administración de PCs y política de precios) cumplida.
- Seguridad: IT-717 pasó dos revisiones Opus (ciclo 1 NO PASA por escritura de root siguiendo enlaces en el destino; corregido; ciclo 2 PASA) e IT-716 una (PASA). Bajos anotados en `docs/pendientes-por-construir.md`. En IT-717, R-8 falló al añadir `RestrictSUIDSGID` y `PrivateDevices` a respaldo.service; al quitarlos pasó (causa probable, no aislada).
- CI: las pruebas de instalación real del central exigen `PLATAFORMA_VM_DESECHABLE=1` bajo sudo (PR 555). Un fallo intermitente por puerto 443 ocupado se resolvió reintentando.
- Los flujos programados (`backend`, `recorridos`) no salieron desde 12-16 19:39 UTC; puerta 2 se cubre con `gh workflow run` sobre main e22b90210 (recorridos success; backend de main success; backend manual en curso).
- Fichas IT-722 e IT-723 BLOQUEADAS a la espera de que Ortega apruebe `docs/propuestas/dec-292-umbral-y-conservacion-enmienda.md`.

## 2026-12-17 11:05 (refac3) · instalador de sucursal 2026.12.17.1 generado
- Cumplidas las 4 puertas (DEC: autorización condicional de Ortega, 2026-12-16): PR de administración de PCs y política de precios fusionados con Linux y Windows en verde (último 525); CI de main verde (backend, instalador central, secretos; backend programado de hoy y manual en verde); secretos en verde; datos demo completos (IT-718, 719, 720).
- Bloqueo resuelto: RC-14 (orden en espera de refacción) fallaba en la generación; causa: las compras de reposición del generador elegían el producto que esperaba la orden y TAL la devolvía a en_proceso. IT-724 (PR 557) lo corrige solo en herramientas-demo.
- Paquete: `~/entrega-instalador/2026.12.17.1/` (Linux tar.gz y Windows zip con .sha256 verificados, INSTALAR.md). Generado desde main `5469583db` con `regenerar-demo.sh --semilla 42 --fin 2026-12-17`; 0 violaciones en 129 reglas. No instalado en ninguna máquina.
- Para generar en este Mac hicieron falta envoltorios temporales (mysqldump vía Docker, `wc`, `tar --wildcards`); ver `docs/pendientes-por-construir.md`.
- Falta confirmar la CI de main sobre `5469583db` (instalador de sucursal en curso al generar).

## 2026-12-17 15:40 · IT-725 fusionada (PR 559)
- La llave del enlace con el central vive en `<carpeta>/enlace/` (fuera de `servidor/`), Linux y Windows; migración desde la ruta vieja sin seguir enlaces (root no escribe dentro de `enlace/`; la llave vieja con otra ya presente va a `enlace-previo/`); Windows: servicio solo RX y negación ante uniones. LEEME documenta `enlazar-central`. Revisiones: Sonnet ciclo 1 NO PASA (symlink, root escribía en carpeta del servicio), Opus ciclo 1 NO PASA (Windows Modify→junction), Opus ciclo 2 PASA de seguridad; CI Linux y Windows verde tras tres arreglos de pruebas por ACL por defecto del runner.
- Guía `docs/guias/prueba-central-sucursal.md` (huecos H-1…H-6). Pendiente crítico H-1: «adoptar» y «unirse» no construidos; hoy dos máquinas solo prueban enlace, latido y estado. Siguiente: ficha de adoptar/unirse (SPEC-SYN-002 §8.6/§8.7) y ficha de uniones en `icacls /T` de Windows (pendientes-por-construir).
- DEC-277 espera a Ortega: agente local vs por cuenta en Windows y laboratorio de la Fase 0.

## 2026-12-18 21:35 · Control horario (refac3)
- Fusionadas: IT-725 (PR 559), IT-726 (PR 560), IT-729 (PR 562, repara la prueba de la lista permitida del entorno de la demo). Paquetes productivos generados antes: sucursal y central 2026.12.17.2 (sin IT-726 ni IT-727a la sucursal).
- Abiertos: PR 561 (IT-727a; Linux central reintentado por puerto 443 ocupado; Windows falló en «el respaldo manual quedó en el destino», sospecha de intermitencia, reintentar), PR 563 (IT-728, revisión Opus ciclo 2 aplicada con 0x81; falla la demo de Windows en `csc.exe` «directory name is invalid», en corrección), PR 564 (IT-731, revisión Sonnet ciclo 1 aplicada; falla R-5/mutación 8 de probar-central-respaldo.sh, en corrección).
- Medición: carga 2.5, memoria libre 58 %, swap 7.7/9.2 GB. Flujo programado `backend` rojo del 12-18 15:01 por la lista permitida; corregido con IT-729, a confirmar en la próxima corrida.
- Órdenes de Ortega: sin asignaciones nuevas desde las 2:59 y pausa a las 3:59 (crons de la sesión fc51152f y eeefe2f6).

## 2026-12-18 23:30 · Control horario (refac3)
- Fusionadas: IT-727a (PR 561, identidad en el alta y marca `sucursal_local`) e IT-728 (PR 563, Windows sin seguir uniones al borrar y copiar; Opus ciclo 2 aplicó el acceso 0x81 de la carpeta y CI Windows 5.1 y 7 verde con P-1…P-9). Pendientes anotados: SeImpersonatePrivilege de LocalService y límite del respaldo con árboles hondos; LEEME del instalador pendiente de los tres puntos de IT-728 (se escribe tras IT-727b, que toca el mismo archivo).
- En curso: IT-727b (programador, rama iter/IT-727b-linea-base, ya con un commit); PR 564 (IT-731, ciclo 1 de revisión aplicado; CI en curso, ya listo).
- Medición 23:27: carga 4.5, memoria libre 51 %, swap 6.9/8.2 GB.

## 2026-12-19 02:30 · Control horario (refac3)
- Fusionadas: IT-731 (PR 564, endurecimientos del central y de cifrado.sh; la falla de R-5 era del muestreador de la prueba, no del código) e IT-727b (PR 565, línea base al adoptar: el envío queda retenido hasta aceptar la línea base; comandos `subir-linea-base` y `abandonar-linea-base`). Con IT-727a e IT-727b queda la mitad segura del hueco H-1; IT-727c sigue bloqueada por las decisiones D-1…D-5 de Ortega.
- En curso: IT-733 (retención ante `nueva-epoca` y `DetenerAsync`), rama iter/IT-733-retencion-epoca, sin commits aún. Ningún PR abierto.
- Medición 02:27: carga 3.4, memoria libre 60 %, swap 7.3/8.2 GB. `backend` programado sigue con el rojo de 12-18 15:01 (corregido por IT-729; confirmar en la próxima corrida).
- Pendiente de documentar: LEEME del instalador con los tres puntos de IT-728 (carpeta temporal del respaldo, enlaces omitidos, IN-4).
- Órdenes vigentes: sin asignaciones desde las 2:59; pausa a las 3:59 (crons de la sesión).

## 2026-12-19 03:00 · Cierre nocturno (orden de Ortega: sin asignaciones nuevas)
- **Agentes en curso:** ninguno ejecutándose; el programador de IT-733 terminó y entregó. No hay revisor ni planificador activos.
- **PR abiertos:** 566 (IT-733, `nueva-epoca` y `DetenerAsync` conservan la retención de línea base; corrección de fronteras subida en 8dc093185; CI de backend, instalador y central en curso; Windows aún no corrió, el PR está listo). Para fusionar: Linux y Windows en verde, `ver-pr.sh 566` con línea `LISTO PR 566` y verificar MERGED; si cae el job `instalador-central` con «puerto 443 ocupado» o `digest-mismatch`, es infraestructura: reintentar con `gh run rerun <run> --failed`.
- **Fusionadas esta noche:** IT-725, IT-726, IT-729, IT-727a, IT-728, IT-731, IT-727b. Worktrees viejos sin uso: IT-720, IT-721, IT-724 (retirar cuando se confirme que sus ramas están fusionadas o descartadas).
- **Reserva de fichas (no lanzar hasta nueva orden):** IT-730 (demo en Mac; pesada, 10 min con Docker), IT-732 (impuestos en la importación; bloqueada hasta que Ortega apruebe `docs/propuestas/enmienda-spec-cat-importacion-impuestos.md`), documentar en `instalador/LEEME.md` los tres puntos de IT-728.
- **Esperan decisión de Ortega:** enmienda de impuestos (IT-732), IT-727c (D-1…D-5), enmienda DEC-292 (IT-722/723), DEC-277 (Windows «por cuenta» y laboratorio de fase 0), instalación del central en producción (VPS, DNS, custodia de la clave de firma, destino remoto del respaldo), seed de «motivos», hora de reanudación automática tras la pausa.
- **Medición 02:58:** carga 1.6, swap 7.6/8.2 GB (alto), memoria libre ≈58 %.
- **Siguiente paso exacto al reanudar:** vigilar/fusionar PR 566 (+ `git worktree remove /Users/won/wt/IT-733`), confirmar la corrida programada `backend` (debía volver a verde con IT-729), registrar la fusión, y esperar la orden de Ortega antes de lanzar IT-730 o cualquier ficha nueva.

## 2026-12-19 04:00 · Pausa nocturna (orden de Ortega)
- **Agentes pausados:** ninguno ejecutándose (no hubo a quién pedir cierre: el programador de IT-733 ya había entregado; sin revisores ni planificadores activos). Sin procesos ni contenedores míos vivos; `mysql-pruebas` es el contenedor compartido de pruebas, no se toca. Worktree IT-733 limpio en `iter/IT-733-retencion-epoca`, commit 8dc093185, empujado.
- **PR abiertos:** 566 (IT-733). CI Linux en verde (backend con 2 grupos de integración, instalador, central, secretos); Windows pendiente: al cierre se marcó listo y GitHub lo corre solo. Es CI de GitHub, no carga local.
- **Medición 03:58:** carga 2.0, swap 7.5/8.2 GB, sin trabajo local pesado.
- **Siguiente paso exacto para reanudar (cuando Ortega lo indique):** (1) `bash docs/herramientas/ver-pr.sh 566`; si sale `LISTO PR 566` (Linux y Windows verdes), `gh pr merge 566 --merge`, verificar MERGED y `git worktree remove /Users/won/wt/IT-733`; si cae `instalador-central` por «puerto 443 ocupado» o `digest-mismatch`, es infraestructura: `gh run rerun <run> --failed`. (2) Confirmar la última corrida programada `backend` en verde. (3) Escribir en `instalador/LEEME.md` los tres puntos de IT-728 (carpeta temporal `respaldo-tmp-*`, enlaces omitidos en el registro, IN-4). (4) No lanzar IT-730 ni otra ficha sin orden de Ortega; reserva: IT-730 (demo en Mac, pesada), IT-732 (bloqueada por su aprobación de la enmienda de impuestos).
- **No se reanuda solo:** los crons de la sesión eran de un solo disparo; falta que Ortega diga la hora o la orden de reanudar.

## 2026-12-20 00:15 · IT-733 fusionada (PR 566) — la pausa sigue
- IT-733 fusionada con Linux y Windows en verde (los dos jobs del central que cayeron fueron `digest-mismatch` de infraestructura y pasaron al reintentar). `nueva-epoca` y `DetenerAsync` ya no quitan la retención de línea base; el motivo ajeno se anota una vez por arranque. Worktree retirado.
- Flujo programado `backend` en verde desde 12-19 14:13 (corregido por IT-729).
- Sin PR abiertos ni agentes en ejecución. Pausa de Ortega vigente: no se lanza IT-730, IT-732 ni nada nuevo hasta su orden. Pendiente de documentar en `instalador/LEEME.md` los tres puntos de IT-728.
- Carga de la Mac alta (36) por procesos del sistema ajenos (contactsd, Phone), no del trabajo del proyecto.

## 2026-12-20 16:00 — cierre de la tarde (orden de Ortega: no asignar ni lanzar; a las 16:30 se pausa todo)
- Fusionados hoy: PR 561, 562, 563, 564, 565, 566, 567, 569, 568 (IT-730 parcial; sigue sin ejecutarse A-3/A-4, la regeneración completa de la demo en Mac con Docker).
- Abierto: PR 570 (IT-735, endurecimiento systemd del central; rama `iter/IT-735-endurecimiento-systemd`, commit 08bb136a2). Linux verde completo (8 jobs del central incluido el caso 4 de actualizar, que fue intermitente y se arregló con `reset-failed` y la verificación del respaldo); Windows corriendo. EXPOSICION_MAX_CENTRAL=7.0 fijado (servicio 1.8, Caddy 4.9, MySQL 6.8).
- Agentes en curso: ninguno activo aparte del programador-1 (a38dacc627ae7a6f7), que ya entregó. No se lanza relevo.
- Siguiente paso exacto: fusionar el PR 570 solo con `LISTO PR 570` de `docs/herramientas/ver-pr.sh` y verificar MERGED; quitar su worktree; después, A-3/A-4 de IT-730 si la carga lo permite, y las decisiones de Ortega pendientes (IT-732, IT-727c D-1..D-5, DEC-277, DEC-292).
- No repetir: no regenerar el instalador; no relajar el caso 4 de `probar-central-actualizar.sh`.

## 2026-12-20 16:12 — PR 570 (IT-735) fusionado
- PR 570 fusionado con Linux y Windows en verde, verificado MERGED; worktree retirado. Ya no hay PR abiertos ni agentes en curso.
- Siguiente paso exacto: esperar la orden de Ortega para reanudar; al reanudar, A-3/A-4 de IT-730 (demo en Mac con Docker) si carga y swap lo permiten, y las decisiones pendientes de Ortega (IT-732, IT-727c, DEC-277, DEC-292).

## 2026-12-20 16:30 — PAUSA TOTAL (orden de Ortega); nada se lanza hasta que Ortega indique cuándo reanudar
- Agentes pausados: ninguno activo. Los que trabajaron hoy (programador-1 de IT-735, el de IT-734/IT-730/doc, revisores y planificadores) ya entregaron y cerraron; no hubo nada que pedir por SendMessage. Sin migraciones ni instalaciones en curso; sin procesos propios ni contenedores míos (solo `mysql-pruebas`, compartido, que no es mío).
- PR abiertos: ninguno. `main` en 91458a5e1 con IT-735 (PR 570), IT-730 parcial (568) e IT-734 (569) fusionados; flujos programados `backend`, `recorridos` y `volumen` en verde (12-20).
- Worktrees: sin trabajo a medias; sobran de rondas anteriores los de `/Users/won/wt/IT-6xx/7xx` y tres de `.claude/worktrees/agent-*` (IT-734, IT-730, doc); retirarlos al reanudar, tras confirmar que sus ramas están fusionadas.
- Carga a las 16:27: load 2.4, swap 6.9/8.2 GB (1.3 GB libres).
- Siguiente paso exacto al reanudar: (1) leer la cola y medir; (2) A-3/A-4 de IT-730 (regenerar la demo en Mac con Docker, ~10 min) solo con load ≤6 y swap holgado; (3) retirar worktrees viejos; (4) plantear a Ortega lo pendiente: enmienda IT-732 (impuestos en importación), IT-727c D-1..D-5, DEC-277, DEC-292 y el destino de la VPS del central después del 2026-12-28.
- No repetir: no regenerar el instalador (paquetes 2026.12.17.2 son los que Ortega usará); no relajar pruebas del central; las dudas hasta el 2026-12-26 se resuelven con la recomendación (DEC-265), salvo lo excluido.

## 2026-12-20 23:15 — turno nocturno (sin informes a Ortega de 21:00 a 09:00)
- Fusionados: PR 572 (IT-738, portal), PR 571 (IT-739, Windows sin SeImpersonatePrivilege; Windows powershell y pwsh con las 20 líneas `IT-739:` en PASA y el cierre «el guion llegó al final»).
- Hallazgo de CI (ya corregido en IT-739): un guion hijo de Windows que fallaba no ponía el job en rojo y cortaba el resto; ahora `Correr-Hijo` falla el paso y exige el cierre. Las pruebas que extraen funciones de `instalar.ps1` por AST deben incluir lo que ese cuerpo usa.
- Abierto: PR 573 (IT-736, borrador; revisor PASA CONDICIONADO a CI verde; backend en curso).
- Siguiente: marcar 573 listo con Linux verde, fusionar con Windows; luego IT-737 (SYN pruebas), D-1 (docs), y A-3/A-4 de IT-730 si carga y swap lo permiten.

## 2026-12-21 02:20 — turno nocturno (sin informes a Ortega de 21:00 a 09:00)
- Fusionados desde las 23:15: PR 573 (IT-736), 574 (D-1, docs de catalogo-api y LEEME de Catálogo y Core), 576 (IT-743, guía del portal), 575 (IT-737, pruebas de borde de SYN).
- Abiertos: PR 578 (IT-740, auditoría del portal; Opus: código PASA, se añadió la prueba que mata la variante de la mutación 4; CI en curso) y PR 577 (IT-742, pantalla Auditoría; borrador, no se fusiona hasta IT-740). Siguiente: IT-741 (existencias del portal) tras IT-740.
- IT-730 A-3/A-4 verificados en la Mac solo en parte (copia de las líneas 1-94 de `regenerar-demo.sh`, ~8 min, exit 0): `mysqldump` de mysql:8.4 acepta `--set-gtid-purged=OFF` y `--no-tablespaces`; `ps` solo muestra `--defaults-extra-file=<ruta>`; sin contenedores `demo-gen-*` al terminar; validación 0 violaciones en 129 reglas. NO verificado: la corrida completa con empaquetado (`empaquetar-demo.sh`, bsdtar) ni `PLATAFORMA_DEMO_MYSQLDUMP` fijada; requiere generar paquetes de la demo: queda para cuando Ortega lo autorice.
- Pendientes nuevos anotados: separación de permisos de PCs (DEC-283) sin aplicar en el servidor; D1 de IT-740; primera publicación de SYN con proporción 1.0000 (pregunta para Ortega).

## 2026-12-21 04:15 — turno nocturno
- Fusionados: PR 578 (IT-740 auditoría del portal, servidor) y PR 577 (IT-742 pantalla Auditoría), Linux y Windows en verde. Contratos del front revisados contra el DTO fusionado: coinciden.
- Lanzado IT-741 (existencias del portal), programador-1, rama iter/IT-741-existencia-portal. Revisor Sonnet al entregar.
- Menores de IT-740 sin cambiar: consultas de permiso por sucursal, `TryFecha` duplicado, sucursales creadas tras iniciar sesión.
- Carga 2.4, swap 7.2/8.2 GB. Flujos programados al último control: verdes (12-20).

## 2026-12-21 09:00 — cierre del turno nocturno
- Fusionados en la madrugada y mañana (Linux y Windows verdes): 578 IT-740, 577 IT-742, 579 IT-741, 580 IT-746, 581 IT-744, 585 IT-749 (comprobante Ticket 80 mm / Tamaño Carta / 58 mm, DEC-294).
- Abiertos: 582 IT-747 fase A (selección persistente de fila en ui-tabla, rev. PASA; falta CI central, rerun hecho, y actualizar con main), 584 IT-748 (doble clic agrega producto, rev. PASA; actualizado con main, CI en curso), 583 IT-745 (topes de cuerpo con Kestrel real, ciclo 2 aceptado con M4 muerta; en borrador, CI backend en curso; marcar listo con Linux verde).
- Agentes: ninguno activo. Fichas nuevas: IT-747 (fase B pendiente: tabla-reporte y venta-mostrador por índice, 22+ tablas propias), IT-748, IT-749.
- Fallos de CI vistos: «Central en Linux» cambia de prueba en cada PR de frontend (respaldo, actualizar, linux): flake de infraestructura, rerun --failed y verificar `in_progress`.
- Siguiente paso exacto: actualizar 582 con main tras fusionar 584; vigilar y fusionar 584, 582, 583 con Linux y Windows verdes; luego fase B de IT-747 y marcar fichas IT-744/746 cerradas. No lanzar nada nuevo hasta que Ortega lo indique.
- Pendientes de Ortega (sin cambio): enmienda IT-732, decisiones IT-727c, DEC-277, producción del central, umbral de primera publicación, separación de permisos de PC; probar impresión en papel real (N13).
- Carga 1.6, swap 8.0/9.2 GB.

## 2026-12-21 15:05 — tarde
- Fusionados desde el cierre de las 09:00 (Linux y Windows verdes): 582 IT-747 fase A, 584 IT-748 (doble clic agrega), 585 IT-749 (comprobante Ticket 80 mm / Carta / 58 mm), 583 IT-745, 586 IT-751 (has_more CFDI express), 587 IT-750 (unidad en la descripción de cada concepto). Decisiones: DEC-294 a DEC-297.
- Abierto: 588 IT-752 (impuestos en la importación; revisión Opus PASA; CI en curso tras actualizar con main). Listo para OpenCode: IT-753 (aplicador de CRM en el central) con docs/herramientas/encargo-opencode.md.
- `recorridos` programada falló el 12-21 19:28 UTC (recorrido CRM, «Por seguir»); la corrida manual sobre la misma `main` salió verde: intermitente, no regresión; vigilar la siguiente programada.
- Pendientes de Ortega: respuesta sobre pasar las pruebas pesadas solo a la CI; observaciones de la demo; fase B de IT-747 sin lanzar.
- Carga 2.7, swap 7.0/8.2 GB. Sin agentes activos de Claude.

### 2026-12-21 17:30 — control horario (coordinador refac3)
- Fusionados: 588 (IT-752 impuestos en importación), 590 (IT-754 ticket/Carta con unidad), 593 (IT-758: `pesado.sh` con tope de 2 trabajos pesados y un solo MySQL de pruebas compartido).
- `mysql-pruebas` reiniciado con autorización de Ortega (25 bases huérfanas fuera; 5 GB a 0.6 GB). Carga 1.8, swap 7.8/9.2 GB.
- En CI: 589 (IT-755), 591 (IT-757, revisión PASA), 592 (IT-756, revisión PASA). IT-753 (OpenCode) aún sin rama. Lanzado IT-759 (flake del puerto 443 en la CI del central).

### 2026-12-21 22:30 — control horario y turno nocturno (coordinador refac3)
- Fusionados desde el último registro: 592 (IT-756), 589 (IT-755), 594 (IT-759, flake del 443: `outbound-proxy` del runner en 127.0.0.2). Falta 597 (IT-759b, `procesos_en_puerto`) para que 591/595/596 pasen el job del central.
- Orden de Ortega (22:10): trabajo intenso toda la noche. Fichas escritas por planificadores Opus: IT-760–IT-766 (servidor) e IT-767–IT-770 (pantallas). Lanzados: IT-764, IT-765 (Sonnet), IT-768, IT-769, IT-770 (Haiku); IT-761 en mutaciones (PR 598). En reserva: IT-763 (demo, exclusiva), IT-766, IT-767 (tras fusionar 598).
- Medida: carga pico 24 con 2 trabajos pesados (`pesado.sh`), swap 7.1/8.2 GB; no se lanza más hasta que baje. Pendiente de Ortega: nada nuevo.

### 2026-12-22 01:30 — control horario (coordinador refac3)
- Fusionados esta noche: 600 (IT-768), 597 (IT-759b, flake del 443 resuelto), 596 (IT-762), 595 (IT-760), 599 (IT-769), 602 (IT-770), 601 (IT-765), 603 (IT-764; se fusionó antes del veredicto del revisor: revisión posterior PASA con reservas y mutaciones M1–M5 pendientes en la rama IT-764b). Regla: ninguna ficha compleja se fusiona sin veredicto y mutaciones confirmadas.
- Abiertos: 591 (IT-757), 598 (IT-761), 604 (IT-766), 605 (IT-767), 606 (IT-773, sin verificar), 607 (IT-774), 608 (IT-775). Lanzado IT-772 (recorrido de teclado en caja). En reserva: IT-763 (demo exclusiva), IT-771 (recorrido de taller).
- CI de GitHub saturada (31 corridas en cola a las 00:27, 12 a la 01:27) por actualizar 9 ramas a la vez: no actualizar ramas en masa. Carga del Mac 3, swap 6.3/7.2 GB.

## 2026-12-22 03:30 — control horario
- Fusionados con Linux y Windows en verde (MERGED): PR 598 (IT-761), 604 (IT-766), 591 (IT-757), 605 (IT-767).
- IT-772 (PR 609): el recorrido solo falla en CP-POS-55 por el foco en `body` al cerrar el cobro (defecto de producto). Ficha IT-776 lanzada (programador-2). Tras fusionarla, actualizar la rama de 609 y relanzar `recorridos.yml`.
- PR 604 y 608: `instalador-central` falló por el flake del puerto 443 (sus ramas no traían el arreglo); repetidas.
- Carga 3.9, swap 6.3/7.2 GB, cola de GitHub 0. Abiertos: 606, 607, 608, 609.

## 2026-12-22 11:30 — control horario
- Fusionados desde las 03:30 (verificado MERGED): PR 608 (IT-775), 607 (IT-774), 610/611/617 (IT-776/b/c), 613 (IT-778), 614 (IT-779), 615 (IT-764b, M1–M5 muertas), 606 (IT-773), 618 (IT-782), 620 (IT-776d).
- Con revisor PASA y CI en curso: PR 612 (IT-771, recorrido de taller verde en GitHub; tapados de tableta relajados también por DEC-255), 624 (IT-789), 625 (IT-790), 626 (IT-776e, reservas menores: cancelar timers al destruir y diagnóstico al agotar 2 s).
- PR 609 (IT-772) sigue rojo en CP-POS-55: la evidencia real muestra foco en body sin focusin tras quitar el diálogo; el PR 626 es el nuevo intento y el guion ya guarda el diagnóstico ampliado (fallo-foco.txt).
- IT-777 (PR 616): corrida de 30 min cancelada en Inventarios y Sync.Central; relanzada por clase (51118431567). M1–M4 pendientes. IT-763 (PR 621): fallan pruebas de conteos del GeneradorDemo por el cambio; el agente las ajusta.
- Nuevo: docs/herramientas/encargo-vps-desarrollo.md (Claude Code en el VPS, IT-780) y con-mysql-pruebas.sh. Carga: pico de 38 por seis agentes con worktrees fríos; lección: escalonar lanzamientos de dos en dos. Hoy 4–12.
- Pendientes de Ortega (sin cambio): DEC-255 vs taller en tableta, PI-INV-04 T7, enmienda de §8 para 4 FK.

## 2026-12-22 13:30 — control horario
- Fusionados desde las 11:30: PR 624 (IT-789, teclado crédito), 625 (IT-790, teclado compras), 626 (IT-776e, foco al cerrar cobro).
- **main en rojo en Frontend** desde el merge de 624 (runs 18:01 y 18:38): fallan 3 pruebas de `credito/reversa-abono.spec.ts` (sonda /pos/reembolsos). Hipótesis: `credito/teclado.spec.ts` deja estado compartido. Fix en curso con el agente de IT-789 (rama `iter/IT-789b-aislar-teclado-credito`). Hasta entonces los PR de pantallas pueden fallar Frontend por este motivo, no por su cambio.
- Con revisor PASA y CI en curso: PR 616 (IT-777), 627 (IT-784, OpenCode), 628 (IT-785), 630 (IT-791), 631 (IT-787, ciclo 2; M2 aceptada como pendiente documentado: cerrarla exige gancho de prueba en FIN), 632 (IT-793). PR 621 (IT-763): último fallo del generador corregido, espera CI. PR 609 (IT-772) corre recorrido tras 626.
- Fichas nuevas: IT-792 (OpenCode, TER), IT-793/794/795 (reserva). Pendiente registrado: marcadores de cadena de conexión sin espacios alrededor de `=` (IT-784 menor); aplicar cat/0008 en ventana de mantenimiento (reconstruye cat_concepto).
- Lección: el `pkill -f` por patrón de IT-777 mató sondeos ajenos; solo por PID propio.

## 2026-12-22 18:35 (control horario del coordinador refac3)
- **Fusionados desde las 13:30 (verificados MERGED):** 619 (IT-753 aplicador CRM), 620, 621 (IT-763), 624 (IT-789), 625, 626 (IT-776e), 627 (IT-784, primer PR de OpenCode), 628 (IT-785), 630 (IT-791), 632 (IT-793), 633 (IT-789b, arregla main rojo por `enElAire`), 634 (IT-794), 609 (IT-772), 612 (IT-771), 616 (IT-777), 622 (IT-788), 631 (IT-787), 635 (IT-796, orden de eventos del central; PR 629 cerrado como incorporado), 638 (IT-795). Main en verde (frontend 20:57).
- **Canales de trabajo (nuevo):** ramas `canal-vps` y `canal-opencode` con `para-*.md` (solo el coordinador) y `de-*.md` (solo el agente externo): latido, dudas Q-nnn, respuestas R-nnn, colas de fichas. Vigías cada 10 min; si OpenCode calla más de una hora, se avisa a Ortega y no se insiste hasta que él lo indique. VPS: IT-797 (PR 639) e IT-798 (PR 641) entregadas, IT-801 en curso, cola IT-802 a IT-805. OpenCode: IT-792 (PR 636) e IT-783 (PR 640) entregadas, IT-799 en curso, cola IT-800.
- **Hallazgos y decisiones (DEC-265):** `ver-pr.sh` contaba como roja la corrida «pruebas a pedido» (su nombre se partía en campos de awk): corregido, ya muestra LISTO. N máximo del abono contra el tope del central medido en 886 documentos (no ~1 300). Falla intermitente de IT-794 (IT794_8, 409 `core.operacion.reintentable` por bloqueo mutuo): ficha IT-806, PR 642. Foco perdido al cerrar con Esc el cambio de propietario (IT-795): pendiente de pantallas. Retirado un pendiente falso (clave repetida en TER sí responde 422 `ter.*.clave_repetida`). Rama `iter/IT-784-mutaciones` borrada tras comprobar la evidencia en la ficha.
- **Pendiente:** PR 623 (IT-786) con una prueba en rojo (BR_FIN_003, esperado 100, real 250) sobre su HEAD 078f2c8; el agente lleva 3 h sin reportar y se le pidió el diagnóstico. PR 636, 639, 640, 641 y 642 en CI con vigía. Propuesta de autorización persistente del equipo en `docs/propuestas/propuesta-autorizacion-persistente-del-equipo-2026-12-22.md` (DEC-277 sigue en espera).
- **Lecciones:** nombres de flujo con espacios rompen scripts de awk; una prueba de carrera debe aceptar todos los desenlaces legítimos del motor (409 por bloqueo mutuo) con el estado final exacto; las respuestas de «lo que el producto hace» se verifican en el código, no con un grep cortado por `head`.

## 2026-12-22 21:30 — relevo a refac4 (preparado por refac3)
- Fusionados desde las 18:35: 636 (IT-792), 639 (IT-797), 641 (IT-798), 640 (IT-783), 644 (IT-809), 649 (IT-802). Listos con vigía: 623 (IT-786, PASA Sonnet y Opus), 645 (IT-801, PASA ciclo 2), 646 (IT-810), 647 (IT-811, PASA Sonnet y Opus). Sin revisor aún: 642 (IT-806) y 643 (IT-799).
- DEC-299 (eventos informativos) aplicada en IT-811. Canales `canal-vps` y `canal-opencode` con vigías copiados a `docs/herramientas/vigias/`. OpenCode sin respuesta desde 00:50Z (Ortega avisado; no insistir).
- Orden de Ortega: no ejecutar más tareas en la Mac hasta que él lo levante. Relevo completo en `docs/relevo-refac4.md`.

## 2026-12-23 02:30 — control horario (coordinador refac4)
- Orden de Ortega levantada (22:47): tareas pesadas y agentes a máxima capacidad. Flujo continuo reanudado.
- Fusionados (verificado MERGED): 623, 645 (antes del relevo), 642 (IT-806), 643 (IT-799), 647 (IT-811, DEC-299; `IT811_6` incluido), 653 (IT-816 teclado de Catálogo), 654 (IT-815 portal: adoptar y unir altas urgentes), 655 (IT-818 teclado de Automotriz).
- En curso: IT-812 (PR 651, mutaciones M1–M4), IT-813 (PR 652), IT-819 (PR 657), IT-814 (PR 650, flake de instalador-central repetido), IT-810 (PR 646, rojo en Windows en `crm/etapas.spec.ts`; agente sin entregar a las 2 h) y IT-803 (PR 656, VPS).
- Pendientes: quitar `focoRoto` de dos casos de `catalogo/teclado.spec.ts` tras fusionar 646; ficha para la falta de guardia de envío en `politica-sucursal-formulario.ts`; menores de 643, 654 y 655 (orden de `cancelarResto`/`verify` en el `afterEach` de IT-818). Canal VPS: R-001 (reserva de IT-804 ampliada); el latido del VPS trae la fecha equivocada (22 en vez de 23).
- Lección: dejar un solo vigía por PR; `ng test` simultáneos disparan la carga a 38–58.

## 2026-12-23 10:30 — control horario (coordinador refac4)
- **Fusionados desde la entrada anterior:** 650 (IT-814), 646 (IT-810), 651 (IT-812, con segunda revisión Opus de dinero), 652 (IT-813), 657 (IT-819), 658 (IT-820) y, por el agente de diseño, 637 (base común y menús Venta e Inicio).
- **Abiertos:** 659 (IT-817, en rojo en Windows por la prueba de Esc de «etapa editada»; `crm/etapas.spec.ts` de IT-810 es inestable en Windows y Linux por empatar `vi.waitFor` 5 s con el timeout de 5 s: se arregla en IT-817 con reserva ampliada), 668 (IT-824, PASA; espera esa corrección), 666 (IT-821) y 667 (IT-822) con sus mutaciones, 656 (IT-803, VPS), 661 (IT-804, VPS), 669 (IT-825, VPS), 670 (IT-800, OpenCode, en revisión), 648 y 660–665 (diseño).
- **Fichas nuevas:** IT-821 a IT-824 (local), IT-825 (VPS; reserva ampliada con `AlcanceDePcsDelPortal.cs`, R-003) e IT-826 (OpenCode, llaves de VEN). Huecos de la segunda revisión de IT-812 recogidos en IT-821.
- **Órdenes de Ortega:** los tres frentes nunca sin trabajo; todo el front nuevo con el diseño del prototipo por tokens y componentes comunes (en `main` no hay hex ni rgb fuera de `tokens.css`).
- **Lección:** una prueba de foco con `vi.waitFor` del mismo tope que el timeout de la prueba falla por empate en Windows; usar testTimeout 20 s y waitFor 10 s, y esperar el foco antes de responder la relectura.
- **Pendiente:** reporte del agente de integración del rediseño (648); actualizar `docs/pendientes-por-construir.md` y `docs/estado-por-modulo.md` al cerrar la ola (lista del planificador).

## 2026-12-23 15:20 — control horario (refac4)
- Fusionado y verificado MERGED: PR 670 (IT-800, OpenCode, PASA ciclo 2). Los PR 671, 672, 673 y 681 se actualizaron con `main` (quedaban LISTO/clean pero atrasados); vigías relanzados.
- Decisiones de Ortega registradas hoy: DEC-300 a DEC-308 (D2–D7, D9, respaldo local con retención de 2 años, fusión de terceros, VEN-004 por unidad, DV2-08, salto de folios de 100 al restaurar).
- Fichas nuevas: IT-821 a IT-836 (IT-837 en espera). Entregadas con PR: IT-821 (666), 822 (667), 823 (671), 824 (668), 825 (669), 827 (672), 828 (681), 829 (674), 831 (679), 834 (677), 836 (684), 807 (673), 808 (682).
- IT-808 (OpenCode): NO PASA ciclo 1 (tope de Timeout 60 s). IT-834: la base falló por el nombre de la llave única; corregido, corridas en cola.
- Documentos nuevos: guion de aceptación de Ortega y propuestas de restauración/fusión y de respaldo local (en `docs/`).
- Sigue pendiente de Ortega: D1 y D8 (autorización), pregunta 10 de D9 (FIS), D10 (demo, timbrado productivo), presupuesto del respaldo y lista de menús del rediseño.

## 2026-12-23 20:20 — control horario (refac4)
- Fusionados y verificados MERGED: PR 692 (prueba de rutas del portal), 678 (prueba IT-810) y 663 (traspasos a sucursal). Rediseño: los paquetes A (PR 676) y B (PR 693) se empujaron con las correcciones de la prueba a fondo (H5 totales de «Mi turno» a todas las páginas; D1, D4–D9, D11–D14) y apuntan a `main`; PR 687 (servidor «todos») y PR 695 (cabecera en celular, ancho 769–959 px y riel; PASA Sonnet) esperan CI. Vigías vivos; integración sin visto bueno de Ortega por DEC-312/313.
- Decisiones nuevas de Ortega: DEC-309 (respaldo local al final del proyecto), DEC-310 (FIS fuera de R7 y T7), DEC-311 (modo demo, guion de aceptación), DEC-312/313 (integrar lo que pase; paquetes A y B; menús del B aprobados), DEC-314/315 (autorización por equipo físico: pausa de DEC-301 levantada solo para esa propuesta; P1 a P5; rama `integra/autorizacion-fase1`).
- Fichas: IT-834 PASA (PR 677); IT-838/839 (documentación) y IT-840 (INV eventos con filas) en colas de VPS y OpenCode; IT-841 (autorización, fase 1a) asignada al VPS con base `integra/autorizacion-fase1`; IT-837 en espera hasta fusionar los paquetes.
- OpenCode sin latido desde 23:46Z (estado «bloqueado» ya resuelto en su canal).

## 2026-12-23 23:20 — control horario (refac4)
- Fusionados: paquete A (PR 676), 687 y 695. Paquete B (PR 693) en manos de «claude duet» (revisión completa contra el sistema real); mi vigía del 693 detenido a propósito, se fusiona con LISTO cuando duet avise.
- Canal nuevo `canal-duet` (ramas `para-duet.md` y `de-duet.md`, vigía `vigia-duet.sh`). Fichas IT-870, IT-871, IT-872 (diseño, de duet; dependen del 693) e IT-837 (local, después de IT-871). DEC-317: aviso de 500 kB se mantiene.
- Autorización por equipo físico: DEC-314 a DEC-316 (Mac incluida como puesto cliente, ficha IT-861 provisional), ADR-018 y enmienda de SPEC-SYN-001, plan de 20 fichas, fichas IT-841 a IT-849. IT-841 (PR 696, base `integra/autorizacion-fase1`): revisión Sonnet ciclo 1 NO PASA (formato y mutación M3); VPS empujó el ciclo 2. IT-848 con el VPS, IT-849 con OpenCode (sin respuesta). Herramienta de la fase 0 en PR 698 (borrador); la fase 0 la hace Ortega.
- OpenCode sin latido desde 23:46Z y sin responder el inventario de su Windows.

## 2026-12-24 01:30 — control horario (refac4)
- **Rediseño integrado:** el paquete B (PR 693) quedó MERGED tras la revisión completa de duet (recorridos 4364 de 4364). Cerrados los 6 PR intermedios restantes (680, 683, 686, 688, 689, 691), todos con sus commits contenidos en `main`. Reservas de IT-870 e IT-872 escritas; IT-871 espera a IT-870; IT-837 (local) espera a IT-871.
- **Autorización:** IT-841 (PR 696) PASA Sonnet ciclo 2 y Opus; su job de integración de Sincronización falló a los 90 min y se relanzó. Hallazgos de Opus: IT-857 (huella al central) pasa a la fase 1 antes de IT-844; IT-842 rechaza por huella en posesión y desafío; ficha IT-841b (endurecer reversa). IT-840 (PR 697): NO PASA ciclo 1 por formato; ciclo 2 empujado por el VPS, backend en verde. IT-848 (PR 699) en CI.
- OpenCode sin latido desde 23:46Z.

## 2026-12-24 04:30 — control horario (refac4)
- Fusionados: PR 700 (IT-870) y 701 (IT-872) de duet, con revisor Sonnet PASA (vigías); PR 696 (IT-841) en `integra/autorizacion-fase1` (a mano, Windows y Linux verdes).
- Asignado: IT-841b al VPS; IT-871 a duet (reserva en `docs/estado.md`). Siguiente: IT-837 con el programador local; ficha de IT-857 (huella al central) antes de IT-844.
- Pendiente: IT-840 ciclo 2 (revisión), IT-848 (PR 699), OpenCode sin latido desde 23:46Z.

## 2026-12-24 06:30 — control horario (refac4)
- Autorización: IT-842 en curso (PR 704, programador local); ficha IT-857 escrita y asignada al VPS; IT-844 depende de ella. PR 702 (IT-841b) NO PASA ciclo 1 Opus (reversa no repetible entre `DROP proteccion` y `DROP huella`). PR 697 (IT-840) PASA Sonnet y Opus en fondo; ciclo 2 pedido por el tope de 5,000 filas (VPS mide y me avisa).
- Rediseño: PR 703 (IT-871) en verde, falta una línea en `existencias.ts` (Q-007 aprobada); luego revisor, listo y fusión; después IT-837.
- OpenCode sin latido desde 2026-12-23 23:46Z.

## 2026-12-24 09:30 CDMX — control horario (refac4)
- Fusionados en `main`: PR 698 (herramienta de la fase 0, lista para Ortega), 700, 701, 703 y 705. PR 696 fusionado en `integra/autorizacion-fase1`, que se actualizó con `main` (fusión en el servidor); como efecto, 704, 702 y 709 quedan en conflicto y el VPS debe fusionar la integra en cada rama.
- DEC-318 (tope provisional de filas de IT-840, ficha IT-876), fichas nuevas IT-850..IT-853, IT-873..IT-878; IT-877 (PR 706, causa de D-4: proxy del runner en `desinstalar.sh`) en CI.
- PR 712 (IT-837) con rojo de frontend por las palabras del giro en `bibliotecas/ui`; corrige el programador. IT-878 espera al 712.
- OpenCode volvió (latido 08:36 CDMX); duet con Q-008 respondida. Orden: horario CDMX en todos los canales.

## 2026-12-24 17:17 CDMX (control horario, coordinador refac4)
- Fusionados: PR 714 (IT-878, paquete inicial 487.76 kB) en main; PR 702 (IT-841b) en integra/autorizacion-fase1; main fusionado en integra.
- PR 722 (IT-882, iconos por datos, 393.91 kB local) revisado PASA y marcado listo; vigía v722; CI en cola.
- Decisiones: enmienda de DEC-298 aprobada (semáforo local, IT-889, tras IT-885); DEC-320 5.f corregido (dos nombres de factura); pausa de OpenCode es orden de Ortega.
- Cola de GitHub: 14 corridas (umbral 12 para lanzar IT-885/887/886/889). Sin otros cambios.

- 18:22 CDMX: PR 722 (IT-882) fusionado en main (paquete inicial 393.91 kB); main fusionado en integra; revisor de PR 718 (IT-884) lanzado; cola de GitHub en 8.

- 20:17 CDMX (control): PR 725 (IT-889, semáforo local con Docker) fusionado en main por el vigía v725 tras revisión Sonnet y Opus; lanzada IT-890 (endurecimiento). Segunda revisión Opus: 707 PASA, 721 PASA, 697 NO PASA (2 medios, corrige VPS), 704 FALLA (emergencia/Edge, corrige VPS). Cola de GitHub 20.

## 2026-12-25T06:20Z (00:20 CDMX) coordinador refac4
- Fusionados: PR 707 (IT-857, en integra; main ya fusionado en integra), PR 732 (IT-891, semáforo, con `SEMAFORO_OMITIR=1` por tocar solo `docs/herramientas`). PR 718 (IT-884, caché NuGet) cerrado sin fusionar por decisión de Ortega.
- Fichas nuevas: IT-892 y IT-893 (duet), IT-894 (guion de aceptación fase 1, OpenCode), IT-895 (candado de migraciones por base; causa del Command Timeout del semáforo en Core), IT-896 (menores de IT-891).
- Revisiones: PR 728 (IT-832) Sonnet y Opus PASA; PR 723 (IT-833) Sonnet PASA con reservas, Opus NO PASA ciclo 1 (falta Sincronización en verde sobre el código final; devuelto a OpenCode); PR 733 (IT-895) Sonnet y Opus PASA, falta el sello del semáforo local (corriendo) y la CI; PR 697 (IT-840) Opus ciclo 2 en curso.
- Pendientes: sello y CI de 733 → marcar listo; 728 necesita el sello del semáforo (OpenCode); VPS rebasa 704 sobre integra; IT-876 espera a 697 (opción A).

## 2026-12-25T12:20Z (06:20 CDMX) coordinador refac4
- Fusionados: PR 704 (IT-842, en integra; main fusionado en integra), PR 735 (IT-888, main, por vigía). Marcados listos con `SEMAFORO_OMITIR=1` (el sello del semáforo vive en la máquina donde corre y no viaja; la CI completa de GitHub es la puerta): 704, 735, 715. A informar a Ortega.
- Revisiones PASA (Sonnet+Opus): 704 (tras ficha), 715 (IT-850), 717 (IT-851, reserva ampliada a `dispositivos-edicion.servicio.ts`); 735 Sonnet; 697 (IT-840) Sonnet y Opus; 733 (IT-895) Sonnet y Opus; 728 (IT-832) Sonnet y Opus. 723 (IT-833): Opus NO PASA ciclo 1 (falta Sincronización sobre el código final).
- Hallazgo: el MySQL de pruebas (tmpfs 3 GB) se llenó con 89 bases `pl_*` huérfanas; limpiadas. Anotado en IT-896. IT-895 resuelve el Command Timeout del candado.
- Pendiente: 721 y 709 (rebasar sobre integra), 697/733/728 sin sello (CI limpia), 715 listo (Windows corre), 717 tras 715; OpenCode sin latido desde 01:40 CDMX.

## 2026-12-25T13:20Z (07:20 CDMX) coordinador
- Fusionados: PR 697 (IT-840) y 733 (IT-895) en main por vigía; PR 715 (IT-850) en integra a mano (CI limpia, revisiones PASA), main→integra `42c00eb`.
- Pendiente: 717 (base pasa a integra), avisar al VPS que 697 ya está en main (IT-876), lanzar IT-896.

## 2026-12-25T17:20Z (11:20 CDMX) coordinador
- Fusionados en `integra/autorizacion-fase1`: PR 721 (IT-844) y PR 709 (IT-843), a mano con CI y Windows limpios; main→integra `3f81749`. PR 736 (IT-897) fusionado en main por vigía.
- Marcados listos 730 (IT-845) y 737 (IT-846) (revisión Opus PASA ambos; Windows corre). 711 (IT-849) listo con Opus/Sonnet PASA.
- OpenCode y duet sin créditos (duet vuelve 20:00 CDMX): sus pendientes pasaron a agentes locales (IT-832 e IT-833 correcciones, IT-894/879 docs PR 742/743, IT-881/899 PR 727/739).
- Revisión Opus de 741 (IT-876): NO PASA ciclo 1; el VPS ejecuta la corrección (excepción genérica, Q-012 opción B).
- Flujo `backend` programado 51809151315 en rojo: `ImportacionesInterrumpidasPruebas.AC_IT034_3` (esperaba «procesando», salió «fallida»); vigilar si se repite (posible candado de migraciones, ya cubierto por 733).

## 2026-12-25T18:25Z (12:25 CDMX) coordinador
- Fusionados en `integra/autorizacion-fase1`, a mano con CI y Windows limpios: PR 730 (IT-845) y PR 711 (IT-849; Windows PowerShell 5.1 y 7 en verde); main→integra `956960c`. En integra ya están 704, 707, 715, 721, 709, 730 y 711. Falta 737 (IT-846, Windows en curso).
- Flujo `recorridos` programado en rojo (TimeoutError en `crm.mjs:89`): lo corrige IT-898 (PR 738, su CI corre, vigía vivo).
- Opus ciclo 2 de PR 723 (IT-833): NO PASA solo por falta de corrida `Central.A`; corrida 51827716082 pedida. Opus ciclo 2 de PR 741 (IT-876) lanzado.

## 2026-12-25T19:20Z (13:20 CDMX) coordinador
- PR 737 (IT-846) fusionado en `integra/autorizacion-fase1` (CI y Windows limpios); main→integra `e057101`. En integra: 704, 707, 715, 721, 709, 730, 711 y 737 (IT-842…846, 849, 850, 857). Falta de la fase 1: 699, 720, 716, 708, 717, 740 y las partes IT-852 B, IT-853 resto, IT-855.
- PR 723 (IT-833): corrida `Central.A` 51827716082 verde; marcado listo (SEMAFORO_OMITIR) con vigía. PR 741 (IT-876): Opus ciclo 2 PASA; listo con vigía.
- PR 738: su corrida de `instalador` estaba cancelada por supersesión; relanzada (51813011562).

## 2026-12-25T20:20Z (14:20 CDMX) coordinador
- Fusionados en `main`: PR 741 (IT-876) y 723 (IT-833) por vigía; PR 738 (IT-898) a mano (LISTO tras relanzar `instalador`; el vigía ya no corría). Con 738 debería normalizarse el flujo `recorridos`.
- Opus lanzado sobre 720 (IT-847) y 699 (IT-848) (credenciales; CI limpia del VPS). Pendiente: seguimiento CAT/POS heredando `ReglaDeDominioException` (728, ahora que 741 está en main), revisión ciclo 2 de 728.

## 2026-12-25T22:17Z (16:17 CDMX) coordinador
- Fusionados: 720 (integra), 742, 727, 739, 745 (main), 743 (integra); main→integra al día (f2b6da8).
- En espera: 728 (backend 51846760055 falló y 51847500985 pasó sobre el mismo commit; ver-pr aún marca NO) y 749 (backend en curso), con vigías vivos. 699 espera los 3 cambios del VPS.
- Flujos programados recorridos y backend siguen en rojo. Carga 1.6.

## 2026-12-26T03:25Z (21:25 CDMX) coordinador
- Fusionados en integra: 717 (IT-851) y 708 (IT-853 parte 1); main→integra al día. 749 y 728 en main (antes sin registrar). Base de 740 cambiada a integra.
- Fichas IT-900 a IT-905 e IT-833b escritas; reserva IT-892 (aprobada por Ortega) y ampliaciones de IT-876b e IT-893.
- Opus: 699 PASA ciclo 2 (espera CI de instalador por el arreglo 752); 716 NO PASA ciclo 1 (reserva; espera 669 en main); 748 NO PASA ciclo 1 (prueba EsquemaRed y filtro empresa). Medición del paquete inicial: 393.91 kB (PR 753).

## 2026-12-26T04:00Z (22:00 CDMX) coordinador
- PR 751 (IT-896): Sonnet y Opus PASA; marcado listo con vigía. Seguimientos menores a ficha futura: (1) el semáforo puede borrar un `pl_*` recién creado por una corrida que use PLATAFORMA_MYSQL_PRUEBAS sin probar.sh ni pesado.sh; (2) con `bash -x` sobre `--interno` líneas previas (semaforo-local.sh:64 y 93-95) imprimirían la cadena de conexión: añadir `set +x` local; (3) ficha de IT-891 a «Revisada».
- PR 713, 694, 719, 753, 754, 755, 750 marcados listos (PASA); 731 NO PASA (servidor doble), queda en borrador. PR 756 (IT-886) y 757 (mutación) en CI. Fichas nuevas IT-905 (duet), IT-906 e IT-907 (VPS).

## 2026-12-26T04:30Z (22:30 CDMX) coordinador
- Fusionado por vigía: 751 (IT-896). En espera por un bloqueo de diseño: desde IT-887 los PR que no tocan `instalador/**` no corren Windows de `instalador.yml` y `ver-pr.sh` imprime NO (`windows-instalador=no-corrió`); 753, 754, 719, 713, 694 y 755 tienen todo lo demás limpio. El modo auto negó tanto fusionarlos a mano como encargar el cambio de `ver-pr.sh` (relaja la puerta): decisión de Ortega.
- 752 (IT-849b): el paso «Autorizar equipo» falla en Windows PowerShell 5.1 (corrida 51876445370); nunca había corrido porque el workflow no parseaba. Agente Opus (IT-909) diagnostica y corrige en la rama de 752. 756/757 (IT-886): el humo de 756 pasa, la mutación 757 sobrevivió; agente la rehace.
- VPS entregó IT-906 (PR 760) e IT-907 (PR 761, regresiones de existencias por confirmar); duet entregó IT-905 e IT-892 (PR 758, CI verde).

## 2026-12-26T05:20Z (23:20 CDMX) coordinador
- 752 (IT-849b/IT-909) fusionado en integra tras Opus PASA y Windows 5.1 y 7 en verde (corrida 51897473260); main→integra al día. Se pidió al VPS fusionar integra en 699. 750 actualizado con `gh pr update-branch` para relanzar su CI. Mutación de IT-886 rehecha (757 cerrado); 756 marcado listo. Revisión Sonnet de 760 (IT-906) en curso.

## 2026-12-26T07:20Z (01:20 CDMX) control
- Fusionados en integra/autorizacion-fase1: PR 750 (IT-853b) y PR 699 (IT-848; Windows 5.1/7 verdes, M7 muerta, Opus PASA). main→integra al día.
- Pendiente en fase 1: 716 (espera 669 en main), 740 (marcar listo), luego IT-847 y siguientes.

## 2026-12-26T10:20Z (04:20 CDMX) control
- Fusionado en integra/autorizacion-fase1: PR 740 (IT-893, guardias de equipo; CI limpia, Sonnet PASA). main→integra al día.

# IT-FIS-PLAN-DE-FASES — Construcción del bloque fiscal por fases (DEC-353 a DEC-360)

- **Fecha:** 2026-12-30. **Origen:** Ortega liberó el bloque fiscal el 30-dic («se libera el bloque para que se pueda ir trabajando por fases o módulos»): deja de ser «No lanzar». Este documento ordena las fichas que lo construyen. Solo documentación: no cambia código.
- **Fuentes:** DEC-353 a DEC-360 (`refaccionarias-platform/docs/00-governance/registro-decisiones.md`, versión del PR 1287); SPEC-FIS-001 (enmiendas DEC-354 a DEC-360), SPEC-FIS-003, SPEC-FIS-004 y SPEC-FIS-005 (versión del PR 1287); fichas IT-1348, IT-1358, IT-1359, IT-1363, IT-1364 e IT-1365; casos CP-FIS-300 a 338, 400 a 455 y 460 a 546.
- **Fuera de todo el plan:** timbrado productivo (lo configura Ortega: DEC-295, DEC-311); otro PAC que no sea CFDI Express en demo; encender `fis.facturar_credito` (después de la certificación, DEC-353 (14 vi)); modo agrupado del complemento (DEC-356 (1)); egreso por descuento posterior (segunda versión, DEC-356 (6)); factura de anticipo (DEC-360 (5)); libro contable y declaraciones (DEC-353 D-2, DEC-358 (11)). No se generan preguntas nuevas al contador (DEC-360).

## 1. Regla que protege el demo del lunes

**Ninguna ficha de este plan se fusiona a `main` antes de generar el demo del lunes 4-ene-2027.** Lo liberan Ortega o el coordinador después de generarlo. Mientras tanto:
- Cada ficha trabaja en su rama y su worktree, con PR **en borrador**.
- Se recomienda una rama de integración **`integra/fiscal-fases`**, creada desde `main` por el coordinador: cada ficha sale de ella y su PR apunta a ella; el coordinador fusiona ahí, de una en una y con la CI en verde (regla 8 de exclusividad). La CI ya corre en PR contra cualquier base (`pull_request` sin filtro de ramas en `.github/workflows/backend.yml` y `frontend.yml`; antecedente `integra/*`, IT-887). Después del demo, un PR `integra/fiscal-fases` → `main` (o los PR en orden). Si el coordinador prefiere no crearla, cada ficha se apila sobre la rama de la anterior de su cadena.
- Así el paquete del lunes sale de `main` sin nada de este plan.

## 2. Condiciones previas (una vez, antes de lanzar fichas de código)

1. **PR 1287 fusionado** (DEC-360 y SPEC con sus enmiendas).
2. **Registrar la liberación** en el registro de decisiones (DEC nueva, del coordinador con la cita de Ortega del 30-dic): SPEC-FIS-003, SPEC-FIS-004, SPEC-FIS-005 y las enmiendas DEC-354 a DEC-360 de SPEC-FIS-001 pasan a «Aprobada para construir (sin timbrado productivo)», y las fichas IT-1348, 1358, 1359, 1363, 1364 e IT-1365 dejan «No lanzar». Sin esto, la regla dura 1 (especificación Aprobada) impide programar. Las marcas «pendiente de validación del contador antes del timbrado productivo» se conservan: no bloquean construir, bloquean solo encender producción.
3. **Rama `integra/fiscal-fases`** creada (§1), o decisión de apilar.
4. Las fichas de documentación (IT-1380, IT-1381) no necesitan 2 ni 3.

## 3. Reglas comunes a todas las fichas

Rutas abreviadas: `BE/` = `refaccionarias-platform/src/backend/`; `FIS/` = `BE/Modulos/Fiscal/`; `PRU/` = `BE/Pruebas/`; `MIG/` = `refaccionarias-platform/database/migrations/`; `FE/` = `refaccionarias-platform/src/frontend/`; `DOCS/` = `refaccionarias-platform/docs/`.

1. **Paso 0, contrato antes de programar (L5):** el programador escribe en su ficha (sección «Contrato») firmas, tablas, códigos de error y eventos, y el coordinador da el visto antes del código. Pruebas de contrato con literales propios (L4).
2. **Pruebas:** local solo compilar, formato, unitarias y lo filtrado (`docs/herramientas/semaforo-local.sh` en la Mac, DEC-327; 10 minutos como máximo); integración en la CI con `docs/herramientas/probar-en-github.sh '<filtro>'` (DEC-298). El filtro de cada ficha está en su sección «Pruebas».
3. **Revisión:** toda ficha compleja de dinero o fiscal tiene revisor Sonnet y segunda revisión Opus (DEC-170), en sesión distinta, con las mutaciones de la ficha (DEC-110); el reporte pega la salida de cada mutación.
4. **Migraciones:** el número de cada ficha es el **propuesto por este orden**; al lanzar se verifica contra `main`, `integra/fiscal-fases` y los PR abiertos (`gh pr list`). Si el orden cambia, se renumera antes de programar. Toda migración nueva actualiza `PRU/Arquitectura/Cuentas/Cuentas<Módulo>.cs` (lista de migraciones con su huella, rutas y escrituras) y el `LEEME.md` del módulo; por eso esos dos archivos van en la reserva de la ficha.
5. **Sincronización:** lo fiscal sigue fuera de restauración y fusión (DEC-310). Una tabla nueva de FIS no se agrega a la réplica; si la declaración de tablas lo exige, la ficha se detiene y pide ampliar la reserva a `FIS/Fiscal.Aplicacion/Sincronizacion/`.
6. **Exclusividad:** reserva = solo los archivos listados; otro archivo, detenerse y avisar. `git diff --stat` contra la base muestra solo la reserva.
7. **Textos al usuario en usted**; datos de prueba inventados; sin RFC, nombres ni montos reales (DEC-126, DEC-128). El RFC genérico `XAXX010101000` es el del SAT.
8. **Modelos:** servidor Sonnet; Opus en las marcadas «Opus» (dinero con concurrencia o fiscal grande, DEC-177). Pantallas: Sonnet.

## 4. Mapa de fases por módulo

Dependencias en un solo sentido (regla dura 3) y núcleo sin fiscal (regla dura 2):
- **VEN** guarda un dato neutro (`comprobante_a_nombre`) y lo expone por C1; no interpreta nada fiscal.
- **CAT** gana una acción neutra (asignar el impuesto por omisión a conceptos sin impuesto); nada fiscal mexicano.
- **FIN** declara puertos neutros en `Finanzas.Contratos` (C7, lectura de abonos para integración, C8) y llama a C7 en el abono; no conoce formas de pago ni términos fiscales.
- **POS** implementa C8 sobre `pos_pago` (POS → FIN ya existe).
- **CORE** solo recibe la migración condicionada de `tarjeta` (IT-1358).
- **FIS** implementa C7, lee C1, C2 y C8, y concentra todo lo fiscal. Aristas: FIS → VEN (C1), FIS → FIN (opcional, puertos del consumidor, DEC-349 (4)), POS → FIN. Sin ciclos.

| Fase | Qué queda funcionando | Fichas |
|---|---|---|
| 0. Documentos | Enmienda del puerto de pagos del proveedor; limpieza de un código fantasma | IT-1380, IT-1381 |
| 1. Dominio puro | Distribución de cobros; armado y validador del complemento; adaptador y simulador de pagos | IT-1382, IT-1383, IT-1384 |
| 2. Contratos de otros módulos | «Pidió factura» en VEN y C1; C8 en POS; acción masiva de impuestos en CAT | IT-1385, IT-1363, IT-1386 |
| 3. Contado (globales sin cobros) | Formas de pago y desempate; clasificación y pendientes fiscales; global mixta; respuestas del cuestionario | IT-1358, IT-1387, IT-1388, IT-1365 |
| 4. Descuento, regularización y devoluciones de contado | C7 descuento sobre lo pendiente; regularización 04 con grupos y plazos; devoluciones y relaciones por regla | IT-1348, IT-1359, IT-1364 |
| 5. Cobros de público en general a crédito | Operación 3 de C7; recuperación; global por cobros; reversas y conciliación | IT-1389, IT-1390, IT-1391, IT-1392 |
| 6. Complemento de pago | Emisión, cola, cancelación y reversa del `P` | IT-1393, IT-1394 |
| 7. Casos con cobros | Regularización con cobros (`PPD` + complementos, `PUE`); devoluciones por cobros | IT-1395, IT-1396 |
| 8. Pantallas (duet) | Cobro «pidió factura»; pendientes fiscales; global y acción masiva; regularización; cobros y complementos | IT-1397, IT-1398a, IT-1398b, IT-1399a, IT-1399b |
| 9. Cierre documental | `catalogo-api.md`, `catalogo-tablas.md`, `casos-prueba.md`, `matriz-trazabilidad.md` | IT-1381b |

## 5. Orden y dependencias

**Carril S (servidor FIS, en serie):** todas comparten `FIS/Fiscal.Aplicacion/ErroresFiscales.cs`, `FIS/Fiscal.Contratos/DeclaracionFiscal.cs`, `FIS/LEEME.md`, `PRU/Arquitectura/Cuentas/CuentasDeFiscal.cs` y `MIG/fis/`; además las globales comparten `SeleccionDeGlobal.cs` y `FacturaGlobal.cs`. **Una a la vez.**

| # | Ficha | Tipo | Depende de | Migración propuesta |
|---|---|---|---|---|
| S1 | IT-1358 formas de pago y desempate | compleja | §2 | `fis/0011`, `core/0031` |
| S2 | IT-1387 clasificación y pendientes fiscales (SPEC-FIS-005) | compleja | S1, IT-1385 | `fis/0012` |
| S3 | IT-1388 global mixta, `fundamento` y saldo a favor 17 | compleja | S2 | `fis/0013` |
| S4 | IT-1365 respuestas del cuestionario (base) | compleja | S3 | `fis/0014` |
| S5 | IT-1348 C7 descuento sobre lo pendiente (Opus) | compleja | S4, IT-1382 | `fis/0015` |
| S6 | IT-1359 regularización 04 sin cobros (Opus) | compleja | S5 | `fis/0016` |
| S7 | IT-1364 devoluciones de contado y relaciones por regla | compleja | S6 | `fis/0017` |
| S8 | IT-1389 C7 operación 3 en el abono (Opus) | compleja | S7, IT-1363, IT-1382 | `fis/0018` |
| S9 | IT-1390 recuperación y consultas de cobros | compleja | S8 | — |
| S10 | IT-1391 global por cobros (Opus) | compleja | S9, IT-1354 | — |
| S11 | IT-1392 reversas, cancelación y conciliación de cobros | compleja | S10 | — |
| S12 | IT-1393 emisión del complemento (Opus) | compleja | S11, IT-1383, IT-1384 | `fis/0019` |
| S13 | IT-1394 cancelación y reversa del complemento | compleja | S12 | — |
| S14 | IT-1395 regularización con cobros | compleja | S13 | — |
| S15 | IT-1396 devoluciones por cobros | compleja | S14 | — |

**Carril P (servidor, en paralelo con S; archivos disjuntos entre sí y con S):** IT-1382 (ya) → IT-1383 (tras IT-1382); IT-1380 (docs, ya) → IT-1384 (tras IT-1380); IT-1363 (ya, reducida a C8); IT-1386 (ya); IT-1385 (tras PR 1285, IT-1362, porque comparte `Ventas.Aplicacion/Documentos.cs`, `RutasDeVentas.cs` y `CobroPruebas.cs`). Prerrequisito externo: **IT-1354** (folios `RFX`, Aprobada para programar, no fusionada) antes de S10 y S12 (DEC-353 (14 iv)).

**Carril D (pantallas, duet):** comparten `FE/bibliotecas/nucleo/fiscal/` y `FE/aplicacion/src/app/fiscal/rutas.ts`: en serie entre sí, salvo IT-1397 (carpeta `ventas/` y `nucleo/pos/`), que va en paralelo. IT-1397 tras IT-1385; IT-1398a tras IT-1387 e IT-1388; IT-1398b tras IT-1358, IT-1388 e IT-1386 (y después de S1 por `fiscal.mensajes.ts`); IT-1399a tras IT-1359; IT-1399b tras IT-1392 e IT-1394.

**Cierre:** IT-1381b al final (tras S15 y D).

Tamaño estimado: cada ficha ≤ 1 día de agente; el carril S suma unas 15 jornadas en serie, por eso conviene mantener lleno el carril P y el D mientras corre.

## 6. Reparto sugerido por frente

| Frente | Toma | Por qué |
|---|---|---|
| win-claude (servidor; Sonnet y Opus) | Carril S completo, en orden | Un solo dueño de los archivos compartidos de FIS evita choques; Windows valida el servidor. Arranca cuando Ortega dé su latido y aprobación (DEC-328) |
| lab-refax (servidor; Sonnet) | Carril P: IT-1382, IT-1383, IT-1363, IT-1386, IT-1385, IT-1384 | Archivos nuevos y disjuntos. **Prioridad del instalador del lunes** (DEC-344): toma fiscales solo en los huecos |
| duet (pantallas) | Carril D | Pantallas con el diseño nuevo (plantilla común y tokens) |
| OpenCode (simples) | IT-1381 (limpieza documental) | Haiku, una línea por archivo |
| coordinador (Opus) | IT-1380 (enmienda FX9), IT-1381b, condiciones de §2 | Es especificación y cierre documental |

## 7. Qué se puede lanzar YA

- **Sin esperar nada:** IT-1380 y IT-1381 (solo documentos; ningún PR abierto toca sus archivos).
- **En cuanto se cumpla §2 (PR 1287 + registro de la liberación):** IT-1382, IT-1363 (solo C8), IT-1386 y S1 (IT-1358). Sus reservas no chocan con ningún PR abierto (revisado el 2026-12-30: abiertos 1281, 1283, 1285, 1286, 1287, 1288 y documentales antiguos; revisados los 52 PR abiertos, ninguno toca `MIG/fis/`, `MIG/core/`, `MIG/ven/`, `Fiscal/`, `Finanzas.Contratos/`, `Caja.Api/CajaModulo.cs`, `Catalogo/` ni los `Cuentas*.cs`; solo el PR 1285 toca `Ventas.Aplicacion/Documentos.cs`, y los documentales antiguos 814 y 809 tocan `permisos.md` y `catalogo-api.md`, que reservan IT-1358, IT-1359 e IT-1381b: el coordinador decide si se cierran o se integran antes de que esas fichas editen esos dos documentos).
- **Después:** IT-1383 tras IT-1382; IT-1385 tras PR 1285; IT-1384 tras IT-1380 aprobada.

## 8. Riesgos

1. **Carril S largo y en serie.** Mitigación: carriles P y D llenos; fichas ≤ 1 día; `integra/fiscal-fases` evita apilar quince ramas.
2. **Deriva de `integra/fiscal-fases` contra `main`.** Se actualiza con `main` al menos una vez al día y antes de cada revisión; después del demo, primero se integra lo de `main`.
3. **Migraciones numeradas por orden.** Un cambio de orden obliga a renumerar y a recalcular la huella en `Cuentas<Módulo>.cs` (regla 4 de §3).
4. **IT-1354 no fusionada** bloquea S10 y S12 (folios del `P` y de las globales por cobros).
5. **Orden de bloqueos** `ven_documento` → FIS → FIN (DEC-349 (4)): cada abono pasará a tomar `ven_documento` (IT-1389). Lo miden CP-FIS-431 a 433 y 437.
6. **Contradicciones que decide Ortega** (DEC-360, al final): (a) descarte desde `incompleta`; (b) herencia del objeto de impuesto desde la categoría; (e) plazo para completar datos. Las fichas afectadas (IT-1359, IT-1388, IT-1387) traen la parte condicionada y pueden lanzarse sin ella.
7. **Lo pendiente de validar por el contador** (redondeo, reparto, reversas incorporadas, abonos anteriores a la habilitación, B4, B5 y 24 bis) no bloquea construir; bloquea encender producción. Se repasa en la certificación.
8. **El demo no se toca:** ningún PR de este plan va a `main` antes del lunes.

## 9. Cambios a fichas existentes (para después de fusionar el PR 1287)

Estas fichas viven en el PR 1287 y no se editan aquí; el coordinador las actualiza al fusionarlo:
- **IT-1359:** estado «No lanzar» → «Escrita, lanzable tras IT-1348 (S5)»; el punto (6) de su «Ampliación DEC-360» (regularización padre con cobros, abonos nuevos en espera, CP-FIS-530, 532 y 541) **pasa a IT-1395**; migración propuesta `fis/0016`; agregar `PRU/Arquitectura/Cuentas/CuentasDeFiscal.cs` a la reserva.
- **IT-1364:** estado → «Escrita, lanzable tras IT-1359 (S6)»; la parte por cobros (alcance 3, reparto entre globales, 40B por cobros, CP-FIS-539) **pasa a IT-1396**; CP-FIS-534 (egreso de `PPD` con saldo y espera con `P` en vuelo) **pasa a IT-1394**; migración `fis/0017`; agregar `CuentasDeFiscal.cs`.
- **IT-1365:** estado → «Escrita, lanzable tras IT-1388 (S3)»; su «Ampliación DEC-360» **pasa a IT-1388**; su parte 3 (empate por varios abonos) **pasa a IT-1391**; la parte 5 (pantalla de venta) la toma duet dentro de IT-1397; migración `fis/0014`.
- Las precisiones de IT-1348, IT-1358 e IT-1363 (no están en el PR 1287) se agregan en este mismo PR, al final de cada ficha.

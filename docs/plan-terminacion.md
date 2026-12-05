# Plan de terminación del producto (E1, E2, V1, V2)

Corte: sábado 2026-12-05, cerca de las 10:30 a.m., `origin/main` en `b283582b` (PR 190 integrado).
Solo análisis: lectura del expediente (`EXP/` = `refaccionarias-platform/docs/`), de `docs/`, de
`git` sobre `origin/main` y de `gh`. **No se compiló ni se corrió ninguna prueba**, no se abrieron
los worktrees de `/root/wt` y no se inspeccionaron las ramas locales sin subir. Este documento no
acepta nada ni cambia ninguna decisión: propone. Lo que decide Ortega está en §8.
**Añadido después del corte:** estrategia agresiva aceptada (DEC-221), en §10.

---

## 1. Resumen de una página

**Dónde estamos.** E1 está construida casi completa (≈ 88 % de sus 350 puntos, §3) y **ningún
módulo está aceptado** por Ortega ni por el cliente de validación: todas las olas tienen veredicto
interno «aprobada con condiciones». E2 (taller) tiene solo los contratos en otros módulos (DEC-182);
no existe `Modulos/Taller`. V1 y V2 no tienen código; de V1 hay tres especificaciones aprobadas
(SYN-002, 003, 004) y faltan las de compras completas, cuentas por pagar, CRM comercial,
consolidado, avisos y taller avanzado. **Avance del roadmap: ≈ 41 % construido, 0 % aceptado**
(ponderado por puntos, 791 en total).

**El cuello de botella ya no es programar: es integrar y corregir.**
- Fila de integración: 9 PR abiertos (191 a 199) y ~20 ramas revisadas sin subir, encadenadas.
  Las 29 ramas de la fila de `docs/relevo-refac.md` son **todas** correcciones o pruebas, no
  funcionalidad nueva.
- Desde IT-250 casi todo el trabajo sale de auditorías y hallazgos (35 archivos de hallazgos solo del
  2026-12-05). Hay defectos que se repiten por familia (§6.2): se previenen mejor con controles antes
  de revisar que con más auditorías después.
- Ritmo medido: 353 iteraciones y 187 PR integrados en 6 días (56 a 60 PR por día el 4 y el 5 de
  diciembre, con 5 a 9 agentes). La CI de servidor tarda 26 min de mediana (18 a 46) y 22 de las
  últimas 60 corridas se cancelaron.
- Servidor de desarrollo: 4 núcleos, 7.8 GB de RAM y 4 GB de intercambio, 72 GB libres en disco;
  198 worktrees ocupan 52 GB; **el MySQL de pruebas está en 2.39 de 2.44 GiB** de su límite sin
  agentes activos (riesgo L64 y L65).

**Recomendación.**
1. **Ola 0 (≈ 1 día): vaciar la fila** de integración por tandas, sin abrir trabajo nuevo de
   auditoría; en paralelo, decisiones pendientes de Ortega.
2. **Ola 1 (2 a 3 días): cierre técnico de E1** — defectos altos de dinero e inventario (H-45,
   H-46, H-48), FR-INV-005 (H-40), H-39, H-28, rendimiento (C1 a C5), volumen y recorridos en
   verde, actualización real del instalador. Demo: guion de E1 completo con FIS en simulador.
3. **Ola 2 (en paralelo, depende de terceros): fiscal real** con el adaptador del proveedor
   (SPEC-FIS-002), que hoy está bloqueado por preguntas al proveedor y al contador. **CE-13** (el
   proveedor no admite descuento por línea) puede obligar a cambiar de proveedor: es el mayor riesgo
   de E1.
4. **Olas T1 a T4 (6 a 10 días): taller (E2)**, si Ortega levanta DEC-182. Ruta crítica: la fila del
   servidor de TAL (14 pasos en serie).
5. **Olas V1-a a V1-d (10 a 16 días) y V2 (4 a 7 días)**, con especificaciones escritas durante E2.
6. **Programadores:** **3** mientras dure la fila de integración y el cierre de E1 (el límite es la
   integración, no la programación); **4** desde E2, con un carril ligero (pantallas o adaptador
   fiscal) y siempre una sola integración .NET local a la vez.
7. **Calidad:** 10 controles automáticos antes de revisar, uno por familia de defecto repetido (§6.2),
   y metas por ola (§6.4).

Duración total estimada a V2 construido: **24 a 40 días de trabajo continuo**, sin contar las
esperas de terceros (proveedor fiscal, contador, cliente) ni las dos semanas de operación real que
pide la aceptación de E1 (D-02 §10).

---

## 2. Método y límites de este análisis

- **Estado por módulo:** especificación (estado en su encabezado) + código en `origin/main` (archivos
  `.cs` por módulo, rutas, migraciones, carpetas de `app/`) + pruebas (archivos y `[Fact]`/`[Theory]`
  por carpeta) + actas de `docs/aceptacion/` + pendientes de `docs/pendientes-e1-2026-12-05.md`,
  `docs/relevo-refac.md`, `docs/hallazgos/` y `docs/aceptacion/COBERTURA-FR-E1-2026-12-05.md`.
- **Cifras de código en `main`:** 13 módulos de servidor, ≈ 78,600 líneas de C# en `Modulos/`;
  2,086 pruebas .NET (`[Fact]`/`[Theory]`); 179 archivos `*.spec.ts`; migraciones de 13 módulos
  (sin `tal`).
- **No verificado:** que las pruebas pasen hoy; el contenido de las ~20 ramas sin subir; el estado
  final de la CI de los PR 191 a 199; la §13 de SPEC-SYN-002 completa (existe `syn/0004`,
  operación de cada evento, pero no se cotejó evento por evento); el rendimiento real (los hallazgos
  C1 a C6 son por lectura); la causa del uso de memoria del MySQL de pruebas.

---

## 3. Avance por módulo

**Cálculo.** Por entrega, puntos de las épicas (`EXP/07-backlog/epicas.md`) del módulo × un factor
de construcción estimado: 1.0 si todo FR de la entrega está en código con prueba; se descuenta por
cada FR sin implementar (COBERTURA-FR-E1), cada defecto alto abierto y cada parte que depende de
otro bloqueo (por ejemplo, PAC). El factor es un juicio sobre evidencia, no una medición; error
estimado ± 5 puntos porcentuales por módulo. «Aceptado» significa acta firmada por Ortega y el
cliente: **hoy, ninguno**.

| Módulo | Pts E1 | Construido E1 | Estado E1 | E2 (pts) | V1 (pts) | V2 (pts) | Lo que falta en E1 (resumen) |
|---|---|---|---|---|---|---|---|
| CORE | 60 | 92 % | integrado sin aceptar | 0 | 3 | — | FR-CORE-006 historial de accesos (H-39, enmienda), cierre remoto de sesiones (H-30, sin especificación), IT-292 aislamiento de archivos, bitácora entre sucursales (DEC-220, por programar) |
| SYN | 15 | 95 % | integrado sin aceptar | — | 34 | 13 | Código de PC pendiente revocada no se anula; actualización real sin verificar en ejecución |
| TER | 18 (+2 E2) | 93 % | integrado sin aceptar | 2 | 5 | — | H-28 (rol cliente), H-29 (permiso limitado), TER-H1 (abono a cliente inactivo) |
| CAT | 26 | 90 % | integrado sin aceptar | 2 | 5 | 5 | IT-302 importación (decimales, códigos), IT-334 ciclo de sustitutos, IT-343 costo sin impuesto, búsqueda por texto sin índice |
| AUT | 31 | 90 % | integrado sin aceptar | 5 | — | — | IT-341 versión incompleta reanudable, búsqueda de mostrador por descripción (H4), aplicaciones manuales sin motor (IT-303) |
| INV | 53 | 85 % | integrado sin aceptar | — | 13 | 8 | **H-46** conteo (defecto alto), **H-40/FR-INV-005** reconciliación en pantalla, IT-304 traspaso 500, FR-INV-008 alerta y FR-INV-015 baja rotación (H-41, H-42 por decidir) |
| COM | 16 | 92 % | integrado sin aceptar | — | 23 | 3 | Pantalla para editar compra (sin confirmar contra IT-038), H-19, H-20, IT-352 en fila |
| VEN | 47 | 90 % | integrado sin aceptar | 10 | 18 | 8 | IT-342, 349, 350 en fila; H-21 FR-VEN-006, H-43, H-44 por decidir; H-26 condiciones de devolución (dato) |
| POS | 22 (+3 E2) | 92 % | integrado sin aceptar | 3 | — | — | Prueba con impresora, lector y cajón reales (H-07); H-03 segundo abono; IT-329, 337 en fila; `ITurnos` del §11 sin consumidor |
| FIN | 10 | 85 % | integrado sin aceptar | — | 21 | — | **H-45** reversa de abono tras devolución y **H-48** autorización de crédito ligada al cliente (IT-353 detenida): dinero, defectos altos |
| FIS | 28 | 70 % | integrado **contra simulador**, bandera apagada | 3 | 10 | — | Adaptador del proveedor (SPEC-FIS-002 en borrador, CE-3, 4, 5, 8, 10, 11, 13 bloquean), certificación, valores del contador (H-25 nota de crédito) |
| CRM | 8 | 92 % | integrado sin aceptar | 3 | 21 | — | IT-318 historial con volumen (migración), IT-326; F-1 prueba de volumen que puede aprobar en falso |
| REP | 16 | 90 % | integrado sin aceptar | 5 | 8 | — | IT-309 (orden, saldo a favor duplicado, sin costo), IT-344 hora de sucursal |
| TAL | — | — | sin empezar (solo contratos K1 a K12 en otros módulos) | 153 | 52 | 5 | Todo el módulo (E2); levantar DEC-182 |
| **Total** | **350** | **≈ 88 %** (310 pts) | | **186** (≈ 8 % por contratos y anticipos) | **213** (0 %) | **42** (0 %) | |

**Avance del roadmap:** (310 + ≈ 15) / 791 ≈ **41 % construido**; **0 % aceptado**.

---

## 4. Lista de pendientes

Tamaño: **S** ≤ medio día de un programador; **M** 1 día; **L** varios días o varias iteraciones.
Tipo DEC-104: **C** compleja, **Si** simple, **D** documental. «Dep.» = depende de.

### 4.1 E1 — integración y cierre técnico

| # | Actividad | Tam. | Tipo | Dep. | Origen |
|---|---|---|---|---|---|
| 1 | Integrar PR 191 a 199 y ~20 ramas revisadas, respetando las cadenas 320→340→348→350; 331→346; 335→339; 324→330→352; 325→351 | L | — | CI | relevo §1-2 |
| 2 | Confirmar si la falla de `usuarios.spec.ts` (criterio de seguridad, PR 190) es inestable o defecto | S | C | — | relevo §1 |
| 3 | IT-353 crédito excedido ligado al cliente (H-48) | M | C (dinero) | — | DEC-219 |
| 4 | H-45 reversa de abono tras devolución total | M | C (dinero) | IT-353 | DEC-219 |
| 5 | H-46 conteo: venta posterior sale como sobrante; antes enmendar SPEC-INV-002 | M | C (inventario) | enmienda | DEC-219 |
| 6 | H-40 / FR-INV-005 verificación y recálculo en pantalla (resolver T7) | M | C | T7 | COBERTURA |
| 7 | H-39 / FR-CORE-006 historial de accesos (enmienda SPEC-CORE-001) | S | Si | enmienda | COBERTURA |
| 8 | H-28 rol cliente (quitar `Skip` de IT-327) | S | C (permisos) | — | DEC-219 |
| 9 | Bitácora entre sucursales (DEC-220) | M | C (seguridad) | — | DEC-220 |
| 10 | IT-343 (CAT costo sin impuesto), IT-344 (hora de sucursal en reportes) | S+S | C | IT-334, IT-309 | relevo §3 |
| 11 | Rendimiento: C1 índice de productos (alta), C2 a C5 (N+1, índices) | M | C | volumen | consultas-pos |
| 12 | Pruebas frágiles F-1 a F-5 | S | Si | IT-318 | pruebas-fragiles |
| 13 | Observaciones de revisión sin atender (IT-351, 350, 349, 352, 341, 338, 329, 337, 334) | M | C | sus ramas | relevo §6 |
| 14 | Ciclo de sustitutos con dos ediciones simultáneas; búsqueda por descripción con índice | M+M | C | IT-302, 334 | catálogo H4, H8 |
| 15 | Hallazgos medios y bajos sin asignar (sesión vencida H3, archivos H-2, TER-H2, autorizaciones A-2/A-3, conteos C-2/C-3, compras H10 y CP-3 a CP-6, D-3) | L | mixto | — | resumen-abiertos |
| 16 | `recorridos.yml` y `volumen.yml` en verde (última corrida en rojo) | S | — | IT-318, 319 | pendientes P2 |
| 17 | Actualización real desde un paquete anterior en Linux y Windows con datos y falla forzada | M | — | instalador nuevo | actualizacion |
| 18 | Instalador nuevo desde `main` y guía del POS (el paquete actual vence el 8 de diciembre, 4:22 a.m.) | S | — | fila vacía | relevo §7 |
| 19 | Cotejar los 9 AC de E1 «con prueba sin cotejar contenido» y poner al día la matriz | M | D | fila vacía | pendientes P14 |
| 20 | Documentos: SPEC-VEN-002 §5.1, SPEC-TAL-001 l. 444, LEEME de VEN/INV/FIN, `catalogo-api.md` (idempotencia, H-34), `ter_importacion` en el modelo, SPEC-TER-001 §5.1, SPEC-AUT-001 §5.1 | M | D | — | relevo §7; P15 |
| 21 | Acta de E1 y guion de demo de 10 minutos; acta de la ola nocturna del POS (H-27) | S | D | 1 a 19 | aceptación |
| 22 | Mejoras ya decididas: H-29, H-31, H-32, H-37; H-47 C antes del taller | M | C | — | DEC-219 |

### 4.2 E1 — fiscal real (FIS)

| # | Actividad | Tam. | Tipo | Dep. |
|---|---|---|---|---|
| 23 | Respuestas del proveedor CE-3, 4, 5, 8, 10, 11, 13 y del contador CO-28, 29, 35; H-25 | — | dueño/terceros | — |
| 24 | Aprobar SPEC-FIS-002 con su enmienda (mapeo y tabla de códigos) | S | D | 23 |
| 25 | Adaptador en proyecto propio (T-H3), credenciales por empresa, migración `fis/0007` | L (3-5 it.) | C (fiscal) | 24 |
| 26 | Certificación en ambiente de pruebas del proveedor y recorrido de facturación | M | C | 25 |
| 27 | Encender `fis` con el cliente | — | dueño | 26 y contador |

### 4.3 E2 — taller y lo general que necesita

Plan detallado: `docs/borradores/plan-taller-e2.md` (OC-06 a OC-33). Todas complejas.

| Bloque | Contenido | Tam. | Dep. |
|---|---|---|---|
| Habilitación | OC-06 módulo `tal`, `tal/0001`, permisos, folio `S`, registro en el anfitrión; OC-33 tipo «concepto» en CAT | M+M | DEC-182, B4 |
| Servidor TAL (en serie) | OC-07 a OC-20, OC-29, OC-30 (16 pasos) | L (16 it.) | OC-06 |
| Pantallas TAL | OC-22, 23, 25, 24, 27, 26 | L (6 it.) | sus pasos de servidor |
| Otros módulos | OC-31 (CRM), OC-32 (REP), anticipos y documentos de otro origen (EP-VEN-04 E2), cobro de orden en POS (FR-POS-011), factura de orden (FIS E2), unidades pesadas (AUT E2) | L (6-8 it.) | servidor TAL; FIS real |
| Cierre | OC-28 (PI-TAL-01 a 11, recorridos de SPEC-TAL-004 §14, demo de E2); OC-21 citas solo si el cliente las usa | M | todo |
| Documentos previos | H-08 a H-18 (hoja del 2026-12-05), B6 (escucha del documento pagado), B7 (datos personales), C-14 a C-17 | M | D | dueño |

Estimado: **≈ 30 iteraciones de construcción + 30 a 50 % de correcciones**.

### 4.4 V1 y V2

| Tramo | Qué | Especificación | Bloqueo |
|---|---|---|---|
| V1-a | Sincronización sucursal-central, consola central, licencias (EP-SYN-02, 34 pts) | SPEC-SYN-002/003/004 **aprobadas** | DP-27 licenciamiento, hospedaje central |
| V1-b | Ciclo completo de compras (EP-COM-02, 23) y cuentas por pagar y tesorería (EP-FIN-02, 16) | **por escribir** (SPEC-COM-002, SPEC-FIN-002) | datos del negocio |
| V1-c | CRM comercial (EP-CRM-02, 21), consolidado y tablero (EP-REP-02, 8), bandeja de avisos y tareas por eventos del taller (DEC-209) | **por escribir** (SPEC-CRM-002, SPEC-REP-002, avisos en CORE) | — |
| V1-d | Taller avanzado (≈ 52 pts; parte en SPEC-TAL-005 aprobada), traspaso entre sucursales y existencia en red (INV, 13), resto de VEN, FIN, FIS, CAT, TER de V1 | parcial | V1-a |
| V2 | Precios por sucursal, flotillas, lotes y series, operación sin servidor de sucursal (42 pts) | **por escribir**; ADR-015 (modo emergencia, DEC-093) | historias de V1/V2 sin detallar |

Las 42 historias de V1 y V2 están solo enunciadas (FR-CRM-013 y FR-TAL-036 ni eso). Antes de
programar cada tramo: historias con criterios, especificación aprobada y plan (DEC-032).

### 4.5 Transversales

| Actividad | Tam. | Cuándo |
|---|---|---|
| Datos reales del cliente (catálogo, precios, existencias de apertura) cargados con las importaciones, fuera del repositorio | L (del cliente) | antes de la operación de E1 |
| Prueba con equipo real (impresora, lector, cajón) | M | Ola 1 |
| Seguridad: segunda revisión con Opus en dinero, inventario y fiscal; pruebas de `09-testing/pruebas-seguridad.md` antes de cada aceptación | M por ola | cada cierre |
| Volumen realista (aplicaciones, referencias cruzadas, historial de CRM) en `volumen.yml` | S por ola | cada cierre |
| Respaldo y recuperación (metas DP-23) antes de liberar | M | Ola 1 |
| Limpieza de worktrees integrados y bases huérfanas (con permiso de Ortega) | S | Ola 0 |

---

## 5. Plan de olas y carriles

### 5.1 Olas

| Ola | Objetivo y demo visible | Iteraciones | Duración | Consumo relativo | Ruta crítica |
|---|---|---|---|---|---|
| **0. Fila** | `main` con todo lo revisado; CI verde de backend, frontend, recorridos y volumen | 0 nuevas (≈ 30 integraciones, ~5 correcciones por conflicto) | 0.5 a 1.5 días | 0.3 | Cadenas de ramas; 2 corridas de servidor a la vez |
| **1. Cierre técnico E1** | Guion de E1 de punta a punta (vender, cobrar, devolver, abonar, contar, reconciliar, reportar) con FIS en simulador; instalador nuevo con actualización real | 18 a 25 | 2 a 3 días | 1.0 (base) | IT-353 → H-45; enmienda → H-46; T7 → H-40 |
| **2. Fiscal real** (paralela a 1 y a T1) | Factura, global y nota de crédito timbradas en el ambiente de pruebas del proveedor | 4 a 6 | 2 a 3 días **después** de las respuestas CE | 0.4 | CE-13 y CE-5 |
| **A. Aceptación E1** | Prueba con equipo real, datos del cliente, dos semanas de operación (D-02 §10) | correcciones que salgan | calendario del cliente | variable | Ortega y cliente |
| **T1. Taller: recepción** | Abrir orden, recibir la unidad con evidencia, comprobante; tipo «concepto» en CAT | 5 (OC-06, 33, 07, 08, 22) | 1.5 a 2.5 días | 0.8 | OC-06 → 07 → 08 |
| **T2. Presupuesto y autorización** | Hallazgos, presupuesto versionado, autorización con reserva | 5 (OC-09, 10, 11, 23, H-47 C) | 1.5 a 2.5 días | 0.8 | 09 → 10 → 11 |
| **T3. Refacciones y ejecución** | Solicitar, entregar, devolver pieza; actividades; tablero; seguimiento en CRM | 8 (OC-12, 13, 29, 14, 15, 20, 25, 31) | 2 a 3 días | 1.2 | 12 → 13 → 14 |
| **T4. Cierre, entrega y cobro** | Calidad, cierre técnico, documento comercial, cobro en caja, entrega, garantía; indicadores; demo de los 18 pasos | 9 (OC-16, 17, 18, 19, 24, 26, 30, 32, 28) | 2 a 3 días | 1.3 | 18 → 19 → 30 → 32 → 28 |
| **V1-a** | Dos sucursales sincronizando con la central; consola; licencia | 15 a 20 | 4 a 6 días | 2.0 | SYN-002 (motor de eventos) |
| **V1-b** | Requisición → orden → recepción → cuentas por pagar | 10 a 14 | 3 a 4 días | 1.3 | especificación nueva |
| **V1-c** | Prospectos y oportunidades; consolidado multisucursal; avisos | 10 a 14 | 3 a 4 días | 1.3 | especificaciones nuevas |
| **V1-d** | Traspaso entre sucursales; taller avanzado | 10 a 14 | 3 a 4 días | 1.3 | V1-a |
| **V2** | Precios por sucursal, flotillas, lotes y series, modo sin servidor | 12 a 18 | 4 a 7 días | 1.5 | ADR-015 |

**Supuestos de la estimación.** Ritmo medido: ≈ 60 iteraciones por día con 5 a 9 agentes, pero en su
mayoría chicas y correctivas. Para iteraciones complejas de construcción con 3 a 4 programadores se
supone **3 a 4 por programador y día** con revisión, y un 30 a 50 % adicional de correcciones (lo
observado de IT-250 en adelante). CI de servidor: 26 min de mediana, 2 en paralelo. Duraciones en
días de trabajo continuo, sin esperas de terceros. V1 y V2 son de baja confianza: sus historias no
están detalladas (roadmap §5).

### 5.2 Carriles

Reserva **por módulo** en el servidor (carpeta del módulo, sus migraciones `database/migrations/<mod>/`,
sus pruebas y su `LEEME.md`). Pantallas, por carpeta de `app/<área>/`.

**Con 3 programadores (Ola 0 y Ola 1).**

| Carril | Modelo | Ola 0 | Ola 1 | Respaldo si espera |
|---|---|---|---|---|
| P1 · Servidor de dinero e inventario | Sonnet (Opus si es grande) | Conflictos de la fila en `Finanzas`, `Ventas`, `Inventarios` | IT-353 → H-45 (FIN, VEN); H-46, H-40 (INV) | Pruebas literales de AC pendientes |
| P2 · Servidor de maestros y núcleo | Sonnet | Conflictos en `Catalogo`, `Automotriz`, `Core`, `Reportes`, `Crm` | H-39, bitácora DEC-220 (CORE); IT-343, C1, búsqueda e índices (CAT/AUT); IT-344 (REP) | Rendimiento C2 a C5 con volumen |
| P3 · Pantallas | Sonnet; Haiku en lo simple | Conflictos de `app/` | Pantallas de H-40, H-39, H-28; observaciones IT-351/350; sesión vencida H3 | Recorridos de teclado por pantalla |
| E · Documentos (sin servidor) | Haiku | Matriz, LEEME, especificaciones | Enmiendas antes de que P1/P2 las necesiten; acta y guion de E1 | — |
| Revisor | Haiku / Sonnet / Opus en lo delicado | por paquete | por paquete | — |

**Con 4 programadores (desde T1, o en Ola 1 si llegan las respuestas del proveedor).**

| Carril | T1 a T4 (E2) | En paralelo a V1 |
|---|---|---|
| P1 · Servidor TAL (en serie, ruta crítica) | OC-06 → 07 → … → 30 | SYN-002 motor (V1-a) |
| P2 · Pantallas TAL | OC-22 → 23 → 25 → 24 → 27 → 26 | Consola central (SYN-003) |
| P3 · Servidor de otros módulos | OC-33 (CAT), anticipos y otro origen (VEN), cobro de orden (POS), OC-31 (CRM), OC-32 (REP) | COM-002 y FIN-002 |
| P4 · Fiscal y correcciones de E1 | Adaptador (FIS, módulo aislado); factura de orden; defectos que salgan de la aceptación de E1 | CRM-002, REP-002 |

**Cola de respaldo (nadie espera).** Por orden: (1) pruebas literales de criterios con cobertura
débil; (2) rendimiento con volumen; (3) hallazgos medios y bajos del mismo módulo reservado;
(4) recorridos de teclado; (5) documentos del carril E. Cada respaldo se elige **dentro del módulo
ya reservado** por ese programador, para no abrir reservas nuevas.

**Archivos compartidos y migraciones.**
- Al inicio de cada ola, **una iteración habilitadora** toma los compartidos (solución, `ModulosDeSucursal.cs`,
  anfitrión, `app.routes.ts`, `entorno*.ts`, menú, `permisos.md` y su siembra, `catalogo-api.md`) y
  deja preparado lo de toda la ola (ejemplo: OC-06 y OC-22 en T1). Después nadie más los toca en esa
  ola; lo que falte se acumula y entra en la habilitadora de la ola siguiente.
- Migraciones: numeración por módulo; **el número lo asigna el coordinador al integrar**, no al
  lanzar (evita choques de `000N` entre ramas encadenadas). Una migración solo en el carril que tiene
  el módulo.
- Documentos que lee una prueba (L47) y fichas con PR abierto (L60) no se editan en `main`.

### 5.3 Límites reales y número de programadores

| Recurso | Medido hoy | Consecuencia |
|---|---|---|
| CPU | 4 núcleos; carga 0.1 en reposo; 58 con 7 agentes (L32) | Máximo 2 compilando o probando a la vez |
| Memoria | 7.8 GB + 4 GB de intercambio; 4.5 GB disponibles en reposo | Con 5 programadores y 3 filas se quedó sin memoria (L46) |
| MySQL de pruebas | 2.39 de 2.44 GiB del contenedor, en reposo | Morirá con 2 integraciones locales (L64, L65): reiniciar limpio antes de la ola y valorar subir el tope |
| Disco | 72 GB libres; 52 GB en 198 worktrees | Cabe; limpiar los integrados libera ~40 GB (sin borrar sin Ortega) |
| CI de servidor | 26 min de mediana (18-46); 2 a la vez; 22 de 60 canceladas | ≈ 4 corridas por hora; la integración en serie (unir `main` y volver a correr, L62) da ≈ 20 a 30 integraciones por día como máximo |
| CI de frontend e instalador | 6 a 16 min (frontend); 21 a 30 min (instalador) | El instalador corre en muchos PR de pantallas: revisar sus filtros de rutas |

**Recomendación: 3 programadores en Ola 0 y Ola 1; 4 desde T1.** Con 4 en el cierre de E1 la fila
de integración crece más rápido de lo que se vacía (hoy ya hay ~30 ramas esperando) y la memoria no
alcanza para dos integraciones .NET locales más el revisor. En E2 la ruta crítica es una sola fila
de servidor, de modo que el cuarto programador rinde si su carril es ligero en servidor (pantallas o
el adaptador fiscal, con pruebas mayormente unitarias). En ambos casos: una integración .NET local a
la vez, `antes-de-lanzar.sh` antes de cada corrida, y el revisor cuenta como agente.

---

## 6. Plan de calidad

### 6.1 Criterios comprobables (todas las iteraciones complejas)

| Criterio | Cómo se comprueba | Quién |
|---|---|---|
| Contrato antes de programar (L5) | La ficha cita la sección de contrato de la especificación; sin ella no se lanza | Coordinador |
| Pruebas con literales propios (L4) | Ninguna prueba compara contra una constante del código; importes no triviales (L42) | Revisor |
| Integración .NET | Al menos una prueba de integración por criterio de aceptación, con su id en el nombre | CI + revisor |
| Mutaciones (DEC-110, L22) | En dinero, inventario, seguridad y concurrencia la ficha lista las que deben morir; el revisor las aplica | Revisor (Opus en lo delicado) |
| Revisión acotada y segunda revisión | Diff, ficha y archivos; 2 ciclos máximo; Opus en dinero, inventario, seguridad y fiscal (DEC-170) | Revisor |
| Análisis y formato | `dotnet build -c Release -warnaserror`, `dotnet format --verify-no-changes`, lint y prettier, igual que la CI (L16, L43, L50) | Programador antes de entregar |
| Volumen realista | Toda consulta de lista nueva o cambiada pasa por `volumen.yml` con umbral | CI |
| Fronteras entre módulos | Pruebas de arquitectura (`Pruebas/Arquitectura`) en verde; ningún módulo lee tablas ajenas | CI |
| Accesibilidad y teclado | Toda pantalla nueva: recorrido de teclado (Enter, Escape, foco, anuncios) en `herramientas/recorrido` | Programador de pantallas |
| Reserva respetada (L49) | `antes-de-revisar.sh` compara el cambio real contra la reserva | Coordinador |
| Windows y Linux (DEC-109, L38) | Nada se integra sin las dos | Coordinador |

### 6.2 Defectos repetidos y el control que los previene antes de revisar

| Familia (evidencia) | Control propuesto, antes de revisar |
|---|---|
| Diálogo que se cierra con la operación en vuelo, doble envío, lista que no se relee (IT-331, 335, 339, 340, 346, 348) | **Componente común** de diálogo con operación en curso y relectura al cerrar; búsqueda en `antes-de-revisar.sh` de diálogos que no lo usan |
| Duplicado tras perder la respuesta; idempotencia (IT-329, 337, 352, H-34, L56) | Plantilla de prueba obligatoria «repetir con la misma clave tras respuesta perdida» en toda operación que crea documento |
| Teclado, foco y anuncios (IT-328, 330, 348, hallazgos de teclado 1 a 3, U3) | Recorrido de teclado por pantalla en `recorridos.yml`; lista fija en la skill `pantalla-frontend` |
| Mensajes de error faltantes (IT-345, mensajes) | Prueba que enumera los códigos de error del contrato y exige su texto en `*.mensajes.ts` |
| Aislamiento entre empresa y sucursal (IT-292, auditorías de aislamiento, `saldoAFavor` duplicado) | Prueba genérica «otra sucursal responde 404 o no aparece» por cada ruta nueva (fixture común) |
| Decimales y formatos («1,5» → 15, «12,50» → 1250, «1.250»; L27, H-32) | Biblioteca común de captura y lectura de números; pruebas con coma, punto y miles obligatorias |
| Reloj y fechas (L25, F-1, IT-344, DEC-218) | Prohibir `DateTime.Now`, `UTC_DATE()` y reloj real en pruebas mediante búsqueda en `antes-de-revisar.sh`; reloj inyectado |
| Concurrencia: interbloqueo 500, ciclos, reversas simultáneas (IT-338, 293, H8) | Prueba de carrera obligatoria en dinero e inventario; códigos reintentables |
| Consultas sin índice y N+1 (C1 a C5, IT-318) | `EXPLAIN` en la prueba de volumen de cada lista; umbral sin relajar |
| Analizadores solo de la CI (L16, L43, L50) y estado global del proceso (L18, L21) | Mismo comando que la CI; búsquedas de `JsonDocument.Parse` y de formato global en el guion previo |
| Archivos fuera de reserva y LEEME no reservados (L49, L53, L63) | La ficha incluye el LEEME desde el inicio; `antes-de-revisar.sh` |
| Pruebas frágiles por tiempos (F-3, F-4, L29, L40) | Respuestas diferidas y fuera de orden; nada de esperas fijas en milisegundos |

Los controles 1, 2, 4, 6 y 7 son guiones o componentes: **una iteración simple por control al
inicio de la Ola 1**, antes de seguir corrigiendo uno por uno.

### 6.3 Revisión y aceptación

- Revisión por paquete (DEC-107): dos independientes o 12 horas; las encadenadas, solas.
- Aprobador (Opus) solo al cierre de cada ola, con una sola demo.
- Auditorías temáticas: **una por ola, al cierre**, no continuas. Cada hallazgo entra con su control
  de §6.2 o con uno nuevo.

### 6.4 Indicadores por ola

| Indicador | Meta |
|---|---|
| Ciclos de revisión por iteración | ≤ 1.3 (medido en IT-015 a IT-020: 1.8; `docs/lecciones.md`) |
| Hallazgos posteriores a la integración por cada 10 iteraciones | Ola 1: ≤ 3; desde T1: ≤ 2 |
| Iteraciones correctivas sobre el total de la ola | ≤ 30 % |
| `main` en rojo | 0 veces |
| Mutaciones de la ficha que sobreviven | 0 |
| Ramas revisadas esperando integración | ≤ 6 |
| Historial promedio por paso de agente | ≤ 150,000 tokens (línea base: 306,000) |
| Tiempo de rama revisada a integrada | ≤ 4 horas |

---

## 7. Modelos, revisión y ahorro de tokens

| Rol | Modelo | Cuándo cambia |
|---|---|---|
| Coordinador | Sonnet; Opus para planear y cerrar olas (DEC-177) | Inicio de T1 y de V1-a con Opus |
| Programador de servidor | Sonnet; Opus en OC-06, OC-11, OC-18, OC-19, el adaptador fiscal y el motor de SYN-002 | — |
| Programador de pantallas | Sonnet; Haiku en textos y CRUD simple | — |
| Revisor | Haiku en lo simple; Sonnet en lo complejo; **Opus** en la segunda revisión de dinero, inventario, seguridad y fiscal (DEC-170); Fable una vez por módulo de dinero (DEC-150) | — |
| Aprobador | Opus, al cierre de ola | — |
| Especificaciones de V1 y V2 | Opus redacta; Haiku da formato | Durante T1 a T4 |

Ahorro sin bajar la calidad: encargos que remiten a la ficha; relevo a las 70 llamadas con nota de
15 líneas; una espera de CI en segundo plano por PR; salidas largas a archivo; resumen de una página
por módulo para que el programador no lea la especificación completa; una sesión de coordinador por
ola. El mayor ahorro disponible es **no generar correcciones**: los controles de §6.2.

**Trabajo adelantado (DEC-032), para que la programación no se detenga.**

| Cuándo | Qué se deja aprobado | Para |
|---|---|---|
| Ola 0 | Enmiendas SPEC-INV-002 (H-46), SPEC-CORE-001 (H-39), duda T7 (H-40) | Ola 1 |
| Ola 1 | Hoja del taller H-08 a H-18, B6, B7; levantar DEC-182 | T1 |
| Ola 1 | SPEC-FIS-002 con las respuestas CE | Ola 2 |
| T1 a T2 | Historias con criterios de V1-a; plan de SYN-002 | V1-a |
| T2 a T4 | SPEC-COM-002, SPEC-FIN-002, SPEC-CRM-002, SPEC-REP-002, avisos (CORE) | V1-b, V1-c |
| V1-a | ADR-015 y especificaciones de V2 | V2 |

---

## 8. Bloqueos y decisiones de Ortega

### 8.1 Bloqueos

| Bloqueo | De quién | Detiene |
|---|---|---|
| Respuestas del proveedor CE-3, 4, 5, 8, 10, 11, 13 y del contador CO-28, 29, 35; H-25 | Ortega, proveedor, contador | Ola 2 y la aceptación de E1 |
| Aprobar SPEC-FIS-002 | Ortega | Ola 2 |
| Datos del cliente: catálogo, precios, existencias, motivos y formas de pago (H-01, H-05), comprobante (H-06) | cliente | Aceptación de E1 |
| Prueba con equipo real (H-07) | Ortega y cliente | Aceptación de E1 |
| H-02 ratificar DEC-216 a 218; H-03, H-19 a H-24, H-26 | Ortega | Partes de Ola 1 |
| Levantar DEC-182 (H-17) y hoja del taller H-08 a H-18 | Ortega | T1 |
| DP-01: el taller en el acuerdo con el cliente | Ortega y cliente | T1 como trabajo del cliente |
| Cuestionario del taller (preguntas 6 a 25) | cliente | T2 a T4 (rige la recomendación si no llegan) |
| DP-27 licenciamiento y hospedaje central | Ortega | V1-a |
| Aceptación de cada ola y de E1 | Ortega y cliente | Todo lo que sigue |
| Limpieza de worktrees y tope del MySQL de pruebas | Ortega (son cambios de servidor) | Ritmo de Ola 1 en adelante |

### 8.2 Decisiones, con recomendación y texto para copiar

**D-1. Número de programadores.** Recomendación: 3 hasta cerrar la Ola 1; 4 desde T1.

> Apruebo trabajar con tres programadores hasta cerrar la Ola 1 del plan de terminación y con cuatro desde la ola T1, con una sola integración .NET local a la vez. Regístralo como decisión. No acepto con esto ningún otro punto.

**D-2. Integración por tandas y límite de ramas en espera.** Recomendación: unir 3 a 5 ramas
disjuntas ya revisadas en una rama de tanda con una sola corrida de CI (si falla, se separan); no
más de 6 ramas revisadas esperando; si se llega a 6, los programadores pasan a la cola de respaldo
de su módulo.

> Apruebo integrar por tandas de tres a cinco ramas disjuntas ya revisadas, con una sola corrida de CI por tanda, y limitar a seis las ramas revisadas en espera. Regístralo como decisión. No acepto con esto ningún otro punto.

**D-3. Controles de calidad antes de revisar (§6.2).** Recomendación: cinco iteraciones simples al
inicio de la Ola 1 (diálogo común, plantilla de idempotencia, mensajes contra contrato, captura de
números, prohibición de reloj real) y auditorías solo al cierre de ola.

> Apruebo los controles de calidad de la sección 6.2 del plan de terminación, programados al inicio de la Ola 1, y que las auditorías se hagan una vez al cierre de cada ola. Regístralo como decisión. No acepto con esto ningún otro punto.

**D-4. Taller.** Recomendación: levantar DEC-182 al cerrar la Ola 1, con la hoja H-08 a H-18
respondida según sus recomendaciones; conciliar DP-01 con el cliente en paralelo.

> Levanto DEC-182 a partir del cierre de la Ola 1 del plan de terminación y acepto las recomendaciones de H-08 a H-18 de docs/hoja-decisiones-2026-12-05.md. Regístralo como decisión. No acepto con esto ningún otro punto.

**D-5. Fiscal.** Recomendación: pedir por escrito al proveedor las respuestas CE bloqueantes esta
semana; si CE-13 (descuento por línea) no tiene solución sin alterar importes, evaluar otro
proveedor antes de programar el adaptador. No se puede aceptar E1 sin factura real.

> Gestionaré con el proveedor las preguntas CE-3, 4, 5, 8, 10, 11 y 13 y con el contador CO-28, 29 y 35. Si CE-13 no tiene solución, prepara la comparación con otro proveedor. Regístralo como decisión. No acepto con esto ningún otro punto.

**D-6. V1 en paralelo a E2.** Recomendación: permitir que el cuarto carril empiece SYN-002 (motor de
sincronización, módulo propio) durante T3 y T4 si ya no quedan defectos de E1, en lugar de dejarlo
ocioso. Requiere DP-27 y el hospedaje central.

> Autorizo empezar SYN-002 en el cuarto carril durante las olas T3 y T4 si no quedan defectos de E1 por atender. Regístralo como decisión. No acepto con esto ningún otro punto.

**D-7. Servidor de desarrollo.** Recomendación: reiniciar limpio el MySQL de pruebas antes de cada
ola, subir su tope de memoria de 2.5 a 3 GB y borrar los worktrees ya integrados (lista previa para
que la apruebes).

> Autorizo reiniciar el MySQL de pruebas antes de cada ola, subir su tope de memoria a 3 GB y preparar la lista de worktrees integrados para borrarlos con mi aprobación. Regístralo como decisión. No acepto con esto ningún otro punto.

**D-8. Pendientes de las hojas del 2026-12-05** (H-01 a H-03, H-05 a H-07, H-19 a H-27): siguen sin
respuesta; ver cada recomendación en `docs/hoja-decisiones-2026-12-05.md`.

---

## 9. Riesgos y cambios de método propuestos (los decide Ortega)

| Riesgo | Señal | Respuesta |
|---|---|---|
| El proveedor fiscal no cubre descuento por línea (CE-13) | Respuesta del proveedor | Otro proveedor; aceptar E1 en dos partes (roadmap §7) |
| La fila de integración crece más rápido de lo que se vacía | > 6 ramas revisadas en espera | D-2; bajar a 3 programadores |
| Correcciones sin fin por auditorías continuas | > 30 % de iteraciones correctivas | D-3; auditoría solo al cierre |
| El MySQL de pruebas muere por memoria (L64, L65) | Fallas de conexión en integración | D-7; una integración local a la vez |
| La fila del servidor de TAL es serial (14 pasos) | Programadores de E2 esperando | Adelantar OC-29 y OC-20 (ya en el plan); cuarto carril en FIS o V1 |
| Datos del cliente tardan | E1 sin catálogo real | Demo con datos de demostración; se retrasa la aceptación, no la construcción |
| V1 y V2 sin historias detalladas | Estimación ± 50 % | Escribir especificaciones durante E2 (§7) |

**Cambios de método propuestos:** D-1, D-2, D-3, D-6 y D-7; además, que el coordinador asigne el
número de migración al integrar (§5.2) y que cada ola empiece con una iteración habilitadora que
tome los archivos compartidos.

---

## 10. Estrategia agresiva (DEC-221)

Después se aprobaron D-1 y D-3 a D-7 (DEC-222); D-8 sigue sin respuesta.

Aceptada por Ortega el 2026-12-05. Donde difiera de §5, §7 u 8.2 (D-2 proponía tandas de tres a cinco), vale esta
sección. No decide D-1 ni D-3 a D-8. Ningún control de calidad de §6 ni de CLAUDE.md se relaja.

| Regla | Cómo se aplica |
|---|---|
| Integración por tandas | 4 a 6 ramas revisadas con una sola corrida de CI (`docs/herramientas/armar-tanda.sh`); máximo 2 si tocan dinero o inventario. Si la tanda falla, se saca la rama culpable y se vuelve a correr |
| Cierre módulo por módulo | Un módulo se cierra con su demo antes de abrir otro: contrato primero, luego servidor y pantallas |
| Iteraciones grandes | Un flujo completo por ficha |
| Controles de calidad primero | Los controles de §6.2 que evitan correcciones se preparan al inicio de la ola. Programarlos requiere que Ortega pida lanzar tareas |
| Especificaciones una ola adelante | Especificaciones y decisiones de la ola siguiente se preparan durante la actual; aprobarlas sigue siendo de Ortega |
| Tope de trabajo en curso | Máximo 6 ramas revisadas en espera; al llegar, un programador pasa a integrar y corregir |

Se mantienen Windows y Linux, integración .NET, mutaciones y la segunda revisión en dinero, inventario, seguridad y
fiscal. La reducción de tiempo (25 a 35 %) es una estimación sin medir: se mide al cerrar la Ola 0.

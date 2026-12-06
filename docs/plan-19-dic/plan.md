# Plan para el 19 de diciembre de 2026

Corte: domingo 2026-12-06, 11:10 a.m. (CST), `origin/main` en `22ecb989` (PR 240). Solo análisis: no se
compiló ni se probó nada. Propone; no acepta ni cambia decisiones. Lo **estimado** va marcado «(est.)».

## 0. Fuentes y mediciones

| Id | Fuente |
|---|---|
| PT | `docs/plan-terminacion.md` |
| CE1 | `docs/cierre-e1/estado-del-cierre-e1.md` |
| RD | `refaccionarias-platform/docs/00-governance/registro-decisiones.md` |
| RM | `refaccionarias-platform/docs/07-backlog/roadmap.md` |
| TE2 | `docs/borradores/plan-taller-e2.md` |
| V1B | `docs/propuestas/v1b/` |
| M1 | `gh pr list --state merged --search "merged:>=2026-12-03"` agrupado por día local |
| M2 | `gh pr list --state merged --limit 30 --json commits,createdAt,mergedAt` (PR 211 a 240) |
| M3 | `gh run list --limit 600` (corridas del 5 dic 05:37 al 6 dic 11:07, ≈ 29.5 h) |
| M4 | `grep` de veredictos de revisión en `docs/iteraciones/IT-343.md` a `IT-390.md` |
| M5 | `nproc`, `free -g`, `df -h /`, `docker stats --no-stream`, `git worktree list` (6 dic, 11:09) |

## 1. Ritmo real (últimos 3 días)

| Indicador | Valor | Fuente |
|---|---|---|
| PR integrados por día local | 3 dic: 44 · 4 dic: 59 · 5 dic: 82 · 6 dic (a las 11:07): 8 | M1 |
| Primer commit → integrado (PR 211-240) | mediana 1.4 h; p25 1.0 h; p75 1.7 h | M2 |
| PR abierto → integrado | mediana 37 min; p75 43 min | M2 |
| Iteraciones complejas por programador | 29 PR del 5 dic 15:01 al 6 dic 11:07 (20.1 h, 6.5 h sin agentes) con 3 programadores ≈ 0.7 por programador y hora activa, de tamaño corrección; para pasos de construcción (OC) se suponen **3 a 4 por programador y día** (est.) | M2; PT:211-214 |
| Revisiones que fallan en el ciclo 1 | 10 de 41 ≈ 24 % (343, 348, 356, 361, 376, 377, 380, 383, 384, 389) | M4 |
| CI servidor (`backend`) | mediana 28 min, p90 43; 21 de 77 canceladas | M3 |
| CI `instalador` | mediana 29 min, p90 38; 52 de 137 canceladas | M3 |
| CI `frontend` | mediana 6 min, p90 10 | M3 |
| `recorridos` y `volumen` en `main` | última corrida en `main`: rojo (5 dic, 13:16 UTC) | M3 |
| Horas activas por día | 6 dic: sin agentes de 03:35 a 10:04 (CHECKPOINT:3-9; RD DEC-235) → ≈ 16-18 h útiles (est.) | `docs/CHECKPOINT.md` |
| Servidor | 4 núcleos; 7.8 GB, 3 GB disponibles; MySQL de pruebas 2.51 de 3 GiB; 53 GB libres; 255 worktrees | M5 |

## 2. Inventario de lo pendiente (sin duplicados)

Tamaño en iteraciones de construcción; correcciones +30 a 50 % (PT:213).

| Bloque | Qué falta | Tamaño | Lo bloquea | Lo acelera |
|---|---|---|---|---|
| E1 restante | `recorridos` y `volumen` en verde; paquete nuevo (el anterior vence el 8 dic, PT:134); actualización real Linux y Windows; matriz hasta IT-387; guion recorrido en pantalla; acta (CE1:90-98); hallazgos medios y bajos (PT:131) | 6-10 | Nada técnico. Decisiones: H-26, IT-372, filtro C1, permisos DEC-220 (CE1:83-87) | Un programador dedicado 2 días |
| Fiscal real | Respuestas del proveedor (CE-13 «sigue bloqueando», `docs/borradores/cfdi-express-respuestas.md:39`) y del contador; aprobar SPEC-FIS-002 (en borrador); adaptador; certificación (PT:144-148) | 4-6 tras respuestas | Proveedor, contador, Ortega | Nada interno: no se inventa PAC ni claves |
| T1 taller | OC-06 (IT-388 en curso, sin PR); OC-07, OC-08. OC-22 y OC-33 integrados (PR 240 y 239) | 3 | Fila serial `Modulos/Taller` | Fichas de dos OC |
| T2 | OC-09, 10, 11, 23 y H-47 C (PT:202) | 5 | OC-08 | Contratos ya aprobados (SPEC-TAL-002) |
| T3 | OC-12, 13, 29, 14, 15, 20, 25, 31 (PT:203) | 8 | T2 | — |
| T4 | OC-16, 17, 18, 19, 24, 26, 30, 32, 28 (PT:204) | 9 | T3 | — |
| E2 en otros módulos | Anticipos y otro origen (VEN), cobro de orden (POS), unidades pesadas (AUT), factura de orden (FIS, contra simulador) (PT:159) | 5-7 | Pasos de servidor TAL | Carril propio en paralelo |
| V1-a | SYN-002 motor, SYN-003 consola, SYN-004 licencias; especificaciones **aprobadas** (DEC-140) | 15-20 | Hospedaje central para operar, no para construir (DEC-138) | Empezar el 7 dic, al liberar OC-06 `syn/` |
| V1-b | Compras completas y por pagar; borradores SPEC-COM-002 y FIN-002 y 25 dudas DN (V1B) | 15 | Ortega: aprobar DN-01 a 25 y especificaciones | Texto de aceptación listo (`dudas-negocio.md:160`) |
| V1-c | CRM comercial, consolidado, avisos; especificaciones **sin escribir** (PT:171) | 10-14 | Especificación y aprobación | Agentes de documentos en paralelo |
| V1-d | Traspaso entre sucursales y existencia en red (INV), taller avanzado (≈ 52 pts) y resto de V1 (PT:172) | 10-14 | V1-a; T4; especificación parcial | Partir: traspasos primero |
| V2 | Precios por sucursal, flotillas, lotes y series, modo sin servidor; especificaciones **sin escribir**; ADR-015 sin aceptar (PT:173; DEC-093) | 12-18 | ADR-015, especificaciones, V1-a | Recorte a segunda entrega |
| Transversales | Datos reales del cliente (fuera del repo); equipo real (H-07, Ortega, DEC-223); respaldo y recuperación; segunda revisión Opus por ola; volumen (PT:178-187) | — | Cliente y Ortega | Fecha fija con el cliente |

Total de construcción pendiente: **≈ 140 a 160 iteraciones con correcciones** (est.; suma de la tabla con +30 a 40 %).

## 3. Qué significa «100 %»

| Nivel | Qué es | ¿Se logra el 19 dic? |
|---|---|---|
| Construido y verificado | Código en `main`, CI Linux y Windows en verde, revisión, mutaciones y acta interna del aprobador | **Sí** para E1 (sin factura real), E2, V1-a y V1-b (probable). **No probable** para V1-c, V1-d completo y V2 (ver §4) |
| Aceptado | Acta firmada por Ortega y por el representante del cliente; ningún agente firma | Ortega puede aceptar E1 en dos partes (RM:141) y E2 si agenda las demos. Del cliente: depende de su agenda, **no está en nuestro control**. Hoy: 0 módulos aceptados (PT:14-19) |
| Operado | Dos semanas vendiendo, facturando y cuadrando inventario solo con el sistema (RM:74) | **Imposible**: para terminar el 19 tendría que haber empezado el 5 dic; faltan datos reales, equipo real y factura real |

## 4. Ruta crítica y fechas por bloque (construido y verificado)

Supuestos (est.): paso OC de servidor 3 a 5 h de punta a punta (M2 da 1.4 h para correcciones; un OC es 2 a 3 veces
mayor); 16-18 h útiles al día; 24 % de revisiones con un segundo ciclo (M4).

| Bloque | Ruta crítica | Optimista | Probable | Pesimista |
|---|---|---|---|---|
| E1 sin factura real | Paquete nuevo → actualización real → guion en pantalla | 7 dic | 8 dic | 10 dic |
| Fiscal real | Respuestas CE → SPEC-FIS-002 → adaptador → certificación | 12 dic (si responden el 8) | **sin fecha**: depende del proveedor | enero o cambio de proveedor |
| E2 (T1 a T4) | OC-06 → 07 → 08 → 09 → 10 → 11 → 12 → 13 → 14 → 18 → 19 → 30 → 32 → 28 (TE2:65); 16 pasos en serie en `Modulos/Taller` | 12 dic | 14 dic | 17 dic |
| V1-a | SYN-002 en serie (motor) → SYN-004 → SYN-003 | 12 dic | 14 dic | 17 dic |
| V1-b | Aprobación → F1 → F2 → F3; C1 → C4 (C4 tras F1) (V1B `iteraciones-propuestas.md:10-16`) | 12 dic | 15 dic | 18 dic |
| V1-c | Especificaciones → aprobación → CRM, REP, CORE en paralelo | 15 dic | 18 dic | 22 dic |
| V1-d | V1-a y T4 → traspasos → taller avanzado | 17 dic | 21 dic | 28 dic |
| V2 | ADR-015 y especificaciones → precios, lotes, flotillas → modo sin servidor (tras V1-a) | 19 dic | 23 dic | enero |
| **Todo hasta V2** | Capacidad: ≈ 150 it. ÷ 14-17 it./día (4-5 programadores × 3.5) ≈ 9-11 días + esperas | **19 dic** | **22-24 dic** | **enero** |

El 19 de diciembre para «todo construido» es el escenario optimista: exige las 5 decisiones del resumen
hoy y ningún bloqueo externo. Con el recorte de §5 (palanca 6) la fecha probable baja a **16-17 dic** (est.).

## 5. Palancas, una por una

| # | Palanca | Ahorro (est.) | Riesgo | Costo | Veredicto |
|---|---|---|---|---|---|
| 1 | Trabajo continuo: delegación hasta el 19 dic (DEC-233 vence hoy a las 11:50) y agentes de noche | 3-4 días (pasar de 16 a 20 h útiles) | Decisiones provisionales que Ortega revierta | Tokens | **Sí**; mismas exclusiones de DEC-233 |
| 2 | 4 → 5 programadores (quinto solo en pantallas, sin integración .NET) | 1-2 días | Memoria: L46 (`docs/lecciones.md:94`) | Tokens | **Sí**, con tope de memoria vigilado |
| 3 | 6 o más programadores de servidor | <1 día | L46, L64, L65 (lecciones:94,130,133); fila de integración | Alto | **No** |
| 4 | Dos integraciones .NET locales a la vez | 0.5-1 día | MySQL en 2.51 de 3 GiB (M5); L64 y L65 | Subir tope o un MySQL por corrida | Solo tras prueba medida de 2 h, con permiso de Ortega (cambio de servidor) |
| 5 | Iteraciones de dos OC en la fila TAL | 0.5-1 día en la ruta crítica | Diffs mayores, más fallas de revisión | — | **Sí** (DEC-221 ya lo permite) |
| 6 | Recorte: V2, V1-c y taller avanzado a una segunda entrega | 5-7 días | Ninguno para el cliente: sus fases son E1, cotización, traspasos y sincronización; el taller y el CRM comercial no están (RM:123-134) | — | **Recomendado**; decide Ortega |
| 7 | Especificaciones V1-c, V1-d, V2 y ADR-015 escritas por agentes de documentos (≤ 3, no compilan, DEC-231) | 3-5 días de espera | Dudas de negocio sin dato | Tokens | **Sí**, como borradores |
| 8 | Aprobar especificaciones «por delegación» al coordinador | 1-2 días | Viola regla 1 y «no inventar políticas» si el coordinador decide negocio | — | **Descartada** en lo de negocio; sí en lo técnico. Ortega aprueba en lotes (9 y 11 dic) |
| 9 | CI: filtro de rutas del `instalador` (52 de 137 canceladas, M3) | 0.3 día | Bajo | Una ficha simple (`.github/`, un solo dueño) | **Sí** |
| 10 | Quitar Windows, segunda revisión Opus o mutaciones en dinero e inventario | 1 día | Viola DEC-109, DEC-170, DEC-110 | — | **Descartada** |
| 11 | Dos programadores en `Modulos/Taller` a la vez | 2 días | Viola la reserva por módulo (CLAUDE.md, exclusividad) | — | **Descartada** |
| 12 | Adelantar decisiones de Ortega (§7) | Evita paros de 1-3 días por bloque | — | Tiempo de Ortega | **Sí** |

## 6. Calendario día por día (escenario probable, con palancas 1, 2, 5, 7, 9, 12)

Carriles: **P1** servidor TAL (Sonnet; Opus en OC-11, 18, 19) · **P2** pantallas · **P3** servidor de otros
módulos · **P4** servidor SYN (V1-a) · **P5** servidor V1-b/V1-c · **E** documentos (≤ 3) · **R** revisor ·
**A** aprobador (Opus). Una sola integración .NET local a la vez. Una fila, un dueño de `Modulos/<mod>`.

| Día | P1 | P2 | P3 | P4 | P5 | E | Demo que cierra el día |
|---|---|---|---|---|---|---|---|
| Dom 6 | OC-06 a `main` | Recorrido OC-22 con servidor | `recorridos` y `volumen` verdes; paquete nuevo | — | — | Borradores CRM-002, REP-002, avisos; ADR-015 | Configuración del taller y tipo concepto (ya en `main`) |
| Lun 7 | OC-07+08 | OC-22 contra OC-07 | Actualización real Linux/Windows; H-47 C | SYN-002 (1) | — | Historias V1-d y V2 | Abrir orden y recibir la unidad (T1); A: acta T1 |
| Mar 8 | OC-09+10 | Pantallas consola (SYN-003) | Anticipos y otro origen E2 (VEN) | SYN-002 (2) | F1 (si V1-b aprobada) | SPEC V2 | Guion E1 completo en pantalla; A: acta interna E1 |
| Mié 9 | OC-11 | OC-23 | Cobro de orden (POS) | SYN-002 (3) | F2 | Lote 1 para Ortega | Presupuesto y autorización con reserva (T2) |
| Jue 10 | OC-12+13 | OC-23 cierre | C1 requisición | SYN-002 (4) | F3 | Ajustes del lote 1 | Dos sucursales sincronizando en CI |
| Vie 11 | OC-29+14 | PC1 compras | C2 | SYN-004 | F4 o CRM-002 | Lote 2 (V1-c, V2) | Entregar pieza al técnico: salida de INV |
| Sáb 12 | OC-15+20 | OC-25 | C3 (Opus) | SYN-004 | OC-31 (CRM) | — | Actividades y tablero (T3) |
| Dom 13 | OC-16+17 | PC2 y PF1 | C4 (tras F1) | SYN-003 servidor | REP-002 | — | Consola central y licencias; A: acta V1-a |
| Lun 14 | OC-18 (Opus) | OC-24 | X1 V1-b | Traspasos (INV) | Avisos (CORE) | — | Requisición → orden → recepción → pago (V1-b) |
| Mar 15 | OC-19 (Opus) | OC-27 | Unidades pesadas (AUT); factura de orden (simulador) | Existencia en red | V2 precios por sucursal | — | Cierre técnico y documento comercial |
| Mié 16 | OC-30 | OC-26 | OC-32 (REP) | Traspasos cierre | V2 lotes y series | — | Entrega y cobro sin mover inventario |
| Jue 17 | OC-28 (PI-TAL) | Pantallas V1-c | Correcciones de actas | Taller avanzado (1) | V2 flotillas | — | Los 18 pasos del taller (E2); A: acta E2 |
| Vie 18 | Correcciones | Pantallas V2 | Volumen de todo | Taller avanzado (2) | Correcciones | — | Traspaso con existencia en red (V1-d parcial) |
| Sáb 19 | Congelado | Congelado | Paquete final | Congelado | Congelado | Guías | Recorrido integral E1 + E2 + V1-a + V1-b para Ortega |

Sin recorte, al 19 quedan **sin construir** (probable): taller avanzado (resto), modo sin servidor (V2) y parte
de V1-c. Fiscal real entra en P3 o P5 el día que lleguen las respuestas (2-3 días, PT:199).

## 7. Riesgos y bloqueos externos

| Bloqueo | De quién | Detiene | Mientras tanto |
|---|---|---|---|
| CE-13 y demás respuestas del proveedor; contador (CO-28, 29, 35; H-25) | Ortega, proveedor, contador | Fiscal real; aceptación completa de E1 | FIS sigue contra simulador y `fis` apagada; aceptar E1 en dos partes (RM:141) |
| Datos reales del cliente (catálogo, precios, existencias) | Cliente | Aceptación y operación | Datos ficticios de `docs/guia-de-prueba.md`, fuera del repositorio lo real |
| Equipo real (impresora, lector, cajón; H-07) | Ortega (DEC-223) | Aceptación de E1 | Nada que programar; fijar fecha |
| Demo y firma del cliente | Cliente | «Aceptado» | Actas internas listas para firmar |
| 25 dudas de V1-b | Ortega | V1-b | Programar E2 y V1-a |
| ADR-015 y especificaciones de V2 | Ortega | V2 | Borradores; recorte (palanca 6) |
| Hospedaje central (DEC-138) y DP-27 | Ortega | Operar V1-a, no construirlo | Construir y probar en CI |
| Delegación DEC-233 vence hoy 11:50 | Ortega | Lanzamientos nocturnos | Palanca 1 |
| MySQL de pruebas cerca del tope (M5) | Servidor | Integración local | Reinicio limpio antes de cada ola (D-7, DEC-222) |
| Fallas en cadena por ramas grandes | Equipo | Ruta crítica TAL | Tandas ≤ 2 en dinero e inventario (DEC-221) |

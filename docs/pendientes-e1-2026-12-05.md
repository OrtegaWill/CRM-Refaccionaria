# Lo que aún impide cerrar la primera entrega (E1) — corte 2026-12-05

Corte: sábado 2026-12-05, cerca de las 6:20 a.m., contra `origin/main` `71b3ec7c`. Solo lectura de documentos, `git` y
`gh`: no se compiló ni se corrieron pruebas. Fuentes: `docs/hallazgos/2026-12-05-*.md`, `docs/aceptacion/*2026-12-05*`,
`docs/hoja-decisiones-2026-12-05.md` y las fichas IT-292 a IT-328 (con las versiones de sus ramas). No cubre pendientes
que no estén en esas fuentes. El estado de ramas y PR cambia por minutos: hay sesiones trabajando.

Estados: **main** (integrado) · **PR** (abierto, sin fusionar) · **rama** (local, sin subir) · **sin atender** ·
**dueño** (decisión, dato o aceptación suya).

`M/` = `refaccionarias-platform/src/backend/Modulos/` · `app/` = `refaccionarias-platform/src/frontend/aplicacion/src/app/` ·
`H:x` = `docs/hallazgos/2026-12-05-x.md` · `A:x` = `docs/aceptacion/x-2026-12-05.md`.

## 1. Programado y pendiente de integrar (sin decisión del dueño)

Orden sugerido. «Sin acta» = no hay archivo de revisión en su worktree al corte (las simples no lo requieren, DEC-104).

| # | Punto | Estado | Origen | Siguiente paso | Archivos |
|---|---|---|---|---|---|
| 1 | Cerrar un traspaso recibido completo da 500 (rompe AC-INV-02); evento al consumir reserva; repetición con otros datos | rama IT-304; compleja, sin acta | H:inventario H-1 a H-3 | Revisión, PR, CI | `M/Inventarios/` |
| 2 | Paquete deja aplicaciones sin motor (AC-AUT-03); aviso de motor; sustituto inactivo; ficha con ceros | PR 181 (IT-303, revisión PASA; CI en curso) | H:catalogo H1, H5, H6, H10 | Fusionar con Linux y Windows en verde | `M/Automotriz/` |
| 3 | Reversas simultáneas de saldos iniciales (migración `fin/0005`) | rama IT-293 (PASA) | IT-293; H:actualizacion | PR y CI | `M/Finanzas/`, `database/migrations/fin/` |
| 4 | Importación: `12,50` se guarda como `1250`; se borran códigos; simulación que miente; historial paginado | rama IT-302; compleja, sin acta; la carpeta completa de integración de CAT no terminó en local | H:catalogo H2, H3, H7, H9 | Revisión, PR, CI | `M/Catalogo/` |
| 5 | Archivos de entidad de empresa y «moneda en uso» entre empresas | rama IT-292 (revisión NO VERIFICADO: falta ejecutar) | IT-292; H:aislamiento H-1 | PR; pasa a PASA con CI en verde | `M/Core/` |
| 6 | Aviso en el formulario de abono si otra pestaña tiene uno sin respuesta (sin bloquear) | rama IT-320 (lo técnico PASA; la falla de reserva se resolvió ampliándola) | A:POS-vivo-pendientes H1 | PR y CI | `app/credito/` |
| 7 | Reportes: orden por forma de pago, `saldoAFavor` duplicado entre sucursales, `sinCosto` | rama IT-309; compleja, sin acta | H:reportes-crm H-4 a H-6; A:AUDITORIA-aislamiento-rep-fin H2 | Revisión, PR, CI | `M/Reportes/` |
| 8 | Selector de concepto, importación y condiciones de tercero | PR 179 (IT-315, PASA; CI en curso) | H:pantallas-2 B1, B2, E1, E2, F1 | Fusionar | `app/catalogo/`, `app/terceros/` |
| 9 | Simulación en segundo plano no habilita «Aplicar» | rama IT-321 (sobre IT-315) | IT-315 | Tras PR 179: PR y CI | `app/catalogo/importacion.*` |
| 10 | `GET /crm/pendientes` con contraseña pendiente (403) y desborde de la ficha de parte | rama IT-319 (PASA) | IT-316 | PR y CI; repetir recorridos | `app/cascaron/`, `app/crm/`, `app/automotriz/` |
| 11 | Igual en indicadores de CRM | rama IT-326 (sobre IT-319) | IT-319-revision | PR y CI | `app/crm/indicadores.ts` |
| 12 | Errores sin capturar en conteo, ajuste y traspaso | rama IT-324 | IT-312-revision | PR y CI | `app/inventarios/` |
| 13 | Texto de «cotización ya creada» | rama IT-325 | IT-313-revision | PR y CI | mensajes de cotizaciones |
| 14 | Reportes: agrupación con orden da 422; exportación pierde el orden | PR 178 (IT-308; CI en curso) | H:reportes-crm H-1, H-2 | Fusionar | `app/reportes/` |
| 15 | CRM: «sin responsable» con tareas cerradas | PR 180 (IT-310; CI en curso; `ng test` solo en CI) | H:reportes-crm H-7 | Fusionar | `M/Crm/`, `app/crm/tareas.*` |
| 16 | Historial del tercero fuera de meta con volumen (migración `crm`) | rama IT-318, en curso con cambios sin commit | IT-317 | Terminar, medir, revisar; no relajar el umbral | `M/Crm/`, `database/migrations/crm/` |
| 17 | Pruebas literales AC-CORE-02, AC-CORE-03, AC-VEN-08 | rama IT-322 (PASA por lectura) | H:e1-sin-prueba P2 a P4 | PR, CI y actualizar matriz | `Pruebas/Integracion/Ventas/CriteriosLiteralesE1Pruebas.cs` |
| 18 | Pruebas literales AC-CORE-06, AC-COM-01, AC-TER-01, AC-SYN-01 | IT-327 en curso; sin commits propios al corte | H:e1-sin-prueba P5, P6 | Programar, revisar | `CriteriosLiteralesE1*.cs` |
| 19 | Escáner que escribe en «Cantidad», venta en espera que se pierde, saldo a favor, autorización, foco | IT-328 en curso (solo ficha) | H:teclado T1 a T5 | Programar. T4 está en `app/autorizacion/dialogo-autorizacion.ts` y la reserva dice `app/ventas/`: ampliar antes de tocarlo | `app/ventas/venta-mostrador.ts`, `dialogos-venta.ts`, `saldo-favor-dialogo.ts`, `app/autorizacion/` |
| 20 | Recorridos «teclado» (CP-POS-55) y «sin respuesta» | rama IT-305, con un cambio sin commit; sin acta | IT-305; A:OLA-POS-NOCHE C6 | Terminar, revisar, PR | `refaccionarias-platform/src/frontend/herramientas/recorrido/` |

## 2. Sin atender y programable o verificable sin el dueño

Por prioridad. Antes de asignar, el coordinador comprueba las reservas contra la tabla anterior.

| P | Punto | Origen | Siguiente paso | Archivos que tocaría |
|---|---|---|---|---|
| 1 | Actualización real de un paquete anterior (`f99e1f3d`) a `main`, en Linux y Windows, con datos y falla forzada: no verificada en ejecución | H:actualizacion | Corrida de verificación con el paquete final; versión distinta de la instalada | Ninguno de producto |
| 2 | `recorridos.yml` y `volumen.yml`: la única corrida que listó `gh` para cada uno salió en rojo (47511808928, 47511810932) | IT-316, IT-317; A:OLA-POS-NOCHE C8 | Repetirlos tras integrar IT-319 e IT-318. `VolumenDeRevisionDeNotas` (fiscal) quedó fuera | `.github/workflows/` solo si fallan |
| 3 | Dos ediciones simultáneas forman un ciclo de sustitutos | H:catalogo H8 | Iteración compleja, tras IT-302 | `M/Catalogo/Catalogo.Aplicacion/Conceptos.cs`; migración `cat` si se usa cerrojo |
| 4 | La búsqueda de mostrador por texto no usa descripción ni índice de texto completo | H:catalogo H4; IT-303 | Iteración compleja, tras IT-302 e IT-303; medir con volumen | `Conceptos.cs`, `Catalogo.Contratos/Contratos.cs`, `M/Automotriz/…/BusquedaDePartes.cs` |
| 5 | Repetir en vivo la búsqueda con Enter en la regla de descuento (C7), ya con PR 167 en `main` | A:POS-vivo-pendientes (c) | Comprobación en navegador | Ninguno |
| 6 | Cerrada la pestaña dueña, la otra dice hasta 3 minutos que el cobro sigue «en curso» | A:POS-vivo-pendientes H2; IT-320 (diagnóstico) | Iteración compleja; coordinar con H-03 | `app/pos/diario-de-cobro.ts`, `app/ventas/cobro.ts`, `venta-mostrador.ts`, `app/credito/` |
| 7 | No hay pantalla para editar una compra (`PUT /com/compras/{id}`) | H:compras, «Criterios de aceptación» | Confirmar contra IT-038 si quedó fuera; si no, programar | `app/compras/` |
| 8 | El panel de devolución muestra como recibida la cantidad original | IT-299 | Iteración chica | `app/compras/` |
| 9 | La simulación no avisa del cambio de unidad en un concepto con operaciones | IT-302 | Iteración, tras IT-302 | `Catalogo.Aplicacion/Importaciones.cs` |
| 10 | Repetir `ConsumirReserva` con otra reserva del mismo producto, almacén y cantidad devuelve el movimiento existente | IT-304 | El coordinador decide: columna (migración) o dejarlo anotado | `M/Inventarios/`, `database/migrations/inv/` |
| 11 | Cobro o movimiento que se resuelve solo no dice qué pasó; tras un 428 perdido queda «No hay conexión» | A:POS-H8-vivo obs. 3; A:POS-vivo-pendientes H3 | El coordinador decide si entra en E1 | `app/ventas/`, `app/credito/` |
| 12 | Menores: venta en espera acepta precio y descuento que `calcular` rechaza; revocar una PC pendiente no anula su código (DEC-112); posible 500 por interbloqueo en reversas; el respaldo instalado sigue siendo el viejo hasta una actualización correcta | H:dinero; H:sesiones-terminales obs. 1; IT-293; IT-300 | El coordinador decide cuáles se programan | `M/Caja/…/VentasEnEspera.cs`; `M/Sincronizacion/…/CasosDeUsoDeDispositivos.cs`; `M/Finanzas/`; `instalador/` |
| 13 | Observado en IT-303: aplicaciones manuales sin motor que ya existían se quedan si un tipo propio pasa a depender del motor | IT-303 | Cotejar contra BR-AUT-002 y decidir | `M/Automotriz/` |
| 14 | Criterios AC de E1 «con prueba hallada sin cotejar contenido» (9) en la tabla única de la matriz | IT-323 | Cotejar uno por uno antes del acta | `refaccionarias-platform/docs/09-testing/matriz-trazabilidad.md` |
| 15 | Documentos: `ter_importacion` falta en el modelo de datos; SPEC-TER-001 §5.1 aún cita dos errores que su propia nota declara inexistentes; precisiones de SPEC-AUT-001 §5.1; decir en el guion que en E1 ningún flujo crea reservas (confirmarlo) | IT-314; IT-303-revision; H:e1-sin-prueba P9 | Iteración de documentos | `docs/05-data-model/`, SPEC-TER-001, SPEC-AUT-001, guion de demo |
| 16 | Contrato y comportamiento que fija el coordinador: `total` del historial cuenta registros y no renglones; columnas de persona no ordenables (H-3 de reportes no se reprodujo: 422) | IT-302; IT-309 | Decidir; sin eso no se programa | `M/Catalogo/`, `M/Reportes/` |

## 3. Requiere decisión, dato o aceptación del dueño

Ids `H-nn` de `docs/hoja-decisiones-2026-12-05.md`. Ninguno está resuelto por este documento. La delegación DEC-215
vence hoy a las 8:00.

| Punto | Tipo | Siguiente paso | Al decidirse, tocaría |
|---|---|---|---|
| H-27 Aceptar la ola nocturna del POS (condiciones C1 a C8); C1 y C2 en `main` (IT-290) | aceptación | Probar con el guion de 10 minutos y responder | — |
| Aceptación final de E1 (dueño y representante del cliente de validación) | aceptación | Antes: sección 1 integrada y matriz cotejada | — |
| PAC sin elegir: fiscal solo cubierto con simulador (AC-FIS-01 a 03) | decisión | Elegirlo; «vender, facturar y cuadrar solo con el sistema» no se puede aceptar sin él (H:e1-sin-prueba) | módulo FIS |
| Datos reales del cliente de validación | dato | Entregar fuera del repositorio | — |
| H-01 Motivos de reversa de abono y de saldo inicial (C5; sin semilla) | dato | Entregar y dar de alta antes de la primera prueba | alta de datos |
| H-05 Motivos, formas de pago, tolerancia y tope de retiro | dato | Entregar | alta de datos |
| H-06 Datos del comprobante y leyenda del PDF con vehículo (CP-VEN-54) | dato | Entregar | configuración |
| H-07 Prueba de impresora, lector y cajón con equipo real (resto de C6) | dato y fecha | Fijar día y modelos | apertura de cajón (DEC-136), diseño posterior |
| H-02 Ratificar DEC-216, 217, 218 y el cierre de SC-026 | decisión | Responder A o B | COM y reglas de descuento si revierte |
| H-03 ¿Bloquear un segundo abono sin respuesta? | decisión | Con B o C: enmienda e iteración compleja | `app/credito/` (C: además servidor) |
| H-04 Alcance de la bitácora entre sucursales | decisión, luego programable | Con A: iteración | `M/Core/…/Transversales/Bitacora.cs`, `Core.Api/RutasTransversales.cs` |
| H-19 Recepción corregida a cero y `ultimoCosto` | decisión | Con A: iteración | `M/Compras/` |
| H-20 Proveedor bloqueado después de comprar | decisión | A: anotar en la especificación | SPEC-COM-001 o `M/Compras/` |
| H-21 Faltante en venta: traspaso o anticipo (FR-VEN-006) | decisión | A: solicitud de cambio; B: iteración compleja | `app/ventas/` y VEN |
| H-22 Inventario de pantallas con módulo apagado (C2-e) | decisión | A: propuesta, sin programar | documentos |
| H-23 Consulta de saldos iniciales con FIN apagado | decisión | A: iteración | `M/Finanzas/` |
| H-24 «Público en general» creado sin sesión | decisión | Anotar excepción o exigir evento | — |
| H-25 Nota de crédito (contador) | dato fiscal | Confirmar valores; bloquea emitirlas | `M/Fiscal/` |
| H-26 Condiciones de devolución (BR-VEN-010; DP-20) | dato | Definirlas; hoy no se programa | — |
| Sin especificación: cierre remoto de sesiones (FR-CORE-006) e invalidación al cerrar turno (DEC-085) | decisión (lo anota el coordinador) | Especificar o declarar fuera de E1 | CORE |

**Taller (H-08 a H-18, cotejo C-14 a C-17):** son de E2; no impiden cerrar E1. DEC-182 sigue vigente.

## 4. Ya corregido en `main` (no impide, salvo lo indicado)

| Punto | Iteración (PR) | Origen |
|---|---|---|
| Compras en servidor y pantalla: H1 a H9 | IT-298 (174), IT-299 (173) | H:compras |
| Mostrador, diálogos, arqueo, doble «Agregar», estado de cuenta: A1, A2, B1, C1, C2, D1, E1 | IT-313 (175), IT-296 (170), IT-297 (171) | H:pantallas |
| Conteo, escáner, mínimos y doble «Agregar» en inventario: A1 a A3, C1, D1 | IT-312 (177) | H:pantallas-2 |
| «En espera» con cantidad mal escrita y versión del abono | IT-294 (172) | IT-294 |
| Instalador y respaldo H1 a H4 (ficha y revisión: Windows se difería a la CI del PR) | IT-300 (169) | H:instalador |
| Textos y consulta de la reversa de abono (C1, C2) | IT-290 (166) | A:OLA-POS-NOCHE |
| Condición C4 (IT-288, 287, 268, 257) y búsqueda con Enter (C7, falta repetir en vivo) | PR 163 a 165 y 167 | A:OLA-POS-NOCHE; A:POS-vivo-pendientes |
| Matriz, estado de implementación y SPEC-VEN; traslados de taller | IT-295, 301, 307, 311, 314, 323 | varias |
| Flujos de recorridos y volumen, y diagnóstico de sus fallas | IT-306 (168), IT-316 (176), IT-317 | A:OLA-POS-NOCHE C8 |

Sin defecto demostrable por lectura (no equivale a probado): H:dinero, H:sesiones-terminales, H:actualizacion.

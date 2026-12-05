# Cobertura de requisitos funcionales E1 contra `main` — 2026-12-05

Corte: sábado 2026-12-05, 7:05 a 7:30 a.m., `main` en `2b5e2430`. Solo lectura: `grep` sobre
`src/backend/Modulos/` (rutas `Map*`, casos de uso, tareas) y `src/frontend/aplicacion/src/app/` y
`src/frontend/bibliotecas/` (rutas, pantallas, servicios); no se compiló ni se ejecutó nada.
Banderas de `entorno.ts`: todas las de E1 encendidas salvo `fis` (fiscal, fuera de este cotejo).

Universo: las ~110 filas con E1 de `EXP/02-requirements/requisitos-funcionales.md`. Excluido:
fiscal con PAC (SPEC-FIS-002 sin aprobar) y todo lo ya anotado en `docs/pendientes-e1-2026-12-05.md`
(entre otros FR-VEN-006 traspaso y anticipo, H-21; FR-POS-010 cajón, H-07; cierre remoto de sesiones
de FR-CORE-006; FR-TER-009 con módulo apagado, H-22; FR-POS-012, DP-08) y en `docs/hallazgos/`.

Este documento no declara aceptación ni firma por el cliente: la aceptación final es humana.

## Requisitos E1 no implementados o a medias

| FR | Qué falta | Evidencia (qué se buscó y dónde) | Cobertura |
|---|---|---|---|
| FR-CORE-006 (historial de accesos) | Consultar el historial de accesos. El caso de uso existe, pero no hay ruta ni pantalla | `ConsultarHistorialDeAccesos` en `Core.Aplicacion/CasosDeUsoDeSesion.cs:421`, solo registrado en `Core.Api/CoreModulo.cs:72`; ninguna ruta `Map*` lo usa (no hay `GET` de sesiones ni de accesos); «accesos» no aparece en ningún `.ts` del cliente | **Falta decisión:** SPEC-CORE-001 §6 no define ruta (solo `GET /core/sesiones/permisos`); la matriz lo da por cubierto con IT-015 e IT-016. Enmienda corta a la especificación y luego es programable (simple) |
| FR-INV-005 Reconciliación | Ver el resultado de la verificación y recalcular el saldo desde los movimientos. Hoy la tarea diaria `inv.saldos.verificar` escribe en `inv_verificacion` y deja un aviso en la bitácora del servidor; nadie lo ve en pantalla | `Inventarios.Aplicacion/Tareas.cs:23,59,75`; `Inventarios.Api/TareasPeriodicasDeInventarios.cs:81`; no hay ruta de verificación ni de recálculo en las 344 rutas; sin pantalla (`grep verificacion` en `app/inventarios`) | **Falta decisión:** SPEC-INV-001 §6, nota de la línea 137 y duda **T7** («rutas para consultar la verificación y ejecutar el recálculo») siguen abiertas |
| FR-INV-008 (alerta al cruzar el mínimo) | Que la alerta llegue a alguien. El evento se publica, pero ningún módulo lo consume; solo se ve por consulta (reporte «por agotarse», sugerencia de resurtido) | `inv.saldo.bajo_minimo`: `Inventarios.Contratos/DeclaracionInventarios.cs:30` y `Inventarios.Aplicacion/Libro.cs:470`; ninguna otra coincidencia en `Modulos/`; sin «alerta» en `app/inventarios` ni en `app/cascaron` | **Falta decisión:** SPEC-INV-002 §129 dice que «COM y CRM lo consumen por evento», pero ni SPEC-COM-001 ni SPEC-CRM-001 definen ese consumo ni su pantalla. Si basta el reporte, anotarlo en la especificación |
| FR-INV-015 Rotación (baja rotación) | Listar productos de baja rotación. Solo existe «sin movimiento» | `GET /inv/sin-movimiento` y el reporte `sin-movimiento` (`Reportes.Dominio/ReportesDeInventarioDefinidos.cs`); «baja rotación» no aparece en servidor ni en cliente | **Falta decisión:** SPEC-INV-002 §1 solo incluye «productos sin movimiento». Solicitud de cambio, o declararlo V1 |
| FR-VEN-001 (enviar la cotización) | Enviar la cotización. Imprimir sí existe: «Descargar PDF», `app/ventas/cotizaciones.ts:185`, y `GET /ven/cotizaciones/{id}/pdf` | `grep correo\|enviar\|smtp\|whatsapp` en `Modulos/` y en las pantallas de cotización: sin coincidencias | **Falta decisión:** SPEC-VEN-002 no menciona envío. Aclarar si descargar el PDF y mandarlo a mano cumple en E1 |
| FR-VEN-010 (cambio por otro producto) | Hacer el cambio como una sola operación. Hoy solo hay devolución con `reembolso` o `saldoFavor` y después una venta nueva | SPEC-VEN-003 línea 100 (resoluciones `reembolso` o `saldoFavor`); sin «cambio por» en `Ventas.Aplicacion` ni en `app/ventas/devolucion-panel.ts` | **Falta decisión:** la especificación no lo define y el FR tiene la política PENDIENTE (DP-20, ligada a H-26). Si devolver con saldo a favor y aplicarlo a la venta nueva cumple, anotarlo |

## Acotado por la propia especificación (no es falta, conviene que conste en el acta)

- FR-COM-004: el saldo a favor con el proveedor es **informativo** hasta que existan cuentas por pagar
  (V1). Fuente: SPEC-COM-001 §6.4 y duda T2; `Compras.Aplicacion/Devoluciones.cs:33`.

## Comprobados sin falta aparente (muestra; no equivale a probado)

FR-CORE-011, alcance de organización (`Transversales/Parametros.cs`, D-20); FR-CORE-012, divisiones
territoriales; FR-CORE-022 y 023; FR-CAT-005, conversiones (`Clasificaciones.cs`, `clasificacion-formulario.ts`);
FR-CORE-016 y FR-TER-010 (`archivos-de-entidad` en `tercero-ficha.ts`); FR-VEN-003, vencimiento
(`TareaDeVencimientoDeCotizaciones`); FR-CRM-003; FR-CRM-014, conversión (`Crm.Aplicacion/Seguimiento.cs:176`);
FR-REP-001 a 006 y 012 (catálogo de reportes, incluidos `kardex-resumido`, `negativos`, `por-agotarse`,
`ventas-bajo-margen` y `vendedores`); FR-SYN-005 (`CentralServicio` en `cascaron.ts`).

## Límites del cotejo

La revisión fue por palabras clave y nombres de rutas, sin leer cada caso de uso completo ni
ejecutar la aplicación. Ninguna de las seis filas bloquea por sí sola el criterio de E1 («vender,
facturar y cuadrar inventario solo con el sistema»). FR-INV-005 sí toca «cuadrar inventario»: hoy
una diferencia solo se detecta en el registro del servidor. Que bloquee o no lo decide el dueño.

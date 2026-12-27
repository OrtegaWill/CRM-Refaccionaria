# Matriz de trazabilidad

Fase 5 — 2026-11-29 — Estado: PROPUESTO. Generada a partir de los catálogos de requisitos, las historias, las especificaciones y los criterios; se regenera en cada iteración y antes de cada liberación.

Cadena [D-15 §5.4]: **Requisito → Regla de negocio → Historia → Especificación → Tarea → Código → Prueba**.

Las columnas Tarea y Código se llenan desde las fichas de iteración y las etiquetas de las pruebas. Puesto al día contra `main` (`2d184c6`, 2026-12-03): los requisitos construidos de TER, CAT, AUT, INV, COM, VEN, POS, FIN, REP y SYN-001 traen su iteración y su código; los de E2 (notificaciones y similares) dicen «planeado»; FIS, CRM y TAL estaban vacíos a esa fecha. Las filas E1 de FIS, FR-CRM-001 a 005 y 014 y FR-INV-006 se pusieron al día el 2026-12-04 (`bda0b494`; ver «Verificación de FIS, CRM y reservas»); TAL seguía vacío (se llenó con IT-560, ver la nota bajo su tabla). Las pruebas por clase están al final. Las filas FR-VEN-013 a 015, FR-FIN-011 y FR-POS-011 se pusieron al día el 2026-12-04 (`165b7b04`; ver «Verificación de POS, anticipos y abonos»); lo demás, incluida la tabla por clase, sigue a la fecha anterior. Las filas de VEN, FIN y POS se volvieron a comprobar contra `43e71d32` (IT-220; ver «Verificación de VEN, FIN y POS, cierre de C1»). Las pruebas de cada caso de CAT, TER y VEN están en «Verificación de CAT, TER y VEN» (`5144e910`). FIN y las iteraciones integradas desde el PR 109 se revisaron el 2026-12-04 contra `f8b90896` (IT-190; ver «Verificación de VEN, FIN e iteraciones desde el PR 109»). El 2026-12-04 (IT-223; SC-025) se aplicó DEC-209 a las filas FR-CORE-017, FR-CRM-003, FR-CRM-006, FR-REP-007, FR-TAL-036 y FR-TAL-050 y a los totales; no se agregó ni se ejecutó ninguna prueba. El 2026-12-04 (IT-274) se puso al día lo que cambia SC-026 (ver «Verificación de SC-026»). El 2026-12-05 (IT-289) se agregó lo integrado de IT-243 a IT-286 (ver «Verificación de IT-243 a IT-286»). El 2026-12-05, por la tarde (DEC-231), se agregó lo integrado de IT-292 a IT-356 y se puso al día la tabla de criterios de E1 (ver «Verificación de IT-292 a IT-356»). La trazabilidad hacia atrás (fuente → capacidad → requisito) está en `02-requirements/matriz-trazabilidad.md`.

Pruebas: `CP-…` son casos de `casos-prueba.md` (los que automatizan un criterio comparten número con su `AC-…`).

## CORE

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-CORE-001 | E1 | BR-CORE-001 | US-CORE-001 | SPEC-CORE-001 | CP-CORE-50 | IT-004 (servidor); IT-016 (cliente) | `Modulos/Core/`; `aplicacion/src/app/administracion/usuarios/` |
| FR-CORE-002 | E1 | BR-CORE-001 | US-CORE-001 | SPEC-CORE-001 | CP-CORE-50 | IT-004 (servidor); IT-016 (cliente) | `Modulos/Core/`; `aplicacion/src/app/administracion/usuarios/` |
| FR-CORE-003 | E1 | BR-CORE-005 | US-CORE-001 | SPEC-CORE-001 | CP-CORE-50 | IT-004 (servidor); IT-016 (cliente) | `Modulos/Core/`; `aplicacion/src/app/administracion/usuarios/` |
| FR-CORE-004 | E1 | BR-CORE-010 | US-CORE-002 | SPEC-CORE-001 | CP-CORE-51 | IT-015 (servidor); IT-016 (cliente) | `Modulos/Core/Core.Dominio/`, `database/migrations/core/0004`; `aplicacion/src/app/administracion/usuarios/` |
| FR-CORE-005 | E1 | BR-CORE-010 | US-CORE-003 | SPEC-CORE-001 | CP-CORE-52, CP-CORE-53 | IT-015 (servidor); IT-016 (cliente) | `Modulos/Core/Core.Dominio/`, `database/migrations/core/0004`; `aplicacion/src/app/administracion/usuarios/` |
| FR-CORE-006 | E1 | — | US-CORE-003 | SPEC-CORE-001 | CP-CORE-52, CP-CORE-53 | IT-015 (servidor); IT-016 (cliente) | `Modulos/Core/Core.Dominio/`, `database/migrations/core/0004`; `aplicacion/src/app/administracion/usuarios/` |
| FR-CORE-007 | E1 | — | US-CORE-004 | SPEC-CORE-001 | CP-CORE-01, CP-CORE-02 | IT-011 | `Anfitrion.Sucursal/Canal/`, `Core.Aplicacion/PermisosDeLaSesion.cs`, `Core.Dominio/EvaluadorDePermisos.cs`, `Core.Api/Rutas*.cs`, `core/0003` |
| FR-CORE-008 | E1 | BR-CORE-003 | US-CORE-004 | SPEC-CORE-001 | CP-CORE-01, CP-CORE-02 | IT-011 | `Anfitrion.Sucursal/Canal/`, `Core.Aplicacion/PermisosDeLaSesion.cs`, `Core.Dominio/EvaluadorDePermisos.cs`, `Core.Api/Rutas*.cs`, `core/0003` |
| FR-CORE-009 | E1 | BR-CORE-004, BR-CORE-011 | US-CORE-005 | SPEC-CORE-002 | CP-CORE-03, CP-CORE-04 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-010 | E1 | BR-CORE-003, BR-CORE-012 | US-CORE-006 | SPEC-CORE-002 | CP-CORE-05 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-011 | E1 | BR-CORE-013 | US-CORE-007 | SPEC-CORE-002 | CP-CORE-54 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-012 | E1 | — | US-CORE-007 | SPEC-CORE-002 | CP-CORE-54 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-013 | E1 | BR-CORE-006 | US-CORE-008 | SPEC-CORE-002 | CP-CORE-06 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-014 | E1 | BR-CORE-008 | US-CORE-009 | SPEC-CORE-002 | CP-CORE-07, CP-CORE-08 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-015 | E1 | BR-CORE-008 | US-CORE-009 | SPEC-CORE-002 | CP-CORE-07, CP-CORE-08 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-016 | E1 | BR-CORE-005 | US-CORE-010 | SPEC-CORE-002 | CP-CORE-55 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-017 | V1 | — | US-CORE-013 | SPEC-CORE-003 | CP-CORE-58, AC-CORE-10, AC-CORE-11 | planeado (V1; DEC-209, D17): en `main` solo existe la tabla `core_aviso`, sin rutas ni contrato | `database/migrations/core/0005` (tabla) |
| FR-CORE-018 | E1 | BR-CORE-001, BR-CORE-002 | US-CORE-004 | SPEC-CORE-001 | CP-CORE-01, CP-CORE-02 | IT-011 | `Anfitrion.Sucursal/Canal/`, `Core.Aplicacion/PermisosDeLaSesion.cs`, `Core.Dominio/EvaluadorDePermisos.cs`, `Core.Api/Rutas*.cs`, `core/0003` |
| FR-CORE-019 | V1 | — | US-SYN-014 | — | — | | |
| FR-CORE-020 | V1 | BR-CORE-009 | US-SYN-012 | — | — | | |
| FR-CORE-021 | E1 | BR-CORE-007 | US-CORE-011 | SPEC-CORE-002 | CP-CORE-56, CP-INV-05 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-022 | E1 | — | US-CORE-011 | SPEC-CORE-002 | CP-CORE-56, CP-INV-05 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
| FR-CORE-023 | E1 | — | US-CORE-012 | SPEC-CORE-002 | CP-CORE-57 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |

## SYN

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-SYN-001 | E1 | BR-SYN-003 | US-SYN-001 | SPEC-SYN-001 | CP-SYN-02, CP-SYN-03 | IT-017 (cliente); IT-018 (servidor) | `bibliotecas/nucleo/dispositivo/`, `administracion/pcs/`; `Modulos/Sincronizacion/`, `database/migrations/syn/0001`, comandos `codigo-primera-pc` y `desbloquear-usuario` |
| FR-SYN-002 | E1 | BR-SYN-002 | US-SYN-001 | SPEC-SYN-001 | CP-SYN-02, CP-SYN-03 | IT-017 (cliente); IT-018 (servidor) | `activar-pc/`, `dispositivo.servicio.ts`; `Modulos/Sincronizacion/`, `database/migrations/syn/0001`, comandos `codigo-primera-pc` y `desbloquear-usuario` |
| FR-SYN-003 | E1 | BR-SYN-001 | US-SYN-002 | SPEC-SYN-001 | CP-SYN-01, CP-SYN-50 | IT-017 (cliente); IT-018 (servidor) | `sesion.servicio.ts`, `sesion.interceptor.ts`; `Modulos/Sincronizacion/`, `database/migrations/syn/0001`, comandos `codigo-primera-pc` y `desbloquear-usuario` |
| FR-SYN-004 | E1 | BR-CORE-007 | US-SYN-002 | SPEC-SYN-001 | CP-SYN-01, CP-SYN-50 | IT-018, IT-026, IT-036 (servidor); IT-017 (cliente) | `Modulos/Sincronizacion/`; `database/migrations/syn/0001` a `syn/0006` |
| FR-SYN-005 | E1 | — | US-SYN-003 | SPEC-SYN-001 | CP-SYN-51 | IT-018, IT-026, IT-036 (servidor); IT-017 (cliente) | `Modulos/Sincronizacion/`; `database/migrations/syn/0001` a `syn/0006` |
| FR-SYN-006 | E1 | BR-SYN-004 | US-SYN-004 | SPEC-SYN-001 | CP-SYN-52 | IT-018, IT-026, IT-036 (servidor); IT-017 (cliente) | `Modulos/Sincronizacion/`; `database/migrations/syn/0001` a `syn/0006` |
| FR-SYN-007 | V1 | BR-SYN-004 | US-SYN-010 | — | — | | |
| FR-SYN-008 | V1 | BR-SYN-004 | US-SYN-010 | — | — | | |
| FR-SYN-009 | V1 | BR-SYN-005 | US-SYN-011 | — | — | | |
| FR-SYN-010 | V1 | BR-CORE-009 | US-SYN-012 | — | — | | |
| FR-SYN-011 | V1 | — | US-SYN-012 | — | — | | |
| FR-SYN-012 | V1 | — | US-SYN-013 | — | — | | |
| FR-SYN-013 | V2 | BR-SYN-006 | — (US-SYN-020 se reformuló para FR-SYN-014; SC-036) | — | — | | |
| FR-SYN-014 | V2 | BR-SYN-004, 005 | US-SYN-020 a 023 | — | — | | |
| FR-SYN-015 | V1 | BR-REP-001 | US-SYN-014 | — | — | | |

SPEC-SYN-002 (parcial, sin fila propia aquí), al 2026-12-13: IT-541, IT-546 e IT-558 aplican en el central `ven.documento.*`, el alta urgente, `ven.cotizacion.*` y el anticipo aplicado o regresado; IT-542 exporta la línea base de VEN (CP-SYN-71, `LineaBaseDeVentasPruebas`). Faltan las devoluciones y el anticipo recibido o devuelto (IT-551, sin fusionar).

## TER

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-TER-001 | E1 | BR-TER-001 | US-TER-001 | SPEC-TER-001 | CP-TER-01 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-002 | E1 | — | US-TER-001 | SPEC-TER-001 | CP-TER-01 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-003 | E1 | — | US-TER-002 | SPEC-TER-001 | CP-TER-50, CP-TER-54, CP-TER-55 | IT-023, IT-028, IT-383 (servidor); IT-024, IT-029, IT-383 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-004 | E1 | — | US-TER-002 | SPEC-TER-001 | CP-TER-50, CP-TER-54, CP-TER-55 | IT-023, IT-028, IT-383 (servidor); IT-024, IT-029, IT-383 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-005 | E1 | BR-TER-001 | US-TER-001 | SPEC-TER-001 | CP-TER-01 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-006 | E1 | BR-VEN-005 | US-TER-003 | SPEC-TER-001 | CP-TER-51, CP-VEN-02 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-007 | E1 | — | US-TER-003 | SPEC-TER-001 | CP-TER-51, CP-VEN-02 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-008 | E1 | BR-TER-001 | US-TER-001, US-TER-010 | SPEC-TER-001 | CP-TER-01 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-009 | E1 | BR-CRM-004 | US-TER-004, US-TAL-022 | SPEC-TER-001 | CP-TER-52, CP-TAL-72 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente); IT-200, IT-203 (solo lectura con módulo apagado); IT-216 (seguimiento por sucursal) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-010 | E1 | — | US-CORE-010 | SPEC-TER-001 | CP-CORE-55 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-011 | E1 | BR-TER-002 | US-TER-003 | SPEC-TER-001 | CP-TER-51, CP-VEN-02 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-012 | E1 | BR-TER-004 | US-TER-005, US-TER-006, US-TAL-001 | SPEC-TER-001 | CP-TER-02, CP-TER-53, CP-TAL-50 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |
| FR-TER-013 | E1 | BR-TER-005 | US-TER-001 | SPEC-TER-001 | CP-TER-01 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Terceros/`; `database/migrations/ter/0001` |

## CAT

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-CAT-001 | E1 | BR-CAT-001, BR-CAT-004 | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-002 | E1 | — | US-CAT-001, US-CAT-010 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-003 | E1 | BR-CAT-001 | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-004 | E1 | BR-CAT-005 | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-005 | E1 | — | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-006 | V1 | — | US-CAT-010 | — | — | | |
| FR-CAT-007 | E1 | BR-CAT-002 | US-CAT-004 | SPEC-CAT-001 | CP-CAT-01 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-008 | E1 | BR-CAT-006, BR-CAT-007 | US-CAT-004 | SPEC-CAT-001 | CP-CAT-01 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-009 | E1 | BR-CAT-002 | US-CAT-004 | SPEC-CAT-001 | CP-CAT-01 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-010 | V2 | BR-CAT-003 | US-CAT-011a, 011b | — | — | | |
| FR-CAT-011 | E1 | BR-VEN-006 | US-CAT-005 | SPEC-CAT-001 | CP-VEN-03 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-012 | V1 | BR-VEN-004 | US-VEN-022 | — | — | | |
| FR-CAT-013 | E1 | BR-CAT-001 | US-CAT-002, US-INV-003 | SPEC-CAT-001 | CP-CAT-02, CP-INV-51 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-014 | E1 | — | US-CAT-005 | SPEC-CAT-001 | CP-VEN-03 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-015 | E1 | — | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-016 | E1 | — | US-CAT-003 | SPEC-CAT-001 | CP-CAT-52 | IT-023, IT-028 (servidor); IT-024, IT-029 (cliente) | `Modulos/Catalogo/`; `database/migrations/cat/0001`, `cat/0002` |
| FR-CAT-017 | E2 | BR-CAT-005 | US-CAT-006 | SPEC-CAT-001 | CP-CAT-53 | planeado (E2): sin código en `main` | |

Alta urgente en mostrador (SPEC-CAT-003, DEC-264; FR-SYN-008 y 009 parciales y alta de concepto de SPEC-CAT-001), al 2026-12-13: IT-545 (servidor, `Catalogo.Aplicacion/AltaUrgente.cs`, `database/migrations/cat/0004`), IT-547 (pantalla, `aplicacion/src/app/catalogo/alta-urgente.ts`) e IT-546 (aplicación en el central, `cat/0005`); pruebas en `Pruebas/Integracion/Catalogo/` (`AltaUrgentePruebas`, `AplicacionDeCatalogoEnElCentralPruebas`). Falta adoptar o unir desde el central (CP-10).

## AUT

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-AUT-001 | E1 | BR-AUT-005 | US-AUT-001 | SPEC-AUT-001 | CP-AUT-04 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-002 | E1 | BR-AUT-001 | US-AUT-001 | SPEC-AUT-001 | CP-AUT-04 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-003 | E1 | BR-AUT-005 | US-AUT-001 | SPEC-AUT-001 | CP-AUT-04 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-004 | E1 | — | US-AUT-002 | SPEC-AUT-001 | CP-AUT-02, CP-AUT-50 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-005 | E1 | BR-AUT-004 | US-AUT-002 | SPEC-AUT-001 | CP-AUT-02, CP-AUT-50 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-006 | E1 | BR-AUT-001, BR-AUT-007 | US-AUT-002 | SPEC-AUT-001 | CP-AUT-02, CP-AUT-50 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-007 | E1 | BR-AUT-003 | US-AUT-003 | SPEC-AUT-001 | CP-AUT-01, CP-AUT-51 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-008 | E1 | BR-AUT-003, BR-AUT-004 | US-AUT-003 | SPEC-AUT-001 | CP-AUT-01, CP-AUT-51 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-009 | E1 | BR-AUT-002 | US-AUT-004 | SPEC-AUT-001 | CP-AUT-02, CP-AUT-03 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-010 | E1 | BR-AUT-006 | US-AUT-005 | SPEC-AUT-001 | CP-AUT-52, CP-VEN-54 | IT-048 (servidor); IT-032, IT-054 (cliente); IT-208 (paso a la cotización) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-011 | E1 | BR-TER-004 | US-TER-005, US-TAL-001 | SPEC-AUT-001 | CP-TER-53, CP-TAL-50 | IT-048 (servidor); IT-032, IT-054 (cliente) | `Modulos/Automotriz/`; `database/migrations/aut/0001`, `aut/0002` |
| FR-AUT-012 | E2 | — | US-AUT-006 | SPEC-AUT-001 | CP-AUT-53 | planeado (E2): sin código en `main` | |
| FR-AUT-013 | FUT | — | — | — | — | | |
| FR-AUT-014 | FUT | BR-AUT-009 | — | — | — | | |

## INV

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-INV-001 | E1 | — | US-INV-001 | SPEC-INV-001 | CP-INV-50 | IT-031 (servidor); IT-030 (cliente); IT-162 (pantalla de ubicaciones) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-002 | E1 | BR-INV-001, BR-INV-003 | US-INV-002, US-INV-003 | SPEC-INV-001 | CP-INV-01, CP-INV-02, CP-INV-05, CP-INV-51 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-003 | E1 | BR-INV-003 | US-INV-002 | SPEC-INV-001 | CP-INV-01, CP-INV-02, CP-INV-05 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-004 | E1 | BR-INV-002, BR-INV-004 | US-INV-002 | SPEC-INV-001 | CP-INV-01, CP-INV-02, CP-INV-05 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-005 | E1 | BR-INV-002 | US-INV-005 | SPEC-INV-001 | CP-INV-02, AC-INV-11, CP-INV-77 a CP-INV-89 | IT-031 (servidor); IT-030 (cliente); IT-371 (verificación y recálculo, servidor); IT-377 (su pantalla) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-006 | E1 | BR-INV-004, BR-INV-010 | US-INV-004 | SPEC-INV-001, SPEC-TAL-003 | CP-INV-03, CP-INV-52, CP-INV-55 a CP-INV-61 | IT-031 (servidor); IT-030 (cliente); IT-160 (correcciones que respetan reservas), IT-162 (pantalla) | `Modulos/Inventarios/` (`IReservas`, `Reservas.cs`); `database/migrations/inv/0001` a `inv/0005` (`reserva_id` en el movimiento, IT-386, H-37); `aplicacion/src/app/inventarios/reservas.ts`; prueba `Inventarios/ReservasYNegativosPruebas.cs` (`BR_INV_009_H37_…`) |
| FR-INV-007 | E1 | BR-INV-012 | US-INV-004 | SPEC-INV-001 | CP-INV-03, CP-INV-52 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-008 | E1 | — | US-INV-010 | SPEC-INV-002 | CP-INV-53 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0002` |
| FR-INV-009 | E1 | BR-INV-005 | US-INV-007 | SPEC-INV-002 | CP-INV-07, CP-INV-62 a CP-INV-68, AC-INV-10, CP-INV-69 a CP-INV-76 | IT-031 (servidor); IT-030 (cliente); IT-160 (conteos sin doble ajuste); IT-356 (corte del conteo en la captura de cada línea, servidor; pantalla en IT-358, sin integrar) | `Modulos/Inventarios/`; `database/migrations/inv/0002` |
| FR-INV-010 | E1 | BR-INV-001, BR-INV-005 | US-INV-008 | SPEC-INV-002 | CP-INV-01 | IT-031 (servidor); IT-030 (cliente); IT-167 (servidor), IT-174 (pantalla): ajuste sin respuesta | `Modulos/Inventarios/`; `database/migrations/inv/0002`; `aplicacion/src/app/inventarios/ajuste-formulario-envio.ts` |
| FR-INV-011 | E1 | — | US-INV-005 | SPEC-INV-001 | CP-INV-02 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-012 | E1 | BR-INV-008 | US-INV-006 | SPEC-INV-001 | CP-INV-09 | IT-031 (servidor); IT-030 (cliente); IT-162 (pantalla de valuación) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-013 | E1 | BR-INV-007 | US-INV-009, US-INV-020 | SPEC-INV-002, SPEC-INV-003 | CP-INV-08, AC-INV-12, AC-INV-13 | IT-031 (servidor); IT-030 (cliente); IT-167 (servidor), IT-174 (pantalla): traspaso sin respuesta | `Modulos/Inventarios/`; `database/migrations/inv/0002`; `bibliotecas/nucleo/inventarios/diario-de-solicitudes.ts` |
| FR-INV-014 | E1 | BR-INV-006 | US-INV-011 | SPEC-INV-001 | CP-INV-06, CP-INV-54 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-015 | E1 | — | US-INV-010 | SPEC-INV-002 | CP-INV-53 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0002` |
| FR-INV-016 | V1 | BR-AUT-006 | US-INV-021 | SPEC-INV-003 | AC-INV-14 | planeado (V1-d; SPEC-INV-003 aprobada, DEC-239) | |
| FR-INV-017 | E1 | BR-INV-009 | US-INV-002 | SPEC-INV-001 | CP-INV-01, CP-INV-02, CP-INV-05 | IT-031 (servidor); IT-030 (cliente); IT-167, IT-174 (identificador de ajuste y traspaso) | `Modulos/Inventarios/`; `database/migrations/inv/0001` a `inv/0004` |
| FR-INV-018 | V2 | — | US-INV-030 | — | — | | |
| FR-INV-019 | E2 | BR-INV-003, BR-INV-009 | US-TAL-013 | SPEC-INV-001, SPEC-TAL-003 | CP-TAL-07, CP-TAL-08, CP-TAL-64 | planeado (E2): sin código en `main` | |
| FR-INV-020 | FUT | — | — | — | — | | |

## COM

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-COM-001 | E1 | — | US-COM-001 | SPEC-COM-001 | CP-COM-50 | IT-046, IT-058 (servidor); IT-038, IT-052 (cliente) | `Modulos/Compras/`; `database/migrations/com/0001` |
| FR-COM-002 | E1 | BR-COM-005, BR-INV-003 | US-COM-002 | SPEC-COM-001 | CP-INV-09, CP-COM-01 | IT-046, IT-058 (servidor); IT-038, IT-052 (cliente) | `Modulos/Compras/`; `database/migrations/com/0001` |
| FR-COM-003 | E1 | BR-COM-002 | US-COM-002 | SPEC-COM-001 | CP-INV-09, CP-COM-01 | IT-046, IT-058 (servidor); IT-038, IT-052 (cliente) | `Modulos/Compras/`; `database/migrations/com/0001` |
| FR-COM-004 | E1 | BR-COM-003 | US-COM-003 | SPEC-COM-001 | CP-COM-51 | IT-046, IT-058 (servidor); IT-038, IT-052 (cliente) | `Modulos/Compras/`; `database/migrations/com/0001` |
| FR-COM-005 | V1 | BR-COM-005 | US-COM-013 | — | — | | |
| FR-COM-006 | V1 | — | US-COM-010 | SPEC-COM-002 | — | | |
| FR-COM-007 | V1 | — | US-COM-011 | SPEC-COM-002 | — | | |
| FR-COM-008 | V1 | BR-COM-004 | US-COM-012, US-COM-016 | SPEC-COM-002 | — | | |
| FR-COM-009 | E1 | — | US-INV-010 | SPEC-INV-002 | CP-INV-53 | IT-031 (servidor); IT-030 (cliente) | `Modulos/Inventarios/`; `database/migrations/inv/0002` |
| FR-COM-010 | E1 | — | US-COM-001 | SPEC-COM-001 | CP-COM-50 | IT-046, IT-058 (servidor); IT-038, IT-052 (cliente) | `Modulos/Compras/`; `database/migrations/com/0001` |
| FR-COM-011 | V1 | BR-COM-001 | US-COM-013 | — | — | | |
| FR-COM-012 | V2 | — | US-COM-020 | — | — | | |
| FR-COM-013 | V1 | BR-INV-004 | US-COM-014 | — | — | | |

## VEN

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-VEN-001 | E1 | BR-VEN-001 | US-VEN-007 | SPEC-VEN-002 | CP-CAT-01, CP-VEN-51, CP-VEN-54 | IT-047 (servidor); IT-042, IT-052 (cliente). CP-VEN-54: IT-201 (PR 126), IT-208 (PR 135) | `Modulos/Ventas/`; `database/migrations/ven/0002`, `ven/0013`; `aplicacion/src/app/ventas/` |
| FR-VEN-002 | E1 | BR-VEN-002 | US-VEN-008 | SPEC-VEN-002 | CP-VEN-06 | IT-047 (servidor); IT-042, IT-052 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0002` |
| FR-VEN-003 | E1 | BR-CRM-003 | US-VEN-007 | SPEC-VEN-002 | CP-CAT-01, CP-VEN-51 | IT-047 (servidor); IT-042, IT-052 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0002` |
| FR-VEN-004 | E1 | BR-VEN-007 | US-VEN-002 | SPEC-VEN-001 | CP-VEN-05, CP-VEN-07 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |
| FR-VEN-005 | E1 | BR-VEN-008, BR-INV-009 | US-VEN-003 | SPEC-VEN-001 | CP-INV-04, CP-INV-05, CP-VEN-04 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |
| FR-VEN-006 | E1 | BR-VEN-003 | US-VEN-002 | SPEC-VEN-001 | CP-VEN-05, CP-VEN-07 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |
| FR-VEN-007 | E1 | BR-VEN-004, BR-VEN-005 | US-VEN-001 | SPEC-VEN-001 | CP-VEN-01, CP-VEN-02 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |
| FR-VEN-008 | E1 | BR-VEN-005, BR-VEN-006 | US-VEN-004 | SPEC-VEN-001 | CP-CORE-03, CP-VEN-03 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |
| FR-VEN-009 | E1 | BR-VEN-009 | US-VEN-009 | SPEC-VEN-003 | CP-VEN-08 | IT-050 (servidor); IT-042, IT-054 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0003`, `ven/0004` |
| FR-VEN-010 | E1 | BR-VEN-010, BR-VEN-013 | US-VEN-010 | SPEC-VEN-003 | CP-VEN-09, CP-VEN-52 | IT-050 (servidor); IT-042, IT-054 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0003`, `ven/0004` |
| FR-VEN-011 | V1 | BR-INV-010 | US-VEN-020 | — | — | | |
| FR-VEN-012 | V1 | BR-INV-010, BR-INV-012 | US-VEN-021 | — | — | | |
| FR-VEN-013 | E2 | BR-VEN-012 | US-VEN-011 | SPEC-VEN-003 | CP-VEN-53 | IT-084, IT-100, IT-103 (servidor); IT-101, IT-102, IT-107 a IT-110 (cliente y menores); IT-104 (recorrido; revisión `IT-104-revision.md`, PASA), IT-170 (recorrido repetido), IT-171 (quién autoriza devolver), IT-185 e IT-192 (envíos en pantalla), IT-191 (reembolso en efectivo por rol); IT-558 (el central aplica `aplicado` y `regresado`), IT-569 (anticipo con orden de taller) | `Modulos/Ventas/` (`Anticipos.cs`, `RutasDeAnticipos.cs`), `Modulos/Caja/` (`Anticipos.cs`); `database/migrations/ven/0009`, `pos/0006`; `aplicacion/src/app/ventas/anticipo*.ts`; bandera `anticipos` encendida en producción (D-04 y D-05, IT-171, PR 112) |
| FR-VEN-014 | E1 | BR-VEN-011 | US-VEN-012 | SPEC-TAL-004, SPEC-VEN-003 | CP-VEN-10 | IT-040 (modelo); IT-086 (servidor); IT-538 (lo llama el cierre de TAL) | `database/migrations/ven/0001` (`surtida_por_origen`); `Ventas.Aplicacion/DocumentosPorOrigen.cs` (contrato en proceso; lo llama `Taller.Aplicacion/CierreTecnico.cs`) |
| FR-VEN-015 | E1 | BR-TAL-012 | US-VEN-012 | SPEC-TAL-004, SPEC-VEN-003 | CP-VEN-10 | IT-040 (modelo); IT-086 (servidor); IT-538 (lo llama el cierre de TAL) | `database/migrations/ven/0001` (`origen_tipo`, `origen_id`); `Ventas.Aplicacion/DocumentosPorOrigen.cs` |
| FR-VEN-016 | E1 | BR-FIN-002 | US-VEN-006 | SPEC-VEN-001 | CP-FIN-01 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |
| FR-VEN-017 | V2 | BR-VEN-014 | US-VEN-030a | — | — | | |
| FR-VEN-019 | E1 | BR-VEN-004 | US-VEN-001, US-VEN-022 | SPEC-VEN-001 | CP-VEN-01, CP-VEN-02 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |

## POS

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-POS-001 | E1 | BR-POS-001, BR-POS-005 | US-POS-001 | SPEC-POS-001 | CP-POS-01, CP-POS-50 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049 (cliente) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-002 | E1 | — | US-VEN-002 | SPEC-VEN-001 | CP-VEN-05, CP-VEN-07 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |
| FR-POS-003 | E1 | — | US-VEN-005 | SPEC-VEN-001 | CP-VEN-50 | IT-040, IT-051 (servidor); IT-033, IT-049 (cliente) | `Modulos/Ventas/`; `database/migrations/ven/0001` |
| FR-POS-004 | E1 | BR-POS-002 | US-POS-002 | SPEC-POS-001 | CP-POS-03, CP-POS-51, CP-POS-56, CP-POS-57 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049 (cliente); IT-182, IT-184, IT-185, IT-192 (envíos de dinero); IT-209 (marca de copia) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-005 | E1 | — | US-POS-003 | SPEC-POS-001 | CP-VEN-05, CP-POS-52 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049 (cliente) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-006 | E1 | — | US-POS-004 | SPEC-POS-001 | CP-POS-53 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049 (cliente) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-007 | E1 | BR-POS-003 | US-POS-005 | SPEC-POS-001 | CP-POS-02, CP-POS-54 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049 (cliente) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-008 | E1 | BR-POS-004 | US-POS-005 | SPEC-POS-001 | CP-POS-02, CP-POS-54 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049 (cliente) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-009 | E1 | — | US-POS-006 | SPEC-POS-001 | CP-POS-55 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049, IT-164 (F4 consulta precio, cliente). IT-166 (cotizar y facturar, cliente) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-010 | E1 | — | US-POS-003 | SPEC-POS-001 | CP-VEN-05, CP-POS-52 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049 (cliente) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-011 | E1 | BR-TAL-010 | US-POS-007, US-FIN-002 | SPEC-POS-001, SPEC-TAL-004 | CP-FIN-03, CP-TAL-10 | Abonos: IT-045 (servidor), IT-106 (reimpresión). Anticipos: IT-084, IT-100 a IT-102. Órdenes de servicio (E2): pendiente | Abonos y anticipos: `Modulos/Caja/` (`Abonos.cs`, `Anticipos.cs`); `aplicacion/src/app/credito/`, `ventas/anticipo*.ts`. Órdenes: sin módulo TAL |
| FR-POS-012 | E1 | — | US-POS-002 | SPEC-POS-001 | CP-POS-03, CP-POS-51, CP-POS-56, CP-POS-57 | IT-041, IT-044, IT-045, IT-059 (servidor); IT-033, IT-049 (cliente); IT-182, IT-184, IT-185, IT-192 (envíos de dinero); IT-209 (marca de copia) | `Modulos/Caja/`; `database/migrations/pos/0001` a `pos/0005` |
| FR-POS-013 | FUT | — | — | — | — | | |

## FIN

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-FIN-001 | E1 | BR-FIN-001 | US-FIN-001 | SPEC-FIN-001 | CP-FIN-01, CP-FIN-02 | IT-043 (servidor); IT-038, IT-049 (cliente); IT-195 (casos CP-FIN); IT-353 (autorización de excedente ligada al cliente, H-48 A) | `Modulos/Finanzas/`; `database/migrations/fin/0001`, `fin/0002` |
| FR-FIN-002 | E1 | BR-FIN-002 | US-FIN-001 | SPEC-FIN-001 | CP-FIN-01, CP-FIN-02 | IT-043 (servidor); IT-038, IT-049 (cliente); IT-195 (casos CP-FIN) | `Modulos/Finanzas/`; `database/migrations/fin/0001`, `fin/0002` |
| FR-FIN-003 | E1 | BR-FIN-004 | US-FIN-002 | SPEC-FIN-001 | CP-FIN-03 | IT-043 (servidor); IT-038, IT-049 (cliente); IT-195 (CP-FIN-03); IT-355 (reversa tras devolución, DEC-219 H-45 A) | `Modulos/Finanzas/`; `database/migrations/fin/0001`, `fin/0002` |
| FR-FIN-004 | E1 | BR-FIN-003 | US-FIN-002 | SPEC-FIN-001 | CP-FIN-03 | IT-043 (servidor); IT-038, IT-049 (cliente); IT-185, IT-192 (abono y reversa en pantalla); IT-195 (CP-FIN-03); IT-355 (reversa tras devolución, DEC-219 H-45 A) | `Modulos/Finanzas/`; `database/migrations/fin/0001`, `fin/0002` |
| FR-FIN-005 | E1 | BR-FIN-004 | US-FIN-002, US-FIN-010 | SPEC-FIN-001 | CP-FIN-03 | IT-043 (servidor); IT-038, IT-049 (cliente); IT-195 (CP-FIN-03) | `Modulos/Finanzas/`; `database/migrations/fin/0001`, `fin/0002` |
| FR-FIN-006 | V1 | BR-CRM-002 | US-FIN-010 | — | — | | |
| FR-FIN-007 | V1 | BR-FIN-004 | US-FIN-011, US-FIN-011a, US-COM-017, US-FIN-013 | SPEC-FIN-002, SPEC-COM-002 | — | | |
| FR-FIN-008 | V1 | BR-FIN-003 | US-FIN-011, US-FIN-011b, US-FIN-011c, US-COM-017 | SPEC-FIN-002, SPEC-COM-002 | — | | |
| FR-FIN-009 | V1 | — | US-FIN-012 | — | — | | |
| FR-FIN-010 | V1 | — | US-FIN-012 | — | — | | |
| FR-FIN-011 | E2 | BR-VEN-012 | US-VEN-011 | SPEC-FIN-001, SPEC-VEN-003 | CP-VEN-53 | IT-084, IT-103 (servidor); IT-102 (cliente) | Lo resuelve VEN, no FIN (SPEC-VEN-003 §5.1): `Ventas.Aplicacion/Anticipos.cs`, `HistorialDeAnticipos.cs`; `database/migrations/ven/0009` |
| FR-FIN-012 | E1 | BR-FIN-004 | US-VEN-010 | SPEC-FIN-001, SPEC-VEN-003 | CP-VEN-09, CP-VEN-52 | IT-043 (servidor); IT-038, IT-049 (cliente); IT-162 (pantalla de saldos a favor) | `Modulos/Finanzas/`; `database/migrations/fin/0001`, `fin/0002` |

## FIS

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-FIS-001 | E1 | BR-FIS-001 | US-FIS-002 | SPEC-FIS-001 | CP-FIS-01, CP-FIS-51 | IT-064 (servidor); IT-068, IT-091 (cliente). Falta apoyo en la constancia (solo captura) | `Modulos/Fiscal/` (`/receptores`); `database/migrations/fis/0001`; `aplicacion/src/app/fiscal/` |
| FR-FIS-002 | E1 | BR-FIS-005 | US-FIS-001 | SPEC-FIS-001 | CP-FIS-50 | IT-064 (servidor); IT-068 (cliente). Valores por validar por el contador | `Modulos/Fiscal/` (`/claves-concepto`, `/unidades`, catálogos); `database/migrations/fis/0001`; `aplicacion/src/app/fiscal/` |
| FR-FIS-003 | E1 | BR-FIS-002 | US-FIS-002 | SPEC-FIS-001 | CP-FIS-01, CP-FIS-51 | IT-063, IT-072, IT-090 (servidor); IT-091 (cliente); en el PR 103: IT-132 (vista previa `POST /comprobantes/revisar`, servidor y cliente). Falta el PAC real (solo simulador) y el envío por correo | `Modulos/Fiscal/` y `Fiscal.Simulador`; `database/migrations/fis/0002`; `aplicacion/src/app/fiscal/` |
| FR-FIS-004 | E1 | BR-FIS-002 | US-FIS-002 | SPEC-FIS-001 | CP-FIS-01, CP-FIS-51 | IT-072 (servidor); IT-091 (cliente) | `Modulos/Fiscal/`; `database/migrations/fis/0002`; `aplicacion/src/app/fiscal/` |
| FR-FIS-005 | E1 | BR-FIS-001 | US-FIS-004 | SPEC-FIS-001 | CP-FIS-02, CP-FIS-52 | IT-063, IT-092 (servidor); IT-112 (avisos de cola y certificado junto al del plazo); IT-118, IT-120 (cliente: factura global, cola, ventas sin comprobante e historial). En el PR 103: IT-132 (facturar desde las ventas sin comprobante) e IT-135 (prueba de AC-FIS-02). Faltan emisión automática y amparar ventas tardías | `Modulos/Fiscal/` (`Globales/`); `database/migrations/fis/0003`; `aplicacion/src/app/fiscal/` (`factura-global.ts`, `cola-fiscal.ts`) |
| FR-FIS-006 | E1 | BR-FIS-003 | US-FIS-005 | SPEC-FIS-001 | CP-FIS-53, CP-FIS-55 a CP-FIS-58 | IT-063 (armado), IT-117 (servidor: el egreso nace solo de la devolución; sin pantalla propia). Requiere los parámetros F13 del contador; IT-161 (reintento de un egreso rechazado, descartado o cancelado, con pantalla) | `Modulos/Fiscal/` (`NotasDeCredito/`, `Fiscal.Api/EmisorDeNotasDeCredito`); `database/migrations/fis/0004`; `Pruebas/Integracion/Fiscal/NotaDeCreditoPruebas`; `database/migrations/fis/0006` |
| FR-FIS-007 | E1 | BR-CORE-003 | US-FIS-005 | SPEC-FIS-001 | CP-FIS-53 | En el PR 103: IT-119 (servidor: cancelar y sustituir), IT-121 (cliente: cancelar 02 y 03 y sustituir), IT-122 (servidor: descartar, verificar y `acciones`; sin pantalla de descartar ni de verificar). Contra el simulador; motivo 04 no disponible. En `main`, solo el puerto `CancelarAsync` y el simulador | En el PR 103: `Modulos/Fiscal/`; `database/migrations/fis/0005`; `aplicacion/src/app/fiscal/` (`cancelar-sustituir.ts`); `Pruebas/Integracion/Fiscal/CancelacionYSustitucionPruebas`, `DescartarYVerificarPruebas` |
| FR-FIS-008 | E1 | BR-FIS-004 | US-FIS-003 | SPEC-FIS-001 | CP-FIS-03 | IT-072, IT-112 (servidor); IT-091 (cliente); en el PR 103: IT-122 (descartar y verificar, servidor) | `Modulos/Fiscal/` (`Cola/`); `database/migrations/fis/0002`; `aplicacion/src/app/fiscal/` |
| FR-FIS-009 | V1 | BR-FIS-002 | US-FIS-010 | — | — | | |
| FR-FIS-010 | V1 | — | US-FIS-011 | — | — | | |
| FR-FIS-011 | E2 | BR-FIS-002 | US-FIS-006 | SPEC-FIS-001 | CP-FIS-01, CP-FIS-54 | | |
| FR-FIS-012 | V2 | — | US-VEN-030b | — | — | | |
| FR-FIS-013 | E1 | BR-CORE-010, BR-FIS-005 | US-FIS-001 | SPEC-FIS-001 | CP-FIS-50 | IT-064, IT-075 (servidor); IT-068 (cliente). Falta la ruta de credenciales del PAC | `Modulos/Fiscal/` (`/emisor`, `/sucursal`, certificados); `database/migrations/fis/0001`; `aplicacion/src/app/fiscal/` |

## CRM

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-CRM-001 | E1 | BR-CRM-002 | US-CRM-001 | SPEC-CRM-001 | CP-CRM-03 | IT-060 (servidor); IT-061, IT-078 (cliente y encendido) | `Modulos/Crm/`; `database/migrations/crm/0001`; `aplicacion/src/app/crm/` |
| FR-CRM-002 | E1 | BR-CRM-002 | US-CRM-002 | SPEC-CRM-001 | CP-CRM-01, CP-CRM-50 | IT-060 (servidor); IT-061, IT-078 (cliente y encendido) | `Modulos/Crm/`; `database/migrations/crm/0001`; `aplicacion/src/app/crm/` |
| FR-CRM-003 | E1 | — | US-CRM-002 | SPEC-CRM-001 | CP-CRM-01, CP-CRM-50 | IT-060 (servidor); IT-061, IT-078 (cliente y encendido). Solo la parte E1 (en pantalla); la bandeja es V1 (DEC-209, D17) | `Modulos/Crm/`; `database/migrations/crm/0001`; `aplicacion/src/app/crm/` |
| FR-CRM-004 | E1 | BR-CRM-004 | US-TER-004 | SPEC-CRM-001 | CP-TER-52 | IT-060 (servidor); IT-061, IT-078 (cliente y encendido); IT-172, IT-173 (historial de ventas); IT-216 (seguimiento por sucursal, DEC-209 H5) | `Modulos/Crm/`; `database/migrations/crm/0001`; `aplicacion/src/app/crm/`; secciones `ISeccionHistorialTercero` en CRM, VEN (cotizaciones, anticipos) y FIN |
| FR-CRM-005 | E1 | BR-CRM-003 | US-CRM-003 | SPEC-CRM-001 | CP-CRM-02 | IT-060 (servidor); IT-061, IT-078 (cliente y encendido); IT-070 (índice en `ven`) | `Modulos/Crm/`; `database/migrations/crm/0001`; `aplicacion/src/app/crm/`; `database/migrations/ven/0007` |
| FR-CRM-006 | E2 | — | US-CRM-004 | SPEC-CRM-001, SPEC-TAL-005 | CP-CRM-51 | planeado (E2): sin código en `main` | |
| FR-CRM-007 | V1 | — | US-CRM-013 | SPEC-CRM-002 | AC-CRM-08 | planeado (V1-c; SPEC-CRM-002 aprobada, DEC-238) | |
| FR-CRM-008 | V1 | BR-CRM-001 | US-CRM-010 | SPEC-CRM-002 | AC-CRM-04 | planeado (V1-c; SPEC-CRM-002 aprobada, DEC-238) | |
| FR-CRM-009 | V1 | BR-CRM-001 | US-CRM-010 | SPEC-CRM-002 | AC-CRM-04 | planeado (V1-c; SPEC-CRM-002 aprobada, DEC-238) | |
| FR-CRM-010 | V1 | BR-CRM-003 | US-CRM-011 | SPEC-CRM-002 | AC-CRM-05, AC-CRM-06 | planeado (V1-c; SPEC-CRM-002 aprobada, DEC-238) | |
| FR-CRM-011 | V1 | — | US-CRM-011 | SPEC-CRM-002 | AC-CRM-06 | planeado (V1-c; SPEC-CRM-002 aprobada, DEC-238) | |
| FR-CRM-012 | V1 | — | US-CRM-012 | SPEC-CRM-002 | AC-CRM-07 | planeado (V1-c; SPEC-CRM-002 aprobada, DEC-238) | |
| FR-CRM-013 | V2 | — | — | — | — | | |
| FR-CRM-014 | E1 | BR-REP-001 | US-CRM-003, US-CRM-012 | SPEC-CRM-001 | CP-CRM-02 | IT-060 (servidor); IT-061, IT-078 (cliente y encendido). Solo los dos indicadores E1 | `Modulos/Crm/`; `database/migrations/crm/0001`; `aplicacion/src/app/crm/` |

## REP

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-REP-001 | E1 | BR-REP-001 | US-REP-001 | SPEC-REP-001 | CP-REP-50 | IT-056 partes 1 a 4 (servidor; ver nota bajo la tabla); IT-057 (cliente) | `Modulos/Reportes/`; `database/migrations/rep/0001` |
| FR-REP-002 | E1 | BR-REP-001 | US-REP-002 | SPEC-REP-001 | CP-REP-51 | IT-056 partes 1 a 4 (servidor; ver nota bajo la tabla); IT-057 (cliente) | `Modulos/Reportes/`; `database/migrations/rep/0001` |
| FR-REP-003 | E1 | BR-REP-001 | US-REP-003 | SPEC-REP-001 | CP-REP-52 | IT-056 partes 1 a 4 (servidor; ver nota bajo la tabla); IT-057 (cliente) | `Modulos/Reportes/`; `database/migrations/rep/0001` |
| FR-REP-004 | E1 | BR-REP-001 | US-REP-003 | SPEC-REP-001 | CP-REP-52 | IT-056 partes 1 a 4 (servidor; ver nota bajo la tabla); IT-057 (cliente) | `Modulos/Reportes/`; `database/migrations/rep/0001` |
| FR-REP-005 | E1 | BR-REP-001 | US-REP-004 | SPEC-REP-001 | CP-REP-53 | IT-056 partes 1 a 4 (servidor; ver nota bajo la tabla); IT-057 (cliente) | `Modulos/Reportes/`; `database/migrations/rep/0001` |
| FR-REP-006 | E1 | — | US-REP-001 | SPEC-REP-001 | CP-REP-50 | IT-056 partes 1 a 4 (servidor; ver nota bajo la tabla); IT-057 (cliente) | `Modulos/Reportes/`; `database/migrations/rep/0001` |
| FR-REP-007 | E2 | BR-REP-001 | US-REP-005 | SPEC-REP-001, SPEC-TAL-005 | CP-REP-54 | planeado (E2): sin código en `main` | |
| FR-REP-008 | V1 | BR-REP-001 | US-CRM-012 | SPEC-CRM-002 | AC-CRM-06 | planeado (V1-c; SPEC-CRM-002 aprobada, DEC-238) | |
| FR-REP-009 | V1 | BR-REP-001 | US-REP-010 | SPEC-REP-002 | CP-REP-58 | planeado (V1-d; SPEC-REP-002 aprobada, DEC-239) | |
| FR-REP-010 | FUT | — | — | — | — | | |
| FR-REP-011 | V1 | BR-REP-001 | US-REP-010 | SPEC-REP-002 | CP-REP-55 a 61 | planeado (V1-d; SPEC-REP-002 aprobada, DEC-239) | |
| FR-REP-012 | E1 | BR-REP-001 | US-REP-001 | SPEC-REP-001 | CP-REP-50 | IT-056 partes 1 a 4 (servidor; ver nota bajo la tabla); IT-057 (cliente) | `Modulos/Reportes/`; `database/migrations/rep/0001` |

IT-323 (2026-12-05): las partes 3 y 4 de IT-056 (márgenes y exportación) están en `main`: `Modulos/Reportes/Reportes.Aplicacion/ReportesDeMargenes.cs` y `ExportarReportes.cs`; pruebas bajo `src/backend/Pruebas/Integracion/`: `Reportes/ReportesDeMargenesPruebas.cs`: `AC_IT056_3_margenes_por_producto_marca_y_categoria_…`; `Reportes/ReportesExportacionPruebas.cs`: `AC_IT056_4_sin_cat_costo_consultar_no_hay_costo_…`; `Reportes/ReportesExportacionPruebas.cs`: `AC_IT056_8_mas_filas_que_el_maximo_es_422_…`. Halladas por nombre, sin correrlas.

## TAL

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-TAL-001 | E2 | — | US-TAL-024 | SPEC-TAL-001 | CP-TAL-52 | | |
| FR-TAL-002 | V1 | BR-TAL-016 | US-TAL-040 | — | — | | |
| FR-TAL-003 | E2 | — | US-TAL-024 | SPEC-TAL-001 | CP-TAL-52 | | |
| FR-TAL-004 | E2 | BR-TAL-001, BR-TAL-020 | US-TAL-004 | SPEC-TAL-001 | CP-TAL-01, CP-TAL-03 | IT-398 (servidor); IT-389, IT-410 (pantallas) | `Modulos/Taller/`: `Taller.Aplicacion/AbrirOrden.cs`; `aplicacion/src/app/taller/recepcion.ts` |
| FR-TAL-005 | E2 | BR-TAL-020 | US-TAL-003 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51 | IT-398 (servidor); IT-389, IT-410 (pantallas) | `Modulos/Taller/`: `Taller.Aplicacion/ReglasDeRecepcion.cs`, `Taller.Aplicacion/EditarOrden.cs`; `aplicacion/src/app/taller/recepcion-datos.ts`, `aplicacion/src/app/taller/configuracion.ts` |
| FR-TAL-006 | E2 | — | US-TAL-003, US-TAL-027 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51, CP-TAL-53 | IT-398 (servidor); IT-389, IT-410 (pantallas) | `Modulos/Taller/`: `Taller.Aplicacion/AdministrarListas.cs`; `aplicacion/src/app/taller/configuracion.ts`, `aplicacion/src/app/taller/recepcion.ts` |
| FR-TAL-007 | E2 | — | US-TAL-003 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51 | IT-398 (servidor); IT-389, IT-410 (pantallas) | `Modulos/Taller/`: `Taller.Aplicacion/AbrirOrden.cs`, `Taller.Aplicacion/EditarOrden.cs`; `aplicacion/src/app/taller/recepcion-datos.ts` |
| FR-TAL-008 | E2 | — | US-TAL-003 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51 | IT-087 (CORE), IT-398, IT-530, IT-536 (servidor); IT-410, IT-534, IT-555, IT-568 (parte A) (pantallas de ingreso, hallazgos, incidencia del trabajo y terminado en calidad) | `Modulos/Taller/`: `Taller.Aplicacion/ArchivosYProcesos.cs`; `aplicacion/src/app/taller/fotos.ts`, `aplicacion/src/app/taller/diagnostico.ts`, `aplicacion/src/app/taller/mis-trabajos.ts`, `aplicacion/src/app/taller/calidad.ts` |
| FR-TAL-009 | E2 | BR-TAL-004 | US-TAL-003 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51 | IT-398 (servidor); IT-389, IT-410 (pantallas) | `Modulos/Taller/`: `Taller.Aplicacion/ComprobanteDeRecepcion.cs`, `Taller.Api/RutasDeOrdenes.cs`; `aplicacion/src/app/taller/aceptacion.ts` |
| FR-TAL-010 | E2 | BR-TER-004 | US-TAL-002, US-TAL-022 | SPEC-TAL-001 | CP-TER-02, CP-TAL-22, CP-TAL-72 | | |
| FR-TAL-011 | E2 | BR-TAL-002 | US-TAL-004 | SPEC-TAL-001 | CP-TAL-01, CP-TAL-03 | IT-388, IT-519, IT-530, IT-531, IT-536, IT-538 (parcial: «Entregada» pendiente de OC-19) | `Modulos/Taller/`: `Taller.Dominio/Orden.cs`; `database/migrations/tal/0001` |
| FR-TAL-012 | E2 | BR-CORE-003 | US-TAL-004 | SPEC-TAL-001 | CP-TAL-01, CP-TAL-03 | IT-398 (servidor); IT-410 (pantalla) | `Modulos/Taller/`: `Taller.Api/RutasDeOrdenes.cs` (`GET /ordenes/{id}/bitacora`); `aplicacion/src/app/taller/orden-ficha.ts` |
| FR-TAL-013 | E2 | BR-TAL-015 | US-TAL-004, US-TAL-042 | SPEC-TAL-001 | CP-TAL-01, CP-TAL-03 | IT-388 (E2: solo orden de cliente; garantía e interna son V1) | `database/migrations/tal/0001` (`tal_orden.tipo`) |
| FR-TAL-014 | E2 | BR-TAL-017 | US-TAL-026 | SPEC-TAL-001 | CP-TAL-19, CP-TAL-71 | IT-531 (servidor); IT-552 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/CancelarOrden.cs`, `Taller.Dominio/Cancelacion.cs`; `database/migrations/tal/0007`, `aplicacion/src/app/taller/cancelacion.ts` |
| FR-TAL-015 | E2 | — | US-TAL-005 | SPEC-TAL-002 | CP-TAL-55 | IT-498 (servidor); IT-534 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/RegistrarHallazgos.cs`; `aplicacion/src/app/taller/diagnostico.ts` |
| FR-TAL-016 | E2 | — | US-TAL-005 | SPEC-TAL-002 | CP-TAL-22, CP-TAL-55 | IT-498, IT-519 (parcial: atender desde otra orden y el seguimiento pendientes, OC-27 y OC-29) | `Modulos/Taller/`: `Taller.Aplicacion/RegistrarHallazgos.cs`, `Taller.Aplicacion/AutorizarPresupuesto.cs` |
| FR-TAL-017 | V2 | — | US-TAL-048 | — | — | | |
| FR-TAL-018 | E2 | BR-VEN-004, BR-TAL-014 | US-TAL-006, US-TAL-007 | SPEC-TAL-002 | CP-TAL-15, CP-TAL-16, CP-TAL-56, CP-TAL-57 | IT-498, IT-508 (servidor); IT-534 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/ElaborarPresupuesto.cs`, `Taller.Aplicacion/EnviarPresupuesto.cs`, `Taller.Aplicacion/ConsultarPresupuestos.cs`; `aplicacion/src/app/taller/presupuesto.ts`, `aplicacion/src/app/taller/linea-formulario.ts` |
| FR-TAL-019 | E2 | BR-TAL-004 | US-TAL-006 | SPEC-TAL-002 | CP-TAL-15, CP-TAL-16, CP-TAL-56 | IT-508 (servidor); IT-534 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/EnviarPresupuesto.cs`, `Taller.Aplicacion/ConsultarPresupuestos.cs`; `aplicacion/src/app/taller/presupuesto.ts` |
| FR-TAL-020 | E2 | BR-TAL-003, BR-TAL-004 | US-TAL-007, US-TAL-008, US-TAL-009 | SPEC-TAL-002 | CP-TAL-04, CP-TAL-05, CP-TAL-57, CP-TAL-58 | IT-519, IT-526 (servidor); IT-534 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/AutorizarPresupuesto.cs`; `aplicacion/src/app/taller/autorizacion.ts`, `aplicacion/src/app/taller/firma-pantalla.ts` |
| FR-TAL-021 | V1 | BR-TAL-004 | US-TAL-041 | — | — | | |
| FR-TAL-022 | E2 | BR-TAL-005 | US-TAL-017 | SPEC-TAL-002 | CP-TAL-17, CP-TAL-59 | IT-526 (servidor); IT-534 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/ElaborarPresupuesto.cs`, `Taller.Aplicacion/AutorizarPresupuesto.cs`; `aplicacion/src/app/taller/presupuesto.ts` |
| FR-TAL-023 | E2 | — | US-TAL-009 | SPEC-TAL-002 | CP-TAL-04, CP-TAL-58 | IT-519 | `Modulos/Taller/`: `Taller.Aplicacion/AutorizarPresupuesto.cs` (cargo por diagnóstico, con parámetro) |
| FR-TAL-024 | E2 | BR-VEN-012 | US-TAL-030 | SPEC-TAL-004 | CP-TAL-60 | IT-084 (OC-03, contrato en VEN y cobro en Caja; IT-569 parte A: anticipo con orden desde Caja, bandera `taller` apagada; pantalla de entrega del taller pendiente) | `Modulos/Ventas/` (`IAnticipos`), `Modulos/Caja/`; `database/migrations/ven/0009`; `aplicacion/src/app/ventas/anticipo-recibir.ts` |
| FR-TAL-025 | E2 | — | US-TAL-010, US-TAL-027 | SPEC-TAL-003 | CP-TAL-53, CP-TAL-61 | IT-399 (servidor); IT-555 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/TecnicosYBahias.cs`; `database/migrations/tal/0002`, `aplicacion/src/app/taller/asignacion.ts`, `aplicacion/src/app/taller/tecnicos-bahias.ts` |
| FR-TAL-026 | E2 | — | US-TAL-011, US-TAL-027 | SPEC-TAL-003 | CP-TAL-53, CP-TAL-62 | IT-399 (servidor); IT-555 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/TecnicosYBahias.cs`; `database/migrations/tal/0002`, `aplicacion/src/app/taller/asignacion.ts`, `aplicacion/src/app/taller/tecnicos-bahias.ts` |
| FR-TAL-027 | E2 | BR-TAL-016 | US-TAL-010, US-TAL-011 | SPEC-TAL-003 | CP-TAL-61, CP-TAL-62 | IT-399 (servidor); IT-555 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/AsignarOrden.cs`, `Taller.Aplicacion/AlcanceDelTecnico.cs`, `aplicacion/src/app/taller/asignacion.ts` |
| FR-TAL-028 | V1 | BR-TAL-016 | US-TAL-040 | — | — | | |
| FR-TAL-029 | E2 | BR-TAL-014 | US-TAL-006 | SPEC-TAL-002 | CP-TAL-15, CP-TAL-16, CP-TAL-56 | IT-498, IT-508 (servidor); IT-534 (pantalla, sin técnico por línea) | `Modulos/Taller/`: `Taller.Aplicacion/ElaborarPresupuesto.cs`, `Taller.Aplicacion/EnviarPresupuesto.cs`; `aplicacion/src/app/taller/linea-formulario.ts` |
| FR-TAL-037 | E2 | — | US-TAL-016 | SPEC-TAL-003 | CP-TAL-66 | IT-530 (servidor); IT-555 (pantalla; sin corregir tramos ni cancelar actividades) | `Modulos/Taller/`: `Taller.Aplicacion/RegistrarActividades.cs`; `database/migrations/tal/0006`, `aplicacion/src/app/taller/mis-trabajos.ts` |
| FR-TAL-038 | E2 | — | US-TAL-016 | SPEC-TAL-003 | CP-TAL-66 | IT-530 (servidor); IT-555 (pantalla; sin corregir tramos ni cancelar actividades) | `Modulos/Taller/`: `Taller.Aplicacion/RegistrarActividades.cs`, `aplicacion/src/app/taller/mis-trabajos.ts` |
| FR-TAL-030 | E2 | BR-TAL-003 | US-TAL-012 | SPEC-TAL-003 | CP-TAL-06, CP-TAL-63 | IT-523 (servidor); IT-552 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/SurtirRefacciones.cs`; `database/migrations/tal/0004`, `aplicacion/src/app/taller/surtido.ts` |
| FR-TAL-031 | E2 | BR-TAL-006 | US-TAL-008 | SPEC-TAL-002, SPEC-TAL-003 | CP-TAL-04, CP-TAL-05 | IT-082 (INV), IT-519, IT-528 (servidor); IT-552 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/AutorizarPresupuesto.cs`, `Taller.Aplicacion/CompletarReservas.cs`, `aplicacion/src/app/taller/refacciones.ts` |
| FR-TAL-032 | E2 | BR-TAL-007, BR-TAL-008 | US-TAL-013, US-TAL-014 | SPEC-TAL-003 | CP-TAL-06, CP-TAL-07, CP-TAL-08, CP-TAL-13, CP-TAL-64 | IT-082 (INV), IT-523 (servidor); IT-557 (líneas sin importes); IT-552 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/SurtirRefacciones.cs`, `aplicacion/src/app/taller/surtido.ts`, `aplicacion/src/app/taller/devolucion.ts` |
| FR-TAL-033 | E2 | BR-TAL-009 | US-TAL-015 | SPEC-TAL-003 | CP-TAL-09, CP-TAL-65 | IT-082 (INV), IT-523 (servidor); IT-557 (líneas sin importes); IT-552 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/SurtirRefacciones.cs`, `aplicacion/src/app/taller/surtido.ts`, `aplicacion/src/app/taller/devolucion.ts` |
| FR-TAL-034 | E2 | BR-TAL-005 | US-TAL-028 | SPEC-TAL-003 | CP-TAL-67 | IT-528 (servidor); IT-552 (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/SustituirLinea.cs`; `database/migrations/tal/0005`, `aplicacion/src/app/taller/refacciones.ts` |
| FR-TAL-035 | E2 | — | US-TAL-029 | SPEC-TAL-003 | CP-TAL-68 | IT-519, IT-528 (E2: espera; compra o traspaso dirigidos son V1) | `Modulos/Taller/`: `Taller.Aplicacion/EsperaDeRefacciones.cs` |
| FR-TAL-036 | V1 | BR-TAL-021 | — | — | — | | |
| FR-TAL-039 | E2 | BR-TAL-018 | US-TAL-018, US-TAL-019 | SPEC-TAL-004 | CP-TAL-18, CP-TAL-69, CP-TAL-70 | IT-536 (servidor); IT-568 parte A (pantalla) | `Modulos/Taller/`: `Taller.Aplicacion/ControlDeCalidad.cs`; `database/migrations/tal/0008`, `aplicacion/src/app/taller/calidad.ts` |
| FR-TAL-040 | E2 | BR-TAL-011 | US-TAL-020 | SPEC-TAL-004 | CP-TAL-11, CP-TAL-12, CP-TAL-13 | IT-538 (servidor: condiciones de cierre y cierre principal; pantalla pendiente, IT-568 parte B) | `Modulos/Taller/`: `Taller.Aplicacion/CierreTecnico.cs`, `Taller.Dominio/Cierre.cs`; `database/migrations/tal/0009` |
| FR-TAL-041 | E2 | BR-TAL-012, BR-TAL-010, BR-VEN-011 | US-TAL-014, US-TAL-020 | SPEC-TAL-004 | CP-TAL-10, CP-TAL-11, CP-TAL-12, CP-TAL-13 | IT-086 (OC-05, contratos en VEN), IT-538 (cierre principal); nuevo cierre y cobro complementario pendientes (IT-539, PR 403) | `Modulos/Ventas/` (documentos por origen); `Modulos/Taller/`: `Taller.Aplicacion/CierreTecnico.cs` |
| FR-TAL-042 | E2 | BR-TAL-013 | US-TAL-021 | SPEC-TAL-004 | CP-TAL-10, CP-TAL-14 | IT-086 (OC-05, contrato de saldo en VEN); entrega pendiente (OC-19) | `Modulos/Ventas/` (`ISaldoDeDocumentos`); sin código en TAL |
| FR-TAL-043 | E2 | BR-TAL-015 | US-TAL-023 | SPEC-TAL-004 | CP-TAL-20 | | |
| FR-TAL-044 | V1 | BR-TAL-015, BR-TAL-021 | US-TAL-042 | — | — | | |
| FR-TAL-045 | E2 | BR-REP-001 | US-TAL-025 | SPEC-TAL-001 | CP-TAL-21 | | |
| FR-TAL-046 | V1 | — | US-TAL-043 | — | — | | |
| FR-TAL-047 | V1 | — | US-TAL-046 | — | — | | |
| FR-TAL-048 | E2 | — | US-TAL-031 | SPEC-TAL-001 | CP-TAL-54 | | |
| FR-TAL-049 | V1 | — | US-TAL-044 | — | — | | |
| FR-TAL-050 | E2 | BR-REP-001 | US-REP-005, US-TAL-047 | SPEC-REP-001, SPEC-TAL-005 | CP-REP-54 | planeado (E2): sin código en `main` | |
| FR-TAL-051 | E2 | — | US-TAL-027 | SPEC-TAL-001 | CP-TAL-53 | | |
| FR-TAL-052 | V1 | — | US-TAL-045 | — | — | | |

IT-560 (2026-12-12): Tarea y Código de las filas de TAL se llenaron desde las fichas y la existencia de los archivos en `main` (`d0b4de42`), sin correr pruebas; una fila con nota de «pendiente» está construida solo en parte y una fila vacía no tiene evidencia.

Puesta al día del 2026-12-13 contra `main` (`9a2bba7f`), sin correr pruebas: IT-538, 540, 552, 555, 557, 566, 568 (parte A) y 569 (parte A). IT-540 (descuento manual de la línea, FR-TAL-018) e IT-566 (aviso «sin conexión», SPEC-TAL-003 §11) corrigen filas ya construidas. Cierre técnico: `Pruebas/Integracion/Taller/CierreTecnicoPruebas.cs` (AC-TAL-11, AC-TAL-12, BR-TAL-012). No cuentan IT-539, 553, 554 ni 568 B y C, que no están en `main`.

## Módulos futuros

FR-FUT-001 a FR-FUT-010 no tienen historia ni especificación: se conservan en el mapa del producto (`02-requirements/requisitos-funcionales-giro.md` §4).

## Resultado de la verificación

| Verificación | Resultado |
|---|---|
| Requisitos funcionales | 259: 189 de E1 y E2, 54 de V1 y V2, 16 futuros |
| Requisitos de E1 y E2 con historia | 189 de 189 |
| Requisitos de E1 y E2 con especificación | 189 de 189 |
| Requisitos de E1 y E2 con al menos un caso de prueba | 189 de 189 |
| Requisitos de V1 y V2 con historia enunciada | 52 de 54 |
| Historias de E1 y E2 con especificación | 115 de 115 |
| Historias de E1 y E2 con criterio de aceptación o caso propio | 115 de 115 |
| Criterios de aceptación enlazados a una historia y a una especificación | 73 de 73 |

### Huecos

- **Requisitos de E1 y E2 sin historia, especificación o caso de prueba**: ninguno.
- **Requisitos de V1 y V2 sin historia enunciada**: FR-CRM-013, FR-TAL-036.

Lectura de los huecos:

- Un requisito sin historia por estar PENDIENTE de una decisión del negocio (por ejemplo FR-TAL-036, que es V1 solo si el cliente pide control; DEC-209, D21) es un hueco esperado: no puede tener historia hasta que se decida.
- Un requisito de E1 o E2 sin caso de prueba significa que su verificación se definirá en la especificación correspondiente antes de construir (Definition of Ready, condición 6). No puede liberarse así (`10-sdd/checklist-liberacion.md`, punto 2.7).
- Los requisitos transversales sin interfaz propia (identidad global, tareas programadas, registro del dispositivo) se verifican con las plantillas de `estrategia-pruebas.md` §5.

## Requisitos no funcionales verificados por iteraciones

Se llena a mano desde las fichas de iteración, porque estos requisitos no pasan por historia. Rutas de prueba relativas a `src/backend/Pruebas/`.

| Requisito | Iteración | Código | Prueba | Estado |
|---|---|---|---|---|
| NFR-MAN-01 Fronteras de módulo | IT-001; IT-003 sigue en verde | `Arquitectura/Reglas/` | `Arquitectura`: `AC_IT001_7_*`, `Regla_a/b/d_el_codigo_real_cumple`, `Todo_proyecto_de_modulo_esta_siendo_vigilado` | Cubierto. Solo dependencias obligatorias; las opcionales se agregan al aparecer |
| NFR-MAN-02 El núcleo no conoce el giro | IT-001; IT-003 sigue en verde | `Arquitectura/Reglas/ReglasArquitectura.cs` | `Arquitectura`: `AC_IT001_8_*`, `ReglaDelGiroPruebas` | Cubierto para las seis palabras de `arquitectura-core.md` §1 y sus formas |
| NFR-MAN-04 Migraciones repetibles | IT-001; IT-003 sigue en verde | `Compartido/Migraciones/` | `Integracion/Migraciones`: `AC_IT001_9_*`, `AC_IT001_10_*` | Cubierto con guiones de prueba; aún no hay guiones de negocio |
| NFR-OBS-01 Correlación en el registro | IT-001; IT-003 sigue en verde | `Anfitrion.Sucursal/Correlacion/` | `Integracion/Anfitrion`: `AC_IT001_4_*`, `RegistroDeAccesoPruebas` | Cubierto. Un error anterior al canal de peticiones no lleva correlación |
| NFR-OBS-02 Salud | IT-001; IT-003 sigue en verde | `Modulos/Core/Core.Api` | `Integracion/Core`: `AC_IT001_2_*`, `AC_IT001_3_*` | Cubierto |
| NFR-OBS-04 Registro sin datos sensibles | IT-001 | `Anfitrion.Sucursal/Correlacion/RegistroDeAccesoMiddleware.cs` | `RegistroDeAccesoPruebas` (`NFR_OBS_04_*`) | Cubierto para el registro de acceso |
| NFR-SEG-05 Secretos fuera del repositorio | IT-001 | `.github/workflows/backend.yml` | Trabajo "Detección de secretos" de la integración continua | Cubierto para el repositorio |
| ADR-014 D1: ORM con soporte y sin GPL | IT-003 | `Directory.Packages.props` | `Arquitectura/LicenciasPruebas` | Cubierto: Entity Framework Core 10.0.15 y Microting 10.0.14 (MIT); Pomelo y los paquetes de Oracle prohibidos |
| ADR-014 D3 y ADR-004: identificador `BINARY(16)` ordenado por tiempo | IT-003 | `Compartido/Configuracion/CadenaConexionPlataforma.cs` | `Integracion/Datos/IdentificadorEnBasePruebas` (`AC_IT003_5`, `AC_IT003_6`, `AC_IT003_7`); `Unitarias/Configuracion/CadenaConexionPlataformaPruebas` | Cubierto. Falta probar que el contexto real de cada módulo usa la cadena normalizada: criterio obligatorio de la iteración 3 |
| ADR-014 D6: versión de MySQL en un solo lugar | IT-003 | `Compartido/Configuracion/VersionMySql.cs` | `Arquitectura/VersionMySqlPruebas` (`AC_IT003_8`) | Cubierto |
| ADR-014 D2: contexto por módulo y transacción compartida | IT-004 | `Compartido/Datos/`, `Core.Infraestructura/Datos/` | `Integracion/Datos/OperacionCompartidaPruebas` (`AC_IT004_4_*`), `ModeloContraEsquemaPruebas` | Cubierto |
| ADR-014 D4: migrar todos los módulos del producto | IT-004 | `Anfitrion.Sucursal/ModulosDeSucursal.cs`, `Arranque/MigracionesAlArrancar.cs` | `AC_IT004_6_*`; carpeta inexistente y ruta relativa en `MigracionesPruebas` | Cubierto |
| DEC-067: rutas declaradas una vez | IT-004 | `Compartido/Modulos/` | `AC_IT001_6_*`, `AC_IT004_3_*` | Cubierto |
| FR-CORE-001 a 003 (parcial), BR-CORE-005 | IT-004 | `Modulos/Core/` | `AC_IT004_8_*`, `AC_IT004_9_*`, `AC_IT004_10_*`; `Unitarias/Core/ReglasDeDominioPruebas` | Parcial: sin rutas, historial ni baja |
| FR-CORE-004, 005 y 006 (parcial), BR-CORE-010, BR-CORE-002 | IT-005 | `Modulos/Core/` (`CasosDeUsoDeSesion.cs`, `CasosDeUsoDeUsuario.cs`, `RutasDeSesion.cs`), `database/migrations/core/0002` | `Integracion/Core/SesionPruebas`, `RutasDeSesionPruebas`, `UsuariosYRolesPruebas`; `Unitarias/Core/ContrasenasYTokensPruebas` | Cubierto en el servidor; sin rutas de administración ni bitácora |
| PS-01, 02, 05, 06, 07 y 08; CP-CORE-51 y 52 | IT-005 | Ídem | `AC_IT005_*`, `PS_08_*` | Cubiertas; PS-03 parcial y PS-04 con SPEC-SYN-001; la bitácora de PS-05 y CP-CORE-51 con SPEC-CORE-002 |
| FR-CORE-007, 008 y 018; BR-CORE-001, 002 y 003 (permiso); CP-CORE-01 y 02: canal, permisos y aislamiento | IT-011 | `Anfitrion.Sucursal/Canal/`, `Core.Aplicacion/PermisosDeLaSesion.cs`, `Core.Dominio/EvaluadorDePermisos.cs`, `Core.Api/Rutas*.cs`, `database/migrations/core/0003` | `CanalDePeticionesPruebas`, `SegundaBarreraDelCanalPruebas`, `AislamientoPruebas` con `PlantillaDeAislamiento`, `Unitarias/Core/PermisosPruebas`, `EsquemaPermisosPruebas` | Cubierto en el servidor; sin bitácora (SPEC-CORE-002) |
| DEC-075, DEC-080 y DEC-091; SPEC-CORE-001 §7: administración de empresas, sucursales, usuarios y roles | IT-011 | `Core.Aplicacion/CasosDeUso*.cs`, `GuardiaDeAdministradores` | `AdministracionDeEmpresasYSucursalesPruebas`, `AdministracionDeUsuariosPruebas`, `AdministracionDeRolesPruebas`, `SeguridadDeLaAdministracionPruebas`, `UltimoAdministradorConcurrentePruebas`, `ReglasDeAdministracionPruebas` | Cubierto; la política de contraseña de DEC-085 va en 4p |
| m1 de IT-005 y PS-03 (terminal de la sesión): limitador de rechazos | IT-011 | `LimitadorDeRechazos` | `LimitadorDeRechazosPruebas` | Cubierto, en memoria y de una sola instancia |
| CP-CORE-53 (FR-CORE-005 y 006): bloqueo manual de pantalla (sin inactividad, DEC-092) y reautenticación al vencer, conservando lo capturado | IT-012, IT-013, IT-014 | `aplicacion/src/app/bloqueo/`, `confirmar-cierre/`, `cambio-contrasena/`, `terminal-no-autorizada/`; `bibliotecas/nucleo/captura/`, `sesion/` | `cascaron.spec.ts`, `sesion.servicio.spec.ts` | Cubierto en el cliente. El servicio de inactividad se retiró en IT-014 (DEC-092). La confirmación del cierre se verá en la aplicación real cuando una pantalla registre captura |
| SPEC-CORE-001 §11 Interfaz: administración de usuarios, roles, sucursales y empresa; FR-CORE-001 a 008 en el cliente; DEC-091 y DEC-099 (7) | IT-016 | `aplicacion/src/app/administracion/**`, `bibliotecas/nucleo/administracion/` | `usuarios.spec.ts`, `roles.spec.ts`, `sucursales.spec.ts`, `administracion.spec.ts`, `administracion.servicio.spec.ts`, `contrasena-temporal.spec.ts`, `sesion.verificar.spec.ts`, `herramientas/bundle-inicial.prueba.mjs` | Cubierto; restablecer contraseña, la temporal del servidor y el desbloqueo con intentos están detrás de banderas apagadas hasta IT-015 |
| SPEC-SYN-001 §2 y §5 a §9 en el cliente (SC-010, ADR-016); FR-SYN-001 a 003 en el cliente | IT-017 | `bibliotecas/nucleo/dispositivo/`, `sesion.servicio.ts`, `sesion.interceptor.ts`, `aplicacion/src/app/activar-pc/`, `administracion/pcs/`, `terminal-no-autorizada/`, `inicio-sesion/`, `herramientas/almacenamiento.mjs` | `claves.spec.ts`, `almacen-identidad.spec.ts`, `dispositivo.servicio.spec.ts`, `dispositivos.servicio.spec.ts`, `sesion.dispositivo.spec.ts`, `activar-pc.spec.ts`, `pcs.spec.ts`, `codigo-pc.spec.ts`, `app.pc.spec.ts`, `terminal-no-autorizada.spec.ts`, `bandera-pc.prueba.mjs` | Cubierto en el cliente con HTTP simulado, detrás de `pcConParDeClaves` apagada; servidor en IT-018; la prueba de punta a punta queda pendiente (C1). PS-03 y PS-04, en el servidor (IT-018) |
| DEC-090: terminal revocada sin perder lo capturado | IT-014 | `sesion.servicio.ts` (`revocarTerminal`), `sesion.interceptor.ts`, `aplicacion/src/app/terminal-no-autorizada/` | `sesion.servicio.spec.ts`, `cascaron.spec.ts` (con axe) | Cubierto en el cliente; IT-017 lo dispara también por PC suspendida o revocada, con `motivo`, y ofrece «Activar de nuevo» con confirmación; la revocación real llega con IT-018 |
| SPEC-CORE-001 §11 Interfaz y FR-CORE-008 en el cliente: menú por permisos | IT-014 | `cascaron/menu.ts`, `sesion/permisos.ts` | `cascaron.spec.ts` | Cubierto en permisos; los módulos habilitados llegan con SPEC-CORE-002; guardia de rutas cubierta en IT-017 (`guardias/guardias.ts`, `guardias.spec.ts`) |
| FR-CORE-005 en el cliente: cambio obligatorio de contraseña | IT-014 | `aplicacion/src/app/cambio-contrasena/`, `sesion.servicio.ts` | `sesion.servicio.spec.ts`, `cascaron.spec.ts` | Cubierto; la guía de 4 a 8 en el cliente se decide con IT-015 |
| NFR-USA-01 Teclado: servicio de atajos global | IT-012 | `bibliotecas/nucleo/atajos/` | `atajos.servicio.spec.ts` (criterio 5) | Cubierto; las teclas de función las asignan las pantallas del POS |
| NFR-USA-06 Español de México | IT-012 | `LOCALE_ID` es-MX, `bibliotecas/nucleo/formato/` | Pruebas de formato | Cubierto en formatos; los textos traducibles siguen pendientes |
| SC-007 Pausa de la notificación | IT-012 | `bibliotecas/ui/notificacion/` | `notificacion.spec.ts` (criterio 8) | Cubierto |
| Diseño §8 Operación sin conexión en la interfaz | IT-012 | `bibliotecas/nucleo/conexion/` | `conexion.servicio.spec.ts` (criterio 6) | Cubierto; los estados de sincronización esperan a SYN |
| NFR-USA-05 Contraste | IT-002 | `src/frontend/bibliotecas/ui/tokens/tokens.css` | `herramientas/contraste.prueba.mjs`: 20 pares por tema más el hover (SC-005) | Cubierto de origen; el requisito sigue para V1 |
| NFR-USA-01 Teclado | IT-002 | `bibliotecas/ui/` | Pruebas por estado, foco visible y axe | Parcial: falta el servicio de atajos (cascarón) |
| NFR-USA-03 Escritorio | IT-002 | `aplicacion/src/app/cascaron/` | `cascaron.spec`: medidas de estructura | Base lista; puntos de quiebre en las pantallas |
| NFR-USA-06 Español de México | IT-002 | `index.html` con `lang="es-MX"` | Revisión | Parcial: falta `LOCALE_ID` y textos traducibles |
| DEC-085 y DEC-099 (8 a 11) en el servidor: política de contraseña, temporal y restablecimiento, bloqueos por día, alcance para administrar, usuarios sin asignaciones, verificación para desbloquear, tope de sesión de 10 horas y arranque con reintentos; DEC-101 (único administrador bloqueado) | IT-015 | `Modulos/Core/` (`Core.Dominio`, `Core.Api`), `database/migrations/core/0004` | `AC_IT015_*` (unitarias e integración); 16 de 16 mutaciones detectadas (revisor) | Integrada (PR 16, `8708c8d`); el aprobador la revisa al cierre de la ola |
| SPEC-SYN-001 §2 y §5 a §9 en el servidor (SYN-001a, ADR-016): activación, prueba de posesión, canal, administración de PC, comandos `codigo-primera-pc` y `desbloquear-usuario` (DEC-101), acciones sobre usuarios con roles en varias empresas (DEC-102) y registro de permisos por módulo (hueco 5 de SC-010) | IT-018 | `Modulos/Sincronizacion/`, `database/migrations/syn/0001`, comandos en el ejecutable del anfitrión | Pruebas de arquitectura (166), unitarias e integración de IT-018; 22 mutaciones detectadas (ficha del programador) | Integrada (PR 20, `82fcebe`, Windows y Ubuntu en verde); el aprobador la revisa al cierre de la ola; la bandeja de salida (SYN-001b) queda fuera |
| NFR-COM-02 (Windows y Linux, DEC-085): CI en Windows y Ubuntu; banderas de IT-015 encendidas (`contrasenaInicialGeneradaPorServidor`, `verificarParaDesbloquear`) | IT-019 | `.github/workflows/frontend.yml`, `.github/workflows/backend.yml`; `src/frontend/aplicacion/`, `src/frontend/herramientas/` | Matrices de CI de Windows y Ubuntu; 13 de 13 mutaciones aplicables detectadas (revisor); demo contra el servidor de IT-015 (aprobador) | Integrada (PR 18, `321dc93`); el aprobador la revisa al cierre de la ola. En Windows el backend corre solo pruebas unitarias y de arquitectura |
| NFR-COM-02 / ADR-016 §10 / SPEC-INS-001: instalador del servidor (Windows y Linux), HTTPS con autoridad local y guion de confianza de las PCs | IT-022 | `refaccionarias-platform/instalador/`, `.github/workflows/instalador.yml` | Pruebas de la CI del instalador (Linux con MySQL instalado y existente; Windows con PowerShell 5.1 y 7); `instalador/pruebas/probar-linux.sh` y `probar-windows.ps1` | Integrada (PR 22). Revisor, ciclo 1: 7 trabajos de la CI en verde. El reporte de programador-2 deja pendiente el trabajo de la CI del servidor de IT-021. El aprobador la revisa al cierre de la ola |

## Verificación de POS, anticipos y abonos (2026-12-04)

Puesta al día parcial contra `origin/main` (`0aa9b524`, 2026-12-04), solo para estas filas (condición C1 del acta `docs/aceptacion/OLA-POS-2026-12-04.md`). `CP-POS-01`, `CP-POS-02`, `CP-POS-03` y `CP-VEN-05` tienen prueba con su identificador desde IT-191 (PR 120, CI en verde). Revisado leyendo código y pruebas, sin correrlas, salvo lo de IT-113. IT-113 puso el identificador en el nombre de las pruebas de `CP-POS-50` a `55`, `CP-VEN-53` y `AC-POS-03` (el del cambio es hoy `AC-POS-04`), y añadió las de los ejemplos literales (filtradas del servidor y el spec de interfaz, en verde el 2026-12-04). Rutas bajo `src/backend/Pruebas/Integracion/` salvo indicación.

| Caso o criterio | Prueba que lo ejercita | Cobertura | Lo que falta |
|---|---|---|---|
| CP-POS-01 | `Caja/CobroPruebas.cs`: `CP_POS_01_AC_POS_01_BR_POS_001_AC_POS_cobro_criterio_5_cobrar_exige_turno_propio_abierto_y_de_esta_caja` | Cubierto | — |
| CP-POS-02 | `Caja/CajaPruebas.cs`: `CP_POS_02_AC_POS_02_BR_POS_003_con_5000_esperados_y_4950_declarados_la_diferencia_es_menos_50_y_sobre_la_tolerancia_pide_autorizacion` | Cubierto | — |
| CP-POS-03 | `Caja/CobroPruebas.cs`: `CP_POS_03_AC_POS_04_AC_POS_03_AC_POS_cobro_criterio_4_el_cambio_solo_sale_de_efectivo_y_se_rechaza_forma_inactiva_repetida_o_sin_su_referencia` | Cubierto | — |
| CP-POS-50 | `Caja/CajaPruebas.cs`: `CP_POS_50_BR_POS_005_un_turno_por_caja_y_por_cajero_tambien_con_aperturas_a_la_vez` | Cubierto | — |
| CP-POS-51 | `Caja/CobroPruebas.cs`: `CP_POS_51_AC_POS_04_un_total_de_1814_24_pagado_con_2000_en_efectivo_da_185_76_de_cambio` | Cubierto | — |
| CP-POS-52 | `Caja/CobroPruebas.cs`: `CP_POS_52_AC_POS_comprobante_sale_de_las_copias_de_la_venta_y_los_pagos_y_la_reimpresion_queda_en_bitacora`; `aplicacion/src/app/ventas/comprobante.spec.ts` («una reimpresión lleva la marca de copia…») | Cubierto | Papel sin probar |
| CP-POS-53 | `Caja/CajaPruebas.cs`: `CP_POS_53_un_retiro_de_1000_baja_1000_el_efectivo_esperado_del_turno` | Cubierto | — |
| CP-POS-54 | `Caja/CajaPruebas.cs`: `CP_POS_54_BR_POS_004_reabrir_solo_el_ultimo_turno_de_la_caja_con_permiso_y_motivo_sin_borrar_el_corte_anterior` (permiso, motivo y bitácora) | Cubierto en permiso y bitácora | — |
| CP-POS-55 | `aplicacion/src/app/ventas/venta-mostrador.spec.ts` («CP_POS_55: una venta de contado de tres líneas se completa sin ratón»); F4 consulta precio: «F4 consulta el precio que calcula el servidor sin tocar el ticket (FR-POS-009, DEC-194)», en el mismo archivo (IT-164, PR 109) | Cubierto en interfaz con servidor simulado | Sin recorrido en navegador. Cotizar (`Alt+G`) y facturar (`Alt+U`): IT-166, PR 110 (DEC-201), con pruebas en `venta-mostrador.spec.ts` y `fiscal/estado-fiscal.spec.ts` |
| CP-POS-56 | Interfaz: `aplicacion/src/app/ventas/cobro.spec.ts`, `operacion-de-dinero.spec.ts`, `aplicar-anticipo-dialogo.spec.ts` y `aplicacion/src/app/credito/reversa-abono.spec.ts` («CP-POS-56: …», DEC-195 y DEC-196) | Cubierto en interfaz | Sin prueba de servidor con ese identificador (IT-156, IT-159 y IT-164 lo citan en sus commits) |
| CP-POS-57 | `Caja/ReembolsosPruebas.cs` y `AnticipoPorCajaPruebas.cs` (`CP_POS_57_…`, marca solo los reembolsos de la operación pedida; IT-209, DEC-207) | Cubierto en servidor; la interfaz con servidor simulado | El mismo original puede volver a pedirse para la misma operación (límite aceptado, DEC-207) |
| AC-POS-03 (pago electrónico sin referencia; CP-POS-03) | `Caja/CobroPruebas.cs`: `CP_POS_03_AC_POS_04_AC_POS_03_AC_POS_cobro_criterio_4_el_cambio_solo_sale_de_efectivo_y_se_rechaza_forma_inactiva_repetida_o_sin_su_referencia` (422 `BR-POS-002`) | Cubierto | — |
| AC-POS-04 (cambio de US-POS-002; antes AC-POS-03, DEC-194) | `Caja/CobroPruebas.cs`: `CP_POS_51_AC_POS_04_un_total_de_1814_24_pagado_con_2000_en_efectivo_da_185_76_de_cambio` y `CP_POS_03_AC_POS_04_AC_POS_03_AC_POS_cobro_criterio_4_el_cambio_solo_sale_de_efectivo_y_se_rechaza_forma_inactiva_repetida_o_sin_su_referencia` | Cubierto | — |
| CP-VEN-53 | `Ventas/AnticiposPruebas.cs`: `CP_VEN_53_un_anticipo_de_500_sobre_un_documento_de_1200_deja_700_por_cobrar_y_saldo_cero_y_aplicar_mas_se_rechaza`; recorrido `src/frontend/herramientas/recorrido/anticipos.mjs` | Cubierto | — |

| Requisito | Pruebas halladas | Sin prueba |
|---|---|---|
| FR-VEN-013 | `Ventas/AnticiposPruebas.cs` (5), `Caja/AnticipoPorCajaPruebas.cs` (9), `Ventas/AutorizarDevolucionDeAnticipoPruebas.cs` (3), `Ventas/ReembolsoDeAnticipoPorRolPruebas.cs` (2, IT-191); en `aplicacion/src/app/ventas/`, los `anticipo*.spec.ts` y `aplicar-anticipo*.spec.ts` | Equipo real (impresora, cajón) |
| FR-VEN-014, FR-VEN-015 | `Ventas/CobroDeLineaSurtidaPorOrigenPruebas.cs` (`CP_VEN_10_…`, IT-151); `Ventas/DocumentosPorOrigenPruebas.cs` (8), entre ellas `BR_TAL_012_T1_T2_crea_sin_salida_por_lo_surtido_con_su_costo_y_repetir_responde_el_mismo`; para el origen de cotización, `Caja/CobroDeCotizacionPruebas.cs` | Sin recorrido desde un módulo de origen real |
| FR-FIN-011 | `Ventas/AnticiposPruebas.cs`: `BR_CORE_002_SPEC_VEN_003_T8_el_historial_del_cliente_trae_solo_los_anticipos_de_la_empresa_y_sucursal_y_pide_el_permiso` | Ninguna lleva el identificador del requisito |
| FR-POS-011 | Abonos: `Caja/AbonoPorCajaPruebas.cs` (7), `Finanzas/AbonosPruebas.cs` (7; `CP_FIN_03_AC_FIN_03_…`), `credito/abono-formulario.spec.ts`, `aplicacion/src/app/credito/abonos.spec.ts`, `ventas/comprobante-abono.spec.ts`. Anticipos: las de FR-VEN-013 | Cobro en caja del documento de una orden de servicio: `CP-TAL-10` y `AC-TAL-10` sin prueba (E2, sin TAL) |

## Verificación de FIS, CRM y reservas (2026-12-04)

Contra `main` (`bda0b494`), leyendo código y nombres de pruebas; no se volvió a correr ninguna. «Cubierto» significa que hay una prueba cuyo nombre describe el caso, no que se haya auditado su contenido. La bandera `fis` está apagada en la aplicación; `crm`, encendida. La tabla por clase no se regeneró. Las filas CP-FIS-02, 52, 53 y 54 se revisaron de nuevo contra `main` (`4f3186d8`). Las pruebas citadas están en `Pruebas/Integracion/` salvo que se diga otra cosa. Lo marcado «en el PR 103» (IT-119, 121, 122, 132 y 135) se comprobó por lectura en la rama `iter/tanda-e1-2026-12-04` (`a747a63d`) y no está en `main`.

| Caso | Prueba que lo ejercita | Cobertura | Lo que falta |
|---|---|---|---|
| CP-FIS-01 | `Fiscal/ColaDeTimbradoPruebas.cs`: `CP_FIS_60_…`; `Fiscal/FacturaGlobalPruebas.cs`: `CP_FIS_69_…`; `aplicacion/src/app/fiscal/facturar.spec.ts` (`AC-FIS-01`) | Cubierto | Etiqueta `CP-FIS-01` |
| CP-FIS-02 | `Fiscal/FacturaGlobalPruebas.cs`: `CP_FIS_70_incluidas_mas_excluidas_…`, `T8_se_emite_por_partes_…` (ventas cobradas sin comprobante entran a la global); en el PR 103 (IT-135): `Fiscal/ClienteSinDatosFiscalesPruebas.cs`: `AC_FIS_02_la_venta_a_un_cliente_sin_datos_fiscales_se_confirma_y_queda_en_la_factura_global` | Cubierto con simulador en el PR 103; parcial en `main` | PAC real. La prueba acepta cualquier rechazo 4xx de la factura individual |
| CP-FIS-03 | `Fiscal/ColaDeTimbradoPruebas.cs`: `CP_FIS_65_…` (contra el simulador) | Cubierto con simulador | PAC real |
| CP-FIS-50 | `Fiscal/CertificadosPruebas.cs`: `CP_FIS_75_…`, `CP_FIS_76_…` | Parcial | No se identificó la comprobación sobre respaldos |
| CP-FIS-51 | `Fiscal/ColaDeTimbradoPruebas.cs`: `CP_FIS_65_…` (una rechazada no detiene a las demás) | Parcial | No se identificó la comprobación del motivo visible y la venta sin cambio; PAC real |
| CP-FIS-52 | `Fiscal/GlobalYDespuesIndividualPruebas.cs` (en secuencia, antes y después de timbrar); `Fiscal/FacturaGlobalPruebas.cs` (en concurrencia) | Cubierto en la rama de IT-138, sin integrar | — |
| CP-FIS-68 | `Fiscal/FacturarYCancelarVentaALaVezPruebas.cs` (50 rondas, contra el contrato de cancelación) | Cubierto en la rama de IT-138, sin integrar | No pasa por la ruta de caja |
| CP-FIS-53 | `Fiscal/NotaDeCreditoPruebas.cs`: `CP_FIS_53_la_devolucion_de_una_venta_facturada_crea_un_egreso_…`; vecinas `CP_FIS_71_…` y `BR_FIS_003_…` (6); armado en `Pruebas/Unitarias/Fiscal` | Cubierto con simulador | PAC real. La cancelación (FR-FIS-007) no tiene prueba en `main`; en el PR 103: `Fiscal/CancelacionYSustitucionPruebas.cs` (`CP_FIS_72_…`, `CP_FIS_73_…`, `CP_FIS_74_…`, `BR_FIS_002_cancelar_…`, `BR_CORE_004_cancelar_…`; IT-119), `Fiscal/DescartarYVerificarPruebas.cs` (IT-122) y `aplicacion/src/app/fiscal/cancelar-sustituir.spec.ts` (IT-121) |
| CP-FIS-54 | Ninguna | Sin prueba | E2 (documento con origen en una orden) |
| CP-CRM-01 | `Crm/TareasPruebas.cs`: `P1_AC_CRM_01_…` | Cubierto | Etiqueta `CP-CRM-01` |
| CP-CRM-02 | `Crm/SeguimientoPruebas.cs`: `P2_AC_CRM_02_CP_CRM_02_…` | Cubierto | — |
| CP-CRM-03 | `Crm/TareasPruebas.cs`: `P3_AC_CRM_03_…` | Cubierto | Etiqueta `CP-CRM-03` |
| CP-CRM-50 | `Crm/TareasPruebas.cs`: `P4_CP_CRM_50_…`; para el aviso, `P10_FR_CRM_003_…` | Cubierto | — |
| CP-TER-52 | `Crm/SeguimientoPruebas.cs`: `P16_CP_TER_52_…` | Parcial: solo que una sección que falla no tira las demás | Al día en «Verificación de CAT, TER y VEN» |
| CP-INV-03 | `Inventarios/ReservasYNegativosPruebas.cs`: `BR_INV_004_una_reserva_no_es_una_salida_…` | Cubierto | Etiqueta `CP-INV-03` |
| CP-INV-52 | `Inventarios/TareasPruebas.cs`: `BR_INV_012_la_tarea_libera_las_reservas_vencidas_…` | Cubierto | Etiqueta `CP-INV-52` |

Lo de SPEC-TAL-003 sobre FR-INV-006 (reserva desde la orden de servicio) es de E2 y no tiene código de TAL.

## Verificación de criterios de aceptación (2026-12-04)

Contra `main` (`4f3186d8`). Se abrieron las pruebas citadas, sin correrlas. Rutas bajo `src/backend/Pruebas/Integracion/` salvo indicación; las de `aplicacion/`, bajo `src/frontend/`.

| Criterio | Prueba que lo cubre | Cobertura | Lo que falta |
|---|---|---|---|
| AC-AUT-03 | `Automotriz/BusquedaPruebas.cs`: `BR_AUT_002_un_tipo_que_depende_del_motor_sin_motor_es_422_…`; `aplicacion/src/app/automotriz/pasos-de-vehiculo.spec.ts` («BR-AUT-002: … pide el motor») | Cubierto | — |
| AC-CORE-01 | `Ventas/ConfirmacionDeVentaPruebas.cs`: `Criterio_10_un_documento_de_otra_empresa_o_de_otra_sucursal_responde_404_…` | Cubierto | — |
| AC-CORE-02 | `Core/CanalDePeticionesPruebas.cs`: `BR_CORE_002_la_sucursal_sale_de_la_sesion_…` (consulta y cabeceras); `Core/AislamientoPruebas.cs`: `AC_IT011_5_BR_CORE_002_crear_…_ignora_lo_que_diga_el_cuerpo` | Cubierto en el canal | Ninguna envía otra sucursal en el cuerpo de una venta |
| AC-CORE-03 | `Transversales/AutorizacionesPruebas.cs`: `AC_IT021_5_una_operacion_fuera_de_politica_responde_428_y_la_aprueba_un_tercero_…`, `…_el_autorizador_se_identifica_con_sus_credenciales_en_la_misma_terminal_…` | Cubierto con un módulo de prueba | — |
| AC-CORE-04 | `Transversales/AutorizacionesPruebas.cs`: `AC_IT021_5_nadie_autoriza_lo_que_solicito_salvo_que_el_parametro_…` (la etiqueta `AC-CORE-04` de `autorizacion/interceptor.spec.ts` prueba el reenvío, no esto) | Cubierto | — |
| AC-CORE-05 | `Core/BitacoraDelCambioDePrecioPruebas.cs` (IT-135, leída en `d513f84a`): `AC_CORE_05_el_cambio_de_precio_deja_usuario_terminal_fecha_entidad_y_valores_anterior_y_nuevo` (usuario, terminal, empresa, sucursal, fecha y hora, entidad, 100.00 y 120.00); `Transversales/BitacoraPruebas.cs`: `…_la_bitacora_no_tiene_rutas_de_cambio_ni_de_borrado_…` | Cubierto | — |
| AC-CORE-06 | `Transversales/FoliosEventosEIdempotenciaPruebas.cs`: `AC_IT021_3_cincuenta_documentos_desde_cinco_conexiones_reciben_folios_consecutivos_…` | Cubierto con documento de prueba | No son ventas |
| AC-CORE-07 | `Transversales/ModulosPruebas.cs`: `AC_IT021_3_no_se_deshabilita_un_modulo_que_otro_habilitado_requiere_ni_se_habilita_uno_sin_sus_dependencias` | Cubierto (con `pos` sin `ven`) | El ejemplo con taller es E2 |
| AC-CORE-08 | `Transversales/ModulosPruebas.cs`: `AC_IT021_3_el_canal_niega_las_rutas_de_un_modulo_deshabilitado_y_conserva_los_datos` | Parcial | Que lo anterior siga visible en la ficha del cliente (taller, E2) |
| AC-FIS-02 | `Fiscal/FacturaGlobalPruebas.cs`: `CP_FIS_70_…`, `T8_…`; en el PR 103 (IT-135): `Fiscal/ClienteSinDatosFiscalesPruebas.cs`: `AC_FIS_02_…` | Cubierto con simulador (el PR 103 ya está en `main`; IT-323) | PAC real (ver CP-FIS-02) |
| AC-FIS-03 | `Fiscal/ColaDeTimbradoPruebas.cs`: `CP_FIS_65_sin_red_veinte_facturas_salen_en_orden_al_volver_…` | Cubierto con simulador | PAC real |
| AC-INV-01 | `Inventarios/LibroDeMovimientosPruebas.cs`: `BR_INV_001_un_movimiento_no_se_edita_ni_se_borra_…`, `BR_INV_001_compensar_crea_un_movimiento_contrario_que_referencia_al_original_…` | Cubierto | — |
| AC-INV-02 | `Inventarios/PropiedadDelLibroConTraspasosPruebas.cs` (IT-135, leída en `d513f84a`): `AC_INV_02_despues_de_una_corrida_al_azar_con_traspasos_cada_saldo_es_la_suma_de_sus_movimientos` (entradas, salidas, reservas y traspasos, con verificación de saldos); `Inventarios/PropiedadDelLibroPruebas.cs`: `BR_INV_002_despues_de_operaciones_al_azar_concurrentes_…`; `Inventarios/TareasPruebas.cs`: `BR_INV_002_la_verificacion_detecta_un_saldo_que_no_suma_…` | Cubierto | — |
| AC-INV-03 | `Inventarios/ReservasYNegativosPruebas.cs`: `BR_INV_004_una_reserva_no_es_una_salida_…` | Cubierto | — |
| AC-INV-04 | `Ventas/ConcurrenciaYAtomicidadDeVentaPruebas.cs`: `Criterio_4_treinta_ventas_a_la_vez_por_la_ultima_pieza_pasa_una_…` | Cubierto | — |
| AC-INV-05 | `Ventas/ConfirmacionSimultaneaDeVentaPruebas.cs`: `BR_VEN_008_diez_documentos_enviados_dos_veces_a_la_vez_…_dejan_una_salida_…`; `Inventarios/LibroDeMovimientosPruebas.cs`: `BR_INV_009_repetir_la_linea_de_origen_…` | Cubierto | — |
| AC-INV-08 | `Inventarios/TraspasosPruebas.cs`: `BR_INV_007_el_traspaso_completo_…_con_el_transito_fuera_del_disponible_del_destino` | Cubierto | — |
| AC-POS-01 | `Caja/CobroPruebas.cs`: `CP_POS_01_AC_POS_01_BR_POS_001_AC_POS_cobro_criterio_5_cobrar_exige_turno_propio_abierto_y_de_esta_caja`; `aplicacion/src/app/ventas/venta-mostrador.spec.ts` («sin turno abierto avisa y no deja cobrar…») | Cubierto | — |
| AC-SYN-02 | `Sincronizacion/ActivacionPruebas.cs`: `AC_SYN_01_un_codigo_vencido_un_codigo_usado_y_uno_inexistente_dan_el_mismo_422`, `AC_SYN_01_un_codigo_ya_usado_no_sirve_…` | Cubierto | — |
| AC-SYN-03 | `Sincronizacion/ActivacionSinInternetPruebas.cs`: `AC_SYN_03_sin_internet_el_administrador_genera_el_codigo_y_la_terminal_queda_activa` | Cubierto | — |
| AC-VEN-02 | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `BR_VEN_004_y_005_por_HTTP_…` (cliente con descuento vencido); `Unitarias/Ventas/CalculadoraDePreciosPruebas.cs`: `BR_VEN_005_un_descuento_fuera_de_vigencia_…` | Cubierto | — |
| AC-VEN-03 | `Ventas/ConfirmacionDeVentaPruebas.cs`: `Criterio_9_el_costo_y_el_margen_no_salen_sin_permiso_…` (428 `ven.margen.autorizar` bajo el margen y confirmación solo al autorizar) | Cubierto | — |
| AC-VEN-04 | `Caja/CobroPruebas.cs`: `AC_POS_cobro_criterio_1_si_algo_falla_en_cualquier_paso_no_queda_documento_ni_pago_ni_salida_…`; `Ventas/ConcurrenciaYAtomicidadDeVentaPruebas.cs`: `Criterio_7_si_algo_falla_en_cualquier_paso_…`; `Ventas/EjemplosLiteralesDeVentaPruebas.cs`: `CP_VEN_04_AC_VEN_04_BR_VEN_008_venta_de_tres_lineas_que_falla_antes_de_la_ultima_salida_o_despues_del_pago_no_deja_venta_…` | Cubierto | Ejemplo literal de tres líneas (IT-235). AC-VEN-04 pide fallar «después del pago y antes de la última salida», orden que no existe: los dos puntos se prueban por separado |
| AC-VEN-05 | `Ventas/ConfirmacionDeVentaPruebas.cs`: `BR_VEN_007_cambiar_despues_el_precio_el_nombre_o_el_costo_no_altera_la_venta`; `Caja/CobroPruebas.cs`: `CP_VEN_05_AC_VEN_05_BR_VEN_007_renombrar_el_producto_despues_no_cambia_el_nombre_en_la_venta_ni_en_su_reimpresion` | Cubierto | — |
| AC-VEN-07 | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `BR_VEN_003_y_BR_INV_006_faltantes_sin_decidir_…`; `aplicacion/src/app/ventas/venta-mostrador.spec.ts` («faltantes (BR-VEN-003): … abre la decisión…») | Cubierto | — |
| AC-VEN-09 | `Ventas/CorreccionesPruebas.cs` (tres devoluciones de una pieza sobre tres; la siguiente es 422 `BR-VEN-013` con vendida, devuelta y devolvible) | Cubierto | — |

## Verificación de CAT, TER y VEN (2026-12-04)

Contra `main` (`5144e910`, con el PR 103), por la condición C2 del acta `docs/aceptacion/OLA-CAT-TER-VEN-2026-12-04.md`. Se leyó el código de las pruebas citadas, sin correrlas. Rutas bajo `src/backend/Pruebas/Integracion/` salvo indicación; las de `aplicacion/`, bajo `src/frontend/`. «Parcial» indica que parte del texto del caso no se halló comprobada. Al `5144e910`, salvo CP-TER-52 y CP-VEN-53, ninguna prueba llevaba el número del caso en su nombre; las filas CP-TER-51, CP-CAT-01, CP-CAT-02, CP-VEN-06, CP-VEN-10 y CP-VEN-50 se pusieron al día contra `f8b90896` (IT-190).

| Caso | Prueba que lo ejercita | Cobertura | Lo que falta o no se halló |
|---|---|---|---|
| CP-TER-01 | `Terceros/TercerosPruebas.cs`: `AC_TER_01_un_tercero_con_dos_roles_es_una_sola_ficha`, `BR_TER_001_el_identificador_fiscal_repetido_siempre_es_409_con_la_ficha_existente` | Cubierto | — |
| CP-TER-02 | `Terceros/UnidadesPruebas.cs`: `AC_TER_02_el_cambio_de_propietario_cierra_una_vigencia_abre_otra_y_el_anterior_deja_de_ver_la_unidad` | Cubierto | Las órdenes en el expediente de la unidad: `Taller/TableroYExpedientePruebas.cs`: `AC_TAL_22_BR_TER_004_expediente_por_empresa_con_lo_consumido_recomendaciones_garantias_y_cancelada_sin_detalle_y_vista_unica` (acta IT-985, 2026-12-26) |
| CP-TER-50 | `Terceros/TercerosPruebas.cs`: `DEC_116_16_al_marcar_un_contacto_principal_el_anterior_deja_de_serlo_y_el_borrado_es_logico` | Cubierto | — |
| CP-TER-51 | `Terceros/EliminacionDeTerceroConVentasPruebas.cs`: `CP_TER_51_BR_TER_002_un_tercero_con_ventas_no_se_puede_eliminar_y_solo_se_inactiva_conservando_sus_ventas` (IT-151) | Cubierto | — |
| CP-TER-52 | `Ventas/HistorialDeDocumentosPruebas.cs`: `CP_TER_52_BR_CORE_002_la_ficha_trae_ventas_y_devoluciones_en_orden_cronologico_…`; `Ventas/CotizacionesComplementoPruebas.cs`: `AC_VEN_06_el_historial_del_cliente_trae_las_cotizaciones_…`; `Crm/SeguimientoPruebas.cs`: `P16_CP_TER_52_…`; `Terceros/TercerosPruebas.cs`: `SPEC_TER_001_6_3_la_vista_unica_compone_secciones_…` | Parcial | El módulo deshabilitado en solo lectura tiene prueba desde IT-200 (`Terceros/HistorialConModuloApagadoPruebas.cs`; ver «Verificación de la importación de terceros»). El resto del caso no se volvió a revisar |
| CP-TER-53 | `Terceros/UnidadesPruebas.cs`: `SPEC_TER_001_8_una_unidad_repetida_responde_con_la_existente_y_ofrece_el_cambio_de_propietario` | Cubierto | — |
| CP-CAT-01 | `Ventas/CambioDePrecioSobreLoEmitidoPruebas.cs`: `CP_CAT_01_AC_CAT_01_el_cambio_de_precio_no_altera_la_cotizacion_vigente_ni_la_venta_de_ayer_y_la_venta_nueva_toma_120` (IT-151) | Cubierto | — |
| CP-CAT-02 | `Catalogo/ImportacionDeCienProductosPruebas.cs`: `CP_CAT_02_AC_CAT_02_100_productos_con_2_codigos_repetidos_no_crea_ninguno_y_el_reporte_indica_las_2_filas` (IT-151) | Cubierto | — |
| CP-CAT-50 | `Catalogo/ConceptosPruebas.cs`: `BR_CAT_001_el_codigo_interno_y_los_codigos_de_barras_son_unicos_por_empresa` | Cubierto | — |
| CP-CAT-51 | `Catalogo/ConceptosPruebas.cs`: `BR_CAT_005_un_servicio_no_maneja_existencias_y_el_tipo_concepto_llega_en_E2` | Cubierto | — |
| CP-CAT-52 | `Catalogo/ConceptosPruebas.cs`: `NFR_CAT_rendimiento_la_busqueda_con_10000_conceptos_con_precio_responde_en_menos_de_un_segundo`; `Rendimiento/VolumenDeMostradorPruebas.cs`: `NFR_REN_02_…` carga 50,000 productos y también exige que la búsqueda `GET /cat/conceptos` cumpla 1 s en el percentil 95 | Parcial en la corrida normal | La de 50,000 solo corre con `PLATAFORMA_VOLUMEN_REN=1`. Decisión de CI (acta 2026-12-26): `.github/workflows/volumen.yml` la corre cada domingo (cron `23 11 * * 0`) con esa variable; en las demás corridas, solo a pedido |
| CP-CAT-53 | Ninguna | Sin prueba | E2 (FR-CAT-017) |
| CP-VEN-01 | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `BR_VEN_004_y_005_por_HTTP_…` (cliente 8 % y promoción 12 %: gana la promoción, sin sumarse); `Pruebas/Unitarias/Ventas/CalculadoraDePreciosPruebas.cs`: `BR_VEN_004_un_solo_descuento_por_linea_el_mayor_y_nunca_se_suman`; `Ventas/EjemplosLiteralesDeVentaPruebas.cs`: `CP_VEN_01_AC_VEN_01_BR_VEN_004_cliente_8_manual_12_queda_el_manual_y_manual_5_queda_el_del_cliente_sin_sumarse` | Cubierto | Ejemplo literal de AC-VEN-01 (IT-235): cliente 8 %, manual 12 % gana el manual; manual 5 % gana el del cliente |
| CP-VEN-02 | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `BR_VEN_004_y_005_por_HTTP_…`; `Pruebas/Unitarias/Ventas/CalculadoraDePreciosPruebas.cs`: `BR_VEN_005_un_descuento_fuera_de_vigencia_…` | Cubierto | — |
| CP-VEN-03 | `Ventas/ConfirmacionDeVentaPruebas.cs`: `Criterio_9_el_costo_y_el_margen_no_salen_sin_permiso_…` | Cubierto en la regla | Cifras distintas de las del criterio |
| CP-VEN-04 | `Caja/CobroPruebas.cs`: `AC_POS_cobro_criterio_1_si_algo_falla_en_cualquier_paso_…`; `Ventas/ConcurrenciaYAtomicidadDeVentaPruebas.cs`: `Criterio_7_si_algo_falla_en_cualquier_paso_…`; `Ventas/EjemplosLiteralesDeVentaPruebas.cs`: `CP_VEN_04_AC_VEN_04_BR_VEN_008_venta_de_tres_lineas_…` | Cubierto | Ejemplo literal de tres líneas (IT-235); los dos puntos de falla se prueban por separado |
| CP-VEN-05 | `Ventas/ConfirmacionDeVentaPruebas.cs`: `BR_VEN_007_cambiar_despues_el_precio_el_nombre_o_el_costo_no_altera_la_venta` | Cubierto | — |
| CP-VEN-06 | `Ventas/CotizacionDeCuatroLineasPruebas.cs`: `CP_VEN_06_AC_VEN_06_la_venta_tiene_las_4_lineas_con_sus_precios_y_descuentos_y_la_cotizacion_queda_convertida_con_referencia` (IT-151); además `Ventas/CotizacionesPruebas.cs`: `AC_VEN_06_convertir_no_cambia_nada_…` | Cubierto | — |
| CP-VEN-07 | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `BR_VEN_003_y_BR_INV_006_faltantes_sin_decidir_…`; `aplicacion/src/app/ventas/venta-mostrador.spec.ts` («faltantes (BR-VEN-003): …») | Cubierto | — |
| CP-VEN-08 | `Ventas/CorreccionesPruebas.cs`: `Criterios_1_y_5_cancelar_regresa_la_pieza_…`, `Criterio_7_cancelar_exige_motivo_…`; `Caja/ReembolsosPruebas.cs`: `AC_VEN003_una_cancelacion_reembolsa_cada_pago_en_su_forma_en_el_turno_de_quien_atiende_…` | Cubierto entre las tres | — |
| CP-VEN-09 | `Ventas/CorreccionesPruebas.cs`: `Criterio_3_tres_devoluciones_parciales_…` (la que excede es 422 `BR-VEN-013` con vendida, devuelta y devolvible); `Ventas/EjemplosLiteralesDeVentaPruebas.cs`: `CP_VEN_09_AC_VEN_09_BR_VEN_013_de_4_vendidas_con_3_devueltas_devolver_2_se_rechaza_y_solo_queda_1` | Cubierto | Ejemplo literal (4 vendidas, 3 devueltas, devolver 2) en IT-235 |
| CP-VEN-10 | `Ventas/CobroDeLineaSurtidaPorOrigenPruebas.cs`: `CP_VEN_10_AC_VEN_10_confirmar_y_cobrar_una_linea_surtida_por_su_origen_no_genera_ningun_movimiento_de_inventario` (IT-151) | Cubierto con origen opaco | Sin módulo de origen real (TAL, E2) |
| CP-VEN-50 | `Caja/VentaEnEsperaSinEfectosPruebas.cs`: `CP_VEN_50_la_venta_en_espera_no_consume_folio_ni_toca_existencias_y_devuelve_todas_sus_lineas` (IT-144); además `Caja/CajaPruebas.cs`: `UC_VEN_01_…` | Cubierto | — |
| CP-VEN-51 | `Ventas/CotizacionesPruebas.cs`: `CP_VEN_51_AC_VEN_06_vencida_no_conserva_precios_…_y_la_tarea_vence_una_vez_…`, `CP_VEN_51_AC_VEN_06_la_tarea_vence_cada_cotizacion_en_el_dia_local_de_su_sucursal_…` | Cubierto | — |
| CP-VEN-52 | `Ventas/AplicarSaldoFavorPruebas.cs`: `CP_VEN_52_AC_VEN003_aplicar_el_saldo_a_favor_usa_el_mas_antiguo_primero_…` | Cubierto | — |
| CP-VEN-53 | `Ventas/AnticiposPruebas.cs`: `CP_VEN_53_…` (ver «Verificación de POS, anticipos y abonos») | Cubierto | — |

### Identificadores en nombres de prueba que no coinciden con el criterio

Condición C3 del acta: se deja documentado; no se renombra ninguna prueba.

| Identificador en el nombre | Lo que prueba | Criterio con ese número | Dónde se prueba el criterio |
|---|---|---|---|
| `AC_VEN_01_…` (`Ventas/ConfirmacionDeVentaPruebas.cs`) | La confirmación completa de una venta: folio, inventario, copia, bitácora y evento | AC-VEN-01: solo el mayor descuento | CP-VEN-01 |
| `AC_VEN_08_…` (`Ventas/AnticiposPruebas.cs`) | Cancelar y devolver regresan lo aplicado al saldo del anticipo | AC-VEN-08: cancelación con reversa, venta pagada en efectivo | CP-VEN-08 |
| `AC_CAT_02_…` (`Catalogo/PreciosPruebas.cs`) | Un cambio de precio no toca la copia de lo vendido (contenido de AC-CAT-01) | AC-CAT-02: la importación con errores no aplica nada | CP-CAT-02 |

## Verificación de VEN, FIN e iteraciones desde el PR 109 (2026-12-04)

Contra `f8b90896` (IT-190, condición C1 del acta de la ola de POS). Se buscaron los identificadores en el código y se leyeron nombres y, donde se indica una cifra, aserciones; no se compiló ni se corrieron pruebas. Rutas bajo `src/backend/Pruebas/Integracion/` salvo indicación; las de `aplicacion/` y `bibliotecas/`, bajo `src/frontend/`. Los casos CP-VEN están en «Verificación de CAT, TER y VEN» y CP-VEN-53 también en la sección de POS. Los casos CP-POS no se tocaron aquí.

### Casos de FIN

Ninguna prueba lleva `CP-FIN` en su nombre (búsqueda sin resultados en `Pruebas/`).

| Caso | Prueba que lo ejercita | Cobertura | Lo que falta |
|---|---|---|---|
| CP-FIN-01 | `Finanzas/CreditoPruebas.cs`: `CP_FIN_01_AC_FIN_01_dos_ventas_a_la_vez_sobre_el_mismo_limite_no_lo_rebasan` y `CP_FIN_01_AC_FIN_01_excederla_pide_autorizacion_ligada_al_documento_y_al_importe_de_un_solo_uso`; `Finanzas/CreditoExcedidoPorCajaPruebas.cs`: `CP_FIN_01_AC_FIN_01_BR_FIN_002_la_venta_a_credito_de_1000_se_detiene_y_se_puede_pagar_de_contado` y `..._detenida_pasa_con_autorizacion` | Cubierto en servidor y en interfaz (`ventas/venta-credito.spec.ts`, IT-236) | Interfaz con servidor simulado |
| CP-FIN-02 | `Finanzas/CreditoEntreSucursalesPruebas.cs`: `CP_FIN_02_AC_FIN_02_BR_FIN_001_el_saldo_generado_en_una_sucursal_reduce_el_disponible_en_la_otra` (10,000, 6,000 y disponible 4,000) | Cubierto | — |
| CP-FIN-03 | `Finanzas/AbonosPruebas.cs`: `CP_FIN_03_AC_FIN_03_un_abono_se_reparte_por_antiguedad_o_exacto` y `CP_FIN_03_AC_FIN_03_BR_FIN_003_600_aplicados_al_primero_y_parte_al_segundo_dejan_0_y_200`; `aplicacion/src/app/credito/abonos.spec.ts` (`AC-FIN-03`) | Cubierto | — |

En FIN el número `AC_FIN_nn` del nombre de una prueba no siempre es el del criterio `AC-FIN-nn`: `AC_FIN_02_excederla_…` prueba el contenido de AC-FIN-01, y solo existen los criterios AC-FIN-01 a 03 en `criterios-aceptacion.md` aunque hay pruebas hasta `AC_FIN_08`. No se renombra ninguna.

### Iteraciones integradas desde el PR 109

| Iteración (PR) | Requisito o caso | Prueba hallada | Revisión registrada | Lo que falta o no se comprobó |
|---|---|---|---|---|
| IT-159, IT-164 (109) | CP-POS-55, CP-POS-56, FR-POS-009 | Ver «Verificación de POS, anticipos y abonos» | Ver sus fichas | — |
| IT-160 (109) | FR-INV-006, FR-INV-009; CP-INV-55 a 68 | `Inventarios/CompensacionConReservasPruebas.cs` (`CP_INV_55_56_…`, `CP_INV_59_…`, `CP_INV_61_…`), `Compras/CorreccionConReservasPruebas.cs` (`CP_INV_55_57_…`, `CP_INV_58_…`, `CP_INV_60_…`), `Inventarios/ConteosPendientesPruebas.cs` (`CP_INV_62_63_64_…` a `CP_INV_68_…`) | `IT-160-revision.md`: falla en ciclo 1 por pruebas; en ciclo 2 el coordinador la da por buena | — |
| IT-161 (109) | FR-FIS-006; CP-FIS-55 a 58 | `Fiscal/ReintentoDeNotaDeCreditoPruebas.cs` (casos `DEC_195_caso_01_…` en adelante); `aplicacion/src/app/fiscal/reintentar-nota.spec.ts` | PASA en lectura | Ninguna lleva `CP-FIS-55` a `58` (la correspondencia por número de caso no se auditó); PAC real |
| IT-162 (109) | H3 a H5: saldos a favor, valuación, reservas y ubicaciones | `aplicacion/src/app/credito/consultas-fin.spec.ts` («H3: …»), `inventarios/valuacion.spec.ts` («H4: …»), `inventarios/reservas.spec.ts` e `inventarios/ubicaciones.spec.ts` («H5: …») | PASA en lectura | — |
| IT-163 (109) | `verificar-datos` parcial; AC-POS-04 | `Verificacion/VerificarDatosPruebas.cs`; `Caja/CobroPruebas.cs` (`CP_POS_51_AC_POS_04_…`) | Ver su ficha | La ficha anota documentos pendientes (`instalador/LEEME.md`, guía de prueba) |
| IT-165 (109) | Prueba intermitente de facturar en Windows | `aplicacion/src/app/fiscal/facturar.spec.ts`, `ventas/turno-actual.spec.ts` | Ver su ficha | Sin requisito propio |
| IT-166 (110) | FR-POS-009 (`Alt+G`, `Alt+U`); reembolso anterior | `aplicacion/src/app/ventas/venta-mostrador.spec.ts`, `fiscal/estado-fiscal.spec.ts`, `ventas/cancelacion-panel.spec.ts`, `ventas/devolucion-panel.spec.ts` | PASA en ciclo 2 | — |
| IT-169 (110) | PI-PLA-02, PI-PLA-04 (AC-CORE-07); CI diaria | `Transversales/PlataformaSinExtensionesPruebas.cs` (`PI_PLA_02_…`), `Transversales/ModulosPruebas.cs` (`AC_IT021_3_no_se_deshabilita_…`); `.github/workflows/backend.yml` | Ver su ficha | Que la corrida programada ya haya ocurrido no se comprobó |
| IT-170 (110) | Recorridos `venta`, `devoluciones` y `anticipos` | `src/frontend/herramientas/recorrido/`; resultado 33/33, 41/41 y 47/47 según su ficha | Ver su ficha | No se repitieron aquí; equipo real |
| IT-168 (111) | Instalador: pruebas en Windows (SPEC-INS-001) | `instalador/pruebas/probar-windows.ps1`, `probar-respaldo-windows.ps1` | PASA en lectura estática, condicionada a la CI | La retención de `respaldos/` no se construyó como regla (ver ficha) |
| IT-171 (112) | FR-VEN-013 (D-04, D-05) | `Ventas/AutorizarDevolucionDeAnticipoPruebas.cs` (`BR_CORE_011_SPEC_VEN_003_D04_…`, `BR_CORE_004_SPEC_VEN_003_D04_…`, `SPEC_VEN_003_D04_…`); `aplicacion/src/app/entorno.spec.ts`, `herramientas/banderas.prueba.mjs` | PASA | Las copias de roles ya hechas por una empresa no reciben el permiso (reporte de la ficha) |
| IT-167 (113) | FR-INV-010, FR-INV-013, FR-INV-017 (H2, servidor) | `Inventarios/SolicitudesSinRespuestaPruebas.cs` (`BR_INV_009_H2_…`, `H2_…`, `BR_CORE_001_…`, `BR_CORE_003_…`) | PASA, con segunda revisión | — |
| IT-174 (115) | Los mismos (H2, pantalla) | `aplicacion/src/app/inventarios/ajuste-formulario-envio.spec.ts` | PASA; la segunda revisión pasó tras una corrección | Sin recorrido en navegador hallado |

IT-175 a IT-181 son solo documentos. IT-172, IT-173 y IT-182 en adelante no estaban integradas en `f8b90896` y no se cuentan. La tabla «por clase» de abajo no se regeneró.

## Verificación de VEN, FIN y POS, cierre de C1 (2026-12-04)

Contra `main` en `43e71d32` (IT-220). Solo búsqueda y lectura de código, pruebas y fichas; no se compiló ni se corrieron pruebas. Rutas bajo `src/backend/Pruebas/` salvo indicación; las de `aplicacion/` y `bibliotecas/`, bajo `src/frontend/`.

Lo que nombra la condición C1 del acta de la ola de POS está en la matriz: FR-VEN-013 a 015, FR-FIN-011 y FR-POS-011 con tarea y código; CP-POS-50 a 55, CP-VEN-53 y AC-POS-03 con una prueba que lleva su identificador (hallado en los nombres). Que esa prueba pase la dice la CI, no esta lectura.

### Criterios de VEN, FIN y POS que no estaban en la tabla de criterios

| Criterio | Prueba que lo ejercita | Cobertura | Lo que falta |
|---|---|---|---|
| AC-VEN-01 (reescrito, DEC-204) | `Unitarias/Ventas/CalculadoraDePreciosPruebas.cs`: `BR_VEN_004_en_empate_gana_el_primero_del_orden_y_el_manual_solo_gana_si_es_estrictamente_mayor`; `Integracion/Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `BR_VEN_004_y_005_por_HTTP_…` | Cubierto en la regla | El ejemplo literal (cliente 8 %, manual 12 % y después 5 %) por HTTP. La prueba `AC_VEN_01_…` es de otra cosa (ver tabla de identificadores) |
| AC-VEN-06 | `Integracion/Ventas/CotizacionDeCuatroLineasPruebas.cs`: `CP_VEN_06_AC_VEN_06_…` | Cubierto | — |
| AC-VEN-08 | `Integracion/Ventas/CorreccionesPruebas.cs`: `Criterios_1_y_5_cancelar_regresa_la_pieza_…`; `Integracion/Caja/ReembolsosPruebas.cs`: `AC_VEN003_una_cancelacion_reembolsa_cada_pago_en_su_forma_en_el_turno_de_quien_atiende_…` | Cubierto entre las dos | Ninguna lleva `AC-VEN-08` por la cancelación ni junta las 2 piezas pagadas en efectivo |
| AC-VEN-10 | `Integracion/Ventas/CobroDeLineaSurtidaPorOrigenPruebas.cs`: `CP_VEN_10_AC_VEN_10_…` | Cubierto con origen opaco | Módulo de origen real (E2) |
| AC-POS-02 | `Integracion/Caja/CajaPruebas.cs`: `CP_POS_02_AC_POS_02_BR_POS_003_con_5000_esperados_y_4950_declarados_…` | Cubierto | — |
| AC-FIN-01 | `Integracion/Finanzas/CreditoExcedidoPorCajaPruebas.cs` (`CP_FIN_01_AC_FIN_01_…`, límite 10,000 y saldo 9,500) | Cubierto en servidor y en interfaz (`ventas/venta-credito.spec.ts`, IT-236) | — |
| AC-FIN-02 | `Integracion/Finanzas/CreditoEntreSucursalesPruebas.cs`: `CP_FIN_02_AC_FIN_02_…` | Cubierto | — |
| AC-FIN-03 | `Integracion/Finanzas/AbonosPruebas.cs`: `CP_FIN_03_AC_FIN_03_BR_FIN_003_600_aplicados_al_primero_y_parte_al_segundo_dejan_0_y_200` | Cubierto | — |

### Iteraciones de VEN, FIN y POS integradas después de `f8b90896`

| Iteración | Requisito | Prueba hallada | Revisión registrada | Lo que falta o no se comprobó |
|---|---|---|---|---|
| IT-172, IT-173 | FR-TER-009, CP-TER-52 (historial de ventas; D-34) | `Integracion/Ventas/HistorialDeDocumentosPruebas.cs`; `Integracion/Ventas/VolumenDeHistorialDelClientePruebas.cs` (solo con `PLATAFORMA_VOLUMEN_HISTORIAL=1`, no en la CI) | `IT-173-revision.md`: PASA las dos, con condiciones | Corrida de IT-173 que falló en la carga de datos, dos veces: no se midió con la versión final. Repetida en IT-253 (2026-12-04) con la prueba en lotes de 50,000 y plazo de 300 s: pasa 1 de 1 en 3 min 39 s (carga de datos 52 s; carga del servidor 15.2 al iniciar y 13.7 al terminar; MySQL compartido, no en la CI). Mediana/peor ms con `rep.ventas.consultar` · alcance propio: público página 1 204/254 · 191/220, última 787/850 · 407/540; ruta de la ficha 172/208 · 172/231. La referencia de 500 ms es de SPEC-CRM-001 §13, no de esta sección; no se declara cumplida |
| IT-182, IT-184 | FR-POS-004 (respuesta tardía de un envío) | `bibliotecas/nucleo/comun/operacion-con-diario.spec.ts`, `envio-congelado.spec.ts`; `aplicacion/src/app/ventas/cobro.spec.ts` | `IT-182-revision.md`, `-revision-2.md` (ciclo 1 NO PASA; ciclo 2 PASA, commit `7ed480ad`), `-revision-union.md`; `IT-184-revision.md` y `-revision-2.md`: PASA | Sin recorrido en navegador hallado |
| IT-185, IT-192 | FR-POS-004, FR-POS-011, FR-FIN-004, FR-VEN-013 (envíos al cambiar la sesión) | `aplicacion/src/app/credito/abono-formulario.spec.ts`, `reversa-abono.spec.ts`, `ventas/anticipos.spec.ts`, `pendientes.spec.ts`, `cobro.spec.ts` | PASA, con segunda revisión (IT-192 con 3 observaciones) | Sin recorrido en navegador hallado |
| IT-191 | FR-VEN-013 (D-04); CP-POS-01 a 03, CP-VEN-05 | `Integracion/Ventas/ReembolsoDeAnticipoPorRolPruebas.cs`; `Integracion/Caja/CajaPruebas.cs`, `CobroPruebas.cs` | `IT-191-revision.md`: PASA | — |
| IT-195 | CP-FIN-01 a 03 | Ver «Casos de FIN» | `IT-195-revision.md`: PASA en lectura | — |

IT-183 (FIS) e IT-204 (REP) no son de VEN, FIN ni POS y no se revisaron aquí. IT-201, IT-208, IT-209 e IT-211 no están integradas en `43e71d32` y no se cuentan.

**IT-235 (2026-12-04):** CP-VEN-01 a 04, 07 a 09, 51 y 52 tienen prueba con su identificador; los ejemplos literales de AC-VEN-01, AC-VEN-04 y CP-VEN-09 están en `Ventas/EjemplosLiteralesDeVentaPruebas.cs`. AC-VEN-04 pide fallar «después del pago y antes de la última salida», orden que no existe (las salidas van antes del pago): se prueban los dos puntos por separado.

### Pruebas que no existen (no las exige el texto de C1)

| Qué falta | Dónde |
|---|---|
| Cifras literales de CP-VEN-02 y CP-VEN-03: no hay cifras propias que cubrir. `casos-prueba.md` remite a AC-VEN-02 y AC-VEN-03, cubiertos; las pruebas con su identificador son `Ventas/AutorizacionesYReglasDeVentaPruebas.cs` (`CP_VEN_01_CP_VEN_02_…`) y `Ventas/ConfirmacionDeVentaPruebas.cs` (`CP_VEN_03_…`) (IT-311) | VEN |
| Prueba con identificador de FR-FIN-011 (requisito E2: no es hueco de E1; IT-323) | FIN |
| CP-POS-55 contra servidor real en navegador; CP-POS-56 en servidor (el caso es de interfaz) | POS |
| Marca de copia en los reembolsos anteriores (C7; IT-209 sin integrar) | POS |
| CP-TAL-10 y AC-TAL-10 (cobro del documento de una orden de servicio) y origen real de FR-VEN-014 y 015 | E2 |
| Impresora, lector y cajón con equipo real (C5) | POS |

La tabla «por clase» de abajo no se regeneró.

## Verificación de la importación de terceros (2026-12-04)

SPEC-TER-001 §14 (DEC-207): servidor IT-200 (`Modulos/Terceros/`, `database/migrations/ter/0002`), pantalla IT-203 (`aplicacion/src/app/terceros/importacion-terceros.ts` y su `.spec.ts`). Contra `main` en `742dacf6` (IT-229): lectura de código y pruebas, sin compilar ni correr. Rutas bajo `src/backend/Pruebas/Integracion/Terceros/`, archivos `ImportacionDeTercerosPruebas.cs` e `ImportacionDeTercerosFallasPruebas.cs`. La especificación no tiene todavía identificador de requisito: no hay fila en la tabla de TER.

| Caso de §14.12 | Prueba | Observación |
|---|---|---|
| 1 | `IMP_1_los_archivos_no_validos_se_rechazan_y_windows_1252_se_lee` | Parcial: comprueba BOM y las primeras ocho columnas |
| 2 | `IMP_1_con_un_error_no_se_escribe_nada_y_se_reportan_todas_las_filas` | Clave repetida, con menos de 100 filas |
| 3 a 6 | `IMP_2_IMP_3_IMP_4_simular_no_escribe_aplicar_crea_completo_y_repetir_no_cambia_nada`; además `IMP_4_la_huella_de_una_simulacion_de_otra_empresa_no_habilita_aplicar` | Ejercitados |
| 7 | `IMP_3_caso_7_…` | Ejercitado |
| 8 y 12 | `IMP_2_resuelve_por_identificador_agrega_rol_y_la_celda_vacia_no_borra`; `IMP_1_IMP_2_caso_8_…_y_caso_12_…` | Ejercitados |
| 9 y 10 | `IMP_2_resuelve_por_identificador_agrega_rol_y_la_celda_vacia_no_borra` | Ejercitados |
| 11 | `IMP_1_con_un_error_no_se_escribe_nada_y_se_reportan_todas_las_filas` | Ejercitado |
| 13 | `IMP_5_sin_los_permisos_responde_403_y_no_registra_nada` | Ejercitado |
| 14 | `IMP_7_la_misma_clave_convive_entre_empresas_y_una_carga_ajena_no_existe` | Ejercitado |
| 15 | `IMP_1_IMP_6_caso_15_…` (inmediata y en cola) | Ejercitado |
| 16 | `IMP_6_sobre_el_maximo_inmediato_corre_en_segundo_plano_y_borra_el_archivo` | Con el máximo inmediato bajado a 2; no con 5,001 filas |
| 17 | `IMP_6_caso_17_…` (dos pruebas) | El paro se simula en la base; no se detiene el proceso |
| 18 | `IMP_1_los_archivos_no_validos_se_rechazan_y_windows_1252_se_lee` | Ejercitado |
| 19 | `Integracion/Terceros/VolumenDeImportacionDeTercerosPruebas.cs` (solo con `PLATAFORMA_VOLUMEN_IMPORTACION=1`; no corre en la CI) | Medido en IT-253 (2026-12-04), con el servidor cargado: pasa 1 de 1 en 4 min 44 s. Simulación 3.9 s; aplicación 273 s (40,000 creados y 10,000 actualizados); memoria pico 704 MB (antes 227 MB). Carga del servidor 10.1 al iniciar y 6.1 al terminar. §14.9 no fija límite de tiempo: no se declara cumplido ninguno |

D-12 (CP-TER-52, módulo deshabilitado): `HistorialConModuloApagadoPruebas.cs`, `CP_TER_52_la_seccion_de_un_modulo_apagado_se_entrega_en_solo_lectura_y_con_su_permiso`.

## Verificación de los PR 126 a 135 (IT-234, 2026-12-04)

Contra `main` en `be36b55c`. Solo búsqueda y lectura de código, pruebas y fichas; no se compiló ni se corrieron pruebas. Las comprobaciones de los PR 126 a 135 constan en SUCCESS en GitHub. Las secciones fechadas anteriores que dicen «sin integrar» o «sin construir» sobre IT-200 a IT-216 describen su versión; para estas filas vale esta.

| Qué | Iteración (PR) | Prueba hallada | Revisión registrada | Lo que falta o no se comprobó |
|---|---|---|---|---|
| CP-VEN-54 (BR-AUT-008) | IT-201 (126), IT-208 (135) | `Ventas/CotizacionContextoPruebas.cs` (`CP_VEN_54_…` y `SPEC_VEN_002_14_…`); `aplicacion/src/app/ventas/contexto-de-busqueda.spec.ts` y `automotriz/pase-a-cotizacion.spec.ts` («CP-VEN-54: …») | `IT-201-revision.md` (ciclo 1 NO PASA solo por reserva; la ficha la amplió); `IT-208-revision.md`: PASA por lectura | Recorrido contra servidor real y revisión visual no hallados; leyenda del PDF pendiente; menores de `IT-208-revision.md` en IT-230 |
| CP-POS-57, marca de copia (C7 del acta del POS) | IT-209 (134) | Ver la fila CP-POS-57 en «Verificación de POS, anticipos y abonos» | `IT-209-revision.md` y `-revision-2.md`: PASA | Papel sin probar; el original puede volver a pedirse (DEC-207, DEC-211) |
| CP-POS-59, retiros y salidas con autorización (provisional; DEC-234) | IT-380 | `RetirosAutorizadosPruebas`, `RolesDeOrigenPruebas`, `turno-retiro.spec.ts` | Pendiente (IT-380) | Provisional hasta que el negocio dé motivos y topes (N7) |
| D-23, base con datos (SPEC-INS-001 §5.1) | IT-210 (129) | `instalador/pruebas/probar-existente-linux.sh`, `probar-linux.sh` y `probar-windows.ps1` (secciones «D-23») | `IT-210-revision.md` (ciclo 1 NO PASA, documentación); `-revision-2.md`: PASA | Sin respaldo previo al confirmar (R1 de la segunda revisión; espera decisión) |
| R5, conservar puerto y opciones de respaldo (DEC-209) | IT-210 (129) | `probar-existente-linux.sh`, `probar-linux.sh` y `probar-windows.ps1` (secciones «DEC-209, R5») | `IT-210-revision-2.md` | — |
| R6, 3 respaldos previos (DEC-209) | IT-210 (129) | `probar-existente-linux.sh`, `probar-linux.sh` y `probar-windows.ps1` (comprobaciones «R6») | `IT-210-revision-2.md` | Los volcados `antes-de-recuperar` no se cuentan ni se borran |
| Seguimiento de CRM por sucursal en la vista del cliente (FR-CRM-004, BR-CORE-002; DEC-209, H5) | IT-216 (128) | `Crm/TareasPruebas.cs`: `P16_BR_CORE_002_DEC_209_la_seccion_de_seguimiento_de_la_vista_unica_solo_trae_lo_de_la_sucursal_de_la_sesion` | `IT-216-revision.md`: PASA | Menor anterior al cambio: la sección «Crédito» solo declara el permiso de administrar crédito, y SPEC-FIN-001 §5.1 admite también el de registrar abonos |
| Certificado en las PCs con Linux (IN-3) | IT-226 (133) | `instalador/pruebas/probar-confiar-pc-linux.sh` | `IT-226-revision.md`: PASA | `confiar-pc.ps1` no se tocó |

## Verificación de SC-026 (IT-274, 2026-12-04)

No hay generador de esta matriz: se puso al día a mano y solo en lo que toca SC-026. Lectura de código y de pruebas en la rama `iter/IT-274-matriz-sc026` (`9409cefb`); no se compiló ni se corrió ninguna prueba. Las pruebas están en `src/backend/Pruebas/Integracion/Ventas/`.

| Cambio de SC-026 | Requisitos | Prueba hallada | Sin evidencia |
|---|---|---|---|
| A y B: el regreso del pago no depende de un evento; TAL no escucha en E2 | FR-TAL-042 | Lado de VEN: `DocumentosPorOrigenPruebas.cs`, `SPEC_TAL_004_T4_bloquear_consultar_y_pasar_todo_el_saldo_a_credito_una_vez` | La pregunta del saldo al entregar: sin módulo TAL ni prueba |
| C: UC-TAL-09, cierre en una sola transacción; RE1 sin documento a medias | FR-TAL-040, FR-TAL-041 | Ninguna de TAL | `CP-TAL-11` a `CP-TAL-13` sin prueba (E2). Que la orden siga En control de calidad si VEN falla: sin prueba. IT-301 agregó al cierre técnico (procesos-taller) la condición de no tener reservas vivas (SPEC-TAL-004 §6.1): sin prueba |
| D 1 y 2: copia firme, precio convenido y costo por línea | FR-VEN-014, FR-VEN-015 | `CalculoPorOrigenPruebas.cs`: `SPEC_TAL_002_firme_recalcula_con_la_copia_aunque_el_catalogo_diga_otra_cosa_y_valida_la_forma`, `SPEC_TAL_002_precio_convenido_sin_lista_sin_descuento_ni_permiso_de_precio_y_solo_sin_existencias`; `DocumentosPorOrigenPruebas.cs`: `BR_TAL_012_T1_T2_crea_sin_salida_por_lo_surtido_con_su_costo_y_repetir_responde_el_mismo` | No se halló prueba del rechazo de `costoUnitario` sin `surtidaPorOrigen`, ni de una repetición que cambie solo `precioAplicado` o `descuento` |
| D 3: un solo documento confirmado por origen y clase | FR-VEN-015 | `DocumentosPorOrigenPruebas.cs`: `BR_TAL_012_cancelado_el_documento_el_mismo_origen_deja_crear_otro_nuevo`, `BR_TAL_012_cincuenta_creaciones_a_la_vez_del_mismo_origen_dejan_un_documento_un_folio_un_anticipo_aplicado_y_un_evento` | No se comprobó una prueba propia de la exclusión de las conversiones de cotización |
| D 4 y 5: contrato `ISaldoDeDocumentos` | FR-VEN-014, FR-VEN-015, FR-TAL-042 | `DocumentosPorOrigenPruebas.cs`: `SPEC_TAL_004_T4_bloquear_consultar_y_pasar_todo_el_saldo_a_credito_una_vez`, `SPEC_TAL_004_T4_un_documento_con_parte_a_credito_no_se_pasa_otra_vez` | La primera no afirma en su texto la publicación de `ven.documento.pagado`; no se halló en ese archivo prueba de ese evento |

## Verificación de IT-243 a IT-286 (IT-289, 2026-12-05)

Contra `origin/main` en `05dc89b3`. Puesta al día a mano, solo con búsqueda y lectura de código, pruebas y fichas: **no se compiló ni se corrió ninguna prueba y no se consultó la integración continua**. «Prueba hallada» quiere decir que existe con ese nombre, no que aquí se haya visto pasar. Para lo que sigue, esta sección vale sobre las filas y secciones fechadas antes. La tabla «por clase» no se regeneró. Abreviaturas: `I/` = `src/backend/Pruebas/Integracion/`; `A/` = `src/frontend/aplicacion/src/app/`; `N/` = `src/frontend/bibliotecas/nucleo/`; `P/` = `instalador/pruebas/`.

| Qué (requisito, regla o decisión) | Iteración | Prueba hallada (archivo: nombre) | Sin evidencia o pendiente |
|---|---|---|---|
| SPEC-POS-001 §5.1: cobro en pendientes y mostrador (auditoría de pantallas) | IT-243 | `A/ventas/pendientes.spec.ts`: «IT-243 H1, SPEC-POS-001 §5.1: con un cobro sin respuesta la página lo dice y no deja cobrar otro documento», «IT-243 H2, SPEC-POS-001 §5.1: solo la primera impresión es original; la siguiente va como copia», «IT-243 H7, diseño §8: sin servidor de sucursal no se abre ni se envía un cobro; al volver, sí»; `A/ventas/venta-mostrador.spec.ts`: «IT-243 A3, diseño §8: sin servidor de sucursal ni el botón ni F9 abren el cobro; lo capturado se conserva» | Sin recorrido contra servidor real en esta verificación |
| SPEC-POS-001 y SPEC-VEN-001: turno, devolución, documentos y esperas (H3 a H6, H9 a H12) | IT-244, IT-250 | `A/ventas/auditoria-pos-244.spec.ts`, p. ej. «H3: respuesta perdida de un corte hecho: consulta el turno y muestra el corte con el mismo envío», «H6: mientras la cancelación sale, la X no cierra ni pregunta», «H12: sin permiso ofrece volver al inicio; sin abrir lo explica» | H8 va en la fila de la sonda |
| SPEC-CORE-002 §5.1, sonda de la clave y plazo en caja y venta (H8; DEC-214) | IT-251, IT-267, IT-273 | `I/Transversales/SondaDeClaveSinCuerpoPruebas.cs`: `IT_251_sin_respuesta_previa_la_sonda_da_400_guardado_y_el_original_ya_no_puede_confirmar_en_cada_ruta`, `IT_251_con_el_original_en_curso_la_sonda_espera_y_responde_segun_como_termine`, `IT_267_con_la_espera_del_candado_agotada_la_sonda_da_500_sin_guardar_y_despues_422`; `N/comun/sonda-de-clave.spec.ts`: «cada operación sondea su propia ruta (R5, C4)»; `N/comun/llamar-api.spec.ts`: «cada servicio de caja y venta manda 30 000 ms, pasando por los interceptores»; `A/credito/reversa-abono.spec.ts`: «DEC-214 R5 y C4: tras un 404 de la consulta, la sonda va a /pos/reembolsos (no a /pos/cobros) con la misma clave» | `IT-251-revision.md`: ciclo 1 FALLA y ciclo 2 (commit 7309d0a8) PASA por lectura; el encabezado de la ficha quedó sin actualizar. IT-285 (límite de espera, aviso al reabrir y versión en abono y reversa) está en `main` desde el PR 162; su detalle no se ha pasado a esta fila |
| Venta no presenta como venta un abono o una reversa recuperados | IT-284 | `A/ventas/venta-mostrador.spec.ts`: «de ruta desconocida y que sí llegó: no la llama venta ni ofrece comprobante», «reversa apartada sin red y consultada después: el aviso sigue siendo de la reversa», «el abono no se recupera en Venta: ni consulta ni avisa»; casos por tipo en `A/ventas/envio-sin-respuesta.spec.ts` | — |
| BR-FIN-003, BR-CORE-002: reversa de un abono desde la pantalla | IT-283 | `I/Caja/ReversaDeAbonoPorCajaPruebas.cs`: `BR_FIN_003_la_pantalla_consulta_los_pagos_del_abono_y_lo_revierte_con_autorizacion_y_el_revertido_ya_no_ofrece_dinero`, `BR_CORE_002_el_abono_de_otra_sucursal_no_se_consulta_ni_se_revierte_desde_esta`; `A/credito/abonos.spec.ts`: «IT-283: la columna de acciones cabe Reimprimir y Revertir (peso 2), así «Revertir» recibe el clic a 1280 px» | El clic a 1280 px se prueba por el peso de la columna, no en navegador |
| Hora local del comprobante (BR-VEN-007) y fechas fuera de él (DEC-218) | IT-278, IT-280, IT-282 | `A/ventas/comprobante.spec.ts`: bloque «Hora del comprobante impreso en la zona del equipo (IT-278, BR-VEN-007)»; `A/credito/estado-cuenta.spec.ts`: «pantalla: el movimiento sale con el día del equipo; las fechas sin hora no se recorren»; `A/ventas/regla-formulario.spec.ts` y `A/terceros/ficha-condiciones.spec.ts`: ««desde D hasta D» manda el día completo del equipo»; `A/inventarios/kardex.spec.ts`: «DEC-218: «desde» y «hasta» el mismo día piden el día completo del equipo, con su último minuto»; `A/ventas/cotizacion-flujo.spec.ts`: «el último día todavía está vigente: se pregunta al servidor» | Impresión en papel sin probar |
| SPEC-FIN-001 §14: saldos iniciales en cartera, abono, reportes (T-SI-4) y 428 de la reversa | IT-263, IT-277, IT-279, IT-281 | `A/credito/consultas-fin.spec.ts`: «IT-263, SPEC-FIN-001 §14.4: un saldo inicial sin venta está en la cartera con su saldo y sin enlace a ninguna venta»; `I/Reportes/ReportesDeCajaYCarteraPruebas.cs`: `AC_REP_001_T_SI_4_la_cartera_suma_los_saldos_iniciales_y_dice_cuanto_de_cada_cliente_es_de_ellos`; `I/Finanzas/SaldosInicialesPruebas.cs`: `R9_el_428_de_la_reversa_liga_la_autorizacion_a_la_accion_al_documento_y_al_importe_vigente` | Repetir la reversa de una carga sin partidas vivas (T2 de IT-281): exige migración, no está en `main` |
| DEC-212, D-12: lectura histórica con el módulo apagado | IT-252, IT-260, IT-261, IT-262, IT-271 | `I/Core/LecturaHistoricaPruebas.cs`: `DEC_212_P2_el_GET_marcado_sigue_pidiendo_su_permiso`, `DEC_212_con_la_marca_cualquier_otro_metodo_sigue_en_403_modulo_deshabilitado`, `DEC_212_BR_SYN_003_el_GET_marcado_sigue_en_403_si_el_tipo_de_PC_no_admite_el_modulo`, `DEC_212_H5_el_arranque_falla_con_la_marca_en_una_escritura`. En `LecturaHistorica<Módulo>Pruebas.cs` de `I/Ventas`, `Caja`, `Crm`, `Finanzas`, `Catalogo`, `Fiscal`, `Terceros`, `Inventarios` y `Compras`: `DEC_212_D_12_con_<MOD>_apagado_las_…_lecturas_responden_…` y `DEC_212_las_rutas_marcadas_de_<MOD>_son_exactamente_las_…_aprobadas` (VEN 9, POS 5, CRM 5, FIN 7, CAT 17, FIS 6, TER 11, INV 15, COM 9) | N-11 (IT-287) está en `main` desde el PR 164 (`a45e0fd3`, `f85f60c9`); la prueba de Caja de esta fila (`DEC_212_D_12_con_POS_apagado…`) se halló en `main`, las demás no se verificaron en IT-295 |
| BR-CORE-008 (CM-1) y FR-INV-014 (N-08, N-10) | IT-247 | `I/Inventarios/ProcesosAbiertosDeInventariosPruebas.cs`: `CM_1_BR_CORE_008_INV_declara_traspasos_conteos_y_reservas_abiertos_y_no_se_deshabilita_hasta_cerrarlos`; `I/Inventarios/ReposicionPruebas.cs`: `FR_INV_014_N_10_el_resurtido_no_incluye_almacenes_inactivos_ni_en_la_lista_ni_en_el_contrato` | — |
| BR-INV-006 (C-03): no desactivar un almacén con negativos pendientes | IT-258 | `I/Inventarios/AlmacenConNegativosPruebas.cs`: `C_03_BR_INV_006_un_almacen_con_negativos_pendientes_no_se_desactiva_y_el_error_dice_cuales_faltan` | — |
| BR-INV-002 y BR-INV-004: prueba de propiedad del libro con rechazo por reservas | IT-272 | `I/Inventarios/PropiedadDelLibroPruebas.cs`: `BR_INV_002_despues_de_operaciones_al_azar_concurrentes_el_saldo_es_la_suma_de_los_movimientos_y_el_costo_cuadra` | Corrección de la prueba; sin cambio de producto |
| BR-COM-002, BR-CORE-004, FR-COM-001: mercancía dañada y último costo (C-02, C-04; DEC-216, DEC-217) | IT-259, IT-271, IT-279 | `I/Compras/DanadosYUltimoCostoPruebas.cs`: `C_02_BR_COM_002_buenas_mas_danadas_no_pasan_de_lo_pendiente_sin_la_autorizacion_del_exceso`, `C_02_BR_CORE_004_las_danadas_acumuladas_de_la_linea_no_pasan_de_lo_comprado_y_pasarse_queda_autorizado_y_en_bitacora`, `BR_COM_002_BR_CORE_004_DEC_217_la_autorizacion_queda_ligada_al_almacen_de_destino_resuelto`, `C_02_dos_recepciones_de_danadas_a_la_vez_no_acumulan_de_mas`, `C_04_FR_COM_001_el_ultimo_costo_es_el_de_la_sucursal_de_la_sesion`; `A/compras/compra-detalle.spec.ts`: «C-02 BR-COM-002: con noVendible el aviso suma las dañadas, aunque solo se capture lo dañado» | — |
| SPEC-COM-001 (CO-6) y AC de IT-056 (RP-1): línea repetida y exportación lista | IT-256 | `I/Compras/AuditoriaDeComprasPruebas.cs`: `SPEC_COM_001_CO_6_una_linea_ya_usada_despues_de_una_buena_revierte_toda_la_recepcion_y_la_devolucion`; `I/Reportes/ReportesExportacionTopesPruebas.cs`: `AC_IT056_8_RP_1_si_falla_la_depuracion_de_las_que_sobran_la_recien_terminada_sigue_lista_y_se_descarga` | — |
| BR-CORE-003 y SPEC-CAT-001 §9: la bitácora oculta el margen mínimo sin permiso (N-09) | IT-248 | `I/Transversales/BitacoraCostosPruebas.cs`: `DEC_212_N_09_SPEC_CAT_001_9_la_bitacora_oculta_el_margen_minimo_a_quien_no_tiene_cat_costo_consultar`, `DEC_212_N_09_SPEC_CAT_001_9_los_registros_anteriores_del_margen_tampoco_se_ven_sin_cat_costo_consultar` | — |
| SPEC-SYN-001: límite de desafíos y de intentos por código, con purga (N-06, N-07) | IT-246 | `I/Sincronizacion/LimitesPorOrigenYCodigoPruebas.cs`: `DEC_212_N06_un_origen_con_cinco_desafios_sin_contestar_recibe_429_durante_15_minutos_y_los_demas_siguen`, `DEC_212_N07_cinco_fallos_con_el_mismo_codigo_desde_origenes_distintos_ponen_en_espera_ese_codigo`, `DEC_212_N07_los_intentos_de_mas_de_30_minutos_se_purgan_y_los_que_aun_sostienen_una_espera_no` | — |
| SPEC-INS-001: respaldo antes de migrar, autoridad limitada, vencimiento, vuelta atrás y borrar todo (N-01, N-03, N-04, IN-6, IN-8; DEC-212, DEC-214) | IT-245, IT-255, IT-270 | `P/probar-linux.sh`: secciones «Instalación nueva sobre una base con datos: respaldo antes de migrar (DEC-212, N-01)», «Autoridad local con nombres limitados y vencimiento (DEC-212, N-03 y N-04)», «IN-6: la vuelta atrás de una actualización fallida conserva antes la base actual y anuncia su ruta», «Borrar todo en una carpeta que no es una instalación (IT-255, IN-8)» y «Volcado fallido al volver atrás (DEC-214)»; `P/probar-autoridad-linux.sh` (comprobaciones «N-03»); `P/probar-windows.ps1`: secciones de N-01, N-03 y N-04, e IN-8 | No se hallaron comprobaciones rotuladas N-02, N-05 ni IN-7. Volcado interrumpido (IT-270) sin prueba, solo revisión del orden (`IT-270-revision-2.md`, ciclo 2: PASA). IT-268 (dato de vigencia en `GET /core/respaldos/estado`) está en `main` desde el PR 164; el aviso dentro de la aplicación no está en `main` |
| BR-FIS-003: volumen de la revisión diaria de devoluciones | IT-286 | `I/Fiscal/VolumenDeRevisionDeNotasPruebas.cs`: `BR_FIS_003_la_revision_diaria_con_volumen_halla_exactamente_las_diferencias_y_se_mide` (solo con `PLATAFORMA_VOLUMEN_REN=1`; no corre en la CI) | La corrida local (1 de 1) es la que reporta la ficha |

**Sin fila de prueba:** IT-249, IT-254, IT-264, IT-266, IT-269, IT-275 e IT-276 son documentos; IT-253 e IT-265 ya constan en «Verificación de la importación de terceros» y IT-274 en «Verificación de SC-026».

**Estado en `main` (revisado en IT-295, solo con evidencia literal):** IT-257 está en `main` desde el PR 165; su prueba es `Automotriz/VersionesPruebas.cs`: `DEC_213_C_01_lo_no_versionado_se_aplica_solo_al_activar_descartar_no_deja_rastro_y_un_campo_vacio_no_borra`. IT-285 está desde el PR 162 (`Caja/ReversaDeAbonoPorCajaPruebas.cs`: `IT_285_la_reversa_de_abono_exige_la_version_del_abono_y_una_vieja_no_revierte`). IT-268 está desde el PR 164 (sección «Vigencia del certificado del servidor» de `Modulos/Core/LEEME.md`); el aviso dentro de la aplicación no está en `main`. IT-290 está desde el PR 166 (`credito/abonos.spec.ts`: «IT-290, C2: la reversa sin confirmar se resuelve desde el aviso»). IT-288 está desde el PR 163 y IT-287 desde el PR 164; esta matriz no les tiene fila propia. IT-291 solo tiene ficha y reserva en `main` (`5575a4f9`). Ninguna de estas filas se marca como probada más allá de lo listado.

## Verificación de IT-292 a IT-356 (2026-12-05)

Contra `origin/main` en `cd0dd43b`. Puesta al día a mano con `git log`, las fichas y búsqueda en el código: **no se compiló ni se corrió ninguna prueba**. El número es el del PR por el que llegó a `main` (varias iteraciones llegaron en tandas). En GitHub, las comprobaciones de los PR 168 a 194, 201 y 203 a 209 que se consultaron constan sin fallas (el 205 con una omitida); no se revisó qué prueba corre cada comprobación. Abreviaturas: `A/`, `N/` y `P/` como en la sección anterior; las rutas sin prefijo son de `src/backend/Pruebas/Integracion/`. Los nombres con `${…}` son pruebas parametrizadas. Integrada no significa aceptada.

| Iteración | PR | Qué | Prueba hallada (una de muestra) |
|---|---|---|---|
| IT-292 | 202 | Archivos de entidad de empresa y moneda en uso, por empresa y sucursal | `Transversales/ArchivosVinculadosPruebas.cs`: `DEC_212_de_una_entidad_de_empresa_salen_los_de_otra_sucursal_y_nunca_los_de_otra_empresa` |
| IT-293 | 185 | Reversas simultáneas de saldos iniciales (`fin/0005`) | `Finanzas/SaldosInicialesPruebas.cs`: `R13_BR_FIN_004_dos_reversas_simultaneas_de_cargas_distintas_con_la_misma_operacion_solo_dejan_una` |
| IT-294 | 172 | «En espera» con cantidad mal escrita; versión del abono | `A/credito/reversa-abono.spec.ts`: «IT-294, SPEC-FIN-001 §5.1: `Abono.version` es obligatoria en el tipo…» |
| IT-296 | 170 | Búsqueda vieja de cliente y arqueo trabado | `A/ventas/dialogos-venta.spec.ts`: «Enter repetido: la respuesta atrasada no elige de la búsqueda anterior» |
| IT-297 | 171 | Doble «Agregar» y compra ya registrada | `A/compras/compra-formulario.spec.ts`: «C1: doble «Agregar» sin la etiqueta en memoria deja una sola línea…» |
| IT-298 | 174 | Compras en el servidor (H1, H5, H7 a H9) | `Compras/CorreccionesYDevolucionesPruebas.cs`: `BR_COM_003_al_corregir_lo_danado_por_debajo_de_lo_devuelto_el_tope_dice_las_cifras_de_lo_danado` |
| IT-299 | 173 | Compras en pantalla (H1 a H4, H6) | `A/compras/correccion-devolucion.spec.ts`: «H4: tras un 409, cancelar y reabrir la corrección parte de la versión vigente» |
| IT-300 | 169 | Instalador y respaldo (H1 a H4) | `P/probar-hallazgos-linux.sh` y `P/probar-hallazgos-windows.ps1` |
| IT-302 | 188 | Importación de catálogo e historial | `Catalogo/ImportacionYHistorialDefectosPruebas.cs`: `H3_BR_CAT_006_un_importe_con_coma_es_error_de_la_fila_y_no_se_aplica` |
| IT-303 | 181 | Compatibilidad: motor obligatorio, sustitutos, ceros | `Automotriz/VersionesPruebas.cs`: `BR_AUT_002_el_paquete_no_deja_aplicaciones_sin_motor_en_partes_cuyo_tipo_guardado_depende_del_motor` |
| IT-304 | 182 | Cierre de traspaso completo y eventos de reserva | `Inventarios/TraspasosPruebas.cs`: `AC_INV_02_Cerrar_traspaso_recibido_completo_sin_motivo_cierra_sin_ajuste` |
| IT-305 | 184 | Recorridos «teclado» y «sin respuesta» | `herramientas/recorrido/{teclado,sin-respuesta}.mjs` (no son parte de la comprobación obligatoria del PR) |
| IT-306 | 168 | Flujos `recorridos` y `volumen` | `.github/workflows/recorridos.yml`, `volumen.yml` |
| IT-308 | 178 | Reportes en pantalla: orden y exportación | `A/reportes/exportacion.spec.ts`: «H-2 (SPEC-REP-001 §6.1 punto 4): el archivo lleva el orden de la pantalla…» |
| IT-309 | 201 | Reportes en servidor: orden, saldo a favor, sin costo | `Reportes/ConjuntoCompletoEnDosSucursalesPruebas.cs`: `AC_REP_001_empresa_cartera_cuenta_una_vez_el_saldo_a_favor_del_cliente_que_debe_en_las_dos_sucursales` |
| IT-310 | 180 | «Sin responsable» solo en tareas abiertas | `Crm/TareasPruebas.cs`: `H7_SPEC_CRM_001_6_1_punto5_sin_responsable_solo_aplica_a_tareas_abiertas_cerrada_es_422` |
| IT-312 | 177 | Inventario en pantalla: autorización de conteo y escáner | `A/inventarios/conteo-detalle.spec.ts`: «A1 (BR-CORE-004): lo desmarcado en una página se conserva y viajan las diferencias de todas» |
| IT-313 | 175 | Cotización dada por guardada y estado de cuenta ajeno | `A/credito/estado-cuenta.spec.ts`: «la respuesta atrasada del cliente anterior no se pinta ni se imprime» |
| IT-315 | 179 | Catálogo y terceros en pantalla | `A/catalogo/selector-concepto.spec.ts`: «B2: la respuesta atrasada de la búsqueda anterior no se aplica» |
| IT-316 | 176 | Guion y flujo de los recorridos | `herramientas/recorrido/`; la última corrida de `recorridos` vista (47524103733, `9fbbbbc8`) falló en «tienda» y «todos» |
| IT-318 | 207 | Historial del tercero con volumen (`crm/0002`) | `Crm/VolumenDeCrmPruebas.cs`; la corrida 47555917736 de `volumen` (a pedido, rama de la tanda H, `adce13d0`) pasó, incluido «crm» |
| IT-319 | 205 | Pendientes de CRM con contraseña pendiente; ficha de parte | `A/cascaron/seguimiento.spec.ts`: «IT-319, BR-CORE-003: con el cambio de contraseña obligatorio no pide los pendientes…» |
| IT-320 | 189 | Aviso de abono sin respuesta en otra pestaña | `A/credito/abono-formulario.spec.ts`: «SPEC-POS-001, IT-320: avisa sin bloquear…» |
| IT-321 | 205 | «Aplicar» tras simulación de fondo | `A/catalogo/importacion.spec.ts`: «IT-321: una simulación de fondo sin errores habilita Aplicar y manda la huella del servidor» |
| IT-322 | 206 | Criterios literales AC-CORE-02, 03 y AC-VEN-08 | Ver la tabla de criterios |
| IT-324 | 199 | Errores sin capturar en inventario en pantalla | `A/inventarios/conteo-detalle.spec.ts`: «IT-324: un fallo inesperado al agregar una lectura no deja el contador en marcha ni detiene la cola» |
| IT-325 | 206 | Texto de «cotización ya creada» | `N/ventas/cotizaciones.mensajes.spec.ts`: «dice que ya existe con otro contenido» |
| IT-326 | 205 | Indicadores de CRM con contraseña pendiente | `A/crm/indicadores.spec.ts`: «IT-326, BR-CORE-003: con el cambio de contraseña obligatorio no pide pendientes ni indicadores…» |
| IT-327 | 206 | Criterios literales AC-CORE-06, AC-COM-01, AC-TER-01 (omitida), AC-SYN-01 | Ver la tabla de criterios |
| IT-328 | 186 | Mostrador: escáner, venta en espera, diálogos | `A/ventas/saldo-favor-dialogo.spec.ts`: «petición colgada: no se cierra sola ni sin aviso, y se puede salir tras confirmar» |
| IT-329 | 205 | Recuperar el cobro de una pestaña cerrada | `N/pos/diario-de-cobro.spec.ts`: «IT-329: cerrada la pestaña dueña, se reclama de inmediato» |
| IT-330 | 199 | Enter, lecturas y diálogos en inventario y compras | `A/compras/compra-formulario.spec.ts`: «Enter en «${campo}» agrega la línea y no registra» |
| IT-331 | 203 | Diálogos de precios y terceros en vuelo | `A/catalogo/cambio-masivo.spec.ts`: «con la aplicación pendiente no cierra por Esc, la X ni «Cancelar»» |
| IT-332 | 183 | La sonda de una operación sin respuesta no lleva la autorización | `A/autorizacion/interceptor.spec.ts`: «IT-332, BR-CORE-004: la sonda de una operación autorizada sin respuesta sale SIN cuerpo…» |
| IT-334 | 207 | Búsqueda por descripción y ciclo de sustitutos | `Automotriz/BusquedaPruebas.cs`: `H4_SPEC_AUT_001_5_1_por_texto_se_busca_en_nombre_y_descripcion_con_las_palabras_en_cualquier_orden`; `Catalogo/ConceptosPruebas.cs`: `H8_SPEC_CAT_001_5_1_dos_ediciones_a_la_vez_no_forman_un_ciclo_de_sustitutos` |
| IT-335 | 203 | Diálogos de CRM, crédito y administración | `A/administracion/usuarios/usuarios.spec.ts`: «IT-335, F3: con el alta en vuelo, Esc y «Cancelar» no cierran sin confirmar…» |
| IT-336, IT-341 | 207 | AC-AUT-04 literal y reanudar la versión incompleta | Ver la tabla de criterios |
| IT-337 | 205 | Una sola pestaña toma la operación abandonada | `N/comun/operacion-con-diario.spec.ts`: «dos pestañas comprueban a la vez: solo una la toma y la consulta…» |
| IT-338 | 207 | Bloqueo sin clave responde 409 reintentable | `Caja/BloqueoSinClavePruebas.cs`: `BR_CORE_006_un_retiro_sin_clave_con_el_turno_retenido_responde_409_reintentable_sin_efectos_y_se_puede_reenviar` |
| IT-339 | 203 | Usuarios y PCs releen la lista | `A/administracion/pcs/pcs.spec.ts`: «IT-339: el registro en vuelo cerrado sin confirmar vuelve a leer la lista» |
| IT-340 | 190 | Releer tras corte, reversa y abono | `A/ventas/turno-actual.spec.ts`: «IT-340 F2 (SPEC-POS-001): tras el corte registrado, Esc cierra sin preguntar por captura y se relee el turno» |
| IT-342 | 204 (rama en 193) | Cotización convertida con una sola lista y forma de precio | `Ventas/CotizacionListaUnicaPruebas.cs`: `BR_CAT_007_al_convertir_la_linea_nueva_usa_la_lista_cotizada_aunque_el_cliente_ya_tenga_otra_desglosada` |
| IT-345 | 205 | Textos de códigos de error | `N/administracion/administracion.errores.spec.ts`: «${codigo}: tiene su texto en español» |
| IT-346 | 203 | Cierre de sesión con cambio masivo sin respuesta | `A/catalogo/cambio-masivo.spec.ts`: «con la aplicación en vuelo, el cierre de sesión pregunta y no cierra solo» |
| IT-347 | 187 | Dueño del envío pendiente y 401 tardío | `N/sesion/sesion.servicio.spec.ts`: «no se repite con la sesión de la persona nueva ni toca su sesión» |
| IT-348 | 191 | Enter no cierra el turno; avisos de caja | `A/ventas/turno-dialogos.spec.ts`: «BR-POS-003: pulsar dos veces «Cerrar turno» abre una sola confirmación y envía una sola vez» |
| IT-349 | 192 | Almacén de regreso acorde al destino | `Ventas/CorreccionesPruebas.cs`: `CP_VEN_08_el_almacen_de_regreso_debe_ser_del_tipo_que_pide_el_destino_tambien_si_el_parametro_apunta_mal` |
| IT-350 | 194 | Devolución en pantalla: almacén y destinos | `A/ventas/devolucion-panel.spec.ts`: «D-2: al pedirlo el servidor se elige el almacén y viaja en el cálculo y en el envío (${resolucion})» |
| IT-351 | 206 | Total anunciado y «Quitar» con deshacer | `A/ventas/carrito.spec.ts`: «vuelve completa, en su posición, y pide un cálculo nuevo» |
| IT-352 | 203 (rama en 200) | Devolución a proveedor sin duplicar | `A/compras/correccion-devolucion.spec.ts`: «CP-1: al reabrir tras una respuesta perdida consulta ese envío antes de dejar enviar…» |
| IT-353 | 204 | Autorización de excedente ligada al cliente (H-48 A) | `Finanzas/CreditoPruebas.cs`: `BR_CORE_004_IT_353_la_autorizacion_aprobada_para_un_cliente_no_se_consume_para_otro` |
| IT-354 | 203 | Prueba inestable de usuarios y grupo «modulos» de la CI | `A/administracion/usuarios/usuarios.spec.ts`; `.github/workflows/backend.yml` |
| IT-355 | 208 | No revertir un abono convertido en saldo a favor (H-45 A; `fin/0006`) | `Finanzas/ReversaTrasDevolucionPruebas.cs`: `BR_FIN_003_no_se_revierte_un_abono_que_una_devolucion_convirtio_entero_o_en_parte_en_saldo_a_favor` |
| IT-356 | 209 | Corte del conteo en la captura de cada línea (H-46, servidor) | `Inventarios/ConteosCortePruebas.cs`: `AC_INV_10_CP_INV_69_70_…`, `CP_INV_71` a `CP_INV_76` |

**Solo documentos, sin fila:** IT-295, IT-301, IT-307, IT-311, IT-314, IT-317, IT-323 e IT-333.

**No integrado al corte (no cuenta como evidencia):** IT-357 (historial de accesos, H-39, y alcance de la bitácora, DEC-220; PR 211 abierto), IT-358 (pantallas de H-46, H-39 y mensaje de H-45; PR 210 abierto), IT-359 (segundo abono sin respuesta, H-03 B; rama local) e IT-343 e IT-344 (en curso). FR-CORE-006 sigue sin historial de accesos en `main`.

**Siguen sin evidencia o a medias:** FR-INV-005 (verificación y recálculo: servidor en IT-371 y pantalla en IT-377, sin integrar a este corte; H-40); AC-TER-01 (prueba omitida; H-28); AC-CORE-08 y AC-TER-02 en su parte de taller (E2); `recorridos` sin corrida en verde posterior a las correcciones; fiscal solo contra simulador. La tabla «Resultado de la verificación» (73 criterios) y la tabla «por clase» no se regeneraron.

## Verificación de IT-473 a IT-495 (IT-499, 2026-12-10)

Contra `origin/main` en `f320023a`. Puesta al día con las fichas, los archivos de cada PR y búsqueda por nombre en las pruebas: **no se compiló ni se corrió ninguna prueba**. FR-REP-009 y FR-REP-011 siguen como «planeado»: SPEC-REP-002 §5.1 y §5.2 están construidas, pero no el consolidado ni el tablero.

| Iteración (PR) | Historia, requisito o regla | Especificación o decisión | Código | Prueba |
|---|---|---|---|---|
| IT-473 (321) | US-REP-003 (FR-REP-004 resto); CP-REP-71 a 73 | SPEC-REP-002 §5.1 | `aplicacion/src/app/reportes/` (`reporte.ts`, `lista-reportes.ts`, `permisos.ts`) | `reportes/pagar.spec.ts` (`CP-REP-71`, `72`, `73`) |
| IT-474 (319) | BR-REP-001, BR-INV-002 (la ficha no cita historia) | SPEC-REP-002 §5.2; SPEC-INV-003 | `Inventarios.Contratos/ConsultasParaReportes.cs`; `Inventarios.Aplicacion/ConsultasInventarioParaReportes.cs` | `Integracion/Inventarios/ConsultasDeTraspasosParaReportesPruebas.cs`: `AC_REP_002_BR_INV_002_…` |
| IT-475 (322) | BR-REP-001 (la ficha no cita historia) | SPEC-REP-002 §5.2 | `Reportes.Aplicacion/ReportesDeTraspasos.cs`; `Reportes.Dominio/ReportesDeTraspasosDefinidos.cs` | `Integracion/Reportes/ReportesDeTraspasosPruebas.cs`: `CP_REP_61_…`, `BR_REP_001_en_transito_…` |
| IT-476 (313) | US-CORE-001 (FR-CORE-002, 003) | SPEC-SYN-002 §15 T6 | `database/migrations/core/0021`; `Core.Dominio/Sucursal.cs`; `Core.Aplicacion/Transversales/ZonaDeLaSucursal.cs` | `Integracion/Core/ZonaPorSucursalPruebas.cs` (`AC_SYN_T6_01` a `07`); `Unitarias/Core/ZonaDeSucursalPruebas.cs`; `Integracion/Core/SincronizacionDeCorePruebas.cs` (`AC_SYN_T6_08_…`) |
| IT-477 (332) | FR-VEN-009, 010 (US-VEN-009, 010); BR-VEN-013 | SPEC-VEN-003 §5 | `aplicacion/src/app/ventas/devoluciones.ts`, `devolucion-detalle.ts` | `ventas/devoluciones.spec.ts`, `devolucion-detalle.spec.ts` (`AC-VEN-08`, `CP-VEN-08`) |
| IT-478 (327) | la ficha no cita historia | SPEC-REP-002 §5.2 | `aplicacion/src/app/reportes/`; `bibliotecas/nucleo/reportes/costos.ts` | `reportes/traspasos.spec.ts` (`CP-REP-61`) |
| IT-480 (316) | US-CORE-001 (FR-CORE-003) | SPEC-SYN-002 §15 T6 | `administracion/sucursales/` (`zona-horaria.ts`, `sucursal-formulario.ts`) | `administracion/sucursales/sucursales.spec.ts` (`AC-SYN-T6-03` a `05`) |
| IT-481 (315) | sin historia | DEC-255; `diseno-interfaz.md` §4 | `bibliotecas/ui/tabla/`, `bibliotecas/ui/tokens/tokens.css`, `cascaron/` | `bibliotecas/ui/tabla/tabla.spec.ts`; `cascaron/logo-empresa.spec.ts`; la revisión visual en navegador quedó pendiente (`IT-481-validacion.md`) |
| IT-482 (320) | BR-CORE-001, 003, 005 (sin historia) | SPEC-SYN-002 §7.2; DEC-256 (7) | `database/migrations/core/0022`; `Core.Aplicacion/CasosDeUsoDeOrganizacion.cs`, `Sincronizacion/AplicadorDeCore.cs` | `Integracion/Core/SincronizacionDeCorePruebas.cs` (`AC_SYN_M4_…`); `Integracion/Core/OrganizacionEmpresaSucursalPruebas.cs` (`AC_SYN_M4_05_…`) |
| IT-483 (333) | BR-REP-001; FR-REP-004 resto (US-REP-003) | SPEC-REP-002 §5.1; DEC-256 (5) | `Reportes.Aplicacion/ReportesDePagar.cs` | `Integracion/Reportes/ReportesDePagarPruebas.cs`: `BR_REP_001_sin_rangos_validos_la_antiguedad_es_422_y_no_inventa_ninguno` |
| IT-485 (317) | sin historia | DEC-255, DEC-256 (2) | `bibliotecas/ui/tabla/ajuste-filas.ts` y pantallas con tabla | `bibliotecas/ui/tabla/ajuste-filas.spec.ts` |
| IT-486 (325) | sin historia | SPEC-INS-001; SPEC-DEMO-001; DEC-257, 258 | `instalador/linux/instalar.sh`, `instalador/windows/instalar.ps1` | `instalador/pruebas/probar-modos-linux.sh`, `probar-modos-windows.ps1` |
| IT-487 (330) | BR-INV-001 (sin historia) | DEC-257 | `instalador/linux/restablecer-limpia.sh`, `instalador/windows/restablecer-limpia.ps1` | `instalador/pruebas/probar-restablecer-linux.sh`, `probar-restablecer-windows.ps1` |
| IT-488 (330) | sin historia | SPEC-DEMO-001; DEC-257 a 259 | `instalador/demo/` (`empaquetar-demo.sh`, `regenerar-demo.sh`) | `instalador/pruebas/probar-modos-paquete-demo-linux.sh`, `probar-modos-paquete-demo-windows.ps1` |
| IT-489 (324) | BR-CORE-002, 003 (sin historia) | DEC-257, 258 (4) | `database/migrations/core/0023`; `Core.Api/RutasDeInstalacion.cs`; `Core.Contratos/MarcaDeInstalacion.cs` | `Integracion/Core/MarcaDeInstalacionPruebas.cs` (`AC_INS_M_…`) |
| IT-490 (329) | sin historia | DEC-257, 258 (5) | `aplicacion/src/app/instalacion/`; `cascaron/` | `instalacion/aviso-instalacion.spec.ts` (`AC-IT-490-01` a `07`) |
| IT-491 (323) | sin historia | DEC-255 | `automotriz/resultados-de-partes.ts`, `busqueda-mostrador.ts`, `navegacion-por-vehiculo.ts` | `automotriz/busqueda-mostrador.spec.ts` (`AC-IT-491-01` a `03`); `navegacion-por-vehiculo.spec.ts` |
| IT-492 (326) | BR-CORE-001, 002 (sin historia) | SPEC-CORE-001 | `Core.Api/RutasDeSesion.cs`; `Core.Aplicacion/ContextoDeSesion.cs` | `Integracion/Core/ContextoDeSesionPruebas.cs` (`AC_492_01` a `06`) |
| IT-493 (331) | sin historia | Contrato de IT-492 | `cascaron/cascaron.ts`; `bibliotecas/nucleo/sesion/` | `cascaron/logo-empresa.spec.ts` (`AC-493-01` a `04`) |
| IT-494 (334) | sin historia (sin ficha) | Lección L40 (commit `25b40bb9`) | — | `instalador/pruebas/probar-respaldo-linux.sh` |
| IT-495 (335) | sin historia (sin ficha) | Solo documentación | `05-data-model/`; `04-architecture/catalogo-api.md` | — |

IT-494 e IT-495 no tienen ficha en `docs/iteraciones/`; sus números sí se usaron (PR 334 y 335). IT-479 e IT-484 no tienen ficha, y no se halló commit, rama ni mención que use esos números.

## Criterios de aceptación de E1: tabla única (IT-323, 2026-12-05)

Los 54 criterios de `criterios-aceptacion.md` fuera de taller (E2; eran 52 hasta que IT-356 agregó AC-INV-10 e IT-371 AC-INV-11). Contra `main` en `35d01c01`: se comprobó que cada prueba citada existe en su archivo; **no se compiló, no se corrió ninguna y no se consultó la integración continua**. Esta tabla vale sobre las secciones anteriores. Rutas bajo `src/backend/Pruebas/Integracion/` salvo `Unitarias/`. IT-333 cotejó después, leyendo las pruebas y sin correrlas, las 18 filas que estaban parciales o solo localizadas (`main` en `46f51e65`, sin cambios en `Pruebas/` desde `35d01c01`; no cuentan las ramas sin integrar de IT-322 e IT-327). AC-AUT-03 y AC-INV-02 se actualizaron con IT-303 e IT-304 ya integradas (`main` en `9fbbbbc8`): se comprobó que sus pruebas existen y no tienen `Skip`; tampoco se corrieron aquí.

- **Cubierto** (48): cotejo de contenido de una sección anterior, de IT-333 o de `docs/hallazgos/2026-12-05-e1-sin-prueba.md`, o escenario y cifras en el nombre. No significa aceptado.
- **Cubierto con simulador** (3): fiscal sin PAC elegido.
- **Cubierto, con defecto abierto** (0): hay prueba, y un hallazgo sin integrar rompe la regla en otro camino.
- **Parcial** (3): parte del criterio sin prueba hallada; la última columna dice qué falta. P2 a P7 remiten al hallazgo citado. Las filas AC-CORE-02, 03 y 06, AC-AUT-04, AC-INV-10, AC-COM-01, AC-VEN-08 y AC-SYN-01 se pusieron al día el 2026-12-05 contra `origin/main` `cd0dd43b`, leyendo la prueba y sin correrla.

| Criterio | Estado | Prueba (archivo: nombre) | Falta u observación |
|---|---|---|---|
| AC-CORE-01 | Cubierto | `Ventas/ConfirmacionDeVentaPruebas.cs`: `Criterio_10_un_documento_de_otra_empresa_o_de_otra_sucursal_responde_404_…` | — |
| AC-CORE-02 | Cubierto | `Ventas/CriteriosLiteralesE1Pruebas.cs`: `AC_CORE_02_una_venta_que_indica_otra_sucursal_se_registra_en_la_de_la_sesion_o_se_rechaza_y_nunca_en_la_otra`; `Core/CanalDePeticionesPruebas.cs`: `BR_CORE_002_la_sucursal_sale_de_la_sesion_y_no_de_lo_que_envia_el_cliente` | IT-322: venta que indica «Norte» desde «Centro»; revisa documento, pago y movimiento |
| AC-CORE-03 | Cubierto | `Ventas/CriteriosLiteralesE1Pruebas.cs`: `AC_CORE_03_supervisor_con_limite_15_autoriza_10_y_la_linea_guarda_solicitante_autorizador_motivo_y_hora` | IT-322: cifras del criterio; comprueba solicitante, autorizador, motivo, fecha y hora |
| AC-CORE-04 | Cubierto | `Transversales/AutorizacionesPruebas.cs`: `AC_IT021_5_nadie_autoriza_lo_que_solicito_salvo_que_el_parametro_…` | — |
| AC-CORE-05 | Cubierto | `Core/BitacoraDelCambioDePrecioPruebas.cs`: `AC_CORE_05_el_cambio_de_precio_deja_usuario_terminal_fecha_entidad_y_valores_anterior_y_nuevo` | — |
| AC-CORE-06 | Cubierto | `Ventas/CriteriosLiteralesE1VolumenPruebas.cs`: `AC_CORE_06_BR_CORE_006_cincuenta_ventas_desde_cinco_terminales_dan_folios_distintos_y_consecutivos` | IT-327: 50 ventas a la vez desde 5 PCs activadas |
| AC-CORE-07 | Cubierto | `Transversales/ModulosPruebas.cs`: `AC_IT021_3_no_se_deshabilita_un_modulo_que_otro_habilitado_requiere_ni_se_habilita_uno_sin_sus_dependencias` | Con `pos` sin `ven`; el ejemplo con taller es E2 |
| AC-CORE-08 | Parcial | `Transversales/ModulosPruebas.cs`: `AC_IT021_3_el_canal_niega_las_rutas_de_un_modulo_deshabilitado_y_conserva_los_datos` | Con `fis`: la ruta da 403 y vuelve al rehabilitar; no comprueba datos de operación previos. Falta (E2, taller): no abrir órdenes nuevas, órdenes anteriores visibles en la ficha del cliente y documentos de venta originados en ellas sin cambio |
| AC-SYN-01 | Cubierto | `Sincronizacion/CriteriosLiteralesE1SincronizacionPruebas.cs`: `AC_SYN_01_BR_SYN_001_un_usuario_valido_en_un_equipo_sin_enrolar_no_puede_iniciar_una_venta` | IT-327: sin documento, folio ni salida; la misma venta desde la PC enrolada sí pasa |
| AC-SYN-02 | Cubierto | `Sincronizacion/ActivacionPruebas.cs`: `AC_SYN_01_un_codigo_vencido_un_codigo_usado_y_uno_inexistente_dan_el_mismo_422`; `Sincronizacion/ActivacionPruebas.cs`: `AC_SYN_01_un_codigo_ya_usado_no_sirve_…` | El nombre dice `AC_SYN_01` |
| AC-SYN-03 | Cubierto | `Sincronizacion/ActivacionSinInternetPruebas.cs`: `AC_SYN_03_sin_internet_el_administrador_genera_el_codigo_y_la_terminal_queda_activa` | — |
| AC-TER-01 | Parcial | `Terceros/TercerosPruebas.cs`: `BR_TER_001_el_identificador_fiscal_repetido_siempre_es_409_con_la_ficha_existente`, `AC_TER_01_un_tercero_con_dos_roles_es_una_sola_ficha`; `Terceros/CriteriosLiteralesE1TercerosPruebas.cs`: `AC_TER_01_BR_TER_001_un_vendedor_que_da_de_alta_como_cliente_a_un_proveedor_ve_la_ficha_y_le_agrega_el_rol_sin_duplicarla` (**omitida**, `Skip`) | La prueba literal existe (IT-327) y está omitida: el rol «Vendedor» recibe 403 al agregar el rol. Decidido DEC-219 H-28 A; sin programar |
| AC-TER-02 | Parcial | `Terceros/UnidadesPruebas.cs`: `AC_TER_02_el_cambio_de_propietario_cierra_una_vigencia_abre_otra_y_el_anterior_deja_de_ver_la_unidad` | Comprueba el cambio, el historial de propietarios y que el anterior ya no la lista. Falta (E2, taller): que el expediente de la unidad muestre las 3 órdenes de servicio |
| AC-CAT-01 | Cubierto | `Ventas/CambioDePrecioSobreLoEmitidoPruebas.cs`: `CP_CAT_01_AC_CAT_01_el_cambio_de_precio_no_altera_la_cotizacion_vigente_ni_la_venta_de_ayer_y_la_venta_nueva_toma_120` | — |
| AC-CAT-02 | Cubierto | `Catalogo/ImportacionDeCienProductosPruebas.cs`: `CP_CAT_02_AC_CAT_02_100_productos_con_2_codigos_repetidos_no_crea_ninguno_y_el_reporte_indica_las_2_filas` | — |
| AC-AUT-01 | Cubierto | `Automotriz/BusquedaPruebas.cs`: `AC_AUT_01_y_BR_AUT_003_el_numero_se_busca_igual_escrito_de_cualquier_forma_y_la_respuesta_trae_sus_claves`; `Unitarias/Automotriz/NormalizadorNumeroParteTests.cs`: `AC_AUT_01_tres_formas_de_escribir_el_mismo_numero_dan_el_mismo_valor` | Busca los tres textos del criterio y los tres devuelven el producto (capturado como «DDNC-9911», normalizado «DDNC9911») |
| AC-AUT-02 | Cubierto | `Automotriz/BusquedaPruebas.cs`: `BR_AUT_001_la_compatibilidad_sale_solo_de_la_tabla_de_aplicaciones_y_nunca_de_la_descripcion` | Con datos de prueba distintos de los del criterio |
| AC-AUT-03 | Cubierto | `Automotriz/BusquedaPruebas.cs`: `BR_AUT_002_un_tipo_que_depende_del_motor_sin_motor_es_422_…`; `Automotriz/VersionesPruebas.cs`: `BR_AUT_002_el_paquete_no_deja_aplicaciones_sin_motor_en_partes_cuyo_tipo_guardado_depende_del_motor` | H1 de `2026-12-05-catalogo.md` (carga de paquete) corregido en IT-303, integrada |
| AC-AUT-04 | Cubierto | `Automotriz/CriteriosLiteralesE1AutomotrizPruebas.cs`: `AC_AUT_04_la_carga_de_la_version_4_cortada_a_la_mitad_deja_la_3_activa_y_completa_y_reimportar_la_4_no_duplica`, `AC_AUT_04_una_version_4_que_queda_incompleta_deja_la_3_activa_y_completa_y_descartada_se_vuelve_a_importar_sin_duplicar`, `AC_AUT_04_reenviar_el_archivo_de_una_version_4_incompleta_la_reanuda_sin_duplicar` | IT-336 e IT-341; la tercera ya no está omitida. El corte se provoca desde la prueba, no matando el proceso |
| AC-INV-01 | Cubierto | `Inventarios/LibroDeMovimientosPruebas.cs`: `BR_INV_001_un_movimiento_no_se_edita_ni_se_borra_…` | — |
| AC-INV-02 | Cubierto | `Inventarios/PropiedadDelLibroConTraspasosPruebas.cs`: `AC_INV_02_despues_de_una_corrida_al_azar_con_traspasos_cada_saldo_es_la_suma_de_sus_movimientos`; `Inventarios/TraspasosPruebas.cs`: `AC_INV_02_Cerrar_traspaso_recibido_completo_sin_motivo_cierra_sin_ajuste` | H-1 de `2026-12-05-inventario.md` (cierre de traspaso) corregido en IT-304, integrada |
| AC-INV-03 | Cubierto | `Inventarios/ReservasYNegativosPruebas.cs`: `BR_INV_004_una_reserva_no_es_una_salida_…` | — |
| AC-INV-04 | Cubierto | `Ventas/ConcurrenciaYAtomicidadDeVentaPruebas.cs`: `Criterio_4_treinta_ventas_a_la_vez_por_la_ultima_pieza_pasa_una_…` | — |
| AC-INV-05 | Cubierto | `Ventas/ConfirmacionSimultaneaDeVentaPruebas.cs`: `BR_VEN_008_diez_documentos_enviados_dos_veces_a_la_vez_…`; `Inventarios/LibroDeMovimientosPruebas.cs`: `BR_INV_009_repetir_la_linea_de_origen_…` | — |
| AC-INV-06 | Cubierto | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `CP_VEN_07_BR_VEN_003_y_BR_INV_006_faltantes_sin_decidir_negativo_con_parametro_y_validaciones_antes_que_las_autorizaciones`; `Inventarios/ReservasYNegativosPruebas.cs`: `BR_INV_006_con_el_parametro_apagado_una_salida_sin_disponible_es_422_y_no_ofrece_autorizacion` | Venta con parámetro apagado: 422 `BR-INV-006` y ninguna autorización creada. Cifras distintas del criterio (disponible 2 y se venden 5, no 0 y 1) |
| AC-INV-07 | Cubierto | `Inventarios/ConteosPruebas.cs`: `BR_INV_005_una_venta_entre_cerrar_y_autorizar_el_conteo_no_se_pierde_porque_el_ajuste_aplica_la_diferencia`, `AC_INV_07_el_conteo_a_ciegas_se_cierra_con_los_movimientos_durante_y_la_autorizacion_de_otra_persona_genera_un_ajuste_con_folio` | Repartido: la primera cuenta 8 contra 10 y al autorizar genera el ajuste de −2; la segunda comprueba folio, referencia al conteo y que quien contó no autoriza (con diferencia +2) |
| AC-INV-08 | Cubierto | `Inventarios/TraspasosPruebas.cs`: `BR_INV_007_el_traspaso_completo_…` | — |
| AC-INV-09 | Cubierto | `Compras/ComprasPruebas.cs`: `AC_COM_01_la_recepcion_entra_al_inventario_con_su_costo_una_sola_vez_y_el_promedio_es_el_de_AC_INV_09`; `Ventas/ConfirmacionDeVentaPruebas.cs`: `BR_VEN_007_cambiar_despues_el_precio_el_nombre_o_el_costo_no_altera_la_venta` | 10 a 100 más 10 a 120 da 110 (cifras del criterio); la venta anterior conserva su costo tras una entrada posterior a otro costo. Además `Compras/CorreccionesYDevolucionesPruebas.cs`: `AC_INV_09_el_costo_promedio_coincide_con_un_calculo_independiente_…` |
| AC-INV-10 | Cubierto | `Inventarios/ConteosCortePruebas.cs`: `AC_INV_10_CP_INV_69_70_los_movimientos_posteriores_a_la_captura_no_entran_en_la_diferencia` | IT-356 (servidor, PR 209). La pantalla (IT-358) está en el PR 210, sin integrar |
| AC-INV-11 | Cubierto | `Inventarios/VerificacionSaldosPruebas.cs`: `AC_INV_11_una_diferencia_de_saldo_se_ve_y_se_reconcilia_sin_tocar_movimientos`; frontend `app/inventarios/verificacion.spec.ts`: pruebas `AC-INV-11` y `CP-INV-89` (servidor simulado) | IT-371 (servidor); IT-377 (pantalla). Sin integrar a este corte |
| AC-COM-01 | Cubierto | `Compras/CriteriosLiteralesE1ComprasPruebas.cs`: `AC_COM_01_BR_COM_002_de_20_se_reciben_12_quedan_8_pendientes_y_recibir_9_mas_requiere_autorizacion` | IT-327: cifras del criterio; el exceso pedido es 1 |
| AC-VEN-01 | Cubierto | `Ventas/EjemplosLiteralesDeVentaPruebas.cs`: `CP_VEN_01_AC_VEN_01_BR_VEN_004_cliente_8_manual_12_…` | — |
| AC-VEN-02 | Cubierto | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `CP_VEN_01_CP_VEN_02_…`; `Unitarias/Ventas/CalculadoraDePreciosPruebas.cs`: `BR_VEN_005_un_descuento_fuera_de_vigencia_…` | — |
| AC-VEN-03 | Cubierto | `Ventas/ConfirmacionDeVentaPruebas.cs`: `CP_VEN_03_…` | — |
| AC-VEN-04 | Cubierto | `Ventas/EjemplosLiteralesDeVentaPruebas.cs`: `CP_VEN_04_AC_VEN_04_BR_VEN_008_venta_de_tres_lineas_…` | El orden del criterio no existe; los dos puntos de falla se prueban por separado |
| AC-VEN-05 | Cubierto | `Caja/CobroPruebas.cs`: `CP_VEN_05_AC_VEN_05_BR_VEN_007_renombrar_el_producto_…` | — |
| AC-VEN-06 | Cubierto | `Ventas/CotizacionDeCuatroLineasPruebas.cs`: `CP_VEN_06_AC_VEN_06_la_venta_tiene_las_4_lineas_…` | — |
| AC-VEN-07 | Cubierto | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`: `CP_VEN_07_BR_VEN_003_y_BR_INV_006_faltantes_sin_decidir_…` | «Traspaso o anticipo» de FR-VEN-006: pendiente de decisión (P7) |
| AC-VEN-08 | Cubierto | `Ventas/CriteriosLiteralesE1Pruebas.cs`: `AC_VEN_08_cancelar_dos_piezas_pagadas_en_efectivo_las_regresa_reembolsa_en_el_turno_actual_y_conserva_el_folio` | IT-322: el escenario completo en un solo caso |
| AC-VEN-09 | Cubierto | `Ventas/EjemplosLiteralesDeVentaPruebas.cs`: `CP_VEN_09_AC_VEN_09_BR_VEN_013_de_4_vendidas_…` | — |
| AC-VEN-10 | Cubierto | `Ventas/CobroDeLineaSurtidaPorOrigenPruebas.cs`: `CP_VEN_10_AC_VEN_10_…` | Origen opaco; módulo de origen real en E2 |
| AC-POS-01 | Cubierto | `Caja/CobroPruebas.cs`: `CP_POS_01_AC_POS_01_BR_POS_001_…` | — |
| AC-POS-02 | Cubierto | `Caja/CajaPruebas.cs`: `CP_POS_02_AC_POS_02_BR_POS_003_con_5000_esperados_y_4950_declarados_…` | — |
| AC-POS-03 | Cubierto | `Caja/CobroPruebas.cs`: `CP_POS_03_AC_POS_04_AC_POS_03_AC_POS_cobro_criterio_4_el_cambio_solo_sale_de_efectivo_y_se_rechaza_forma_inactiva_repetida_o_sin_su_referencia` | Tarjeta sin referencia: 422 `BR-POS-002` en `pagos[0].referencia`; lo rechazado no deja venta ni pago |
| AC-POS-04 | Cubierto | `Caja/CobroPruebas.cs`: `CP_POS_51_AC_POS_04_un_total_de_1814_24_pagado_con_2000_en_efectivo_da_185_76_de_cambio` | — |
| AC-FIN-01 | Cubierto | `Finanzas/CreditoExcedidoPorCajaPruebas.cs`: `CP_FIN_01_AC_FIN_01_BR_FIN_002_la_venta_a_credito_de_1000_se_detiene_…` | Interfaz con servidor simulado |
| AC-FIN-02 | Cubierto | `Finanzas/CreditoEntreSucursalesPruebas.cs`: `CP_FIN_02_AC_FIN_02_BR_FIN_001_…` | — |
| AC-FIN-03 | Cubierto | `Finanzas/AbonosPruebas.cs`: `CP_FIN_03_AC_FIN_03_BR_FIN_003_600_aplicados_…` | — |
| AC-FIS-01 | Cubierto con simulador | `Fiscal/FacturarAQuienLaPidePruebas.cs`: `F15_la_venta_a_publico_en_general_se_factura_a_quien_la_pide_…` | La aserción está comentada `AC-FIS-01` en esa prueba; PAC real |
| AC-FIS-02 | Cubierto con simulador | `Fiscal/ClienteSinDatosFiscalesPruebas.cs`: `AC_FIS_02_la_venta_a_un_cliente_sin_datos_fiscales_se_confirma_y_queda_en_la_factura_global` | PAC real |
| AC-FIS-03 | Cubierto con simulador | `Fiscal/ColaDeTimbradoPruebas.cs`: `CP_FIS_65_sin_red_veinte_facturas_salen_en_orden_al_volver_…` | PAC real |
| AC-CRM-01 | Cubierto | `Crm/TareasPruebas.cs`: `P1_AC_CRM_01_sin_fecha_o_sin_asunto_422_sin_fila_bitacora_ni_evento_y_sin_responsable_queda_quien_la_crea` | Sin fecha compromiso: 422 en `fechaCompromiso`; solo queda la tarea válida |
| AC-CRM-02 | Cubierto | `Crm/SeguimientoPruebas.cs`: `P2_AC_CRM_02_CP_CRM_02_la_cotizacion_que_vence_manana_sin_seguimiento_sale_por_vencer_y_tras_una_interaccion_la_muestra_y_sigue_en_la_lista` | Vence mañana y sin interacción: sale en la vista con `porVencer` verdadero (servidor) |
| AC-CRM-03 | Cubierto | `Crm/TareasPruebas.cs`: `P3_AC_CRM_03_con_solo_ter_y_crm_habilitados_interaccion_y_tarea_se_guardan_y_se_consultan`; `Transversales/PlataformaSinExtensionesPruebas.cs`: `PI_PLA_03_AC_CRM_03_solo_terceros_y_crm_interacciones_y_tareas_funcionan_y_lo_demas_queda_negado` | Sin inventarios, interacción y tarea se guardan y se consultan. En la segunda `cat` sigue encendido porque `ter` lo requiere (DEC-115) |

## Pruebas automatizadas de lo construido (por clase)

Generada de `src/backend/Pruebas/` el 2026-12-03 (`main` en `2d184c6`): 1408 pruebas (`[Fact]` y `[Theory]`) en 187 archivos. La columna «Trazas» son los prefijos de nombre `FR_…`, `BR_…`, `AC_…`, `NFR_…`, `CP_…`, `PS_…` de los métodos de la clase, que son la etiqueta hacia el requisito, la regla o el criterio de aceptación (`AC_ITnnn_n` = criterio n de la ficha `IT-nnn`); las pruebas sin prefijo se nombran por el comportamiento y se ligan por la ficha de su iteración. Las pruebas de la interfaz (`*.spec.ts`) no están en esta tabla.

| Archivo (bajo `Pruebas/`) | Pruebas | Trazas |
|---|---|---|
| `Arquitectura/CuentasPorModuloPruebas.cs` | 10 | AC_IT037_1, AC_IT037_2 |
| `Arquitectura/DeclaracionDeTablasPruebas.cs` | 5 | AC_IT055_1, AC_IT055_2, BR_IT055 |
| `Arquitectura/FoliosDeModulosPruebas.cs` | 6 |  |
| `Arquitectura/FronterasDeModulosPruebas.cs` | 16 | AC_IT037 |
| `Arquitectura/InmutabilidadDeMovimientosPruebas.cs` | 9 | BR_INV_001 |
| `Arquitectura/LicenciasPruebas.cs` | 13 |  |
| `Arquitectura/ModulosDeNegocioPruebas.cs` | 19 | AC_IT037_1, AC_IT037_2, AC_IT037_3, AC_IT037_4 |
| `Arquitectura/PermisosDeclaradosPruebas.cs` | 11 | AC_IT018_8 |
| `Arquitectura/ReglaDelGiroPruebas.cs` | 12 | AC_IT001_8 |
| `Arquitectura/ReglasDeModulosPruebas.cs` | 20 | AC_IT001_7 |
| `Arquitectura/RolesDeOrigenPruebas.cs` | 5 | AC_IT053_2, AC_IT053_3, AC_IT053_4, AC_IT053_5 |
| `Arquitectura/VersionMySqlPruebas.cs` | 3 | AC_IT003_8 |
| `Integracion/Anfitrion/CorrelacionYErroresPruebas.cs` | 5 | AC_IT001_4, AC_IT001_5 |
| `Integracion/Anfitrion/PermisoPorRutaPruebas.cs` | 7 | AC_IT001_6, AC_IT004_3 |
| `Integracion/Anfitrion/RegistroDeAccesoPruebas.cs` | 8 | AC_IT001_4, NFR_OBS_04 |
| `Integracion/Anfitrion/ServidorWebPruebas.cs` | 6 |  |
| `Integracion/Automotriz/AplicacionesPruebas.cs` | 8 | BR_AUT_001, BR_AUT_002, BR_AUT_007, BR_CORE_001 |
| `Integracion/Automotriz/BusquedaPruebas.cs` | 9 | AC_AUT_01, AC_AUT_07, BR_AUT_001, BR_AUT_002, BR_AUT_004 |
| `Integracion/Automotriz/CargaEnSegundoPlanoPruebas.cs` | 6 | AC_AUT_04, BR_AUT_005 |
| `Integracion/Automotriz/ExistenciaEnBusquedaPruebas.cs` | 4 | BR_AUT_006 |
| `Integracion/Automotriz/NavegacionYUnidadPruebas.cs` | 4 | FR_AUT_009, FR_AUT_011 |
| `Integracion/Automotriz/ReferenciasYVinculosPruebas.cs` | 5 | BR_AUT_003, BR_AUT_004, BR_CORE_001, FR_AUT_004 |
| `Integracion/Automotriz/VersionesPruebas.cs` | 13 | AC_AUT_04, BR_AUT_004, BR_AUT_005, BR_AUT_007, BR_CORE_001 |
| `Integracion/Automotriz/VolumenDeBusquedaPruebas.cs` | 1 | NFR_REN_01 |
| `Integracion/Automotriz/VolumenDeCargaEnSegundoPlanoPruebas.cs` | 1 | NFR_AUT |
| `Integracion/Base/CuentaDelArnesPruebas.cs` | 2 | BR_CORE_003 |
| `Integracion/Base/MySqlDesechablePruebas.cs` | 2 |  |
| `Integracion/Caja/AbonoPorCajaPruebas.cs` | 7 | AC_FIN, AC_POS, BR_VEN_008, NFR_INT_02 |
| `Integracion/Caja/CajaPruebas.cs` | 16 | AC_POS_02, BR_CORE_001, BR_POS_001, BR_POS_003, BR_POS_004, BR_POS_005, NFR_INT_02 |
| `Integracion/Caja/CierreDeCajaPruebas.cs` | 6 | AC_POS_DEC149, AC_POS_DEC153 |
| `Integracion/Caja/CobroDeCotizacionPruebas.cs` | 1 | AC_IT051_5 |
| `Integracion/Caja/CobroPruebas.cs` | 13 | AC_POS, NFR_INT_02 |
| `Integracion/Caja/ReembolsosPruebas.cs` | 18 | AC_POS, AC_VEN003 |
| `Integracion/Caja/TanteoYCarrerasDelCortePruebas.cs` | 6 | AC_POS, AC_POS_DEC157 |
| `Integracion/Caja/VolumenDeCorreccionesPruebas.cs` | 1 | NFR_REN |
| `Integracion/Catalogo/AutorizacionesConNombrePruebas.cs` | 10 | AC_IT034_1, AC_IT034_2, AC_IT034_3 |
| `Integracion/Catalogo/ConceptosPruebas.cs` | 20 | BR_CAT_001, BR_CAT_005, BR_CORE_001, FR_CAT_014, FR_CAT_016, NFR_CAT |
| `Integracion/Catalogo/ImportacionYListasPruebas.cs` | 4 | AC_IT028, AC_IT028_5, AC_IT028_6 |
| `Integracion/Catalogo/ImportacionesInterrumpidasPruebas.cs` | 2 | AC_IT034_3 |
| `Integracion/Catalogo/PreciosPruebas.cs` | 11 | AC_CAT_01, AC_CAT_02, BR_CAT_002, CP_CAT |
| `Integracion/Catalogo/PreciosSeguridadPruebas.cs` | 7 | BR_CORE_001, CP_CAT |
| `Integracion/Catalogo/PreciosYEquivalenciasPruebas.cs` | 3 | AC_IT028 |
| `Integracion/Compras/ComprasPruebas.cs` | 11 | AC_COM_01, BR_COM_002, BR_COM_005, BR_CORE_002, BR_CORE_003, CP_COM, FR_COM_001, FR_COM_002 |
| `Integracion/Compras/ComprasVolumenPruebas.cs` | 2 |  |
| `Integracion/Compras/CorreccionesYDevolucionesPruebas.cs` | 12 | AC_COM_04, AC_INV_09, BR_COM, BR_COM_003, BR_COM_005, BR_CORE_002, BR_INV_006, CP_COM (+1) |
| `Integracion/Compras/GerenteAutorizaRecepcionPruebas.cs` | 2 | AC_IT058_1_2, AC_IT058_3 |
| `Integracion/Core/AdministracionDeEmpresasYSucursalesPruebas.cs` | 21 | AC_IT011_3, AC_IT011_6, AC_IT011_6_DEC_075, FR_CORE_001, FR_CORE_002, FR_CORE_003 |
| `Integracion/Core/AdministracionDeRolesPruebas.cs` | 12 | FR_CORE_007, FR_CORE_008 |
| `Integracion/Core/AdministracionDeUsuariosPruebas.cs` | 19 | AC_IT011_11, AC_IT011_7, AC_IT011_7_DEC_080, AC_IT011_7_DEC_091_DEC_076, FR_CORE_004 |
| `Integracion/Core/AdministracionEntreEmpresasPruebas.cs` | 4 |  |
| `Integracion/Core/AislamientoPruebas.cs` | 13 | AC_IT011_5_BR_CORE_001, AC_IT011_5_BR_CORE_001_DEC_091, AC_IT011_5_BR_CORE_002, AC_IT011_5_DEC_091 |
| `Integracion/Core/CanalDePeticionesPruebas.cs` | 27 | AC_IT011_10, AC_IT011_3, AC_IT011_3_PS_01, AC_IT011_3_PS_02, AC_IT011_3_PS_03, AC_IT011_8, BR_CORE_002, PS_06 |
| `Integracion/Core/DispositivoYConfiguracionDeArranquePruebas.cs` | 15 | AC_IT005_9 |
| `Integracion/Core/LimitadorDeRechazosPruebas.cs` | 7 | AC_IT011_9 |
| `Integracion/Core/OrganizacionEmpresaSucursalPruebas.cs` | 28 | AC_IT004_10, AC_IT004_8, AC_IT004_9, BR_CORE_001, BR_CORE_005, FR_CORE_001, FR_CORE_002 |
| `Integracion/Core/PoliticaDeAccesoPruebas.cs` | 33 | AC_IT015_2, AC_IT015_3, AC_IT015_4, AC_IT015_5, AC_IT015_6, AC_IT015_7, AC_IT015_8, AC_IT015_9 |
| `Integracion/Core/RutasDeSesionPruebas.cs` | 9 | AC_IT005_10, AC_IT005_4_AC_IT005_10, AC_IT005_5_PS_03, AC_IT005_8, AC_IT005_8_PS_01_PS_02, AC_IT005_8_PS_07, PS_34 |
| `Integracion/Core/SaludPruebas.cs` | 4 | AC_IT001_2, AC_IT001_3 |
| `Integracion/Core/SegundaBarreraDelCanalPruebas.cs` | 2 | AC_IT011_3 |
| `Integracion/Core/SeguridadDeLaAdministracionPruebas.cs` | 9 | AC_IT015_6 |
| `Integracion/Core/SesionPruebas.cs` | 40 | AC_IT005_3, AC_IT005_3_PS_08, AC_IT005_4, AC_IT005_5, AC_IT005_5_PS_03, AC_IT005_6, AC_IT005_6_CP_CORE_52_PS_05, AC_IT005_7 (+8) |
| `Integracion/Core/TipoDePcEnElCanalDirectoPruebas.cs` | 6 | AC_IT026_1, AC_IT026_2 |
| `Integracion/Core/UltimoAdministradorConcurrentePruebas.cs` | 1 | AC_IT011_11 |
| `Integracion/Core/UsuariosYRolesPruebas.cs` | 17 | AC_IT005_2, BR_CORE_001, FR_CORE_004, FR_CORE_005, FR_CORE_005_P7, FR_CORE_007 |
| `Integracion/Datos/CuentasDeBaseDeDatosPruebas.cs` | 12 | AC_IT055_1, AC_IT055_2, AC_IT055_3, AC_IT055_4, AC_IT055_5 |
| `Integracion/Datos/FormatoDeIdentificadorDelContextoPruebas.cs` | 2 | AC_IT026_5 |
| `Integracion/Datos/IdentificadorEnBasePruebas.cs` | 3 | AC_IT003_5, AC_IT003_6, AC_IT003_7 |
| `Integracion/Datos/ModeloContraEsquemaPruebas.cs` | 12 | AC_IT004_7, AC_IT005_2 |
| `Integracion/Datos/OperacionCompartidaPruebas.cs` | 7 | AC_IT004_4, AC_IT004_5 |
| `Integracion/Datos/ReintentoDeOperacionPruebas.cs` | 7 | CP_IT036_2, CP_IT036_3, CP_IT036_4, CP_IT040_1 |
| `Integracion/Finanzas/AbonosPruebas.cs` | 6 | AC_FIN_01, AC_FIN_03, AC_FIN_07 |
| `Integracion/Finanzas/CandadoDelClientePruebas.cs` | 3 | BR_CORE_004, BR_FIN_004 |
| `Integracion/Finanzas/ConcurrenciaAlAzarPruebas.cs` | 1 | AC_FIN_05 |
| `Integracion/Finanzas/CorreccionesDeCicloUnoPruebas.cs` | 4 | BR_CORE_001, BR_CORE_004, BR_FIN_003, BR_FIN_004 |
| `Integracion/Finanzas/CreditoPruebas.cs` | 6 | AC_FIN_01, AC_FIN_02, AC_FIN_07, AC_FIN_08 |
| `Integracion/Finanzas/OrdenDeBloqueosPruebas.cs` | 2 | BR_FIN_004 |
| `Integracion/Finanzas/ReversaPruebas.cs` | 6 | AC_FIN_04, AC_FIN_06 |
| `Integracion/Finanzas/RutasDeFinanzasPruebas.cs` | 4 | AC_FIN_02, AC_FIN_07, AC_FIN_08 |
| `Integracion/Finanzas/SaldosFavorPruebas.cs` | 2 | FR_FIN_012 |
| `Integracion/Finanzas/TareasDeFinanzasPruebas.cs` | 2 | BR_FIN_002, BR_FIN_004 |
| `Integracion/Inventarios/AjustesPruebas.cs` | 5 | AC_IT034_1, BR_CORE_004, BR_CORE_011, BR_INV_005, BR_INV_006 |
| `Integracion/Inventarios/AperturaPruebas.cs` | 5 | BR_CAT_006, FR_INV_007 |
| `Integracion/Inventarios/ConteosPruebas.cs` | 7 | AC_INV_07, AC_IT034_1, BR_INV_005, FR_INV_009 |
| `Integracion/Inventarios/DisponibleVendiblePruebas.cs` | 1 |  |
| `Integracion/Inventarios/EventosCompletosPruebas.cs` | 6 | CP_IT036_5 |
| `Integracion/Inventarios/LibroDeMovimientosPruebas.cs` | 14 | BR_INV_001, BR_INV_002, BR_INV_006, BR_INV_008, BR_INV_009, BR_INV_011 |
| `Integracion/Inventarios/MigracionesConCuentaDelInstaladorPruebas.cs` | 1 |  |
| `Integracion/Inventarios/PropiedadDelLibroPruebas.cs` | 1 | BR_INV_002 |
| `Integracion/Inventarios/ReintentosYSeriesPruebas.cs` | 3 | BR_CORE_006, BR_INV_002 |
| `Integracion/Inventarios/ReposicionPruebas.cs` | 3 | FR_INV_010, FR_INV_014, FR_INV_015 |
| `Integracion/Inventarios/ReservasYNegativosPruebas.cs` | 9 | AC_IT034_1, BR_INV_004, BR_INV_006, BR_INV_009, BR_INV_010, BR_INV_012 |
| `Integracion/Inventarios/RutasDeInventariosPruebas.cs` | 11 | AC_IT034_1, BR_CAT_006, BR_CORE_001, BR_CORE_003, BR_CORE_004, BR_INV_003, BR_INV_008, FR_INV_001 (+1) |
| `Integracion/Inventarios/TareasPruebas.cs` | 2 | BR_INV_002, BR_INV_012 |
| `Integracion/Inventarios/TraspasosPruebas.cs` | 4 | BR_INV_007 |
| `Integracion/Inventarios/VolumenPruebas.cs` | 1 | NFR_REN_04 |
| `Integracion/Migraciones/ArranqueDeLaBasePruebas.cs` | 11 | AC_IT015_10 |
| `Integracion/Migraciones/EsquemaCorePruebas.cs` | 5 | AC_IT004_7 |
| `Integracion/Migraciones/EsquemaPermisosPruebas.cs` | 8 | AC_IT011_2, AC_IT053_6 |
| `Integracion/Migraciones/EsquemaPoliticaDeAccesoPruebas.cs` | 4 | AC_IT015_6 |
| `Integracion/Migraciones/EsquemaUsuariosPruebas.cs` | 6 | AC_IT005_2 |
| `Integracion/Migraciones/MigracionesPruebas.cs` | 15 | AC_IT001_10, AC_IT001_9, AC_IT004, AC_IT004_6 |
| `Integracion/Reportes/ArchivosGeneradosPruebas.cs` | 1 | AC_IT056_T7 |
| `Integracion/Reportes/ConjuntoCompletoDeCajaCarteraEInventarioPruebas.cs` | 5 | AC_REP_001, AC_REP_001_I10_I11, AC_REP_001_I4_I5_I6_I7, AC_REP_001_I7_I8_I9 |
| `Integracion/Reportes/ConjuntoCompletoEnDosSucursalesPruebas.cs` | 3 | AC_REP_001 |
| `Integracion/Reportes/ConsultasDeInventarioEquivalenciaPruebas.cs` | 1 | AC_REP_001 |
| `Integracion/Reportes/IndicesDeReportesPruebas.cs` | 1 | AC_REP_001 |
| `Integracion/Reportes/ReportesDeAlcancePruebas.cs` | 6 | AC_IT056_1, AC_IT056_3, AC_IT056_6, BR_CORE_001, BR_CORE_002 |
| `Integracion/Reportes/ReportesDeCajaYCarteraPruebas.cs` | 4 | AC_REP_001, AC_REP_001_I4, AC_REP_001_I5, AC_REP_001_I9 |
| `Integracion/Reportes/ReportesDeEmpresaPruebas.cs` | 6 | BR_REP_001 |
| `Integracion/Reportes/ReportesDeInventarioPruebas.cs` | 5 | AC_REP_001, AC_REP_001_I10, AC_REP_001_I11 |
| `Integracion/Reportes/ReportesDeVentasPruebas.cs` | 8 | AC_IT056, AC_IT056_1, AC_IT056_1_BR_REP_001, AC_IT056_1_I1, AC_IT056_1_I3, AC_IT056_2_I2, AC_IT056_3 |
| `Integracion/Reportes/VolumenDeReportesDeInventarioCajaCarteraPruebas.cs` | 1 | NFR_REN_06 |
| `Integracion/Reportes/VolumenDeReportesPruebas.cs` | 1 | NFR_REN_06 |
| `Integracion/Sincronizacion/ActivacionPruebas.cs` | 14 | AC_SYN_01 |
| `Integracion/Sincronizacion/AdministracionDePcPruebas.cs` | 21 | AC_SYN_001_6, BR_CORE_001, BR_SYN |
| `Integracion/Sincronizacion/ArranqueDeProduccionPruebas.cs` | 4 | AC_IT018_9 |
| `Integracion/Sincronizacion/BandejaAlFinalPruebas.cs` | 9 | CP_IT036_1, CP_IT036_2, CP_IT036_3, CP_IT036_4, CP_IT036_5, CP_IT036_6 |
| `Integracion/Sincronizacion/ComandosDelServidorPruebas.cs` | 19 | AC_IT018_7, AC_IT018_7b, AC_IT034_3 |
| `Integracion/Sincronizacion/EsquemaSincronizacionPruebas.cs` | 6 | AC_IT018_2, CP_IT036_2 |
| `Integracion/Sincronizacion/ModulosDeLaPcPruebas.cs` | 2 | AC_IT028_5 |
| `Integracion/Sincronizacion/NombreDePcPruebas.cs` | 3 | AC_IT026_4 |
| `Integracion/Sincronizacion/PosesionYCanalPruebas.cs` | 25 | AC_SYN_01 |
| `Integracion/Sincronizacion/RegistroDePermisosPruebas.cs` | 6 | AC_IT018_8 |
| `Integracion/Sincronizacion/TipoDePcEnElCanalPruebas.cs` | 5 | AC_IT026_1, AC_IT026_1_BR_SYN_003, AC_IT026_2, AC_IT026_3 |
| `Integracion/Terceros/DireccionesPruebas.cs` | 3 | BR_CORE_001, FR_TER, FR_TER_004 |
| `Integracion/Terceros/EventosDeTercerosPruebas.cs` | 2 | CP_IT036_5 |
| `Integracion/Terceros/NombresDeTercerosPruebas.cs` | 1 |  |
| `Integracion/Terceros/TercerosPruebas.cs` | 13 | AC_TER_01, BR_CORE_001, BR_TER_001, BR_TER_005, CP_TER, FR_TER, FR_TER_002, FR_TER_006 |
| `Integracion/Terceros/UnidadesPruebas.cs` | 5 | AC_TER_02, BR_TER_004, CP_TER, FR_TER_011 |
| `Integracion/Transversales/ArchivosDeCatalogoYTercerosPruebas.cs` | 3 | AC_IT028, AC_IT028_4 |
| `Integracion/Transversales/ArchivosYRespaldoPruebas.cs` | 8 | AC_IT021_3 |
| `Integracion/Transversales/AutorizacionesPruebas.cs` | 11 | AC_IT021_1, AC_IT021_5, AC_IT034_4 |
| `Integracion/Transversales/BitacoraPruebas.cs` | 5 | AC_IT021_4, AC_IT021_5 |
| `Integracion/Transversales/CatalogosConSesionPruebas.cs` | 1 | AC_IT051_3 |
| `Integracion/Transversales/DesbloqueoTemporalPruebas.cs` | 1 | AC_IT021_5 |
| `Integracion/Transversales/EsperarAOtraPersonaPruebas.cs` | 7 | AC_IT028_1, AC_IT028_2, AC_IT028_3 |
| `Integracion/Transversales/EsquemaCore002Pruebas.cs` | 3 | AC_IT021_2 |
| `Integracion/Transversales/FoliosEventosEIdempotenciaPruebas.cs` | 12 | AC_IT021_3, AC_IT021_6 |
| `Integracion/Transversales/InstalacionDesdeCeroPruebas.cs` | 1 | AC_IT051_1 |
| `Integracion/Transversales/ModulosPruebas.cs` | 4 | AC_IT021_3 |
| `Integracion/Transversales/ParametrosYCatalogosPruebas.cs` | 6 | AC_IT021_10, AC_IT021_3, AC_IT021_4 |
| `Integracion/Transversales/PrimeraConfiguracionPruebas.cs` | 9 | AC_IT021_2, AC_IT039_1, AC_IT039_2, AC_IT039_4 |
| `Integracion/Transversales/PurgaDeIdempotenciaPruebas.cs` | 2 |  |
| `Integracion/Transversales/RolesDeOrigenPruebas.cs` | 6 | AC_IT053_1, AC_IT053_2, AC_IT053_3, AC_IT053_4, AC_IT053_6, AC_IT053_7 |
| `Integracion/Transversales/SeriesDeFolioPruebas.cs` | 7 | AC_IT039_1, AC_IT039_2 |
| `Integracion/Ventas/AplicarSaldoFavorPruebas.cs` | 2 | AC_VEN003 |
| `Integracion/Ventas/AutorizacionesYReglasDeVentaPruebas.cs` | 8 | BR_VEN_003, BR_VEN_004 |
| `Integracion/Ventas/ConcurrenciaYAtomicidadDeVentaPruebas.cs` | 7 | BR_CORE_006 |
| `Integracion/Ventas/ConfirmacionDeVentaPruebas.cs` | 8 | AC_VEN_01, BR_VEN_007 |
| `Integracion/Ventas/ConfirmacionSimultaneaDeVentaPruebas.cs` | 5 | BR_VEN_008 |
| `Integracion/Ventas/ContratoYVolumenDeVentasPruebas.cs` | 2 | NFR_REN_03 |
| `Integracion/Ventas/CorreccionesConAbonosPruebas.cs` | 4 | AC_VEN003 |
| `Integracion/Ventas/CorreccionesConFinPruebas.cs` | 2 |  |
| `Integracion/Ventas/CorreccionesConcurrentesPruebas.cs` | 4 |  |
| `Integracion/Ventas/CorreccionesPruebas.cs` | 11 | AC_VEN003 |
| `Integracion/Ventas/CotizacionesComplementoPruebas.cs` | 4 | AC_VEN_06, NFR_REN |
| `Integracion/Ventas/CotizacionesPruebas.cs` | 11 | AC_VEN_06, BR_VEN_008 |
| `Integracion/Ventas/EncabezadoDelPdfPruebas.cs` | 1 | AC_IT051_3 |
| `Integracion/Ventas/EtiquetaDeImpuestoPruebas.cs` | 1 | AC_IT052 |
| `Unitarias/Automotriz/LectorDePaqueteTests.cs` | 5 |  |
| `Unitarias/Automotriz/NormalizadorNumeroParteTests.cs` | 7 | AC_AUT_01, BR_AUT_003, FR_AUT_011 |
| `Unitarias/Automotriz/OrdenDeOpcionesTests.cs` | 7 | BR_AUT_004 |
| `Unitarias/Caja/CalculoDelCortePruebas.cs` | 7 | AC_POS_02, BR_POS_003 |
| `Unitarias/Caja/RepartoDePagosPruebas.cs` | 4 |  |
| `Unitarias/Caja/RepartoDeReembolsosPruebas.cs` | 4 | AC_VEN003 |
| `Unitarias/Catalogo/ReglasDePrecioPruebas.cs` | 6 | BR_CAT_002, BR_CAT_007 |
| `Unitarias/Compartido/ConflictosDeRespuestaPruebas.cs` | 2 |  |
| `Unitarias/Compartido/GeneradorIdentificadorPruebas.cs` | 5 |  |
| `Unitarias/Compartido/RelojPruebas.cs` | 2 |  |
| `Unitarias/Compartido/ResultadoPruebas.cs` | 5 |  |
| `Unitarias/Compartido/ZonasHorariasPruebas.cs` | 5 | NFR_COM_02 |
| `Unitarias/Configuracion/CadenaConexionPlataformaPruebas.cs` | 5 | AC_IT003_7 |
| `Unitarias/Core/ContrasenasYTokensPruebas.cs` | 10 | PS_08 |
| `Unitarias/Core/PermisosPruebas.cs` | 11 |  |
| `Unitarias/Core/PoliticaDeAccesoPruebas.cs` | 25 | AC_IT015_2, AC_IT015_4, AC_IT015_8 |
| `Unitarias/Core/ReglasDeAdministracionPruebas.cs` | 15 | FR_CORE_004 |
| `Unitarias/Core/ReglasDeDominioPruebas.cs` | 23 | AC_IT004_8, AC_IT004_9 |
| `Unitarias/Core/UsuarioYSesionPruebas.cs` | 18 | FR_CORE_004, FR_CORE_005, PS_07 |
| `Unitarias/Inventarios/ReglasDeInventarioPruebas.cs` | 10 | BR_INV_004, BR_INV_006, BR_INV_008 |
| `Unitarias/Migraciones/LectorGuionesPruebas.cs` | 7 |  |
| `Unitarias/Modulos/IntegracionesOpcionalesPruebas.cs` | 5 | AC_IT037_4 |
| `Unitarias/Modulos/ValidadorModulosPruebas.cs` | 13 |  |
| `Unitarias/Sincronizacion/ClavePublicaPruebas.cs` | 7 | AC_SYN_01 |
| `Unitarias/Sincronizacion/DispositivoPruebas.cs` | 11 |  |
| `Unitarias/Terceros/NombreParecidoPruebas.cs` | 2 |  |
| `Unitarias/Ventas/CalculadoraDePreciosPruebas.cs` | 13 | BR_CAT_007, BR_VEN_004, BR_VEN_005, BR_VEN_006 |
| `Unitarias/Ventas/CalculoDeDevolucionPruebas.cs` | 8 | BR_VEN_010_El, BR_VEN_010_Lo, BR_VEN_013_Con, BR_VEN_013_Sin, BR_VEN_013_Tres, BR_VEN_013_Una |

## Verificación de los CP del acta de cobertura (IT-992, 2026-12-26)

Fuente: `docs/aceptacion/COBERTURA-CP-2026-12-26.md` (IT-985, PR 796). Rutas bajo `src/backend/Pruebas/Integracion/` salvo indicación. Cada nombre se verificó con `git grep -F` el 2026-12-26 (no se ejecutaron pruebas). Los «Pendientes» no tienen prueba todavía: no cuentan como cubiertos.

| Caso | Prueba que lo ejercita | Cobertura | Lo que falta o no se halló |
|---|---|---|---|
| CP-INV-50 | `Inventarios/RutasDeInventariosPruebas.cs`: `FR_INV_001_los_almacenes_se_crean_se_editan_con_version_y_se_desactivan_sin_existencia` | Cubierto | — |
| CP-INV-53 | `Inventarios/ReposicionPruebas.cs`: `FR_INV_014_el_resurtido_sugiere_maximo_menos_disponible_menos_transito_y_el_evento_avisa_al_cruzar_el_minimo` | Cubierto | — |
| CP-COM-50 | `Compras/CorreccionesYDevolucionesPruebas.cs`: `FR_COM_010_el_historial_de_costo_exige_cat_costo_consultar_se_marca_al_corregir_y_es_de_la_sucursal` | Cubierto | — |
| CP-CORE-50 | `Transversales/PrimeraConfiguracionPruebas.cs`: `AC_IT021_2_la_primera_configuracion_crea_organizacion_empresa_sucursal_y_el_administrador_con_su_temporal_de_48_horas`; `Core/CanalDePeticionesPruebas.cs`: `IT004_menor_3_una_sucursal_suspendida_no_acepta_operaciones_nuevas_en_ninguna_ruta` | Cubierto | — |
| CP-AUT-50 | `Automotriz/BusquedaPruebas.cs`: `BR_AUT_001_la_compatibilidad_sale_solo_de_la_tabla_de_aplicaciones_y_nunca_de_la_descripcion` (aserta «verificar»); `La_ficha_trae_partes_alternos_aplicaciones_alternativas_y_sustituto_vigente_con_la_direccion_de_BR_AUT_004` | Cubierto | — |
| CP-AUT-51 | `Automotriz/BusquedaPruebas.cs`: `BR_AUT_004_la_equivalencia_va_en_los_dos_sentidos_y_la_sustitucion_solo_ofrece_al_sustituto_buscando_la_vieja`; `Automotriz/ReferenciasYVinculosPruebas.cs`: `BR_AUT_003_los_dos_extremos_se_guardan_normalizados_y_se_buscan_escritos_de_cualquier_forma_en_los_dos_sentidos` | Cubierto | — |
| CP-AUT-52 | `Automotriz/ExistenciaEnRedPruebas.cs`: `AC_AUT_ER_3_sin_dato_o_con_cero_en_la_red_dice_que_no_hay_y_la_ficha_cotiza_y_otra_empresa_y_la_propia_sucursal_no_cuentan` | Cubierto | — |
| CP-AUT-53 | `Taller/DocumentoDeTallerConUnidadPruebas.cs`: `IT_750_BR_VEN_007_una_orden_sin_placa_ni_VIN_guarda_solo_identificador_y_descripcion` (solo la copia en el documento) | Pendiente (IT-989) | El alta de la unidad sin placa ni serie en TER/AUT no tiene prueba; `Automotriz/NavegacionYUnidadPruebas.cs`: `FR_AUT_011_el_vehiculo_de_la_unidad_se_crea_se_actualiza_normaliza_serie_y_placa_y_avisa_si_la_serie_no_es_estandar` cubre normalizar la placa, no esa alta |
| CP-TAL-50 | Sin prueba del escenario. Backend: `Automotriz/NavegacionYUnidadPruebas.cs`: `FR_AUT_011_el_vehiculo_de_la_unidad_se_crea_se_actualiza_normaliza_serie_y_placa_y_avisa_si_la_serie_no_es_estandar` y `Terceros/UnidadesPruebas.cs`: `AC_TER_02_el_cambio_de_propietario_cierra_una_vigencia_abre_otra_y_el_anterior_deja_de_ver_la_unidad` prueban la unidad sola | Pendiente (IT-988) | `frontend/aplicacion/src/app/taller/recepcion.spec.ts` no ejerce «Registrar unidad nueva» (`recepcion.ts:205`) ni la selección al volver |
| CP-TAL-52 | Sin prueba: solo el esquema `Taller/EsquemaDeTallerPruebas.cs`: `ck_tal_cita_cancelada` | Pendiente (OC-21, sin decisión) | Sin rutas ni casos de citas en `src`; depende de la respuesta N5 de SPEC-TAL-001 y no hay ficha |
| CP-TAL-55 | `Taller/PresupuestoBorradorPruebas.cs`: `SPEC_TAL_002_hallazgos_del_mecanico_asignado_sin_importes_descartar_y_atender_desde_otra_orden` (cubre el mecánico asignado; el no asignado no tiene aserción propia en el acta); `Taller/ComplementarioYCorreccionPruebas.cs`: `AC_TAL_17_CP_TAL_59_complementario_con_la_orden_en_proceso_no_cambia_el_estado_no_se_surte_antes_y_lo_rechazado_queda_como_recomendacion` | Parcial; pendiente (IT-987) | Ninguna prueba aserta que una recomendación abierta no entra al presupuesto obligatorio |
| CP-TAL-58 | `Taller/AutorizacionClientePruebas.cs`: `CP_TAL_58_rechazo_total_sin_reservas_con_el_cargo_apagado_encendido_y_mal_configurado` | Cubierto | — |
| CP-TAL-60 | `Taller/CierreTecnicoPruebas.cs`: `PI_TAL_08_anticipo_menor_que_el_total_se_aplica_y_el_de_otra_orden_del_cliente_no`; `Taller/CierreTecnicoPruebas.Entrega.cs`: `AC_TAL_20_BR_TAL_015_pagada_con_anticipo_entrega_con_garantias_por_dias_y_uso_y_cambiar_lo_propuesto_pide_permiso` | Cubierto | — |
| CP-TAL-61 | `Taller/AsignacionesPruebas.cs`: `AC4_reasignar_el_mismo_papel_pide_motivo_cierra_la_anterior_y_no_cambia_el_estado`; `AC9_el_mecanico_solo_ve_las_ordenes_donde_tiene_asignacion_vigente_SPEC_TAL_001_prueba_8` | Cubierto | — |
| CP-TAL-67 | `Taller/SustitucionYReservasPruebas.cs`: `SPEC_TAL_003_caso_8_equivalente_y_mas_barata_hereda_libera_la_original_reserva_la_nueva_y_saca_de_la_espera`; `SPEC_TAL_003_caso_8_mas_cara_o_no_equivalente_queda_propuesta_sin_reservar_y_al_autorizarla_la_original_conserva_su_consumo` | Cubierto | — |

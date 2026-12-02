# Matriz de trazabilidad

Fase 5 — 2026-11-29 — Estado: PROPUESTO. Generada a partir de los catálogos de requisitos, las historias, las especificaciones y los criterios; se regenera en cada iteración y antes de cada liberación.

Cadena [D-15 §5.4]: **Requisito → Regla de negocio → Historia → Especificación → Tarea → Código → Prueba**.

Las columnas Tarea y Código están vacías en todo el expediente porque no hay construcción: se llenan desde las fichas de iteración y las etiquetas de las pruebas. La trazabilidad hacia atrás (fuente → capacidad → requisito) está en `02-requirements/matriz-trazabilidad.md`.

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
| FR-CORE-017 | E2 | — | US-CORE-013 | SPEC-CORE-002 | CP-CORE-58 | IT-021 (servidor), IT-020 (cliente) | `Modulos/Core/Core.Aplicacion/Transversales/`, `database/migrations/core/0005`, `database/migrations/syn/0002` |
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
| FR-SYN-004 | E1 | BR-CORE-007 | US-SYN-002 | SPEC-SYN-001 | CP-SYN-01, CP-SYN-50 | | |
| FR-SYN-005 | E1 | — | US-SYN-003 | SPEC-SYN-001 | CP-SYN-51 | | |
| FR-SYN-006 | E1 | BR-SYN-004 | US-SYN-004 | SPEC-SYN-001 | CP-SYN-52 | | |
| FR-SYN-007 | V1 | BR-SYN-004 | US-SYN-010 | — | — | | |
| FR-SYN-008 | V1 | BR-SYN-004 | US-SYN-010 | — | — | | |
| FR-SYN-009 | V1 | BR-SYN-005 | US-SYN-011 | — | — | | |
| FR-SYN-010 | V1 | BR-CORE-009 | US-SYN-012 | — | — | | |
| FR-SYN-011 | V1 | — | US-SYN-012 | — | — | | |
| FR-SYN-012 | V1 | — | US-SYN-013 | — | — | | |
| FR-SYN-013 | V2 | BR-SYN-006 | US-SYN-020 | — | — | | |
| FR-SYN-014 | FUT | — | — | — | — | | |
| FR-SYN-015 | V1 | BR-REP-001 | US-SYN-014 | — | — | | |

## TER

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-TER-001 | E1 | BR-TER-001 | US-TER-001 | SPEC-TER-001 | CP-TER-01 | | |
| FR-TER-002 | E1 | — | US-TER-001 | SPEC-TER-001 | CP-TER-01 | | |
| FR-TER-003 | E1 | — | US-TER-002 | SPEC-TER-001 | CP-TER-50 | | |
| FR-TER-004 | E1 | — | US-TER-002 | SPEC-TER-001 | CP-TER-50 | | |
| FR-TER-005 | E1 | BR-TER-001 | US-TER-001 | SPEC-TER-001 | CP-TER-01 | | |
| FR-TER-006 | E1 | BR-VEN-005 | US-TER-003 | SPEC-TER-001 | CP-TER-51, CP-VEN-02 | | |
| FR-TER-007 | E1 | — | US-TER-003 | SPEC-TER-001 | CP-TER-51, CP-VEN-02 | | |
| FR-TER-008 | E1 | BR-TER-001 | US-TER-001, US-TER-010 | SPEC-TER-001 | CP-TER-01 | | |
| FR-TER-009 | E1 | BR-CRM-004 | US-TER-004, US-TAL-022 | SPEC-TER-001 | CP-TER-52, CP-TAL-72 | | |
| FR-TER-010 | E1 | — | US-CORE-010 | SPEC-TER-001 | CP-CORE-55 | | |
| FR-TER-011 | E1 | BR-TER-002 | US-TER-003 | SPEC-TER-001 | CP-TER-51, CP-VEN-02 | | |
| FR-TER-012 | E1 | BR-TER-004 | US-TER-005, US-TER-006, US-TAL-001 | SPEC-TER-001 | CP-TER-02, CP-TER-53, CP-TAL-50 | | |
| FR-TER-013 | E1 | BR-TER-005 | US-TER-001 | SPEC-TER-001 | CP-TER-01 | | |

## CAT

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-CAT-001 | E1 | BR-CAT-001, BR-CAT-004 | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | | |
| FR-CAT-002 | E1 | — | US-CAT-001, US-CAT-010 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | | |
| FR-CAT-003 | E1 | BR-CAT-001 | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | | |
| FR-CAT-004 | E1 | BR-CAT-005 | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | | |
| FR-CAT-005 | E1 | — | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | | |
| FR-CAT-006 | V1 | — | US-CAT-010 | — | — | | |
| FR-CAT-007 | E1 | BR-CAT-002 | US-CAT-004 | SPEC-CAT-001 | CP-CAT-01 | | |
| FR-CAT-008 | E1 | BR-CAT-006, BR-CAT-007 | US-CAT-004 | SPEC-CAT-001 | CP-CAT-01 | | |
| FR-CAT-009 | E1 | BR-CAT-002 | US-CAT-004 | SPEC-CAT-001 | CP-CAT-01 | | |
| FR-CAT-010 | V2 | BR-CAT-003 | US-CAT-011 | — | — | | |
| FR-CAT-011 | E1 | BR-VEN-006 | US-CAT-005 | SPEC-CAT-001 | CP-VEN-03 | | |
| FR-CAT-012 | V1 | BR-VEN-004 | US-VEN-022 | — | — | | |
| FR-CAT-013 | E1 | BR-CAT-001 | US-CAT-002, US-INV-003 | SPEC-CAT-001 | CP-CAT-02, CP-INV-51 | | |
| FR-CAT-014 | E1 | — | US-CAT-005 | SPEC-CAT-001 | CP-VEN-03 | | |
| FR-CAT-015 | E1 | — | US-CAT-001 | SPEC-CAT-001 | CP-CAT-50, CP-CAT-51 | | |
| FR-CAT-016 | E1 | — | US-CAT-003 | SPEC-CAT-001 | CP-CAT-52 | | |
| FR-CAT-017 | E2 | BR-CAT-005 | US-CAT-006 | SPEC-CAT-001 | CP-CAT-53 | | |

## AUT

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-AUT-001 | E1 | BR-AUT-005 | US-AUT-001 | SPEC-AUT-001 | CP-AUT-04 | | |
| FR-AUT-002 | E1 | BR-AUT-001 | US-AUT-001 | SPEC-AUT-001 | CP-AUT-04 | | |
| FR-AUT-003 | E1 | BR-AUT-005 | US-AUT-001 | SPEC-AUT-001 | CP-AUT-04 | | |
| FR-AUT-004 | E1 | — | US-AUT-002 | SPEC-AUT-001 | CP-AUT-02, CP-AUT-50 | | |
| FR-AUT-005 | E1 | BR-AUT-004 | US-AUT-002 | SPEC-AUT-001 | CP-AUT-02, CP-AUT-50 | | |
| FR-AUT-006 | E1 | BR-AUT-001, BR-AUT-007 | US-AUT-002 | SPEC-AUT-001 | CP-AUT-02, CP-AUT-50 | | |
| FR-AUT-007 | E1 | BR-AUT-003 | US-AUT-003 | SPEC-AUT-001 | CP-AUT-01, CP-AUT-51 | | |
| FR-AUT-008 | E1 | BR-AUT-003, BR-AUT-004 | US-AUT-003 | SPEC-AUT-001 | CP-AUT-01, CP-AUT-51 | | |
| FR-AUT-009 | E1 | BR-AUT-002 | US-AUT-004 | SPEC-AUT-001 | CP-AUT-02, CP-AUT-03 | | |
| FR-AUT-010 | E1 | BR-AUT-006 | US-AUT-005 | SPEC-AUT-001 | CP-AUT-52 | | |
| FR-AUT-011 | E1 | BR-TER-004 | US-TER-005, US-TAL-001 | SPEC-AUT-001 | CP-TER-53, CP-TAL-50 | | |
| FR-AUT-012 | E2 | — | US-AUT-006 | SPEC-AUT-001 | CP-AUT-53 | | |
| FR-AUT-013 | FUT | — | — | — | — | | |
| FR-AUT-014 | FUT | BR-AUT-009 | — | — | — | | |

## INV

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-INV-001 | E1 | — | US-INV-001 | SPEC-INV-001 | CP-INV-50 | | |
| FR-INV-002 | E1 | BR-INV-001, BR-INV-003 | US-INV-002, US-INV-003 | SPEC-INV-001 | CP-INV-01, CP-INV-02, CP-INV-05, CP-INV-51 | | |
| FR-INV-003 | E1 | BR-INV-003 | US-INV-002 | SPEC-INV-001 | CP-INV-01, CP-INV-02, CP-INV-05 | | |
| FR-INV-004 | E1 | BR-INV-002, BR-INV-004 | US-INV-002 | SPEC-INV-001 | CP-INV-01, CP-INV-02, CP-INV-05 | | |
| FR-INV-005 | E1 | BR-INV-002 | US-INV-005 | SPEC-INV-001 | CP-INV-02 | | |
| FR-INV-006 | E1 | BR-INV-004, BR-INV-010 | US-INV-004 | SPEC-INV-001, SPEC-TAL-003 | CP-INV-03, CP-INV-52 | | |
| FR-INV-007 | E1 | BR-INV-012 | US-INV-004 | SPEC-INV-001 | CP-INV-03, CP-INV-52 | | |
| FR-INV-008 | E1 | — | US-INV-010 | SPEC-INV-002 | CP-INV-53 | | |
| FR-INV-009 | E1 | BR-INV-005 | US-INV-007 | SPEC-INV-002 | CP-INV-07 | | |
| FR-INV-010 | E1 | BR-INV-001, BR-INV-005 | US-INV-008 | SPEC-INV-002 | CP-INV-01 | | |
| FR-INV-011 | E1 | — | US-INV-005 | SPEC-INV-001 | CP-INV-02 | | |
| FR-INV-012 | E1 | BR-INV-008 | US-INV-006 | SPEC-INV-001 | CP-INV-09 | | |
| FR-INV-013 | E1 | BR-INV-007 | US-INV-009, US-INV-020 | SPEC-INV-002 | CP-INV-08 | | |
| FR-INV-014 | E1 | BR-INV-006 | US-INV-011 | SPEC-INV-001 | CP-INV-06, CP-INV-54 | | |
| FR-INV-015 | E1 | — | US-INV-010 | SPEC-INV-002 | CP-INV-53 | | |
| FR-INV-016 | V1 | BR-AUT-006 | US-INV-021 | — | — | | |
| FR-INV-017 | E1 | BR-INV-009 | US-INV-002 | SPEC-INV-001 | CP-INV-01, CP-INV-02, CP-INV-05 | | |
| FR-INV-018 | V2 | — | US-INV-030 | — | — | | |
| FR-INV-019 | E2 | BR-INV-003, BR-INV-009 | US-TAL-013 | SPEC-INV-001, SPEC-TAL-003 | CP-TAL-07, CP-TAL-08, CP-TAL-64 | | |
| FR-INV-020 | FUT | — | — | — | — | | |

## COM

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-COM-001 | E1 | — | US-COM-001 | SPEC-COM-001 | CP-COM-50 | | |
| FR-COM-002 | E1 | BR-COM-005, BR-INV-003 | US-COM-002 | SPEC-COM-001 | CP-INV-09, CP-COM-01 | | |
| FR-COM-003 | E1 | BR-COM-002 | US-COM-002 | SPEC-COM-001 | CP-INV-09, CP-COM-01 | | |
| FR-COM-004 | E1 | BR-COM-003 | US-COM-003 | SPEC-COM-001 | CP-COM-51 | | |
| FR-COM-005 | V1 | BR-COM-005 | US-COM-013 | — | — | | |
| FR-COM-006 | V1 | — | US-COM-010 | — | — | | |
| FR-COM-007 | V1 | — | US-COM-011 | — | — | | |
| FR-COM-008 | V1 | BR-COM-004 | US-COM-012 | — | — | | |
| FR-COM-009 | E1 | — | US-INV-010 | SPEC-INV-002 | CP-INV-53 | | |
| FR-COM-010 | E1 | — | US-COM-001 | SPEC-COM-001 | CP-COM-50 | | |
| FR-COM-011 | V1 | BR-COM-001 | US-COM-013 | — | — | | |
| FR-COM-012 | V2 | — | US-COM-020 | — | — | | |
| FR-COM-013 | V1 | BR-INV-004 | US-COM-014 | — | — | | |

## VEN

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-VEN-001 | E1 | BR-VEN-001 | US-VEN-007 | SPEC-VEN-002 | CP-CAT-01, CP-VEN-51 | | |
| FR-VEN-002 | E1 | BR-VEN-002 | US-VEN-008 | SPEC-VEN-002 | CP-VEN-06 | | |
| FR-VEN-003 | E1 | BR-CRM-003 | US-VEN-007 | SPEC-VEN-002 | CP-CAT-01, CP-VEN-51 | | |
| FR-VEN-004 | E1 | BR-VEN-007 | US-VEN-002 | SPEC-VEN-001 | CP-VEN-05, CP-VEN-07 | | |
| FR-VEN-005 | E1 | BR-VEN-008, BR-INV-009 | US-VEN-003 | SPEC-VEN-001 | CP-INV-04, CP-INV-05, CP-VEN-04 | | |
| FR-VEN-006 | E1 | BR-VEN-003 | US-VEN-002 | SPEC-VEN-001 | CP-VEN-05, CP-VEN-07 | | |
| FR-VEN-007 | E1 | BR-VEN-004, BR-VEN-005 | US-VEN-001 | SPEC-VEN-001 | CP-VEN-01, CP-VEN-02 | | |
| FR-VEN-008 | E1 | BR-VEN-005, BR-VEN-006 | US-VEN-004 | SPEC-VEN-001 | CP-CORE-03, CP-VEN-03 | | |
| FR-VEN-009 | E1 | BR-VEN-009 | US-VEN-009 | SPEC-VEN-003 | CP-VEN-08 | | |
| FR-VEN-010 | E1 | BR-VEN-010, BR-VEN-013 | US-VEN-010 | SPEC-VEN-003 | CP-VEN-09, CP-VEN-52 | | |
| FR-VEN-011 | V1 | BR-INV-010 | US-VEN-020 | — | — | | |
| FR-VEN-012 | V1 | BR-INV-010, BR-INV-012 | US-VEN-021 | — | — | | |
| FR-VEN-013 | E2 | BR-VEN-012 | US-VEN-011 | SPEC-VEN-003 | CP-VEN-53 | | |
| FR-VEN-014 | E1 | BR-VEN-011 | US-VEN-012 | SPEC-TAL-004, SPEC-VEN-003 | CP-VEN-10 | | |
| FR-VEN-015 | E1 | BR-TAL-012 | US-VEN-012 | SPEC-TAL-004, SPEC-VEN-003 | CP-VEN-10 | | |
| FR-VEN-016 | E1 | BR-FIN-002 | US-VEN-006 | SPEC-VEN-001 | CP-FIN-01 | | |
| FR-VEN-017 | V2 | BR-VEN-014 | US-VEN-030 | — | — | | |
| FR-VEN-019 | E1 | BR-VEN-004 | US-VEN-001, US-VEN-022 | SPEC-VEN-001 | CP-VEN-01, CP-VEN-02 | | |

## POS

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-POS-001 | E1 | BR-POS-001, BR-POS-005 | US-POS-001 | SPEC-POS-001 | CP-POS-01, CP-POS-50 | | |
| FR-POS-002 | E1 | — | US-VEN-002 | SPEC-VEN-001 | CP-VEN-05, CP-VEN-07 | | |
| FR-POS-003 | E1 | — | US-VEN-005 | SPEC-VEN-001 | CP-VEN-50 | | |
| FR-POS-004 | E1 | BR-POS-002 | US-POS-002 | SPEC-POS-001 | CP-POS-03, CP-POS-51 | | |
| FR-POS-005 | E1 | — | US-POS-003 | SPEC-POS-001 | CP-VEN-05, CP-POS-52 | | |
| FR-POS-006 | E1 | — | US-POS-004 | SPEC-POS-001 | CP-POS-53 | | |
| FR-POS-007 | E1 | BR-POS-003 | US-POS-005 | SPEC-POS-001 | CP-POS-02, CP-POS-54 | | |
| FR-POS-008 | E1 | BR-POS-004 | US-POS-005 | SPEC-POS-001 | CP-POS-02, CP-POS-54 | | |
| FR-POS-009 | E1 | — | US-POS-006 | SPEC-POS-001 | CP-POS-55 | | |
| FR-POS-010 | E1 | — | US-POS-003 | SPEC-POS-001 | CP-VEN-05, CP-POS-52 | | |
| FR-POS-011 | E1 | BR-TAL-010 | US-POS-007, US-FIN-002 | SPEC-POS-001, SPEC-TAL-004 | CP-FIN-03, CP-TAL-10 | | |
| FR-POS-012 | E1 | — | US-POS-002 | SPEC-POS-001 | CP-POS-03, CP-POS-51 | | |
| FR-POS-013 | FUT | — | — | — | — | | |

## FIN

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-FIN-001 | E1 | BR-FIN-001 | US-FIN-001 | SPEC-FIN-001 | CP-FIN-01, CP-FIN-02 | | |
| FR-FIN-002 | E1 | BR-FIN-002 | US-FIN-001 | SPEC-FIN-001 | CP-FIN-01, CP-FIN-02 | | |
| FR-FIN-003 | E1 | BR-FIN-004 | US-FIN-002 | SPEC-FIN-001 | CP-FIN-03 | | |
| FR-FIN-004 | E1 | BR-FIN-003 | US-FIN-002 | SPEC-FIN-001 | CP-FIN-03 | | |
| FR-FIN-005 | E1 | BR-FIN-004 | US-FIN-002, US-FIN-010 | SPEC-FIN-001 | CP-FIN-03 | | |
| FR-FIN-006 | V1 | BR-CRM-002 | US-FIN-010 | — | — | | |
| FR-FIN-007 | V1 | BR-FIN-004 | US-FIN-011 | — | — | | |
| FR-FIN-008 | V1 | BR-FIN-003 | US-FIN-011 | — | — | | |
| FR-FIN-009 | V1 | — | US-FIN-012 | — | — | | |
| FR-FIN-010 | V1 | — | US-FIN-012 | — | — | | |
| FR-FIN-011 | E2 | BR-VEN-012 | US-VEN-011 | SPEC-FIN-001, SPEC-VEN-003 | CP-VEN-53 | | |
| FR-FIN-012 | E1 | BR-FIN-004 | US-VEN-010 | SPEC-FIN-001, SPEC-VEN-003 | CP-VEN-09, CP-VEN-52 | | |

## FIS

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-FIS-001 | E1 | BR-FIS-001 | US-FIS-002 | SPEC-FIS-001 | CP-FIS-01, CP-FIS-51 | | |
| FR-FIS-002 | E1 | BR-FIS-005 | US-FIS-001 | SPEC-FIS-001 | CP-FIS-50 | | |
| FR-FIS-003 | E1 | BR-FIS-002 | US-FIS-002 | SPEC-FIS-001 | CP-FIS-01, CP-FIS-51 | | |
| FR-FIS-004 | E1 | BR-FIS-002 | US-FIS-002 | SPEC-FIS-001 | CP-FIS-01, CP-FIS-51 | | |
| FR-FIS-005 | E1 | BR-FIS-001 | US-FIS-004 | SPEC-FIS-001 | CP-FIS-02, CP-FIS-52 | | |
| FR-FIS-006 | E1 | BR-FIS-003 | US-FIS-005 | SPEC-FIS-001 | CP-FIS-53 | | |
| FR-FIS-007 | E1 | BR-CORE-003 | US-FIS-005 | SPEC-FIS-001 | CP-FIS-53 | | |
| FR-FIS-008 | E1 | BR-FIS-004 | US-FIS-003 | SPEC-FIS-001 | CP-FIS-03 | | |
| FR-FIS-009 | V1 | BR-FIS-002 | US-FIS-010 | — | — | | |
| FR-FIS-010 | V1 | — | US-FIS-011 | — | — | | |
| FR-FIS-011 | E2 | BR-FIS-002 | US-FIS-006 | SPEC-FIS-001 | CP-FIS-01, CP-FIS-54 | | |
| FR-FIS-012 | V2 | — | US-VEN-030 | — | — | | |
| FR-FIS-013 | E1 | BR-CORE-010, BR-FIS-005 | US-FIS-001 | SPEC-FIS-001 | CP-FIS-50 | | |

## CRM

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-CRM-001 | E1 | BR-CRM-002 | US-CRM-001 | SPEC-CRM-001 | CP-CRM-03 | | |
| FR-CRM-002 | E1 | BR-CRM-002 | US-CRM-002 | SPEC-CRM-001 | CP-CRM-01, CP-CRM-50 | | |
| FR-CRM-003 | E1 | — | US-CRM-002 | SPEC-CRM-001 | CP-CRM-01, CP-CRM-50 | | |
| FR-CRM-004 | E1 | BR-CRM-004 | US-TER-004 | SPEC-CRM-001 | CP-TER-52 | | |
| FR-CRM-005 | E1 | BR-CRM-003 | US-CRM-003 | SPEC-CRM-001 | CP-CRM-02 | | |
| FR-CRM-006 | E2 | — | US-CRM-004 | SPEC-CRM-001 | CP-CRM-51 | | |
| FR-CRM-007 | V1 | — | US-CRM-013 | — | — | | |
| FR-CRM-008 | V1 | BR-CRM-001 | US-CRM-010 | — | — | | |
| FR-CRM-009 | V1 | BR-CRM-001 | US-CRM-010 | — | — | | |
| FR-CRM-010 | V1 | BR-CRM-003 | US-CRM-011 | — | — | | |
| FR-CRM-011 | V1 | — | US-CRM-011 | — | — | | |
| FR-CRM-012 | V1 | — | US-CRM-012 | — | — | | |
| FR-CRM-013 | V2 | — | — | — | — | | |
| FR-CRM-014 | E1 | BR-REP-001 | US-CRM-003, US-CRM-012 | SPEC-CRM-001 | CP-CRM-02 | | |

## REP

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-REP-001 | E1 | BR-REP-001 | US-REP-001 | SPEC-REP-001 | CP-REP-50 | | |
| FR-REP-002 | E1 | BR-REP-001 | US-REP-002 | SPEC-REP-001 | CP-REP-51 | | |
| FR-REP-003 | E1 | BR-REP-001 | US-REP-003 | SPEC-REP-001 | CP-REP-52 | | |
| FR-REP-004 | E1 | BR-REP-001 | US-REP-003 | SPEC-REP-001 | CP-REP-52 | | |
| FR-REP-005 | E1 | BR-REP-001 | US-REP-004 | SPEC-REP-001 | CP-REP-53 | | |
| FR-REP-006 | E1 | — | US-REP-001 | SPEC-REP-001 | CP-REP-50 | | |
| FR-REP-007 | E2 | BR-REP-001 | US-REP-005 | SPEC-REP-001 | CP-REP-54 | | |
| FR-REP-008 | V1 | BR-REP-001 | US-CRM-012 | — | — | | |
| FR-REP-009 | V1 | BR-REP-001 | US-REP-010 | — | — | | |
| FR-REP-010 | FUT | — | — | — | — | | |
| FR-REP-011 | V1 | BR-REP-001 | US-REP-010 | — | — | | |
| FR-REP-012 | E1 | BR-REP-001 | US-REP-001 | SPEC-REP-001 | CP-REP-50 | | |

## TAL

| Requisito | Entrega | Reglas | Historias | Especificación | Pruebas | Tarea | Código |
|---|---|---|---|---|---|---|---|
| FR-TAL-001 | E2 | — | US-TAL-024 | SPEC-TAL-001 | CP-TAL-52 | | |
| FR-TAL-002 | V1 | BR-TAL-016 | US-TAL-040 | — | — | | |
| FR-TAL-003 | E2 | — | US-TAL-024 | SPEC-TAL-001 | CP-TAL-52 | | |
| FR-TAL-004 | E2 | BR-TAL-001, BR-TAL-020 | US-TAL-004 | SPEC-TAL-001 | CP-TAL-01, CP-TAL-03 | | |
| FR-TAL-005 | E2 | BR-TAL-020 | US-TAL-003 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51 | | |
| FR-TAL-006 | E2 | — | US-TAL-003, US-TAL-027 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51, CP-TAL-53 | | |
| FR-TAL-007 | E2 | — | US-TAL-003 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51 | | |
| FR-TAL-008 | E2 | — | US-TAL-003 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51 | | |
| FR-TAL-009 | E2 | BR-TAL-004 | US-TAL-003 | SPEC-TAL-001 | CP-TAL-02, CP-TAL-51 | | |
| FR-TAL-010 | E2 | BR-TER-004 | US-TAL-002, US-TAL-022 | SPEC-TAL-001 | CP-TER-02, CP-TAL-22, CP-TAL-72 | | |
| FR-TAL-011 | E2 | BR-TAL-002 | US-TAL-004 | SPEC-TAL-001 | CP-TAL-01, CP-TAL-03 | | |
| FR-TAL-012 | E2 | BR-CORE-003 | US-TAL-004 | SPEC-TAL-001 | CP-TAL-01, CP-TAL-03 | | |
| FR-TAL-013 | E2 | BR-TAL-015 | US-TAL-004, US-TAL-042 | SPEC-TAL-001 | CP-TAL-01, CP-TAL-03 | | |
| FR-TAL-014 | E2 | BR-TAL-017 | US-TAL-026 | SPEC-TAL-001 | CP-TAL-19, CP-TAL-71 | | |
| FR-TAL-015 | E2 | — | US-TAL-005 | SPEC-TAL-002 | CP-TAL-55 | | |
| FR-TAL-016 | E2 | — | US-TAL-005 | SPEC-TAL-002 | CP-TAL-22, CP-TAL-55 | | |
| FR-TAL-017 | V2 | — | US-TAL-048 | — | — | | |
| FR-TAL-018 | E2 | BR-VEN-004, BR-TAL-014 | US-TAL-006, US-TAL-007 | SPEC-TAL-002 | CP-TAL-15, CP-TAL-16, CP-TAL-56, CP-TAL-57 | | |
| FR-TAL-019 | E2 | BR-TAL-004 | US-TAL-006 | SPEC-TAL-002 | CP-TAL-15, CP-TAL-16, CP-TAL-56 | | |
| FR-TAL-020 | E2 | BR-TAL-003, BR-TAL-004 | US-TAL-007, US-TAL-008, US-TAL-009 | SPEC-TAL-002 | CP-TAL-04, CP-TAL-05, CP-TAL-57, CP-TAL-58 | | |
| FR-TAL-021 | V1 | BR-TAL-004 | US-TAL-041 | — | — | | |
| FR-TAL-022 | E2 | BR-TAL-005 | US-TAL-017 | SPEC-TAL-002 | CP-TAL-17, CP-TAL-59 | | |
| FR-TAL-023 | E2 | — | US-TAL-009 | SPEC-TAL-002 | CP-TAL-04, CP-TAL-58 | | |
| FR-TAL-024 | E2 | BR-VEN-012 | US-TAL-030 | SPEC-TAL-004 | CP-TAL-60 | | |
| FR-TAL-025 | E2 | — | US-TAL-010, US-TAL-027 | SPEC-TAL-003 | CP-TAL-53, CP-TAL-61 | | |
| FR-TAL-026 | E2 | — | US-TAL-011, US-TAL-027 | SPEC-TAL-003 | CP-TAL-53, CP-TAL-62 | | |
| FR-TAL-027 | E2 | BR-TAL-016 | US-TAL-010, US-TAL-011 | SPEC-TAL-003 | CP-TAL-61, CP-TAL-62 | | |
| FR-TAL-028 | V1 | BR-TAL-016 | US-TAL-040 | — | — | | |
| FR-TAL-029 | E2 | BR-TAL-014 | US-TAL-006 | SPEC-TAL-002 | CP-TAL-15, CP-TAL-16, CP-TAL-56 | | |
| FR-TAL-037 | E2 | — | US-TAL-016 | SPEC-TAL-003 | CP-TAL-66 | | |
| FR-TAL-038 | E2 | — | US-TAL-016 | SPEC-TAL-003 | CP-TAL-66 | | |
| FR-TAL-030 | E2 | BR-TAL-003 | US-TAL-012 | SPEC-TAL-003 | CP-TAL-06, CP-TAL-63 | | |
| FR-TAL-031 | E2 | BR-TAL-006 | US-TAL-008 | SPEC-TAL-002, SPEC-TAL-003 | CP-TAL-04, CP-TAL-05 | | |
| FR-TAL-032 | E2 | BR-TAL-007, BR-TAL-008 | US-TAL-013, US-TAL-014 | SPEC-TAL-003 | CP-TAL-06, CP-TAL-07, CP-TAL-08, CP-TAL-13, CP-TAL-64 | | |
| FR-TAL-033 | E2 | BR-TAL-009 | US-TAL-015 | SPEC-TAL-003 | CP-TAL-09, CP-TAL-65 | | |
| FR-TAL-034 | E2 | BR-TAL-005 | US-TAL-028 | SPEC-TAL-003 | CP-TAL-67 | | |
| FR-TAL-035 | E2 | — | US-TAL-029 | SPEC-TAL-003 | CP-TAL-68 | | |
| FR-TAL-036 | E2 | BR-TAL-021 | — | — | — | | |
| FR-TAL-039 | E2 | BR-TAL-018 | US-TAL-018, US-TAL-019 | SPEC-TAL-004 | CP-TAL-18, CP-TAL-69, CP-TAL-70 | | |
| FR-TAL-040 | E2 | BR-TAL-011 | US-TAL-020 | SPEC-TAL-004 | CP-TAL-11, CP-TAL-12, CP-TAL-13 | | |
| FR-TAL-041 | E2 | BR-TAL-012, BR-TAL-010, BR-VEN-011 | US-TAL-014, US-TAL-020 | SPEC-TAL-004 | CP-TAL-10, CP-TAL-11, CP-TAL-12, CP-TAL-13 | | |
| FR-TAL-042 | E2 | BR-TAL-013 | US-TAL-021 | SPEC-TAL-004 | CP-TAL-10, CP-TAL-14 | | |
| FR-TAL-043 | E2 | BR-TAL-015 | US-TAL-023 | SPEC-TAL-004 | CP-TAL-20 | | |
| FR-TAL-044 | V1 | BR-TAL-015, BR-TAL-021 | US-TAL-042 | — | — | | |
| FR-TAL-045 | E2 | BR-REP-001 | US-TAL-025 | SPEC-TAL-001 | CP-TAL-21 | | |
| FR-TAL-046 | V1 | — | US-TAL-043 | — | — | | |
| FR-TAL-047 | V1 | — | US-TAL-046 | — | — | | |
| FR-TAL-048 | E2 | — | US-TAL-031 | SPEC-TAL-001 | CP-TAL-54 | | |
| FR-TAL-049 | V1 | — | US-TAL-044 | — | — | | |
| FR-TAL-050 | E2 | BR-REP-001 | US-REP-005, US-TAL-047 | SPEC-REP-001 | CP-REP-54 | | |
| FR-TAL-051 | E2 | — | US-TAL-027 | SPEC-TAL-001 | CP-TAL-53 | | |
| FR-TAL-052 | V1 | — | US-TAL-045 | — | — | | |

## Módulos futuros

FR-FUT-001 a FR-FUT-010 no tienen historia ni especificación: se conservan en el mapa del producto (`02-requirements/requisitos-funcionales-giro.md` §4).

## Resultado de la verificación

| Verificación | Resultado |
|---|---|
| Requisitos funcionales | 259: 191 de E1 y E2, 52 de V1 y V2, 16 futuros |
| Requisitos de E1 y E2 con historia | 190 de 191 |
| Requisitos de E1 y E2 con especificación | 190 de 191 |
| Requisitos de E1 y E2 con al menos un caso de prueba | 190 de 191 |
| Requisitos de V1 y V2 con historia enunciada | 51 de 52 |
| Historias de E1 y E2 con especificación | 116 de 116 |
| Historias de E1 y E2 con criterio de aceptación o caso propio | 116 de 116 |
| Criterios de aceptación enlazados a una historia y a una especificación | 73 de 73 |

### Huecos

- **Requisitos de E1 y E2 sin historia**: FR-TAL-036.
- **Requisitos de E1 y E2 sin especificación**: FR-TAL-036.
- **Requisitos de E1 y E2 sin caso de prueba**: FR-TAL-036.
- **Requisitos de V1 y V2 sin historia enunciada**: FR-CRM-013.

Lectura de los huecos:

- Un requisito sin historia por estar PENDIENTE de una decisión del negocio (por ejemplo FR-TAL-036) es un hueco esperado: no puede tener historia hasta que se decida.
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


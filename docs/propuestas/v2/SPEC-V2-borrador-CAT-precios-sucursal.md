# SPEC-CAT-0xx — Precios por sucursal dentro de la política de la empresa

| | |
|---|---|
| Módulo | CAT (VEN solo consume el contrato `IPrecios`, sin cambiar su forma) |
| Entrega | V2 |
| Estado | **Trasladada** a `EXP/08-specifications/catalogos/SPEC-CAT-002-precios-sucursal.md` (Aprobada, DEC-243; SC-035); este borrador ya no rige. Texto original: **Borrador — no rige nada** (2026-12-06). Número por asignar |
| Depende de | SPEC-CAT-001 (listas y precios, `IPrecios`), SPEC-CORE-002 (autorizaciones, bitácora), SPEC-SYN-002 (dueño del dato) |
| Decisiones | BR-CAT-002, BR-CAT-003 (RN-26), BR-VEN-004 a 007, DEC-052, DEC-116, DEC-209; supuestos: DV2-10 a DV2-13 |

## 1. Objetivo

Que una sucursal tenga un precio distinto al de la empresa para un concepto y una lista, sin salir de los límites que fija la empresa.

## 2. Alcance

Incluye: política de la empresa (límites por lista, y opcional por categoría); precio de sucursal con vigencia; resolución del precio con la sucursal de la sesión; lista de precios de sucursal fuera de política; historial y bitácora.

No incluye: descuentos y promociones (VEN; siguen siendo uno por línea, el mayor); costo por sucursal (ya existe, BR-INV-008); precios por almacén o por caja.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CAT-010 |
| Reglas | BR-CAT-002, 003; BR-VEN-004, 005, 006, 007; BR-CORE-001 a 004 |
| Historias | US-CAT-011 (dividida en 011a y 011b, propuestas) |
| Criterios | AC-V2-01 a 06 (propuestos) |

## 4. Entidades y modelo de datos

| Tabla | Dueño (SPEC-SYN-002 §5) | Columnas propuestas |
|---|---|---|
| `cat_politica_precio_sucursal` | Central (empresa); versión | `lista_precio_id`, `categoria_id` (nula = toda la lista), `variacion_min_pct`, `variacion_max_pct` (sobre el precio de la empresa vigente; DV2-11), `activa`, `vigente_desde` |
| `cat_precio_sucursal` | La sucursal (DV2-10); evento | `concepto_id`, `lista_precio_id`, `importe`, `vigente_desde`, `vigente_hasta`, `estado`, `motivo`, `autorizacion_id`; único abierto por (sucursal, concepto, lista) |

Sin política activa para la lista, no se admite precio de sucursal (no se inventa un rango). Los registros no se editan: se cierra la vigencia y se crea otro (igual que `cat_precio`).

## 5. Contratos

| Operación | Ruta | Permiso |
|---|---|---|
| Política | `GET`, `PUT /cat/politicas-precio-sucursal` | `cat.precio.administrar` con alcance de empresa |
| Precios de sucursal | `GET /cat/precios-sucursal?conceptoId&listaPrecioId&vigenteEn`; `POST`; `POST /{id}/cancelar` | `cat.precio.consultar`; `cat.precio_sucursal.administrar` (nuevo, alcance sucursal) |
| Fuera de política | `GET /cat/precios-sucursal/fuera-de-politica` | `cat.precio_sucursal.administrar` |

- Ningún cuerpo trae `sucursalId`: sale de la sesión (regla dura 4).
- `POST` cuerpo: `{ conceptoId, listaPrecioId, importe, vigenteDesde?, motivo, autorizacionId? }`. Respuesta como `POST /cat/precios` más `{ precioEmpresa, rango: { minimo, maximo } }`.
- Errores: 422 `cat.precio_sucursal.sin_politica`; 422 `cat.precio_sucursal.fuera_de_politica`; los de `cat.precio.*` (negativo, vigencia en el pasado, traslape, sin cambio); 428 `cat.precio.autorizar` si queda bajo el costo de referencia (misma regla de SPEC-CAT-001 §5.1).
- `IPrecios.Resolver(concepto, lista, fecha)` agrega la sucursal de la operación y devuelve `origen: "empresa"|"sucursal"`. VEN guarda `origen` en la copia de lo vendido (BR-VEN-007).
- Evento: `cat.precio_sucursal.cambiado` en la misma transacción.

## 6. Flujos

**Resolución (cada cálculo de línea):** 1) precio de sucursal vigente en la fecha para (sucursal, concepto, lista); 2) si existe y está dentro de la política vigente en ese momento, se usa; 3) si no, el precio de la empresa (SPEC-CAT-001 §6.1). Después VEN aplica el único descuento mayor (BR-VEN-004) y el margen mínimo (BR-VEN-006) sobre el precio resuelto.

**Cambio de política** que deja precios fuera: no se borran ni se editan; dejan de aplicarse (paso 2) y aparecen en la lista «fuera de política» (DV2-12).

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Importe dentro de `[precio empresa × (1 + min%), precio empresa × (1 + max%)]` a la fecha `vigenteDesde` | BR-CAT-003 | 422 |
| Cambio solo para ventas nuevas; cotizaciones vigentes conservan su precio | BR-CAT-002 | — |
| Precio bajo costo de referencia | DEC-116 | 428 |

## 8. Excepciones y recuperación

Repetición con la misma clave: mismo resultado (ADR-011). Dos gerentes al mismo tiempo: único abierto por llave y `version`; 409 `core.version_obsoleta`. Cambia el precio de la empresa: el rango se recalcula al resolver, no se reescribe el precio de sucursal.

## 9. Seguridad

Permiso nuevo de alcance sucursal; política solo con alcance de empresa. Bitácora con valor anterior y nuevo. Sin costo en respuestas para quien no tiene `cat.costo.consultar`.

## 10. Pruebas

Unitarias de la resolución y del rango (límites exactos, sin política, política cambiada). Integración: alta, traslape, cancelación, venta que copia `origen`, cotización vigente que no cambia. Mutaciones en la comparación de rango (dinero, DEC-110). Volumen: resolución con 50 000 conceptos y 5 sucursales en 1 segundo (meta de SPEC-CAT-001).

## 11. Plan técnico

Migración CAT aditiva; dominio y rutas en `Modulos/Catalogo`; ampliación de `IPrecios` (contrato compartido: un solo programador a la vez); copia del `origen` en VEN (archivo de VEN: reserva aparte); pantalla de precios de sucursal. Compleja (dinero).

## 12. Preguntas abiertas

DV2-10 a DV2-13. Técnica T-01: ¿el `origen` cabe en `CopiaDeLoVendido` sin cambiar la versión del evento de VEN? Recomendación: campo opcional nuevo (SPEC-SYN-002 §9.2).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Ortega | — | Pendiente |

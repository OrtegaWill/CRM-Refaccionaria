# SPEC-CAT-002 — Precios por sucursal dentro de la política de la empresa

| | |
|---|---|
| Módulo | CAT (VEN solo consume el contrato `IPrecios`, sin cambiar su forma) |
| Entrega | **V1** (DEC-282; antes V2) |
| Estado | **Aprobada (DEC-243)** el 2026-12-06 por el dueño del producto, con las dudas DV2-10 a DV2-13 resueltas por su recomendación escrita (§12). Los porcentajes de la política quedan «pendiente de dato». Aplicada por SC-035 |
| Depende de | SPEC-CAT-001 (listas y precios, `IPrecios`), SPEC-CORE-002 (autorizaciones, bitácora), SPEC-SYN-002 (dueño del dato) |
| Decisiones | BR-CAT-002, BR-CAT-003 (RN-26), BR-VEN-004 a 007, DEC-052, DEC-116, DEC-209; DEC-243; DV2-10 a DV2-13 (§12) |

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
| Historias | US-CAT-011 (dividida en 011a y 011b; Anexo A) |
| Criterios | AC-V2-01 a 06 (Anexo A) |

## 4. Entidades y modelo de datos

| Tabla | Dueño (SPEC-SYN-002 §5) | Columnas |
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
- **Desde el portal central (DEC-282, DEC-284; SPEC-SYN-003 §6 y §7.3).** `GET`, `PUT /portal/cat/politicas-precio-sucursal?empresaId` (con `version` por registro, 409) y `GET /portal/cat/precios-sucursal?empresaId&sucursalId[&fueraDePolitica]`. La política es borrador de la empresa y llega a las sucursales con la versión publicada, en el mismo bloque que los precios de empresa. El segundo GET es **solo lectura** de lo que el central conoce por eventos, con su fecha: el portal **no escribe** precios de sucursal (DV2-10). Los casos de CAT reciben sobrecargas con un contexto propio de la oficina (empresa y usuario, sin sucursal ni PC en el origen, con `empresaId` en la bitácora); `SesionActual` no cambia. La sección de CAT implementa el contrato opcional de diferencias de versión (SPEC-SYN-002 §8.5), que muestra los cambios de política antes de publicar (`antes`, `despues`, `vigenteDesde`).
- Con enlace activo, la sucursal no escribe la política (409 `syn.dato.lo_administra_el_central`); sí escribe su precio dentro de ella.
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

Migración CAT aditiva; dominio y rutas en `Modulos/Catalogo` (en V1, además, las rutas del portal y las sobrecargas con el contexto de la oficina; el contrato de diferencias y el mapeo en el anfitrión central los reservan las fichas); ampliación de `IPrecios` (contrato compartido: un solo programador a la vez); copia del `origen` en VEN (archivo de VEN: reserva aparte); pantalla de precios de sucursal. Compleja (dinero).

## 12. Preguntas abiertas

Negocio (DEC-243): DV2-10 = A (el precio de sucursal lo pone el gerente de la sucursal, dentro de la política de la empresa; dato de la sucursal); DV2-11 = B (rango en porcentaje sobre el precio de empresa, por lista y opcionalmente por categoría); DV2-12 = A (un precio que queda fuera de política deja de aplicarse y se lista; no se edita ni se borra).

**Pendiente de dato (sin valor inventado):** los porcentajes mínimo y máximo de cada política (DV2-11; DP-26, que conserva además el límite por rol, el cambio de precio sin permiso y el margen mínimo; el descuento por tipo de cliente sale de DP-26 por DEC-285: se configura por cliente, SPEC-VEN-001 §5); qué listas admiten precio de sucursal (DV2-13: sin política capturada, no hay precio de sucursal). Pendientes de Ortega añadidos por DEC-282: si la oficina podrá poner el precio de sucursal (cambiaría DV2-10; por ahora lo pone el gerente, DEC-284) y cómo quiere enterarse de una versión en espera o rechazada (SPEC-SYN-003 N4).

**Enmienda del 2026-12-15 (DEC-282, DEC-284):** entrega V1; política editada y publicada desde el portal central; confirmación en la sucursal cuando la versión cambia muchos precios (SPEC-SYN-002 §8.5).

Técnica T-01 (decide el coordinador): ¿el `origen` cabe en `CopiaDeLoVendido` sin cambiar la versión del evento de VEN? Recomendación: campo opcional nuevo (SPEC-SYN-002 §9.2).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto (Ortega) | 2026-12-06 | Aprobada, DEC-243 punto 9 (recomendaciones escritas de `dudas-negocio.md`; aplicada por SC-035) |
| Coordinador (delegación DEC-265) | 2026-12-15 | Enmienda DEC-282/DEC-284 (por delegación DEC-265) |

## Anexo A. Historias y criterios de aceptación

Traídos de `docs/propuestas/v2/SPEC-V2-borrador-historias.md` (SC-035). Las historias con sufijo o número nuevo se agregan a `07-backlog/historias-usuario.md` por solicitud de cambio del coordinador. Todas **complejas** (DEC-104). Los números de los criterios son **de ejemplo**, no datos del negocio; cada uno se comprueba con una prueba que pasa o falla (L4).

| Id | Historia | FR / BR | Criterios | Depende de | Pts |
|---|---|---|---|---|---|
| US-CAT-011a | Como administrador quiero fijar los límites de precio por sucursal de cada lista | FR-CAT-010; BR-CAT-003 | AC-V2-01 | — | 2 |
| US-CAT-011b | Como gerente quiero poner un precio de mi sucursal dentro de esos límites y que se use en ventas nuevas | FR-CAT-010; BR-CAT-002, 003 | AC-V2-02 a 06 | 011a | 3 |

```gherkin
# AC-V2-01 — BR-CAT-003
Dada la lista L sin política de sucursal
Cuando un gerente registra un precio de sucursal para el concepto A en L
Entonces responde 422 cat.precio_sucursal.sin_politica

# AC-V2-02 — BR-CAT-003
Dada una política para L de -10 % a +5 % y el precio de empresa de A en L de 100.00
Cuando el gerente de la sucursal S1 registra 106.00
Entonces responde 422 cat.precio_sucursal.fuera_de_politica con rango 90.00 a 105.00

# AC-V2-03 — FR-CAT-010
Dado el precio de sucursal 95.00 de A en L para S1
Cuando se calcula una línea de A en L en S1 y otra en S2
Entonces S1 obtiene 95.00 con origen "sucursal" y S2 obtiene 100.00 con origen "empresa"

# AC-V2-04 — BR-CAT-002
Dada una cotización vigente de A a 100.00 en S1
Cuando el gerente registra 95.00 para S1
Entonces la cotización conserva 100.00 y una venta nueva usa 95.00

# AC-V2-05 — BR-VEN-004
Dado el precio de sucursal 95.00 y dos descuentos aplicables de 5 % y 8 %
Cuando se calcula la línea
Entonces se aplica solo 8 % sobre 95.00 y la línea guarda origen "sucursal"

# AC-V2-06 — política cambiada
Dado el precio de sucursal 95.00 y la política cambia a -3 % a +5 %
Cuando se calcula una línea de A en S1
Entonces se usa 100.00 y A aparece en la lista fuera de política
```

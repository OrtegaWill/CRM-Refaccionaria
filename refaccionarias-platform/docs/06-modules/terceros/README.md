# Módulo TER — Terceros

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | General, base |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/ter` |
| Prefijo de permisos | `ter.*` |

## 1. Responsabilidad

Mantener una sola ficha por persona o empresa con la que se tiene relación, y las unidades que se le atienden.

## 2. Alcance

**Incluye:** Tercero con roles; contactos; direcciones; identificación fiscal básica; clasificación; condiciones de cliente y de proveedor; duplicados; vista única; documentos; unidades y su historial de propietarios.

**No incluye:** Crédito (FIN). Datos fiscales específicos del país (FIS). Datos de vehículo (AUT). Interacciones (CRM).

## 3. Requisitos y reglas

- Requisitos funcionales: FR-TER-001 a FR-TER-013 (`02-requirements`).
- Reglas de negocio: BR-TER-001 a BR-TER-005 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`ter_*` (10 tablas en E1 y E2). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Consulta de tercero y de sus condiciones; consulta de unidad; composición de la vista única con las secciones que aportan otros módulos.

## 6. Dependencias

CORE y CAT; CAT solo por contrato, para validar la lista de precios del tercero (DEC-115). Detalle en `04-architecture/arquitectura-modular.md` §4; consecuencias de deshabilitar, en §6.

## 7. Eventos

Publica `ter.tercero.creado|actualizado|fusionado`, `ter.unidad.propietario_cambiado`.

## 8. Configuración

Clasificaciones de cliente; tipos de unidad; criterios de duplicado.

## 9. Pruebas clave

Tercero con dos roles sin duplicar; advertencia de duplicado; inactivar con operaciones; cambio de propietario conservando historial.

## 10. Referencias

`08-specifications/clientes/`.

## 11. Estado de construcción (2026-12-04, `f8b90896`)

Verificado leyendo código, migraciones y fichas; sin compilar ni correr pruebas. No es aceptación del cliente. Detalle de pruebas en `09-testing/matriz-trazabilidad.md`.

- Construido: tercero con roles, contactos, direcciones, clasificación, condiciones de cliente y proveedor, aviso de posible duplicado, bloqueo e inactivación, vista única por secciones, unidades e historial de propietarios (10 tablas en `ter/0001`).
- De los eventos de §7 se hallan en el código `ter.tercero.creado`, `ter.tercero.actualizado` y `ter.unidad.propietario_cambiado`. La fusión de duplicados (`ter.tercero.fusionado`) no tiene código.
- Un tercero con ventas no se elimina, solo se inactiva (CP-TER-51).
- Pendiente: sección de un módulo deshabilitado en solo lectura (CP-TER-52, parcial) y órdenes en el expediente de la unidad (E2). La importación de terceros está propuesta (SPEC-TER-001 §14, IT-176), sin código verificado.

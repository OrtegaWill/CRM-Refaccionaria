# Módulo FIS — Fiscal México

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | Localización |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/fis` |
| Prefijo de permisos | `fis.*` |

## 1. Responsabilidad

Convertir documentos de venta en comprobantes fiscales válidos (CFDI 4.0) sin detener la operación.

## 2. Alcance

**Incluye:** Emisor; datos fiscales del receptor; claves fiscales por concepto; factura individual; factura global; nota de crédito; cancelación; cola de timbrado; bitácora fiscal. E2: factura de orden de servicio. V1: autofacturación, complemento de pago.

**No incluye:** Reglas de venta (VEN). Contabilidad. Otros países: otro módulo de localización.

## 3. Requisitos y reglas

- Requisitos funcionales: FR-FIS-001 a FR-FIS-013 (`02-requirements`).
- Reglas de negocio: BR-FIS-001 a BR-FIS-005 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`fis_*` (8 tablas). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Estado fiscal de un documento de venta.

## 6. Dependencias

CORE, TER, CAT, VEN. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Escucha `ven.devolucion.registrada`, `ven.documento.cancelado`. Publica `fis.comprobante.timbrado|cancelado|rechazado`.

## 8. Configuración

PAC y sus credenciales (secretos); periodicidad de la factura global; series fiscales.

## 9. Pruebas clave

Un documento, una factura; venta sin datos fiscales no se bloquea; cola sin conexión; reintento sin duplicar; nota de crédito por devolución. Pruebas con adaptador simulado y, antes de liberar, en el ambiente de pruebas del PAC.

## 10. Referencias

`08-specifications/administracion/SPEC-FIS-001-facturacion.md`; ADR-013. Bloqueado por DP-15.

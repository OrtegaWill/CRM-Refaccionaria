# Módulo VEN — Ventas

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | General |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/ven` |
| Prefijo de permisos | `ven.*` |

## 1. Responsabilidad

Convertir una solicitud en un documento comercial correcto, con precio, descuento, existencia y cobro bajo control.

## 2. Alcance

**Incluye:** Cotizaciones; cálculo de precio y descuento; documento de venta con confirmación atómica; faltantes; excepciones de precio; cancelación; devolución y cambio; reglas de descuento; anticipos (E2); documentos originados en otros módulos. V1: pedidos y apartados.

**No incluye:** Cobro y caja (POS). Crédito y saldos (FIN). Comprobante fiscal (FIS). No conoce la orden de servicio: solo guarda la referencia de origen.

## 3. Requisitos y reglas

- Requisitos funcionales: FR-VEN-001 a FR-VEN-019 (`02-requirements`).
- Reglas de negocio: BR-VEN-001 a BR-VEN-014 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`ven_*` (10 tablas en E1 y E2). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Calcular precio y descuento para un cliente y unas líneas; crear un documento de venta por cuenta de otro módulo, con líneas surtidas por origen; aplicar anticipos; consulta de documentos de un tercero.

## 6. Dependencias

CORE, TER, CAT. Opcionales: INV, FIN. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Publica `ven.cotizacion.*`, `ven.documento.confirmado|saldo_actualizado|pagado|cancelado`, `ven.devolucion.registrada`, `ven.anticipo.*`.

## 8. Configuración

Vigencia de cotización; plazo de devolución; límites de descuento por rol.

## 9. Pruebas clave

Mayor descuento único; autorización de excepciones; venta atómica ante falla; copia de datos; cotización convertida sin recaptura; devolución limitada; línea surtida por origen sin movimiento.

## 10. Referencias

`08-specifications/ventas/`.

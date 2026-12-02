# Módulo POS — Punto de venta y caja

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | General |
| Primera entrega | E1 |
| Ruta base de la API | `/api/v1/pos` |
| Prefijo de permisos | `pos.*` |

## 1. Responsabilidad

Cobrar rápido y cuadrar el dinero de cada turno.

## 2. Alcance

**Incluye:** Cajas; turnos; captura de mostrador; venta en espera; cobro con varias formas de pago; comprobantes; movimientos de caja; arqueo y corte; reapertura; atajos; periféricos; cobro de documentos de otros orígenes.

**No incluye:** Reglas de precio y documento (VEN). Tesorería (FIN).

## 3. Requisitos y reglas

- Requisitos funcionales: FR-POS-001 a FR-POS-013 (`02-requirements`).
- Reglas de negocio: BR-POS-001 a BR-POS-005 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`pos_*` (6 tablas). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Consultar turno abierto. POS no ofrece servicios que VEN deba llamar: es POS quien llama a VEN.

## 6. Dependencias

CORE, VEN. Opcional: FIN. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Publica `pos.caja.registrada|actualizada`, `pos.turno.abierto|cerrado|reabierto`, `pos.movimiento.registrado`, `pos.arqueo.registrado`, `pos.pago.registrado|devuelto` (cuerpos en SPEC-POS-001 §5.1).

## 8. Configuración

Tolerancia de diferencia de caja; formas de pago habilitadas; formato de comprobante; vendedor y cajero separados.

## 9. Pruebas clave

Sin turno no se cobra; un turno por caja; pago electrónico con referencia; corte con diferencia; reapertura autorizada.

## 10. Referencias

`08-specifications/pos/SPEC-POS-001-turno-cobro-corte.md`.

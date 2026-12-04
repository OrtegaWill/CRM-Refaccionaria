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

`pos_*` (10 tablas en las migraciones `pos/0001` a `0006`): caja, turno, movimiento de caja, corte, corte por forma, intento de corte, pago, venta en espera, abono cobrado y anticipo cobrado. Responsabilidades en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Consultas de cajas, turnos, cortes y cobros para reportes (`IConsultasCaja`). El contrato de turno abierto (`ITurnos`) no existe: se construye cuando tenga consumidor (DEC-194). POS no ofrece servicios que VEN deba llamar: es POS quien llama a VEN.

## 6. Dependencias

CORE, VEN. Opcional: FIN (sin él la caja no cobra ni revierte abonos). Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

Publica `pos.caja.registrada|actualizada`, `pos.turno.abierto|cerrado|reabierto`, `pos.movimiento.registrado`, `pos.arqueo.registrado`, `pos.pago.registrado|devuelto` (cuerpos en SPEC-POS-001 §5.1).

## 8. Configuración

Tolerancia de diferencia de caja; formas de pago habilitadas; formato de comprobante; vendedor y cajero separados.

## 9. Pruebas clave

Sin turno no se cobra; un turno por caja; pago electrónico con referencia; corte con diferencia; reapertura autorizada.

## 10. Referencias

`08-specifications/pos/SPEC-POS-001-turno-cobro-corte.md`.

## 11. Estado de construcción (2026-12-04, `f8b90896`)

Verificado leyendo código, migraciones y fichas; sin compilar ni correr pruebas. No es aceptación del cliente. Detalle de pruebas en `09-testing/matriz-trazabilidad.md`.

- Construido: cajas, turnos, movimientos, arqueo, corte y reapertura; cobro y venta con cobro; venta en espera; comprobantes y reimpresión; reembolsos; cobro y reimpresión de abonos; cobro, devolución y comprobante de anticipos (bandera `anticipos` encendida, IT-171).
- Atajos de la venta: `F2`, `F3`, `F4`, `F8`, `F9`, `Alt+C`, `Alt+G` y `Alt+U` (SPEC-POS-001 §14).
- Parámetro hallado en código: `pos.tolerancia_diferencia`, sin valor sembrado. Lo demás de §8 no se comprobó como parámetro.
- Pendiente: cobro de órdenes de servicio (E2); marca de copia en una segunda devolución (acta C7); impresora, lector y cajón con equipo real (C5).

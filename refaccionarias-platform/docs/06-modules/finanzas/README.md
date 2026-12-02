# Módulo FIN — Finanzas operativas

Ficha de módulo — 2026-11-29 — Estado: PROPUESTO

| | |
|---|---|
| Clase | General |
| Primera entrega | E1 (crédito y abonos); V1 (por pagar, tesorería) |
| Ruta base de la API | `/api/v1/fin` |
| Prefijo de permisos | `fin.*` |

## 1. Responsabilidad

Controlar lo que se debe cobrar, lo que se debe pagar y el dinero, sin ser contabilidad.

## 2. Alcance

**Incluye:** Línea de crédito; bloqueo; documentos por cobrar; abonos; estado de cuenta; saldos a favor; saldo de anticipos. V1: antigüedad, cobranza, documentos por pagar, pagos a proveedores, tesorería, conciliación.

**No incluye:** Contabilidad general, pólizas, nómina: módulos futuros.

## 3. Requisitos y reglas

- Requisitos funcionales: FR-FIN-001 a FR-FIN-012 (`02-requirements`).
- Reglas de negocio: BR-FIN-001 a BR-FIN-004 (`02-requirements/reglas-negocio.md`).

## 4. Entidades

`fin_*` (5 tablas en E1 y E2; 6 más en V1). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Crédito disponible de un cliente; crear documento por cobrar; saldo a favor disponible y su aplicación.

## 6. Dependencias

CORE, TER. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

No escucha eventos de VEN: VEN y POS lo llaman por contrato en su transacción (SPEC-FIN-001 §5.1). Publica `fin.linea_credito.actualizada`, `fin.documento_cobrar.registrado`, `fin.aplicacion.registrada`, `fin.saldo_favor.movido`, `fin.abono.registrado|revertido`, `fin.credito.bloqueado`.

## 8. Configuración

Días de gracia antes de bloquear; margen de crédito sin conexión (V1).

## 9. Pruebas clave

Crédito compartido en la empresa; bloqueo por vencido; abono aplicado sin exceder saldo; saldos derivados.

## 10. Referencias

`08-specifications/administracion/SPEC-FIN-001-credito-abonos.md`.

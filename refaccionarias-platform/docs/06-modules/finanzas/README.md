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

`fin_*` (8 tablas en las migraciones `fin/0001` y `0002`: línea de crédito, documento por cobrar, saldo a favor y su aplicación, abono y su aplicación, verificación y candado de cliente; lo de V1 no está). Lista y responsabilidad de cada una en `05-data-model/catalogo-tablas.md`.

## 5. Servicios que ofrece a otros módulos

Crédito disponible de un cliente; crear documento por cobrar; saldo a favor disponible y su aplicación; abonos; consultas de cartera (`ICredito`, `ISaldosFavor`, `IAbonos`, `IConsultasCartera`).

## 6. Dependencias

CORE, TER. El saldo de anticipos lo lleva VEN (`ven_anticipo`, SPEC-VEN-003 §5.1), no FIN. Detalle y consecuencias de deshabilitar en `04-architecture/arquitectura-modular.md` §4.

## 7. Eventos

No escucha eventos de VEN: VEN y POS lo llaman por contrato en su transacción (SPEC-FIN-001 §5.1). Publica `fin.linea_credito.actualizada`, `fin.documento_cobrar.registrado`, `fin.aplicacion.registrada`, `fin.saldo_favor.movido`, `fin.abono.registrado|revertido`, `fin.credito.bloqueado`.

## 8. Configuración

Días de gracia antes de bloquear; margen de crédito sin conexión (V1).

## 9. Pruebas clave

Crédito compartido en la empresa; bloqueo por vencido; abono aplicado sin exceder saldo; saldos derivados.

## 10. Referencias

`08-specifications/administracion/SPEC-FIN-001-credito-abonos.md`.

## 11. Estado de construcción (2026-12-04, `f8b90896`)

Verificado leyendo código, migraciones y fichas; sin compilar ni correr pruebas. No es aceptación del cliente. Detalle de pruebas en `09-testing/matriz-trazabilidad.md`.

- Construido (E1): línea de crédito compartida en la empresa, documentos por cobrar, bloqueo por vencido, abonos y su reversa autorizada, estado de cuenta y saldos a favor; el cobro del abono entra por Caja.
- Parámetro hallado en código: `fin.dias_gracia`.
- Casos CP-FIN-01 a 03: hay pruebas que los ejercitan sin llevar su identificador.
- Pendiente: V1 (antigüedad, cobranza, por pagar, tesorería, conciliación). La carga de saldos iniciales de cartera está propuesta (SPEC-FIN-001 §14, IT-175), sin código verificado.

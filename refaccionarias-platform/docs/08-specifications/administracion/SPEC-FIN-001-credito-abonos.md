# SPEC-FIN-001 — Crédito a clientes, documentos por cobrar, abonos y saldos a favor

| | |
|---|---|
| Módulo | FIN |
| Entrega | E1 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TER-001, SPEC-POS-001 |
| Decisiones | Supuesto DEC-046; DEC-011 |

## 1. Objetivo

Vender a crédito con límite y cobrar lo vendido, con saldos que siempre se derivan de sus movimientos.

## 2. Alcance

Incluye: Línea de crédito por cliente; validación y bloqueo; documento por cobrar por venta a crédito; abonos y su aplicación; estado de cuenta; saldos a favor por devolución; saldo de anticipos (consulta).

No incluye: Antigüedad de saldos, gestión de cobranza, cuentas por pagar, tesorería y conciliación (V1); intereses moratorios (no están en las fuentes).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-FIN-001 a 005, 011, 012 |
| Reglas | BR-FIN-001 a 004 |
| Historias | US-FIN-001, 002 |
| Casos de uso | UC-FIN-01, 02 |
| Criterios de aceptación | AC-FIN-01, 02, 03 |

## 4. Entidades y modelo de datos

`fin_linea_credito` (`tercero_id`, `limite`, `dias_plazo`, `estado`), `fin_documento_cobrar` (`tercero_id`, `documento_venta_id`, `importe`, `saldo`, `vence`), `fin_abono`, `fin_abono_aplicacion`, `fin_saldo_favor` (`tercero_id`, `origen_tipo`, `origen_id`, `importe`, `saldo`). Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Crédito | `GET`, `PUT /fin/creditos/{terceroId}` | `fin.credito.administrar` |
| Por cobrar | `GET /fin/por-cobrar?terceroId=`; `GET /fin/por-cobrar/estado-cuenta/{terceroId}` | `fin.credito.administrar` o `fin.abono.registrar` |
| Abonos | `POST`, `GET /fin/abonos` | `fin.abono.registrar` |
| Saldos a favor | `GET /fin/saldos-favor?terceroId=` | `fin.abono.registrar` |

## 6. Flujos

1. Crédito disponible = límite − suma de saldos de documentos por cobrar de la empresa.
2. Bloqueo: hay bloqueo si el disponible no alcanza o si existe algún documento vencido más los días de gracia; la venta puede seguir con autorización (`fin.credito.autorizar_excedente`).
3. Venta a crédito: dentro de la transacción de la venta se crea el documento por cobrar con vencimiento = fecha + días de plazo.
4. Abono: se cobra en caja (pago en el turno) y se aplica a uno o varios documentos; por defecto, del más antiguo al más reciente; el excedente queda como saldo a favor.
5. Devolución de una venta a crédito: reduce el saldo del documento antes de generar saldo a favor.

## 7. Validaciones

- Límite y plazo no negativos.
- Aplicación no mayor al saldo del documento ni al importe del abono.
- Un documento por cobrar por documento de venta.
- El saldo nunca se edita: se recalcula de sus aplicaciones.

## 8. Excepciones y recuperación

- Con una sola sucursal el crédito compartido es trivial; con varias (V1) aplica la regla de saldo desactualizado de `04-architecture/arquitectura-sincronizacion.md` §7.
- Abono registrado por error: abono de reversa con autorización.
- Cliente con crédito cancelado y saldo pendiente: no compra a crédito; puede abonar.

## 9. Seguridad

Asignar crédito y autorizar excedentes son permisos separados de vender. Cambios de límite en bitácora.

## 10. Pruebas

Unitarias: disponible; bloqueo por vencido; aplicación por antigüedad. Integración: venta a crédito crea documento; excedente con y sin autorización; abono aplicado a varios; saldo a favor aplicado a una venta nueva; con FIN deshabilitado, ventas solo de contado. Aceptación: AC-FIN-01, 02, 03.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `LineaCredito`, `DocumentoPorCobrar`, `Abono`, `AplicacionAbono`, `SaldoFavor` |
| Contratos | `Finanzas.Contratos.ICredito`, `ISaldosFavor`; implementa `ISeccionHistorialTercero` |
| Casos de uso | `AsignarCredito`, `ConsultarCreditoDisponible`, `CrearDocumentoPorCobrar`, `RegistrarAbono`, `GenerarEstadoDeCuenta`, `RegistrarSaldoFavor`, `AplicarSaldoFavor` |
| Controladores | `CreditosController`, `PorCobrarController`, `AbonosController` |
| Eventos | `fin.abono.registrado`, `fin.credito.bloqueado` |
| Migraciones | Cinco tablas; parámetro de días de gracia |
| Interfaz | Pestaña de crédito en la ficha del cliente; cobro de abono en caja; estado de cuenta imprimible |
| Orden | 1) línea de crédito; 2) documento por cobrar; 3) validación en la venta; 4) abonos; 5) estado de cuenta; 6) saldos a favor |

## 12. Preguntas abiertas

1. ¿El crédito entra en E1? Las fuentes se contradicen (C-13).
2. Días de gracia y saldos iniciales de clientes a cargar.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |

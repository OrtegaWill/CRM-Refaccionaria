# Historias de la ola V1-b (BORRADOR)

Parten de las historias enunciadas en `EXP/07-backlog/historias-usuario.md` (US-COM-010, 011, 012;
US-FIN-011). Las que se dividen o agregan llevan sufijo o número **propuesto**; el coordinador confirma los
identificadores al trasladarlas. Los números de los criterios son **de ejemplo**, no datos del negocio.
Complejidad según DEC-104: todas **complejas** (dinero, autorizaciones, varias tablas) salvo donde se indica.

| Id | Historia | FR / BR | Criterios | Depende de | Pts |
|---|---|---|---|---|---|
| US-COM-010 | Como almacenista o gerente quiero solicitar compras con una requisición y ver en qué va | FR-COM-006 | AC-V1B-01, 02 | — | 3 |
| US-COM-011 | Como comprador quiero registrar y comparar cotizaciones de proveedores por costo y plazo | FR-COM-007 | AC-V1B-03 | US-COM-010 (opcional) | 5 |
| US-COM-012 | Como comprador quiero órdenes de compra con autorización según el monto de mi rol | FR-COM-008; BR-COM-004 | AC-V1B-04, 05, 06 | — | 5 |
| US-COM-016 (prop.) | Como comprador quiero enviar la orden y que el almacén reciba contra ella | FR-COM-008, 003; BR-COM-002 | AC-V1B-07, 08 | US-COM-012 | 3 |
| US-COM-017 (prop.) | Como administrativo quiero capturar la factura o nota de crédito del proveedor contra lo recibido o devuelto | FR-FIN-007, 008; RP-COM-04, 05 | AC-V1B-09, 10 | US-COM-016; US-FIN-011a | 5 |
| US-FIN-011a (prop.) | Como administrativo quiero ver lo que debo a cada proveedor, con vencimiento y fecha programada | FR-FIN-007; BR-FIN-004 | AC-V1B-11, 12 | — | 3 |
| US-FIN-011b (prop.) | Como administrativo quiero registrar pagos a proveedores y aplicarlos a documentos | FR-FIN-008; BR-FIN-003 | AC-V1B-13, 14, 15 | US-FIN-011a | 5 |
| US-FIN-011c (prop.) | Como administrativo quiero aplicar el saldo a favor de una devolución y ver el estado de cuenta del proveedor | FR-FIN-008 | AC-V1B-16, 17 | US-FIN-011b | 3 |
| US-FIN-013 (prop.) | Como administrativo quiero cargar los saldos iniciales con proveedores | FR-FIN-007; DN-17 | AC-V1B-18 | US-FIN-011a | 3 |

## Criterios de aceptación propuestos

Cada uno se comprueba con una prueba que pasa o falla (literal en `Pruebas/Integracion`, L4).

```gherkin
# AC-V1B-01 — FR-COM-006
Dado un almacenista con com.requisicion.registrar
Cuando registra una requisición de 10 piezas del concepto A
Entonces queda con folio de la serie com.requisicion, estado "registrada", pendiente 10
Y la respuesta no trae ningún campo de costo

# AC-V1B-02 — FR-COM-006
Dada una requisición de 10 piezas de A
Cuando una orden cita 6 de esa línea y otra orden cita 4
Entonces la requisición pasa a "enAtencion" tras la primera y a "atendida" tras la segunda
Y si se cancela la segunda orden vuelve a "enAtencion" con pendiente 4

# AC-V1B-03 — FR-COM-007
Dadas tres cotizaciones vigentes de A: P1 a 100.0000 en 5 días, P2 a 95.0000 en 9 días, P3 vencida a 90.0000
Cuando el comprador consulta la comparación de A
Entonces P2 está marcado como menor costo y P1 como menor plazo
Y P3 aparece como vencida y sin marca
Y el sistema no crea ninguna orden

# AC-V1B-04 — BR-COM-004
Dado un gerente con límite 5,000.00 en com.compra.autorizar
Cuando confirma una orden de 4,800.00 sin impuestos
Entonces la orden queda "autorizada" sin solicitud de autorización y la bitácora lo registra

# AC-V1B-05 — BR-COM-004, BR-CORE-004, BR-CORE-011
Dado un comprador sin límite
Cuando confirma una orden de 4,800.00
Entonces recibe 428 con accion "com.compra.autorizar", valorSolicitado 4800.00 y limiteUsuario 0
Y la orden sigue en "borrador"
Y el mismo comprador no puede aprobar la solicitud
Y al reenviar con la autorización aprobada por el administrador la orden queda "autorizada"

# AC-V1B-06 — RP-COM-02
Dada una orden "autorizada"
Cuando el comprador cambia una cantidad
Entonces vuelve a "borrador" sin autorización
Y reenviar confirmar con la autorización anterior responde 422 core.autorizacion.no_valida

# AC-V1B-07 — FR-COM-008
Dada una orden "autorizada" de 10 piezas de A a 100.0000
Cuando se envía
Entonces queda "enviada" y en la misma transacción nace una compra "registrada" con orden_id y las mismas líneas
Y la sugerencia de compra de A cuenta 10 como pendiente de recibir

# AC-V1B-08 — BR-COM-002, BR-COM-005 (sin cambio)
Dada la compra de una orden enviada de 10 piezas
Cuando el almacén recibe 6
Entonces la orden muestra estadoRecepcion "parcial" y pendiente 4
Y la existencia y el costo promedio cambian como en AC-INV-09
Y recibir 5 más pide la autorización de recibir de más de SPEC-COM-001

# AC-V1B-09 — FR-FIN-007, RP-COM-04
Dadas dos recepciones del proveedor P con importeRecibido 600.00 y 400.00 y FIN habilitado
Cuando el administrativo registra la factura F-1 con subtotal 1,000.00, impuestos 160.00 y vence en 30 días
Entonces nace un documento por pagar de 1,160.00, saldo 1,160.00, con ese vencimiento
Y una segunda factura que cite cualquiera de esas recepciones responde 422 com.documento_proveedor.origen_ya_documentado

# AC-V1B-10 — RP-COM-05 (tolerancia sin valor = 0)
Dada una recepción con importeRecibido 1,000.00
Cuando la factura trae subtotal 1,010.00
Entonces responde 428 con accion "com.documento_proveedor.autorizar_diferencia" y valorSolicitado 10.00
Y no se crea documento por pagar hasta reenviar con la autorización

# AC-V1B-11 — BR-FIN-004
Dado un documento por pagar
Cuando se intenta PUT, PATCH o DELETE sobre él o enviar "saldo" en cualquier cuerpo
Entonces responde 405 o 422 y el saldo no cambia

# AC-V1B-12 — DN-19
Cuando el administrativo fija fechaProgramada a un documento
Entonces aparece en GET /fin/por-pagar?programadoHasta=<esa fecha> y su saldo no cambia

# AC-V1B-13 — BR-FIN-003
Dados documentos de P por 500.00 (vence antes) y 300.00
Cuando se registra un pago de 600.00 sin aplicaciones
Entonces los saldos quedan 0.00 y 200.00 y el primero "saldado"

# AC-V1B-14 — UC-FIN-03
Dado que P debe 800.00 en total
Cuando se registra un pago de 900.00
Entonces responde 422 fin.pago_proveedor.excede_adeudo con adeudo 800.00 y no se guarda nada

# AC-V1B-15 — concurrencia y RP-FIN-04
Dado un documento con saldo 500.00
Cuando dos pagos explícitos de 400.00 al mismo documento llegan a la vez
Entonces uno queda y el otro responde 422 fin.pago_proveedor.excede_saldo; el saldo final es 100.00
Y revertir el pago que quedó exige autorización de otra persona y deja el saldo en 500.00

# AC-V1B-16 — FR-FIN-008, DN-14
Dada una devolución con nota de crédito capturada por 116.00
Cuando el administrativo aplica 116.00 a un documento con saldo 1,160.00
Entonces el documento queda en 1,044.00 y el saldo a favor en 0.00

# AC-V1B-17 — estado de cuenta
Entonces el estado de cuenta de P muestra cargo 1,160.00, saldo a favor 116.00 y saldo final 1,044.00
Y la suma de documentos menos aplicaciones es igual al saldo final

# AC-V1B-18 — DN-17
Dada una plantilla con dos partidas de P
Cuando se simula y se aplica
Entonces nacen dos documentos por pagar con origen de carga inicial y la carga se puede revertir sin pagos
```

## Casos de prueba que deben existir antes de revisar

Concurrencia (AC-V1B-02, 15 y dos documentos sobre la misma recepción), idempotencia de cada alta por
identificador de la terminal, aislamiento por sucursal (404 a otra sucursal), FIN deshabilitado (documento del
proveedor sin adeudo) y volumen (§10 de cada borrador).

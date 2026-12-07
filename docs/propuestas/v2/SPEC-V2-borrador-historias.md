# V2 — Índice, historias y criterios (BORRADOR)

| | |
|---|---|
| Estado | **Trasladado por SC-035 (DEC-243):** las historias y criterios de precios, flotillas y emergencia están en el Anexo A de SPEC-CAT-002, SPEC-VEN-004 y SPEC-SYN-005. Las de lotes y series (US-INV-030a/b, AC-V2-14 a 20) quedan pospuestas (DV2-19 = B). Texto original: BORRADOR, Ortega aprueba en lote (DEC-237 punto 3) |
| Fecha | 2026-12-06 |
| Preparó | Agente de documentos (sin compilar; no toca el expediente ni el código) |
| Al aprobarse | El coordinador asigna números de SPEC, traslada a `EXP/08-specifications/`, registra la DEC y las SC (FR-SYN-014, ADR-012, `arquitectura-local-first.md`) |

## Contenido de `docs/propuestas/v2/`

| Archivo | Qué es |
|---|---|
| `ADR-015-borrador.md` | Modo emergencia contra el central (DEC-093) |
| `SPEC-V2-borrador-SYN-emergencia.md` | Especificación del modo emergencia |
| `SPEC-V2-borrador-CAT-precios-sucursal.md` | Precios por sucursal (FR-CAT-010) |
| `SPEC-V2-borrador-VEN-flotillas.md` | Consumo por unidad y factura consolidada (FR-VEN-017, FR-FIS-012) |
| `SPEC-V2-borrador-INV-lotes-series.md` | Lotes y series (FR-INV-018) |
| `dudas-negocio.md` | Dudas DV2-01 a DV2-23 con opciones y recomendación |

Fuera de este lote (también V2 en `prioridades.md`): US-COM-020 evaluación de proveedores y US-TAL-048 catálogo de fallas.

## Historias

Base: `EXP/07-backlog/historias-usuario.md` (US-CAT-011, US-VEN-030, US-INV-030, US-SYN-020). Sufijos y números nuevos son **propuestos**. Puntos: los del roadmap repartidos; los nuevos, estimados (est.). Todas **complejas** (DEC-104: dinero, inventario, sincronización).

| Id | Historia | FR / BR | Criterios | Depende de | Pts |
|---|---|---|---|---|---|
| US-CAT-011a | Como administrador quiero fijar los límites de precio por sucursal de cada lista | FR-CAT-010; BR-CAT-003 | AC-V2-01 | — | 2 |
| US-CAT-011b | Como gerente quiero poner un precio de mi sucursal dentro de esos límites y que se use en ventas nuevas | FR-CAT-010; BR-CAT-002, 003 | AC-V2-02 a 06 | 011a | 3 |
| US-VEN-030a | Como vendedor quiero registrar la unidad del cliente en cada venta cuando el cliente lo exige | FR-VEN-017; BR-VEN-014 | AC-V2-07 a 10 | — | 5 |
| US-VEN-030b | Como administrativo quiero una factura por varios consumos del mismo cliente | FR-FIS-012; BR-FIS-002 | AC-V2-11 a 13 | 030a; proveedor de timbrado | 3 |
| US-INV-030a | Como almacenista quiero recibir y dar salida por lote | FR-INV-018 | AC-V2-14 a 16 | DV2-19 | 4 |
| US-INV-030b | Como almacenista quiero controlar cada número de serie de la entrada a la venta | FR-INV-018 | AC-V2-17 a 20 | DV2-19 | 4 |
| US-SYN-020 (reformulada) | Como cajero quiero seguir cobrando de contado contra el central si cae el servidor de la sucursal | FR-SYN-014; ADR-015 | AC-V2-30 a 33 | V1-a operando | 8 |
| US-SYN-021 (prop.) | Como gerente quiero abrir y cerrar la emergencia de mi sucursal desde el portal con segundo factor | ADR-015 puntos 1, 2; DEC-086 | AC-V2-34, 35 | US-SYN-020 | 3 (est.) |
| US-SYN-022 (prop.) | Como administrador quiero que al volver el servidor todo lo vendido en emergencia quede en la sucursal sin duplicar | ADR-015 punto 9; BR-SYN-004 | AC-V2-36, 37 | US-SYN-020 | 5 (est.) |
| US-SYN-023 (prop.) | Como cajero quiero que la aplicación abra aunque el servidor de la sucursal no responda | ADR-015 consecuencias; NFR-OFF-02 | AC-V2-30 | — | 2 (est.) |

Suma: 39 puntos. El roadmap da 42 a V2, pero incluye US-COM-020 (3) y US-TAL-048 (5) y no incluye las tres historias nuevas de SYN.

## Criterios de aceptación propuestos

Números **de ejemplo**, no datos del negocio. Cada uno se comprueba con una prueba que pasa o falla (L4).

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

# AC-V2-07 — BR-VEN-014
Dado un cliente C con "exige unidad" y crédito disponible
Cuando se confirma una venta sin unidad
Entonces responde 422 ven.unidad.requerida y no se crea nada

# AC-V2-08 — BR-TER-004
Cuando se confirma una venta de C con una unidad del cliente D
Entonces responde 422 ven.unidad.no_es_del_cliente

# AC-V2-09 — FR-VEN-017
Cuando se confirma una venta de C con su unidad U1
Entonces el documento guarda U1 y la copia de su identificador
Y si después U1 cambia de propietario, el documento no cambia

# AC-V2-10 — BR-FIN-002
Dado C con disponible 1,000.00
Cuando vende 1,500.00 a crédito con U1
Entonces responde 428 fin.credito.autorizar_excedente, como cualquier cliente

# AC-V2-11 — FR-FIS-012
Dados tres documentos de C sin facturar
Cuando se emite el consolidado de los tres (simulador)
Entonces hay un comprobante y los tres quedan facturados

# AC-V2-12 — BR-FIS-002
Cuando se pide otro consolidado con uno de esos documentos
Entonces responde 409 fis.documento.ya_facturado

# AC-V2-13 — FR-FIS-012
Cuando se pide un consolidado con documentos de C y de D
Entonces responde 422 fis.documento.otro_cliente

# AC-V2-14 — RP-INV-L1
Dado el producto P controlado por lote
Cuando se recibe 10 de P con detalle que suma 9
Entonces responde 422 inv.detalle.no_cuadra y no hay movimiento

# AC-V2-15 — FR-INV-018
Cuando se recibe 10 de P: 6 del lote L1 y 4 del lote L2
Entonces la existencia de P es 10, la de L1 es 6 y la de L2 es 4

# AC-V2-16 — RP-INV-L4
Cuando se compensa la entrada anterior
Entonces hay un movimiento contrario con su detalle y las existencias vuelven a 0
Y el movimiento original no cambió

# AC-V2-17 — RP-INV-L2
Dado el producto Q controlado por serie con la serie S-1 en almacén
Cuando se recibe otra vez S-1
Entonces responde 422 inv.serie.duplicada

# AC-V2-18 — FR-INV-018
Cuando se vende Q con la serie S-1
Entonces S-1 queda "vendida" y la trazabilidad muestra el documento de venta

# AC-V2-19 — concurrencia
Cuando dos ventas confirman Q con la serie S-1 al mismo tiempo
Entonces una se confirma y la otra responde 422 inv.serie.no_disponible

# AC-V2-20 — RP-INV-L3
Dado Q con existencia 3
Cuando se cambia su control a "ninguno"
Entonces responde 409 inv.control.no_cambiable

# AC-V2-30 — US-SYN-020, US-SYN-023
Dada la sucursal S1 en emergencia y una PC activa de S1
Cuando el servidor de S1 está apagado y se abre la aplicación
Entonces la aplicación abre y ofrece entrar en emergencia

# AC-V2-31 — ADR-015 punto 5
Cuando el cajero cobra una venta de contado de 250.00
Entonces el folio es de la serie de emergencia de S1 y el siguiente es consecutivo

# AC-V2-32 — ADR-015 punto 4
Cuando el cajero intenta una venta a crédito o una devolución
Entonces responde 422 syn.emergencia.operacion_no_permitida

# AC-V2-33 — BR-INV-006
Dado el parámetro de venta sin existencia en emergencia apagado y última existencia conocida de A en 0
Cuando se vende A
Entonces responde 422 syn.emergencia.sin_existencia

# AC-V2-34 — ADR-015 punto 2
Dado que S1 llamó al central hace menos del tiempo configurado
Cuando el gerente abre la emergencia
Entonces responde 409 syn.emergencia.sucursal_en_linea

# AC-V2-35 — ADR-015 punto 1
Dada S1 en emergencia
Cuando su servidor vuelve e intenta confirmar una venta
Entonces responde 409 syn.emergencia.activa

# AC-V2-36 — ADR-015 punto 9
Dadas 12 ventas de emergencia por 3,000.00
Cuando se cierra y concilia
Entonces S1 tiene esas 12 ventas con sus folios, sus pagos, su turno y 12 grupos de salidas con marca emergencia
Y la verificación de totales no tiene diferencias y S1 reabre la venta

# AC-V2-37 — BR-SYN-004
Cuando la conciliación se repite completa
Entonces no hay ventas, pagos ni movimientos duplicados
```

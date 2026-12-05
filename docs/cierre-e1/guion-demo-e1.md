# Guion de demostración de E1 (10 minutos)

Para que el dueño pruebe el flujo comercial en una PC con Windows: **vender, cobrar, devolver, abonar, contar y revisar**.
Escrito el 2026-12-05 leyendo `docs/guia-de-prueba.md`, las fichas y el código; **no se recorrió en pantalla**. Si algo no
coincide, anótelo: es lo que se busca. Esta demo no acepta nada por sí sola.

> Todo es ficticio. No capture nombres, precios, datos fiscales, tarjetas ni contraseñas reales: el repositorio es público.

## Antes (no cuenta en los 10 minutos)

1. **Paquete.** Instale un paquete construido desde `70f91307` o posterior (trae el corte del conteo, IT-356, y la regla
   de reversa, IT-355). Al escribir esto, la corrida 47566452486 del flujo `instalador` sobre `70f91307` seguía en curso:
   descargue su artefacto `paquetes` solo si terminó en verde. Los artefactos vencen a los pocos días (el de esa corrida,
   el 8 de diciembre). El paquete que cita `guia-prueba-pos.md` (`b72ef2e7`) **no sirve** para este guion.
2. **Base nueva** con la tienda de prueba de `docs/guia-de-prueba.md`, secciones 1 y 2.1 a 2.7 (sin el catálogo
   automotriz): almacén `PRINCIPAL`, caja `C1`, motivo de devolución `DEV`, productos `BAL-001` a `116.00` y `BAL-EQ1` a
   `98.00`, cliente `Transportes Ficticios SA` con crédito `5000.00`, existencias `BAL-001` 50 y `BAL-EQ1` 20, y los
   usuarios `admin` y `gerente1` con su contraseña ya cambiada. Toma bastante más de 10 minutos.
3. Entre como `admin` y no haga ninguna otra operación antes: las cifras dependen de ello. Si `admin` no puede operar la
   caja, haga los pasos 1 a 5 con `cajero1`.

Importes con punto decimal. Cuando salga «Se necesita autorización», `gerente1` escribe su acceso, contraseña y motivo en
la misma ventana. Ventanas y paneles se cierran con **Esc**.

## Guion

| Min | Qué hacer | Qué debe ver | Pasa / falla |
|---|---|---|---|
| 0:00 | **Caja → Mi turno**: caja `C1`, fondo inicial `500.00`, **Abrir turno** | «Turno abierto» | |
| 0:30 | **Venta**: F2 `BAL-001` Enter, cantidad `2`, Tab, F9; efectivo `300`, Enter | Total $232.00, cambio $68.00, folio (anote **A**). **Nueva venta** | |
| 1:30 | **Venta**: F3, elija `Transportes Ficticios SA`; F2 `BAL-001`, cantidad `3`; **Alt+C** (Vender a crédito) | «Venta a crédito», folio; no entra dinero a la caja | |
| 2:30 | **Crédito → Abonos → Registrar abono**: mismo cliente, `100.00`, **Cobrar abono**, Enter | «Cobro registrado»; el saldo del cliente queda en $248.00 | |
| 3:30 | **Ventas → Documentos**: folio **A**, **Ver documento → Devolver**; cantidad `1`, destino «Regresa a la venta», dinero «Reembolso», motivo `Pieza no necesaria`, **Registrar la devolución**; autoriza `gerente1` | «Devolución registrada», reembolso en efectivo de $116.00 | |
| 5:00 | **Existencias → Conteos → Abrir conteo**: almacén principal, «Completo»; ábralo; capture `BAL-001` `45` y `BAL-EQ1` `20` (**Agregar a la captura** cada uno); **Guardar captura**. **No lo cierre todavía** | Conteo a ciegas: no muestra lo esperado (el sistema tiene 46) | |
| 6:00 | Con el conteo abierto, **Venta**: 1 `BAL-001`, F9, efectivo exacto `116`, Enter | Cobro registrado. La existencia baja a 45 | |
| 6:45 | Vuelva al conteo y **Cerrar conteo** | La diferencia de `BAL-001` es **−1** (la pieza que falta), no 0: la venta posterior a la captura no se mezcla. `BAL-EQ1` sin diferencia | |
| 7:15 | **Cerrar sesión**, entre `gerente1`, abra el conteo, deje marcada la línea de `BAL-001`, **Autorizar diferencias** | «Se generó el ajuste…»; `BAL-001` queda en **44** (45 menos el faltante) | |
| 8:00 | **Cerrar sesión**, entre quien abrió el turno: **Caja → Mi turno → Cerrar turno**; efectivo contado `832.00`, **Cerrar turno** | «Turno cerrado», esperado $832.00, diferencia $0.00 | |
| 9:00 | **Reportes**: ventas de hoy y existencias; **Clientes → Terceros**, historial del cliente | Las cifras de abajo | |

## Cuentas para comparar

| Efectivo de la caja | Importe | Acumulado |
|---|---|---|
| Fondo | 500.00 | 500.00 |
| Venta A (2 × 116.00) | + 232.00 | 732.00 |
| Venta a crédito (348.00) | 0.00 | 732.00 |
| Abono | + 100.00 | 832.00 |
| Devolución de 1 pieza | − 116.00 | 716.00 |
| Venta durante el conteo | + 116.00 | **832.00** |

| Existencia de `BAL-001` | |
|---|---|
| Inicial | 50 |
| Venta A (−2), crédito (−3), devolución (+1) | 46 |
| Capturado en el conteo | 45 |
| Venta posterior a la captura (−1) | 45 |
| Ajuste del conteo (−1) | **44** |

Cliente: vendido a crédito 348.00, abonado 100.00, saldo **248.00**, disponible **4,752.00**.
Ventas: 232.00 + 348.00 + 116.00 = 696.00, menos 116.00 devueltos = **580.00**.

## Extra, si sobra tiempo (fuera de los 10 minutos; con otro turno abierto)

**Reversa de un abono ya convertido en saldo a favor (H-45).** Necesita un motivo de tipo reversa de abono dado de alta en
**Administración → Catálogos → Motivos**. Devuelva las 3 piezas de la venta a crédito (autoriza `gerente1`): baja el
adeudo de 248.00 y los 100.00 abonados deben quedar como saldo a favor. Luego **Crédito → Abonos → Revertir** ese abono:
debe **rechazarse**. El texto propio del rechazo en pantalla llega con IT-358 (PR 210, sin integrar al escribir esto). Este
extra no se ha recorrido y altera las cifras de arriba.

## Lo que esta demo no muestra o todavía no está

- **Facturación:** apagada en el paquete; solo se prueba contra simulador desde el código (`guia-prueba-facturacion.md`).
- **Compras, cotizaciones, cancelación y búsqueda por vehículo:** en el recorrido largo de `guia-de-prueba.md`.
- **Sin integrar al corte:** historial de accesos y pantalla del corte del conteo (PR 210 y 211: el rótulo de la columna de
  movimientos puede no coincidir con la regla nueva), segundo abono sin respuesta (IT-359).
- **Sin programar:** ver y recalcular diferencias de saldo (H-40), agregar el rol cliente como vendedor (H-28) y los demás
  puntos de `pendientes-para-cerrar.md`.
- **Equipo real** (impresora, lector, cajón): lo prueba el dueño (H-07).
- **Instalación que se actualiza:** cancele y repita los conteos cerrados con la regla anterior (aviso de IT-356).

## Resultado

Anote por cada fila «pasa» o «falla», con el folio y una captura sin datos reales. Fecha, paquete (commit) y quién probó:
______

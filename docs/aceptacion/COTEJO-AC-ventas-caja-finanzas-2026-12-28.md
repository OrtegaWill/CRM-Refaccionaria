# Cotejo de AC-VEN-01 a 10, AC-POS-01 a 04 y AC-FIN-01 a 03 contra las pruebas (IT-1226)

Acta interna de lectura: no es aceptación de Ortega ni del cliente. Hecha el 2026-12-28 sobre `main` `f93f1f763`. **No se corrió ninguna prueba**: se leyeron las aserciones. Escenarios: `refaccionarias-platform/docs/02-requirements/criterios-aceptacion.md` §4, sin AC-FIS (DEC-310). Rutas relativas a `refaccionarias-platform/src/backend/Pruebas/Integracion/`, salvo que se diga otra cosa; `app/` es `refaccionarias-platform/src/frontend/aplicacion/src/app/`.

**Veredicto.** **Cubierto** = hay una aserción concreta sobre cada «Entonces» y cada «Y». **Parcial** = falta alguno. **Sin prueba** = ninguna.

**Resultado:** 17 escenarios; 15 cubiertos, 2 parciales (AC-VEN-03 y AC-POS-01), 0 sin prueba.

**Dónde corren.** Las pruebas .NET citadas como de integración corren solo en Linux (`.github/workflows/backend.yml:295-313`: Windows corre unitarias y arquitectura). Las de pantalla (`.spec.ts`) corren con `npm test` (`.github/workflows/frontend.yml:70`).

**En curso, sin cotejar:** el barrido de mutaciones de dinero de VEN, POS y FIN (PR 870, IT-1044) está abierto y en borrador. Las rutas de dinero tienen su propio cotejo en `COTEJO-rutas-dinero-2026-12-27.md`.

## 1. Matriz

| AC | Prueba y aserción de cada «Entonces» / «Y» | Corre en | Veredicto |
|---|---|---|---|
| VEN-01 Solo el mayor descuento | `Ventas/EjemplosLiteralesDeVentaPruebas.cs:18` (`CP_VEN_01_AC_VEN_01_…`, cifras literales). **«un solo descuento de 12 % manual», «no se suman»:** `:29,37` con `:151-154` (un solo descuento aplicado, total 88) y `:162`. **«en su lugar 5 %: 8 % de cliente»:** `:42,45` (total 92) | Linux | **Cubierto** |
| VEN-02 Descuento vencido | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs:139` (`CP_VEN_01_CP_VEN_02_…`). **«la línea no lleva descuento de cliente»:** `:177` (`ninguno`, `fueraDeVigencia`). Regla pura: `Unitarias/Ventas/CalculadoraDePreciosPruebas.cs:180` | Linux (unitaria: también Windows) | **Cubierto**. Se prueba en el cálculo de precios, no en una venta confirmada, y con un vencimiento de meses atrás: el borde «venció ayer» no tiene prueba |
| VEN-03 Bajo el margen | `Ventas/ConfirmacionDeVentaPruebas.cs:186` (`CP_VEN_03_Criterio_9_…`). **«pide autorización»:** `:207-208` (428 `ven.margen.autorizar`). **«con motivo»:** sin aserción para margen (`motivoRequerido` se asevera para descuento en `AutorizacionesYReglasDeVentaPruebas.cs:43`). **«sin autorización no se confirma»:** `:224-225` confirma el mismo documento solo tras aprobar, y `:252` hay un solo folio | Linux | **Parcial**. Además, las cifras del criterio (costo 80, mínimo 20 %, precio capturado 90) no se arman por HTTP: la prueba usa precio de lista bajo el margen |
| VEN-04 Completa o nada | `Ventas/EjemplosLiteralesDeVentaPruebas.cs:53` (`CP_VEN_04_AC_VEN_04_…`, 3 líneas). **«no existe venta, pago ni movimiento»:** `:69-81`, aplicado en `:89` (antes de la última salida) y `:100` (después del pago) | Linux | **Cubierto**. El orden del criterio (pago antes de la última salida) no existe en el servidor: se prueban los dos puntos que lo rodean |
| VEN-05 Copia de los datos | `Caja/CobroPruebas.cs:402` (`CP_VEN_05_AC_VEN_05_…`). **«la venta conserva el nombre»:** `:418`. **«y su reimpresión»:** `:420-422` | Linux | **Cubierto** |
| VEN-06 Cotización sin recaptura | `Ventas/CotizacionDeCuatroLineasPruebas.cs:14` (`CP_VEN_06_AC_VEN_06_…`). **«mismas 4 líneas, precios y descuentos»:** `:92-95`, aunque la lista subió. **«convertida con referencia»:** `:97-101` | Linux | **Cubierto** |
| VEN-07 Faltante sin decidir | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs:278` (`CP_VEN_07_…`). **«exige decidir»:** `:294-295` (422 `BR-VEN-003` con la línea). **«vender lo disponible, quitar u otra opción»:** `app/ventas/venta-mostrador.spec.ts:1036` (abre la decisión y aplica «vender disponible») y `app/ventas/dialogos-venta.spec.ts:269-305` (elige «quitar» y «autorizar negativo») | Linux | **Cubierto** (API y pantalla) |
| VEN-08 Cancelación con reversa | `Ventas/CriteriosLiteralesE1Pruebas.cs:116` (`AC_VEN_08_…`). **«entrada de 2 que referencia la salida»:** `:168-173`. **«devolución del pago en el turno actual»:** `:176-182`. **«folio conservado, cancelada»:** `:185-186` | Linux | **Cubierto** |
| VEN-09 No devolver de más | `Ventas/EjemplosLiteralesDeVentaPruebas.cs:115` (`CP_VEN_09_AC_VEN_09_…`). **«lo rechaza y queda 1»:** `:130-134`; nada cambia `:135-138` | Linux | **Cubierto** |
| VEN-10 Surtida por su origen | `Ventas/CobroDeLineaSurtidaPorOrigenPruebas.cs:14` (`CP_VEN_10_AC_VEN_10_…`). **«sin movimiento de inventario»:** `:35` (al crear) y `:43-44` (al cobrar) | Linux | **Cubierto**, con un origen ficticio |
| POS-01 Sin turno no se cobra | `Caja/CobroPruebas.cs:264` (`CP_POS_01_AC_POS_01_…`). Rechazo: `:272,274-275` (422 `BR-POS-001`, sin pago). **«le pide abrir turno»:** `app/ventas/venta-mostrador.spec.ts:1562` solo asevera «No tienes un turno abierto» (`:1572`) | Linux | **Parcial**: ninguna aserción sobre la invitación a abrirlo (el enlace «Ir a Caja», `app/ventas/venta-mostrador.ts:170`, o el texto «Abre tu turno») |
| POS-02 Corte con diferencia | `Caja/CajaPruebas.cs:361` (`CP_POS_02_AC_POS_02_…`). **«diferencia −50.00»:** `:379`. **«sobre la tolerancia requiere autorización»:** `:369-372` | Linux | **Cubierto** |
| POS-03 Tarjeta sin referencia | `Caja/CobroPruebas.cs:217` (`CP_POS_03_…`). **«el pago no se confirma»:** `:239-240` (422 `BR-POS-002`) y `:259-260` (lo rechazado no dejó filas) | Linux | **Cubierto** |
| POS-04 Cambio en efectivo | `Caja/CobroPruebas.cs:199` (`CP_POS_51_AC_POS_04_…`, cifras literales). **«el cambio es 185.76»:** `:210-212` | Linux | **Cubierto** |
| FIN-01 Crédito excedido | `Finanzas/CreditoExcedidoPorCajaPruebas.cs:65,85` (`CP_FIN_01_AC_FIN_01_…`, cifras literales). **«la detiene y pide autorización»:** `:33-42`. **«o pago de contado»:** `:74-81`; con autorización, `:94-98`. Pantalla: `app/ventas/venta-credito.spec.ts:323` | Linux | **Cubierto** |
| FIN-02 Crédito compartido | `Finanzas/CreditoEntreSucursalesPruebas.cs:14` (`CP_FIN_02_AC_FIN_02_…`). **«disponible 4,000.00 en Norte»:** `:24-26`; el límite común se comprueba en `:29-47` | Linux | **Cubierto** |
| FIN-03 Abono aplicado | `Finanzas/AbonosPruebas.cs:53` (`CP_FIN_03_AC_FIN_03_…`, cifras literales). **«saldos 0.00 y 200.00»:** `:65-66` | Linux | **Cubierto**. Llama al contrato de abonos en proceso, no por HTTP; la ruta por caja se cubre en `Caja/AbonoPorCajaPruebas.cs` (no releída aquí) |

## 2. Huecos por gravedad

Ninguno alto: no hay escenario de dinero, inventario ni seguridad sin prueba de su resultado principal.

1. **Media. AC-VEN-02, borde de vigencia.** Cuenta como cubierto, pero «venció ayer» depende del día local y hoy no se prueba: un error de un día cambiaría un precio.
2. **Baja. AC-VEN-03.** Falta aseverar que la autorización por margen exige motivo. El código lo pone igual para todas las excepciones de la venta (`Modulos/Ventas/Ventas.Aplicacion/ConfirmarVenta.cs:570`), así que el riesgo es de regresión.
3. **Baja. AC-POS-01.** La pantalla podría dejar de ofrecer el camino a Caja sin que una prueba falle.

## 3. Fichas propuestas (sin escribir)

- **VEN-02:** en `Ventas/AutorizacionesYReglasDeVentaPruebas.cs`, un cliente cuyo descuento termina el día anterior al del reloj de la prueba (y otro que termina hoy), con venta confirmada.
- **VEN-03:** en `Ventas/ConfirmacionDeVentaPruebas.cs`, aseverar `motivoRequerido` en el 428 de margen y armar costo 80, mínimo 20 % y precio a mano de 90.
- **POS-01:** en `app/ventas/venta-mostrador.spec.ts`, aseverar el enlace a `/caja` dentro del aviso de turno.

## 4. Lo que se prueba por la interfaz (aparte)

- **VEN-07:** las opciones «vender lo disponible» y «quitar» son de pantalla: el servidor las rechaza como decisión (`AutorizacionesYReglasDeVentaPruebas.cs:299-300`).
- **POS-01:** «pide abrir turno» es de pantalla (parcial, arriba).
- **FIN-01:** las dos salidas se ofrecen en `app/ventas/venta-credito.spec.ts:323` con servidor simulado.

No se buscó un recorrido de navegador para estos escenarios.

## 5. Diferencias con documentos anteriores

`docs/09-testing/matriz-trazabilidad.md` (tabla del 2026-12-05) da AC-VEN-03 y AC-POS-01 por «Cubierto». Aquí son parciales por una regla más estricta (una aserción por cada parte del «Entonces»), no porque se hayan quitado pruebas.

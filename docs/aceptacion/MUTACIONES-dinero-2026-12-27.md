# Mutaciones M1 a M9 de dinero en VEN, POS y FIN (IT-1044, sobre `origin/main` 90eac92d1)

Fecha: 2026-12-27. Asiento win-claude (PC Windows, Sonnet). **Resultado: 9 mueren, 0 sobreviven** (8 por aserción; M7 por restricción de la base). Corridas locales (`dotnet test -c Release`, Testcontainers con MySQL 8.4), no en GitHub: así se pidió al lanzar, en lugar de `probar-en-github.sh`. Una mutación a la vez en el árbol de trabajo, revertida tras cada corrida; no hubo ramas desechables.

| M | Mutación aplicada (archivo:línea, bajo `src/backend/Modulos/`) | Veredicto | Prueba que la mató y fallo |
|---|---|---|---|
| M1 | cambio desde cualquier pago (`Caja/Caja.Dominio/RepartoDePagos.cs:29` y `:39`) | MUERE (2 de 17) | `RepartoDePagosPruebas.El_cambio_se_asigna_solo_al_renglon_de_efectivo` (esperaba [0, 10], dio [10, 0]) y `Un_cambio_mayor_al_efectivo_recibido_no_se_reparte` |
| M2 | no restar el cambio del esperado (`Caja/Caja.Dominio/CalculoDelCorte.cs:30`) | MUERE (1 de 9) | `CalculoDelCortePruebas.AC_POS_02_el_esperado_en_efectivo_…` (esperaba 1080, dio 1200) |
| M3 | `parte` = `resto`, sin `Math.Min` (`Caja/Caja.Dominio/RepartoDeReembolsos.cs:30`) | MUERE (3 de 4) | `RepartoDeReembolsosPruebas.AC_VEN003_lo_que_excede_lo_pagado_no_se_reparte` (esperaba nulo, repartió 50.01) y otras 2 |
| M4 | descuento menor, `OrderBy` (`Ventas/Ventas.Dominio/CalculadoraDePrecios.cs:233`) | MUERE (3 de 13) | `CalculadoraDePreciosPruebas.BR_VEN_004_un_solo_descuento_por_linea_el_mayor_y_nunca_se_suman` y otras 2 |
| M5 | no restar lo ya devuelto (`Ventas/Ventas.Dominio/CalculoDeDevolucion.cs:53`) | MUERE (5 de 19) | `CalculoDeDevolucionPruebas.BR_VEN_013_Tres_piezas_…` y otras 4 (p. ej. esperaba 89.99, dio 179.98) |
| M6 | la línea guarda el precio de lista, no el aplicado (`Ventas/Ventas.Aplicacion/ConfirmarVenta.cs:699`, `@pa`) | MUERE (1 de 12) | `ConfirmacionDeVentaPruebas.AC_VEN_01_una_venta_se_confirma_de_una_vez_…` (precio aplicado esperado 18.3908, dio 19.99) |
| M7 | abonar el restante sin tope por saldo (`Finanzas/Finanzas.Dominio/ReglasDeFinanzas.cs:49`) | MUERE (5 de 13), **no por aserción** | `AbonosPruebas.CP_FIN_03_AC_FIN_03_un_abono_se_reparte_por_antiguedad_o_exacto` y 4 más: MySQL rechaza con `ck_fin_documento_cobrar_saldo` |
| M8 | `Disponible` sin `Math.Max` (`…/ReglasDeFinanzas.cs:13`) | MUERE (2 de 12) | `CreditoPruebas.CP_FIN_01_AC_FIN_01_excederla_pide_autorizacion_…` y `RutasDeFinanzasPruebas.AC_FIN_02_la_linea_se_crea_con_PUT_…` (esperaba 0, dio -500.00 / -4000.00) |
| M9 | `EstaVencido` con `<=` (`…/ReglasDeFinanzas.cs:25`) | MUERE (1 de 9) | `CarteraVencimientosPruebas.BR_FIN_002_el_filtro_de_vencidos_respeta_el_borde_…` (esperaba no vencido) |

Línea base sin mutaciones (mismas clases que mataron): 62 de 62 unitarias y 34 de 34 de integración en verde.

## Observaciones (no hay sobrevivientes, así que no se exige ficha)
- **M6:** `CambioDePrecioSobreLoEmitidoPruebas` (CP-CAT-01) y `EjemplosLiteralesDeVentaPruebas` no fallaron con esta mutación; la mató una sola prueba.
- **M7:** la regla pura no tiene prueba unitaria (ninguna en `Pruebas/Unitarias` usa `ReglasDeFinanzas`); la detiene la restricción de la base. Ficha opcional (simple): `Pruebas/Unitarias/Finanzas/ReglasDeFinanzasPruebas.cs`, con `RepartirPorAntiguedad([A:100, B:50], 120)` = `[A:100, B:20]`, y bordes de `Disponible` y `EstaVencido` (hoy = vence + gracia no está vencido).

# E1: criterios y reglas BR sin prueba literal o sin implementar (2026-12-05)

Contra `main` (`5dc46009`). Solo lectura y búsqueda de texto; no se compiló ni se corrieron pruebas. Fuera: fiscal (SPEC-FIS-002 sin aprobar) y taller. «Literal» significa una prueba con el escenario y las cifras de `criterios-aceptacion.md`. Rutas de prueba bajo `refaccionarias-platform/src/backend/Pruebas/Integracion/`.

## Resultado

- No se halló ningún criterio AC de E1 sin ninguna prueba. Hay huecos de literalidad (P2 a P6) y una diferencia entre requisito y especificación (P7).
- BR sin ningún identificador en pruebas: BR-CORE-009, BR-SYN-004, BR-SYN-005, BR-COM-004, BR-CRM-001 y BR-CRM-003. Por los requisitos que las usan (FR-CORE-020, FR-SYN-007 a 009, FR-COM-008, FR-CRM-008 a 010) son de V1: no son hueco de E1.
- La búsqueda de las demás BR fue por identificador: que exista no demuestra que la regla esté cubierta completa.

## Lista priorizada

| P | Criterio | Evidencia | Prueba que falta | Archivos | Tipo |
|---|---|---|---|---|---|
| P1 | AC-INV-02, AC-AUT-03 / BR-AUT-002 (defectos ya hallados hoy; rompen E1) | `docs/hallazgos/2026-12-05-inventario.md` H-1: cerrar un traspaso recibido completo da error 500. `2026-12-05-catalogo.md` H1: un paquete puede dejar sin motor una parte que depende del motor. No se re-verificaron; ver su asignación en `docs/estado.md` | Las que piden esos hallazgos; H-1: `Cerrar_traspaso_recibido_completo_sin_motivo_cierra_sin_ajuste` | `Inventarios/TraspasosPruebas.cs`; `Modulos/Inventarios/Inventarios.Aplicacion/Traspasos.cs`; los de Automotriz que cita H1 | Compleja |
| P2 | AC-CORE-02, BR-CORE-002: venta que indica otra sucursal en sus datos | No se halló `sucursalId =` en cuerpos de `Ventas`, `Caja`, `Compras` ni `Inventarios`. Solo hay prueba del canal (`Core/CanalDePeticionesPruebas.cs`) y de creación en CORE (`Core/AislamientoPruebas.cs`). La matriz ya lo anota | `AC_CORE_02_una_venta_que_indica_otra_sucursal_se_registra_en_la_de_la_sesion_o_se_rechaza_y_nunca_en_la_otra` | `Ventas/EjemplosLiteralesDeVentaPruebas.cs` | Compleja (aislamiento) |
| P3 | AC-VEN-08, BR-VEN-009: 2 piezas en efectivo, cancelación autorizada | Repartido: `Ventas/CorreccionesPruebas.cs` `CP_VEN_08_Criterios_1_y_5_…` (2 piezas, entrada que compensa, sin reembolso); `Caja/ReembolsosPruebas.cs` `AC_VEN003_una_cancelacion_reembolsa_cada_pago_…` (1 pieza, efectivo y tarjeta, turno actual) | Un solo caso: entrada de 2 que referencia la salida, reembolso en efectivo en el turno actual, mismo folio y estado cancelado | `Caja/ReembolsosPruebas.cs` | Compleja (dinero e inventario) |
| P4 | AC-CORE-03, BR-CORE-004 y 011: vendedor 5 %, aplica 10 %, supervisor con límite 15 % | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs` (desde la línea 22) usa límite 5 % y pide 15 %, y aprueba el administrador. El límite insuficiente del autorizador solo se prueba con módulo de prueba (`Transversales/AutorizacionesPruebas.cs`) | `AC_CORE_03_supervisor_con_limite_15_autoriza_10_y_la_linea_guarda_solicitante_autorizador_motivo_y_hora` | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs` | Compleja (autorizaciones) |
| P5 | AC-CORE-06, BR-CORE-006: 50 ventas desde 5 terminales | `Ventas/ConcurrenciaYAtomicidadDeVentaPruebas.cs`: 30 y 36 ventas simultáneas con folios distintos y folio siguiente comprobado, con un solo usuario. Los 50 documentos desde 5 conexiones no son ventas (`Transversales/FoliosEventosEIdempotenciaPruebas.cs`) | `AC_CORE_06_cincuenta_ventas_desde_cinco_terminales_dan_folios_distintos_y_consecutivos` | el primero | Compleja (concurrencia) |
| P6 | AC-COM-01 (20, 12, 9), AC-TER-01 (alta de cliente sobre un proveedor y agregar el rol), AC-SYN-01 (equipo sin enrolar que intenta vender) | Hay cobertura con otros datos o partida: `Compras/ComprasPruebas.cs` `AC_COM_01_…`; `Terceros/TercerosPruebas.cs` `BR_TER_001_…` (409 con la ficha existente) y `AC_TER_01_…` (agrega el rol en sentido inverso); `Sincronizacion/PosesionYCanalPruebas.cs` `AC_SYN_01_…` (canal, sin pedir una venta) | Los tres ejemplos literales | los tres archivos | Compleja (inventario y seguridad); TER sola podría ser simple si es de pantalla |

## Sin implementar o pendiente de decisión

| P | Qué | Evidencia | Qué falta | Tipo |
|---|---|---|---|---|
| P7 | FR-VEN-006: ante un faltante, «traspaso o anticipo» con sus módulos | SPEC-VEN-001 (decisiones de faltante y DEC-137 punto 2) solo contempla vender lo disponible, quitar o autorizar negativo. No se halló «traspaso» en `app/ventas/dialogos-venta.ts` ni en `venta-mostrador.ts`. AC-VEN-07 se cumple («u otra opción habilitada») | El coordinador decide: solicitud de cambio, o anotar que en E1 no se ofrece desde el faltante | Decisión; si se construye, compleja |
| P8 | BR-VEN-010: condiciones del producto, excepciones y forma de reembolso | La regla está PENDIENTE (DP-20). El plazo es parámetro y tiene prueba (`Ventas/CorreccionesPruebas.cs` `Criterio_7_devolver_…fuera_de_plazo`) | Dato del negocio; no se programa | — |
| P9 | BR-INV-010: origen de las reservas en E1 | La cotización no reserva (SPEC-VEN-002); apartado y pedido son V1; la orden es E2. La regla se prueba en INV | Confirmar que en E1 ningún flujo de usuario crea reservas, y decirlo en el guion de la demo | — |
| P10 | CP-VEN-54: leyenda del PDF con vehículo | SPEC-VEN-002 V3: la redacta el negocio | Dato del negocio | — |

## Solo verificable fuera de la corrida normal

- CP-CAT-52 y NFR-REN-02 con 50,000 productos: solo con `PLATAFORMA_VOLUMEN_REN=1`.
- CP-POS-55 en navegador contra servidor real; impresora, lector y cajón con equipo real (condición C5 del POS).
- No se comprobó si los flujos de recorridos y volumen en cola ya los cubren.

## Contraste con la matriz (no se editó)

| Fila de `09-testing/matriz-trazabilidad.md` | Estado real hallado |
|---|---|
| AC-SYN-03 «Sin prueba» | Existe `Sincronizacion/ActivacionSinInternetPruebas.cs` `AC_SYN_03_sin_internet_…` |
| AC-VEN-04 «se prueba con una línea» | `Ventas/EjemplosLiteralesDeVentaPruebas.cs` `CP_VEN_04_AC_VEN_04_…tres_lineas…` (la nota IT-235 ya lo dice; la fila no cambió) |
| CP-VEN-01 y CP-VEN-09 «sin el ejemplo literal» | Mismo archivo: `CP_VEN_01_AC_VEN_01_…` y `CP_VEN_09_AC_VEN_09_…` |
| «Pruebas que no existen»: cifras de CP-VEN-02 y 03 | Hay pruebas con el identificador (`CP_VEN_01_CP_VEN_02_…`; `Ventas/ConfirmacionDeVentaPruebas.cs` `CP_VEN_03_…`). `casos-prueba.md` no les fija cifras propias; remiten a AC-VEN-02 y 03 |
| FR-FIN-011 sin prueba con identificador | `requisitos-funcionales.md` lo marca E2: no es hueco de E1 |
| «Verificación de criterios de aceptación» | No reúne todos los AC en una sola tabla; varios solo se rastrean por nombre de prueba o por secciones posteriores. Conviene una tabla única de AC de E1 antes del acta |

## Para el cierre de E1

PAC sin elegir (fiscal excluido de este cotejo) y datos reales del cliente de validación siguen pendientes; el criterio «vender, facturar y cuadrar inventario solo con el sistema» no se puede aceptar sin ellos. P1 debe estar corregido antes de la demo.

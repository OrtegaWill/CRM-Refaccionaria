# Cobertura de 29 CP de especificaciones Aprobadas sin literal con guion (IT-985)

- **Fecha:** 2026-12-26, sobre `origin/main` `d54f16c0a`. Lectura y `git grep`; no se ejecutó nada. Sin FIS (DEC-310).
- **Método:** `git grep -E "CP[-_]<AREA>_<nn>([^0-9]|$)"` en `src` (ojo: con `\b` el guion bajo no corta y falla: `CP_POS_50_…` no sale). Después, por escenario del CP (`09-testing/casos-prueba.md`) en los nombres y cuerpos de `Pruebas/Integracion` y `frontend`.
- **Resultado:** 6 cubiertos con literal `CP_…` (guion bajo), 17 cubiertos con otro nombre, 4 parciales, **2 huecos reales** (sin prueba) y 4 parciales. Ninguno con el literal con guion.

## Tabla (archivos bajo `src/backend/Pruebas/Integracion/` salvo indicación)

| CP | Escenario | Veredicto | Prueba |
|---|---|---|---|
| INV-50 | CP: «Dado un almacén con existencia, cuando intento inactivarlo, entonces se impide» | Cubierto | `Inventarios/RutasDeInventariosPruebas.cs:19` `FR_INV_001_los_almacenes_se_crean_se_editan_con_version_y_se_desactivan_sin_existencia`. Cuerpo (tramo «Con existencia no se desactiva»): `EntradaAsync(…, 1m, 5m)` mete 5 unidades al almacén `MOST` y `PUT /api/v1/inv/almacenes/{id}` con `activo=false` responde `inv.almacen.con_existencia`; el almacén vacío sí se desactiva. Ejerce el CP aunque la prueba también cubra altas y ediciones |
| INV-53 | Bajo el mínimo, sugiere hasta el máximo | Cubierto | `Inventarios/ReposicionPruebas.cs:62` `FR_INV_014_el_resurtido_sugiere_maximo_menos_disponible…` (17 = 20 − 3) |
| POS-50 | Caja con turno abierto, otro no abre | Cubierto (literal `_`) | `Caja/CajaPruebas.cs:28` `CP_POS_50_…` |
| VEN-51 | Cotización vencida | Cubierto (literal `_`) | `Ventas/CotizacionesPruebas.cs:275` y `:338` `CP_VEN_51_…` |
| VEN-52 | Saldo a favor, el más antiguo primero | Cubierto (literal `_`) | `Ventas/AplicarSaldoFavorPruebas.cs:24` `CP_VEN_52_…` |
| COM-50 | Recepción deja registro en historial de costo | Cubierto | `Compras/CorreccionesYDevolucionesPruebas.cs:246` `FR_COM_010_el_historial_de_costo…` (dos recepciones, dos filas) |
| CORE-50 | Asistente inicial; sucursal suspendida rechaza | Cubierto (dos pruebas) | `Transversales/PrimeraConfiguracionPruebas.cs:85` `AC_IT021_2_la_primera_configuracion_crea_organizacion_empresa_sucursal_y_el_administrador…`; `Core/CanalDePeticionesPruebas.cs:320` `IT004_menor_3_una_sucursal_suspendida_no_acepta_operaciones_nuevas…` |
| CRM-01 | Tarea sin fecha/asunto 422 | Cubierto | `Crm/TareasPruebas.cs:17` `P1_AC_CRM_01_…` |
| CRM-02 | Cotización por vencer sin seguimiento | Cubierto (literal `_`) | `Crm/SeguimientoPruebas.cs:24` `P2_AC_CRM_02_CP_CRM_02_…` |
| CRM-03 | CRM sin inventarios | Cubierto | `Crm/TareasPruebas.cs:41` y `Crm/SeguimientoPruebas.cs:128` `P3_AC_CRM_03_…` |
| CRM-50 | Tarea de hoy, luego vencida | Cubierto (literal `_`) | `Crm/TareasPruebas.cs:63` `P4_CP_CRM_50_…` |
| AUT-50 | Aplicación sin revisar con marca «verificar» | Cubierto | `Automotriz/BusquedaPruebas.cs:109` (aserta `verificar` en `:128`) y ficha `:249` (`:277`); ruta real `src/backend/Pruebas/Integracion/Automotriz/BusquedaPruebas.cs` (`git ls-files`) |
| AUT-51 | Referencia cruzada trae equivalentes | Cubierto | `Automotriz/` `BR_AUT_004_la_equivalencia_va_en_los_dos_sentidos_…`; `BR_AUT_003_los_dos_extremos_…_en_los_dos_sentidos` |
| AUT-52 | Parte sin existencia: alternativas y cotizar | Cubierto | `Automotriz/ExistenciaEnRedPruebas.cs:102` `AC_AUT_ER_3_…la_ficha_cotiza` (`accion = cotizar`) y `:176` alternativas con existencia |
| AUT-53 | Unidad sin placa ni serie, identificador interno | **Parcial** | `Taller/DocumentoDeTallerConUnidadPruebas.cs:56` `IT_750_BR_VEN_007_una_orden_sin_placa_ni_VIN_guarda_solo_identificador_y_descripcion`: cierra una orden y comprueba la copia del documento de VEN sin placa ni VIN (solo identificador y descripción). No ejerce el alta de la unidad en TER/AUT sin placa ni serie. `FR_AUT_011_…` (`Automotriz/NavegacionYUnidadPruebas.cs:105`) cubre normalizar y anular placa. E2, FR-AUT-012 |
| CAT-50 | Código interno y de barras únicos | Cubierto | `Catalogo/ConceptosPruebas.cs:38` `BR_CAT_001_…` |
| CAT-51 | Servicio no admite existencias | Cubierto | `Catalogo/ConceptosPruebas.cs:57` `BR_CAT_005_un_servicio_…` |
| CAT-52 | 50 000 productos, búsqueda ≤ 1 s | **Parcial** | `Catalogo/ConceptosPruebas.cs:595` con 10 000; la de 50 000 (`NFR_REN_02_…`) solo con `PLATAFORMA_VOLUMEN_REN=1` |
| TER-01 | Proveedor que es cliente no se duplica | Cubierto | `Terceros/TercerosPruebas.cs:68` `AC_TER_01_…` |
| TER-02 | Unidad conserva historial al cambiar de dueño | Parcial (la matriz lo dice) | `Terceros/UnidadesPruebas.cs:18` `AC_TER_02_…`. La parte de órdenes ya la ejerce `Taller` `AC_TAL_22_BR_TER_004_expediente_por_empresa…` (`Taller/…`, última del archivo de nombres): la matriz puede pasar a Cubierto citándola |
| TER-50 | Contacto principal único | Cubierto | `Terceros/TercerosPruebas.cs:222` `DEC_116_16_…` |
| TER-53 | Unidad repetida muestra la existente | Cubierto | `Terceros/UnidadesPruebas.cs:51` `SPEC_TER_001_8_…` |
| TAL-50 | Cliente nuevo: registro de unidad ligada y seleccionada en la recepción | **Sin prueba** del escenario | Backend: `FR_AUT_011` y `AC_TER_02` prueban la unidad sola. Pantalla: `frontend/aplicacion/src/app/taller/recepcion.ts:205` tiene «Registrar unidad nueva» (navega a `/clientes/unidades`, `:883`); `recepcion.spec.ts` no ejerce el alta ni la selección al volver (`git grep -n "Registrar unidad nueva" -- '*.ts'` solo da `recepcion.ts:205`; ni «unidad nueva» ni «Registrar unidad» aparecen en el spec) |
| TAL-52 | Cita a recepción; cancelada exige motivo | **Sin prueba** | Solo el esquema: `Taller/EsquemaDeTallerPruebas.cs:169` (`ck_tal_cita_cancelada`). Sin ruta ni caso de uso de citas en `src`; OC-21 depende de la respuesta N5 de SPEC-TAL-001 |
| TAL-55 | Recomendación fuera del presupuesto obligatorio; mecánico no asignado no registra | **Parcial** | No asignado: `Taller/PresupuestoBorradorPruebas.cs:273` (404 en `ajena`). Recomendación en expediente: `Taller/ComplementarioYCorreccionPruebas.cs:122` (`AC_TAL_17_CP_TAL_59…`) y `AC_TAL_04_AC_TAL_05_parcial…`; ninguna aserta que una recomendación abierta no entra al presupuesto obligatorio |
| TAL-58 | Rechazo total: Rechazada, sin reservas | Cubierto (literal `_`) | `Taller/AutorizacionClientePruebas.cs:245` `CP_TAL_58_…` |
| TAL-60 | Anticipo se aplica y reduce lo por cobrar | Cubierto | `Taller/CierreTecnicoPruebas.cs:343` `PI_TAL_08_anticipo_menor_que_el_total…` y `CierreTecnicoPruebas.Entrega.cs:134` `AC_TAL_20_…pagada_con_anticipo…` |
| TAL-61 | Reasignación con motivo; el anterior deja de ver la orden | Cubierto (dos pruebas) | `Taller/AsignacionesPruebas.cs:212` `AC4_reasignar_el_mismo_papel_pide_motivo_cierra_la_anterior…`; `AC9_el_mecanico_solo_ve_las_ordenes_donde_tiene_asignacion_vigente…` |
| TAL-67 | Sustituta igual o más barata hereda; más cara no | Cubierto | `Taller/SustitucionYReservasPruebas.cs:156` y `:219` `SPEC_TAL_003_caso_8_…` |

## Fichas propuestas para los huecos (no se escribieron pruebas)

1. **AUT-53 (parcial).** Tipo: integración .NET, **compleja** (identificador, unidad). Archivo: `Pruebas/Integracion/Automotriz/NavegacionYUnidadPruebas.cs`. Caso: `PUT /aut/unidades/{id}/vehiculo` sin `numeroSerie` ni `placa` responde 201, la unidad queda con identificador interno y la respuesta lo dice. Mutaciones: exigir placa o serie; dejar el identificador vacío. Condición: es E2 (FR-AUT-012); programarla cuando se abra esa iteración.
2. **TAL-50 (hueco).** Tipo: pantalla, `frontend/aplicacion/src/app/taller/recepcion.spec.ts`. Caso: con cliente nuevo, «Registrar unidad nueva» lleva al alta; al volver, la unidad queda ligada y seleccionada y habilita «Siguiente». Si hoy no queda seleccionada, es defecto de producto y va a otra ficha. Mutaciones: no seleccionar la unidad devuelta; ligarla a otro cliente.
3. **TAL-52 (hueco).** Bloqueada por OC-21 y la pregunta N5 de SPEC-TAL-001 (¿usa citas?). Sin respuesta no se construye ni se prueba; no abrir ficha. Si sí: integración .NET en `Taller/CitasPruebas.cs` (nuevo): cita de hoy abre recepción con sus datos y queda cumplida; cancelada sin motivo 422. Mutaciones: aceptar cancelación sin motivo; no marcar cumplida.
4. **TAL-55 (parcial).** Una aserción en `Taller/PresupuestoBorradorPruebas.cs`: con un hallazgo `recomendacion` abierto, el presupuesto obligatorio no lo incluye. Mutación: contar recomendaciones como líneas.
5. **CAT-52 (parcial).** Decisión de CI, no de código: correr `PLATAFORMA_VOLUMEN_REN=1` en una corrida programada (hoy solo manual).

## Cambios propuestos a la matriz (no se tocó)

- `09-testing/matriz-trazabilidad.md` no trae fila de cobertura para INV-50/53, COM-50, CORE-50, AUT-50 a 52, TAL-50 a 67: añadirlas con las pruebas de arriba.
- Filas de POS-50, VEN-51, VEN-52 citan los nombres sin el prefijo `CP_` real (p. ej. `AC_VEN003_…` es `CP_VEN_52_AC_VEN003_…`): corregir para que el `git grep` funcione.
- TER-02: pasar a Cubierto citando `AC_TAL_22_BR_TER_004_…`.
- Especificaciones SPEC-AUT-001 (§ pruebas halladas, línea 366) dicen «CP-AUT-50 a 52 sin identificador»: están cubiertos por nombre.

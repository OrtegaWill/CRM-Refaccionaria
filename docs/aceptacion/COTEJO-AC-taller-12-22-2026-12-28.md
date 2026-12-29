# Cotejo de AC-TAL-12 a AC-TAL-22 (taller, segunda mitad) contra las pruebas — IT-1228

Acta **interna**, no es aceptación del cliente ni de Ortega. Fecha: 2026-12-28. `main` leído: `30967f38e`. Solo lectura: no se corrió ninguna prueba; «cubierto» significa que la aserción existe en el código, no que se haya ejecutado aquí. Escenarios: `refaccionarias-platform/docs/02-requirements/criterios-aceptacion.md` §6. La primera mitad (AC-TAL-01 a 11) es el acta de IT-1227 (PR 1011).

Veredictos: **cubierto** = hay una aserción concreta para cada «Entonces» y cada «Y»; **parcial** = falta alguna; **sin prueba** = ninguna.

**Resultado: 11 escenarios; 6 cubiertos, 5 parciales, 0 sin prueba.**

## Dónde corre cada prueba

Rutas relativas a `refaccionarias-platform/src/backend/Pruebas/` (servidor) y `refaccionarias-platform/src/frontend/` (pantallas).

- `Integracion/…`: solo Linux en la CI.
- `Unitarias/…`: Linux y Windows.
- `aplicacion/src/app/taller/*.spec.ts`: `npm test`, con servidor simulado (en un PR listo, Linux y Windows).
- `herramientas/recorrido/taller.mjs` (recorrido de pantalla contra el servidor real): `.github/workflows/recorridos.yml`, cada noche y a pedido; no corre en cada PR. El trabajo «Recorrido: taller» salió en verde en la corrida 52382713187 (2026-12-28).

## 1. Matriz

| AC | Prueba (`archivo:línea`) | Qué se asegura | Veredicto |
|---|---|---|---|
| TAL-12 El documento comercial no se duplica | `Integracion/Taller/CierreTecnicoPruebas.cs:102` `PI_TAL_01_…_AC_TAL_12_…`; `Integracion/Taller/CierreTecnicoPruebas.NuevoCierre.cs:84-85` | «Devuelve el documento existente»: repetido con otra clave, 200 con el mismo documento (`CierreTecnicoPruebas.cs:171`); con otro `cierreId`, el mismo cierre (`:173`); un solo documento, cierre y evento (`:174-176`). | cubierto |
| TAL-13 Se cobra lo consumido neto y la mano de obra | `CierreTecnicoPruebas.cs:102` (2 autorizadas, 2 entregadas, 1 devuelta); `herramientas/recorrido/taller.mjs:363`, `:380` | «Contiene 1 pieza y la mano de obra»: línea de la pieza con cantidad 1 (`CierreTecnicoPruebas.cs:154`), línea de mano de obra (`:155`), total 750 (`:150`). «La línea muestra…»: autorizada 2, consumida 1, a cobrar 1 (`:115`), cobrada 1 (`:157`). **«Presupuestado 2» no se asegura** en este caso. | **parcial** |
| TAL-14 Entrega sin pago | `Integracion/Taller/CierreTecnicoPruebas.Entrega.cs:55` `AC_TAL_14_BR_TAL_013_…`; `Integracion/Taller/CierreTecnicoPruebas.EntregaRevision.cs:70` | «Lo impide»: 428 con `tal.entrega.sin_pago.autorizar` y ninguna entrega (`Entrega.cs:99-102`). «Salvo autorización expresa»: con ella, entregada con saldo y la autorización guardada (`:107-111`); esa autorización no sirve para otra orden ni otro saldo (`EntregaRevision.cs:81`, `:89`). | cubierto |
| TAL-15 Mano de obra bajo el precio mínimo | `Integracion/Taller/PresupuestoEnvioPruebas.cs:106` `AC_TAL_15_CP_TAL_56_…`; `Unitarias/Taller/PresupuestoPruebas.cs:89` | 500 con mínimo 400: a 350, 428 `tal.mano_obra.precio_bajo_minimo.autorizar` por 12.5 % (`PresupuestoEnvioPruebas.cs:141` con `:84-86`) y nada enviado (`:142`). Se pide al **enviar** el presupuesto, no al capturar. **«Con motivo» no se asegura**: el producto marca `MotivoRequerido: true` (`Modulos/Taller/Taller.Aplicacion/EnviarPresupuesto.cs:361`, relativo a `src/backend/`), pero las pruebas de taller siempre aprueban con motivo (`:88`) y no miran `motivoRequerido`. El mecanismo general sí se prueba, con otras acciones (`Integracion/Catalogo/AutorizacionesConNombrePruebas.cs:79`, `:128`). | **parcial** |
| TAL-16 El mismo servicio dos veces | `Integracion/Taller/PresupuestoBorradorPruebas.cs:75` `BR_VEN_004_AC_TAL_16_…` | «Dos líneas separadas»: cuatro líneas, una de refacción y tres del mismo servicio (`:102`). **«Cada una con su técnico» no se asegura**: ninguna integración guarda una línea con un técnico válido (solo el rechazo de uno ajeno, `:183`). La pantalla asegura el `tecnicoId` que *envía* (`aplicacion/src/app/taller/presupuesto.spec.ts:313-330`). | **parcial** |
| TAL-17 Trabajo adicional | `Integracion/Taller/ComplementarioYCorreccionPruebas.cs:122` `AC_TAL_17_CP_TAL_59_…` | Orden en proceso (`:141`); la refacción del complementario sin autorizar: entrega 422 `BR-TAL-003` (`:160-161`) y sin reserva (`:162`). La línea se captura directa: la prueba no registra el hallazgo del «Cuando». | cubierto |
| TAL-18 Control de calidad independiente | `Integracion/Taller/CalidadPruebas.cs:84` `AC_TAL_18_…`; `Integracion/Taller/CalidadConParametroDelEjecutorPruebas.cs:126-128` | Quien ejecutó recibe 422 `BR-TAL-018` (`CalidadPruebas.cs:94-95`) y no queda control (`:104`); con el parámetro por defecto, sin efecto en control ni bitácora (`CalidadConParametroDelEjecutorPruebas.cs:126-128`). | cubierto |
| TAL-19 Cancelación con reservas | `Integracion/Taller/CancelarOrdenPruebas.cs:251` (2 reservadas, nada entregado) y `:136` `AC_TAL_19_…`; `Integracion/Taller/RecorridosDeEjemploPruebas.cs:588` | «Las reservas se liberan»: ninguna activa (`CancelarOrdenPruebas.cs:262`, `:179`). «El disponible vuelve»: tras cancelar, existencia y reservado en INV, con reservado 0 (`RecorridosDeEjemploPruebas.cs:588`). Con nada entregado (`:251`) no se compara la existencia ni el reservado: se cubre juntando ambas. | cubierto |
| TAL-20 La garantía nace en la entrega | `Unitarias/Taller/EntregaPruebas.cs:36`; `Unitarias/Taller/ReingresosYGarantiasPruebas.cs:30`; `CierreTecnicoPruebas.Entrega.cs:134` `AC_TAL_20_…`; `Integracion/Taller/CierreTecnicoPruebas.Reingreso.cs:157`; `Integracion/Taller/TableroYExpedientePruebas.cs:194` | «Activa hasta el día 31»: desde el día 1, hasta el 31 (`EntregaPruebas.cs:38-39`); el día final cuenta y el siguiente no (`ReingresosYGarantiasPruebas.cs:33-34`); al entregar, `desde + 30` (`Entrega.cs:162-167`) y activa (`Reingreso.cs:192`). «Se ve en el expediente»: `TableroYExpedientePruebas.cs:293` (la garantía se siembra por SQL, no sale de una entrega). **En curso:** IT-1206 (PR 1000, abierto) cambia la consulta de garantías. | cubierto |
| TAL-21 Tablero del taller | `TableroYExpedientePruebas.cs:54` `SPEC_TAL_001_tablero_…`; `Unitarias/Taller/TableroPruebas.cs:31`; `aplicacion/src/app/taller/tablero.spec.ts:76` | Columnas por estado abierto (`TableroYExpedientePruebas.cs:94-96`, `:128-131`); folio (`:97`), técnico (`:107-108`), bahía (`:109`), cliente (`:110`), unidad (`:111`). Vencida resaltada: alerta `retraso` (`:100`) y texto «Retrasada» (`tablero.spec.ts:87`). **La fecha prometida de la tarjeta no se asegura** ni en el servidor ni en la pantalla (el dato simulado la trae nula, `tablero.spec.ts:20`). | **parcial** |
| TAL-22 El expediente incluye lo recomendado y no autorizado | `TableroYExpedientePruebas.cs:194` `AC_TAL_22_…`; `Integracion/Taller/AutorizacionClientePruebas.cs:163` | El expediente lista la recomendación abierta y no la descartada (`TableroYExpedientePruebas.cs:292`); rechazar una línea crea una recomendación con origen «rechazo» (`AutorizacionClientePruebas.cs:163`). **Las dos mitades no se unen:** la del expediente se siembra por SQL con origen «diagnostico», en una orden no entregada; ninguna prueba consulta el expediente tras un rechazo y una entrega. | **parcial** |

## 2. Huecos por gravedad

1. **AC-TAL-15 (dinero y autorización)**: no leí ninguna aserción que detectara que la autorización bajo el mínimo dejara de exigir motivo (no se probó la mutación).
2. **AC-TAL-13 (dinero)**: de las cuatro cantidades de la línea (BR-TAL-019), falta asegurar la presupuestada en el caso del escenario. Riesgo bajo: lo cobrado sí se asegura.
3. **AC-TAL-22 (seguimiento comercial)**: si el expediente dejara fuera las recomendaciones de origen «rechazo», las pruebas leídas no lo verían; es justo el caso del escenario.
4. **AC-TAL-16 (responsable del trabajo)**: el técnico por línea no se asegura que se guarde.
5. **AC-TAL-21 (operación)**: la fecha prometida podría dejar de viajar o de pintarse sin que falle una prueba.

## 3. Fichas propuestas (sin escribir)

- F1 (TAL-15): 428 con `motivoRequerido` y aprobación sin motivo rechazada, en `Integracion/Taller/PresupuestoEnvioPruebas.cs`.
- F2 (TAL-13): leer por `GET …/lineas` presupuestada 2, autorizada 2, consumida 1 y cobrada 1 tras cerrar, en `Integracion/Taller/CierreTecnicoPruebas.cs`.
- F3 (TAL-22): línea rechazada por el cliente, orden entregada y recomendación en el expediente, en `Integracion/Taller/TableroYExpedientePruebas.cs`.
- F4 (TAL-16): dos líneas del mismo servicio con técnicos distintos, releídas, en `Integracion/Taller/PresupuestoBorradorPruebas.cs`.
- F5 (TAL-21): `fechaPrometida` de la tarjeta en `Integracion/Taller/TableroYExpedientePruebas.cs`, y los datos de la tarjeta pintados en `aplicacion/src/app/taller/tablero.spec.ts`.

## 4. Lo que se prueba por la interfaz

- TAL-12 y 13: recorrido de pantalla contra el servidor real, un solo documento y total con 1 pieza y mano de obra (`taller.mjs:363-383`).
- TAL-14: la pantalla pasa por el 428 y repite la captura (`aplicacion/src/app/taller/entrega.spec.ts:355`).
- TAL-16: técnico elegido en el envío (`presupuesto.spec.ts:313`).
- TAL-18: el 422 `BR-TAL-018` se muestra (`calidad.spec.ts:251`).
- TAL-20: garantías otorgadas al entregar (`entrega.spec.ts:355`) y en el expediente (`expediente.spec.ts:94`).
- TAL-21: tablero, alertas y filtros (`tablero.spec.ts:76`, `:146`).
- TAL-22: «Recomendaciones pendientes» en el expediente (`expediente.spec.ts:94`) y las de órdenes anteriores (`recomendaciones-anteriores.spec.ts:43-48`).

Las de `*.spec.ts` usan servidor simulado: no sustituyen a las de la API.

## 5. Diferencias con documentos previos

- `09-testing/matriz-trazabilidad.md` está atrasada en tres renglones: dice `CP-TAL-11` a `CP-TAL-13` sin prueba, y deja sin iteración ni archivo FR-TAL-043 (CP-TAL-20) y FR-TAL-045 (CP-TAL-21). Hoy hay pruebas para ellos.
- `09-testing/casos-prueba.md` marca CP-TAL-12 a 22 como «Integración y aceptación»: aquí solo se revisa la automatización; la aceptación sigue pendiente y es humana.
- `COTEJO-rutas-tal-2026-12-26.md` cotejó permisos e idempotencia de las rutas, no estos criterios: no se contradicen.
- AC-TAL-13 y AC-TAL-21 no tienen prueba con su número en el nombre: buscar por nombre no basta.

# Cotejo de AC-TAL-01 a AC-TAL-11 (taller, primera mitad) contra las pruebas — IT-1227

Acta **interna**, no es aceptación del cliente ni de Ortega. Fecha: 2026-12-28. `main` leído: `f93f1f763`. Solo lectura: no se corrió ninguna prueba; «cubierto» significa que la aserción existe en el código, no que se haya ejecutado aquí. Escenarios: `refaccionarias-platform/docs/02-requirements/criterios-aceptacion.md` §6.

Veredictos: **cubierto** = hay una aserción concreta para cada «Entonces» y cada «Y»; **parcial** = falta alguna; **sin prueba** = ninguna.

**Resultado: 11 escenarios; 5 cubiertos, 6 parciales, 0 sin prueba.**

## Dónde corre cada prueba

Rutas relativas a `refaccionarias-platform/src/backend/Pruebas/` (servidor) y `refaccionarias-platform/src/frontend/` (pantallas).

- `Integracion/…`: solo Linux en la CI (grupos según el cambio en PR; batería completa diaria).
- `Unitarias/…`: Linux y Windows.
- `aplicacion/src/app/taller/*.spec.ts`: `npm test`, con servidor simulado.
- `herramientas/recorrido/taller.mjs` (recorrido de pantalla contra el servidor real): `.github/workflows/recorridos.yml`, cada noche y a pedido; no corre en cada PR. El trabajo «taller» salió en verde en las corridas 52377866705 y 52382713187 (2026-12-28).

## 1. Matriz

| AC | Prueba (`archivo:línea`) | Qué se asegura | Veredicto |
|---|---|---|---|
| TAL-01 Recepción con datos mínimos | `Integracion/Taller/AbrirOrdenPruebas.cs:20` `AC_TAL_01_…` | Folio `S1S-000001` (`:29`), estado recibida (`:30`, `:38`), quien recibe (`:33`). **Fecha y hora**: ninguna aserción del valor de la recepción. | **parcial** |
| TAL-02 Campo obligatorio configurado | `AbrirOrdenPruebas.cs:43` `AC_TAL_02_BR_TAL_020_…` | Campos obligatorios por tipo de unidad (`:47`); 422 `BR-TAL-020` (`:53-54`), campo faltante en `detalle` (`:55`), no se abre orden (`:56-57`). | cubierto |
| TAL-03 Transición no permitida | `Unitarias/Taller/TransicionesDeOrdenPruebas.cs:59` `AC_TAL_03_cambiar_estado_acepta_exactamente_…` | Todos los pares de estados, incluido recibida → lista para entrega: fuera de la tabla rechaza `tal.orden.transicion_invalida` (`:76`), estado sin cambio (`:77`), sin eventos (`:78`). Nivel dominio; no se intenta por HTTP desde «recibida». | cubierto |
| TAL-04 Evidencia de la autorización | `Integracion/Taller/AutorizacionClientePruebas.cs:105` `AC_TAL_04_AC_TAL_05_…` | Líneas autorizadas y rechazada (`:150-151`, `:159-160`), recomendación por el rechazo (`:163`). **No se asegura lo guardado de quién autorizó, fecha y hora, medio ni versión del presupuesto.** La pantalla asegura lo que *envía* (`aplicacion/src/app/taller/autorizacion.spec.ts:103-114`), no lo que se guarda. | **parcial** |
| TAL-05 Reserva al autorizar | `AutorizacionClientePruebas.cs:154-157`; `Integracion/Taller/RecorridosDeEjemploPruebas.cs:312` | Reserva activa de 2 (`:155`), sin movimientos (`:157`); existencia y reservado en el recorrido (`:312`; recorrido de pantalla `taller.mjs:305-307`). **«Disponible 3» no se asegura** en ninguna prueba de taller. | **parcial** |
| TAL-06 No se surte lo no autorizado | `Integracion/Taller/EntregaDeRefaccionNoAutorizadaPruebas.cs:146` `PS_29_BR_TAL_003_…`; `Integracion/Taller/SurtirSinAutorizacionPruebas.cs:20` `PI_TAL_04_…` | 422 `BR-TAL-003` para línea propuesta, rechazada y cancelada (`:176-180`), sin salida ni entrega (`:181-182`); control con la autorizada (`:186-188`). | cubierto |
| TAL-07 La salida ocurre al entregar | `RecorridosDeEjemploPruebas.cs:323-330`; `Integracion/Taller/SurtidoDeRefaccionesPruebas.cs:128`; `herramientas/recorrido/taller.mjs:321-324`, `:435` | Existencia 5 − 2 = 3 y reservado 0 (`taller.mjs:322-323`), salida por consumo de 2 (`taller.mjs:435`). La referencia a la línea queda en la entrega: entregas de la línea (`SurtidoDeRefaccionesPruebas.cs:187-189`) con su movimiento (`:176`). | cubierto |
| TAL-08 No se entrega más de lo autorizado | `SurtidoDeRefaccionesPruebas.cs:165-169` | Rechazo `BR-TAL-008` (`:168`) con pendiente 0 (`:169`). **«Indica que requiere una nueva autorización»**: el mensaje existe (`Taller.Dominio/ErroresTaller.cs:291`, `surtido.mensajes.ts:7-8`) pero ninguna prueba asegura su texto. | **parcial** |
| TAL-09 Devolución de sobrante | `SurtidoDeRefaccionesPruebas.cs:241` `AC_TAL_08_devolver_…` (el nombre lleva otro número) | Consumida baja en 1 (`:265`), existencia vuelve en 1 (`:268`), entrada `entrada_devolucion_taller` con `compensa_a_id` **no nulo** (`:279`). No se asegura que ese identificador sea **el de la salida original**. | **parcial** |
| TAL-10 El cobro no descuenta inventario | `Integracion/Taller/CierreTecnicoPruebas.cs:144-156`; `RecorridosDeEjemploPruebas.cs:378-387`; `taller.mjs:385-394`, `:427-436` | Cierre y cobro sin movimientos nuevos; existencia igual (3 en `RecorridosDeEjemploPruebas.cs:380`); solo salida y devolución ligadas a la orden. En integración el cobro se aplica por el contrato de VEN; **el cobro real en caja solo lo ejerce el recorrido nocturno** (`taller.mjs:385-398`). | cubierto |
| TAL-11 No se cierra con pendientes | `CierreTecnicoPruebas.cs:237` `AC_TAL_11_…`; `Unitarias/Taller/CierrePruebas.cs:32` | No cierra (`CierreTecnicoPruebas.cs:247-250`), pero con «calidad sin aprobar» y «complementario pendiente». La unitaria prueba «reservas vivas» (`CierrePruebas.cs:37`) y «actividades abiertas» (`:36`) **por separado**. Ninguna integración produce `reservas-vivas`: la consulta a INV (`Taller.Aplicacion/CierreTecnico.cs:429-431`) no se ejercita en su rama positiva. | **parcial** |

## 2. Huecos por gravedad

1. **AC-TAL-11 (inventario)**: si la consulta de reservas vivas fallara en silencio, el cierre técnico procedería con piezas apartadas y ninguna prueba lo detectaría.
2. **AC-TAL-04 (evidencia de la autorización, BR-TAL-004)**: quién autorizó, cuándo, por qué medio y sobre qué versión es la prueba ante una reclamación de cobro, y no se asegura que se guarde.
3. **AC-TAL-09 (trazabilidad de inventario)**: no se verifica que la entrada compense la salida correcta.
4. **AC-TAL-05 (bajo)**: «lo disponible» no se asegura desde taller.
5. **AC-TAL-08 (bajo)**: falta asegurar el aviso de nueva autorización.
6. **AC-TAL-01 (bajo)**: falta asegurar fecha y hora de la recepción.

## 3. Fichas propuestas (sin escribir)

- F1: orden con una reserva viva y una actividad sin terminar → cierre 422 con las dos condiciones, por HTTP, en `Integracion/Taller/CierreTecnicoPruebas.cs`.
- F2: tras autorizar, leer `autorizo`, `medio`, fecha/hora y versión (consulta de autorizaciones) en `Integracion/Taller/AutorizacionClientePruebas.cs`.
- F3: `compensa_a_id` igual al movimiento de la entrega original, en `Integracion/Taller/SurtidoDeRefaccionesPruebas.cs`.
- F4: disponible = existencia − reservado tras autorizar, en `AutorizacionClientePruebas.cs`.
- F5: el panel de surtido muestra el mensaje de `BR-TAL-008`, en `aplicacion/src/app/taller/surtido.spec.ts`.
- F6: `recepcion` con fecha y hora en la respuesta de apertura, en `Integracion/Taller/AbrirOrdenPruebas.cs`.

## 4. Lo que se prueba por la interfaz

- TAL-04: cuerpo que envía la pantalla (`autorizacion.spec.ts:96-114`, servidor simulado).
- TAL-05, 07 y 10: recorrido de pantalla contra el servidor real (`taller.mjs:305-307`, `:321-324`, `:385-398`).
- TAL-11: la pantalla bloquea «Cerrar» y lista lo pendiente, con servidor simulado (`aplicacion/src/app/taller/cierre.spec.ts:149-168`).

## 5. Diferencias con documentos previos

- `COTEJO-rutas-tal-2026-12-26.md` cotejó permisos e idempotencia de las rutas, no estos criterios: no se contradicen.
- `09-testing/casos-prueba.md` marca CP-TAL-01 a 10 como «Integración y aceptación»: aquí solo se revisa la integración; la aceptación sigue pendiente y es humana.
- Los nombres de prueba no siempre coinciden con el número del criterio (`AC_TAL_08_devolver_…` cubre AC-TAL-09): buscar por nombre no basta para dar un criterio por cubierto.

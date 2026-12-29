# Cotejo de AC-INV-01 a 14 y AC-COM-01 contra las pruebas (IT-1225)

Acta interna de lectura (no es aceptación de Ortega ni del cliente). Hecha el 2026-12-28 sobre `main` `30967f38e`. No se corrió ninguna prueba: se leyeron las aserciones. Escenarios: `refaccionarias-platform/docs/02-requirements/criterios-aceptacion.md` §3.

**Cubierto** = hay una aserción concreta sobre el resultado de cada «Entonces» y cada «Y» (puede estar repartida en varias pruebas que arman el mismo caso); **Parcial** = falta alguno; **Sin prueba** = ninguna. Rutas relativas a `refaccionarias-platform/src/backend/Pruebas/Integracion/`; las que empiezan con `aplicacion/` o `ventas/`, a `refaccionarias-platform/src/frontend/aplicacion/` o a su `src/app/`; `Arquitectura/`, a `src/backend/Pruebas/`. Las cifras de las pruebas no siempre son las del ejemplo.

**Dónde corren.** Integración .NET (MySQL en contenedor): solo Linux en la CI (`.github/workflows/backend.yml:209-238`); el trabajo de Windows del servidor corre compilación, unitarias y arquitectura (`backend.yml:296-312`). Pruebas de pantalla: Linux, y además Windows con el PR «listo» (`frontend.yml:40`).

**Totales: 15 escenarios; 12 cubiertos, 3 parciales (AC-INV-01, 06 y 14), 0 sin prueba.**

## 1. Tabla

| Escenario | Prueba | Aserciones por «Entonces» / «Y» | Ejecutor | Veredicto |
|---|---|---|---|---|
| AC-INV-01 un movimiento no se edita | `Inventarios/LibroDeMovimientosPruebas.cs:255` y `:226`; `Inventarios/CompensacionPorParDeTiposPruebas.cs:32`; `Compras/CorreccionesYDevolucionesPruebas.cs:43`; `Arquitectura/InmutabilidadDeMovimientosPruebas.cs:70` | «Compensatorio de salida que referencia al original»: la entrada sí admite salida (`CompensacionPorParDeTiposPruebas.cs:64-65`, sin mirar la referencia); la corrección de recepción deja una salida con `compensa_a_id` no nulo (`CorreccionesYDevolucionesPruebas.cs:79`, sin compararlo con la entrada). La referencia al original solo se compara en el sentido contrario, salida compensada con entrada (`LibroDeMovimientosPruebas.cs:268`). «El original no cambió»: no se relee la fila; lo garantizan el 405 de `PUT/PATCH/DELETE` (`:248-249`) y la regla de arquitectura de solo leer o insertar | Linux; arquitectura, además Windows | **Parcial** |
| AC-INV-02 saldo = movimientos | `Inventarios/PropiedadDelLibroConTraspasosPruebas.cs:21` `AC_INV_02_…` | Cada saldo igual a la suma de sus movimientos tras una corrida al azar y concurrente: `:126-128` | Linux | **Cubierto** |
| AC-INV-03 la reserva no baja la existencia | `Inventarios/ReservasYNegativosPruebas.cs:34` | Existencia 10, reservado 4, disponible 6: `:44`, `:45`, `:48` | Linux | **Cubierto** |
| AC-INV-04 última pieza a la vez | `Ventas/ConcurrenciaYAtomicidadDeVentaPruebas.cs:17` (30 ventas simultáneas) | Una se confirma: `:31`. Las demás reciben el faltante: `:32-39`. Existencia final 0: `:41` | Linux | **Cubierto** |
| AC-INV-05 misma solicitud no descuenta dos veces | `Ventas/ConfirmacionDeVentaPruebas.cs:100`; `Ventas/ConfirmacionSimultaneaDeVentaPruebas.cs:25` | Devuelve la venta ya registrada: `ConfirmacionDeVentaPruebas.cs:114-118`. Una sola salida de 2: `:140-141` | Linux | **Cubierto** |
| AC-INV-06 venta en negativo apagada | `Ventas/AutorizacionesYReglasDeVentaPruebas.cs:278`; `Inventarios/ReservasYNegativosPruebas.cs:296` | Por la API no se ofrece autorizar: `AutorizacionesYReglasDeVentaPruebas.cs:301-303` (422 `BR-INV-006`, ninguna autorización). **La pantalla de venta sí ofrece la opción** «Vender sin existencia (pide autorización)» sin mirar el parámetro (`ventas/dialogos-venta.ts:350-354`; el servidor la rechaza después; `docs/guia-de-prueba.md:534`). En existencias (movimiento manual) no se ofrece: `aplicacion/src/app/inventarios/existencias.spec.ts:216` | Linux; pantalla | **Parcial** |
| AC-INV-07 diferencia de conteo | `Inventarios/ConteosPruebas.cs:42` `AC_INV_07_…` y `:273` | Ajuste de −2: `:288`. Con folio y referencia al conteo (con diferencia +2): `:98`, `:109-110`. Quien contó no autoriza: `:91-92` | Linux | **Cubierto** (repartido) |
| AC-INV-08 mercancía en tránsito | `Inventarios/TraspasosPruebas.cs:54` | Origen baja: `:74`. En tránsito: `:81`. Disponible del destino sin cambio: `:83` | Linux | **Cubierto** |
| AC-INV-09 costo promedio | `Compras/ComprasPruebas.cs:18`; `Ventas/ConfirmacionDeVentaPruebas.cs:151` | Promedio 110: `ComprasPruebas.cs:31`. El costo de la venta anterior no cambia tras otra entrada: `ConfirmacionDeVentaPruebas.cs:166`, `:170`, `:174` | Linux | **Cubierto** |
| AC-INV-10 venta después de contar | `Inventarios/ConteosCortePruebas.cs:90` `AC_INV_10_…` | Diferencia 0: `:103`. Existencia 8: `:105` | Linux | **Cubierto** |
| AC-INV-11 verificar y recalcular | `Inventarios/VerificacionSaldosPruebas.cs:120` `AC_INV_11_…`; `aplicacion/src/app/inventarios/verificacion.spec.ts:136` y `:199` | Guardado 12, movimientos 10: `VerificacionSaldosPruebas.cs:138-139`; en pantalla `verificacion.spec.ts:139`. Saldo 10 y movimientos igual: `:155`, `:158`. Bitácora con quién, motivo, 12 y 10: `:160-162` (el «cuándo» es la fecha de la fila, sin aserción propia) | Linux; pantalla | **Cubierto** |
| AC-INV-12 traspaso entre sucursales | `Inventarios/ExtremoAExtremoRedPruebas.cs:203`; `Inventarios/TraspasosRedPruebas.cs:143`; `Inventarios/RecepcionRedPruebas.cs:300`; `Sincronizacion/Central/TraspasoEnRedConDosBasesPruebas.cs:147` y `:187` | Sale de A, entra en B y nada en tránsito: `ExtremoAExtremoRedPruebas.cs:218-220` (con 10 iniciales, A queda en 5 y B en 5). Relevo por el central: `TraspasoEnRedConDosBasesPruebas.cs:155-161`, `:203-214`. Mismo folio: `TraspasosRedPruebas.cs:160` (en el documento entrante, no en el movimiento). El evento repetido no duplica: `:151-154`; la recepción repetida, `RecepcionRedPruebas.cs:312-324` | Linux | **Cubierto** (repartido) |
| AC-INV-13 se conserva lo enviado | `Inventarios/ExtremoAExtremoRedPruebas.cs:141`; `Inventarios/CierreRedPruebas.cs:481` | Origen + tránsito + destino + dañado + perdido = lo que había: `ExtremoAExtremoRedPruebas.cs:157`, `:177` (fórmula en `:103`), `CierreRedPruebas.cs:490-491`. Entrada al costo de salida: `ExtremoAExtremoRedPruebas.cs:188` | Linux | **Cubierto** |
| AC-INV-14 existencia en red | `Inventarios/ExistenciaRedPruebas.cs:138` `AC_INV_14_8_…`; `aplicacion/src/app/inventarios/existencia-red.spec.ts:71` | Sin costos ni la propia: `ExistenciaRedPruebas.cs:160-161`, `:172`. Fecha de corte: `:158`, con **una sola** sucursal ajena. «Dos sucursales, una de hace minutos y otra del día anterior»: solo en pantalla y con respuesta simulada (`existencia-red.spec.ts:78-82`). La prueba de volumen con 5 sucursales está apagada en la CI (`ExistenciaRedVolumenPruebas.cs`) | Linux; pantalla | **Parcial** |
| AC-COM-01 recepción parcial | `Compras/CriteriosLiteralesE1ComprasPruebas.cs:14` `AC_COM_01_…` | Entran 12 y quedan 8: `:23-24`. Las 9 piden autorización: `:29-34` (y con ella entran, `:44-46`) | Linux | **Cubierto** |

## 2. Huecos por gravedad

**Inventario (ningún hueco de dinero ni de seguridad)**

1. **AC-INV-06:** la venta de mostrador ofrece «pide autorización» con el parámetro apagado. El servidor no la concede, así que no sale mercancía; falta decidir si la pantalla debe ocultar la opción o si el criterio se cumple con la respuesta del servidor (SPEC-VEN-001 §6.1, paso 7 del orden de evaluación, lo lee así).
2. **AC-INV-01:** nada asevera que la salida compensatoria de una entrada apunte a esa entrada, ni que la fila original quede igual. Además, por decisión de SPEC-INV-001 no hay ruta HTTP para compensar: el almacenista corrige un movimiento manual con un ajuste, que no referencia al original; el «Cuando» del criterio solo existe hoy para recepciones de compra.

**Baja**

3. **AC-INV-14:** ninguna prueba del servidor que corra en la CI devuelve dos sucursales ajenas con fechas distintas.

## 3. Fichas propuestas (una línea, sin escribir)

1. Decisión sobre la opción de la pantalla; si se oculta, caso en `ventas/venta-mostrador.spec.ts` con el parámetro apagado (antes, pregunta para el coordinador).
2. Entrada de 10, compensarla entera, aseverar `compensa_a_id` = la entrada y la fila original idéntica: `Inventarios/LibroDeMovimientosPruebas.cs`.
3. Dos sucursales con cortes de hace minutos y de ayer en la misma consulta: `Inventarios/ExistenciaRedPruebas.cs`.

## 4. Lo que se prueba por la interfaz

Ningún escenario depende solo de la interfaz. La interfaz complementa AC-INV-11 («la pantalla muestra la diferencia») y AC-INV-14; en AC-INV-06 es donde está el hueco. No se cotejaron las pruebas de pantalla de los demás escenarios.

## 5. Aviso sobre la matriz de trazabilidad

`refaccionarias-platform/docs/09-testing/matriz-trazabilidad.md` da AC-INV-01 y 06 por «Cubierto» y no tiene fila de cotejo para AC-INV-12 a 14; esta acta deja 01, 06 y 14 en parcial. No se editó: está fuera de la reserva.

## Cómo se hizo

`git grep` de `AC_(INV|COM)_nn` y `AC-…` en `refaccionarias-platform/src`, la tabla de criterios de la matriz y lectura de las aserciones de cada prueba citada. Los números de línea son de `main` `30967f38e`.

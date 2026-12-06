# Estado del cierre de E1 contra `main` (corte 2026-12-06, `0b654717`)

Contrasta `guion-demo-e1.md` y `pendientes-para-cerrar.md` (corte del 05-dic, sobre `cd0dd43b`) con `main`: `git log`, código,
fichas IT-343 a IT-386 y `registro-decisiones.md` (hasta DEC-234). **No se compiló, no se corrió nada y no se recorrió en pantalla.**
Es solo lectura: no acepta nada. El campo «Estado» de varias fichas quedó atrasado («En curso»); aquí manda `git log`.
Rutas: `A/` = `refaccionarias-platform/src/frontend/aplicacion/src/app/`, `B/` = `refaccionarias-platform/src/backend/`.
Marca **[N]** = depende de decisión del negocio; **[D]** = depende de datos o equipo reales (no se inventan aquí).

## 1. Guion de demostración: ¿soportado hoy?

Soportado = la pantalla o ruta existe en `main`; si el paso funciona con las cifras del guion solo lo dice la demo.

| Min | Paso | Estado | Dónde (archivo:línea) |
|---|---|---|---|
| 0:00 | Caja, Mi turno, abrir turno | Soportado | `A/ventas/rutas.ts:75` (Mi turno), `A/ventas/turno-actual.ts:210` |
| 0:30 | Venta de contado F2, F9, efectivo, cambio | Soportado | `A/ventas/venta-mostrador.ts:992` (F2), `:1016` (F9) |
| 1:30 | Venta a crédito (F3, Alt+C) | Soportado; IT-353 liga la autorización al cliente | `A/ventas/venta-mostrador.ts:998`, `:584`, `:1025` |
| 2:30 | Abono, «Cobrar abono» | Soportado; IT-359 bloquea un segundo abono sin respuesta (PR 212) | `A/credito/abono-formulario.ts:364`, `:466`; `A/credito/abonos.ts:77` |
| 3:30 | Devolución desde Documentos con autorización | Soportado; IT-349/350 amarran almacén y destino | `A/ventas/documentos.ts:458`, `A/ventas/devolucion-panel.ts:443` |
| 5:00 | Conteo a ciegas, captura | Soportado (IT-356, PR 210) | `A/inventarios/rutas.ts:86`, `conteo-nuevo.ts:85`, `conteo-detalle.ts:226`, `:343`, `:85` |
| 6:00 | Venta con el conteo abierto | Soportado | misma pantalla de venta |
| 6:45 | Cerrar conteo: corte por línea, diferencia −1 | Soportado: movimientos desde la captura de cada línea (H-46, DEC-226) | `A/inventarios/conteo-detalle.ts:92`, `:414`, `:448`; `catalogo-api.md:201` |
| 7:15 | Otra persona autoriza diferencias, queda 44 | Soportado; autoriza quien no contó | `A/inventarios/conteo-detalle.ts:95`, `:473` |
| 8:00 | Cerrar turno, esperado 832.00 | Soportado; IT-348 corrige Enter y avisos | `A/ventas/turno-actual.ts:134`, `:378`; `turno-dialogos.ts:681` |
| 9:00 | Reportes: ventas y existencias | Soportado | `B/Modulos/Reportes/Reportes.Dominio/` (`ventas` línea 27; `existencias` `ReportesDeInventarioDefinidos.cs:36`); `A/reportes/rutas.ts:12` |
| 9:00 | Historial y saldo del cliente (248.00 / 4,752.00) | **Parcial**: Terceros trae `ficha-historial` (`A/terceros/tercero-ficha.ts:217`); saldo y disponible se ven en Crédito (`A/credito/linea-credito.ts`, `estado-cuenta.ts`), no confirmado que el historial los muestre |
| Extra | Reversa de abono convertido en saldo a favor | Soportado: IT-355 (regla) e IT-358 (texto, PR 210); `finanzas.mensajes.ts:27`. Necesita motivo de reversa dado de alta **[D]** | `A/credito/abonos.ts:138` |

Antes de la demo (no está en los 10 minutos):

| Requisito del guion | Estado hoy |
|---|---|
| Paquete desde `70f91307` o posterior | Cualquier `main` actual lo incluye (IT-355, IT-356). **El paquete hay que construirlo de nuevo** (artefactos vencen); el guion citaba la corrida 47566452486 sin terminar. **[D]** |
| Tienda de prueba (catálogo, cliente, existencias, usuarios) | Datos ficticios de `docs/guia-de-prueba.md`; se cargan a mano. **[D]** |
| Aviso: repetir conteos cerrados con la regla anterior | Sigue siendo aviso a quien actualice una instalación (IT-356) |
| Marca «DOCUMENTO DE PRUEBA» en comprobantes (H-06) | Nueva desde IT-360 P-10b: el comprobante de la demo la llevará |
| Retiros de caja con autorización (H-05) | Nueva desde IT-380 (DEC-234): no está en el guion, pero afecta a quien intente un retiro en la demo |

Lo que el guion ya declaraba que no muestra y cambió: «sin integrar al corte» (PR 210, 211, IT-359) **ya está integrado**; H-40 (ver y
recalcular saldos) **ya está programado** (IT-371 servidor, IT-377 pantalla `A/inventarios/rutas.ts:42`); H-28 (rol cliente) **ya está**
(IT-366). Siguen fuera: facturación apagada (`guia-de-prueba.md:574`), equipo real (H-07) **[D]** y la demo sin recorrer.

## 2. Fichas P-01 a P-24

«Integrada» = fusionada en `main` (PR citado) salvo que se diga otra cosa.

| Ficha | Qué era | Estado | Iteración / PR |
|---|---|---|---|
| P-01 | Enmienda H-40 | Integrada | `docs/enmiendas/propuesta-H-40.md`; DEC-232, SC-028 (`bdde0d48`) |
| P-02 | H-40 servidor | Integrada | IT-371, PR 227 |
| P-03 | H-40 pantalla | Integrada | IT-377, PR 230 |
| P-04 | H-28 rol cliente | Integrada | IT-366, PR 222 |
| P-05 | H-29 permiso limitado | Integrada (`ter.tercero.editar_contacto`) | IT-383, PR 235 |
| P-06 | H-31 cantidad de 8 dígitos | Integrada | IT-367, PR 220 |
| P-07 | H-32 más de 2 decimales | Integrada | IT-373, PR 226 |
| P-08 | H-19 último costo | Integrada | IT-361, PR 214 |
| P-09 | H-23 saldos iniciales con FIN apagado | Integrada | IT-362, PR 217 |
| P-10a | H-05 retiros con autorización | Integrada, con decisión del coordinador (DEC-234, delegada en DEC-233). **[N]** pendiente de confirmar por el dueño | IT-380, PR 234 |
| P-10b | H-06 comprobante de prueba | Integrada | IT-360, PR 213 |
| P-11 | Pruebas frágiles F-1 y F-2 (volumen CRM) | **Abierta**: `VolumenDeCrmPruebas.cs:75,86` sigue con `UTC_DATE()` y `:36` una sola medición; sin ficha entre IT-343 y IT-386 | ninguna |
| P-12 | C1 índice de conceptos y filtro de existencias | Integrada; el filtro de texto **no** se mejoró (sin mejora medible) | IT-381, PR 232 |
| P-12b | C2 precios por lote | Integrada | IT-384, PR 236 |
| P-13 | C3 consulta de números | Integrada | IT-363, PR 218 |
| P-14 | C4 lista de turnos | Integrada | IT-376, PR 229 |
| P-15 | C5 cartera con índices | Integrada | IT-369, PR 224 |
| P-16 | H-37 reserva en el movimiento | Integrada en `main` (revisión PASA), sin merge de PR: commits directos | IT-386 (`d8d8dcef`, `0b654717`) |
| P-17 | Controles del guion previo | Integrada | IT-370, PR 223 |
| P-18 | Diálogo cerrado en vuelo | Integrada (y su seguimiento) | IT-365, PR 219; IT-379, PR 228 |
| P-19 | Mensajes de todos los códigos de error | Integrada | IT-382, PR 231 |
| P-20 y P-21 | Ayudas de prueba: respuesta perdida, otra sucursal | Integradas | IT-368, PR 233 |
| P-22 | Decimales y formatos | Integrada (junto con P-17) | IT-370, PR 223 |
| P-23 | Pruebas frágiles F-3 a F-5 | Integrada | IT-364, PR 221 |
| P-24 | Textos de `catalogo-api.md` | Integrada (los de IT-356/357 y saldos iniciales); la idempotencia H-34 se ajustó en IT-378 e IT-385 | IT-374 (`f4439ccc`, commit directo); IT-378 (`18fbb358`) |

Resumen: todas integradas salvo **P-11**.

## 3. Otros pendientes de `pendientes-para-cerrar.md`

| Punto | Estado hoy |
|---|---|
| En vuelo (PR 210, 211, IT-359, IT-343, IT-344) | Todos integrados: PR 210, 211, 212 (IT-359), 216 (IT-343), 215 (IT-344) |
| H-03 B segundo abono; H-19; H-23; H-05; H-06 | Integrados (IT-359, 361, 362, 380, 360) |
| H-26 devolución a dos semanas | Sin programar: capturar `ven.devolucion_dias` en la instalación y no conceder la excepción. Que el sistema impida excepciones **[N]** |
| H-20, H-21, H-24 y demás anotaciones en especificaciones (§5) | Sin ficha en IT-343..386; no se verificaron una por una. Abiertas salvo H-34 (IT-378) y H-19 (SPEC-COM-001 lo cita) |
| IT-372 (valuación a fecha tras recálculo, V4 de H-40) | Propuesta: el dueño decide si entra en E1 (DEC-232). **[N]** |
| Filtro de texto de existencias (C1) | Decide el negocio: prefijo o FULLTEXT cambia la búsqueda (`IT-381.md`). **[N]** |
| IT-357 permiso de bitácora y costo sin sucursal (DEC-220) | «Para decidir» del 05-dic; no se hallaron decisiones posteriores. **[N]** |
| H-47 C (precio convenido con o sin impuesto) | Decidido; se programa antes del taller, fuera de E1 |
| Taller (H-08 a H-16), H-25, H-18 | Fuera de E1 |
| Verificación final (§6 del pendiente) | Sin hacer: `recorridos` y `volumen` verdes sobre la rama final, paquete nuevo y guías (`guia-prueba-pos.md` cita `b72ef2e7`), actualización real en Linux y Windows, matriz hasta IT-386, demo recorrida, acta de E1 |

## 4. Lo que impide llamar «cerrada» a E1

1. **Aceptación humana** del dueño y del representante del cliente: ningún agente firma. **[N]**
2. **Factura real** (adaptador del proveedor, PAC aún no elegido) y bandera `fis` apagada en el paquete. **[N][D]**
3. **Prueba con equipo real** (impresora, lector, cajón) y datos reales de la tienda. **[D]**
4. Verificación final de la sección 3 y recorrer el guion en pantalla (los pasos de la sección 1 son lectura, no prueba).
5. Cerrar P-11 y las anotaciones documentales sueltas.

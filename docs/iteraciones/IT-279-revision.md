# IT-279 — Revisión (DEC-170 y acotada), ciclo 1 de 2

- **Veredicto: PASA por lectura.** Commit `e2d8f572`; cambio propio de IT-279 = `f13bbf4d..e2d8f572` (6 archivos). Sin compilar ni correr, por encargo: pruebas y mutación quedan **no verificadas** por mí (evidencia del programador: 11/11 filtradas y la mutación del almacén de dañados muere; la CI lo confirma al subir).
- **Reserva: PASA.** `Compras.Aplicacion/Recepciones.cs`, `Compras/LEEME.md`, `Reportes/LEEME.md`, `Pruebas/Integracion/Compras/DanadosYUltimoCostoPruebas.cs`, `Pruebas/Integracion/Reportes/ReportesDeCajaYCarteraPruebas.cs` y la ficha. Sin migraciones ni contratos.
- **Tarea 1, huella con almacén de dañados: PASA.** `Recepciones.cs:193-196` ya lo incluía; la prueba nueva (`DanadosYUltimoCostoPruebas.cs:109`) aprueba con `destino`, reintenta con `otroDestino` → `core.autorizacion.no_valida` y 0 `inv_movimiento`, y luego pasa con el original. Prueba real, no lee constantes del código.
- **Título de la solicitud: PASA.** `Recepciones.cs:198-205`: «Recibir de más por mercancía dañada» si en todas las excedidas las buenas solas no pasan de lo pendiente; si no, «Recibir más de lo comprado». Se prueban los dos textos con literales propios. El título no entra en la huella (correcto: es texto).
- **Tarea 2, REP: PASA.** `ReportesDeCajaYCarteraPruebas.cs:257-294`: hoja y PDF iguales a la pantalla con `saldoDeSaldosIniciales` (2,717.70), y tras la reversa autorizada (R9) los saldos iniciales salen del reporte (totales 510.40 / 0 / 0).
- **Menores:** (a) el texto del título no está en `SPEC-COM-001` (propuesto por el programador; que el coordinador lo registre). (b) Sin prueba del caso mixto (una línea con buenas de más y otra solo por dañadas → «más de lo comprado»); el código lo resuelve bien por lectura.

## Juicio: `almacenId` (destino de lo vendible) fuera de la huella
- **No es hueco según el expediente.** BR-CORE-004 pide autorización registrada (quién, quién autoriza, motivo, momento). SPEC-CORE-002 §6 (l. 173, 209) liga la autorización a persona, acción, documento, valor y unidad, un uso. SPEC-COM-001 l. 225 la liga «a la huella de las líneas excedidas»; `almacenId` es dato de la raíz, no de la línea. Lo autorizado es la cantidad de más contra la compra; el almacén vendible no cambia ni el exceso ni la tolerancia.
- **Sí es una incoherencia menor:** el almacén de dañados está en la huella y el vendible no, así que con la misma autorización se puede reenviar la recepción hacia otro almacén vendible de la sucursal (activo y validado, `Recepciones.cs:159-162`). Además el autorizador no ve el almacén en la solicitud (`DetallesDeExcedente` no lo trae), por lo que ligarlo tendría valor limitado si no se muestra.
- **Costo de incluirlo:** bajo. Una línea en `Recepciones.cs:196` agregando el **almacén ya resuelto** (`almacenId.Value`, l. 133, no `datos.AlmacenId`, para que omitirlo o mandarlo explícito no cambie la huella); una prueba gemela de la de dañados (otro almacén vendible → `core.autorizacion.no_valida`) y su mutación. Efecto colateral: las autorizaciones aprobadas y sin usar al desplegar dejan de coincidir y hay que pedirlas de nuevo (sin impacto antes de producción). Opcional: mostrar el almacén en los detalles de la solicitud. Requiere precisión en SPEC-COM-001 (fuera de esta reserva). Recomendación: hacerlo como precisión de la SPEC en la siguiente iteración de COM, no bloquea IT-279.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).

# IT-279 — Revisión de la ampliación DEC-217 (DEC-170), commit `42341b0b`

- **Veredicto: PASA por lectura.** Sin compilar ni correr, por encargo: prueba y mutación **no verificadas** por mí (evidencia del programador: Compras filtrada 34/34, la mutación muere; la CI lo confirma).
- **Mismo almacén en huella y movimiento: PASA.** `Recepciones.cs:194` usa `almacenId.Value` (resuelto en l. 133: recepción, compra, único vendible), el mismo de la entrada a inventario (l. 222) y de `com_recepcion.almacen_id` (l. 265). Omitirlo o mandarlo explícito da la misma huella.
- **Repetición/idempotencia: PASA.** La repetición por `recepcionId` (l. 68-76) se resuelve antes y con la huella de contenido (`Huella(datos)`, l. 47), que no cambia. Recepciones sin exceso: la huella de autorización solo se arma con `excedidas.Count > 0` (l. 192); no afectadas. El título no entra en la huella.
- **Prueba: PASA.** `DanadosYUltimoCostoPruebas.cs:139`: pide sin almacén, aprueba, otro vendible → `core.autorizacion.no_valida` y 0 `inv_movimiento`; el mismo almacén explícito → 201 y existencia 12 en él. Literales propios. Caso mixto del título (l. 166) con «Recibir más de lo comprado».
- **Mutación (quitar el almacén de la huella): muere por lectura** — `cambiado` respondería 201 y falla la aserción de l. 156.
- **SPEC-COM-001: PASA.** Punto 1 de §contratos y precisión nueva coherentes con DEC-217 y el código; título documentado. LEEME de Compras al día.
- **Reserva: PASA.** 5 archivos: `Recepciones.cs`, `Compras/LEEME.md`, `DanadosYUltimoCostoPruebas.cs`, la ficha y `SPEC-COM-001` (ampliada por el coordinador, DEC-217; sin choque con IT-280/IT-281). Menor: `docs/estado.md` no menciona SPEC-COM-001 en la reserva de IT-279; que el coordinador lo anote.
- Sin secretos ni datos reales. Fronteras: COM usa `almacenesInv` (contrato de INV), sin leer tablas ajenas.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).

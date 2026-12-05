# IT-225 — Revisión (ciclo 1 de 2)

Modo acotado, solo lectura, sin compilar. Revisado en `c342dcc8` contra SPEC-FIN-001 §14.

## Veredicto: PASA

Sin bloqueantes. No verificado: pruebas, `npm run verificar`, axe y las mutaciones en ejecución (no hay PR; nada se fusiona sin CI en verde, Linux y Windows).

## Comprobado por lectura

- **Reserva:** los 13 archivos están en `app/credito/` o son la ficha; `consultas-fin.spec.ts` son las pruebas de `por-cobrar` y `estado-cuenta`.
- **Permiso (§14.5):** ruta, pantalla y reversas con `fin.saldo_inicial.cargar`; la reversa de carga exige además `acciones`. Pruebas: `rutas.spec.ts:62`, `saldos-iniciales.spec.ts:106`, `saldo-inicial-detalle.spec.ts:79`.
- **Simulación obligatoria (R10):** `puedeAplicar` exige mismo archivo, misma fecha, sin errores y con huella; cambiar archivo o fecha la descarta; una respuesta tardía no habilita. Pruebas: `saldos-iniciales.spec.ts:156`, `:245`, `:260`.
- **Totales de control (R11):** nunca precargados, obligatorios los dos importes, sin coma; los compara el servidor. Prueba `:177`.
- **Idempotencia (R15):** simular usa `IntentoLogico`; aplicar y revertir usan `EnvioCongelado` (mismo cuerpo y clave); el 428 reenvía con la misma clave. Pruebas `:328` y detalle `:137`, `:185`.
- **Reversa (R9, P-SI-7):** motivos solo del catálogo `reversaSaldoInicial`; sin motivos, botón apagado y nada sale (detalle `:100`). Sin `PUT`, `PATCH` ni `DELETE`.
- **Mutaciones de la ficha (juicio estático):** las tres tienen una prueba que las mataría.

## Puntos «fijar antes de FIN-SI-1»: forma correcta según §14

1. **Versión de la partida.** La pantalla envía la de la carga (`saldo-inicial-detalle.ts`, `pedirDePartida`). Lo correcto es la **de la partida**: §14.3 le da `version` propia, y al revertir una partida la carga sigue `aplicada` y de ella solo se actualizan estado y datos de reversa. Enmienda aditiva a §14.4: `partidas[].version`; la reversa de partida la envía y el 409 `core.version_obsoleta` se compara contra ella. Requiere ajuste de pantalla, datos de prueba y prueba.
2. **`calculado` y `esperado`.** Correcto lo hecho: la misma forma que `esperado` del objeto carga, `{ porCobrar, aFavor, partidasCargo, partidasFavor }`, importes numéricos, al nivel del error. Las cuentas se omiten en `esperado` si no se enviaron.
3. **`con_aplicaciones`.** §14.6 exige la lista y no la nombra. Fijar en §14.4, por ejemplo `pendientes: [ { partidaId, origen: { tipo, id }, folio, importe } ]` (qué revertir antes, R9). La pantalla debe mostrarla; hoy solo da el mensaje. Es el único de los cinco en que falta algo que §14.6 ya pide, y no puede hacerse sin el nombre.
4. **Cuentas de partidas.** Correcto opcionales: DEC-207 aprueba la recomendación de P-SI-3 (si el reporte no las da, quedan opcionales). El servidor las acepta ausentes y, si llegan, las concilia; `totales_requeridos` solo por los dos importes. Aclarar la redacción de §14.4.
5. **Paginado del detalle.** §14.4 solo pide `pagina` y `tamano`; la heurística de 50 es compatible (a lo sumo una página vacía al final). Mejor fijar totales por lista, como `total` de `catalogo-api.md` §1: partidas y clientes se derivan de la carga; errores y advertencias no. `resumenPorCliente[].advertencias` como códigos de R16 y `vencido` como importe: correcto.

## Menores (no bloquean)

- `saldo-inicial-detalle.ts`, `nombre()`: busca el cliente solo en el `resumenPorCliente` de la página. Con más de 50 partidas y menos clientes, desde la página 2 se ven identificadores. Arreglo: `partidas[]` con `nombre` y `clave` (junto con el punto 1), o conservar los nombres ya leídos. El título de la reversa de partida tampoco nombra al cliente, y la referencia solo es única por cliente y tipo.
- `rutas.ts`, ruta `saldos-iniciales`: sin `canDeactivate`; salir con un envío por confirmar lo pierde sin preguntar (`inventarios/rutas.ts`, `apertura`, sí pregunta). No duplica (R8, `ya_cargado`).
- `saldos-favor.ts:116`: falta la marca y `referenciaAnterior` que pide §14.4; hoy mostraría `fin.saldo_inicial`. Está fuera de la reserva y de la lista de §14.9: asignarlo antes de entregar FIN-SI.
- `bibliotecas/nucleo/finanzas/finanzas.tipos.ts:64`: `documentoVentaId` debe admitir nulo; mover contrato y servicio ahí cuando esté libre.
- SPEC-FIN-001 §14 sigue rotulada «Propuesta» pese a DEC-207 (coordinador).

Limpieza: sin procesos ni contenedores propios.

## Veredicto del commit 1645f0bd (ajustes tras la revisión, revisión acotada)

**PASA**, con observaciones (no bloquean).

- Los 4 ajustes están hechos: 1) partida con version propia y reversa de partida que la envía (comun-fin.ts, saldo-inicial-detalle.ts y spec; §14.3 la tiene); 2) 422 con_aplicaciones muestra pendientes (describir, data-pendiente); 3) marca Saldo inicial y referenciaAnterior en saldos-favor.ts (prueba en consultas-fin.spec.ts); 4) nombres conservados entre paginas y sin identificadores (CLIENTE_SIN_NOMBRE, prueba de la pagina 2).
- Reserva: todos los archivos del commit estan en la reserva ampliada de la ficha (linea 16). Observacion: la seccion Archivos reservados (lineas 12-15) no se actualizo; saldos-favor.ts solo consta en la nota de ampliacion.
- Trazabilidad: pendientes y el shape de calculado/esperado no estan en SPEC-FIN-001 §14.6 (solo dice trae la lista). La ficha los fija como contrato, pero falta llevarlos a la especificacion antes de FIN-SI-1 (decision del coordinador, regla 1).
- Sin compilar ni correr pruebas (instruccion de la revision). Lo que consta en la ficha (111 y 2575/1307 en verde) no lo verifique yo: queda sin verificar.
- Limpieza: sin procesos ni contenedores propios.

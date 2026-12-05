# IT-278 — Revisión (ciclo 1 de 2)

Commit revisado: 29450958. Veredicto: **PASA**.

## Comprobaciones
- Reserva: solo `ventas/impresion.ts`, `ventas/comprobante.spec.ts` y la ficha.
- Criterio: venta, abono, anticipo y reembolso usan `mostrarFecha` (zona del equipo), con una prueba por comprobante. Corte y movimiento de caja no tienen plantilla en `impresion.ts`.
- `comprobante.spec.ts`: 21/21 en verde con `TZ=America/Mexico_City` y `TZ=UTC`.
- Mutación (volver a cortar el texto en las tres líneas, `TZ=UTC`): mueren las 4 pruebas nuevas por aserción.
- No verificado: CI (no hay pull request), lint, formato y las 555 pruebas de `ventas/` y `credito/`.

## Fuera de la iteración: cortes de texto de instantes
- **Defecto real** `credito/estado-cuenta.ts:38` (impreso) y `:147` (pantalla): `MovimientoDeCuenta.Fecha` es `DateTimeOffset` (`Finanzas.Contratos/Contratos.cs:27`), leído de `creado_en` como UTC (`Finanzas.Aplicacion/Consultas.cs:168-176`, `Compartido/Datos/ComandosSql.cs:52`). En México (UTC-6), un movimiento desde las 18:00 sale con el día siguiente. Corrección: `mostrarFecha(x.fecha).slice(0, 10)`.
- Correctos por ser solo fecha (`DateOnly`): `estado-cuenta.ts:44,178,179`, `por-cobrar.ts:101-102`, `abono-formulario.ts:204`, `ventas/cotizacion-flujo.ts:79`.
- Correcto: `fiscal/factura-global.ts:256`; la fecha del comprobante fiscal se arma en hora local sin desfase (`SolicitarComprobante.cs:204`).
- Por comprobar: `ventas/regla-formulario.ts:164-165,283-285` corta `vigenteDesde/Hasta` (`DateTimeOffset`) en UTC, pero `ventas/reglas.ts:133` las muestra en zona del equipo; pueden diferir un día según cómo guarde el servidor la fecha sin hora. No reproducido.
- No verificado: `reportes/formato.ts:44` (columnas tipo `fecha`; no se revisó el tipo de cada reporte).

## Limpieza
Sin procesos ni contenedores propios. La copia `/tmp/claude-0/rev278` se conserva por instrucción del encargo (no borrar).

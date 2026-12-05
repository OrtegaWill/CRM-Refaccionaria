# IT-282 — Revisión (ciclo 1 de 2)

Commit revisado: `a5d7b237`. Solo lectura (encargo): sin compilar ni correr pruebas.

## Veredicto: PASA (por lectura)

- Reserva: los 4 archivos de código y la ficha; nada fuera.
- Kárdex (`inventarios/kardex.ts:23-26,206`): confirmado contra el servidor (`Consultas.cs:177,181`: `creado_en <= @hasta`, truncado a milisegundo, `Comun.cs:47`). `23:59:59.999` local cubre el día completo (DEC-218).
- Cotización (`ventas/cotizacion-flujo.ts:79-80`): confirmado que no era defecto; `VigenteHasta` es `DateOnly` (`ConsultarCotizaciones.cs:25`). Solo se agregó un comentario.
- Pruebas: arman lo esperado con partes locales o con días como texto, sin depender de la zona. Por lectura, matarían `23:59:00.000` y `<=`.
- Aislamiento, permisos, secretos: sin cambios. Sin datos reales.

## Bloqueantes

Ninguno.

## Menores

- `ventas/cotizacion-flujo.spec.ts:19`: el caso del último día solo exige `tipo === 'error'`; no comprueba el código del doble (`prueba.se_pregunto_al_servidor`).

## No verificado

Compilación, ejecución de pruebas, lint, mutaciones (las declaradas por el programador no se repitieron) y CI (la rama no tiene pull request). No se fusiona sin CI en verde en Linux y Windows.

Limpieza: sin procesos ni contenedores propios.

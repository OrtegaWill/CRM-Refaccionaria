# Ensayo general en Linux del paquete DEMO (IT-1417) — acta

Commit de `main` ensayado: `e0b3d10ca`. Máquina: lab-refax (Linux, 4 núcleos, 9 GB). Sin datos sensibles en esta acta.

## Resultado: NO SE PUDO pasar del paso 1 (la generación no terminó en 2 h 40 min)
`regenerar-demo.sh --semilla 42 --fin 2026-12-30 --version 0.0.0-ensayo.1 --rids "linux-x64 win-x64"` (volumen y días por omisión: `propuesta`, 75 días):

| Paso | Estado | Evidencia |
|---|---|---|
| Compilación (Release) | PASÓ | ~6 min (con otra CI y carga de fondo) |
| MySQL de trabajo | PASÓ | contenedor de Compose propio, arrancó sano |
| `generar` | **NO TERMINÓ** | a las 2 h 40 min seguía; la base de trabajo crecía ~1,3 MB/min (471 MB a los 100 min → 574 MB a los 160); el generador usaba ~25 % de CPU de un núcleo (espera de la API, no CPU) y la máquina estaba holgada (carga 2 a 3) |
| `validar`, `empaquetar-demo` (linux-x64 y win-x64), validación | no se llegó | — |
| Pasos 2 a 8 (instalar modo 3, humo, protección, restablecer, restaurar, desinstalar, limpieza) | **NO SE PUDO** | necesitan el paquete; no hay otro paquete DEMO real en lab-refax |

Lo detuve yo, por su PID, al pasar mi tope de ~2 h 40 min (las fichas y el LEEME hablan de ~10 min). Al recibir la señal, el generador dejó «Falló el paso `his.056.v011.sesion` en `POST /api/v1/core/sesiones`: 500 ERR-INTERNO» (es de la terminación; no se puede afirmar que fallara antes). Limpieza hecha: el contenedor y el proyecto de Compose de trabajo se borraron solos (trap del guion); nada quedó corriendo; la carpeta de salida se borró.

## Hallazgos (una línea cada uno, con dueño propuesto)
1. **Tiempo de generación inviable en lab-refax** (≥ 2 h 40 min sin terminar, frente a ~10 min que supone la documentación): el generador va de a una petición a la API y casi no usa CPU (¿latencia de la API local, de MySQL en contenedor o del volumen `propuesta` en 4 núcleos?). Hay que medirlo en la Mac del coordinador antes del lunes y, si también tarda, probar `--dias` o `--volumen` menores. Dueño: demo/empaquetado (lab-refax mide, coordinador decide el volumen).
2. **lab-refax no tiene `zip`**: `regenerar-demo.sh` con `win-x64` exige `zip` y `unzip` (IT-1411). Se usó un shim local. Para generar el paquete real hay que instalarlo o generar en la Mac. Dueño: coordinador.
3. El ensayo de los pasos 2 a 8 no se hizo; **lo único que puede cubrirlo sin esperar la generación** es la prueba existente `probar-demo-linux.sh` con el paquete sintético en la CI (IT-1418). Se repite el ensayo completo cuando haya un paquete real (de la Mac) copiado a lab-refax. Dueño: coordinador (pasar el paquete) / lab-refax (ensayar).

## Reporte del programador
Corrió solo el paso 1 y no terminó; los pasos 2 a 8 quedan **NO SE PUDO**, con causa. Ninguna escritura en GitHub ni modificación de guiones. Para repetir: darle a lab-refax un paquete DEMO ya generado (Linux) y se hacen los pasos 2 a 8 en ~30 min.

# IT-255 — Revisión acotada (ciclo 1 de 2)

Revisados `f644c169` y `9c96ebdd` sobre `55dae107` (incluye IT-245, `6d663307`). Sin instalar nada. Rutas relativas a `refaccionarias-platform/instalador/`.

## Veredicto: FALLA

## Bloqueantes (pruebas que dejan la CI en rojo)

1. **R6 cuenta los volcados nuevos como respaldos previos.** `pruebas/probar-linux.sh:339` (`previos()`, glob `*-v*.sql.gz`) y `pruebas/probar-windows.ps1:460` (`Previos`, mismo filtro) coinciden con `…-antes-de-volver-atras.sql.gz` («-volver»). Antes de esa comprobación hay tres actualizaciones fallidas (v3, v3, v4), así que tras v5 habrá al menos 6 y no 3: `probar-linux.sh:347` y `probar-windows.ps1:464` fallan. Reproducido con `find` sobre nombres simulados. El código de producción está bien: `conservar_previos` (`linux/lib/comun.sh:301`) y `Conservar-Previos` (`windows/lib/comun.ps1:468`) exigen `-v` justo tras la hora y no los cuentan ni los borran.
2. **IN-6 en Linux: `gunzip -c … | grep -q` con `set -o pipefail`.** `pruebas/probar-linux.sh:330`. Con la coincidencia temprana y un volcado grande, `gunzip` recibe SIGPIPE y la tubería sale con 141 (reproducido). La línea de IT-155 de la misma prueba usa `grep -c … > /dev/null` por eso.

## IN-7

- Por lectura, cubierto en las dos plataformas: `desinstalar` borra `VERSION`, la corrida entra como `nueva` y llama `respaldar_antes_de_migrar` / `Respaldar-AntesDeMigrar` antes de migrar; si la migración falla, devuelve la base. Si falla la verificación no hay vuelta atrás (ya no existen los archivos anteriores), pero el respaldo queda: cumple la corrección pedida.
- **No demostrado por prueba en verde.** La prueba N-01 usa el mismo patrón del punto 2 (`probar-linux.sh:495`), y el PR 144 (IT-245), trabajo «Linux (MySQL existente)», falló hoy justo ahí: «FALLA N-01: el respaldo previo no está o no tiene la base». La causa por SIGPIPE es inferencia mía, muy consistente; hay que corregirla y verla pasar (afecta también a IT-245).

## Lo demás

- Reserva: correcta (solo `instalador/`, SPEC-INS-001 y la ficha).
- IN-6, código: Linux (`linux/instalar.sh:882`) y Windows (`windows/instalar.ps1`, rama `actualizar`) en paridad.
- IN-8: paridad correcta. `secretos/` se crea junto con la carpeta, así que la limpieza de `restaurar` y de las pruebas no queda bloqueada.
- `.ps1` leídos con cuidado: no vi errores de sintaxis ni de salida de función; **no verificado** por ejecución (sin `pwsh`).
- CI: `instalador.yml` corre `probar-linux.sh` (dos modos) y `probar-windows.ps1` (5.1 y 7, fuera de borrador). La rama aún no tiene PR: de punta a punta **no verificado**.

## Menores

- `linux/instalar.sh:669` / `Conservar-BaseActual`: si el volcado falla tras una verificación fallida, se vuelve a arrancar la versión nueva que no pasó la verificación (queda la marca). La SPEC y el LEEME no lo dicen.
- IN-8 (Windows): si un borrado quedara a medias después de quitar `secretos/` y `configuracion/`, repetirlo se negaría (lectura, no reproducido).

## Mutaciones

- IN-8 Linux (condición anulada; `systemctl` y `userdel` simulados, carpetas en el scratchpad): **muere**. Original: ajena rc=2 e intacta, sin llamadas; con parámetros, con `secretos/` e inexistente, rc=0. Mutante: borra la ajena.
- IN-6 (quitar la llamada): **no verificada**; exige instalar. Por lectura la matarían las aserciones nuevas.

Limpieza: sin procesos ni contenedores propios (quedan archivos de trabajo en el scratchpad, por la orden de no borrar).

## Ciclo 2 (`dfe4d94d`, con `aa6db25b` de IT-245)

**Veredicto: PASA** (IT-255 y la corrección de IT-245; de punta a punta queda para la CI).

- Producción (`linux/instalar.sh` `verificar_instalacion`, `linux/confiar-pc.sh:22`): solo cambia `grep -q`/`-qi` por `grep -c`/`-ci … > /dev/null`; mismo código (0 si coincide, 1 si no) y sin salida nueva. Comprobado con GNU grep 3.7 y `pipefail`; la versión de la CI no se probó aquí.
- Bloqueante 1 (R6): resuelto. `previos()` y `Previos` usan el patrón de `conservar_previos`/`Conservar-Previos`; con nombres simulados cuenta 2 de 4 (excluye los «antes-de-…»). `.ps1` sin ejecutar (sin `pwsh`).
- Bloqueante 2 (SIGPIPE en IN-6 y N-01): resuelto; ambas líneas leen con `grep -c`. `bash -n` correcto.
- Menor: quedan `| grep -q` con salidas cortas (salud por `curl`, `ufw`, `ldd`), sin cambio.

Limpieza: sin procesos ni contenedores propios.

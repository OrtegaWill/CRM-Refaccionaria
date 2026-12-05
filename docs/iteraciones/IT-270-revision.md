# IT-270 — Revisión acotada (ciclo 1 de 2), 2026-12-04

**Veredicto: PASA** en revisión estática, sobre `eecc6edf` (commits de IT-270 desde `90475dfa`). No fusionar sin `instalador.yml` verde en Linux y en Windows.

## Comprobado

- Reserva: 7 archivos, todos en `instalador/`, SPEC-INS-001 y la ficha.
- DEC-214 (4), Linux (`linux/instalar.sh:665-671`) y Windows (`windows/instalar.ps1:712-717`): con volcado fallido no se arranca, se quita el arranque automático (`disable` / `Manual`), se avisa con remedio, no se restaura ni se quita la marca. Paridad correcta.
- Recuperación vuelve a habilitar: Linux `arrancar_y_verificar` (`enable`) y modo `igual`; Windows `Arrancar-Y-Verificar` (`:884`) y modo `igual` (`:913`) fijan `Automatic`. En la corrida de recuperación nada anterior al volcado reactiva el arranque (`Asegurar-Servicio` solo crea si falta).
- DEC-214 (5): LEEME y SPEC-INS-001; las pruebas comprueban que lo capturado queda en el volcado, sin mezclar, y no se borra.
- Pipefail: `volcar_base` (`linux/lib/comun.sh:61-65`) lo fija en su subcapa y borra el archivo parcial; en las pruebas nuevas `gunzip -c | grep -c` lee todo.
- `bash -n` de `instalar.sh` y `probar-linux.sh`, y `git diff --check`: bien.

## Bloqueantes

Ninguno.

## Menores

- `pruebas/probar-linux.sh:415-416` y `probar-windows.ps1:549-551`: un arranque agregado ADEMÁS de quitar el arranque automático podría no detectarse, si la versión a medias cae al arrancar (`activating` o `Stopped`). La vuelta al código anterior sí la detecta la comprobación de arranque automático.
- Un corte de energía entre la falla y el `disable` / `Manual` deja el arranque automático (previo a IT-270; DEC-214 solo trata el volcado fallido).

## No verificado

- Pruebas de punta a punta en Linux y Windows (instalan servicios; sin push ni CI) y sintaxis de PowerShell (sin `pwsh`).
- Que `mysqldump` falle ante la vista sin tabla.
- Mutaciones (arrancar tras el volcado fallido; borrar el volcado): solo razonadas, no corridas.

Limpieza: sin procesos ni contenedores propios.

# IT-168 — Revisión (ciclo 1 de 2)

**Veredicto: PASA** (revisión estática de `00f72658`). Condición para fusionar: CI de Windows (`powershell` y `pwsh`) y de Linux en verde. Nada de lo nuevo se ejecutó: este servidor no tiene PowerShell.

## Comprobado

- Reserva: el diff toca `instalador/pruebas/probar-windows.ps1`, `probar-respaldo-windows.ps1` y la ficha. Todo reservado; ningún guion del producto cambió. `git diff --check` limpio y BOM conservado.
- Tarea 1: corte, volcado al recuperar, desinstalar con marca y restauración con código largo tienen prueba. Tarea 2: no se programó ni se borra nada; la propuesta está en el reporte, sin cifras inventadas.
- Mutaciones de la ficha (razonadas contra el código, no ejecutadas):
  - Desinstalar borra con la marca (`windows/desinstalar.ps1:43`): muere en «con la marca, desinstalar no borra datos ni archivos», porque la lista incluye `servidor` y `previa\*`, que existen tras un corte durante `migrar`.
  - Código largo truncado en `windows/restaurar.ps1:109`: muere en la comprobación de `SUC_CODIGO` (`parametros-instalacion.env`) y en la de `respaldo.conf`.
  - Retención: no aplica, no se programó.
- Sin comprobaciones vacías en lo esencial: la tabla `core_prueba_cortada` se comprueba ausente tras recuperar, así que la espera del segundo corte no pasa con restos del primero; el volcado se cuenta antes (0) y después (1) y se lee su contenido; si no hay recuperación, `Mensaje` queda vacío y falla.
- Procesos: `taskkill /T` solo sobre el PID lanzado; el respaldo filtra por nombre, ejecutable bajo `$Carpeta\` y orden `migrar`. Espera acotada a 5 minutos.
- 5.1 y pwsh: se relanza el mismo intérprete; sin sintaxis exclusiva de 7 a la vista; sin choques de variables por mayúsculas.
- Datos y borrado: sin secretos literales ni datos reales; el único borrado total nuevo es `desinstalar.ps1 -BorrarTodo` sobre la carpeta de prueba, como ya hacía el guion.

## Menores (no bloquean)

- `probar-respaldo-windows.ps1:392`: la comprobación del código en la base no detecta truncado del parámetro (la base viene del volcado); lo detectan las dos siguientes.
- `probar-windows.ps1:306`: «no anotó la versión nueva» pasa también si `VERSION` no existe, que es lo normal en ese punto; es débil, pero la marca y la recuperación cubren el caso.

## No verificado

- Ejecución y análisis de sintaxis en Windows. «Guiones: sintaxis y análisis» (Linux) estaba en verde; «Paquetes de la versión», pendiente.
- En ejecución: reinstalar tras desinstalar conservando datos en Windows, y el arranque del servidor con el código de 20 caracteres (la columna es `VARCHAR(50)`).

Limpieza: sin procesos ni contenedores propios.

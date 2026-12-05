# Revisión acotada de IT-253

- **Commit revisado:** afc9d444 (rama iter/IT-253-volumen-pendiente). Revisor en sesión distinta; sin compilar ni correr pruebas (encargo del coordinador).
- **Veredicto: PASA** (solo cambios de documentación y de pruebas de volumen; sin producto). Menores abajo.

## Comprobaciones

1. **Alcance y reserva: PASA.** `git diff --name-only main...afc9d444` da 5 archivos: `docs/iteraciones/IT-173.md`, `docs/iteraciones/IT-200.md`, `docs/iteraciones/IT-253.md`, `Pruebas/Integracion/Ventas/VolumenDeHistorialDelClientePruebas.cs` y `Pruebas/Integracion/Terceros/VolumenDeImportacionDeTercerosPruebas.cs` (nuevo). Todos están en la reserva de la ficha. Ningún archivo fuera de `Pruebas/` ni de `docs/iteraciones/`.
2. **Sin producto: PASA.** No hay cambios en `src/backend` fuera de `Pruebas/`.
3. **Fichas IT-173 e IT-200: PASA.** Solo suman líneas (13 y 13) en la sección de resultados; no borran ni editan contenido previo.
4. **Esperas sin límite: PASA.**
   - `VolumenDeImportacionDeTercerosPruebas.cs:29`: `Timeout = 580_000` por prueba.
   - Sondeo de `:81-91`: acotado por `PlazoInternoEnSegundos` (540 s), con `Task.Delay(2000)`.
   - Muestreo de memoria `:55-64`: `Task.Delay(250)` y sale al cancelar en `finally` (`:102-103`).
   - Comandos de preparación `:171`: `CommandTimeout = 300`.
   - `VolumenDeHistorialDelClientePruebas.cs:39`: `Timeout = 570_000`; `LargaAsync` usa `CommandTimeout = 300` (`:243`).
   - Ningún `Thread.Sleep`, `WaitAll` ni `.Wait()` sin límite.
5. **Datos reales: PASA, con revisión menor.** Nombres por SHA-256, teléfonos `555…`, calles «Calle n» y RFC de forma `VFI000001AA1`. Son sintéticos; no se confirmó contra ningún registro real (no hay acceso a datos).

## Menores (no bloquean)

- **M1.** `VolumenDeImportacionDeTercerosPruebas.cs:29-35`: sin `PLATAFORMA_VOLUMEN_IMPORTACION=1` la prueba regresa sin hacer nada y pasa. En la CI aparece en verde sin haber medido nada. El coordinador no debe contarla como evidencia de volumen.
- **M2.** La rama está detrás de `main` (`main` es 2030157c). El diff de árbol contra `main` muestra 27 archivos, que son avances de `main`, no de esta iteración. Hay que actualizar la rama antes de fusionar.
- **M3.** `LargaAsync` abre una conexión nueva con `e.Cadena`. No se verificó que `e.Cadena` admita sentencias múltiples (`SET …; INSERT …`) como lo hacía `EjecutarAsync`. Lo verifica la corrida de la CI o el programador.

## Verificado por el revisor vs. no verificado

- **Verificado (lectura):** los puntos 1 a 5.
- **No verificado:** las cifras de las actas (3 min 39 s; 4 min 44 s), la compilación Release `-warnaserror`, el formato y «Arquitectura 349 de 349». Son afirmaciones del programador; no se corrieron aquí.

Limpieza: sin procesos ni contenedores propios. Copia de revisión en `/tmp/claude-0/rev-IT-253` (worktree detached), que se conserva por encargo de no borrar.

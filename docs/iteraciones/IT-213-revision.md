# Revisión acotada — IT-213 (Parámetros: nivel organización sin alcance)

**Veredicto: NO VERIFICADO.** Revisión estática del diff. No se corrieron pruebas ni compilación (instrucción expresa: solo lectura, sin compilar). Sin CI: la rama no tiene PR.

**Reserva:** PASA. Los cuatro archivos del diff están en `aplicacion/src/app/administracion/parametros/` o son la ficha (`docs/iteraciones/IT-213.md`).

**Criterio B2 (ficha, D-20 / DEC-207):** el código cumple el texto. `seOfrece(n)` devuelve falso para `organizacion`, el panel muestra el valor guardado sin campo, «Guardar» ni «Quitar», y explica el cierre (`data-nivel-cerrado`). Empresa y sucursal siguen igual.

**Hallazgos:**
- Menor, `parametros.spec.ts` (bloque IT-213): la prueba que cita CP-CORE-60 solo cubre la interfaz. CP-CORE-60 es de integración de servidor (`casos-prueba.md:103`) y lo pendiente (B1) no está en esta iteración. Corregir la etiqueta o citar «CP-CORE-60 (servidor, pendiente)».
- Menor, `LEEME.md` y comentario de `seOfrece`: dicen «CP-CORE-60» como si la pantalla lo cumpliera. Misma corrección.
- Sin bloqueantes en seguridad: la pantalla no envía identificadores ni toca el servidor en este cambio.

**Mutación «ofrecer el nivel sin alcance»:** no verificada aquí. Por el código, la prueba `muestra el valor guardado, pero no ofrece…` debería fallar (cuenta `input, select, button` = 0). El reporte del programador dice que muere; no lo reproduje.

**Ciclo:** 1 de 2.
**Limpieza:** sin procesos ni contenedores propios (no se levantó nada).

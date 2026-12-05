# IT-350 — Revisión acotada (2026-12-05)

**Veredicto: PASA** (pendiente la CI).

- Reserva: el commit f377cb62 toca solo `devolucion-panel.ts`, su `spec` y los dos archivos de mensajes ampliados.
- Local filtrado: `devolucion-panel.spec.ts` y `cancelar-devolver.spec.ts`, 47/47.
- `devoluciones.mensajes.spec.ts` no se pudo correr con el filtro de `ng test`; comprobado solo por lectura contra el texto. Queda a la CI, igual que lint y build.
- Línea correcta: por lectura, el índice de `lineas[i]` se traduce con lo enviado (cálculo y envío).
- Cambio de destino: olvida el almacén y la petición del selector. Mutación (quitar el olvido): muere, 1 prueba.
- Doble envío: tras el rechazo se anula la huella calculada y el botón queda deshabilitado hasta recalcular.
- Servicios (sin `almacenId`) o surtido por origen: solo «No reingresa».
- Sin `inv.existencia.consultar`: aviso «No se pudieron leer los almacenes. No tienes permiso para realizar esta acción.», con «Reintentar»; no queda sin explicación. En `permisos.md` los roles que devuelven también consultan existencias.

## Observación (no bloquea)
- Mutación `enviadas[Number(i)]` por `enviadas[0]` (`devolucion-panel.ts`, `pedirAlmacen`): **sobrevive**. Todas las pruebas usan `lineas[0]` con una sola línea. Conviene agregar una prueba con dos líneas y rechazo en `lineas[1].almacenId`.

Limpieza: sin procesos ni contenedores propios.

# IT-330: revisión (inventario y compras, DEC-170; cubre la acotada)

**Veredicto: PASA.** Commits ea1d35ed..923ff54b, revisados en una copia propia en 923ff54b.

- Exclusividad PASA: 13 archivos, todos dentro de la reserva (6 de producción, sus `spec` y la ficha).
- K1 PASA: `compra-formulario.ts`, `ajuste-formulario.ts` y `traspaso-formulario.ts` evitan el envío implícito con Enter en un `input` y Enter en cantidad o costo agrega la línea. Con un producto elegido sin agregar no se registra, y está el botón «Quitar el producto elegido».
- K2 PASA: `movimiento-formulario.ts:163-166`, la guardia devuelve `false` mientras `ocupado()`; «Cancelar» está deshabilitado. No queda un diálogo imposible de cerrar: `llamar-api.ts:35` pone tiempo límite a la petición y `resolver()` siempre libera `ocupado`. Si la red falla, «Reintentar» repite la misma clave, así que el movimiento no se duplica.
- K4 PASA: `traspaso-detalle.ts` vacía el campo, encola en `ColaDeLectura` y deshabilita «Confirmar recepción» con `lecturaPendiente()`. Las lecturas con error se pueden reintentar o descartar, así que nada se queda bloqueado. La cola cuenta en `hayCaptura`.
- K5 PASA: Enter en las cantidades recibida y dañada devuelve el foco a la lectura (compra y traspaso). En el envío selecciona el texto.
- Código ajeno visible que no bloquea «Confirmar recepción»: es aceptable y **no bloquea la aprobación**. SPEC-INV-002 no pide bloquear la confirmación por un código que no pertenece al traspaso. Ese código no suma nada, queda a la vista con la opción de descartarlo, y la diferencia física se registra como faltante o daño (§ criterios). Hay una diferencia con compras, que sí bloquea: el coordinador decide si unificar.
- Pruebas filtradas (6 `spec` tocados, `flock` angular.lock): 6 de 6 archivos pasan.
- Mutaciones, 3 de 3 muertas: M1, sin `if (this.ocupado()) return false` en la guardia del movimiento, falla la prueba de K2. M2, sin `|| sinAgregar` en compra, falla 1. M3, sin `lecturaPendiente()` en la confirmación del traspaso, fallan 2 de K4.
- Seguridad y fronteras: no hay cambios de permisos ni de contratos, y nada del giro. Importar `ColaDeLectura` de `../ventas` ya tenía precedente en `compras/compra-detalle.ts:57`.
- Observaciones (no bloquean): la rama está atrasada respecto de origin/main, solo en documentación, y hay que integrarla antes de fusionar. `inventarios/LEEME.md` quedó pendiente fuera de la reserva. La batería completa la corre la CI.
- Limpieza: sin procesos ni contenedores propios. Copia temporal borrada.

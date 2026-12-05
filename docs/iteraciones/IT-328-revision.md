# IT-328 — Revisión (venta y dinero, DEC-170; cubre la acotada)

**Veredicto: FALLA** (ciclo 1 de 2). Commit revisado: `5e187a8d`.

- PASA reserva: los 9 archivos del diff están en la ficha.
- PASA T1: `ventas/venta-mostrador.ts:1266-1270`. Enter con cantidad válida enfoca la búsqueda; con error se queda y selecciona. La captura manual no cambia (`valorChange` sigue igual, `:410`).
- PASA T2: `ventas/dialogos-venta.ts:413` (guardia) y `:386-394` («Cerrar» deshabilitado). La venta en espera no se pierde; un segundo «Recuperar» se frena (`recuperando`, ya existía) y no se duplica.
- PASA T4: `autorizacion/dialogo-autorizacion.ts:191`. PASA T5: `venta-mostrador.ts:1327-1330` y `:1574-1577`.
- **FALLA T3, bloqueante:** `ventas/saldo-favor-dialogo.ts:180`. `guardia = fase() === 'libre'` deja el diálogo sin salida, salvo recargar:
  - En `por-confirmar`, el reintento con 5xx o sin red vuelve a `por-confirmar` (`nucleo/comun/envio-congelado.ts:36` y `:102`). «Cancelar» está deshabilitado y Esc y la X se frenan.
  - En `enviando`, la petición va sin plazo (`nucleo/ventas/devoluciones.servicio.ts:44` y `:141`). Si el servidor no contesta, no hay salida.
  - Reproducir: aplicar con el servidor caído y reintentar. El modal queda sobre el mostrador hasta F5.
  - Los demás diálogos permiten cerrar en `por-confirmar`: `inventarios/ajuste-formulario-envio.ts:194` (con confirmación de «pudo registrarse»), `ventas/cobro-dialogo.ts:334` y `ventas/anticipo-detalle.ts:399`.
  - La «corrección mínima» del hallazgo pedía bloquear también `por-confirmar`. El coordinador decide si se cierra con confirmación, como en el precedente.
- Pruebas filtradas (4 spec: venta-mostrador, dialogos-venta, saldo-favor-dialogo, dialogo-autorizacion): 95 de 95 pasan.
- Mutaciones (3), todas detectadas por una falla limpia:
  - M1, sin guardia al recuperar: muere.
  - M2, la guardia deja cerrar en `por-confirmar`: muere (la prueba fija el comportamiento señalado arriba).
  - M3, el Enter de «Cantidad» no enfoca: muere.
- No verificado: lint, formato y build. Quedan para la CI; carga del servidor > 8 (16.6).
- Menor: la lectura hecha directamente en «Cantidad», sin teclear antes, sigue entrando como cantidad (anotado por el programador; requiere regla de negocio).
- Limpieza: sin procesos ni contenedores propios.

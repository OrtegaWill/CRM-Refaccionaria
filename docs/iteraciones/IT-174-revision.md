# IT-174 — Revisión acotada (ciclo 1 de 2), 2026-12-04

**Veredicto: PASA.** HEAD revisado c18b8018 contra 602a5c86 (IT-167 ya revisada; no se repitió).

- Reserva: los 14 archivos del cambio están en la reserva.
- Verificado: UUID v7 conservado en reintento, corrección y recarga con 404; 404 y 409 `ya_registrado` cierran sin duplicar; diario solo con identificadores y filtrado por usuario; al salir la sesión no se reenvía; sin reenvío automático; listas releídas siempre.
- Comprobación local: `ng test` filtrado (`app/inventarios/ajuste*` y `traspaso*`): 5 archivos, 67/67.
- Mutaciones: no se repitieron (encargo de solo lectura); las tres de la ficha constan como muertas y las pruebas que las matan existen.
- No verificado: batería completa, lint, formato y Windows (CI); no hay PR.

## Menores (no bloquean)

1. `app/inventarios/ajuste-formulario-envio.ts` (`avisarRecuperadas`) con `nucleo/comun/operacion-con-diario.ts` (`consultarEntrada`): tras recargar, el 404 borra la anotación y el identificador queda solo en memoria; si se cierra el panel sin enviar, el siguiente lleva otro. Solo duplicaría si el original llegara después.
2. Mismo archivo (`guardarCierre`, `iniciar`): el panel se puede cerrar con la consulta de recuperación en el aire; su respuesta resuelve la anotación sin que nadie vea el aviso.
3. `limpiar()` durante `recuperar`: `op.recuperadas` puede volver a llenarse (solo identificadores) si el panel siguiera vivo.
4. `ajuste-formulario-envio.spec.ts`: ningún caso anota una entrada de otro usuario; el aislamiento descansa en `sinResolver(usuarioId)`.

Limpieza: sin procesos ni contenedores propios.

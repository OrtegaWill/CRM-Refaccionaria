# IT-236 — Revisión (ciclo 1 de 2; vale como segunda revisión DEC-170)

**Veredicto: PASA** (por lectura; sin compilar ni correr pruebas, por encargo). Revisado: `ecb823ca` y `45ca2ea7` sobre `0143074f`.

- **Reserva:** PASA. Solo `ventas/venta-mostrador.ts`, `ventas/venta-credito.spec.ts`, `ventas/LEEME.md` y la ficha.
- **AC-FIN-01** (`02-requirements/criterios-aceptacion.md:316`): PASA. Al 428 `fin.credito.autorizar_excedente` se ofrecen «Pedir autorización» y «Cobrar de contado» (`venta-mostrador.ts:434-476`); pruebas en `venta-credito.spec.ts` (bloque «Venta a crédito detenida»), con constante literal propia.
- **Venta duplicada:** PASA. El 428 es definitivo «no aplicado» (`nucleo/comun/envio-congelado.ts:13`); el contado reusa el mismo `documentoId`, así que el servidor no puede registrar dos. `nuevaVenta()` no actúa con un envío sin respuesta (`cobro.ts:353-354`), y `cobrar()` solo la llama en fase `captura` (`venta-mostrador.ts:1480`).
- **Contado que conserve crédito:** PASA. `carrito.aCredito` vuelve a falso si no quedó registrado (`venta-mostrador.ts:1581`); la prueba exige `aCredito: false` y sin `autorizacionId` en `POST /pos/ventas`.
- **Clave reutilizada con otro cuerpo:** PASA. `EnvioCongelado.enviar` genera clave nueva en cada envío (`envio-congelado.ts:68`); la prueba exige `Idempotency-Key` distinta. El reintento de respuesta perdida conserva cuerpo y clave congelados.
- **Autorización consumida:** PASA. El contado no lleva autorización; «Pedir autorización» reenvía a crédito con clave nueva (SPEC-FIN-001 §5.1, línea 82). El diálogo del interceptor no se tocó.
- **Reglas inventadas:** PASA. La oferta solo aparece para esa acción, ese ticket y ese cliente; «pendiente de cobro» sin permiso de cobrar es el modo `aCredito: false` de SPEC-VEN-001:122.
- **Aislamiento, secretos, fronteras:** sin cambios en el servidor; nada sensible en pantalla ni en registros.

**Menores (no bloquean)**
1. `venta-credito.spec.ts` (`requiere`, `detenida`): el 428 simulado pide 116 con disponible 500, lo que no excede; el comentario dice que es el caso de AC-FIN-01 (excede por 1,000.00). Conviene usar `valorSolicitado` 1000 y `limiteUsuario` 500.
2. Etiqueta «Dejar de contado, pendiente de cobro»: el documento queda con saldo, no pagado. Revisar el texto con el aprobador.
3. Pendiente fuera de reserva: fila AC-FIN-01 de `docs/09-testing/matriz-trazabilidad.md` (coordinador).

**Mutaciones:** no corridas (solo lectura). El programador reporta muertas «no ofrecer contado» (5 fallas) y «contado con condición de crédito» (3 fallas); las aserciones que las matan existen.
**No verificado:** la ejecución de `ng test`, lint y build. Queda para la CI (`gh pr checks`).
Limpieza: sin procesos ni contenedores propios.

# IT-251: revisión (commit 75b3408e), ciclo 1

**Veredicto: FALLA** (solo el supuesto 2 está demostrado a medias). Revisión por lectura, sin compilar ni correr pruebas.

## Correcto
- Reserva: el cambio toca solo la prueba nueva y la ficha. Sin producto; datos ficticios.
- Supuesto 1 (400 guardado y el original ya no entra): demostrado por ruta, con código, fila en core_idempotencia y, en /pos/ventas, original válido sin venta ni pago. En las demás rutas el "original" es un cuerpo cualquiera; basta, porque el filtro compara el resumen antes de ejecutar.
- Supuesto 3 y los cuatro matices: tienen aserción y concuerdan con IdempotenciaMiddleware.cs.
- Esperas: todas acotadas (60 s en las señales, 300 s por caso).

## Falta
1. refaccionarias-platform/src/backend/Pruebas/Integracion/Transversales/SondaDeClaveSinCuerpoPruebas.cs:204: tras cancelar, GET 200 del documento existe igual sin cancelar. Afirmar el estado cancelado.
2. refaccionarias-platform/src/backend/Pruebas/Integracion/Transversales/SondaDeClaveSinCuerpoPruebas.cs:310: GET 200 del anticipo no demuestra que la consulta vea aplicar, devolver ni el reembolso. Afirmar en el cuerpo cada identificador o importe resultante.
3. refaccionarias-platform/src/backend/Pruebas/Integracion/Transversales/SondaDeClaveSinCuerpoPruebas.cs:241: no se consulta el pago negativo del reembolso por devolución.
4. refaccionarias-platform/src/backend/Pruebas/Integracion/Transversales/SondaDeClaveSinCuerpoPruebas.cs:276: no se consulta el documento a crédito.
   Hasta cubrir 1 a 4, "los tres supuestos se cumplen" en la ficha excede lo probado.

## Menores (no bloquean)
- refaccionarias-platform/src/backend/Pruebas/Integracion/Transversales/SondaDeClaveSinCuerpoPruebas.cs:356: la ventana de 2 s no da falsos rojos, pero en una máquina lenta puede pasar sin que la sonda haya llegado al candado (en ambos casos el código final sería el mismo). Mejor comprobar la espera del candado en MySQL.
- refaccionarias-platform/src/backend/Pruebas/Integracion/Transversales/SondaDeClaveSinCuerpoPruebas.cs:139: el rechazo acepta cualquier 4xx; fijar estado y código.

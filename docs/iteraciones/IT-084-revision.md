# IT-084 — Revisión, ciclo 1 (revisor, Opus, 2026-12-03)

**FALLA.** Bloqueante: `pagos-reembolsables` rechaza `documentoTipo: "ven.anticipo"` (`PagosReembolsables.cs:27`), que SPEC-VEN-003 §5.1 usa para el tope de la devolución en dinero. Menor: sin prueba de anticipo de otra sucursal. Pasa por lectura: dinero, idempotencia, aislamiento, permisos, caja y turno.

Línea 130 (pagos menos cambio): con cambio cero se cumple; el cajero captura lo que se queda. Solo haría falta un importe en la petición si el negocio quiere dar cambio. Recomendación: aclararlo en la especificación sin cambiar el código.

## Ciclo 2 (revisor, Opus, por lectura, 2026-12-03): **PASA**

Bloqueante cerrado; el cambio de DEC-188 no crea ni pierde dinero; sin mutaciones sin restaurar. Menor: falta probar el reembolso de un anticipo cobrado con cambio.

# IT-201 — Revisión (2026-12-04, ciclo 1 de 2)

**Veredicto: NO PASA.** Un solo bloqueante, de reserva. No encontré defectos de código. HEAD revisado: `a2b7c1e8`. Revisión de solo lectura, sin compilar.

## Bloqueante

- **Archivo fuera de la reserva:** `refaccionarias-platform/src/backend/Modulos/Ventas/LEEME.md:40-43` no está en SPEC-VEN-002 §14.9 ni en la ficha (regla de exclusividad 5 y 9; L53).
- **¿Aceptable?** El contenido sí: son 5 líneas, correctas frente al código y sin nada del giro, y en los worktrees comparados no vi otra iteración abierta que toque el módulo (IT-036 muestra cambios en Ventas o `ven/`; no comprobé si sigue abierta). La regla no deja que el revisor lo dé por bueno.
- **Salida:** el coordinador amplía la reserva en la ficha con ese archivo. No hace falta cambiar código; con la reserva ampliada y el mismo código, el resultado de lo demás es favorable.

## Comprobado por lectura

- **Contrato §14.3:** campo en `POST` y `PUT`; ausente conserva, `null` borra, objeto reemplaza; siempre presente en la respuesta; validación 422 con `contextoDeBusqueda.tipo`, `.id` y `.texto`, antes del folio. Sin rutas ni permisos nuevos.
- **Núcleo:** no hay palabras del giro en las líneas agregadas a VEN ni a la migración; VEN no llama a otro módulo por `tipo` o `id`.
- **Migración `ven/0013`:** tres columnas opcionales y la restricción de las tres o ninguna; sin llave foránea ni índice. La huella `c5ceb806dc05` de `CuentasDeVentas.cs` coincide con el SHA-256 del archivo.
- **Huella de idempotencia:** el contexto se agrega solo cuando viene; la prueba compara contra un literal propio de la forma anterior.
- **Eventos y bitácora:** `.creada` y `.actualizada` y el alta y la edición (valor anterior y nuevo) lo llevan; hay prueba de reversión de la transacción.
- **Aislamiento:** lectura y actualización filtran `empresa_id` y `sucursal_id` de la sesión; SQL con parámetros. Prueba de 404 sin fuga para otra sucursal y otra empresa.
- **Conversión y PDF:** el contexto no pasa al documento de venta; el PDF imprime el texto sin rótulo.
- **Criterios 1 a 8 y mutaciones 1 a 7:** cada uno tiene una aserción en `CotizacionContextoPruebas` que lo cubre. La 8 es de interfaz.
- **Secretos y datos reales:** no vi ninguno; datos de prueba ficticios.

## No verificado

- Compilación, formato, pruebas y mutaciones: no corrí nada. Las cifras del reporte del programador no las confirmé, y sin push no hay CI.
- Regresión con la rama al día: `main` tiene cambios posteriores (Finanzas) que la rama no trae; actualizar antes de integrar.

## Menores (no bloquean)

- Criterio 8: la repetición del alta anterior a la migración se prueba por el mismo cuerpo; no vi que se repita con la misma `Idempotency-Key`.
- SPEC-VEN-002 §14 sigue rotulada «Propuesta» pese a DEC-207, y `catalogo-tablas.md` no menciona `ven/0013` (ambos fuera de la reserva; para el coordinador).

Limpieza: sin procesos ni contenedores propios.

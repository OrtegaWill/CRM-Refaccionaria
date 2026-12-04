# IT-174 — Segunda revisión (DEC-170, inventario), 2026-12-04

**Veredicto: NO PASA.** HEAD 8f982d60 (código c18b8018). Solo lectura, sin compilar ni correr pruebas.

Contra H2-2 de SPEC-INV-002 («404 si no, y se reenvía con el mismo identificador»): el identificador que recibió el 404 vive solo en memoria del panel. Si el panel se cierra antes de enviar, el siguiente lleva otro `ajusteId`/`traspasoId`. Si el original llega tarde (un POST con su transacción aún sin confirmar cuando el GET dio 404), quedan dos documentos y dos movimientos de inventario.

## Caminos que duplican (FALLA)

1. Menor 1 de la primera revisión, confirmado. Tras recargar, `OperacionConDiario.consultarEntrada` (`nucleo/comun/operacion-con-diario.ts:265`) resuelve la entrada con el 404. `avisarRecuperadas` (`app/inventarios/ajuste-formulario-envio.ts:194`) guarda el identificador solo en `this.identificador`. Al cerrar el panel sin enviar, el constructor siguiente (`:49`) usa `uuidV7()`. El comentario de `:193` promete lo contrario.
2. Mismo defecto sin recargar. Con 404 en el panel, «Corregir la captura» llama a `corregir()` (`:148`), luego a `cancelarEnvio`, luego a `terminar` (`operacion-con-diario.ts:316`), que resuelve la entrada. Al cerrar y abrir otra vez: identificador nuevo.
3. Ninguna prueba cubre «404, cerrar sin enviar, abrir y enviar». `ajuste-formulario-envio.spec.ts:236` y `:270` envían en el mismo panel.

## Arreglo exacto (dentro de la reserva)

- `bibliotecas/nucleo/inventarios/diario-de-solicitudes.ts`: agregar un espacio persistente «identificador por reutilizar», por `usuarioId` y `tipo`, que guarde solo el UUID (clave propia de localStorage, p. ej. `inv.solicitud-por-reutilizar`). Funciones: `guardarPorReutilizar(u, tipo, id)`, `porReutilizar(u, tipo)` y `soltarPorReutilizar(u, tipo, id)`, y exportarlas en `index.ts`.
- `ajuste-formulario-envio.ts`:
  - En el constructor y en `limpiar()`: `identificador = porReutilizar(usuario, tipo) ?? uuidV7()`.
  - Llamar a `guardarPorReutilizar` en `avisarRecuperadas`, cuando haya una con `existe === 'no'`, y en `consultar()`, cuando `r === 'no'` (cubre «Repetir» y «Corregir»).
  - En `resolver()`: `soltarPorReutilizar` con `r.ok`, con `ya_registrado` y con el 422 del campo, antes de generar el identificador nuevo.
- Pruebas nuevas, para los dos tipos:
  - recargar, 404, cerrar sin enviar, abrir y enviar: lleva `ANTERIOR`;
  - 404 en el panel, Corregir, cerrar, abrir y enviar: lleva el mismo identificador;
  - tras 201 o 409, el siguiente lleva otro.
- Mutación que debe morir: el constructor ignora `porReutilizar`.

## Sin otro camino de duplicado

- Reintento: misma clave, mismo cuerpo y mismo identificador.
- Sin respuesta y al recargar: se consulta antes de enviar (`:112`).
- Otra pestaña viva o una consulta «desconocido»: bloquean el envío.
- La sesión sale con el envío en el aire: la entrada sigue en el diario.
- El 422 del campo genera otro identificador, conforme a la ficha.
- Menores 2 a 4 de la primera revisión: siguen sin bloquear.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).

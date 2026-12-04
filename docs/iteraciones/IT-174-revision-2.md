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

## Ciclo 2 (commit 41186858), 2026-12-04

**Veredicto: PASA.** Revisé solo el diff, leyendo el código; no compilé ni corrí pruebas.

- Reserva: los 6 archivos están en la reserva (`ajuste-formulario-envio.ts` y su `.spec.ts`, `LEEME.md`, `nucleo/inventarios/diario-de-solicitudes.ts`, `index.ts` y la ficha).
- H2-2 corregido:
  - Guarda: la consulta `GET` guarda el identificador con el 404 (`ajuste-formulario-envio.ts:52`) antes de que `consultarEntrada` resuelva la entrada del diario. Cubre la recarga, «Corregir» y el cierre del panel con la consulta en el aire.
  - Lee: el constructor y `limpiar()` lo leen (`siguienteIdentificador`), y `enviar` lo toma de `id`.
  - Suelta: con 201, `ya_registrado`, el 422 del campo y la consulta 200.
- Almacén `inv.solicitud-por-reutilizar`: guarda solo identificadores, se filtra por usuario y tipo y vence con la antigüedad máxima del diario común.
- Pruebas: los dos caminos del ciclo 1 tienen prueba en `ajuste-formulario-envio.spec.ts`, para los dos tipos. Además, el cierre con la consulta en el aire, otra pestaña, otra persona y otro tipo. La mutación «el constructor lo ignora» consta como muerta (no la repetí).
- Sin camino de duplicado nuevo: un identificador reutilizado solo puede terminar en 409, nunca en un segundo documento.

### Menores (no bloquean)

1. Un panel que conserva un identificador que otra pestaña ya registró manda la captura nueva con él. Recibe `ya_registrado` y cierra sin crearla (lo fija la prueba «lo conserva aunque otra pestaña ya lo haya usado»). No se duplica, pero quien capturó puede creer que su solicitud quedó.
2. `limpiar()` lee lo pendiente con la sesión que esté activa en ese momento. Si el panel sobreviviera a un cambio de persona, la siguiente podría salir con el identificador de la anterior: solo identificadores, sin duplicado.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).

# Pantallas de inventarios (`app/inventarios`)

Contratos: SPEC-INV-001 y SPEC-INV-002 (precisiones DEC-129). Servicio, tipos y mensajes en `bibliotecas/nucleo/inventarios`.

## Rutas y permisos

En `rutas.ts` y `permisos.ts`: existencias y kardex, valuación, reservas, negativos, resurtido, sin movimiento, almacenes, existencia inicial (`apertura`: `inv.movimiento.registrar` y `cat.costo.consultar`), conteos, ajustes y traspasos.

## Contratos que usa

- API `/inv` (`InventariosServicio`); CAT para el nombre de un producto (`conceptos.servicio.ts`); motivos de CORE (`motivos.servicio.ts`).
- Existencia inicial: `GET /inv/aperturas/plantilla` y `POST /inv/aperturas` en multiparte (`archivo`, `almacenId`, `simular`, `huella`). La captura a mano (`captura-apertura.ts`, IT-080) arma el CSV `codigo,cantidad,costo_unitario`; la línea N es la fila N + 1.

## Trampas

- Cantidades y costos: `comun-inv.ts` y `@nucleo/comun/decimal`; la coma no se acepta.
- Lo que mueve inventario sin respuesta se congela (`EnvioCongelado`) y se repite con la misma clave.
- Captura a medias: `captura-sesion.ts`. En la existencia inicial y en el conteo avisa al cerrar sesión, al recargar y al cambiar de pantalla (`canDeactivate` en `rutas.ts`). Al simular, el navegador quita el foco a lo bloqueado: `captura-apertura.ts` lo devuelve.
- Orden de bloqueos: es del servidor (ver el LEEME del módulo Inventarios); las pantallas no bloquean nada.
- `lista-inv.ts` (la usan INV, COM, VEN, crédito y AUT): `recargar()` relee la misma página sin quitar filas ni foco (`conservarFilas` de `ui-tabla`) y, si falla, conserva lo mostrado con aviso; se limpia al cambiar filtros o página, con lista vacía y con error de sesión, permiso o inexistente (IT-095).
- Un total que viaja con las filas no se escribe dentro de `consulta`: se usa `ResumenVigente` (`lista-inv-resumen.ts`, IT-162).
- La solicitud de ajuste o traspaso sin respuesta se congela solo en memoria (sin diario: el cuerpo no lleva identificador de la terminal); el panel avisa antes de cerrarse (`ajuste-formulario-envio.ts`).
- Tras un error en una acción de fila (liberar, activar o desactivar) se vuelve a leer la lista: la `version` puede estar vieja.

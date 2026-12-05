# Pantallas de usuarios (`app/administracion/usuarios`)

Contratos: SPEC-CORE-001 §5, §5.1 y §11. Servicio y tipos en `bibliotecas/nucleo/administracion`.

## Rutas y permisos

Lista, alta y ficha en panel lateral; todo exige `core.usuario.administrar` (asignar pide además roles y sucursales).

## Contratos que usa

`/core/usuarios` (incluidos `asignaciones` y `GET {id}/accesos?pagina&tamano`), `/core/roles`, `/core/sucursales` y `/core/empresas`.

## Trampas

- Abrir la ficha pide asignaciones y accesos: las pruebas deben responder las dos peticiones (`abrirFicha`).
- Historial de accesos (`usuario-accesos.ts`): `activa` es el estado guardado, no «conectado». Sucursal por nombre solo si la ficha tiene el catálogo; terminal por identificador abreviado (duda A4). Motivos: `MotivosDeSesion` del servidor; uno nuevo sale «Motivo sin descripción».

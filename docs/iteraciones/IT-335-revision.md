# IT-335 — Revisión (DEC-170, cubre la acotada) — 2026-12-05

**Veredicto: PASA.** Base `fb92f497`, actualizada contra `origin/main`.

- Exclusividad: PASA. Los 15 archivos del diff están en la reserva de la ficha.
- Pruebas filtradas (`flock -o -w 900 /tmp/claude-0/angular.lock`, copia propia): 6 archivos (`crm/registro`, `crm/nueva-tarea`, `credito/linea-credito`, `administracion/{usuarios,pcs,roles}`) en verde.
- Mutaciones (3, todas mueren): M1 `crm/panel-registro.ts:186` guardia sin envío en vuelo → 2 fallas; M2 `credito/linea-credito.ts:185` sin `releer()` al cerrar sin `true` → 1 falla; M3 `administracion/usuarios/usuario-nuevo.ts:219` guardia que ignora el vuelo → 1 falla.
- F1 sin duplicar sin aviso: PASA. Cierre en vuelo solo tras confirmación que dice que pudo quedar guardado; cierra con `'sin-confirmar'` (verdadero) y `crm/tareas.ts:342`, `crm/seguimiento-del-tercero.ts:161` y `crm/cotizaciones.ts:337` releen; la respuesta tardía se avisa.
- F3 contraseña temporal: PASA. En vuelo no se cierra sin confirmar; la confirmación advierte que la temporal no se mostrará; el aviso tardío no incluye la contraseña y el campo se vacía (`usuario-nuevo.ts:150`).
- F4 ficha releída: PASA. Estado y motivo cuentan como captura (`linea-formulario.ts:372-378`); `linea-credito.ts:195-196` relee siempre al cerrar y `alResponderTarde` relee con la respuesta tardía.
- F5 y diálogos con salida: PASA. Rol con comparación contra lo leído y `true` al soltar; en todos, «Cancelar», `Esc`, X y fondo pasan por `intentarCerrar` y confirmación, nunca quedan sin salida.
- Seguridad: sin cambios de permisos ni datos sensibles en avisos; sin secretos.

Observaciones (no bloquean):
1. Si tras soltar el panel el envío termina en `por-confirmar`, no hay aviso ni segunda relectura (`linea-formulario.ts:236`, igual en CRM).
2. `guardarCierreConEnvio` está duplicada en `crm/panel-nueva-tarea.ts:477` y `administracion/usuarios/usuario-nuevo.ts:205`; candidata a `@ui`/compartido en otra iteración.
3. `usuarios.ts` y `pcs.ts` no releen al cerrar sin confirmar (fuera de reserva, declarado por el programador).

Limpieza: sin procesos ni contenedores propios.

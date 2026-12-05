# IT-318 — Revisión acotada (2026-12-05)

## Veredicto vigente (ciclo 2, commit 1c67b2ab): PASA

- Hallazgo 1 corregido: `database/migrations/crm/0002_indices_del_historial_por_sucursal.sql:7-8` conserva `ix_crm_interaccion_tercero` y agrega `ix_crm_interaccion_tercero_sucursal`. Sonda repetida (60,000 filas, 10,000 del tercero; base propia borrada): la lista sin sucursal usa el índice anterior en orden inverso, 20 filas, 0.16 ms después (0.66 antes), sin `Sort`; conteo 2.5 y 2.4 ms. La 0002 aplica sobre los datos de la 0001.
- Hallazgo 2 corregido: `VolumenDeCrmPruebas.cs` mide la lista (dos llamadas, meta 500 ms) y exige índice y ausencia de `Sort`. Los umbrales anteriores no cambian.
- Huella `efed27c40018` coincide (`CuentasDeCrm.cs:15`); cambios dentro de la reserva.
- Condición pendiente, no verificada aquí: `volumen.yml` en GitHub. Según el programador, la primera llamada del historial falló con carga 17-18 (749 ms) y la de la lista dio 499 ms de 500 con carga 10-12.
- No verificado: volumen (por encargo), batería, arquitectura e integración `Crm.` (no repetida con esta 0002; la corre la CI).

Limpieza: sin procesos ni contenedores propios.

---

## Ciclo 1 (commits 6c81fbb5 y 4bdd5d7a, sustituido)

### Veredicto: FALLA

1. **Empeora otra consulta de CRM.** `Modulos/Crm/Crm.Aplicacion/Interacciones.cs:183-191` (lista de interacciones del tercero) filtra por empresa y tercero, sin sucursal, y ordena por `momento DESC, id DESC`. `database/migrations/crm/0002_indices_del_historial_por_sucursal.sql:5-7` pone `sucursal_id` antes de `momento` y el índice ya no da ese orden. Comprobado en base propia (60,000 filas, 10,000 del tercero; ya borrada): antes, recorrido inverso del índice con 20 filas, 0.34 ms; después, ordena las 10,000, 27.7 ms (unas 80 veces; crece con el historial del tercero). El conteo pasa de 2.5 a 4.3 ms (una sola medición).
2. **Sin prueba que lo detecte.** `Pruebas/Integracion/Crm/VolumenDeCrmPruebas.cs:103-110` solo exige planes de las consultas con sucursal; la lista sin sucursal no se mide.

Se corrige sin editar la 0002 solo si aún no se ha aplicado en ninguna instalación (no está en `origin/main`, así que puede cambiarse en la rama, con su huella).

### Pasa
- Archivos dentro de la reserva (migración nueva, LEEME, huella, prueba de volumen, ficha).
- 0002 sobre datos de la 0001: aplica con 60,000 filas en `crm_interaccion` (`crm_tarea` vacía y sin llaves foráneas en la sonda). Cada `ALTER` es una sentencia; si falla la segunda, no queda registrada y repetir el guion es válido porque los nombres de índice se conservan (`EjecutorMigraciones.AplicarAsync`; `database/LEEME.md`: MySQL no revierte DDL).
- Convención de nombre y huella en `CuentasDeCrm.cs:15`.
- Umbrales de volumen sin cambios; solo se agregan aserciones.
- Las otras consultas leídas de `crm_tarea` por tercero llevan sucursal y no ordenan por `creado_en` salvo el historial.

### No verificado
Volumen (por encargo), batería, arquitectura e integración filtrada (se toma el reporte del programador; las corre la CI).

Limpieza: sin procesos ni contenedores propios.

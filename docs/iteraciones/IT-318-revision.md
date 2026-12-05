# IT-318 — Revisión acotada (2026-12-05, commits 6c81fbb5 y 4bdd5d7a)

## Veredicto: FALLA

1. **Empeora otra consulta de CRM.** `Modulos/Crm/Crm.Aplicacion/Interacciones.cs:183-191` (lista de interacciones del tercero) filtra por empresa y tercero, sin sucursal, y ordena por `momento DESC, id DESC`. `database/migrations/crm/0002_indices_del_historial_por_sucursal.sql:5-7` pone `sucursal_id` antes de `momento` y el índice ya no da ese orden. Comprobado en base propia (60,000 filas, 10,000 del tercero; ya borrada): antes, recorrido inverso del índice con 20 filas, 0.34 ms; después, ordena las 10,000, 27.7 ms (unas 80 veces; crece con el historial del tercero). El conteo pasa de 2.5 a 4.3 ms (una sola medición).
2. **Sin prueba que lo detecte.** `Pruebas/Integracion/Crm/VolumenDeCrmPruebas.cs:103-110` solo exige planes de las consultas con sucursal; la lista sin sucursal no se mide.

Se corrige sin editar la 0002 solo si aún no se ha aplicado en ninguna instalación (no está en `origin/main`, así que puede cambiarse en la rama, con su huella).

## Pasa
- Archivos dentro de la reserva (migración nueva, LEEME, huella, prueba de volumen, ficha).
- 0002 sobre datos de la 0001: aplica con 60,000 filas en `crm_interaccion` (`crm_tarea` vacía y sin llaves foráneas en la sonda). Cada `ALTER` es una sentencia; si falla la segunda, no queda registrada y repetir el guion es válido porque los nombres de índice se conservan (`EjecutorMigraciones.AplicarAsync`; `database/LEEME.md`: MySQL no revierte DDL).
- Convención de nombre y huella en `CuentasDeCrm.cs:15`.
- Umbrales de volumen sin cambios; solo se agregan aserciones.
- Las otras consultas leídas de `crm_tarea` por tercero llevan sucursal y no ordenan por `creado_en` salvo el historial.

## No verificado
Volumen (por encargo), batería, arquitectura e integración filtrada (se toma el reporte del programador; las corre la CI).

Limpieza: sin procesos ni contenedores propios.

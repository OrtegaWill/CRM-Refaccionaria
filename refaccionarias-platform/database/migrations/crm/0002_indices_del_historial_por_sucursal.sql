-- crm/0002: la seccion «Seguimiento» del historial del tercero filtra por empresa, tercero y sucursal (SPEC-CRM-001 §6.1 puntos 9 y 13; DEC-209; IT-318).
-- Con sucursal_id dentro del indice el conteo se resuelve sin leer la tabla. Solo se rehacen dos indices secundarios, sin tocar filas: sirve igual en una instalacion
-- con datos. Cada tabla cambia en una sola sentencia, asi ninguna consulta queda sin indice a medio camino. Conservan el nombre y el inicio (empresa_id, tercero_id).

ALTER TABLE crm_interaccion
  DROP INDEX ix_crm_interaccion_tercero,
  ADD INDEX ix_crm_interaccion_tercero (empresa_id, tercero_id, sucursal_id, momento, id);

ALTER TABLE crm_tarea
  DROP INDEX ix_crm_tarea_tercero,
  ADD INDEX ix_crm_tarea_tercero (empresa_id, tercero_id, sucursal_id, creado_en, id);

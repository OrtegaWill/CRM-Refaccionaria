-- crm/0006: marcas propias de los recordatorios por la bandeja (SPEC-CRM-002 §6 punto 7, AC-CRM-08; IT-502).
-- Cada columna guarda la fecha por la que ya salio el aviso: «una sola vez» no puede depender de core_aviso, que se purga. Cambiar la fecha del registro vuelve a avisar.
-- crm_tarea ya tenia vencida_avisada_para (crm/0001). Columnas nulas sin valor por omision: no toca filas.

ALTER TABLE crm_tarea
  ADD COLUMN por_vencer_avisada_para DATE NULL;

ALTER TABLE crm_oportunidad
  ADD COLUMN por_vencer_avisada_para DATE NULL,
  ADD COLUMN vencida_avisada_para DATE NULL;

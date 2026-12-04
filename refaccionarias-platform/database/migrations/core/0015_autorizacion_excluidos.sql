-- IT-202 (BR-CORE-011; SPEC-CORE-002 §4): a quien excluyo de aprobar el modulo que pidio la solicitud. Nulo en las solicitudes sin exclusiones y en
-- las anteriores a esta migracion.
ALTER TABLE core_autorizacion
  ADD COLUMN excluidos JSON NULL AFTER reservada;

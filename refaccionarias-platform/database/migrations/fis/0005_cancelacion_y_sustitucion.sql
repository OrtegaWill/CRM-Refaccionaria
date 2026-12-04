-- SPEC-FIS-001 §6.1 punto 13 (IT-119): cancelacion y sustitucion.
-- cancelacion_id: el identificador que genera la terminal (punto 3); la base impide repetirlo. Dos nulos no chocan en MySQL.
-- cancelacion_rechazo: por que no procedio la ultima cancelacion; el comprobante vuelve a timbrado con el motivo visible.
ALTER TABLE fis_comprobante
  ADD COLUMN cancelacion_id BINARY(16) NULL AFTER cancelacion_motivo,
  ADD COLUMN cancelacion_rechazo VARCHAR(500) NULL AFTER cancelado_en,
  ADD CONSTRAINT uq_fis_comprobante_cancelacion_id UNIQUE (cancelacion_id);

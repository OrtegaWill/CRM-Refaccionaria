-- SPEC-CAT-003 §4 (IT-545): marca «por revisar» del alta urgente en mostrador. Aditiva: NULL es un concepto normal.
-- «revisado_*» los escribe el central al adoptar o unir (IT-546).
ALTER TABLE cat_concepto
  ADD COLUMN revision_estado VARCHAR(20) NULL,
  ADD COLUMN alta_sucursal_id BINARY(16) NULL,
  ADD COLUMN revisado_por BINARY(16) NULL,
  ADD COLUMN revisado_en DATETIME(3) NULL,
  ADD CONSTRAINT ck_cat_concepto_revision_estado CHECK (revision_estado IS NULL OR revision_estado IN ('por_revisar', 'adoptado', 'unido')),
  ADD INDEX ix_cat_concepto_empresa_id_revision_estado (empresa_id, revision_estado);

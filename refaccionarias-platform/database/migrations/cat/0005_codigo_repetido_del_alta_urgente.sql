-- SPEC-CAT-003 T-3 (IT-546): dos sucursales pueden dar de alta el mismo codigo sin internet; el central guarda las dos filas porque las ventas las citan.
-- La marca la escribe solo el central al aplicar el alta urgente: en la sucursal siempre es NULL y las llaves siguen como antes.
-- La llave unica va sobre una columna generada, nula en la fila repetida (en MySQL dos nulos no chocan); la busqueda por codigo conserva su indice.
ALTER TABLE cat_concepto
  ADD COLUMN revision_motivo VARCHAR(30) NULL,
  ADD COLUMN codigo_unico VARCHAR(50) GENERATED ALWAYS AS (IF(revision_motivo = 'codigo_repetido', NULL, codigo)) VIRTUAL,
  ADD CONSTRAINT ck_cat_concepto_revision_motivo CHECK (revision_motivo IS NULL OR revision_motivo = 'codigo_repetido'),
  DROP INDEX uq_cat_concepto_empresa_id_codigo,
  ADD CONSTRAINT uq_cat_concepto_empresa_id_codigo UNIQUE (empresa_id, codigo_unico),
  ADD INDEX ix_cat_concepto_empresa_id_codigo (empresa_id, codigo);

ALTER TABLE cat_codigo
  ADD COLUMN revision_motivo VARCHAR(30) NULL,
  ADD COLUMN valor_unico VARCHAR(50) GENERATED ALWAYS AS (IF(revision_motivo = 'codigo_repetido', NULL, valor)) VIRTUAL,
  ADD CONSTRAINT ck_cat_codigo_revision_motivo CHECK (revision_motivo IS NULL OR revision_motivo = 'codigo_repetido'),
  DROP INDEX uq_cat_codigo_empresa_id_valor,
  ADD CONSTRAINT uq_cat_codigo_empresa_id_valor UNIQUE (empresa_id, valor_unico),
  ADD INDEX ix_cat_codigo_empresa_id_valor (empresa_id, valor);

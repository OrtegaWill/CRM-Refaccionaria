-- ven/0015: unidad del cliente en el documento de venta (SPEC-VEN-004 §4; US-VEN-030a; IT-598).
-- unidad_id: la unidad de TER (sin llave foranea: VEN la valida por contrato y no lee tablas de TER). unidad_identificador y unidad_descripcion son la copia
-- de lo que era la unidad al vender (BR-VEN-007): si la unidad cambia de propietario o de datos, el documento no cambia. Nulas sin unidad y en las filas anteriores.
ALTER TABLE ven_documento
  ADD COLUMN unidad_id BINARY(16) NULL AFTER cliente_nombre,
  ADD COLUMN unidad_identificador VARCHAR(50) NULL AFTER unidad_id,
  ADD COLUMN unidad_descripcion VARCHAR(200) NULL AFTER unidad_identificador,
  ADD INDEX ix_ven_documento_empresa_id_unidad_id (empresa_id, unidad_id);

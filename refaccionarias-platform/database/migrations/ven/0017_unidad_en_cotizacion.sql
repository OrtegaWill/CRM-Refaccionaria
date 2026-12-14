-- ven/0017: copia de la unidad del cliente en la cotizacion (SPEC-VEN-004 §4; FR-VEN-017; IT-608).
-- unidad_id ya existe (ven/0002). unidad_identificador y unidad_descripcion son la copia de lo que era la unidad al cotizar (BR-VEN-007), igual que en
-- ven_documento (ven/0015): si la unidad cambia de propietario o de datos, la cotizacion no cambia. Nulas sin unidad; las filas anteriores no se rellenan.
ALTER TABLE ven_cotizacion
  ADD COLUMN unidad_identificador VARCHAR(50) NULL AFTER unidad_id,
  ADD COLUMN unidad_descripcion VARCHAR(200) NULL AFTER unidad_identificador;

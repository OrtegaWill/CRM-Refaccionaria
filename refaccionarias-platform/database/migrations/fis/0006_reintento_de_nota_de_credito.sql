-- SPEC-FIS-001, enmienda de DEC-195 (IT-161): reintento de una nota de credito rechazada, descartada o cancelada.
-- reintento_de_id: el egreso fallido que este vuelve a emitir. Unico: un fallido tiene a lo mas un reintento (dos nulos no chocan en MySQL); el indice unico sirve tambien a la llave.
ALTER TABLE fis_comprobante
  ADD COLUMN reintento_de_id BINARY(16) NULL AFTER sustituye_a_id,
  ADD CONSTRAINT uq_fis_comprobante_reintento_de_id UNIQUE (reintento_de_id),
  ADD CONSTRAINT fk_fis_comprobante_reintento_de_id FOREIGN KEY (reintento_de_id) REFERENCES fis_comprobante (id),
  ADD CONSTRAINT ck_fis_comprobante_reintento_de_id CHECK (reintento_de_id IS NULL OR tipo = 'egreso');

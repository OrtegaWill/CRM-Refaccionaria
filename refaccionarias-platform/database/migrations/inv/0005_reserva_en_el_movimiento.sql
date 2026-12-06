-- SPEC-INV-001 §5.1, BR-INV-004 y BR-INV-009 (H-37, DEC-224, IT-386): el movimiento que consume una reserva guarda cual fue.
-- Sin esto, repetir el consumo con OTRA reserva del mismo producto, almacen y cantidad devolvia el movimiento anterior y la segunda reserva seguia activa.
-- Nula en todo movimiento que no consume una reserva y en los anteriores a esta migracion (ninguno de produccion: el taller aun no consume).
ALTER TABLE inv_movimiento
  ADD COLUMN reserva_id BINARY(16) NULL AFTER compensa_a_id,
  ADD INDEX ix_inv_movimiento_reserva_id (reserva_id),
  ADD CONSTRAINT fk_inv_movimiento_reserva_id FOREIGN KEY (reserva_id) REFERENCES inv_reserva (id);

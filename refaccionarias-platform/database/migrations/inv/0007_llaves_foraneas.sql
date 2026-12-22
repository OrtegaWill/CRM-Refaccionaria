-- NFR-INT-04 (IT-777): llaves foraneas de inventarios. ON DELETE y ON UPDATE RESTRICT. Sin comprobacion previa: MySQL valida las filas existentes al hacer ADD FOREIGN KEY y falla si hay huerfanas, sin cambiar nada.
-- No llevan llave: core_autorizacion (no llega al central) y las que modelo-logico §8 no admite (IT-777, pendiente de enmienda).

ALTER TABLE inv_saldo
  ADD INDEX ix_inv_saldo_ultimo_movimiento_id (ultimo_movimiento_id),
  ADD CONSTRAINT fk_inv_saldo_ultimo_movimiento_id FOREIGN KEY (ultimo_movimiento_id) REFERENCES inv_movimiento (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- NFR-INT-04 (IT-777): llaves foraneas de reportes. ON DELETE y ON UPDATE RESTRICT. Sin comprobacion previa: MySQL valida las filas existentes al hacer ADD FOREIGN KEY y falla si hay huerfanas, sin cambiar nada.
-- No llevan llave: core_autorizacion (no llega al central) y las que modelo-logico §8 no admite (IT-777, pendiente de enmienda).

ALTER TABLE rep_exportacion
  ADD INDEX ix_rep_exportacion_solo_usuario_id (solo_usuario_id),
  ADD CONSTRAINT fk_rep_exportacion_solo_usuario_id FOREIGN KEY (solo_usuario_id) REFERENCES core_usuario (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

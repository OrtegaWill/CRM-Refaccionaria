-- NFR-INT-04 (IT-777): llaves foraneas de catalogo. ON DELETE y ON UPDATE RESTRICT. Sin comprobacion previa: MySQL valida las filas existentes al hacer ADD FOREIGN KEY y falla si hay huerfanas, sin cambiar nada.
-- No llevan llave: core_autorizacion (no llega al central) y las que modelo-logico §8 no admite (IT-777, pendiente de enmienda).

ALTER TABLE cat_concepto
  ADD INDEX ix_cat_concepto_alta_sucursal_id (alta_sucursal_id),
  ADD CONSTRAINT fk_cat_concepto_alta_sucursal_id FOREIGN KEY (alta_sucursal_id) REFERENCES core_sucursal (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE cat_importacion
  ADD INDEX ix_cat_importacion_sucursal_id (sucursal_id),
  ADD CONSTRAINT fk_cat_importacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

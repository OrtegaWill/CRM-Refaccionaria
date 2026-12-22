-- NFR-INT-04 (IT-777): llaves foraneas de catalogo. No borra ni corrige datos: si hay huerfanas, falla.
-- ON DELETE y ON UPDATE RESTRICT. Las columnas hacia core_autorizacion no llevan llave: core_autorizacion no llega al central todavia (AplicadorDeVentas) y el central copia autorizacion_id.

-- cat_concepto.alta_sucursal_id -> core_sucursal: si hay filas huerfanas, falla con la restriccion «ck_llave_huerfana_cat_concepto_alta_sucursal_id» (nombra tabla y columna) y no cambia nada.
DROP TEMPORARY TABLE IF EXISTS llave_huerfana_cat_concepto_alta_sucursal_id;
CREATE TEMPORARY TABLE llave_huerfana_cat_concepto_alta_sucursal_id (huerfanas BIGINT NOT NULL, CONSTRAINT ck_llave_huerfana_cat_concepto_alta_sucursal_id CHECK (huerfanas = 0));
INSERT INTO llave_huerfana_cat_concepto_alta_sucursal_id SELECT COUNT(*) FROM cat_concepto x LEFT JOIN core_sucursal p ON p.id = x.alta_sucursal_id WHERE x.alta_sucursal_id IS NOT NULL AND p.id IS NULL;
DROP TEMPORARY TABLE llave_huerfana_cat_concepto_alta_sucursal_id;
ALTER TABLE cat_concepto
  ADD INDEX ix_cat_concepto_alta_sucursal_id (alta_sucursal_id),
  ADD CONSTRAINT fk_cat_concepto_alta_sucursal_id FOREIGN KEY (alta_sucursal_id) REFERENCES core_sucursal (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- cat_importacion.sucursal_id -> core_sucursal: si hay filas huerfanas, falla con la restriccion «ck_llave_huerfana_cat_importacion_sucursal_id» (nombra tabla y columna) y no cambia nada.
DROP TEMPORARY TABLE IF EXISTS llave_huerfana_cat_importacion_sucursal_id;
CREATE TEMPORARY TABLE llave_huerfana_cat_importacion_sucursal_id (huerfanas BIGINT NOT NULL, CONSTRAINT ck_llave_huerfana_cat_importacion_sucursal_id CHECK (huerfanas = 0));
INSERT INTO llave_huerfana_cat_importacion_sucursal_id SELECT COUNT(*) FROM cat_importacion x LEFT JOIN core_sucursal p ON p.id = x.sucursal_id WHERE x.sucursal_id IS NOT NULL AND p.id IS NULL;
DROP TEMPORARY TABLE llave_huerfana_cat_importacion_sucursal_id;
ALTER TABLE cat_importacion
  ADD INDEX ix_cat_importacion_sucursal_id (sucursal_id),
  ADD CONSTRAINT fk_cat_importacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- NFR-INT-04 (IT-777): llaves foraneas de reportes. No borra ni corrige datos: si hay huerfanas, falla.
-- ON DELETE y ON UPDATE RESTRICT. Las columnas hacia core_autorizacion no llevan llave: core_autorizacion no llega al central todavia (AplicadorDeVentas) y el central copia autorizacion_id.

-- rep_exportacion.solo_usuario_id -> core_usuario: si hay filas huerfanas, falla con la restriccion «ck_llave_huerfana_rep_exportacion_solo_usuario_id» (nombra tabla y columna) y no cambia nada.
DROP TEMPORARY TABLE IF EXISTS llave_huerfana_rep_exportacion_solo_usuario_id;
CREATE TEMPORARY TABLE llave_huerfana_rep_exportacion_solo_usuario_id (huerfanas BIGINT NOT NULL, CONSTRAINT ck_llave_huerfana_rep_exportacion_solo_usuario_id CHECK (huerfanas = 0));
INSERT INTO llave_huerfana_rep_exportacion_solo_usuario_id SELECT COUNT(*) FROM rep_exportacion x LEFT JOIN core_usuario p ON p.id = x.solo_usuario_id WHERE x.solo_usuario_id IS NOT NULL AND p.id IS NULL;
DROP TEMPORARY TABLE llave_huerfana_rep_exportacion_solo_usuario_id;
ALTER TABLE rep_exportacion
  ADD INDEX ix_rep_exportacion_solo_usuario_id (solo_usuario_id),
  ADD CONSTRAINT fk_rep_exportacion_solo_usuario_id FOREIGN KEY (solo_usuario_id) REFERENCES core_usuario (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- rep_exportacion.archivo_id -> core_archivo: si hay filas huerfanas, falla con la restriccion «ck_llave_huerfana_rep_exportacion_archivo_id» (nombra tabla y columna) y no cambia nada.
DROP TEMPORARY TABLE IF EXISTS llave_huerfana_rep_exportacion_archivo_id;
CREATE TEMPORARY TABLE llave_huerfana_rep_exportacion_archivo_id (huerfanas BIGINT NOT NULL, CONSTRAINT ck_llave_huerfana_rep_exportacion_archivo_id CHECK (huerfanas = 0));
INSERT INTO llave_huerfana_rep_exportacion_archivo_id SELECT COUNT(*) FROM rep_exportacion x LEFT JOIN core_archivo p ON p.id = x.archivo_id WHERE x.archivo_id IS NOT NULL AND p.id IS NULL;
DROP TEMPORARY TABLE llave_huerfana_rep_exportacion_archivo_id;
ALTER TABLE rep_exportacion
  ADD CONSTRAINT fk_rep_exportacion_archivo_id FOREIGN KEY (archivo_id) REFERENCES core_archivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

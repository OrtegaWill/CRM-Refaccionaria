-- NFR-INT-04 (IT-777): llaves foraneas de inventarios. No borra ni corrige datos: si hay huerfanas, falla.
-- ON DELETE y ON UPDATE RESTRICT. Las columnas hacia core_autorizacion no llevan llave: core_autorizacion no llega al central todavia (AplicadorDeVentas) y el central copia autorizacion_id.

-- inv_movimiento.motivo_id -> core_motivo: si hay filas huerfanas, falla con la restriccion «ck_llave_huerfana_inv_movimiento_motivo_id» (nombra tabla y columna) y no cambia nada.
DROP TEMPORARY TABLE IF EXISTS llave_huerfana_inv_movimiento_motivo_id;
CREATE TEMPORARY TABLE llave_huerfana_inv_movimiento_motivo_id (huerfanas BIGINT NOT NULL, CONSTRAINT ck_llave_huerfana_inv_movimiento_motivo_id CHECK (huerfanas = 0));
INSERT INTO llave_huerfana_inv_movimiento_motivo_id SELECT COUNT(*) FROM inv_movimiento x LEFT JOIN core_motivo p ON p.id = x.motivo_id WHERE x.motivo_id IS NOT NULL AND p.id IS NULL;
DROP TEMPORARY TABLE llave_huerfana_inv_movimiento_motivo_id;
ALTER TABLE inv_movimiento
  ADD INDEX ix_inv_movimiento_motivo_id (motivo_id),
  ADD CONSTRAINT fk_inv_movimiento_motivo_id FOREIGN KEY (motivo_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- inv_saldo.ultimo_movimiento_id -> inv_movimiento: si hay filas huerfanas, falla con la restriccion «ck_llave_huerfana_inv_saldo_ultimo_movimiento_id» (nombra tabla y columna) y no cambia nada.
DROP TEMPORARY TABLE IF EXISTS llave_huerfana_inv_saldo_ultimo_movimiento_id;
CREATE TEMPORARY TABLE llave_huerfana_inv_saldo_ultimo_movimiento_id (huerfanas BIGINT NOT NULL, CONSTRAINT ck_llave_huerfana_inv_saldo_ultimo_movimiento_id CHECK (huerfanas = 0));
INSERT INTO llave_huerfana_inv_saldo_ultimo_movimiento_id SELECT COUNT(*) FROM inv_saldo x LEFT JOIN inv_movimiento p ON p.id = x.ultimo_movimiento_id WHERE x.ultimo_movimiento_id IS NOT NULL AND p.id IS NULL;
DROP TEMPORARY TABLE llave_huerfana_inv_saldo_ultimo_movimiento_id;
ALTER TABLE inv_saldo
  ADD INDEX ix_inv_saldo_ultimo_movimiento_id (ultimo_movimiento_id),
  ADD CONSTRAINT fk_inv_saldo_ultimo_movimiento_id FOREIGN KEY (ultimo_movimiento_id) REFERENCES inv_movimiento (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

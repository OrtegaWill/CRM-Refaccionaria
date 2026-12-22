-- NFR-INT-04 (IT-777): llaves foraneas de inventarios. No borra ni corrige datos: si hay huerfanas, falla.
-- ON DELETE y ON UPDATE RESTRICT. Las columnas hacia core_autorizacion no llevan llave: core_autorizacion no llega al central todavia (AplicadorDeVentas) y el central copia autorizacion_id.

-- inv_movimiento.motivo_id -> core_motivo: si hay filas huerfanas, falla con un mensaje propio («llave_huerfana_inv_movimiento_motivo_id») y no cambia nada.
SET @huerfanas = (SELECT COUNT(*) FROM inv_movimiento x LEFT JOIN core_motivo p ON p.id = x.motivo_id WHERE x.motivo_id IS NOT NULL AND p.id IS NULL);
SET @sentencia = IF(@huerfanas > 0, 'SELECT * FROM llave_huerfana_inv_movimiento_motivo_id', 'DO 0');
PREPARE comprobar FROM @sentencia;
EXECUTE comprobar;
DEALLOCATE PREPARE comprobar;
ALTER TABLE inv_movimiento
  ADD INDEX ix_inv_movimiento_motivo_id (motivo_id),
  ADD CONSTRAINT fk_inv_movimiento_motivo_id FOREIGN KEY (motivo_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- inv_saldo.ultimo_movimiento_id -> inv_movimiento: si hay filas huerfanas, falla con un mensaje propio («llave_huerfana_inv_saldo_ultimo_movimiento_id») y no cambia nada.
SET @huerfanas = (SELECT COUNT(*) FROM inv_saldo x LEFT JOIN inv_movimiento p ON p.id = x.ultimo_movimiento_id WHERE x.ultimo_movimiento_id IS NOT NULL AND p.id IS NULL);
SET @sentencia = IF(@huerfanas > 0, 'SELECT * FROM llave_huerfana_inv_saldo_ultimo_movimiento_id', 'DO 0');
PREPARE comprobar FROM @sentencia;
EXECUTE comprobar;
DEALLOCATE PREPARE comprobar;
ALTER TABLE inv_saldo
  ADD INDEX ix_inv_saldo_ultimo_movimiento_id (ultimo_movimiento_id),
  ADD CONSTRAINT fk_inv_saldo_ultimo_movimiento_id FOREIGN KEY (ultimo_movimiento_id) REFERENCES inv_movimiento (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

-- NFR-INT-04 (IT-826, IT-1301): diez llaves foraneas de ventas, todas con ON DELETE y ON UPDATE RESTRICT.
-- Antes de este guion, el ejecutor busca filas sin su registro padre en las relaciones declaradas abajo. Si hay alguna, no ejecuta nada y dice tabla, columna y filas.
-- Se puede repetir: hay un bloque por tabla, y solo agrega el indice y la llave si la llave no existe ya con esa misma definicion. Cada ALTER es atomico.
-- Las columnas documento_id de ven_devolucion_linea y concepto_id de ven_documento_linea ya tienen indice con ellas al frente (ven/0003, ven/0001).
-- No llevan llave: descuento_regla_id (es una copia, ven/0001), core_autorizacion (no llega al central), core_motivo (la regla de fronteras no lo admite) y, sin decidir (D3, IT-826),
-- unidad_id, turno_id, saldo_favor_id, almacen_id, movimiento_id y categoria_id.
-- Las tres llaves de cliente (hacia ter_tercero) son solo de la sucursal. En el central, un cliente puede quedar en revision sin escribirse y sus ventas deben entrar (IT-1301):
-- ahi (@modo_central = 1, lo fija el ejecutor) no se buscan sus huerfanas, queda solo el indice y, si la llave ya existia, se quita. Sin la variable vale el modo sucursal.

-- huerfanas solo sucursal: ven_anticipo.cliente_id -> ter_tercero.id
-- huerfanas solo sucursal: ven_cotizacion.cliente_id -> ter_tercero.id
-- huerfanas: ven_cotizacion_linea.concepto_id -> cat_concepto.id
-- huerfanas: ven_cotizacion_linea_autorizacion.autorizador_id -> core_usuario.id
-- huerfanas: ven_devolucion_linea.concepto_id -> cat_concepto.id
-- huerfanas: ven_devolucion_linea.documento_id -> ven_documento.id
-- huerfanas solo sucursal: ven_documento.cliente_id -> ter_tercero.id
-- huerfanas: ven_documento_linea.concepto_id -> cat_concepto.id
-- huerfanas: ven_documento_linea_autorizacion.autorizador_id -> core_usuario.id
-- huerfanas: ven_regla_descuento.concepto_id -> cat_concepto.id

SET @llave = (SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema = DATABASE() AND table_name = 'ven_anticipo' AND constraint_name = 'fk_ven_anticipo_cliente_id');
SET @indice = (SELECT COUNT(DISTINCT index_name) FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'ven_anticipo' AND index_name = 'ix_ven_anticipo_cliente_id');
SET @central = IF(@llave = 0 AND @indice = 1, 'DO 0', CONCAT('ALTER TABLE ven_anticipo ', CONCAT_WS(', ',
  IF(@llave = 1, 'DROP FOREIGN KEY fk_ven_anticipo_cliente_id', NULL),
  IF(@indice = 0, 'ADD INDEX ix_ven_anticipo_cliente_id (cliente_id)', NULL))));
SET @guion = IF(@modo_central = 1, @central, IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_anticipo' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_anticipo_cliente_id', 'cliente_id', 'ter_tercero', 'id'))) = 1,
  'DO 0',
  'ALTER TABLE ven_anticipo
    ADD INDEX ix_ven_anticipo_cliente_id (cliente_id),
    ADD CONSTRAINT fk_ven_anticipo_cliente_id FOREIGN KEY (cliente_id) REFERENCES ter_tercero (id) ON DELETE RESTRICT ON UPDATE RESTRICT'));
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @llave = (SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema = DATABASE() AND table_name = 'ven_cotizacion' AND constraint_name = 'fk_ven_cotizacion_cliente_id');
SET @indice = (SELECT COUNT(DISTINCT index_name) FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'ven_cotizacion' AND index_name = 'ix_ven_cotizacion_cliente_id');
SET @central = IF(@llave = 0 AND @indice = 1, 'DO 0', CONCAT('ALTER TABLE ven_cotizacion ', CONCAT_WS(', ',
  IF(@llave = 1, 'DROP FOREIGN KEY fk_ven_cotizacion_cliente_id', NULL),
  IF(@indice = 0, 'ADD INDEX ix_ven_cotizacion_cliente_id (cliente_id)', NULL))));
SET @guion = IF(@modo_central = 1, @central, IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_cotizacion' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_cotizacion_cliente_id', 'cliente_id', 'ter_tercero', 'id'))) = 1,
  'DO 0',
  'ALTER TABLE ven_cotizacion
    ADD INDEX ix_ven_cotizacion_cliente_id (cliente_id),
    ADD CONSTRAINT fk_ven_cotizacion_cliente_id FOREIGN KEY (cliente_id) REFERENCES ter_tercero (id) ON DELETE RESTRICT ON UPDATE RESTRICT'));
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @guion = IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_cotizacion_linea' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_cotizacion_linea_concepto_id', 'concepto_id', 'cat_concepto', 'id'))) = 1,
  'DO 0',
  'ALTER TABLE ven_cotizacion_linea
    ADD INDEX ix_ven_cotizacion_linea_concepto_id (concepto_id),
    ADD CONSTRAINT fk_ven_cotizacion_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id) ON DELETE RESTRICT ON UPDATE RESTRICT');
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @guion = IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_cotizacion_linea_autorizacion' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_cotizacion_linea_autorizacion_autorizador_id', 'autorizador_id', 'core_usuario', 'id'))) = 1,
  'DO 0',
  'ALTER TABLE ven_cotizacion_linea_autorizacion
    ADD INDEX ix_ven_cotizacion_linea_autorizacion_autorizador_id (autorizador_id),
    ADD CONSTRAINT fk_ven_cotizacion_linea_autorizacion_autorizador_id FOREIGN KEY (autorizador_id) REFERENCES core_usuario (id) ON DELETE RESTRICT ON UPDATE RESTRICT');
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @guion = IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_devolucion_linea' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_devolucion_linea_concepto_id', 'concepto_id', 'cat_concepto', 'id'), ('fk_ven_devolucion_linea_documento_id', 'documento_id', 'ven_documento', 'id'))) = 2,
  'DO 0',
  'ALTER TABLE ven_devolucion_linea
    ADD INDEX ix_ven_devolucion_linea_concepto_id (concepto_id),
    ADD CONSTRAINT fk_ven_devolucion_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id) ON DELETE RESTRICT ON UPDATE RESTRICT,
    ADD CONSTRAINT fk_ven_devolucion_linea_documento_id FOREIGN KEY (documento_id) REFERENCES ven_documento (id) ON DELETE RESTRICT ON UPDATE RESTRICT');
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @llave = (SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema = DATABASE() AND table_name = 'ven_documento' AND constraint_name = 'fk_ven_documento_cliente_id');
SET @indice = (SELECT COUNT(DISTINCT index_name) FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'ven_documento' AND index_name = 'ix_ven_documento_cliente_id');
SET @central = IF(@llave = 0 AND @indice = 1, 'DO 0', CONCAT('ALTER TABLE ven_documento ', CONCAT_WS(', ',
  IF(@llave = 1, 'DROP FOREIGN KEY fk_ven_documento_cliente_id', NULL),
  IF(@indice = 0, 'ADD INDEX ix_ven_documento_cliente_id (cliente_id)', NULL))));
SET @guion = IF(@modo_central = 1, @central, IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_documento' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_documento_cliente_id', 'cliente_id', 'ter_tercero', 'id'))) = 1,
  'DO 0',
  'ALTER TABLE ven_documento
    ADD INDEX ix_ven_documento_cliente_id (cliente_id),
    ADD CONSTRAINT fk_ven_documento_cliente_id FOREIGN KEY (cliente_id) REFERENCES ter_tercero (id) ON DELETE RESTRICT ON UPDATE RESTRICT'));
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @guion = IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_documento_linea' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_documento_linea_concepto_id', 'concepto_id', 'cat_concepto', 'id'))) = 1,
  'DO 0',
  'ALTER TABLE ven_documento_linea
    ADD CONSTRAINT fk_ven_documento_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id) ON DELETE RESTRICT ON UPDATE RESTRICT');
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @guion = IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_documento_linea_autorizacion' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_documento_linea_autorizacion_autorizador_id', 'autorizador_id', 'core_usuario', 'id'))) = 1,
  'DO 0',
  'ALTER TABLE ven_documento_linea_autorizacion
    ADD INDEX ix_ven_documento_linea_autorizacion_autorizador_id (autorizador_id),
    ADD CONSTRAINT fk_ven_documento_linea_autorizacion_autorizador_id FOREIGN KEY (autorizador_id) REFERENCES core_usuario (id) ON DELETE RESTRICT ON UPDATE RESTRICT');
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

SET @guion = IF((
  SELECT COUNT(*) FROM information_schema.key_column_usage k
  JOIN information_schema.referential_constraints r ON r.constraint_schema = k.constraint_schema AND r.table_name = k.table_name AND r.constraint_name = k.constraint_name
  WHERE k.table_schema = DATABASE() AND k.referenced_table_schema = DATABASE() AND k.table_name = 'ven_regla_descuento' AND r.delete_rule = 'RESTRICT' AND r.update_rule = 'RESTRICT'
    AND (k.constraint_name, k.column_name, k.referenced_table_name, k.referenced_column_name) IN (('fk_ven_regla_descuento_concepto_id', 'concepto_id', 'cat_concepto', 'id'))) = 1,
  'DO 0',
  'ALTER TABLE ven_regla_descuento
    ADD INDEX ix_ven_regla_descuento_concepto_id (concepto_id),
    ADD CONSTRAINT fk_ven_regla_descuento_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id) ON DELETE RESTRICT ON UPDATE RESTRICT');
PREPARE sentencia FROM @guion;
EXECUTE sentencia;
DEALLOCATE PREPARE sentencia;

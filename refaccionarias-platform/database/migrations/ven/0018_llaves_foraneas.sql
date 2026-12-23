-- NFR-INT-04 (IT-826): llaves foraneas de ventas. ON DELETE y ON UPDATE RESTRICT. Sin comprobacion previa: MySQL valida las filas existentes al hacer ADD FOREIGN KEY y falla si hay huerfanas, sin cambiar nada.
-- No llevan llave: core_autorizacion (no llega al central), unidad_id, turno_id, saldo_favor_id, almacen_id, movimiento_id y categoria_id (modelo-logico §8 no las admite; decision abierta D3, IT-826).

ALTER TABLE ven_anticipo
  ADD INDEX ix_ven_anticipo_cliente_id (cliente_id),
  ADD CONSTRAINT fk_ven_anticipo_cliente_id FOREIGN KEY (cliente_id) REFERENCES ter_tercero (id) ON DELETE RESTRICT ON UPDATE RESTRICT,
  ADD INDEX ix_ven_anticipo_motivo_id (motivo_id),
  ADD CONSTRAINT fk_ven_anticipo_motivo_id FOREIGN KEY (motivo_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_anticipo_aplicacion
  ADD INDEX ix_ven_anticipo_aplicacion_motivo_id (motivo_id),
  ADD CONSTRAINT fk_ven_anticipo_aplicacion_motivo_id FOREIGN KEY (motivo_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_cancelacion
  ADD INDEX ix_ven_cancelacion_motivo_id (motivo_id),
  ADD CONSTRAINT fk_ven_cancelacion_motivo_id FOREIGN KEY (motivo_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_cotizacion
  ADD INDEX ix_ven_cotizacion_cliente_id (cliente_id),
  ADD CONSTRAINT fk_ven_cotizacion_cliente_id FOREIGN KEY (cliente_id) REFERENCES ter_tercero (id) ON DELETE RESTRICT ON UPDATE RESTRICT,
  ADD INDEX ix_ven_cotizacion_perdida_motivo_id (perdida_motivo_id),
  ADD CONSTRAINT fk_ven_cotizacion_perdida_motivo_id FOREIGN KEY (perdida_motivo_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_cotizacion_linea
  ADD INDEX ix_ven_cotizacion_linea_concepto_id (concepto_id),
  ADD CONSTRAINT fk_ven_cotizacion_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id) ON DELETE RESTRICT ON UPDATE RESTRICT,
  ADD INDEX ix_ven_cotizacion_linea_descuento_regla_id (descuento_regla_id),
  ADD CONSTRAINT fk_ven_cotizacion_linea_descuento_regla_id FOREIGN KEY (descuento_regla_id) REFERENCES ven_regla_descuento (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_cotizacion_linea_autorizacion
  ADD INDEX ix_ven_cotizacion_linea_autorizacion_autorizador_id (autorizador_id),
  ADD CONSTRAINT fk_ven_cotizacion_linea_autorizacion_autorizador_id FOREIGN KEY (autorizador_id) REFERENCES core_usuario (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_devolucion
  ADD INDEX ix_ven_devolucion_motivo_id (motivo_id),
  ADD CONSTRAINT fk_ven_devolucion_motivo_id FOREIGN KEY (motivo_id) REFERENCES core_motivo (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_devolucion_linea
  ADD INDEX ix_ven_devolucion_linea_concepto_id (concepto_id),
  ADD CONSTRAINT fk_ven_devolucion_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id) ON DELETE RESTRICT ON UPDATE RESTRICT,
  ADD INDEX ix_ven_devolucion_linea_documento_id (documento_id),
  ADD CONSTRAINT fk_ven_devolucion_linea_documento_id FOREIGN KEY (documento_id) REFERENCES ven_documento (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_documento
  ADD INDEX ix_ven_documento_cliente_id (cliente_id),
  ADD CONSTRAINT fk_ven_documento_cliente_id FOREIGN KEY (cliente_id) REFERENCES ter_tercero (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_documento_linea
  ADD INDEX ix_ven_documento_linea_concepto_id (concepto_id),
  ADD CONSTRAINT fk_ven_documento_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id) ON DELETE RESTRICT ON UPDATE RESTRICT,
  ADD INDEX ix_ven_documento_linea_descuento_regla_id (descuento_regla_id),
  ADD CONSTRAINT fk_ven_documento_linea_descuento_regla_id FOREIGN KEY (descuento_regla_id) REFERENCES ven_regla_descuento (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_documento_linea_autorizacion
  ADD INDEX ix_ven_documento_linea_autorizacion_autorizador_id (autorizador_id),
  ADD CONSTRAINT fk_ven_documento_linea_autorizacion_autorizador_id FOREIGN KEY (autorizador_id) REFERENCES core_usuario (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

ALTER TABLE ven_regla_descuento
  ADD INDEX ix_ven_regla_descuento_concepto_id (concepto_id),
  ADD CONSTRAINT fk_ven_regla_descuento_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id) ON DELETE RESTRICT ON UPDATE RESTRICT;

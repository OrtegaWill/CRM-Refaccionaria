-- SPEC-REP-001 §6.1 punto 5 (IT-056 parte 2): el reporte de cobros se resuelve en este índice (fecha, forma, tipo, turno, importe y cambio), sin leer la tabla.
CREATE INDEX ix_pos_pago_reportes ON pos_pago (empresa_id, sucursal_id, creado_en, forma_pago_id, pagado_tipo, turno_id, importe, cambio);

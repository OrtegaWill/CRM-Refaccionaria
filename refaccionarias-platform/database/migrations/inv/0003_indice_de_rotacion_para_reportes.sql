-- SPEC-REP-001 §6.1 punto 5 (IT-056 parte 2): última salida y última entrada de cada producto y almacén (reporte sin movimiento).
CREATE INDEX ix_inv_movimiento_rotacion ON inv_movimiento (sucursal_id, concepto_id, almacen_id, tipo, creado_en);

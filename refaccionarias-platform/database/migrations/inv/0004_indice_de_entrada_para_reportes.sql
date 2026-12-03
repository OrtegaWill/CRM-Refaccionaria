-- SPEC-REP-001 §6.1 punto 5 (IT-056 parte 2): última entrada de cada producto y almacén (reporte sin movimiento), un salto por par.
CREATE INDEX ix_inv_movimiento_entrada ON inv_movimiento (sucursal_id, concepto_id, almacen_id, sentido, creado_en);

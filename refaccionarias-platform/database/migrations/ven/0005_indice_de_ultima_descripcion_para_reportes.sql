-- ven/0005: indice de apoyo a los reportes de ventas por producto y mas vendidos (SPEC-REP-001 §6.1 punto 5; IT-056). El nombre de cada producto mostrado es el de su ultima venta:
-- sin este indice cada producto recorre y ordena todas sus lineas; con el, es un solo acceso (empresa, producto, mas reciente primero).
CREATE INDEX ix_ven_documento_linea_empresa_id_concepto_id_creado_en ON ven_documento_linea (empresa_id, concepto_id, creado_en, id);

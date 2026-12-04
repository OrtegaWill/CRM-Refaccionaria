-- ven/0012: indice de la seccion "Ventas y devoluciones" de la ficha del cliente (FR-TER-009; D-34, DEC-194; IT-173).
-- Sigue el filtro (empresa, sucursal, cliente, rango de creado_en) y el orden (creado_en, id) con que se pagina; vendedor_id va al final para que
-- el conteo con alcance propio salga del indice. Sin el, el cliente con mas ventas obliga a leer todas las de la sucursal. Medido antes y despues
-- con 1,000,000 de ventas (VolumenDeHistorialDelClientePruebas).
CREATE INDEX ix_ven_documento_empresa_id_sucursal_id_cliente_id_creado_en ON ven_documento (empresa_id, sucursal_id, cliente_id, creado_en, id, vendedor_id);

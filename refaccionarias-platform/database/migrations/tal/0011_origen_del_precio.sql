-- tal/0011: origen del precio de lista en lo presupuestado y en su copia enviada (SPEC-CAT-002 §5 y §6; BR-VEN-007; AC-V2-05; IT-619).
-- precio_origen dice de donde salio precio_lista al calcularlo VEN: 'empresa' o 'sucursal'. Nulo en las filas anteriores (no se rellenan: no se sabe, D1),
-- en el cargo por diagnostico y en el precio convenido sin precio en la lista (D3). La copia enviada lo conserva y el cierre lo pasa al documento de VEN.
ALTER TABLE tal_orden_linea
  ADD COLUMN precio_origen VARCHAR(10) NULL AFTER precio_lista,
  ADD CONSTRAINT ck_tal_orden_linea_precio_origen CHECK (precio_origen IS NULL OR precio_origen IN ('empresa', 'sucursal'));

ALTER TABLE tal_presupuesto_linea
  ADD COLUMN precio_origen VARCHAR(10) NULL AFTER precio_lista,
  ADD CONSTRAINT ck_tal_presupuesto_linea_precio_origen CHECK (precio_origen IS NULL OR precio_origen IN ('empresa', 'sucursal'));

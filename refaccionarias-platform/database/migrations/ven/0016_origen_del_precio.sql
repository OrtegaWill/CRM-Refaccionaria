-- ven/0016: origen del precio de lista en la copia de lo vendido (SPEC-CAT-002 §5 y §6; US-CAT-011b; BR-VEN-007; IT-603).
-- precio_origen dice de donde salio precio_lista al resolverlo el catalogo: 'empresa' o 'sucursal'. Nulo en las filas anteriores (no se rellenan: no se sabe),
-- en la copia que trae otro modulo (taller, IT-603 D1) y en el precio convenido sin precio de lista (D4). Al convertir una cotizacion se copia el cotizado.
ALTER TABLE ven_documento_linea
  ADD COLUMN precio_origen VARCHAR(10) NULL AFTER precio_lista,
  ADD CONSTRAINT ck_ven_documento_linea_precio_origen CHECK (precio_origen IS NULL OR precio_origen IN ('empresa', 'sucursal'));

ALTER TABLE ven_cotizacion_linea
  ADD COLUMN precio_origen VARCHAR(10) NULL AFTER precio_lista,
  ADD CONSTRAINT ck_ven_cotizacion_linea_precio_origen CHECK (precio_origen IS NULL OR precio_origen IN ('empresa', 'sucursal'));

-- core/0012: la serie de la venta se llama ven.venta (IT-051; SPEC-VEN-001 5.1). Hasta hoy CORE creaba ven.documento y VEN pedia ven.venta,
-- asi que ninguna venta real obtenia folio. Se renombra la serie existente conservando prefijo, siguiente y folios_emitidos.
-- Si la sucursal ya tiene una ven.venta (creada a mano), esa gana y la ven.documento queda como esta: no se choca con el unico (sucursal, tipo).
UPDATE core_serie_folio d
SET d.tipo_documento = 'ven.venta'
WHERE d.tipo_documento = 'ven.documento'
  AND NOT EXISTS (SELECT 1 FROM (SELECT sucursal_id FROM core_serie_folio WHERE tipo_documento = 'ven.venta') v WHERE v.sucursal_id = d.sucursal_id);

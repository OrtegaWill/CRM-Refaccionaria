-- fis/0004: nota de credito por devolucion (SPEC-FIS-001 §6.1 punto 13, BR-FIS-003, iteracion F, IT-117).
-- Las tablas ya estan en fis/0002 (papel 'corrige', devolucion_id y la llave unica devolucion_activa). Aqui solo los valores del contador de F13 [CONT]:
-- tipo de relacion, uso y forma de pago del egreso. Nacen vacios: sin los tres no se emite ningun egreso (lo fiscal espera respuesta expresa, DEC-098).

INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f20008'), 'fis.egreso_tipo_relacion', 'fis', 'Tipo de relacion del egreso por devolucion con su factura (F13). Vacio: no se emite egreso.', 'lista', JSON_ARRAY('01', '03'), NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f20009'), 'fis.egreso_uso_cfdi', 'fis', 'Uso del CFDI del egreso por devolucion de una factura nominativa (F13). Vacio: no se emite egreso.', 'texto', NULL, NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f2000a'), 'fis.egreso_forma_pago', 'fis', 'De donde sale la forma de pago del egreso por devolucion (F13): factura = la de la factura. Vacio: no se emite egreso.', 'lista', JSON_ARRAY('factura'), NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3));

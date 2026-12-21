-- SPEC-CAT-001 5.1, enmienda DEC-296 punto 4 (IT-752): la importacion asigna impuestos (columna impuesto) o aplica los de omision de la empresa.
-- Tres contadores del resumen de la importacion, en 0 en una simulacion con errores y en una carga fallida.
ALTER TABLE cat_importacion
  ADD COLUMN impuestos_asignados INT NOT NULL DEFAULT 0,
  ADD COLUMN impuestos_por_omision INT NOT NULL DEFAULT 0,
  ADD COLUMN conceptos_nuevos_sin_impuesto INT NOT NULL DEFAULT 0,
  ADD CONSTRAINT ck_cat_importacion_impuestos CHECK (impuestos_asignados >= 0 AND impuestos_por_omision >= 0 AND conceptos_nuevos_sin_impuesto >= 0);

-- Parametro de la empresa (BR-CORE-013): claves de impuestos activos separadas por barra vertical que reciben los conceptos nuevos de una importacion cuya celda
-- impuesto va vacia o sin la columna. Vacio (ninguno) por omision: el sistema no pone ninguna clave ni tasa. Solo la importacion lo usa.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c40001'), 'cat.importacion.impuestos_por_omision', 'cat',
   'Claves de impuestos activos del catalogo, separadas por barra vertical, que reciben los conceptos nuevos de una importacion cuya celda impuesto va vacia o sin esa columna. Vacio: ninguno. Solo la usa la importacion.',
   'texto', NULL, NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3));

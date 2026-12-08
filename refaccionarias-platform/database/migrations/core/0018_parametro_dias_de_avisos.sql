-- IT-436 (AV2; SPEC-CORE-003 §6.5 y §12): dias que se conservan los avisos leidos por todos sus destinatarios antes de purgarse.
-- Sin valor por omision (vacio): el dato lo fija el dueno; pendiente de dato. Vacio = la tarea core.avisos.purgar solo borra los avisos caducados.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10004'), 'core.avisos.dias_leidos', 'core',
   'Dias que se conservan los avisos leidos por todos sus destinatarios, contados desde la ultima lectura. Vacio: solo se purgan los avisos caducados.', 'entero', NULL, 1, NULL, 'empresa', '', UTC_TIMESTAMP(3));

-- IT-469 (SPEC-REP-002 §5.1 y DN-R-02): rangos de dias de vencido de la antiguedad de saldos, texto «1-30,31-60,61+».
-- Sin valor por omision (vacio): el dato lo fija el dueno; pendiente de dato. Vacio = el reporte responde 422 rep.antiguedad.sin_rangos.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000e50007'), 'rep.antiguedad.rangos', 'rep', 'Rangos de dias de vencido de la antiguedad de saldos, separados por coma (1-30,31-60,61+). Vacio: el reporte no se emite.', 'texto', NULL, NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3));

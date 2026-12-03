-- Parametros tecnicos de REP (SPEC-REP-001 §6.1 punto 1, nivel empresa). Son valores de ingenieria y no del negocio: limites para que una consulta en linea no frene el mostrador.
-- REP no tiene tablas de datos de negocio; rep_exportacion llega con la exportacion en segundo plano.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000e50001'), 'rep.periodo_maximo_dias', 'rep', 'Dias maximos del periodo de un reporte en linea.', 'entero', NULL, 1, 3650, 'empresa', '93', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000e50002'), 'rep.periodo_maximo_exportacion_dias', 'rep', 'Dias maximos del periodo de una exportacion.', 'entero', NULL, 1, 3650, 'empresa', '1100', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000e50003'), 'rep.filas_en_linea', 'rep', 'Filas maximas de un reporte que se entrega en linea; mas se exporta.', 'entero', NULL, 100, 100000, 'empresa', '5000', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000e50004'), 'rep.filas_maximas_hoja', 'rep', 'Filas maximas de una exportacion a hoja de calculo.', 'entero', NULL, 1000, 1000000, 'empresa', '200000', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000e50005'), 'rep.filas_maximas_pdf', 'rep', 'Filas maximas de una exportacion a PDF.', 'entero', NULL, 100, 100000, 'empresa', '5000', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000e50006'), 'rep.exportacion_horas', 'rep', 'Horas que se conserva el archivo de una exportacion terminada.', 'entero', NULL, 1, 720, 'empresa', '72', UTC_TIMESTAMP(3));

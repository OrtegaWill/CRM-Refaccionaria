-- fis/0003: factura global por periodo y por sucursal (SPEC-FIS-001 §6.1 puntos 5 y 12, iteracion G, IT-092).
-- Cierra el pendiente de fis/0002: la llave de global viva unica por tramo necesita el numero de parte (T8). parte es nulo en los comprobantes que no son globales.
-- La llave cuenta solo las globales vivas: una rechazada, descartada o cancelada libera su tramo y sus ventas (columna activo de fis_comprobante_documento).

ALTER TABLE fis_comprobante
  ADD COLUMN parte INT NULL AFTER periodicidad,
  ADD COLUMN global_viva_sucursal BINARY(16) GENERATED ALWAYS AS (
    IF(tipo = 'global' AND estado NOT IN ('rechazado', 'descartado', 'cancelado'), sucursal_id, NULL)) STORED AFTER sustituto_vivo,
  ADD CONSTRAINT uq_fis_comprobante_global_viva UNIQUE (global_viva_sucursal, periodo_desde, periodo_hasta, parte),
  ADD CONSTRAINT ck_fis_comprobante_global CHECK (
    (tipo = 'global' AND parte >= 1 AND periodo_desde IS NOT NULL AND periodo_hasta IS NOT NULL AND periodo_desde <= periodo_hasta AND periodicidad IS NOT NULL)
    OR (tipo <> 'global' AND parte IS NULL));

-- Parametros de la global (punto 5) [CONT] (F5, T8). Sin periodicidad no se emite global. La semanal no se ofrece mientras el contador no defina la semana que cruza de mes (F5):
-- la lista solo admite diaria y mensual.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f20005'), 'fis.global_periodicidad', 'fis', 'Periodicidad de la factura global. Vacio: no se emite global.', 'lista', JSON_ARRAY('diaria', 'mensual'), NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f20006'), 'fis.global_automatica', 'fis', 'Emite sola la global al cerrar el periodo.', 'logico', NULL, NULL, NULL, 'empresa', 'false', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f20007'), 'fis.global_maximo_documentos', 'fis', 'Ventas como maximo en una global; las demas van en otra parte del mismo periodo.', 'entero', NULL, 1, NULL, 'empresa', '1000', UTC_TIMESTAMP(3));

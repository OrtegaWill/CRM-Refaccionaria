-- ven/0013: contexto de la busqueda en la cotizacion (SPEC-VEN-002 §14.4; D-13, DEC-204, DEC-207; IT-201).
-- Tipo e identificador son opacos para VEN: sin llave foranea, sin indice y sin tabla nueva. El texto es la copia que entrego la interfaz al guardar.
-- Solo agrega columnas; las cotizaciones anteriores quedan sin contexto y no se rellenan. Las tres van nulas o las tres con valor.
ALTER TABLE ven_cotizacion
  ADD COLUMN contexto_tipo VARCHAR(60) COLLATE utf8mb4_bin NULL AFTER observaciones,
  ADD COLUMN contexto_id BINARY(16) NULL AFTER contexto_tipo,
  ADD COLUMN contexto_texto VARCHAR(200) NULL AFTER contexto_id,
  ADD CONSTRAINT ck_ven_cotizacion_contexto_completo CHECK (
    (contexto_tipo IS NULL AND contexto_id IS NULL AND contexto_texto IS NULL)
    OR (contexto_tipo IS NOT NULL AND contexto_id IS NOT NULL AND contexto_texto IS NOT NULL));

-- cat/0002: importacion de mas de 5 000 filas en segundo plano (SPEC-CAT-001 §5.1; DEC-116 punto 10; IT-023).
-- El archivo se guarda hasta que se aplica y entonces se borra (contenido). huella: SHA-256 del archivo, la de su simulacion. sucursal_id: la de quien lo
-- pidio, para aplicarlo con su misma identidad. intentos: reintentos tras un fallo; el estado «procesando» que quedo por un paro del servidor se retoma.
-- estado: simulada, aplicada, procesando (en cola o corriendo: se retoma tras un paro) o fallida (con errores de fila o agotados los intentos).
-- Los registros que cat/0001 permitia como «con_errores» pasan a «fallida».
-- Aplicarlo de nuevo no duplica nada: la fila se identifica por el codigo y un precio igual no se escribe otra vez.
ALTER TABLE cat_importacion
  ADD COLUMN sucursal_id BINARY(16) NULL AFTER empresa_id,
  ADD COLUMN contenido LONGBLOB NULL,
  ADD COLUMN huella CHAR(64) NULL,
  ADD COLUMN intentos INT NOT NULL DEFAULT 0,
  ADD COLUMN detalle VARCHAR(500) NULL,
  ADD COLUMN avance INT NOT NULL DEFAULT 0,
  ADD INDEX ix_cat_importacion_estado_creado_en (estado, creado_en);

ALTER TABLE cat_importacion DROP CHECK ck_cat_importacion_estado;
UPDATE cat_importacion SET estado = 'fallida' WHERE estado = 'con_errores';
ALTER TABLE cat_importacion
  ADD CONSTRAINT ck_cat_importacion_estado CHECK (estado IN ('simulada', 'aplicada', 'procesando', 'fallida')),
  ADD CONSTRAINT ck_cat_importacion_intentos CHECK (intentos >= 0),
  ADD CONSTRAINT ck_cat_importacion_avance CHECK (avance BETWEEN 0 AND 100);

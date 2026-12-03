-- aut/0002: carga del paquete del catalogo en segundo plano (SPEC-AUT-001 §5.1; IT-048 parte 3c; DEC-116 punto 10, DEC-156).
-- Un paquete de mas de 5 000 filas se guarda (contenido) y se aplica por lotes, cada lote en su propia transaccion; filas_procesadas dice hasta donde llego,
-- de modo que tras un paro del servidor se retoma en el lote que sigue y no se repite nada. avance (0 a 100) es lo que muestra GET /aut/versiones/{id}.
-- sucursal_id: la de quien pidio la carga, para aplicarla con su misma identidad. intentos: fallos seguidos sin avanzar; agotados, la version queda
-- «incompleta» (se puede descartar: sus marcas se deshacen). contenido se borra al terminar. Las versiones ya existentes quedan con avance 0 y contenido nulo.
ALTER TABLE aut_version_catalogo
  ADD COLUMN sucursal_id BINARY(16) NULL AFTER empresa_id,
  ADD COLUMN contenido LONGBLOB NULL,
  ADD COLUMN intentos INT NOT NULL DEFAULT 0,
  ADD COLUMN detalle VARCHAR(500) NULL,
  ADD COLUMN avance INT NOT NULL DEFAULT 0,
  ADD INDEX ix_aut_version_catalogo_estado_creado_en (estado, creado_en),
  ADD CONSTRAINT ck_aut_version_catalogo_intentos CHECK (intentos >= 0),
  ADD CONSTRAINT ck_aut_version_catalogo_avance CHECK (avance BETWEEN 0 AND 100);

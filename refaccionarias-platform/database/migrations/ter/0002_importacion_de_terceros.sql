-- ter/0002: importacion de clientes y proveedores (SPEC-TER-001 §14; DEC-207; IT-200).
-- clave_externa: la clave del negocio, opcional, unica por empresa, sin distinguir mayusculas y distinguiendo acentos (§14.5).
ALTER TABLE ter_tercero
  ADD COLUMN clave_externa VARCHAR(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_as_ci NULL AFTER identificador_fiscal_clave,
  ADD CONSTRAINT uq_ter_tercero_empresa_id_clave_externa UNIQUE (empresa_id, clave_externa),
  ADD CONSTRAINT ck_ter_tercero_clave_externa CHECK (clave_externa IS NULL OR CHAR_LENGTH(TRIM(clave_externa)) > 0);

-- Cargas (§14.8 y §14.9). El archivo solo se guarda mientras la carga esta en cola (contenido) y se borra al terminar, con cualquier resultado.
-- huella: SHA-256 del archivo; la de una simulacion habilita aplicar. intentos: reintentos tras un fallo inesperado.
CREATE TABLE ter_importacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  nombre_archivo VARCHAR(255) NOT NULL,
  estado VARCHAR(20) NOT NULL,
  simular TINYINT(1) NOT NULL,
  huella CHAR(64) NOT NULL,
  total_filas INT NOT NULL,
  filas_correctas INT NOT NULL,
  filas_con_error INT NOT NULL,
  filas_con_advertencia INT NOT NULL DEFAULT 0,
  terceros_creados INT NOT NULL DEFAULT 0,
  terceros_actualizados INT NOT NULL DEFAULT 0,
  filas_sin_cambio INT NOT NULL DEFAULT 0,
  errores JSON NOT NULL,
  advertencias JSON NOT NULL,
  contenido LONGBLOB NULL,
  intentos INT NOT NULL DEFAULT 0,
  detalle VARCHAR(500) NULL,
  avance INT NOT NULL DEFAULT 0,
  aplicada_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_ter_importacion_empresa_id_creado_en (empresa_id, creado_en),
  INDEX ix_ter_importacion_empresa_id_huella (empresa_id, huella),
  INDEX ix_ter_importacion_estado_creado_en (estado, creado_en),
  INDEX ix_ter_importacion_sucursal_id (sucursal_id),
  INDEX ix_ter_importacion_creado_por (creado_por),
  INDEX ix_ter_importacion_actualizado_por (actualizado_por),
  CONSTRAINT fk_ter_importacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ter_importacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ter_importacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_ter_importacion_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ter_importacion_estado CHECK (estado IN ('simulada', 'aplicada', 'procesando', 'fallida')),
  CONSTRAINT ck_ter_importacion_simular CHECK (simular IN (0, 1)),
  CONSTRAINT ck_ter_importacion_conteos CHECK (total_filas >= 0 AND filas_correctas >= 0 AND filas_con_error >= 0 AND filas_con_advertencia >= 0
    AND terceros_creados >= 0 AND terceros_actualizados >= 0 AND filas_sin_cambio >= 0),
  CONSTRAINT ck_ter_importacion_intentos CHECK (intentos >= 0),
  CONSTRAINT ck_ter_importacion_avance CHECK (avance BETWEEN 0 AND 100),
  CONSTRAINT ck_ter_importacion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

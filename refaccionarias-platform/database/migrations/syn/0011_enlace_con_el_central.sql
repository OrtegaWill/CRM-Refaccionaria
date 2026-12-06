-- syn/0011: enlace de la sucursal con el central (SPEC-SYN-002 §6, §7.1 y §10; SYN-01, IT-406).
-- La misma base sirve a la sucursal y al central (ADR-002): syn_enlace la usa solo la sucursal; syn_sucursal_enlace, los codigos,
-- intentos, desafios y tokens del enlace los usa solo el central.
-- Del codigo de enlace, del desafio y del token se guarda solo su resumen SHA-256; de la sucursal, solo su clave publica (JWK P-256).
-- La clave privada de la sucursal nunca toca la base: vive en un archivo protegido del servidor (SPEC-INS-001 §6).
-- epoca (§8.9) empieza en 1 en el contador y en cada evento de la bandeja.

ALTER TABLE syn_bandeja_contador
  ADD COLUMN epoca INT NOT NULL DEFAULT 1,
  ADD CONSTRAINT ck_syn_bandeja_contador_epoca CHECK (epoca >= 1);

ALTER TABLE syn_bandeja_salida
  ADD COLUMN epoca INT NOT NULL DEFAULT 1,
  ADD CONSTRAINT ck_syn_bandeja_salida_epoca CHECK (epoca >= 1);

-- Central: el enlace de una sucursal. estado: porEnlazar (codigo emitido, sin alta), activo, suspendido (reversible) o revocado
-- (definitivo). Una sucursal tiene a lo mas un enlace no revocado (columna generada: dos nulos no chocan).
-- clave_publica y huella_clave son nulas mientras no hay alta; un cambio de equipo las sustituye.
CREATE TABLE syn_sucursal_enlace (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  modo VARCHAR(8) COLLATE utf8mb4_bin NOT NULL,
  clave_publica VARCHAR(300) COLLATE utf8mb4_bin NULL,
  huella_clave BINARY(32) NULL,
  epoca INT NOT NULL DEFAULT 1,
  enlazado_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  actualizado_en DATETIME(3) NOT NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  sucursal_vigente BINARY(16) AS (IF(estado = 'revocado', NULL, sucursal_id)) STORED,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_sucursal_enlace_sucursal_vigente UNIQUE (sucursal_vigente),
  INDEX ix_syn_sucursal_enlace_empresa_id_sucursal_id (empresa_id, sucursal_id),
  INDEX ix_syn_sucursal_enlace_organizacion_id (organizacion_id),
  CONSTRAINT fk_syn_sucursal_enlace_organizacion_id FOREIGN KEY (organizacion_id) REFERENCES core_organizacion (id),
  CONSTRAINT fk_syn_sucursal_enlace_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_sucursal_enlace_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_sucursal_enlace_estado CHECK (estado IN ('porEnlazar', 'activo', 'suspendido', 'revocado')),
  CONSTRAINT ck_syn_sucursal_enlace_modo CHECK (modo IN ('adoptar', 'nueva')),
  CONSTRAINT ck_syn_sucursal_enlace_clave CHECK ((clave_publica IS NULL) = (huella_clave IS NULL)),
  CONSTRAINT ck_syn_sucursal_enlace_activo_con_clave CHECK (estado IN ('porEnlazar', 'revocado') OR clave_publica IS NOT NULL),
  CONSTRAINT ck_syn_sucursal_enlace_epoca CHECK (epoca >= 1),
  CONSTRAINT ck_syn_sucursal_enlace_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Central: codigo de enlace de un solo uso, con vencimiento (15 minutos, SC-034 T-i). modo: adoptar o nueva.
CREATE TABLE syn_codigo_enlace (
  id BINARY(16) NOT NULL,
  enlace_id BINARY(16) NOT NULL,
  resumen BINARY(32) NOT NULL,
  modo VARCHAR(8) COLLATE utf8mb4_bin NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  usado_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_codigo_enlace_resumen UNIQUE (resumen),
  INDEX ix_syn_codigo_enlace_enlace_id (enlace_id),
  CONSTRAINT fk_syn_codigo_enlace_enlace_id FOREIGN KEY (enlace_id) REFERENCES syn_sucursal_enlace (id),
  CONSTRAINT ck_syn_codigo_enlace_modo CHECK (modo IN ('adoptar', 'nueva'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Central: intentos fallidos de alta, por origen y por codigo (SC-034 T-b: la regla de la activacion de PC, DEC-094 y DEC-212).
CREATE TABLE syn_intento_enlace (
  id BINARY(16) NOT NULL,
  origen VARCHAR(64) COLLATE utf8mb4_bin NOT NULL,
  resumen_codigo BINARY(32) NULL,
  ocurrido_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  INDEX ix_syn_intento_enlace_origen_ocurrido_en (origen, ocurrido_en),
  INDEX ix_syn_intento_enlace_resumen_codigo_ocurrido_en (resumen_codigo, ocurrido_en),
  INDEX ix_syn_intento_enlace_ocurrido_en (ocurrido_en)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Central: desafio del enlace (ADR-016 entre servidores): 32 bytes, un solo uso, 60 segundos. origen queda nulo al contestarse con firma valida.
CREATE TABLE syn_desafio_enlace (
  id BINARY(16) NOT NULL,
  enlace_id BINARY(16) NOT NULL,
  resumen BINARY(32) NOT NULL,
  origen VARCHAR(64) COLLATE utf8mb4_bin NULL,
  creado_en DATETIME(3) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  consumido_en DATETIME(3) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_desafio_enlace_resumen UNIQUE (resumen),
  INDEX ix_syn_desafio_enlace_enlace_id_creado_en (enlace_id, creado_en),
  INDEX ix_syn_desafio_enlace_origen_creado_en (origen, creado_en),
  INDEX ix_syn_desafio_enlace_vence_en (vence_en),
  CONSTRAINT fk_syn_desafio_enlace_enlace_id FOREIGN KEY (enlace_id) REFERENCES syn_sucursal_enlace (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Central: token opaco de vida corta del enlace (1 hora, SPEC-SYN-002 §12). Solo su resumen; huella_clave liga el token a la clave que lo obtuvo.
CREATE TABLE syn_token_enlace (
  id BINARY(16) NOT NULL,
  enlace_id BINARY(16) NOT NULL,
  resumen BINARY(32) NOT NULL,
  huella_clave BINARY(32) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_token_enlace_resumen UNIQUE (resumen),
  INDEX ix_syn_token_enlace_enlace_id (enlace_id),
  INDEX ix_syn_token_enlace_vence_en (vence_en),
  CONSTRAINT fk_syn_token_enlace_enlace_id FOREIGN KEY (enlace_id) REFERENCES syn_sucursal_enlace (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Sucursal: su enlace con el central. Una sola fila no revocada. huella_clave: SHA-256 del JWK publico propio; la privada no esta aqui.
CREATE TABLE syn_enlace (
  id BINARY(16) NOT NULL,
  url_central VARCHAR(500) COLLATE utf8mb4_bin NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  modo VARCHAR(8) COLLATE utf8mb4_bin NOT NULL,
  huella_clave BINARY(32) NOT NULL,
  epoca INT NOT NULL DEFAULT 1,
  recibido_hasta BIGINT NULL,
  purgable_hasta BIGINT NULL,
  cursor_cambios BIGINT NULL,
  ultima_llamada_en DATETIME(3) NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  vigente TINYINT AS (IF(estado = 'revocado', NULL, 1)) STORED,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_enlace_vigente UNIQUE (vigente),
  CONSTRAINT ck_syn_enlace_url_central CHECK (url_central LIKE 'https://%'),
  CONSTRAINT ck_syn_enlace_modo CHECK (modo IN ('adoptar', 'nueva')),
  CONSTRAINT ck_syn_enlace_estado CHECK (estado IN ('enlazado', 'suspendido', 'revocado')),
  CONSTRAINT ck_syn_enlace_epoca CHECK (epoca >= 1),
  CONSTRAINT ck_syn_enlace_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

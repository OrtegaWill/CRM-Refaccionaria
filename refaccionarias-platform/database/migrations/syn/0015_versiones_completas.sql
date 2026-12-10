-- syn/0015: versiones completas (SPEC-SYN-002 §6, §8.5 y §8.6 paso 6; BR-CORE-009; SYN-05, IT-503).
-- La misma base sirve a la sucursal y al central (ADR-002): el central publica (syn_version_contador, syn_version_publicada, syn_version_publicada_parte)
-- y guarda lo que cada sucursal activo o rechazo (syn_version_sucursal); la sucursal descarga, valida y activa (syn_version_recibida y sus partes).

-- Contador del numero de version por empresa y ambito: fila bloqueada, nunca MAX + 1. El numero nunca baja.
CREATE TABLE syn_version_contador (
  empresa_id BINARY(16) NOT NULL,
  ambito VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  ultimo BIGINT NOT NULL,
  PRIMARY KEY (empresa_id, ambito),
  CONSTRAINT fk_syn_version_contador_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_syn_version_contador_ultimo CHECK (ultimo >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Una version publicada, inmutable. indice: el texto exacto que se firma (empresa, ambito, numero, version minima y el resumen de cada parte);
-- firma: ECDSA P-256 con SHA-256 sobre los bytes UTF-8 de indice (base64url). resumen: SHA-256 de indice. restaurada_de: numero que se volvio a publicar.
CREATE TABLE syn_version_publicada (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  ambito VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  numero BIGINT NOT NULL,
  nota VARCHAR(500) NOT NULL,
  version_minima VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  tamano BIGINT NOT NULL,
  resumen BINARY(32) NOT NULL,
  indice LONGTEXT NOT NULL,
  firma VARCHAR(200) COLLATE utf8mb4_bin NOT NULL,
  restaurada_de BIGINT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_version_publicada_empresa_id_ambito_numero UNIQUE (empresa_id, ambito, numero),
  CONSTRAINT fk_syn_version_publicada_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_syn_version_publicada_numero CHECK (numero >= 1),
  CONSTRAINT ck_syn_version_publicada_tamano CHECK (tamano >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Una parte de la version publicada: el bloque de una seccion (ISeccionDeVersion). resumen: SHA-256 del contenido en UTF-8.
CREATE TABLE syn_version_publicada_parte (
  version_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  ambito VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  resumen BINARY(32) NOT NULL,
  tamano BIGINT NOT NULL,
  contenido LONGTEXT NOT NULL,
  PRIMARY KEY (version_id, numero),
  CONSTRAINT fk_syn_version_publicada_parte_version_id FOREIGN KEY (version_id) REFERENCES syn_version_publicada (id),
  CONSTRAINT ck_syn_version_publicada_parte_numero CHECK (numero >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- En el central: lo que cada sucursal informo de cada version (activa o rechazada, con su motivo), para el portal.
CREATE TABLE syn_version_sucursal (
  sucursal_id BINARY(16) NOT NULL,
  ambito VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  numero BIGINT NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  estado VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  motivo VARCHAR(1000) NULL,
  actualizado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (sucursal_id, ambito, numero),
  CONSTRAINT fk_syn_version_sucursal_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_version_sucursal_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_version_sucursal_estado CHECK (estado IN ('activa', 'rechazada'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- En la sucursal: una version que baja del central. estado: descargando, validada, activa o rechazada (con motivo). indice y firma: tal como
-- llegaron (la firma se comprueba sobre esos bytes). informada: el central ya supo el estado final (por el latido).
CREATE TABLE syn_version_recibida (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  ambito VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  numero BIGINT NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  motivo VARCHAR(1000) NULL,
  indice LONGTEXT NULL,
  firma VARCHAR(200) COLLATE utf8mb4_bin NULL,
  partes INT NOT NULL DEFAULT 0,
  informada TINYINT NOT NULL DEFAULT 0,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NOT NULL,
  activada_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_version_recibida_sucursal_id_ambito_numero UNIQUE (sucursal_id, ambito, numero),
  INDEX ix_syn_version_recibida_sucursal_id_estado (sucursal_id, estado),
  CONSTRAINT fk_syn_version_recibida_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_version_recibida_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_version_recibida_estado CHECK (estado IN ('descargando', 'validada', 'activa', 'rechazada')),
  CONSTRAINT ck_syn_version_recibida_numero CHECK (numero >= 1),
  CONSTRAINT ck_syn_version_recibida_informada CHECK (informada IN (0, 1)),
  CONSTRAINT ck_syn_version_recibida_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Una parte descargada (se reanuda donde iba). resumen: el del indice firmado; el contenido solo se guarda si su SHA-256 coincide.
CREATE TABLE syn_version_recibida_parte (
  version_recibida_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  ambito VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  resumen BINARY(32) NOT NULL,
  contenido LONGTEXT NOT NULL,
  PRIMARY KEY (version_recibida_id, numero),
  CONSTRAINT fk_syn_version_recibida_parte_version_recibida_id FOREIGN KEY (version_recibida_id) REFERENCES syn_version_recibida (id),
  CONSTRAINT ck_syn_version_recibida_parte_numero CHECK (numero >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Sucursal: lo que el ultimo latido dijo que hay para bajar (JSON [{ambito, numero}]) y desde cuando el central es dueno de los datos de empresa
-- (§8.6 paso 6: al activar la primera version en un enlace adoptar).
ALTER TABLE syn_enlace
  ADD COLUMN versiones_disponibles JSON NULL,
  ADD COLUMN propiedad_central_en DATETIME(3) NULL;

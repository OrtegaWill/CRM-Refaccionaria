-- syn/0001: PCs con par de claves, codigos de activacion, desafios y tipos de terminal (SPEC-SYN-001, SYN-001a; IT-018).
-- ADR-016: el servidor guarda solo la clave publica de cada PC (JWK), nunca un secreto. Del codigo de activacion y del desafio
-- guarda solo su resumen SHA-256.
-- Mismas convenciones que core/0001 a core/0004: identificador BINARY(16) con UUID version 7, fechas DATETIME(3) en hora universal,
-- sin borrado fisico de PCs ni de codigos (BR-CORE-005), llave foranea con su indice. dispositivo_id (origen de la fila) nunca tiene
-- llave foranea: la primera PC la registra un comando sin PC, y la terminal de desarrollo no tiene fila.
-- Las llaves foraneas a core_empresa, core_sucursal y core_usuario van en el sentido de la dependencia (SYN depende de CORE).
-- Los nombres de las referencias a la PC en las tablas hijas son pc_id, porque dispositivo_id ya es la columna de origen.

-- Tipos de terminal y modulos que admite cada uno (DEC-095). Dato de referencia de la plataforma: no se edita desde la API.
CREATE TABLE syn_tipo_dispositivo (
  id BINARY(16) NOT NULL,
  codigo VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(100) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_tipo_dispositivo_codigo UNIQUE (codigo),
  CONSTRAINT ck_syn_tipo_dispositivo_codigo CHECK (codigo REGEXP '^[a-z][a-z0-9]{1,19}$'),
  CONSTRAINT ck_syn_tipo_dispositivo_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_syn_tipo_dispositivo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- modulo es el codigo de un modulo, o '*' para todos (administracion).
CREATE TABLE syn_tipo_dispositivo_modulo (
  id BINARY(16) NOT NULL,
  tipo_id BINARY(16) NOT NULL,
  modulo VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_tipo_dispositivo_modulo_tipo_id_modulo UNIQUE (tipo_id, modulo),
  CONSTRAINT fk_syn_tipo_dispositivo_modulo_tipo_id FOREIGN KEY (tipo_id) REFERENCES syn_tipo_dispositivo (id),
  CONSTRAINT ck_syn_tipo_dispositivo_modulo_modulo CHECK (modulo = '*' OR modulo REGEXP '^[a-z][a-z0-9]{1,9}$'),
  CONSTRAINT ck_syn_tipo_dispositivo_modulo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO syn_tipo_dispositivo (id, codigo, nombre, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'caja', 'Caja', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'mostrador', 'Mostrador', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a10003'), 'almacen', 'Almacén', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a10004'), 'administracion', 'Administración', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a10005'), 'taller', 'Taller', UTC_TIMESTAMP(3));

INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20001'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'ven', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20002'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10001'), 'pos', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20003'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'ven', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20004'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'cat', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20005'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10002'), 'inv', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20006'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10003'), 'inv', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20007'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10003'), 'com', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20008'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10004'), '*', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20009'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10005'), 'tal', UTC_TIMESTAMP(3));

-- Una PC (terminal) de una sucursal. estado: pendiente (registrada, sin activar), activa, suspendida (reversible) o revocada
-- (definitiva) (DEC-094). clave_publica: JWK EC P-256 canonico {"crv","kty","x","y"}; nula mientras la PC no se activa.
-- ultima_actividad_en se actualiza a lo mas cada 5 minutos por PC sin cambiar version (DEC-094).
CREATE TABLE syn_dispositivo (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  nombre VARCHAR(100) NOT NULL,
  tipo VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  estado VARCHAR(20) NOT NULL DEFAULT 'pendiente',
  clave_publica VARCHAR(400) COLLATE utf8mb4_bin NULL,
  nombre_declarado VARCHAR(100) NULL,
  navegador VARCHAR(100) NULL,
  sistema VARCHAR(100) NULL,
  activada_en DATETIME(3) NULL,
  ultima_actividad_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_dispositivo_sucursal_id_nombre UNIQUE (sucursal_id, nombre),
  INDEX ix_syn_dispositivo_empresa_id (empresa_id),
  INDEX ix_syn_dispositivo_tipo (tipo),
  INDEX ix_syn_dispositivo_creado_por (creado_por),
  INDEX ix_syn_dispositivo_actualizado_por (actualizado_por),
  CONSTRAINT fk_syn_dispositivo_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_dispositivo_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_syn_dispositivo_tipo FOREIGN KEY (tipo) REFERENCES syn_tipo_dispositivo (codigo),
  CONSTRAINT fk_syn_dispositivo_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_syn_dispositivo_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_syn_dispositivo_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_syn_dispositivo_estado CHECK (estado IN ('pendiente', 'activa', 'suspendida', 'revocada')),
  CONSTRAINT ck_syn_dispositivo_clave CHECK (
    (estado IN ('activa', 'suspendida') AND clave_publica IS NOT NULL AND activada_en IS NOT NULL)
    OR (estado = 'pendiente' AND clave_publica IS NULL)
    OR estado = 'revocada'),
  CONSTRAINT ck_syn_dispositivo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Codigo de activacion: 8 digitos, un solo uso, 15 minutos (SPEC-SYN-001 §7). Solo se guarda su resumen SHA-256.
-- usado_en: cuando se uso para activar. vence_en: cuando vence, o cuando se anulo al generar otro para la misma PC.
CREATE TABLE syn_codigo_activacion (
  id BINARY(16) NOT NULL,
  pc_id BINARY(16) NOT NULL,
  resumen BINARY(32) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  usado_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_codigo_activacion_resumen UNIQUE (resumen),
  INDEX ix_syn_codigo_activacion_pc_id (pc_id),
  INDEX ix_syn_codigo_activacion_creado_por (creado_por),
  INDEX ix_syn_codigo_activacion_actualizado_por (actualizado_por),
  CONSTRAINT fk_syn_codigo_activacion_pc_id FOREIGN KEY (pc_id) REFERENCES syn_dispositivo (id),
  CONSTRAINT fk_syn_codigo_activacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_syn_codigo_activacion_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_syn_codigo_activacion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Intentos fallidos de activar desde un origen (direccion de red), para el limite de 5 en 15 minutos y la espera de 15 minutos
-- (SPEC-SYN-001 §7, DEC-094). Un codigo equivocado no identifica ninguna fila de codigo: el intento se cuenta por origen.
CREATE TABLE syn_intento_activacion (
  id BINARY(16) NOT NULL,
  origen VARCHAR(64) COLLATE utf8mb4_bin NOT NULL,
  ocurrido_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  INDEX ix_syn_intento_activacion_origen_ocurrido_en (origen, ocurrido_en),
  CONSTRAINT ck_syn_intento_activacion_origen CHECK (CHAR_LENGTH(origen) > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Desafio de la prueba de posesion: 32 bytes aleatorios, de un solo uso, 60 segundos de vida. Solo se guarda su resumen.
CREATE TABLE syn_desafio (
  id BINARY(16) NOT NULL,
  pc_id BINARY(16) NOT NULL,
  resumen BINARY(32) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  consumido_en DATETIME(3) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_desafio_resumen UNIQUE (resumen),
  INDEX ix_syn_desafio_pc_id_creado_en (pc_id, creado_en),
  INDEX ix_syn_desafio_vence_en (vence_en),
  CONSTRAINT fk_syn_desafio_pc_id FOREIGN KEY (pc_id) REFERENCES syn_dispositivo (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

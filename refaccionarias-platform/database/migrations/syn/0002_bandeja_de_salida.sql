-- syn/0002: bandeja de salida de eventos (SPEC-SYN-001 §13, SYN-001b; IT-021). Mismas convenciones que syn/0001.
-- El evento se escribe en la misma transaccion que la operacion que lo origina (ADR-009). La secuencia es consecutiva por sucursal
-- y sin huecos: se toma de syn_bandeja_contador bloqueando su fila dentro de la transaccion, de modo que una operacion
-- revertida no consume numero. La purga borra por antiguedad (DEC-096, 90 dias) pero nunca reinicia el contador.
-- Solo insercion salvo el estado de envio (modelo-fisico 6): la API nunca actualiza ni borra eventos; solo la purga.

CREATE TABLE syn_bandeja_contador (
  sucursal_id BINARY(16) NOT NULL,
  ultima_secuencia BIGINT NOT NULL DEFAULT 0,
  PRIMARY KEY (sucursal_id),
  CONSTRAINT fk_syn_bandeja_contador_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_bandeja_contador_ultima_secuencia CHECK (ultima_secuencia >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE syn_bandeja_salida (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  secuencia BIGINT NOT NULL,
  tipo VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  version_tipo INT NOT NULL,
  cuerpo JSON NOT NULL,
  ocurrio_en DATETIME(3) NOT NULL,
  estado VARCHAR(10) NOT NULL DEFAULT 'pendiente',
  enviado_en DATETIME(3) NULL,
  intentos INT NOT NULL DEFAULT 0,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_bandeja_salida_sucursal_id_secuencia UNIQUE (sucursal_id, secuencia),
  INDEX ix_syn_bandeja_salida_estado_secuencia (estado, secuencia),
  INDEX ix_syn_bandeja_salida_ocurrio_en (ocurrio_en),
  INDEX ix_syn_bandeja_salida_empresa_id (empresa_id),
  INDEX ix_syn_bandeja_salida_creado_por (creado_por),
  CONSTRAINT fk_syn_bandeja_salida_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_bandeja_salida_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_syn_bandeja_salida_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_syn_bandeja_salida_secuencia CHECK (secuencia >= 1),
  CONSTRAINT ck_syn_bandeja_salida_version_tipo CHECK (version_tipo >= 1),
  CONSTRAINT ck_syn_bandeja_salida_estado CHECK (estado IN ('pendiente', 'enviado')),
  CONSTRAINT ck_syn_bandeja_salida_intentos CHECK (intentos >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

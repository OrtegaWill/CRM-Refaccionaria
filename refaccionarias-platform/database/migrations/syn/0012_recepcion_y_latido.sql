-- syn/0012: envio, recepcion y latido entre la sucursal y el central (SPEC-SYN-002 §6, §7.1, §8.1, §8.2 y §9.3; SYN-02, IT-411).
-- La misma base sirve a la sucursal y al central (ADR-002): syn_bandeja_entrada y syn_estado_sucursal las usa solo el central;
-- las columnas nuevas de syn_enlace, solo la sucursal.

-- Sucursal: lo que el central confirmo y el estado del envio. aplicado_hasta lo informa el central (§7.1). desfase_segundos: ultimo
-- desfase medido por el latido (reloj de la sucursal menos hora del central). envio_detenido: motivo por el que el envio se detuvo
-- hasta que una persona decida (secuencia usada, epoca, identidad, version); nulo si envia. fallos_seguidos y reintentar_en: espera
-- creciente ante falla y Retry-After (§8.1 punto 4).
ALTER TABLE syn_enlace
  ADD COLUMN aplicado_hasta BIGINT NULL,
  ADD COLUMN desfase_segundos INT NULL,
  ADD COLUMN envio_detenido VARCHAR(40) COLLATE utf8mb4_bin NULL,
  ADD COLUMN fallos_seguidos INT NOT NULL DEFAULT 0,
  ADD COLUMN reintentar_en DATETIME(3) NULL,
  ADD CONSTRAINT ck_syn_enlace_fallos_seguidos CHECK (fallos_seguidos >= 0);

-- Central: eventos recibidos de cada sucursal (§6, §8.2). id del evento es la llave (BR-SYN-004); sucursal, epoca y secuencia son unicas.
-- resumen: SHA-256 del sobre ya normalizado por MySQL (§7.3: MySQL reordena las claves del JSON). Recibido no es aplicado (§4 punto 4).
-- Sin llave foranea a core_usuario ni a syn_dispositivo: el central puede no conocerlos aun (§6).
CREATE TABLE syn_bandeja_entrada (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  epoca INT NOT NULL,
  secuencia BIGINT NOT NULL,
  operacion_id BINARY(16) NULL,
  tipo VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  version_tipo INT NOT NULL,
  cuerpo JSON NOT NULL,
  resumen BINARY(32) NOT NULL,
  ocurrio_en DATETIME(3) NOT NULL,
  usuario_id BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  recibido_en DATETIME(3) NOT NULL,
  aplicado_en DATETIME(3) NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL DEFAULT 'recibido',
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_bandeja_entrada_sucursal_id_epoca_secuencia UNIQUE (sucursal_id, epoca, secuencia),
  INDEX ix_syn_bandeja_entrada_estado_sucursal_id_secuencia (estado, sucursal_id, secuencia),
  INDEX ix_syn_bandeja_entrada_empresa_id (empresa_id),
  INDEX ix_syn_bandeja_entrada_operacion_id (operacion_id),
  CONSTRAINT fk_syn_bandeja_entrada_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_bandeja_entrada_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_bandeja_entrada_epoca CHECK (epoca >= 1),
  CONSTRAINT ck_syn_bandeja_entrada_secuencia CHECK (secuencia >= 1),
  CONSTRAINT ck_syn_bandeja_entrada_version_tipo CHECK (version_tipo >= 1),
  CONSTRAINT ck_syn_bandeja_entrada_estado CHECK (estado IN ('recibido', 'aplicado', 'enEspera', 'enRevision', 'descartado'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Central: lo que se sabe de cada sucursal enlazada (§6, §7.1 latido). Una fila por sucursal; su bloqueo serializa la recepcion de la
-- sucursal (dos lotes a la vez no se cruzan). purgable_hasta: 0 mientras no haya respaldo verificado del central (SC-034, T-c).
-- marca_desfase: el ultimo latido paso de syn.reloj.desfase_maximo_segundos. alerta: ultima alerta (PS-55 y secuencia usada) mientras
-- no exista el sistema de avisos (SC-034, T-d).
CREATE TABLE syn_estado_sucursal (
  sucursal_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  epoca INT NOT NULL DEFAULT 1,
  recibido_hasta BIGINT NOT NULL DEFAULT 0,
  aplicado_hasta BIGINT NOT NULL DEFAULT 0,
  purgable_hasta BIGINT NOT NULL DEFAULT 0,
  ultima_llamada_en DATETIME(3) NULL,
  ultimo_latido_en DATETIME(3) NULL,
  version_aplicacion VARCHAR(40) COLLATE utf8mb4_bin NULL,
  secuencia_actual BIGINT NULL,
  pendientes BIGINT NULL,
  disco JSON NULL,
  respaldo JSON NULL,
  desfase_segundos INT NULL,
  marca_desfase TINYINT NOT NULL DEFAULT 0,
  alerta VARCHAR(60) COLLATE utf8mb4_bin NULL,
  alerta_en DATETIME(3) NULL,
  actualizado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (sucursal_id),
  INDEX ix_syn_estado_sucursal_empresa_id (empresa_id),
  CONSTRAINT fk_syn_estado_sucursal_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_estado_sucursal_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_estado_sucursal_epoca CHECK (epoca >= 1),
  CONSTRAINT ck_syn_estado_sucursal_recibido_hasta CHECK (recibido_hasta >= 0),
  CONSTRAINT ck_syn_estado_sucursal_aplicado_hasta CHECK (aplicado_hasta >= 0),
  CONSTRAINT ck_syn_estado_sucursal_purgable_hasta CHECK (purgable_hasta >= 0),
  CONSTRAINT ck_syn_estado_sucursal_marca_desfase CHECK (marca_desfase IN (0, 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

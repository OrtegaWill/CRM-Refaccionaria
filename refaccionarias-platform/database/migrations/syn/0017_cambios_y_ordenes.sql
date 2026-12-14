-- syn/0017: flujo de cambios hacia la sucursal y ordenes del central (SPEC-SYN-002 §6, §7.1, §8.8 y §10; SYN-06, IT-584).
-- La misma base sirve a la sucursal y al central (ADR-002): el central registra cambios por sucursal destino (syn_cambio_contador, syn_cambio) y
-- ordenes (syn_orden); la sucursal guarda las ordenes que recibe (syn_orden_recibida) y en syn_enlace si hay cambios y por que se detuvo el flujo.

-- Central: contador del cursor de cambios por sucursal destino. Fila bloqueada, nunca MAX + 1; el cursor nunca baja ni deja huecos.
CREATE TABLE syn_cambio_contador (
  sucursal_id BINARY(16) NOT NULL,
  ultimo BIGINT NOT NULL,
  PRIMARY KEY (sucursal_id),
  CONSTRAINT fk_syn_cambio_contador_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_cambio_contador_ultimo CHECK (ultimo >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Central: un cambio para una sucursal destino, inmutable. cursor: consecutivo de esa sucursal. cuerpo: el registro completo (§8.8).
CREATE TABLE syn_cambio (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  cursor_cambio BIGINT NOT NULL,
  tipo VARCHAR(100) COLLATE utf8mb4_bin NOT NULL,
  version_tipo INT NOT NULL,
  cuerpo JSON NOT NULL,
  ocurrio_en DATETIME(3) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_cambio_sucursal_id_cursor_cambio UNIQUE (sucursal_id, cursor_cambio),
  INDEX ix_syn_cambio_empresa_id (empresa_id),
  CONSTRAINT fk_syn_cambio_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_cambio_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_cambio_cursor_cambio CHECK (cursor_cambio >= 1),
  CONSTRAINT ck_syn_cambio_version_tipo CHECK (version_tipo >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Central: una orden para una sucursal (lista cerrada, §10). solicitada_por: el usuario del portal (sin llave foranea: el portal usa otra credencial).
-- vence_en: parametro tecnico revisable (IT-584, D3). estado: pendiente, ejecutada, rechazada o vencida; detalle: lo que contesto la sucursal.
CREATE TABLE syn_orden (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  tipo VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  cuerpo JSON NOT NULL,
  solicitada_por BINARY(16) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  estado VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  detalle VARCHAR(500) NULL,
  creado_en DATETIME(3) NOT NULL,
  resuelta_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_syn_orden_sucursal_id_estado_creado_en (sucursal_id, estado, creado_en, id),
  CONSTRAINT fk_syn_orden_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_orden_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_orden_estado CHECK (estado IN ('pendiente', 'ejecutada', 'rechazada', 'vencida')),
  CONSTRAINT ck_syn_orden_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Central: hasta que cursor aplico la sucursal (el desde de su ultima descarga); el latido responde hayCambios con el.
ALTER TABLE syn_estado_sucursal
  ADD COLUMN cambios_confirmados_hasta BIGINT NOT NULL DEFAULT 0;

-- Sucursal: una orden recibida en el latido. id: el de la orden en el central. informada: el central ya recibio el resultado.
CREATE TABLE syn_orden_recibida (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  tipo VARCHAR(100) COLLATE utf8mb4_bin NOT NULL,
  cuerpo JSON NOT NULL,
  solicitada_por BINARY(16) NULL,
  vence_en DATETIME(3) NOT NULL,
  estado VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  detalle VARCHAR(500) NULL,
  informada TINYINT NOT NULL DEFAULT 0,
  recibida_en DATETIME(3) NOT NULL,
  resuelta_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_syn_orden_recibida_sucursal_id_estado (sucursal_id, estado, recibida_en),
  CONSTRAINT fk_syn_orden_recibida_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_orden_recibida_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_orden_recibida_estado CHECK (estado IN ('pendiente', 'ejecutada', 'rechazada', 'vencida')),
  CONSTRAINT ck_syn_orden_recibida_informada CHECK (informada IN (0, 1)),
  CONSTRAINT ck_syn_orden_recibida_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Sucursal: el ultimo latido dijo que hay cambios; y por que se detuvo el flujo de cambios (sin aplicador, error del aplicador). El cursor
-- (cursor_cambios, desde syn/0011) solo avanza en la transaccion que aplica el cambio; un cambio sin aplicar nunca se salta (IT-584, D2).
ALTER TABLE syn_enlace
  ADD COLUMN hay_cambios TINYINT NOT NULL DEFAULT 0,
  ADD COLUMN cambios_detenidos VARCHAR(500) NULL,
  ADD CONSTRAINT ck_syn_enlace_hay_cambios CHECK (hay_cambios IN (0, 1));

-- syn/0018: modo emergencia, parte A (SPEC-SYN-005 §4, §6 paso 1, §7 filas 1 y 2; ADR-015 puntos 1 a 3; IT-597).
-- La misma base sirve a la sucursal y al central (ADR-002): el central guarda la emergencia de cada sucursal (syn_emergencia); la sucursal
-- guarda que su venta esta suspendida por la orden suspenderVenta (syn_emergencia_local).

-- Central: una emergencia de una sucursal. estado: emergencia, conciliando o cerrada. epoca: contador propio de emergencias de la sucursal
-- (1, 2, ...; IT-597 D3), sin relacion con syn_estado_sucursal.epoca. abierta_por: el usuario del portal (sin llave foranea: el portal usa
-- otra credencial). ultimo_latido_visto: el ultimo latido de la sucursal al abrir (nulo si nunca llamo). orden_id: la orden suspenderVenta.
-- sucursal_abierta: a lo mas una emergencia abierta (emergencia o conciliando) por sucursal.
CREATE TABLE syn_emergencia (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  epoca INT NOT NULL,
  motivo VARCHAR(500) NOT NULL,
  abierta_por BINARY(16) NOT NULL,
  abierta_en DATETIME(3) NOT NULL,
  ultimo_latido_visto DATETIME(3) NULL,
  orden_id BINARY(16) NOT NULL,
  cerrada_por BINARY(16) NULL,
  cerrada_en DATETIME(3) NULL,
  resultado_verificacion VARCHAR(500) NULL,
  creado_por BINARY(16) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  sucursal_abierta BINARY(16) AS (IF(estado IN ('emergencia', 'conciliando'), sucursal_id, NULL)) STORED,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_emergencia_sucursal_abierta UNIQUE (sucursal_abierta),
  CONSTRAINT uq_syn_emergencia_sucursal_id_epoca UNIQUE (sucursal_id, epoca),
  CONSTRAINT uq_syn_emergencia_orden_id UNIQUE (orden_id),
  INDEX ix_syn_emergencia_empresa_id_sucursal_id (empresa_id, sucursal_id),
  CONSTRAINT fk_syn_emergencia_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_emergencia_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_syn_emergencia_orden_id FOREIGN KEY (orden_id) REFERENCES syn_orden (id),
  CONSTRAINT ck_syn_emergencia_estado CHECK (estado IN ('emergencia', 'conciliando', 'cerrada')),
  CONSTRAINT ck_syn_emergencia_epoca CHECK (epoca >= 1),
  CONSTRAINT ck_syn_emergencia_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Sucursal: la venta suspendida por una emergencia del central (orden suspenderVenta). emergencia_id: el de la emergencia en el central.
-- estado: ventaSuspendida (las fichas de conciliacion agregan aplicando y aplicada). activa: a lo mas una fila activa por sucursal.
CREATE TABLE syn_emergencia_local (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  emergencia_id BINARY(16) NOT NULL,
  epoca INT NOT NULL,
  estado VARCHAR(16) COLLATE utf8mb4_bin NOT NULL,
  orden_id BINARY(16) NOT NULL,
  solicitada_por BINARY(16) NULL,
  aplicado_hasta BIGINT NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  sucursal_activa BINARY(16) AS (IF(estado = 'ventaSuspendida', sucursal_id, NULL)) STORED,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_emergencia_local_emergencia_id UNIQUE (emergencia_id),
  CONSTRAINT uq_syn_emergencia_local_sucursal_activa UNIQUE (sucursal_activa),
  INDEX ix_syn_emergencia_local_empresa_id_sucursal_id (empresa_id, sucursal_id),
  CONSTRAINT fk_syn_emergencia_local_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_emergencia_local_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_emergencia_local_estado CHECK (estado IN ('ventaSuspendida')),
  CONSTRAINT ck_syn_emergencia_local_epoca CHECK (epoca >= 1),
  CONSTRAINT ck_syn_emergencia_local_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Minutos sin latido para poder abrir la emergencia (ADR-015 punto 2). Sin valor por omision: es dato del negocio (DV2-04, pendiente de dato);
-- vacio = la emergencia no se puede abrir (422 syn.emergencia.no_configurada).
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000597001'), 'syn.emergencia.minutos_sin_latido', 'syn',
   'Minutos que la sucursal debe llevar sin llamar al central para poder abrir el modo emergencia. Vacio: la emergencia no se puede abrir.', 'entero', NULL, 1, NULL, 'empresa,sucursal', '', UTC_TIMESTAMP(3));

-- pos/0001: cajas, turnos, movimientos de caja, arqueos y cortes, pagos y ventas en espera (SPEC-POS-001 §5.1, IT-041; DEC-131, DEC-133, DEC-135, SC-015).
-- Mismas convenciones que core, inv y cat: identificador BINARY(16) con UUID version 7, fechas DATETIME(3) en hora universal, sin borrado fisico, llave
-- foranea con su indice, dispositivo_id sin llave foranea (DEC-094). Todo es de una empresa y una sucursal. Sin disparadores, rutinas ni vistas (ADR-014 D4).
-- Las cajas reales, las formas de pago, los motivos y la tolerancia son valor del negocio pendiente: no se siembra ninguno.
-- pos_pago se crea aqui para que el cobro de la segunda parte de IT-041 no necesite otra migracion: el corte ya lo suma en su formula (SPEC-POS-001 §5.1).

CREATE TABLE pos_caja (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  pc_id BINARY(16) NULL,
  activa TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_pos_caja_sucursal_id_clave UNIQUE (sucursal_id, clave),
  CONSTRAINT uq_pos_caja_sucursal_id_pc_id UNIQUE (sucursal_id, pc_id),
  INDEX ix_pos_caja_empresa_id (empresa_id),
  INDEX ix_pos_caja_creado_por (creado_por),
  INDEX ix_pos_caja_actualizado_por (actualizado_por),
  CONSTRAINT fk_pos_caja_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_pos_caja_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_pos_caja_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_pos_caja_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_pos_caja_clave CHECK (CHAR_LENGTH(TRIM(clave)) > 0),
  CONSTRAINT ck_pos_caja_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_pos_caja_activa CHECK (activa IN (0, 1)),
  CONSTRAINT ck_pos_caja_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- pc_id es la PC de SYN asignada a la caja (el diccionario la llama dispositivo_id; aqui dispositivo_id es, como en toda tabla, la terminal que creo la fila).
-- Un turno abierto por caja y uno por usuario (BR-POS-005): dos columnas generadas con llave unica; valen el identificador mientras el turno esta abierto y
-- son nulas despues (dos nulos no chocan).
CREATE TABLE pos_turno (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  caja_id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  estado VARCHAR(10) NOT NULL DEFAULT 'abierto',
  abierto_en DATETIME(3) NOT NULL,
  cerrado_en DATETIME(3) NULL,
  fondo_inicial DECIMAL(14,2) NOT NULL,
  reaperturas INT NOT NULL DEFAULT 0,
  caja_abierta_id BINARY(16) GENERATED ALWAYS AS (IF(estado = 'abierto', caja_id, NULL)) STORED,
  usuario_abierto_id BINARY(16) GENERATED ALWAYS AS (IF(estado = 'abierto', usuario_id, NULL)) STORED,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_pos_turno_caja_abierta_id UNIQUE (caja_abierta_id),
  CONSTRAINT uq_pos_turno_usuario_abierto_id UNIQUE (usuario_abierto_id),
  INDEX ix_pos_turno_empresa_id (empresa_id),
  INDEX ix_pos_turno_sucursal_id_abierto_en (sucursal_id, abierto_en),
  INDEX ix_pos_turno_caja_id_estado_abierto_en (caja_id, estado, abierto_en),
  INDEX ix_pos_turno_usuario_id_estado (usuario_id, estado),
  INDEX ix_pos_turno_creado_por (creado_por),
  INDEX ix_pos_turno_actualizado_por (actualizado_por),
  CONSTRAINT fk_pos_turno_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_pos_turno_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_pos_turno_caja_id FOREIGN KEY (caja_id) REFERENCES pos_caja (id),
  CONSTRAINT fk_pos_turno_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_usuario (id),
  CONSTRAINT fk_pos_turno_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_pos_turno_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_pos_turno_estado CHECK (estado IN ('abierto', 'cerrado')),
  CONSTRAINT ck_pos_turno_fondo_inicial CHECK (fondo_inicial >= 0),
  CONSTRAINT ck_pos_turno_reaperturas CHECK (reaperturas >= 0),
  CONSTRAINT ck_pos_turno_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Solo se inserta: un movimiento mal capturado se corrige con el movimiento contrario. El id es el movimientoId de la terminal.
CREATE TABLE pos_movimiento_caja (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  turno_id BINARY(16) NOT NULL,
  tipo VARCHAR(10) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  motivo_id BINARY(16) NOT NULL,
  observaciones TEXT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  INDEX ix_pos_movimiento_caja_turno_id (turno_id),
  INDEX ix_pos_movimiento_caja_empresa_id (empresa_id),
  INDEX ix_pos_movimiento_caja_sucursal_id (sucursal_id),
  INDEX ix_pos_movimiento_caja_creado_por (creado_por),
  CONSTRAINT fk_pos_movimiento_caja_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_pos_movimiento_caja_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_pos_movimiento_caja_turno_id FOREIGN KEY (turno_id) REFERENCES pos_turno (id),
  CONSTRAINT fk_pos_movimiento_caja_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_pos_movimiento_caja_tipo CHECK (tipo IN ('entrada', 'salida', 'retiro')),
  CONSTRAINT ck_pos_movimiento_caja_importe CHECK (importe > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Arqueos y cortes. El id es el arqueoId o el corteId de la terminal. Un corte vigente por turno (BR-POS-003, BR-POS-004): la columna generada vale el turno
-- solo si es un corte vigente. El corte anulado por una reapertura no se borra.
CREATE TABLE pos_corte (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  turno_id BINARY(16) NOT NULL,
  tipo VARCHAR(10) NOT NULL,
  estado VARCHAR(10) NOT NULL DEFAULT 'vigente',
  diferencia_total DECIMAL(14,2) NULL,
  tolerancia DECIMAL(14,2) NULL,
  autorizacion_id BINARY(16) NULL,
  declaraciones INT NOT NULL DEFAULT 1,
  observaciones TEXT NULL,
  anulado_por BINARY(16) NULL,
  anulado_en DATETIME(3) NULL,
  anulado_motivo VARCHAR(300) NULL,
  turno_corte_vigente_id BINARY(16) GENERATED ALWAYS AS (IF(tipo = 'corte' AND estado = 'vigente', turno_id, NULL)) STORED,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_pos_corte_turno_corte_vigente_id UNIQUE (turno_corte_vigente_id),
  INDEX ix_pos_corte_turno_id_tipo (turno_id, tipo),
  INDEX ix_pos_corte_empresa_id (empresa_id),
  INDEX ix_pos_corte_sucursal_id (sucursal_id),
  INDEX ix_pos_corte_creado_por (creado_por),
  INDEX ix_pos_corte_anulado_por (anulado_por),
  INDEX ix_pos_corte_actualizado_por (actualizado_por),
  CONSTRAINT fk_pos_corte_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_pos_corte_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_pos_corte_turno_id FOREIGN KEY (turno_id) REFERENCES pos_turno (id),
  CONSTRAINT fk_pos_corte_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_pos_corte_anulado_por FOREIGN KEY (anulado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_pos_corte_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_pos_corte_tipo CHECK (tipo IN ('arqueo', 'corte')),
  CONSTRAINT ck_pos_corte_estado CHECK (estado IN ('vigente', 'anulado')),
  CONSTRAINT ck_pos_corte_declaraciones CHECK (declaraciones >= 1),
  CONSTRAINT ck_pos_corte_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Un renglon por forma de pago. El arqueo guarda solo lo declarado: su esperado y su diferencia son nulos (el arqueo no los guarda).
CREATE TABLE pos_corte_forma (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  corte_id BINARY(16) NOT NULL,
  forma_pago_id VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  declarado DECIMAL(14,2) NOT NULL,
  esperado DECIMAL(14,2) NULL,
  diferencia DECIMAL(14,2) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_pos_corte_forma_corte_id_forma_pago_id UNIQUE (corte_id, forma_pago_id),
  INDEX ix_pos_corte_forma_empresa_id (empresa_id),
  INDEX ix_pos_corte_forma_sucursal_id (sucursal_id),
  CONSTRAINT fk_pos_corte_forma_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_pos_corte_forma_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_pos_corte_forma_corte_id FOREIGN KEY (corte_id) REFERENCES pos_corte (id),
  CONSTRAINT ck_pos_corte_forma_declarado CHECK (declarado >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Pagos recibidos (importe positivo) y devueltos (importe negativo). Solo se inserta: ni se edita ni se borra; un pago mal capturado se corrige con un
-- reembolso. El id es el pagoId de la terminal: un reintento con otra clave de idempotencia no duplica dinero. pagado_tipo y pagado_id apuntan al documento
-- sin llave foranea (ven.documento, fin.abono o ven.anticipo). El cambio solo existe en efectivo y se asigna al renglon de efectivo; lo aplicado al
-- documento es importe - cambio. Sin datos de tarjeta: la referencia es el folio de aprobacion de la terminal.
CREATE TABLE pos_pago (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  turno_id BINARY(16) NOT NULL,
  forma_pago_id VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  cambio DECIMAL(14,2) NOT NULL DEFAULT 0,
  referencia VARCHAR(50) NULL,
  estado VARCHAR(12) NOT NULL DEFAULT 'confirmado',
  pagado_tipo VARCHAR(50) NOT NULL,
  pagado_id BINARY(16) NOT NULL,
  compensa_a_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  INDEX ix_pos_pago_turno_id_forma_pago_id (turno_id, forma_pago_id),
  INDEX ix_pos_pago_pagado_tipo_pagado_id (pagado_tipo, pagado_id),
  INDEX ix_pos_pago_compensa_a_id (compensa_a_id),
  INDEX ix_pos_pago_empresa_id (empresa_id),
  INDEX ix_pos_pago_sucursal_id (sucursal_id),
  INDEX ix_pos_pago_creado_por (creado_por),
  CONSTRAINT fk_pos_pago_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_pos_pago_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_pos_pago_turno_id FOREIGN KEY (turno_id) REFERENCES pos_turno (id),
  CONSTRAINT fk_pos_pago_compensa_a_id FOREIGN KEY (compensa_a_id) REFERENCES pos_pago (id),
  CONSTRAINT fk_pos_pago_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_pos_pago_importe CHECK (importe <> 0),
  CONSTRAINT ck_pos_pago_cambio CHECK (cambio >= 0 AND (importe > 0 OR cambio = 0) AND (cambio <= importe OR importe < 0)),
  CONSTRAINT ck_pos_pago_estado CHECK (estado IN ('confirmado', 'devuelto'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- El carrito: sin precios, sin folio y sin efecto en inventario. contenido es el JSON de las lineas (DEC-135, punto 1); al recuperarla el servidor recalcula.
-- Recuperarla la elimina (DELETE): es el unico borrado fisico de POS y no toca dinero.
CREATE TABLE pos_venta_espera (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  etiqueta VARCHAR(200) NULL,
  cliente_id BINARY(16) NULL,
  cotizacion_id BINARY(16) NULL,
  contenido JSON NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  INDEX ix_pos_venta_espera_sucursal_id_creado_en (sucursal_id, creado_en),
  INDEX ix_pos_venta_espera_empresa_id (empresa_id),
  INDEX ix_pos_venta_espera_creado_por (creado_por),
  CONSTRAINT fk_pos_venta_espera_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_pos_venta_espera_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_pos_venta_espera_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Rastro de cada declaracion de corte que termino en 428 (SPEC-POS-001 §5.1, duda T10): el supervisor ve cuantas veces se conto. Se escribe en su propia
-- transaccion cuando la del corte ya se revirtio, por eso no lleva llaves foraneas: una llave foranea tomaria un bloqueo sobre la fila del turno o de la
-- sucursal y la esperaria. El corte que finalmente se guarda suma estas filas mas una a sus declaraciones. Solo se inserta.
CREATE TABLE pos_corte_intento (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  turno_id BINARY(16) NOT NULL,
  valor_solicitado DECIMAL(14,2) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  PRIMARY KEY (id),
  INDEX ix_pos_corte_intento_turno_id (turno_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Tolerancia de la diferencia del corte, por forma de pago y por sucursal (DP-24, SPEC-POS-001 duda N1). El valor lo da el negocio; mientras no lo de, rige 0:
-- toda diferencia distinta de cero pide la autorizacion de quien tenga pos.corte.autorizar_diferencia. Es el valor por omision, no un dato inventado.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c20101'), 'pos.tolerancia_diferencia', 'pos',
   'Importe de diferencia que el corte perdona por forma de pago antes de pedir autorizacion (BR-POS-003). Sin valor del negocio rige 0.', 'decimal', NULL, 0, NULL, 'sucursal', '0', UTC_TIMESTAMP(3));

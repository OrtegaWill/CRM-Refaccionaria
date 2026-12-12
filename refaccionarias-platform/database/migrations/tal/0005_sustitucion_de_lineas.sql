-- tal/0005: sustitucion de una refaccion requerida (SPEC-TAL-003 §6.1 puntos 3 y 6; IT-528, OC-14).
-- Mismas convenciones que tal/0001 a 0004: identificador BINARY(16), fechas DATETIME(3) en hora universal, sin borrado fisico. Las dos tablas son de solo insercion.
-- tal_sustitucion registra cada sustitucion (hereda o queda propuesta en el complementario); tal_sustitucion_impuesto es la copia firme de los impuestos de una linea
-- que hereda la autorizacion y nunca estuvo en una version enviada. Cantidades DECIMAL(14,4). No siembra nada.

CREATE TABLE tal_sustitucion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  orden_id BINARY(16) NOT NULL,
  linea_original_id BINARY(16) NOT NULL,
  linea_nueva_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  motivo VARCHAR(300) NOT NULL,
  hereda TINYINT(1) NOT NULL,
  precios_con_impuesto TINYINT(1) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_tal_sustitucion_linea_nueva_id UNIQUE (linea_nueva_id),
  INDEX ix_tal_sustitucion_linea_original_id (linea_original_id),
  INDEX ix_tal_sustitucion_orden_id (orden_id),
  INDEX ix_tal_sustitucion_empresa_id (empresa_id),
  INDEX ix_tal_sustitucion_sucursal_id (sucursal_id),
  CONSTRAINT fk_tal_sustitucion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_sustitucion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_sustitucion_orden_id FOREIGN KEY (orden_id) REFERENCES tal_orden (id),
  CONSTRAINT fk_tal_sustitucion_linea_original_id FOREIGN KEY (linea_original_id) REFERENCES tal_orden_linea (id),
  CONSTRAINT fk_tal_sustitucion_linea_nueva_id FOREIGN KEY (linea_nueva_id) REFERENCES tal_orden_linea (id),
  CONSTRAINT ck_tal_sustitucion_cantidad CHECK (cantidad > 0),
  CONSTRAINT ck_tal_sustitucion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE tal_sustitucion_impuesto (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  sustitucion_id BINARY(16) NOT NULL,
  clave VARCHAR(20) NOT NULL,
  nombre VARCHAR(100) NOT NULL,
  tasa DECIMAL(9,4) NOT NULL,
  monto DECIMAL(18,6) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_tal_sustitucion_impuesto_sustitucion_id_clave UNIQUE (sustitucion_id, clave),
  INDEX ix_tal_sustitucion_impuesto_empresa_id (empresa_id),
  INDEX ix_tal_sustitucion_impuesto_sucursal_id (sucursal_id),
  CONSTRAINT fk_tal_sustitucion_impuesto_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_sustitucion_impuesto_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_sustitucion_impuesto_sustitucion_id FOREIGN KEY (sustitucion_id) REFERENCES tal_sustitucion (id),
  CONSTRAINT ck_tal_sustitucion_impuesto_tasa CHECK (tasa >= 0),
  CONSTRAINT ck_tal_sustitucion_impuesto_monto CHECK (monto >= 0),
  CONSTRAINT ck_tal_sustitucion_impuesto_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

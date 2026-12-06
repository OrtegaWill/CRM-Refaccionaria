-- com/0003: requisicion de compra (SPEC-COM-002 §4 y §5.1, IT-395; DN-04, DN-25). Una requisicion es la necesidad de una sucursal, sin costos y sin aprobacion previa.
-- Mismas convenciones que com/0001. El estado (registrada, enAtencion, atendida) NO se guarda: se deriva de lo que las ordenes de compra citan (com/0005, C3); aqui
-- solo se guarda la accion que la termina (estado_accion: cancelada o rechazada) con su motivo del catalogo de CORE (motivo_id es opaco: sin llave foranea a core_).
-- huella es el SHA-256 de lo que la terminal envio: repetir el identificador con el mismo contenido devuelve lo guardado, y con otro contenido es 409.
-- La serie de folio com.requisicion la crea CORE. Sin datos del negocio: ningun motivo se siembra (DN-07).

CREATE TABLE com_requisicion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  folio_serie VARCHAR(20) NOT NULL,
  folio_numero BIGINT NOT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  area VARCHAR(100) NULL,
  observaciones TEXT NULL,
  estado_accion VARCHAR(10) NULL,
  motivo_id BINARY(16) NULL,
  motivo VARCHAR(300) NULL,
  huella CHAR(64) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_com_requisicion_sucursal_id_folio UNIQUE (sucursal_id, folio),
  INDEX ix_com_requisicion_empresa_id (empresa_id),
  INDEX ix_com_requisicion_sucursal_id (sucursal_id),
  INDEX ix_com_requisicion_empresa_id_sucursal_id_creado_en_id (empresa_id, sucursal_id, creado_en, id),
  INDEX ix_com_requisicion_creado_por (creado_por),
  INDEX ix_com_requisicion_actualizado_por (actualizado_por),
  CONSTRAINT fk_com_requisicion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_com_requisicion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_com_requisicion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_com_requisicion_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_com_requisicion_estado_accion CHECK (estado_accion IS NULL OR estado_accion IN ('cancelada', 'rechazada')),
  CONSTRAINT ck_com_requisicion_folio_numero CHECK (folio_numero >= 1),
  CONSTRAINT ck_com_requisicion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE com_requisicion_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  requisicion_id BINARY(16) NOT NULL,
  orden SMALLINT NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  fecha_requerida DATE NULL,
  nota VARCHAR(300) NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_com_requisicion_linea_requisicion_id_orden UNIQUE (requisicion_id, orden),
  INDEX ix_com_requisicion_linea_empresa_id (empresa_id),
  INDEX ix_com_requisicion_linea_sucursal_id (sucursal_id),
  INDEX ix_com_requisicion_linea_concepto_id (concepto_id),
  CONSTRAINT fk_com_requisicion_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_com_requisicion_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_com_requisicion_linea_requisicion_id FOREIGN KEY (requisicion_id) REFERENCES com_requisicion (id),
  CONSTRAINT fk_com_requisicion_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT ck_com_requisicion_linea_cantidad CHECK (cantidad > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

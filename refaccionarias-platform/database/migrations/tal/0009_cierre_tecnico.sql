-- tal/0009: cierre tecnico de la orden y sus lineas cobradas (SPEC-TAL-004 §6.1 puntos 3 y 6; SPEC-TAL-001 OC-18; IT-538).
-- Mismas convenciones que tal/0001 a 0008. tal_cierre solo cambia de estado (vigente a reemplazado, nuevo cierre de IT-539); tal_cierre_linea es de solo insercion.
-- vigente_clave (generada) con la clase es la barrera de TAL contra dos documentos vigentes de la misma clase por orden (BR-TAL-012). documento_id y documento_linea_id
-- son de VEN (sin llave foranea, como lo ajeno); nulos cuando no hubo nada que cobrar. Agrega cierre_id a tal_consumo_no_cobrado: nulo es lo clasificado para cancelar.
-- No siembra nada.

CREATE TABLE tal_cierre (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  orden_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  clase VARCHAR(20) NOT NULL,
  estado VARCHAR(20) NOT NULL DEFAULT 'vigente',
  documento_id BINARY(16) NULL,
  documento_folio VARCHAR(40) NULL,
  total DECIMAL(14,2) NOT NULL DEFAULT 0,
  autorizacion_id BINARY(16) NULL,
  cerro_id BINARY(16) NOT NULL,
  momento DATETIME(3) NOT NULL,
  vigente_clave BINARY(16) GENERATED ALWAYS AS (IF(estado = 'vigente', orden_id, NULL)) STORED,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_tal_cierre_vigente_clave_clase UNIQUE (vigente_clave, clase),
  CONSTRAINT uq_tal_cierre_orden_id_numero UNIQUE (orden_id, numero),
  CONSTRAINT uq_tal_cierre_documento_id UNIQUE (documento_id),
  INDEX ix_tal_cierre_empresa_id (empresa_id),
  INDEX ix_tal_cierre_sucursal_id (sucursal_id),
  INDEX ix_tal_cierre_cerro_id (cerro_id),
  CONSTRAINT fk_tal_cierre_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_cierre_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_cierre_orden_id FOREIGN KEY (orden_id) REFERENCES tal_orden (id),
  CONSTRAINT fk_tal_cierre_cerro_id FOREIGN KEY (cerro_id) REFERENCES core_usuario (id),
  CONSTRAINT ck_tal_cierre_numero CHECK (numero >= 1),
  CONSTRAINT ck_tal_cierre_clase CHECK (clase IN ('principal', 'complementario')),
  CONSTRAINT ck_tal_cierre_estado CHECK (estado IN ('vigente', 'reemplazado')),
  CONSTRAINT ck_tal_cierre_documento CHECK ((documento_id IS NULL) = (documento_folio IS NULL)),
  CONSTRAINT ck_tal_cierre_total CHECK (total >= 0),
  CONSTRAINT ck_tal_cierre_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE tal_cierre_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  cierre_id BINARY(16) NOT NULL,
  orden_linea_id BINARY(16) NOT NULL,
  documento_linea_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_tal_cierre_linea_cierre_id_orden_linea_id UNIQUE (cierre_id, orden_linea_id),
  CONSTRAINT uq_tal_cierre_linea_documento_linea_id UNIQUE (documento_linea_id),
  INDEX ix_tal_cierre_linea_orden_linea_id (orden_linea_id),
  INDEX ix_tal_cierre_linea_empresa_id (empresa_id),
  INDEX ix_tal_cierre_linea_sucursal_id (sucursal_id),
  CONSTRAINT fk_tal_cierre_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_cierre_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_cierre_linea_cierre_id FOREIGN KEY (cierre_id) REFERENCES tal_cierre (id),
  CONSTRAINT fk_tal_cierre_linea_orden_linea_id FOREIGN KEY (orden_linea_id) REFERENCES tal_orden_linea (id),
  CONSTRAINT ck_tal_cierre_linea_cantidad CHECK (cantidad > 0),
  CONSTRAINT ck_tal_cierre_linea_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

ALTER TABLE tal_consumo_no_cobrado
  ADD COLUMN cierre_id BINARY(16) NULL AFTER orden_linea_id,
  ADD INDEX ix_tal_consumo_no_cobrado_cierre_id (cierre_id),
  ADD CONSTRAINT fk_tal_consumo_no_cobrado_cierre_id FOREIGN KEY (cierre_id) REFERENCES tal_cierre (id);

-- tal/0007: consumo de refacciones que no se cobra, clasificado para cancelar la orden (SPEC-TAL-004 §6.1 punto 9 y §9; SPEC-TAL-001 OC-16; IT-531).
-- Mismas convenciones que tal/0001 a 0006: identificador BINARY(16), fechas DATETIME(3) en hora universal, sin borrado fisico. Solo insercion: una clasificacion no se edita.
-- Sin cierre_id: lo agrega OC-18 (cierre tecnico); hasta entonces toda fila es la clasificacion para cancelar. autorizacion_id es la de CORE (sin llave foranea, como lo ajeno).
-- No siembra nada.

CREATE TABLE tal_consumo_no_cobrado (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  orden_id BINARY(16) NOT NULL,
  orden_linea_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  clasificacion VARCHAR(20) NOT NULL,
  motivo VARCHAR(300) NOT NULL,
  autorizacion_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_tal_consumo_no_cobrado_orden_linea_id (orden_linea_id),
  INDEX ix_tal_consumo_no_cobrado_orden_id (orden_id),
  INDEX ix_tal_consumo_no_cobrado_empresa_id (empresa_id),
  INDEX ix_tal_consumo_no_cobrado_sucursal_id (sucursal_id),
  CONSTRAINT fk_tal_consumo_no_cobrado_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_consumo_no_cobrado_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_consumo_no_cobrado_orden_id FOREIGN KEY (orden_id) REFERENCES tal_orden (id),
  CONSTRAINT fk_tal_consumo_no_cobrado_orden_linea_id FOREIGN KEY (orden_linea_id) REFERENCES tal_orden_linea (id),
  CONSTRAINT ck_tal_consumo_no_cobrado_cantidad CHECK (cantidad > 0),
  CONSTRAINT ck_tal_consumo_no_cobrado_clasificacion CHECK (clasificacion IN ('garantia', 'cortesia', 'cargo_interno')),
  CONSTRAINT ck_tal_consumo_no_cobrado_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

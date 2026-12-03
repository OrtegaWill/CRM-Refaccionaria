-- pos/0003: copia del abono cobrado por caja para su comprobante (SPEC-POS-001 5.1 y SPEC-FIN-001 5.1; IT-045).
-- POS no lee las tablas de FIN: guarda aqui lo que FIN le respondio al registrar el abono (folio, nombre del cliente al abonar, importe, aplicaciones y saldo restante), como las copias de una venta
-- (BR-VEN-007). El identificador es el abonoId que genera la terminal y que FIN ya impide repetir. Sin edicion ni borrado.
CREATE TABLE pos_abono_cobrado (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  turno_id BINARY(16) NOT NULL,
  folio VARCHAR(50) NOT NULL,
  tercero_id BINARY(16) NOT NULL,
  tercero_nombre VARCHAR(200) NOT NULL,
  moneda VARCHAR(10) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  cambio DECIMAL(14,2) NOT NULL DEFAULT 0,
  saldo_restante DECIMAL(14,2) NOT NULL,
  aplicaciones JSON NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  INDEX ix_pos_abono_cobrado_empresa_id (empresa_id),
  INDEX ix_pos_abono_cobrado_sucursal_id (sucursal_id),
  INDEX ix_pos_abono_cobrado_turno_id (turno_id),
  INDEX ix_pos_abono_cobrado_creado_por (creado_por),
  CONSTRAINT fk_pos_abono_cobrado_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_pos_abono_cobrado_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_pos_abono_cobrado_turno_id FOREIGN KEY (turno_id) REFERENCES pos_turno (id),
  CONSTRAINT fk_pos_abono_cobrado_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_pos_abono_cobrado_importe CHECK (importe > 0 AND cambio >= 0 AND saldo_restante >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

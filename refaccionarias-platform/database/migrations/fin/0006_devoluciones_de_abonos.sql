-- fin/0006: cuanto de lo abonado a un documento por cobrar paso a saldo a favor por una devolucion (SPEC-FIN-001 seccion 5.1, "Reversa de un abono"; DEC-219 H-45 A, DEC-228; IT-355).
-- Lo declara VEN en la transaccion de la devolucion; con una fila aqui, los abonos de ese documento ya no se revierten. Solo se inserta y se lee. Aditiva y sin llenado: las
-- devoluciones anteriores no quedan declaradas.
CREATE TABLE fin_devolucion_de_abono (
  empresa_id BINARY(16) NOT NULL,
  origen_tipo VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  origen_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  documento_cobrar_id BINARY(16) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (empresa_id, origen_tipo, origen_id),
  INDEX ix_fin_devolucion_de_abono_sucursal_id (sucursal_id),
  INDEX ix_fin_devolucion_de_abono_documento_cobrar_id (documento_cobrar_id),
  INDEX ix_fin_devolucion_de_abono_creado_por (creado_por),
  CONSTRAINT fk_fin_devolucion_de_abono_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_devolucion_de_abono_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_fin_devolucion_de_abono_documento_cobrar_id FOREIGN KEY (documento_cobrar_id) REFERENCES fin_documento_cobrar (id),
  CONSTRAINT fk_fin_devolucion_de_abono_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_fin_devolucion_de_abono_importe CHECK (importe > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

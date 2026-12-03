-- fin/0002: candado del cliente (SPEC-FIN-001 5.1, orden de bloqueos; IT-043). TODA operacion que cambia o decide sobre el dinero de un cliente (venta a credito, linea de credito,
-- abono, reversa, cancelacion, devolucion, saldos a favor y aviso diario) toma primero esta fila, con o sin linea de credito: un solo candado, sin ramas. La fila se crea o se toma sin
-- carrera (INSERT ... ON DUPLICATE KEY UPDATE sobre la llave primaria, un solo enunciado con candado exclusivo) y nunca se borra.
-- El orden unico en todo FIN es: este candado, la linea del cliente, documentos por cobrar por identificador, saldos a favor por identificador.
CREATE TABLE fin_cliente_candado (
  empresa_id BINARY(16) NOT NULL,
  tercero_id BINARY(16) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (empresa_id, tercero_id),
  INDEX ix_fin_cliente_candado_tercero_id (tercero_id),
  CONSTRAINT fk_fin_cliente_candado_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_cliente_candado_tercero_id FOREIGN KEY (tercero_id) REFERENCES ter_tercero (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

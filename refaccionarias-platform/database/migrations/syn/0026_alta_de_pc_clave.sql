-- syn/0026 (IT-693; enmienda de PCs del portal, Alta; SPEC-SYN-003 §6): idempotencia del alta de PC en el central SIN guardar la respuesta, que
-- lleva el codigo de activacion en claro. Solo se guarda que (organizacion, usuario, clave) ya dio de alta una PC y cual: repetir la clave
-- responde 409 syn.pc.alta_repetida con el dispositivo_id y nunca el codigo. La fila nace primero, en la misma transaccion
-- que la orden altaPc (si el alta se rechaza, no queda).
CREATE TABLE syn_alta_de_pc_clave (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  clave BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  dispositivo_id BINARY(16) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_alta_de_pc_clave_organizacion_id_usuario_id_clave UNIQUE (organizacion_id, usuario_id, clave),
  INDEX ix_syn_alta_de_pc_clave_dispositivo_id (dispositivo_id),
  CONSTRAINT fk_syn_alta_de_pc_clave_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_alta_de_pc_clave_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_alta_de_pc_clave_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- fin/0005: una operacion revierte saldos iniciales una sola vez (SPEC-FIN-001 seccion 14.4, regla dura 11; IT-293). Las columnas de fin/0003 y fin/0004 no impiden que dos
-- reversas simultaneas de cargas distintas (de partida, o de partida contra carga entera) confirmen el mismo operacionId. Cada reversa inserta aqui su operacion dentro de su
-- transaccion: la llave primaria deja pasar una sola. Solo se inserta y se lee. Aditiva y sin llenado: las reversas anteriores se siguen reconociendo por las partidas y la carga.
CREATE TABLE fin_saldo_inicial_reversa_operacion (
  empresa_id BINARY(16) NOT NULL,
  operacion_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  carga_id BINARY(16) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  PRIMARY KEY (empresa_id, operacion_id),
  INDEX ix_fin_saldo_inicial_reversa_operacion_sucursal_id (sucursal_id),
  INDEX ix_fin_saldo_inicial_reversa_operacion_carga_id (carga_id),
  INDEX ix_fin_saldo_inicial_reversa_operacion_creado_por (creado_por),
  CONSTRAINT fk_fin_saldo_inicial_reversa_operacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_saldo_inicial_reversa_operacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_fin_saldo_inicial_reversa_operacion_carga_id FOREIGN KEY (carga_id) REFERENCES fin_saldo_inicial_carga (id),
  CONSTRAINT fk_fin_saldo_inicial_reversa_operacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

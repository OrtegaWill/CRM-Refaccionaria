-- core/0027: credencial de emergencia y sesión de emergencia en el central (SPEC-SYN-005 §4 y §9; ADR-015 punto 6; ADR-016; DV2-06 = B; IT-609).
-- La misma base sirve a la sucursal y al central (ADR-002); estas tablas solo se llenan en el central.
-- core_credencial_central: una por usuario. Solo el resumen derivado de la contraseña de emergencia (la regla y la derivación son las del portal, D5);
-- la contraseña de mostrador nunca sube. sucursal_id es la sucursal en la que se dio de alta (quien la da de alta tiene syn.emergencia.activar ahí, D4).
CREATE TABLE core_credencial_central (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  resumen VARCHAR(200) COLLATE utf8mb4_bin NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NOT NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_credencial_central_usuario_id UNIQUE (usuario_id),
  INDEX ix_core_credencial_central_empresa_id_sucursal_id (empresa_id, sucursal_id),
  CONSTRAINT fk_core_credencial_central_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_credencial_central_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_core_credencial_central_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_credencial_central_estado CHECK (estado IN ('activa', 'baja')),
  CONSTRAINT ck_core_credencial_central_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- core_sesion_emergencia: una sesión de emergencia, atada a la PC que firmó y a la emergencia abierta. Solo el resumen SHA-256 del token; vence a las
-- 10 horas. Cerrar la emergencia la invalida porque cada uso vuelve a comprobarla (D6), sin tarea.
CREATE TABLE core_sesion_emergencia (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  dispositivo_id BINARY(16) NOT NULL,
  emergencia_id BINARY(16) NOT NULL,
  resumen BINARY(32) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  cerrada_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_sesion_emergencia_resumen UNIQUE (resumen),
  INDEX ix_core_sesion_emergencia_usuario_id (usuario_id),
  INDEX ix_core_sesion_emergencia_empresa_id_sucursal_id (empresa_id, sucursal_id),
  CONSTRAINT fk_core_sesion_emergencia_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_sesion_emergencia_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_core_sesion_emergencia_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_sesion_emergencia_vence_en CHECK (vence_en > creado_en),
  CONSTRAINT ck_core_sesion_emergencia_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

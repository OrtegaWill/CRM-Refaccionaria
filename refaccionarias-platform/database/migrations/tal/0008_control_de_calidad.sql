-- tal/0008: control de calidad y regreso a trabajo (SPEC-TAL-004 §6.1 puntos 3 y 4; SPEC-TAL-001 OC-17; IT-536).
-- Mismas convenciones que tal/0001 a 0007. Las dos tablas son de solo insercion: una ronda no se edita, se registra otra. Las respuestas a la lista
-- van en tal_verificacion_respuesta (tal/0001) con momento 'calidad' y la ronda. Cierra la llave pendiente de tal_actividad.control_calidad_id (tal/0006).
-- No siembra listas ni datos del negocio: solo la definicion del parametro de la revision independiente (BR-TAL-018), encendido.

CREATE TABLE tal_control_calidad (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  orden_id BINARY(16) NOT NULL,
  ronda INT NOT NULL,
  lista_id BINARY(16) NULL,
  resultado VARCHAR(20) NOT NULL,
  motivo VARCHAR(300) NULL,
  observaciones TEXT NULL,
  reviso_id BINARY(16) NOT NULL,
  revision_independiente TINYINT(1) NOT NULL,
  momento DATETIME(3) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_tal_control_calidad_orden_id_ronda UNIQUE (orden_id, ronda),
  INDEX ix_tal_control_calidad_lista_id (lista_id),
  INDEX ix_tal_control_calidad_reviso_id (reviso_id),
  INDEX ix_tal_control_calidad_empresa_id (empresa_id),
  INDEX ix_tal_control_calidad_sucursal_id (sucursal_id),
  INDEX ix_tal_control_calidad_creado_por (creado_por),
  CONSTRAINT fk_tal_control_calidad_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_control_calidad_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_control_calidad_orden_id FOREIGN KEY (orden_id) REFERENCES tal_orden (id),
  CONSTRAINT fk_tal_control_calidad_lista_id FOREIGN KEY (lista_id) REFERENCES tal_lista_verificacion (id),
  CONSTRAINT fk_tal_control_calidad_reviso_id FOREIGN KEY (reviso_id) REFERENCES core_usuario (id),
  CONSTRAINT fk_tal_control_calidad_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_tal_control_calidad_ronda CHECK (ronda >= 1),
  CONSTRAINT ck_tal_control_calidad_resultado CHECK (resultado IN ('pasa', 'no_pasa')),
  CONSTRAINT ck_tal_control_calidad_motivo CHECK (resultado <> 'no_pasa' OR motivo IS NOT NULL),
  CONSTRAINT ck_tal_control_calidad_revision_independiente CHECK (revision_independiente IN (0, 1)),
  CONSTRAINT ck_tal_control_calidad_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE tal_control_calidad_prueba (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  control_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  descripcion VARCHAR(300) NOT NULL,
  resultado VARCHAR(20) NOT NULL,
  medicion VARCHAR(100) NULL,
  nota VARCHAR(500) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_tal_control_calidad_prueba_control_id_numero UNIQUE (control_id, numero),
  INDEX ix_tal_control_calidad_prueba_empresa_id (empresa_id),
  INDEX ix_tal_control_calidad_prueba_sucursal_id (sucursal_id),
  INDEX ix_tal_control_calidad_prueba_creado_por (creado_por),
  CONSTRAINT fk_tal_control_calidad_prueba_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_control_calidad_prueba_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_control_calidad_prueba_control_id FOREIGN KEY (control_id) REFERENCES tal_control_calidad (id),
  CONSTRAINT fk_tal_control_calidad_prueba_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_tal_control_calidad_prueba_numero CHECK (numero >= 1),
  CONSTRAINT ck_tal_control_calidad_prueba_resultado CHECK (resultado IN ('correcta', 'incorrecta', 'no_aplica')),
  CONSTRAINT ck_tal_control_calidad_prueba_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

ALTER TABLE tal_actividad
  ADD INDEX ix_tal_actividad_control_calidad_id (control_calidad_id),
  ADD CONSTRAINT fk_tal_actividad_control_calidad_id FOREIGN KEY (control_calidad_id) REFERENCES tal_control_calidad (id);

INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f30008'), 'tal.calidad_revision_independiente', 'tal',
   'Si quien libera el control de calidad no puede tener tramos de trabajo en la orden (BR-TAL-018). Encendido por omision.', 'logico', NULL, NULL, NULL, 'sucursal', 'true', UTC_TIMESTAMP(3));

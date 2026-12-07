-- IT-418 (AV1; SPEC-CORE-003 §4; SC-035, T-01 y T-02): la bandeja de avisos. core/0005 dejo esta tabla para otra entrega y nunca la creo.
-- Un aviso va a un usuario o a un rol de una sucursal (exactamente uno de los dos). El rol se guarda por su id, no por su nombre, que el cliente
-- puede renombrar. A quien llega un aviso de rol se decide al LEER, no al publicar. Solo inserta: no hay Actualizar ni Borrar (la purga es de AV2).
-- destino_usuario_id no lleva llave foranea: un destinatario que ya no existe deja un aviso que nadie ve (SPEC-CORE-003 §7), no una falla del hecho que avisa.
CREATE TABLE core_aviso (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  tipo VARCHAR(100) COLLATE utf8mb4_bin NOT NULL,
  titulo VARCHAR(120) NOT NULL,
  mensaje VARCHAR(500) NOT NULL,
  destino_usuario_id BINARY(16) NULL,
  destino_rol_id BINARY(16) NULL,
  enlace_tipo VARCHAR(60) COLLATE utf8mb4_bin NULL,
  enlace_id BINARY(16) NULL,
  clave_unica VARCHAR(160) COLLATE utf8mb4_bin NULL,
  severidad VARCHAR(10) NOT NULL DEFAULT 'info',
  creado_en DATETIME(3) NOT NULL,
  vence_en DATETIME(3) NULL,
  PRIMARY KEY (id),
  -- Los nulos no chocan: un aviso sin clave nunca se considera repetido.
  CONSTRAINT uq_core_aviso_empresa_id_clave_unica UNIQUE (empresa_id, clave_unica),
  INDEX ix_core_aviso_destino_usuario (empresa_id, sucursal_id, destino_usuario_id, creado_en),
  INDEX ix_core_aviso_destino_rol (empresa_id, sucursal_id, destino_rol_id, creado_en),
  INDEX ix_core_aviso_sucursal_id (sucursal_id),
  INDEX ix_core_aviso_destino_rol_id (destino_rol_id),
  CONSTRAINT fk_core_aviso_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_aviso_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_core_aviso_destino_rol_id FOREIGN KEY (destino_rol_id) REFERENCES core_rol (id),
  CONSTRAINT ck_core_aviso_destino CHECK ((destino_usuario_id IS NULL) <> (destino_rol_id IS NULL)),
  CONSTRAINT ck_core_aviso_severidad CHECK (severidad IN ('info', 'atencion', 'critica')),
  CONSTRAINT ck_core_aviso_texto CHECK (CHAR_LENGTH(TRIM(tipo)) > 0 AND CHAR_LENGTH(TRIM(titulo)) > 0 AND CHAR_LENGTH(TRIM(mensaje)) > 0),
  CONSTRAINT ck_core_aviso_enlace CHECK ((enlace_tipo IS NULL) = (enlace_id IS NULL))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Lectura por persona (SPEC-CORE-003 §4): un aviso a un rol lo lee cada usuario por separado. La llave (aviso, usuario) hace idempotente el marcado. Solo inserta.
CREATE TABLE core_aviso_lectura (
  aviso_id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  leido_en DATETIME(3) NOT NULL,
  PRIMARY KEY (aviso_id, usuario_id),
  INDEX ix_core_aviso_lectura_usuario_id (usuario_id),
  CONSTRAINT fk_core_aviso_lectura_aviso_id FOREIGN KEY (aviso_id) REFERENCES core_aviso (id),
  CONSTRAINT fk_core_aviso_lectura_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_usuario (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

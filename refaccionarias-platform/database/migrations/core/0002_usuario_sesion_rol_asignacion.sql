-- core/0002: usuarios, roles, asignaciones de rol y sesiones (SPEC-CORE-001, paso 3; IT-005).
-- Mismas convenciones que core/0001: identificador BINARY(16) con UUID version 7, fechas DATETIME(3) en hora universal,
-- sin borrado fisico (BR-CORE-005), dispositivo_id sin llave foranea (la tabla de dispositivos no es de CORE).
-- Tambien cierra el pendiente P7 de IT-004: creado_por y actualizado_por de las tablas anteriores reciben su llave foranea
-- a core_usuario. Cada llave foranea lleva su indice (modelo-fisico 5).

CREATE TABLE core_usuario (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  -- Unico dentro de la organizacion, sin distinguir mayusculas (IT-005, P7). Con acentos si distingue.
  nombre_acceso VARCHAR(100) COLLATE utf8mb4_0900_as_ci NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  -- Formato PBKDF2-SHA256$iteraciones$sal$derivacion (IT-005, P3). Nunca la contrasena en claro.
  resumen_contrasena VARCHAR(255) COLLATE utf8mb4_bin NOT NULL,
  -- activo, bloqueado (por un administrador, no se desbloquea solo) o desactivado.
  estado VARCHAR(20) NOT NULL DEFAULT 'activo',
  intentos_fallidos INT NOT NULL DEFAULT 0,
  -- Bloqueo temporal por intentos fallidos (IT-005, P4). Nulo si no hay.
  bloqueado_hasta DATETIME(3) NULL,
  debe_cambiar_contrasena TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_usuario_organizacion_id_nombre_acceso UNIQUE (organizacion_id, nombre_acceso),
  INDEX ix_core_usuario_creado_por (creado_por),
  INDEX ix_core_usuario_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_usuario_organizacion_id FOREIGN KEY (organizacion_id) REFERENCES core_organizacion (id),
  CONSTRAINT fk_core_usuario_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_usuario_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_usuario_nombre_acceso CHECK (CHAR_LENGTH(TRIM(nombre_acceso)) > 0),
  CONSTRAINT ck_core_usuario_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_core_usuario_resumen_contrasena CHECK (CHAR_LENGTH(resumen_contrasena) > 0),
  CONSTRAINT ck_core_usuario_estado CHECK (estado IN ('activo', 'bloqueado', 'desactivado')),
  CONSTRAINT ck_core_usuario_intentos_fallidos CHECK (intentos_fallidos >= 0),
  CONSTRAINT ck_core_usuario_debe_cambiar_contrasena CHECK (debe_cambiar_contrasena IN (0, 1)),
  CONSTRAINT ck_core_usuario_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Estructura minima del rol: sus permisos llegan con el paso 4 y los roles semilla con el paso 6.
CREATE TABLE core_rol (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  nombre VARCHAR(100) NOT NULL,
  es_semilla TINYINT(1) NOT NULL DEFAULT 0,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_rol_empresa_id_nombre UNIQUE (empresa_id, nombre),
  INDEX ix_core_rol_creado_por (creado_por),
  INDEX ix_core_rol_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_rol_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_rol_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_rol_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_rol_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_core_rol_es_semilla CHECK (es_semilla IN (0, 1)),
  CONSTRAINT ck_core_rol_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE core_asignacion_rol (
  id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  rol_id BINARY(16) NOT NULL,
  -- organizacion, empresa o sucursal. alcance_id es el identificador de ese nivel: no lleva llave foranea porque
  -- apunta a una de tres tablas. La aplicacion comprueba que exista y que sea de la organizacion del usuario.
  tipo_alcance VARCHAR(20) NOT NULL,
  alcance_id BINARY(16) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_asignacion_rol_alcance UNIQUE (usuario_id, rol_id, tipo_alcance, alcance_id),
  INDEX ix_core_asignacion_rol_rol_id (rol_id),
  INDEX ix_core_asignacion_rol_alcance_id (alcance_id),
  INDEX ix_core_asignacion_rol_creado_por (creado_por),
  INDEX ix_core_asignacion_rol_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_asignacion_rol_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_asignacion_rol_rol_id FOREIGN KEY (rol_id) REFERENCES core_rol (id),
  CONSTRAINT fk_core_asignacion_rol_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_asignacion_rol_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_asignacion_rol_tipo_alcance CHECK (tipo_alcance IN ('organizacion', 'empresa', 'sucursal')),
  CONSTRAINT ck_core_asignacion_rol_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Sesiones e historial de accesos (FR-CORE-006). Cada fila es una sesion o un intento de acceso rechazado.
-- Los tokens nunca se guardan: solo su resumen SHA-256 (IT-005, P2). Una sesion cerrada o un intento rechazado no
-- conservan ningun resumen. El rechazo de un usuario que no existe queda sin usuario y sin nombre de acceso.
CREATE TABLE core_sesion (
  id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NULL,
  sucursal_id BINARY(16) NULL,
  -- activa, cerrada o rechazada.
  estado VARCHAR(20) NOT NULL,
  -- En una sesion rechazada, el motivo real del rechazo. En una cerrada, el motivo del cierre. Nulo si esta activa.
  motivo VARCHAR(40) NULL,
  token_acceso_resumen BINARY(32) NULL,
  token_renovacion_resumen BINARY(32) NULL,
  -- El token de renovacion anterior a la ultima rotacion: usarlo es una reutilizacion (PS-07).
  token_renovacion_anterior_resumen BINARY(32) NULL,
  acceso_vence_en DATETIME(3) NULL,
  renovacion_vence_en DATETIME(3) NULL,
  cerrada_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_sesion_token_acceso_resumen UNIQUE (token_acceso_resumen),
  CONSTRAINT uq_core_sesion_token_renovacion_resumen UNIQUE (token_renovacion_resumen),
  INDEX ix_core_sesion_token_renovacion_anterior_resumen (token_renovacion_anterior_resumen),
  INDEX ix_core_sesion_usuario_id_creado_en (usuario_id, creado_en),
  INDEX ix_core_sesion_sucursal_id (sucursal_id),
  INDEX ix_core_sesion_creado_por (creado_por),
  INDEX ix_core_sesion_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_sesion_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_sesion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_core_sesion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_sesion_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_sesion_estado CHECK (estado IN ('activa', 'cerrada', 'rechazada')),
  CONSTRAINT ck_core_sesion_tokens CHECK (
    (estado = 'activa'
      AND usuario_id IS NOT NULL AND sucursal_id IS NOT NULL
      AND token_acceso_resumen IS NOT NULL AND token_renovacion_resumen IS NOT NULL
      AND acceso_vence_en IS NOT NULL AND renovacion_vence_en IS NOT NULL
      AND motivo IS NULL AND cerrada_en IS NULL)
    OR (estado <> 'activa'
      AND token_acceso_resumen IS NULL AND token_renovacion_resumen IS NULL AND token_renovacion_anterior_resumen IS NULL
      AND motivo IS NOT NULL)),
  CONSTRAINT ck_core_sesion_cierre CHECK ((estado = 'cerrada') = (cerrada_en IS NOT NULL)),
  CONSTRAINT ck_core_sesion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Pendiente P7 de IT-004: las llaves foraneas de origen y cambio de las tablas anteriores.
ALTER TABLE core_organizacion
  ADD INDEX ix_core_organizacion_creado_por (creado_por),
  ADD INDEX ix_core_organizacion_actualizado_por (actualizado_por),
  ADD CONSTRAINT fk_core_organizacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  ADD CONSTRAINT fk_core_organizacion_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id);

ALTER TABLE core_empresa
  ADD INDEX ix_core_empresa_creado_por (creado_por),
  ADD INDEX ix_core_empresa_actualizado_por (actualizado_por),
  ADD CONSTRAINT fk_core_empresa_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  ADD CONSTRAINT fk_core_empresa_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id);

ALTER TABLE core_sucursal
  ADD INDEX ix_core_sucursal_creado_por (creado_por),
  ADD INDEX ix_core_sucursal_actualizado_por (actualizado_por),
  ADD CONSTRAINT fk_core_sucursal_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  ADD CONSTRAINT fk_core_sucursal_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id);

-- core/0024: acceso al portal central (SPEC-SYN-003 §5, §8.1 a §8.4 y §8.6; IT-586). Se crean en toda base (un solo juego de migraciones, D3):
-- en la sucursal quedan vacías. La persona es la misma fila de core_usuario; lo que cambia es la credencial (T1). Nada de esto viaja a la sucursal.
-- Ningún secreto en claro: contraseña derivada con clave adicional fuera de la base, secreto del segundo factor cifrado con una llave fuera de la base,
-- y de los códigos y sesiones solo su resumen SHA-256.

-- Invitación de un solo uso. En esta entrega solo la emite el comando del servidor «crear-operador» (tipo operador, invitado_por nulo).
CREATE TABLE core_invitacion (
  id BINARY(16) NOT NULL,
  correo VARCHAR(254) COLLATE utf8mb4_0900_ai_ci NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  tipo VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  resumen_codigo BINARY(32) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  invitado_por BINARY(16) NULL,
  usada_en DATETIME(3) NULL,
  usuario_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_invitacion_resumen_codigo UNIQUE (resumen_codigo),
  INDEX ix_core_invitacion_organizacion_id (organizacion_id),
  INDEX ix_core_invitacion_usuario_id (usuario_id),
  CONSTRAINT fk_core_invitacion_organizacion_id FOREIGN KEY (organizacion_id) REFERENCES core_organizacion (id),
  CONSTRAINT fk_core_invitacion_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_invitacion_tipo CHECK (tipo IN ('operador')),
  CONSTRAINT ck_core_invitacion_correo CHECK (CHAR_LENGTH(TRIM(correo)) > 0),
  CONSTRAINT ck_core_invitacion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Credencial del portal: una por persona; el correo identifica la cuenta en todo el central.
CREATE TABLE core_acceso_portal (
  usuario_id BINARY(16) NOT NULL,
  correo VARCHAR(254) COLLATE utf8mb4_0900_ai_ci NOT NULL,
  resumen_contrasena VARCHAR(255) COLLATE utf8mb4_bin NOT NULL,
  -- pendiente_factor: aceptó la invitación y aún no confirma su primer segundo factor.
  estado VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  es_operador TINYINT(1) NOT NULL DEFAULT 0,
  ultimo_acceso_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (usuario_id),
  CONSTRAINT uq_core_acceso_portal_correo UNIQUE (correo),
  CONSTRAINT fk_core_acceso_portal_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_acceso_portal_estado CHECK (estado IN ('pendiente_factor', 'activo', 'suspendido')),
  CONSTRAINT ck_core_acceso_portal_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Segundo factor. «aplicacion» (TOTP): secreto cifrado y el último paso de 30 s aceptado (un código sirve una sola vez). «llave» (WebAuthn) queda para su ficha.
CREATE TABLE core_segundo_factor (
  id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  tipo VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  secreto_cifrado VARBINARY(256) NULL,
  clave_publica VARBINARY(1024) NULL,
  nombre VARCHAR(80) NOT NULL,
  ultimo_paso BIGINT NULL,
  confirmado_en DATETIME(3) NULL,
  ultimo_uso_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_core_segundo_factor_usuario_id (usuario_id),
  CONSTRAINT fk_core_segundo_factor_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_acceso_portal (usuario_id),
  CONSTRAINT ck_core_segundo_factor_tipo CHECK (tipo IN ('llave', 'aplicacion')),
  CONSTRAINT ck_core_segundo_factor_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Códigos de recuperación de un solo uso: solo su resumen.
CREATE TABLE core_codigo_recuperacion (
  id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  resumen BINARY(32) NOT NULL,
  usado_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_codigo_recuperacion_usuario_id_resumen UNIQUE (usuario_id, resumen),
  CONSTRAINT fk_core_codigo_recuperacion_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_acceso_portal (usuario_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Sesión del portal (cookie __Host-). Solo el resumen del identificador y de la marca contra peticiones de otros sitios; los dos cambian al entrar y al
-- pasar el segundo factor. segundo_factor_en nulo: solo pasó la contraseña y ninguna ruta de datos responde.
CREATE TABLE core_sesion_portal (
  id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  resumen BINARY(32) NOT NULL,
  resumen_marca BINARY(32) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  ultimo_uso_en DATETIME(3) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  direccion VARCHAR(45) COLLATE utf8mb4_bin NULL,
  navegador VARCHAR(200) NULL,
  segundo_factor_en DATETIME(3) NULL,
  repetido_en DATETIME(3) NULL,
  cerrada_en DATETIME(3) NULL,
  motivo_cierre VARCHAR(30) COLLATE utf8mb4_bin NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_sesion_portal_resumen UNIQUE (resumen),
  INDEX ix_core_sesion_portal_usuario_id_cerrada_en (usuario_id, cerrada_en),
  CONSTRAINT fk_core_sesion_portal_usuario_id FOREIGN KEY (usuario_id) REFERENCES core_acceso_portal (usuario_id),
  CONSTRAINT ck_core_sesion_portal_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Intentos de acceso, aceptados o rechazados (§8.6): solo inserción, como core_bitacora. Base de los límites por cuenta y por origen (§8.4).
-- «cuenta» es el resumen SHA-256 del correo normalizado, exista o no: así el límite no distingue si la cuenta existe.
CREATE TABLE core_intento_de_acceso (
  id BINARY(16) NOT NULL,
  cuenta BINARY(32) NOT NULL,
  usuario_id BINARY(16) NULL,
  origen VARCHAR(45) COLLATE utf8mb4_bin NOT NULL,
  navegador VARCHAR(200) NULL,
  resultado VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  INDEX ix_core_intento_de_acceso_cuenta_creado_en (cuenta, creado_en),
  INDEX ix_core_intento_de_acceso_origen_creado_en (origen, creado_en),
  INDEX ix_core_intento_de_acceso_usuario_id_creado_en (usuario_id, creado_en),
  CONSTRAINT ck_core_intento_de_acceso_resultado CHECK (CHAR_LENGTH(resultado) > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

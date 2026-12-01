-- core/0003: permisos, permisos de un rol y roles semilla (SPEC-CORE-001, pasos 4 y 6; IT-011).
-- Mismas convenciones que core/0001 y core/0002: identificador BINARY(16) con UUID version 7, fechas DATETIME(3) en hora
-- universal, sin borrado fisico de documentos (BR-CORE-005), dispositivo_id sin llave foranea, llave foranea con su indice.
--
-- core_permiso es dato de referencia de la plataforma (estrategia-migraciones 3): las operaciones que los modulos declaran.
-- Sus identificadores son fijos para que todas las sucursales y la base central compartan los mismos (V1, sincronizacion).
-- core_rol_permiso dice que concede cada rol; limite nulo significa sin limite.

CREATE TABLE core_permiso (
  id BINARY(16) NOT NULL,
  -- Codigo modulo.recurso.operacion, comparado en binario.
  codigo VARCHAR(100) COLLATE utf8mb4_bin NOT NULL,
  modulo VARCHAR(10) NOT NULL,
  descripcion VARCHAR(200) NOT NULL,
  -- Si el permiso admite un limite numerico en el rol (por ejemplo un porcentaje maximo). Ninguno de CORE lo admite.
  admite_limite TINYINT(1) NOT NULL DEFAULT 0,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_permiso_codigo UNIQUE (codigo),
  INDEX ix_core_permiso_creado_por (creado_por),
  INDEX ix_core_permiso_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_permiso_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_permiso_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_permiso_codigo CHECK (CHAR_LENGTH(TRIM(codigo)) > 0 AND codigo LIKE CONCAT(modulo, '.%')),
  CONSTRAINT ck_core_permiso_descripcion CHECK (CHAR_LENGTH(TRIM(descripcion)) > 0),
  CONSTRAINT ck_core_permiso_admite_limite CHECK (admite_limite IN (0, 1)),
  CONSTRAINT ck_core_permiso_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE core_rol_permiso (
  id BINARY(16) NOT NULL,
  rol_id BINARY(16) NOT NULL,
  permiso_id BINARY(16) NOT NULL,
  -- Limite numerico opcional del permiso en este rol. Nulo: sin limite.
  limite DECIMAL(14,4) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_rol_permiso_rol_id_permiso_id UNIQUE (rol_id, permiso_id),
  INDEX ix_core_rol_permiso_permiso_id (permiso_id),
  INDEX ix_core_rol_permiso_creado_por (creado_por),
  INDEX ix_core_rol_permiso_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_rol_permiso_rol_id FOREIGN KEY (rol_id) REFERENCES core_rol (id),
  CONSTRAINT fk_core_rol_permiso_permiso_id FOREIGN KEY (permiso_id) REFERENCES core_permiso (id),
  CONSTRAINT fk_core_rol_permiso_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_rol_permiso_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_rol_permiso_limite CHECK (limite IS NULL OR limite >= 0),
  CONSTRAINT ck_core_rol_permiso_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Un rol semilla es una plantilla de la plataforma y no pertenece a ninguna empresa: se copia para crear un rol de empresa
-- y el original no se edita (SPEC-CORE-001 7). Por eso empresa_id admite nulo y la base exige que sea nulo si y solo si el
-- rol es semilla. Hasta hoy ningun rol era semilla (core/0002 no tenia roles semilla), asi que el UPDATE solo protege una base
-- manipulada a mano antes de agregar la restriccion.
ALTER TABLE core_rol MODIFY empresa_id BINARY(16) NULL;
UPDATE core_rol SET es_semilla = 0 WHERE es_semilla = 1 AND empresa_id IS NOT NULL;
ALTER TABLE core_rol
  ADD CONSTRAINT ck_core_rol_semilla_sin_empresa CHECK ((es_semilla = 1) = (empresa_id IS NULL));

-- Permisos de CORE (SPEC-CORE-001 5, permisos.md 3.1). Los de los demas modulos los trae la migracion de cada modulo.
INSERT INTO core_permiso (id, codigo, modulo, descripcion, admite_limite, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000030001'), 'core.sucursal.administrar', 'core', 'Administrar empresas y sucursales', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000030002'), 'core.usuario.administrar', 'core', 'Administrar usuarios y sus asignaciones de rol', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000030003'), 'core.rol.administrar', 'core', 'Administrar roles y sus permisos', 0, UTC_TIMESTAMP(3));

-- Rol semilla Administrador de empresa (permisos.md 2: ACT-02). Los demas roles semilla dependen de permisos de otros modulos
-- y llegan con ellos.
INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), NULL, 'Administrador de empresa', 1, UTC_TIMESTAMP(3));

INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000050001'), UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), UUID_TO_BIN('00000000-0000-7000-8000-000000030001'), NULL, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000050002'), UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), UUID_TO_BIN('00000000-0000-7000-8000-000000030002'), NULL, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000050003'), UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), UUID_TO_BIN('00000000-0000-7000-8000-000000030003'), NULL, UTC_TIMESTAMP(3));

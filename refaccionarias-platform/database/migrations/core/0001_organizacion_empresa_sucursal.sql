-- core/0001: organizacion, empresa y sucursal (SPEC-CORE-001, paso 2; IT-004).
-- Convenciones: modelo-fisico.md. Identificador global BINARY(16) con UUID version 7 (ADR-004, ADR-014 D3); fechas en DATETIME(3)
-- en hora universal; sin borrado fisico (BR-CORE-005): lo que deja de usarse se desactiva o se suspende.
-- creado_por y actualizado_por reciben su llave foranea a core_usuario en la iteracion que crea esa tabla (IT-005).
-- dispositivo_id nunca tiene llave foranea: la tabla de dispositivos no es de CORE.

CREATE TABLE core_organizacion (
  id BINARY(16) NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  activo TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_organizacion_nombre UNIQUE (nombre),
  CONSTRAINT ck_core_organizacion_activo CHECK (activo IN (0, 1)),
  CONSTRAINT ck_core_organizacion_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_core_organizacion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE core_empresa (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  razon_social VARCHAR(200) NOT NULL,
  -- Se guarda sin espacios y en mayusculas; su formato lo valida quien conoce el pais (no el nucleo). Comparacion binaria.
  identificador_fiscal VARCHAR(50) COLLATE utf8mb4_bin NOT NULL,
  -- Codigo ISO 4217 de tres letras; sin llave foranea hasta que exista el catalogo de monedas (SPEC-CORE-002).
  moneda CHAR(3) COLLATE utf8mb4_bin NOT NULL,
  -- Identificador de zona horaria IANA, por ejemplo America/Mexico_City.
  zona_horaria VARCHAR(64) NOT NULL,
  precios_con_impuesto TINYINT(1) NOT NULL,
  activo TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_empresa_organizacion_id_identificador_fiscal UNIQUE (organizacion_id, identificador_fiscal),
  CONSTRAINT fk_core_empresa_organizacion_id FOREIGN KEY (organizacion_id) REFERENCES core_organizacion (id),
  CONSTRAINT ck_core_empresa_razon_social CHECK (CHAR_LENGTH(TRIM(razon_social)) > 0),
  CONSTRAINT ck_core_empresa_identificador_fiscal CHECK (CHAR_LENGTH(identificador_fiscal) > 0),
  CONSTRAINT ck_core_empresa_moneda CHECK (moneda REGEXP '^[A-Z]{3}$'),
  CONSTRAINT ck_core_empresa_zona_horaria CHECK (CHAR_LENGTH(TRIM(zona_horaria)) > 0),
  CONSTRAINT ck_core_empresa_precios_con_impuesto CHECK (precios_con_impuesto IN (0, 1)),
  CONSTRAINT ck_core_empresa_activo CHECK (activo IN (0, 1)),
  CONSTRAINT ck_core_empresa_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE core_sucursal (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  codigo VARCHAR(50) NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  -- activa, suspendida o baja. La baja aun no tiene operacion: el negocio no ha definido si es definitiva (IT-004, P5).
  estado VARCHAR(20) NOT NULL DEFAULT 'activa',
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_sucursal_empresa_id_codigo UNIQUE (empresa_id, codigo),
  CONSTRAINT fk_core_sucursal_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_core_sucursal_codigo CHECK (CHAR_LENGTH(TRIM(codigo)) > 0),
  CONSTRAINT ck_core_sucursal_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_core_sucursal_estado CHECK (estado IN ('activa', 'suspendida', 'baja')),
  CONSTRAINT ck_core_sucursal_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

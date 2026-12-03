-- fis/0001: configuracion fiscal (SPEC-FIS-001 §6.1 puntos 5, 14 y 15, IT-064; DEC-167 y DEC-168).
-- Solo lo que la configuracion necesita: emisor, sucursal fiscal, certificado de sello con su llave cifrada, credenciales del proveedor, receptor, claves por concepto y
-- por categoria, correspondencias de unidades, impuestos y formas de pago, y las versiones de los catalogos del SAT con sus valores. Los comprobantes, la cola y la bitacora
-- fiscal llegan en la iteracion que los usa. Mismas convenciones de modelo-fisico.md: InnoDB, utf8mb4_0900_ai_ci, fechas DATETIME(3) en hora universal, identificadores
-- BINARY(16) generados por el servidor, sin disparadores ni borrado en cascada. Ninguna tabla admite borrar. Claves del SAT: VARCHAR(20) COLLATE utf8mb4_bin.
-- Ninguna clave, tasa ni correspondencia se siembra aqui: lo que espera al contador nace vacio (el catalogo lo carga la herramienta de carga del SAT).

CREATE TABLE fis_emisor (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  rfc VARCHAR(13) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(300) NOT NULL,
  regimen_fiscal VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  ambiente VARCHAR(12) NOT NULL,
  proveedor VARCHAR(40) NULL,
  cola_detenida TINYINT(1) NOT NULL DEFAULT 0,
  cola_motivo VARCHAR(300) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_emisor_empresa_id UNIQUE (empresa_id),
  CONSTRAINT fk_fis_emisor_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_fis_emisor_ambiente CHECK (ambiente IN ('simulado', 'pruebas', 'produccion')),
  CONSTRAINT ck_fis_emisor_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE fis_sucursal (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  codigo_postal CHAR(5) COLLATE utf8mb4_bin NOT NULL,
  zona_horaria VARCHAR(64) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_sucursal_sucursal_id UNIQUE (sucursal_id),
  INDEX ix_fis_sucursal_empresa_id (empresa_id),
  CONSTRAINT fk_fis_sucursal_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fis_sucursal_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_fis_sucursal_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- La llave privada nunca va en claro: llave_cifrada es AES-256-GCM con nonce de 12 bytes al azar por cifrado y, como dato autenticado, empresa, numero y tipo de secreto
-- (punto 14). Al retirar el certificado, la llave, el nonce y la etiqueta pasan a nulo; el certificado publico se conserva.
CREATE TABLE fis_certificado (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  numero CHAR(20) COLLATE utf8mb4_bin NOT NULL,
  rfc VARCHAR(13) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(300) NOT NULL,
  vigente_desde DATETIME(3) NOT NULL,
  vigente_hasta DATETIME(3) NOT NULL,
  certificado BLOB NOT NULL,
  llave_cifrada BLOB NULL,
  nonce BINARY(12) NULL,
  etiqueta BINARY(16) NULL,
  version_llave INT NOT NULL,
  estado VARCHAR(10) NOT NULL,
  activo_de_empresa BINARY(16) GENERATED ALWAYS AS (IF(estado = 'activo', empresa_id, NULL)) STORED,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_certificado_empresa_numero UNIQUE (empresa_id, numero),
  CONSTRAINT uq_fis_certificado_activo UNIQUE (activo_de_empresa),
  CONSTRAINT fk_fis_certificado_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_fis_certificado_estado CHECK (estado IN ('activo', 'retirado')),
  CONSTRAINT ck_fis_certificado_llave CHECK ((estado = 'activo') = (llave_cifrada IS NOT NULL AND nonce IS NOT NULL AND etiqueta IS NOT NULL)),
  CONSTRAINT ck_fis_certificado_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Credenciales del proveedor de timbrado: se guardan igual que la llave. Su ruta llega con el adaptador del proveedor.
CREATE TABLE fis_credencial (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  proveedor VARCHAR(40) NOT NULL,
  ambiente VARCHAR(12) NOT NULL,
  contenido_cifrado BLOB NOT NULL,
  nonce BINARY(12) NOT NULL,
  etiqueta BINARY(16) NOT NULL,
  version_llave INT NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_credencial_empresa_proveedor_ambiente UNIQUE (empresa_id, proveedor, ambiente),
  CONSTRAINT fk_fis_credencial_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_fis_credencial_ambiente CHECK (ambiente IN ('simulado', 'pruebas', 'produccion')),
  CONSTRAINT ck_fis_credencial_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE fis_receptor (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  tercero_id BINARY(16) NOT NULL,
  rfc VARCHAR(13) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(300) NOT NULL,
  regimen_fiscal VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  codigo_postal CHAR(5) COLLATE utf8mb4_bin NOT NULL,
  uso_habitual VARCHAR(20) COLLATE utf8mb4_bin NULL,
  correo VARCHAR(200) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_receptor_empresa_tercero UNIQUE (empresa_id, tercero_id),
  INDEX ix_fis_receptor_rfc (empresa_id, rfc),
  INDEX ix_fis_receptor_tercero_id (tercero_id),
  CONSTRAINT fk_fis_receptor_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fis_receptor_tercero_id FOREIGN KEY (tercero_id) REFERENCES ter_tercero (id),
  CONSTRAINT ck_fis_receptor_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE fis_clave_concepto (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  alcance VARCHAR(10) NOT NULL,
  concepto_id BINARY(16) NULL,
  categoria_id BINARY(16) NULL,
  clave_producto VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  clave_unidad VARCHAR(20) COLLATE utf8mb4_bin NULL,
  objeto_impuesto VARCHAR(20) COLLATE utf8mb4_bin NULL,
  validada_por BINARY(16) NULL,
  validada_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_clave_concepto_empresa_concepto UNIQUE (empresa_id, concepto_id),
  CONSTRAINT uq_fis_clave_concepto_empresa_categoria UNIQUE (empresa_id, categoria_id),
  INDEX ix_fis_clave_concepto_concepto_id (concepto_id),
  INDEX ix_fis_clave_concepto_categoria_id (categoria_id),
  INDEX ix_fis_clave_concepto_validada_por (validada_por),
  CONSTRAINT fk_fis_clave_concepto_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fis_clave_concepto_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT fk_fis_clave_concepto_categoria_id FOREIGN KEY (categoria_id) REFERENCES cat_categoria (id),
  CONSTRAINT fk_fis_clave_concepto_validada_por FOREIGN KEY (validada_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_fis_clave_concepto_alcance CHECK (
    (alcance = 'concepto' AND concepto_id IS NOT NULL AND categoria_id IS NULL) OR (alcance = 'categoria' AND categoria_id IS NOT NULL AND concepto_id IS NULL)),
  CONSTRAINT ck_fis_clave_concepto_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE fis_unidad (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  unidad_clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  clave_unidad VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_unidad_empresa_unidad UNIQUE (empresa_id, unidad_clave),
  CONSTRAINT fk_fis_unidad_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_fis_unidad_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE fis_impuesto (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  impuesto_clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  tasa DECIMAL(7,4) NOT NULL,
  impuesto_sat VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  tipo_factor VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  tasa_o_cuota DECIMAL(8,6) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_impuesto_empresa_clave_tasa UNIQUE (empresa_id, impuesto_clave, tasa),
  CONSTRAINT fk_fis_impuesto_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_fis_impuesto_exento CHECK (tipo_factor <> 'Exento' OR tasa_o_cuota IS NULL),
  CONSTRAINT ck_fis_impuesto_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE fis_forma_pago (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  origen VARCHAR(20) NOT NULL,
  forma_clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL DEFAULT '',
  clave_sat VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_forma_pago_empresa_origen_forma UNIQUE (empresa_id, origen, forma_clave),
  CONSTRAINT fk_fis_forma_pago_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_fis_forma_pago_origen CHECK (origen IN ('forma', 'saldoFavor', 'anticipo')),
  CONSTRAINT ck_fis_forma_pago_forma CHECK ((origen = 'forma') = (forma_clave <> '')),
  CONSTRAINT ck_fis_forma_pago_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Los catalogos del SAT son del producto, no de una empresa: sin empresa_id. Una sola version vigente; el mismo archivo (sha256 del original) no se carga dos veces.
CREATE TABLE fis_catalogo_version (
  id BINARY(16) NOT NULL,
  nombre_archivo VARCHAR(200) NOT NULL,
  sha256 BINARY(32) NOT NULL,
  publicado_en DATE NOT NULL,
  cargado_en DATETIME(3) NULL,
  estado VARCHAR(12) NOT NULL,
  filas INT NOT NULL DEFAULT 0,
  vigente_unica TINYINT GENERATED ALWAYS AS (IF(estado = 'vigente', 1, NULL)) STORED,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_catalogo_version_sha256 UNIQUE (sha256),
  CONSTRAINT uq_fis_catalogo_version_vigente UNIQUE (vigente_unica),
  CONSTRAINT ck_fis_catalogo_version_estado CHECK (estado IN ('cargando', 'vigente', 'reemplazada', 'fallida')),
  CONSTRAINT ck_fis_catalogo_version_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE fis_catalogo_valor (
  id BINARY(16) NOT NULL,
  version_id BINARY(16) NOT NULL,
  catalogo VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  descripcion VARCHAR(500) NOT NULL,
  vigente_desde DATE NULL,
  vigente_hasta DATE NULL,
  atributos JSON NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_fis_catalogo_valor_clave UNIQUE (version_id, catalogo, clave),
  INDEX ix_fis_catalogo_valor_version_id (version_id),
  FULLTEXT INDEX ft_fis_catalogo_valor_descripcion (descripcion),
  CONSTRAINT fk_fis_catalogo_valor_version_id FOREIGN KEY (version_id) REFERENCES fis_catalogo_version (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Parametro de la configuracion (punto 5): dias antes del vencimiento del certificado en que se avisa. Es tecnico, no fiscal.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f20001'), 'fis.certificado_alerta_dias', 'fis', 'Dias antes del vencimiento del certificado de sello en que se avisa.', 'entero', NULL, 1, 365, 'empresa', '60', UTC_TIMESTAMP(3));

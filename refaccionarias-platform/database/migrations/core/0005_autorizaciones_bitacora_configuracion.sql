-- core/0005: autorizaciones, bitacora, idempotencia, parametros, catalogos generales, series de folios, modulos, archivos y
-- ejecucion de tareas (SPEC-CORE-002, IT-021). Mismas convenciones que core/0001 a core/0004: identificador BINARY(16) con UUID
-- version 7, fechas DATETIME(3) en hora universal, llave foranea con su indice, sin borrado fisico de registros de negocio.
-- Solo crea tablas nuevas: no cambia ni borra nada de lo anterior, de modo que corre igual sobre una base vacia y sobre la
-- version anterior con datos. core_aviso es de E2 y no se crea aqui.
-- Los valores iniciales marcados "(valor de prueba)" no son datos del negocio: el cliente los reemplaza antes de liberar.

-- Bitacora: solo insercion (BR-CORE-012). No tiene version ni columnas de cambio. Sin llaves foraneas a proposito: un registro de
-- auditoria nunca debe fallar ni bloquear una operacion porque lo que referencia cambie o falte. valores_*: objetos JSON con solo
-- los campos que cambiaron, sin contrasenas ni secretos.
CREATE TABLE core_bitacora (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NULL,
  sucursal_id BINARY(16) NULL,
  usuario_id BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  entidad VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  entidad_id BINARY(16) NOT NULL,
  accion VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  valores_anteriores JSON NULL,
  valores_nuevos JSON NULL,
  autorizacion_id BINARY(16) NULL,
  correlacion VARCHAR(64) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  INDEX ix_core_bitacora_entidad_entidad_id_creado_en (entidad, entidad_id, creado_en),
  INDEX ix_core_bitacora_empresa_id_creado_en (empresa_id, creado_en),
  INDEX ix_core_bitacora_usuario_id_creado_en (usuario_id, creado_en),
  CONSTRAINT ck_core_bitacora_entidad CHECK (CHAR_LENGTH(entidad) > 0),
  CONSTRAINT ck_core_bitacora_accion CHECK (CHAR_LENGTH(accion) > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Clave de idempotencia y la primera respuesta definitiva (2xx o 4xx distinto de 428) guardada bajo ella. Vale por usuario y
-- ruta (metodo y ruta) durante 24 horas (vence_en). Sin llaves foraneas: se purga por antiguedad.
CREATE TABLE core_idempotencia (
  id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NOT NULL,
  ruta VARCHAR(255) COLLATE utf8mb4_bin NOT NULL,
  clave VARCHAR(64) COLLATE utf8mb4_bin NOT NULL,
  resumen_cuerpo BINARY(32) NOT NULL,
  estado_http INT NULL,
  tipo_contenido VARCHAR(100) NULL,
  respuesta MEDIUMBLOB NULL,
  creado_en DATETIME(3) NOT NULL,
  vence_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_idempotencia_usuario_id_ruta_clave UNIQUE (usuario_id, ruta, clave),
  INDEX ix_core_idempotencia_vence_en (vence_en)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Solicitud de autorizacion de una excepcion (BR-CORE-004, BR-CORE-011). unidad: porcentaje, importe o cantidad. motivo puede
-- estar vacio al solicitar y se llena al resolver (precision 2). nota_resolucion: el motivo de quien resuelve si el de la solicitud
-- ya existia. usada_en: cuando la operacion original la consumio (una sola vez).
CREATE TABLE core_autorizacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  accion VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  documento_tipo VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  documento_id BINARY(16) NOT NULL,
  valor_solicitado DECIMAL(18,4) NULL,
  unidad VARCHAR(12) NOT NULL,
  motivo VARCHAR(300) NULL,
  nota_resolucion VARCHAR(300) NULL,
  solicitante_id BINARY(16) NOT NULL,
  autorizador_id BINARY(16) NULL,
  estado VARCHAR(12) NOT NULL DEFAULT 'pendiente',
  solicitada_en DATETIME(3) NOT NULL,
  resuelta_en DATETIME(3) NULL,
  vence_en DATETIME(3) NOT NULL,
  usada_en DATETIME(3) NULL,
  autoautorizada TINYINT(1) NOT NULL DEFAULT 0,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_core_autorizacion_empresa_id_estado_solicitada_en (empresa_id, estado, solicitada_en),
  INDEX ix_core_autorizacion_sucursal_id (sucursal_id),
  INDEX ix_core_autorizacion_solicitante_id (solicitante_id),
  INDEX ix_core_autorizacion_autorizador_id (autorizador_id),
  INDEX ix_core_autorizacion_creado_por (creado_por),
  INDEX ix_core_autorizacion_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_autorizacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_autorizacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_core_autorizacion_solicitante_id FOREIGN KEY (solicitante_id) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_autorizacion_autorizador_id FOREIGN KEY (autorizador_id) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_autorizacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_autorizacion_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_autorizacion_estado CHECK (estado IN ('pendiente', 'aprobada', 'rechazada', 'vencida', 'usada')),
  CONSTRAINT ck_core_autorizacion_unidad CHECK (unidad IN ('porcentaje', 'importe', 'cantidad')),
  CONSTRAINT ck_core_autorizacion_autoautorizada CHECK (autoautorizada IN (0, 1)),
  CONSTRAINT ck_core_autorizacion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Definicion de un parametro que un modulo declara (BR-CORE-013). niveles_permitidos: lista separada por comas de
-- organizacion, empresa y sucursal. tipo: entero, decimal, logico, texto o lista (opciones: arreglo JSON de textos).
-- Dato de referencia de la plataforma: no se edita desde la API.
CREATE TABLE core_parametro_definicion (
  id BINARY(16) NOT NULL,
  codigo VARCHAR(100) COLLATE utf8mb4_bin NOT NULL,
  modulo VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  descripcion VARCHAR(300) NOT NULL,
  tipo VARCHAR(10) NOT NULL,
  opciones JSON NULL,
  minimo DECIMAL(18,4) NULL,
  maximo DECIMAL(18,4) NULL,
  niveles_permitidos VARCHAR(40) NOT NULL,
  valor_por_omision VARCHAR(400) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_parametro_definicion_codigo UNIQUE (codigo),
  CONSTRAINT ck_core_parametro_definicion_tipo CHECK (tipo IN ('entero', 'decimal', 'logico', 'texto', 'lista')),
  CONSTRAINT ck_core_parametro_definicion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Valor de un parametro en un nivel. nivel_id es la organizacion, la empresa o la sucursal segun el nivel (sin llave foranea:
-- apunta a una de tres tablas; la aplicacion lo toma de la sesion). Quitar la excepcion de un nivel borra su fila: es
-- configuracion, no una operacion confirmada (BR-CORE-005); el cambio queda en la bitacora.
CREATE TABLE core_parametro_valor (
  id BINARY(16) NOT NULL,
  parametro_id BINARY(16) NOT NULL,
  nivel VARCHAR(12) NOT NULL,
  nivel_id BINARY(16) NOT NULL,
  valor VARCHAR(400) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_parametro_valor_parametro_id_nivel_nivel_id UNIQUE (parametro_id, nivel, nivel_id),
  INDEX ix_core_parametro_valor_nivel_id (nivel_id),
  INDEX ix_core_parametro_valor_creado_por (creado_por),
  INDEX ix_core_parametro_valor_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_parametro_valor_parametro_id FOREIGN KEY (parametro_id) REFERENCES core_parametro_definicion (id),
  CONSTRAINT fk_core_parametro_valor_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_parametro_valor_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_parametro_valor_nivel CHECK (nivel IN ('organizacion', 'empresa', 'sucursal')),
  CONSTRAINT ck_core_parametro_valor_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Catalogos generales. empresa_id nulo: dato de la plataforma, que ve toda empresa y que la API no edita. Con empresa: es de esa
-- empresa. La clave es unica dentro de la empresa y la aplicacion tambien la compara con las de la plataforma. Nunca se borran: se
-- desactivan.
CREATE TABLE core_moneda (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  descripcion VARCHAR(200) NOT NULL,
  activo TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_moneda_empresa_id_clave UNIQUE (empresa_id, clave),
  INDEX ix_core_moneda_clave (clave),
  INDEX ix_core_moneda_creado_por (creado_por),
  INDEX ix_core_moneda_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_moneda_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_moneda_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_moneda_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_moneda_clave CHECK (CHAR_LENGTH(TRIM(clave)) > 0),
  CONSTRAINT ck_core_moneda_descripcion CHECK (CHAR_LENGTH(TRIM(descripcion)) > 0),
  CONSTRAINT ck_core_moneda_activo CHECK (activo IN (0, 1)),
  CONSTRAINT ck_core_moneda_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE core_forma_pago (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  descripcion VARCHAR(200) NOT NULL,
  activo TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_forma_pago_empresa_id_clave UNIQUE (empresa_id, clave),
  INDEX ix_core_forma_pago_clave (clave),
  INDEX ix_core_forma_pago_creado_por (creado_por),
  INDEX ix_core_forma_pago_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_forma_pago_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_forma_pago_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_forma_pago_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_forma_pago_clave CHECK (CHAR_LENGTH(TRIM(clave)) > 0),
  CONSTRAINT ck_core_forma_pago_descripcion CHECK (CHAR_LENGTH(TRIM(descripcion)) > 0),
  CONSTRAINT ck_core_forma_pago_activo CHECK (activo IN (0, 1)),
  CONSTRAINT ck_core_forma_pago_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- tipo: texto libre hasta que se enumere con los datos del negocio (precision 5).
CREATE TABLE core_motivo (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  descripcion VARCHAR(200) NOT NULL,
  tipo VARCHAR(40) NOT NULL,
  activo TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_motivo_empresa_id_clave UNIQUE (empresa_id, clave),
  INDEX ix_core_motivo_clave (clave),
  INDEX ix_core_motivo_creado_por (creado_por),
  INDEX ix_core_motivo_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_motivo_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_motivo_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_motivo_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_motivo_clave CHECK (CHAR_LENGTH(TRIM(clave)) > 0),
  CONSTRAINT ck_core_motivo_descripcion CHECK (CHAR_LENGTH(TRIM(descripcion)) > 0),
  CONSTRAINT ck_core_motivo_tipo CHECK (CHAR_LENGTH(TRIM(tipo)) > 0),
  CONSTRAINT ck_core_motivo_activo CHECK (activo IN (0, 1)),
  CONSTRAINT ck_core_motivo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- nivel: texto libre hasta que se enumere con los datos del negocio (precision 5). padre_id: otra division de la misma tabla.
CREATE TABLE core_division_territorial (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  descripcion VARCHAR(200) NOT NULL,
  nivel VARCHAR(40) NOT NULL,
  padre_id BINARY(16) NULL,
  activo TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_division_territorial_empresa_id_clave UNIQUE (empresa_id, clave),
  INDEX ix_core_division_territorial_clave (clave),
  INDEX ix_core_division_territorial_padre_id (padre_id),
  INDEX ix_core_division_territorial_creado_por (creado_por),
  INDEX ix_core_division_territorial_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_division_territorial_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_division_territorial_padre_id FOREIGN KEY (padre_id) REFERENCES core_division_territorial (id),
  CONSTRAINT fk_core_division_territorial_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_division_territorial_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_division_territorial_clave CHECK (CHAR_LENGTH(TRIM(clave)) > 0),
  CONSTRAINT ck_core_division_territorial_descripcion CHECK (CHAR_LENGTH(TRIM(descripcion)) > 0),
  CONSTRAINT ck_core_division_territorial_nivel CHECK (CHAR_LENGTH(TRIM(nivel)) > 0),
  CONSTRAINT ck_core_division_territorial_activo CHECK (activo IN (0, 1)),
  CONSTRAINT ck_core_division_territorial_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Serie de folios por sucursal y tipo de documento (BR-CORE-006). siguiente es el proximo numero a asignar. El folio se obtiene
-- bloqueando la fila de la serie dentro de la transaccion del documento; si la transaccion se revierte, el numero no se consume.
CREATE TABLE core_serie_folio (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  tipo_documento VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  prefijo VARCHAR(10) COLLATE utf8mb4_bin NOT NULL DEFAULT '',
  siguiente BIGINT NOT NULL,
  longitud INT NOT NULL,
  activa TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_serie_folio_sucursal_id_tipo_documento UNIQUE (sucursal_id, tipo_documento),
  INDEX ix_core_serie_folio_empresa_id (empresa_id),
  INDEX ix_core_serie_folio_creado_por (creado_por),
  INDEX ix_core_serie_folio_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_serie_folio_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_serie_folio_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_core_serie_folio_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_serie_folio_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_serie_folio_tipo_documento CHECK (CHAR_LENGTH(TRIM(tipo_documento)) > 0),
  CONSTRAINT ck_core_serie_folio_siguiente CHECK (siguiente >= 1),
  CONSTRAINT ck_core_serie_folio_longitud CHECK (longitud BETWEEN 1 AND 18),
  CONSTRAINT ck_core_serie_folio_activa CHECK (activa IN (0, 1)),
  CONSTRAINT ck_core_serie_folio_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Modulos que el producto contiene y sus dependencias obligatorias (arquitectura-modular §3; BR-CORE-008). requiere: codigos
-- separados por comas. obligatorio: CORE y SYN no se deshabilitan. Dato de referencia de la plataforma.
CREATE TABLE core_modulo (
  id BINARY(16) NOT NULL,
  codigo VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(100) NOT NULL,
  requiere VARCHAR(100) COLLATE utf8mb4_bin NOT NULL DEFAULT '',
  obligatorio TINYINT(1) NOT NULL DEFAULT 0,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_modulo_codigo UNIQUE (codigo),
  CONSTRAINT ck_core_modulo_obligatorio CHECK (obligatorio IN (0, 1)),
  CONSTRAINT ck_core_modulo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO core_modulo (id, codigo, nombre, requiere, obligatorio, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10001'), 'core', 'Núcleo', '', 1, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10002'), 'syn', 'Sincronización y dispositivos', 'core', 1, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10003'), 'ter', 'Terceros', 'core', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10004'), 'cat', 'Catálogo comercial', 'core', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10005'), 'inv', 'Inventarios', 'cat', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10006'), 'com', 'Compras', 'ter,inv', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10007'), 'ven', 'Ventas', 'ter,cat', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10008'), 'pos', 'Caja', 'ven', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b10009'), 'fin', 'Finanzas operativas', 'ter', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b1000a'), 'crm', 'CRM', 'ter', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b1000b'), 'rep', 'Reportes', 'core', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b1000c'), 'fis', 'Fiscal México', 'ven', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b1000d'), 'aut', 'Extensión automotriz', 'cat,ter', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000b1000e'), 'tal', 'Taller', 'ter,cat,ven', 0, UTC_TIMESTAMP(3));

-- Estado explicito de un modulo para una empresa. Sin fila, un modulo del producto esta habilitado (el comportamiento de IT-011:
-- el canal deja pasar todo). Habilitar o deshabilitar escribe o cambia la fila. Cambiar el estado nunca borra datos (BR-CORE-008).
CREATE TABLE core_modulo_habilitado (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  modulo VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  habilitado TINYINT(1) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_modulo_habilitado_empresa_id_modulo UNIQUE (empresa_id, modulo),
  INDEX ix_core_modulo_habilitado_modulo (modulo),
  INDEX ix_core_modulo_habilitado_creado_por (creado_por),
  INDEX ix_core_modulo_habilitado_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_modulo_habilitado_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_modulo_habilitado_modulo FOREIGN KEY (modulo) REFERENCES core_modulo (codigo),
  CONSTRAINT fk_core_modulo_habilitado_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_modulo_habilitado_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_modulo_habilitado_habilitado CHECK (habilitado IN (0, 1)),
  CONSTRAINT ck_core_modulo_habilitado_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Metadatos de un archivo guardado. El contenido vive en disco con el identificador como nombre, y nunca se sobrescribe
-- (CP-CORE-55): cada carga es un archivo nuevo. resumen: SHA-256 del contenido.
CREATE TABLE core_archivo (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  nombre VARCHAR(255) NOT NULL,
  tipo VARCHAR(100) COLLATE utf8mb4_bin NOT NULL,
  tamano BIGINT NOT NULL,
  resumen BINARY(32) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_core_archivo_empresa_id (empresa_id),
  INDEX ix_core_archivo_sucursal_id (sucursal_id),
  INDEX ix_core_archivo_creado_por (creado_por),
  INDEX ix_core_archivo_actualizado_por (actualizado_por),
  CONSTRAINT fk_core_archivo_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_archivo_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_core_archivo_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_core_archivo_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_archivo_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_core_archivo_tamano CHECK (tamano >= 0),
  CONSTRAINT ck_core_archivo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Relacion generica del archivo con una entidad (tipo e identificador; se valida en la aplicacion).
CREATE TABLE core_archivo_vinculo (
  id BINARY(16) NOT NULL,
  archivo_id BINARY(16) NOT NULL,
  entidad VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  entidad_id BINARY(16) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  INDEX ix_core_archivo_vinculo_archivo_id (archivo_id),
  INDEX ix_core_archivo_vinculo_entidad_entidad_id (entidad, entidad_id),
  INDEX ix_core_archivo_vinculo_creado_por (creado_por),
  CONSTRAINT fk_core_archivo_vinculo_archivo_id FOREIGN KEY (archivo_id) REFERENCES core_archivo (id),
  CONSTRAINT fk_core_archivo_vinculo_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Resultado de cada ejecucion de una tarea programada (SPEC-CORE-002 §8). Solo insercion. Sin llaves foraneas: lo escriben tambien
-- el guion de respaldo y procesos sin sesion.
CREATE TABLE core_tarea_ejecucion (
  id BINARY(16) NOT NULL,
  tarea VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  inicio_en DATETIME(3) NOT NULL,
  fin_en DATETIME(3) NOT NULL,
  resultado VARCHAR(10) NOT NULL,
  detalle VARCHAR(500) NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  INDEX ix_core_tarea_ejecucion_tarea_fin_en (tarea, fin_en),
  CONSTRAINT ck_core_tarea_ejecucion_resultado CHECK (resultado IN ('correcto', 'fallido'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Parametros iniciales de CORE (valores de prueba hasta que el negocio los fije; SPEC-CORE-002 §12).
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10001'), 'core.autorizacion.autoautorizacion_permitida', 'core',
   'Permite que quien solicita una excepcion la autorice el mismo (BR-CORE-011). Apagado por omision.', 'logico', NULL, NULL, NULL, 'empresa', 'false', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10002'), 'core.autorizacion.vigencia_minutos', 'core',
   'Minutos que vive una solicitud de autorizacion antes de vencer (valor de prueba).', 'entero', NULL, 1, 1440, 'organizacion,empresa,sucursal', '30', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10003'), 'core.archivo.tamano_maximo_mb', 'core',
   'Tamano maximo de un archivo cargado, en megabytes (valor de prueba).', 'entero', NULL, 1, 100, 'organizacion,empresa,sucursal', '10', UTC_TIMESTAMP(3));

-- Catalogos iniciales de la plataforma. Monedas y formas de pago: valores de prueba, no datos del negocio.
INSERT INTO core_moneda (id, empresa_id, clave, descripcion, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000d10001'), NULL, 'MXN', 'Peso mexicano (valor de prueba)', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000d10002'), NULL, 'USD', 'Dólar estadounidense (valor de prueba)', UTC_TIMESTAMP(3));

INSERT INTO core_forma_pago (id, empresa_id, clave, descripcion, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000d20001'), NULL, 'efectivo', 'Efectivo (valor de prueba)', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000d20002'), NULL, 'tarjeta', 'Tarjeta (valor de prueba)', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000d20003'), NULL, 'transferencia', 'Transferencia (valor de prueba)', UTC_TIMESTAMP(3));

-- Permisos nuevos de CORE (SPEC-CORE-002 §5.1), con el rol semilla Administrador de empresa. Los mismos codigos que declara el modulo
-- (DeclaracionCore); el registro de permisos del arranque reconoce los que ya existen y no los duplica.
INSERT INTO core_permiso (id, codigo, modulo, descripcion, admite_limite, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000030004'), 'core.bitacora.consultar', 'core', 'Consultar la bitácora', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000030005'), 'core.parametro.editar', 'core', 'Editar parámetros y catálogos generales', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000030006'), 'core.folio.administrar', 'core', 'Administrar series de folios', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000030007'), 'core.modulo.habilitar', 'core', 'Habilitar y deshabilitar módulos', 0, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000030008'), 'core.respaldo.consultar', 'core', 'Consultar el estado del respaldo', 0, UTC_TIMESTAMP(3));

INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000050004'), UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), UUID_TO_BIN('00000000-0000-7000-8000-000000030004'), NULL, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000050005'), UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), UUID_TO_BIN('00000000-0000-7000-8000-000000030005'), NULL, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000050006'), UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), UUID_TO_BIN('00000000-0000-7000-8000-000000030006'), NULL, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000050007'), UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), UUID_TO_BIN('00000000-0000-7000-8000-000000030007'), NULL, UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000050008'), UUID_TO_BIN('00000000-0000-7000-8000-000000040001'), UUID_TO_BIN('00000000-0000-7000-8000-000000030008'), NULL, UTC_TIMESTAMP(3));

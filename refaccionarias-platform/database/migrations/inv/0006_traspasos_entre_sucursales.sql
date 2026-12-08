-- SPEC-INV-003 §4 (IT-452, V1D-IN1; D-T03, D-T04, D-T08 de SC-035): traspasos entre sucursales y existencia en red. Esta migracion congela el esquema de toda la ola:
-- las iteraciones siguientes solo agregan codigo. Ninguna migracion integrada se edita; una columna que falte va en otra con numero nuevo.
-- Ninguna tabla de red lleva costo, salvo inv_traspaso_entrante_linea.costo_envio (RP-INV-07: los costos viajan solo en los eventos del traspaso).

-- D-T08: el traspaso entre sucursales no tiene almacen destino (lo elige quien recibe) y el CHECK de inv/0002 se reemplaza.
-- sucursal_destino_id es el otro extremo del documento, nunca el alcance (la sucursal propia sale de la sesion). solicitud_id es opaco: la solicitud vive en la sucursal destino.
ALTER TABLE inv_traspaso DROP CONSTRAINT ck_inv_traspaso_almacenes;

ALTER TABLE inv_traspaso
  MODIFY COLUMN almacen_destino_id BINARY(16) NULL,
  ADD COLUMN sucursal_destino_id BINARY(16) NULL AFTER almacen_destino_id,
  ADD COLUMN solicitud_id BINARY(16) NULL AFTER sucursal_destino_id,
  ADD INDEX ix_inv_traspaso_sucursal_destino_id (sucursal_destino_id),
  ADD CONSTRAINT fk_inv_traspaso_sucursal_destino_id FOREIGN KEY (sucursal_destino_id) REFERENCES core_sucursal (id),
  ADD CONSTRAINT ck_inv_traspaso_destino CHECK (
    (almacen_destino_id IS NOT NULL AND sucursal_destino_id IS NULL AND almacen_origen_id <> almacen_destino_id)
    OR (sucursal_destino_id IS NOT NULL AND almacen_destino_id IS NULL AND sucursal_destino_id <> sucursal_id));

-- Solicitud que hace el destino (BR-SYN-005: cada documento es de la sucursal que lo hizo). traspaso_id es opaco: el traspaso vive en el origen.
CREATE TABLE inv_solicitud_red (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  sucursal_origen_id BINARY(16) NOT NULL,
  almacen_destino_id BINARY(16) NOT NULL,
  estado VARCHAR(20) NOT NULL DEFAULT 'solicitada',
  traspaso_id BINARY(16) NULL,
  motivo VARCHAR(500) NULL,
  rechazo_motivo VARCHAR(200) NULL,
  cancelacion_motivo VARCHAR(200) NULL,
  solicitado_por BINARY(16) NOT NULL,
  solicitado_en DATETIME(3) NOT NULL,
  resuelto_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_solicitud_red_sucursal_id_folio UNIQUE (sucursal_id, folio),
  INDEX ix_inv_solicitud_red_empresa_id (empresa_id),
  INDEX ix_inv_solicitud_red_sucursal_origen_id (sucursal_origen_id),
  INDEX ix_inv_solicitud_red_almacen_destino_id (almacen_destino_id),
  INDEX ix_inv_solicitud_red_sucursal_id_estado_solicitado_en (sucursal_id, estado, solicitado_en),
  INDEX ix_inv_solicitud_red_solicitado_por (solicitado_por),
  INDEX ix_inv_solicitud_red_creado_por (creado_por),
  INDEX ix_inv_solicitud_red_actualizado_por (actualizado_por),
  CONSTRAINT fk_inv_solicitud_red_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_solicitud_red_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_solicitud_red_sucursal_origen_id FOREIGN KEY (sucursal_origen_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_solicitud_red_almacen_destino_id FOREIGN KEY (almacen_destino_id) REFERENCES inv_almacen (id),
  CONSTRAINT fk_inv_solicitud_red_solicitado_por FOREIGN KEY (solicitado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_inv_solicitud_red_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_inv_solicitud_red_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_inv_solicitud_red_estado CHECK (estado IN ('solicitada', 'atendida', 'rechazada', 'cancelada')),
  CONSTRAINT ck_inv_solicitud_red_extremos CHECK (sucursal_origen_id <> sucursal_id),
  CONSTRAINT ck_inv_solicitud_red_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE inv_solicitud_red_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  solicitud_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_solicitud_red_linea_solicitud_id_concepto_id UNIQUE (solicitud_id, concepto_id),
  INDEX ix_inv_solicitud_red_linea_empresa_id (empresa_id),
  INDEX ix_inv_solicitud_red_linea_sucursal_id (sucursal_id),
  INDEX ix_inv_solicitud_red_linea_concepto_id (concepto_id),
  CONSTRAINT fk_inv_solicitud_red_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_solicitud_red_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_solicitud_red_linea_solicitud_id FOREIGN KEY (solicitud_id) REFERENCES inv_solicitud_red (id),
  CONSTRAINT fk_inv_solicitud_red_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT ck_inv_solicitud_red_linea_cantidad CHECK (cantidad > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- D-T03: la solicitud tal como llego al origen, de solo lectura, con su estado reflejado. Su id es el de la solicitud original (global). sucursal_id es la propia (el origen);
-- sucursal_destino_id es quien pidio. El rechazo es un hecho propio del origen (inv.solicitud_red.rechazada). version_origen sirve para ignorar un evento viejo o repetido.
CREATE TABLE inv_solicitud_red_recibida (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  sucursal_destino_id BINARY(16) NOT NULL,
  folio_destino VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  almacen_destino_id BINARY(16) NULL,
  estado VARCHAR(20) NOT NULL DEFAULT 'solicitada',
  traspaso_id BINARY(16) NULL,
  motivo VARCHAR(500) NULL,
  rechazo_motivo VARCHAR(200) NULL,
  solicitada_en DATETIME(3) NOT NULL,
  recibido_en DATETIME(3) NOT NULL,
  version_origen INT NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_solicitud_red_recibida_sucursal_destino_id_folio UNIQUE (sucursal_id, sucursal_destino_id, folio_destino),
  INDEX ix_inv_solicitud_red_recibida_empresa_id (empresa_id),
  INDEX ix_inv_solicitud_red_recibida_sucursal_destino_id (sucursal_destino_id),
  INDEX ix_inv_solicitud_red_recibida_sucursal_id_estado_solicitada_en (sucursal_id, estado, solicitada_en),
  CONSTRAINT fk_inv_solicitud_red_recibida_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_solicitud_red_recibida_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_solicitud_red_recibida_sucursal_destino_id FOREIGN KEY (sucursal_destino_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_inv_solicitud_red_recibida_estado CHECK (estado IN ('solicitada', 'atendida', 'rechazada', 'cancelada')),
  CONSTRAINT ck_inv_solicitud_red_recibida_extremos CHECK (sucursal_destino_id <> sucursal_id),
  CONSTRAINT ck_inv_solicitud_red_recibida_version CHECK (version >= 1 AND version_origen >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE inv_solicitud_red_recibida_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  solicitud_recibida_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_solicitud_red_recibida_linea_solicitud_recibida_id_concepto_id UNIQUE (solicitud_recibida_id, concepto_id),
  INDEX ix_inv_solicitud_red_recibida_linea_empresa_id (empresa_id),
  INDEX ix_inv_solicitud_red_recibida_linea_sucursal_id (sucursal_id),
  INDEX ix_inv_solicitud_red_recibida_linea_concepto_id (concepto_id),
  CONSTRAINT fk_inv_solicitud_red_recibida_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_solicitud_red_recibida_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_solicitud_red_recibida_linea_solicitud_recibida_id FOREIGN KEY (solicitud_recibida_id) REFERENCES inv_solicitud_red_recibida (id),
  CONSTRAINT fk_inv_solicitud_red_recibida_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT ck_inv_solicitud_red_recibida_linea_cantidad CHECK (cantidad > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- El traspaso tal como llego al destino (copia de solo lectura; su id es el del traspaso de origen). sucursal_id es el destino (propia). costo_envio es el costo con que salio
-- del origen: la entrada del destino lo usa (RP-INV-03). solicitud_id es la solicitud propia que atiende (opaca, nula sin solicitud). almacen_destino_id lo trae la solicitud
-- o lo elige la recepcion (D-T06). El transito del destino es derivado de estas filas (enviado - recibido - danado).
CREATE TABLE inv_traspaso_entrante (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  sucursal_origen_id BINARY(16) NOT NULL,
  folio_origen VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  solicitud_id BINARY(16) NULL,
  almacen_destino_id BINARY(16) NULL,
  estado VARCHAR(20) NOT NULL DEFAULT 'enviado',
  motivo VARCHAR(500) NULL,
  enviado_en DATETIME(3) NOT NULL,
  cerrado_en DATETIME(3) NULL,
  ajuste_origen_id BINARY(16) NULL,
  recibido_en DATETIME(3) NOT NULL,
  version_origen INT NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_traspaso_entrante_sucursal_origen_id_folio_origen UNIQUE (sucursal_id, sucursal_origen_id, folio_origen),
  INDEX ix_inv_traspaso_entrante_empresa_id (empresa_id),
  INDEX ix_inv_traspaso_entrante_sucursal_origen_id (sucursal_origen_id),
  INDEX ix_inv_traspaso_entrante_almacen_destino_id (almacen_destino_id),
  INDEX ix_inv_traspaso_entrante_sucursal_id_estado_enviado_en (sucursal_id, estado, enviado_en),
  CONSTRAINT fk_inv_traspaso_entrante_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_traspaso_entrante_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_traspaso_entrante_sucursal_origen_id FOREIGN KEY (sucursal_origen_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_traspaso_entrante_almacen_destino_id FOREIGN KEY (almacen_destino_id) REFERENCES inv_almacen (id),
  CONSTRAINT ck_inv_traspaso_entrante_estado CHECK (estado IN ('enviado', 'recibido_parcial', 'recibido', 'cerrado')),
  CONSTRAINT ck_inv_traspaso_entrante_extremos CHECK (sucursal_origen_id <> sucursal_id),
  CONSTRAINT ck_inv_traspaso_entrante_version CHECK (version >= 1 AND version_origen >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE inv_traspaso_entrante_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  traspaso_entrante_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  cantidad_enviada DECIMAL(14,4) NOT NULL,
  costo_envio DECIMAL(14,4) NOT NULL,
  cantidad_recibida DECIMAL(14,4) NOT NULL DEFAULT 0,
  cantidad_danada DECIMAL(14,4) NOT NULL DEFAULT 0,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_traspaso_entrante_linea_traspaso_entrante_id_concepto_id UNIQUE (traspaso_entrante_id, concepto_id),
  INDEX ix_inv_traspaso_entrante_linea_empresa_id (empresa_id),
  INDEX ix_inv_traspaso_entrante_linea_sucursal_id (sucursal_id),
  INDEX ix_inv_traspaso_entrante_linea_concepto_id (concepto_id),
  CONSTRAINT fk_inv_traspaso_entrante_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_traspaso_entrante_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_traspaso_entrante_linea_traspaso_entrante_id FOREIGN KEY (traspaso_entrante_id) REFERENCES inv_traspaso_entrante (id),
  CONSTRAINT fk_inv_traspaso_entrante_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT ck_inv_traspaso_entrante_linea_cantidad_enviada CHECK (cantidad_enviada > 0),
  CONSTRAINT ck_inv_traspaso_entrante_linea_costo_envio CHECK (costo_envio >= 0),
  CONSTRAINT ck_inv_traspaso_entrante_linea_cantidad_recibida CHECK (cantidad_recibida >= 0),
  CONSTRAINT ck_inv_traspaso_entrante_linea_cantidad_danada CHECK (cantidad_danada >= 0),
  CONSTRAINT ck_inv_traspaso_entrante_linea_recibido_acumulado CHECK (cantidad_recibida + cantidad_danada <= cantidad_enviada)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Cada recepcion del destino (se puede recibir varias veces). Produce las entrada_traspaso al costo_envio del origen.
CREATE TABLE inv_recepcion_red (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  traspaso_entrante_id BINARY(16) NOT NULL,
  almacen_id BINARY(16) NOT NULL,
  recibido_por BINARY(16) NOT NULL,
  recibido_en DATETIME(3) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_inv_recepcion_red_empresa_id (empresa_id),
  INDEX ix_inv_recepcion_red_sucursal_id_recibido_en (sucursal_id, recibido_en),
  INDEX ix_inv_recepcion_red_traspaso_entrante_id (traspaso_entrante_id),
  INDEX ix_inv_recepcion_red_almacen_id (almacen_id),
  INDEX ix_inv_recepcion_red_recibido_por (recibido_por),
  INDEX ix_inv_recepcion_red_creado_por (creado_por),
  CONSTRAINT fk_inv_recepcion_red_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_recepcion_red_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_recepcion_red_traspaso_entrante_id FOREIGN KEY (traspaso_entrante_id) REFERENCES inv_traspaso_entrante (id),
  CONSTRAINT fk_inv_recepcion_red_almacen_id FOREIGN KEY (almacen_id) REFERENCES inv_almacen (id),
  CONSTRAINT fk_inv_recepcion_red_recibido_por FOREIGN KEY (recibido_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_inv_recepcion_red_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_inv_recepcion_red_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE inv_recepcion_red_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  recepcion_id BINARY(16) NOT NULL,
  traspaso_entrante_linea_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  cantidad_recibida DECIMAL(14,4) NOT NULL DEFAULT 0,
  cantidad_danada DECIMAL(14,4) NOT NULL DEFAULT 0,
  movimiento_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_recepcion_red_linea_recepcion_id_traspaso_entrante_linea_id UNIQUE (recepcion_id, traspaso_entrante_linea_id),
  INDEX ix_inv_recepcion_red_linea_empresa_id (empresa_id),
  INDEX ix_inv_recepcion_red_linea_sucursal_id (sucursal_id),
  INDEX ix_inv_recepcion_red_linea_traspaso_entrante_linea_id (traspaso_entrante_linea_id),
  INDEX ix_inv_recepcion_red_linea_concepto_id (concepto_id),
  INDEX ix_inv_recepcion_red_linea_movimiento_id (movimiento_id),
  CONSTRAINT fk_inv_recepcion_red_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_recepcion_red_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_recepcion_red_linea_recepcion_id FOREIGN KEY (recepcion_id) REFERENCES inv_recepcion_red (id),
  CONSTRAINT fk_inv_recepcion_red_linea_traspaso_entrante_linea_id FOREIGN KEY (traspaso_entrante_linea_id) REFERENCES inv_traspaso_entrante_linea (id),
  CONSTRAINT fk_inv_recepcion_red_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT fk_inv_recepcion_red_linea_movimiento_id FOREIGN KEY (movimiento_id) REFERENCES inv_movimiento (id),
  CONSTRAINT ck_inv_recepcion_red_linea_cantidades CHECK (cantidad_recibida >= 0 AND cantidad_danada >= 0 AND cantidad_recibida + cantidad_danada > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- FR-INV-016: lo que otras sucursales de la misma empresa dicen tener, con su fecha. sucursal_id es la que consulta (propia); sucursal_origen_id, la que informa (la duena del dato).
-- Sin costos, precios ni margenes (RP-INV-07). Solo se sobrescribe con un fecha_corte mas nuevo.
CREATE TABLE inv_existencia_red (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  sucursal_origen_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  disponible DECIMAL(14,4) NOT NULL,
  fecha_corte DATETIME(3) NOT NULL,
  recibido_en DATETIME(3) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_existencia_red_sucursal_origen_concepto UNIQUE (empresa_id, sucursal_id, sucursal_origen_id, concepto_id),
  INDEX ix_inv_existencia_red_sucursal_id_concepto_id (sucursal_id, concepto_id),
  INDEX ix_inv_existencia_red_sucursal_origen_id (sucursal_origen_id),
  INDEX ix_inv_existencia_red_concepto_id (concepto_id),
  CONSTRAINT fk_inv_existencia_red_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_existencia_red_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_existencia_red_sucursal_origen_id FOREIGN KEY (sucursal_origen_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_existencia_red_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT ck_inv_existencia_red_extremos CHECK (sucursal_origen_id <> sucursal_id),
  CONSTRAINT ck_inv_existencia_red_disponible CHECK (disponible >= 0),
  CONSTRAINT ck_inv_existencia_red_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- D-T04: lo ultimo que esta sucursal publico de cada concepto, para publicar solo lo que cambio desde el ultimo corte. Es interna: ningun otro modulo ni sucursal la lee.
CREATE TABLE inv_existencia_publicada (
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  disponible DECIMAL(14,4) NOT NULL,
  fecha_corte DATETIME(3) NOT NULL,
  PRIMARY KEY (sucursal_id, concepto_id),
  INDEX ix_inv_existencia_publicada_empresa_id (empresa_id),
  INDEX ix_inv_existencia_publicada_concepto_id (concepto_id),
  CONSTRAINT fk_inv_existencia_publicada_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_existencia_publicada_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_existencia_publicada_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT ck_inv_existencia_publicada_disponible CHECK (disponible >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- DN-I-06 (pendiente de dato): minutos desde el corte a partir de los cuales una existencia de otra sucursal se marca «atrasado». Vacio: siempre «vigente» y la fecha se muestra igual.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10102'), 'inv.red.minutos_atraso', 'inv',
   'Minutos desde el corte a partir de los cuales la existencia de otra sucursal se marca como atrasada. Vacio: siempre vigente, con su fecha.', 'entero', NULL, 1, NULL, 'empresa', '', UTC_TIMESTAMP(3));

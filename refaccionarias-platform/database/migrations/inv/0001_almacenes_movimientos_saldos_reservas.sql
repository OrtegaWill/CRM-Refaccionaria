-- inv/0001: almacenes, ubicaciones, libro de movimientos, saldos, costo promedio, reservas, negativos pendientes y verificacion de saldos
-- (SPEC-INV-001, IT-031; DEC-122, DEC-127, DEC-129, SC-013). Mismas convenciones que cat/0001: identificador BINARY(16) con UUID version 7,
-- fechas DATETIME(3) en hora universal, sin borrado fisico, llave foranea con su indice, dispositivo_id sin llave foranea. Todo dato de
-- operacion es de una empresa y de una sucursal (BR-CORE-001 y 002). Las llaves foraneas a cat_* y core_* van en el sentido de la
-- dependencia (INV depende de CAT). Los almacenes reales, los motivos, los minimos y maximos son valor del negocio pendiente (SPEC-INV-001
-- §13 y dudas N3 a N6): la migracion no siembra ninguno.

CREATE TABLE inv_almacen (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  clave VARCHAR(50) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  tipo VARCHAR(20) NOT NULL DEFAULT 'vendible',
  activo TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_almacen_sucursal_id_clave UNIQUE (sucursal_id, clave),
  INDEX ix_inv_almacen_empresa_id (empresa_id),
  INDEX ix_inv_almacen_creado_por (creado_por),
  INDEX ix_inv_almacen_actualizado_por (actualizado_por),
  CONSTRAINT fk_inv_almacen_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_almacen_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_almacen_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_inv_almacen_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_inv_almacen_clave CHECK (CHAR_LENGTH(TRIM(clave)) > 0),
  CONSTRAINT ck_inv_almacen_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_inv_almacen_tipo CHECK (tipo IN ('vendible', 'no_vendible')),
  CONSTRAINT ck_inv_almacen_activo CHECK (activo IN (0, 1)),
  CONSTRAINT ck_inv_almacen_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Jerarquia zona > pasillo > anaquel > nivel > posicion (FR-INV-001). La clave es unica dentro del mismo padre; en la raiz, dentro del
-- almacen: padre_llave vale el padre o, sin padre, el almacen (MySQL no choca dos nulos en una llave unica).
CREATE TABLE inv_ubicacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  almacen_id BINARY(16) NOT NULL,
  padre_id BINARY(16) NULL,
  padre_llave BINARY(16) GENERATED ALWAYS AS (IFNULL(padre_id, almacen_id)) STORED NOT NULL,
  nivel VARCHAR(10) NOT NULL,
  clave VARCHAR(50) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  activo TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_ubicacion_almacen_id_padre_llave_clave UNIQUE (almacen_id, padre_llave, clave),
  INDEX ix_inv_ubicacion_empresa_id (empresa_id),
  INDEX ix_inv_ubicacion_sucursal_id (sucursal_id),
  INDEX ix_inv_ubicacion_padre_id (padre_id),
  INDEX ix_inv_ubicacion_creado_por (creado_por),
  INDEX ix_inv_ubicacion_actualizado_por (actualizado_por),
  CONSTRAINT fk_inv_ubicacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_ubicacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_ubicacion_almacen_id FOREIGN KEY (almacen_id) REFERENCES inv_almacen (id),
  CONSTRAINT fk_inv_ubicacion_padre_id FOREIGN KEY (padre_id) REFERENCES inv_ubicacion (id),
  CONSTRAINT fk_inv_ubicacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_inv_ubicacion_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_inv_ubicacion_nivel CHECK (nivel IN ('zona', 'pasillo', 'anaquel', 'nivel', 'posicion')),
  CONSTRAINT ck_inv_ubicacion_clave CHECK (CHAR_LENGTH(TRIM(clave)) > 0),
  CONSTRAINT ck_inv_ubicacion_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_inv_ubicacion_activo CHECK (activo IN (0, 1)),
  CONSTRAINT ck_inv_ubicacion_padre CHECK (padre_id IS NULL OR padre_id <> id),
  CONSTRAINT ck_inv_ubicacion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Minimos, maximos, punto de reorden y ubicacion de un producto en un almacen (FR-INV-010, FR-INV-014). La crea INV-001 y la usa INV-002
-- (SC-013). Los umbrales reales son valor del negocio: nacen vacios.
CREATE TABLE inv_producto_almacen (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  almacen_id BINARY(16) NOT NULL,
  minimo DECIMAL(14,4) NULL,
  maximo DECIMAL(14,4) NULL,
  punto_reorden DECIMAL(14,4) NULL,
  ubicacion_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_producto_almacen_almacen_id_concepto_id UNIQUE (almacen_id, concepto_id),
  INDEX ix_inv_producto_almacen_empresa_id (empresa_id),
  INDEX ix_inv_producto_almacen_sucursal_id (sucursal_id),
  INDEX ix_inv_producto_almacen_concepto_id (concepto_id),
  INDEX ix_inv_producto_almacen_ubicacion_id (ubicacion_id),
  INDEX ix_inv_producto_almacen_creado_por (creado_por),
  INDEX ix_inv_producto_almacen_actualizado_por (actualizado_por),
  CONSTRAINT fk_inv_producto_almacen_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_producto_almacen_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_producto_almacen_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT fk_inv_producto_almacen_almacen_id FOREIGN KEY (almacen_id) REFERENCES inv_almacen (id),
  CONSTRAINT fk_inv_producto_almacen_ubicacion_id FOREIGN KEY (ubicacion_id) REFERENCES inv_ubicacion (id),
  CONSTRAINT fk_inv_producto_almacen_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_inv_producto_almacen_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_inv_producto_almacen_minimo CHECK (minimo IS NULL OR minimo >= 0),
  CONSTRAINT ck_inv_producto_almacen_maximo CHECK (maximo IS NULL OR maximo >= 0),
  CONSTRAINT ck_inv_producto_almacen_punto_reorden CHECK (punto_reorden IS NULL OR punto_reorden >= 0),
  CONSTRAINT ck_inv_producto_almacen_rango CHECK (
    (minimo IS NULL OR punto_reorden IS NULL OR minimo <= punto_reorden)
    AND (punto_reorden IS NULL OR maximo IS NULL OR punto_reorden <= maximo)
    AND (minimo IS NULL OR maximo IS NULL OR minimo <= maximo)),
  CONSTRAINT ck_inv_producto_almacen_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Costo promedio ponderado por producto y SUCURSAL, no por almacen (BR-INV-008, DEC-045, SC-013). Se bloquea antes que los saldos y siempre
-- en orden de identificador. El promedio nunca se reinicia: con existencia en cero conserva el ultimo costo conocido.
CREATE TABLE inv_costo (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  costo_promedio DECIMAL(14,4) NULL,
  actualizado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_costo_sucursal_id_concepto_id UNIQUE (sucursal_id, concepto_id),
  INDEX ix_inv_costo_empresa_id (empresa_id),
  INDEX ix_inv_costo_concepto_id (concepto_id),
  CONSTRAINT fk_inv_costo_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_costo_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_costo_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT ck_inv_costo_costo_promedio CHECK (costo_promedio IS NULL OR costo_promedio >= 0),
  CONSTRAINT ck_inv_costo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Saldo por producto y almacen: lo derivado de los movimientos (BR-INV-002). Disponible no se guarda: es existencia - reservado.
CREATE TABLE inv_saldo (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  almacen_id BINARY(16) NOT NULL,
  existencia DECIMAL(14,4) NOT NULL DEFAULT 0,
  reservado DECIMAL(14,4) NOT NULL DEFAULT 0,
  en_transito DECIMAL(14,4) NOT NULL DEFAULT 0,
  ultimo_movimiento_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_saldo_sucursal_id_concepto_id_almacen_id UNIQUE (sucursal_id, concepto_id, almacen_id),
  INDEX ix_inv_saldo_empresa_id (empresa_id),
  INDEX ix_inv_saldo_almacen_id_concepto_id (almacen_id, concepto_id),
  INDEX ix_inv_saldo_concepto_id (concepto_id),
  CONSTRAINT fk_inv_saldo_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_saldo_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_saldo_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT fk_inv_saldo_almacen_id FOREIGN KEY (almacen_id) REFERENCES inv_almacen (id),
  CONSTRAINT ck_inv_saldo_reservado CHECK (reservado >= 0),
  CONSTRAINT ck_inv_saldo_en_transito CHECK (en_transito >= 0),
  CONSTRAINT ck_inv_saldo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Libro de movimientos: solo inserta (BR-INV-001). Sin columnas de cambio. Tipos de SC-013. secuencia ordena el kardex cuando dos movimientos
-- comparten milisegundo; se asigna con el saldo bloqueado, asi que crece en el orden en que se aplican los movimientos de un saldo.
-- La llave unica de origen sostiene BR-INV-009: una linea de un documento produce como maximo un movimiento por tipo.
CREATE TABLE inv_movimiento (
  id BINARY(16) NOT NULL,
  secuencia BIGINT NOT NULL AUTO_INCREMENT,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  almacen_id BINARY(16) NOT NULL,
  tipo VARCHAR(40) NOT NULL,
  sentido TINYINT NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  costo_unitario DECIMAL(14,4) NOT NULL,
  origen_tipo VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  origen_id BINARY(16) NOT NULL,
  origen_linea_id BINARY(16) NOT NULL,
  compensa_a_id BINARY(16) NULL,
  existencia_resultante DECIMAL(14,4) NOT NULL,
  costo_promedio_resultante DECIMAL(14,4) NOT NULL,
  autorizacion_id BINARY(16) NULL,
  motivo_id BINARY(16) NULL,
  observaciones VARCHAR(500) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_movimiento_secuencia UNIQUE (secuencia),
  CONSTRAINT uq_inv_movimiento_origen UNIQUE (sucursal_id, origen_tipo, origen_id, origen_linea_id, tipo),
  INDEX ix_inv_movimiento_kardex (concepto_id, almacen_id, creado_en, secuencia),
  INDEX ix_inv_movimiento_sucursal_id_creado_en (sucursal_id, creado_en),
  INDEX ix_inv_movimiento_empresa_id (empresa_id),
  INDEX ix_inv_movimiento_almacen_id (almacen_id),
  INDEX ix_inv_movimiento_compensa_a_id (compensa_a_id),
  INDEX ix_inv_movimiento_autorizacion_id (autorizacion_id),
  INDEX ix_inv_movimiento_creado_por (creado_por),
  CONSTRAINT fk_inv_movimiento_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_movimiento_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_movimiento_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT fk_inv_movimiento_almacen_id FOREIGN KEY (almacen_id) REFERENCES inv_almacen (id),
  CONSTRAINT fk_inv_movimiento_compensa_a_id FOREIGN KEY (compensa_a_id) REFERENCES inv_movimiento (id),
  CONSTRAINT fk_inv_movimiento_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_inv_movimiento_tipo CHECK (tipo IN (
    'entrada_compra', 'entrada_traspaso', 'entrada_devolucion_cliente', 'entrada_devolucion_taller', 'entrada_apertura',
    'salida_venta', 'salida_traspaso', 'salida_merma', 'salida_devolucion_proveedor', 'salida_consumo_orden',
    'ajuste_conteo', 'entrada_ajuste', 'salida_ajuste')),
  CONSTRAINT ck_inv_movimiento_sentido CHECK (sentido IN (1, -1)),
  CONSTRAINT ck_inv_movimiento_cantidad CHECK (cantidad > 0),
  CONSTRAINT ck_inv_movimiento_costo_unitario CHECK (costo_unitario >= 0),
  CONSTRAINT ck_inv_movimiento_costo_promedio_resultante CHECK (costo_promedio_resultante >= 0),
  CONSTRAINT ck_inv_movimiento_origen_tipo CHECK (CHAR_LENGTH(TRIM(origen_tipo)) > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- BR-INV-001 y modelo-fisico §6: un movimiento no se edita ni se borra por ninguna via, tampoco por el SQL de la aplicacion. La cuenta de la
-- aplicacion tampoco tiene esos privilegios; estos dos disparadores cierran el paso aunque la cuenta los tuviera. Un error se compensa con un
-- movimiento contrario.
CREATE TRIGGER tr_inv_movimiento_sin_cambios BEFORE UPDATE ON inv_movimiento FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'BR-INV-001: un movimiento de inventario no se edita; se compensa con un movimiento contrario';

CREATE TRIGGER tr_inv_movimiento_sin_borrado BEFORE DELETE ON inv_movimiento FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'BR-INV-001: un movimiento de inventario no se borra; se compensa con un movimiento contrario';

-- Reserva por linea de documento (BR-INV-004, BR-INV-010). Una reserva no es una salida. pendiente = cantidad - cantidad_consumida y solo cuenta
-- para inv_saldo.reservado mientras la reserva esta activa. Las reservas de ordenes de servicio no llevan vigencia.
CREATE TABLE inv_reserva (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  almacen_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  cantidad_consumida DECIMAL(14,4) NOT NULL DEFAULT 0,
  vigente_hasta DATETIME(3) NULL,
  estado VARCHAR(10) NOT NULL DEFAULT 'activa',
  origen_tipo VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  origen_id BINARY(16) NOT NULL,
  origen_linea_id BINARY(16) NOT NULL,
  liberada_motivo VARCHAR(200) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_reserva_origen UNIQUE (sucursal_id, origen_tipo, origen_id, origen_linea_id),
  INDEX ix_inv_reserva_origen (origen_tipo, origen_id),
  INDEX ix_inv_reserva_estado_vigente_hasta (estado, vigente_hasta),
  INDEX ix_inv_reserva_concepto_id_almacen_id (concepto_id, almacen_id),
  INDEX ix_inv_reserva_empresa_id (empresa_id),
  INDEX ix_inv_reserva_sucursal_id (sucursal_id),
  INDEX ix_inv_reserva_almacen_id (almacen_id),
  INDEX ix_inv_reserva_creado_por (creado_por),
  INDEX ix_inv_reserva_actualizado_por (actualizado_por),
  CONSTRAINT fk_inv_reserva_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_reserva_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_reserva_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT fk_inv_reserva_almacen_id FOREIGN KEY (almacen_id) REFERENCES inv_almacen (id),
  CONSTRAINT fk_inv_reserva_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_inv_reserva_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_inv_reserva_estado CHECK (estado IN ('activa', 'consumida', 'liberada')),
  CONSTRAINT ck_inv_reserva_cantidad CHECK (cantidad > 0),
  CONSTRAINT ck_inv_reserva_cantidad_consumida CHECK (cantidad_consumida >= 0 AND cantidad_consumida <= cantidad),
  CONSTRAINT ck_inv_reserva_origen_tipo CHECK (CHAR_LENGTH(TRIM(origen_tipo)) > 0),
  CONSTRAINT ck_inv_reserva_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Salida autorizada que dejo el producto sin disponible (BR-INV-006). La regulariza la siguiente entrada del producto en ese almacen,
-- dentro de su transaccion. Columnas propuestas en SPEC-INV-001 §5.1 (duda T6).
CREATE TABLE inv_negativo_pendiente (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  almacen_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  cantidad_regularizada DECIMAL(14,4) NOT NULL DEFAULT 0,
  movimiento_id BINARY(16) NOT NULL,
  autorizacion_id BINARY(16) NULL,
  estado VARCHAR(12) NOT NULL DEFAULT 'pendiente',
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  regularizado_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_inv_negativo_pendiente_movimiento_id UNIQUE (movimiento_id),
  INDEX ix_inv_negativo_pendiente_concepto_id_almacen_id_estado (concepto_id, almacen_id, estado),
  INDEX ix_inv_negativo_pendiente_sucursal_id_estado (sucursal_id, estado),
  INDEX ix_inv_negativo_pendiente_empresa_id (empresa_id),
  INDEX ix_inv_negativo_pendiente_almacen_id (almacen_id),
  INDEX ix_inv_negativo_pendiente_autorizacion_id (autorizacion_id),
  INDEX ix_inv_negativo_pendiente_creado_por (creado_por),
  CONSTRAINT fk_inv_negativo_pendiente_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_negativo_pendiente_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_inv_negativo_pendiente_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT fk_inv_negativo_pendiente_almacen_id FOREIGN KEY (almacen_id) REFERENCES inv_almacen (id),
  CONSTRAINT fk_inv_negativo_pendiente_movimiento_id FOREIGN KEY (movimiento_id) REFERENCES inv_movimiento (id),
  CONSTRAINT fk_inv_negativo_pendiente_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_inv_negativo_pendiente_estado CHECK (estado IN ('pendiente', 'regularizado')),
  CONSTRAINT ck_inv_negativo_pendiente_cantidad CHECK (cantidad > 0),
  CONSTRAINT ck_inv_negativo_pendiente_cantidad_regularizada CHECK (cantidad_regularizada >= 0 AND cantidad_regularizada <= cantidad),
  CONSTRAINT ck_inv_negativo_pendiente_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Resultado de cada verificacion de saldos contra la suma de los movimientos (§9). sin_diferencias es 1 cuando todo cuadra; el detalle
-- (hasta 100 diferencias) va en JSON. Nunca se corrige un movimiento: un administrador recalcula el saldo desde los movimientos.
CREATE TABLE inv_verificacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  iniciada_en DATETIME(3) NOT NULL,
  terminada_en DATETIME(3) NOT NULL,
  saldos_revisados INT NOT NULL,
  diferencias INT NOT NULL,
  detalle JSON NULL,
  PRIMARY KEY (id),
  INDEX ix_inv_verificacion_sucursal_id_iniciada_en (sucursal_id, iniciada_en),
  INDEX ix_inv_verificacion_empresa_id (empresa_id),
  CONSTRAINT fk_inv_verificacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_inv_verificacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_inv_verificacion_saldos_revisados CHECK (saldos_revisados >= 0),
  CONSTRAINT ck_inv_verificacion_diferencias CHECK (diferencias >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Parametro de la sucursal que permite vender o surtir sin existencia, con permiso y registro (BR-INV-006, DEC-044, DEC-122 punto 8).
-- Apagado por omision.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10101'), 'inv.negativo_permitido', 'inv',
   'Permite una salida sin existencia disponible, con autorizacion de quien tenga inv.negativo.autorizar (BR-INV-006). Apagado por omision.', 'logico', NULL, NULL, NULL, 'sucursal', 'false', UTC_TIMESTAMP(3));

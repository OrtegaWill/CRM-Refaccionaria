-- ven/0003: cancelaciones y devoluciones de venta (SPEC-VEN-003 §4 y §5.1, T2; IT-050 parte 1). Mismas convenciones que ven/0001 y ven/0002:
-- identificador BINARY(16) que genera la terminal (cancelacionId, devolucionId; la llave primaria impide repetirlo aunque cambie la clave de
-- idempotencia), fechas DATETIME(3) en hora universal, solo inserciones (BR-CORE-005: una cancelacion o una devolucion no se editan ni se borran).
-- Lo ajeno (motivo, autorizacion, almacen, movimiento de inventario) se guarda como identificador, sin llave foranea.
-- Anticipos y documentos de otro origen son E2 y no entran aqui.

-- Una cancelacion por documento (uq_..._documento_id): la venta se deshace entera, con folio y lineas conservados en ven_documento.
CREATE TABLE ven_cancelacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  documento_id BINARY(16) NOT NULL,
  motivo_id BINARY(16) NOT NULL,
  autorizacion_id BINARY(16) NULL,
  importe DECIMAL(14,2) NOT NULL,
  importe_reembolsado DECIMAL(14,2) NOT NULL DEFAULT 0,
  saldo_favor_generado DECIMAL(14,2) NOT NULL DEFAULT 0,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_cancelacion_documento_id UNIQUE (documento_id),
  INDEX ix_ven_cancelacion_empresa_id_sucursal_id_creado_en (empresa_id, sucursal_id, creado_en),
  INDEX ix_ven_cancelacion_sucursal_id (sucursal_id),
  INDEX ix_ven_cancelacion_creado_por (creado_por),
  CONSTRAINT fk_ven_cancelacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_cancelacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_cancelacion_documento_id FOREIGN KEY (documento_id) REFERENCES ven_documento (id),
  CONSTRAINT fk_ven_cancelacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ven_cancelacion_importes CHECK (importe >= 0 AND importe_reembolsado >= 0 AND saldo_favor_generado >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Una devolucion y su desglose en el orden fijo de SPEC-VEN-003: lo que aun se debia del documento (importe_saldo_pendiente), lo que se debia a credito
-- (importe_credito), y lo devuelto de lo recibido: caja, saldo a favor aplicado y anticipos. importe = la suma de los cinco (cuadra al centavo).
-- importe_reembolsado es dinero que POS devolvio (parte 2); importe_saldo_favor es el saldo a favor que FIN registro por esta devolucion.
CREATE TABLE ven_devolucion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  documento_id BINARY(16) NOT NULL,
  folio_serie VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  folio_numero BIGINT NOT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  resolucion VARCHAR(20) NOT NULL,
  motivo_id BINARY(16) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  importe_saldo_pendiente DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_credito DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_caja DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_saldo_favor_aplicado DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_anticipos DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_reembolsado DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_saldo_favor DECIMAL(14,2) NOT NULL DEFAULT 0,
  saldo_favor_id BINARY(16) NULL,
  autorizacion_id BINARY(16) NULL,
  autorizacion_plazo_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_devolucion_sucursal_id_folio_serie_folio_numero UNIQUE (sucursal_id, folio_serie, folio_numero),
  INDEX ix_ven_devolucion_documento_id (documento_id),
  INDEX ix_ven_devolucion_empresa_id_sucursal_id_creado_en (empresa_id, sucursal_id, creado_en, id),
  INDEX ix_ven_devolucion_empresa_id_sucursal_id_folio (empresa_id, sucursal_id, folio),
  INDEX ix_ven_devolucion_creado_por (creado_por),
  CONSTRAINT fk_ven_devolucion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_devolucion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_devolucion_documento_id FOREIGN KEY (documento_id) REFERENCES ven_documento (id),
  CONSTRAINT fk_ven_devolucion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ven_devolucion_resolucion CHECK (resolucion IN ('reembolso', 'saldoFavor')),
  CONSTRAINT ck_ven_devolucion_importes CHECK (importe > 0 AND importe_saldo_pendiente >= 0 AND importe_credito >= 0 AND importe_caja >= 0 AND importe_saldo_favor_aplicado >= 0
    AND importe_anticipos >= 0 AND importe_reembolsado >= 0 AND importe_saldo_favor >= 0),
  CONSTRAINT ck_ven_devolucion_desglose CHECK (importe = importe_saldo_pendiente + importe_credito + importe_caja + importe_saldo_favor_aplicado + importe_anticipos),
  CONSTRAINT ck_ven_devolucion_folio_numero CHECK (folio_numero >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Cada linea devuelta con lo que valio: importe, base e impuestos al centavo (base + impuestos = importe), el destino de la pieza y, si reingreso, el
-- almacen y el movimiento de INV con el costo con que salio. Una linea se devuelve en varias partes: una fila por devolucion (uq devolucion_id, linea_id).
CREATE TABLE ven_devolucion_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  devolucion_id BINARY(16) NOT NULL,
  documento_id BINARY(16) NOT NULL,
  linea_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  base DECIMAL(14,2) NOT NULL,
  destino VARCHAR(20) NOT NULL,
  almacen_id BINARY(16) NULL,
  costo_unitario DECIMAL(14,4) NULL,
  movimiento_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_devolucion_linea_devolucion_id_linea_id UNIQUE (devolucion_id, linea_id),
  INDEX ix_ven_devolucion_linea_linea_id (linea_id),
  INDEX ix_ven_devolucion_linea_documento_id (documento_id),
  INDEX ix_ven_devolucion_linea_empresa_id (empresa_id),
  INDEX ix_ven_devolucion_linea_sucursal_id (sucursal_id),
  CONSTRAINT fk_ven_devolucion_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_devolucion_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_devolucion_linea_devolucion_id FOREIGN KEY (devolucion_id) REFERENCES ven_devolucion (id),
  CONSTRAINT fk_ven_devolucion_linea_linea_id FOREIGN KEY (linea_id) REFERENCES ven_documento_linea (id),
  CONSTRAINT ck_ven_devolucion_linea_destino CHECK (destino IN ('vendible', 'noVendible', 'noReingresa')),
  CONSTRAINT ck_ven_devolucion_linea_cantidad CHECK (cantidad > 0),
  CONSTRAINT ck_ven_devolucion_linea_importes CHECK (importe >= 0 AND base >= 0),
  CONSTRAINT ck_ven_devolucion_linea_reingreso CHECK ((destino = 'noReingresa') = (movimiento_id IS NULL))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Impuestos devueltos de la linea, con la copia de clave, nombre y tasa (como ven_documento_linea_impuesto, SC-015).
CREATE TABLE ven_devolucion_linea_impuesto (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  devolucion_linea_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  tasa DECIMAL(7,4) NOT NULL,
  monto DECIMAL(14,2) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_devolucion_linea_impuesto_devolucion_linea_id_clave UNIQUE (devolucion_linea_id, clave),
  INDEX ix_ven_devolucion_linea_impuesto_empresa_id (empresa_id),
  CONSTRAINT fk_ven_devolucion_linea_impuesto_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_devolucion_linea_impuesto_devolucion_linea_id FOREIGN KEY (devolucion_linea_id) REFERENCES ven_devolucion_linea (id),
  CONSTRAINT ck_ven_devolucion_linea_impuesto_tasa CHECK (tasa >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Parametros (SPEC-VEN-003 §5.1, T4 y N1 a N3). Texto vacio por omision: son datos del negocio y no se inventan. Cancelacion_dias vacio = solo el mismo dia;
-- devolucion_dias vacio = no se revisa el plazo y se avisa; almacen_no_vendible vacio = la linea debe indicar el almacen.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10205'), 'ven.cancelacion_dias', 'ven',
   'Dias naturales desde la fecha local de la venta en que aun se puede cancelar (entero de 0 a 3650). Vacio: solo el mismo dia.', 'texto', NULL, NULL, NULL, 'empresa,sucursal', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10206'), 'ven.devolucion_dias', 'ven',
   'Dias naturales desde la fecha local de la venta en que se acepta una devolucion sin autorizacion de plazo (entero de 0 a 3650). Vacio: no se revisa el plazo.', 'texto', NULL, NULL, NULL, 'empresa,sucursal', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10207'), 'ven.almacen_no_vendible', 'ven',
   'Identificador del almacen a donde regresa una pieza devuelta como no vendible cuando la linea no indica uno. Vacio por omision.', 'texto', NULL, NULL, NULL, 'sucursal', '', UTC_TIMESTAMP(3));

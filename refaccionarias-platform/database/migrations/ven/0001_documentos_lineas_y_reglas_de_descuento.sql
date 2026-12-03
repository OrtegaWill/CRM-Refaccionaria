-- ven/0001: documento de venta, sus lineas con la copia de lo vendido, impuestos y autorizaciones por linea, pagos aplicados y reglas de
-- descuento (SPEC-VEN-001 §4 y §6.1, IT-040; SC-015, DEC-131, DEC-135, DEC-142, DEC-143). Mismas convenciones que cat/0001 e inv/0001:
-- identificador BINARY(16), fechas DATETIME(3) en hora universal, sin borrado fisico, llave foranea con su indice, dispositivo_id sin llave
-- foranea. Los identificadores del documento y de la linea los genera la terminal (documentoId, lineaId): son la llave primaria y por eso la base
-- impide el duplicado aunque cambie la clave de idempotencia. Lo que es de otro modulo (cliente, concepto, lista, almacen, turno, autorizacion)
-- se guarda como identificador o como copia, sin llave foranea: VEN lo pide por contrato y nunca lee esas tablas.
-- Importes de linea a seis decimales, sin llevarlos a centavos; los del documento, a centavos (DEC-142; diccionario, «Precisiones de calculo»).
-- La migracion no siembra reglas de descuento, limites ni almacenes: son datos del negocio pendientes (dudas N1, N2, N5 y N12).

CREATE TABLE ven_documento (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  folio_serie VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  folio_numero BIGINT NOT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  cliente_id BINARY(16) NOT NULL,
  cliente_nombre VARCHAR(200) NOT NULL,
  estado VARCHAR(20) NOT NULL DEFAULT 'confirmado',
  clase VARCHAR(20) NOT NULL DEFAULT 'principal',
  origen_tipo VARCHAR(50) COLLATE utf8mb4_bin NULL,
  origen_id BINARY(16) NULL,
  vendedor_id BINARY(16) NOT NULL,
  turno_id BINARY(16) NULL,
  moneda VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  precios_con_impuesto TINYINT(1) NOT NULL,
  subtotal DECIMAL(14,2) NOT NULL,
  descuento_total DECIMAL(14,2) NOT NULL,
  impuestos DECIMAL(14,2) NOT NULL,
  total DECIMAL(14,2) NOT NULL,
  a_credito TINYINT(1) NOT NULL DEFAULT 0,
  importe_a_credito DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_pagado DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_anticipos DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_saldo_favor DECIMAL(14,2) NOT NULL DEFAULT 0,
  importe_devuelto DECIMAL(14,2) NOT NULL DEFAULT 0,
  saldo_por_pagar DECIMAL(14,2) NOT NULL,
  fecha_local DATE NOT NULL,
  autorizacion_credito_id BINARY(16) NULL,
  observaciones TEXT NULL,
  huella CHAR(64) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_documento_sucursal_id_folio_serie_folio_numero UNIQUE (sucursal_id, folio_serie, folio_numero),
  -- Los indices de consulta empiezan por empresa y sucursal, que van en toda consulta: asi contar y paginar se resuelven en el indice, sin
  -- leer la fila (medido con 1,000,000 de documentos, IT-040 criterio 11).
  INDEX ix_ven_documento_empresa_id_sucursal_id_creado_en (empresa_id, sucursal_id, creado_en, id),
  INDEX ix_ven_documento_empresa_id_sucursal_id_folio (empresa_id, sucursal_id, folio),
  INDEX ix_ven_documento_empresa_id_cliente_id_creado_en (empresa_id, cliente_id, creado_en),
  INDEX ix_ven_documento_empresa_id_sucursal_id_vendedor_id_creado_en (empresa_id, sucursal_id, vendedor_id, creado_en, id),
  INDEX ix_ven_documento_pendientes (empresa_id, sucursal_id, estado, a_credito, saldo_por_pagar, vendedor_id, creado_en, id),
  INDEX ix_ven_documento_sucursal_id (sucursal_id),
  INDEX ix_ven_documento_origen (origen_tipo, origen_id),
  INDEX ix_ven_documento_creado_por (creado_por),
  INDEX ix_ven_documento_actualizado_por (actualizado_por),
  CONSTRAINT fk_ven_documento_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_documento_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_documento_vendedor_id FOREIGN KEY (vendedor_id) REFERENCES core_usuario (id),
  CONSTRAINT fk_ven_documento_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_ven_documento_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ven_documento_estado CHECK (estado IN ('confirmado', 'cancelado')),
  CONSTRAINT ck_ven_documento_clase CHECK (clase IN ('principal', 'complementario')),
  CONSTRAINT ck_ven_documento_origen CHECK ((origen_tipo IS NULL) = (origen_id IS NULL)),
  CONSTRAINT ck_ven_documento_folio_numero CHECK (folio_numero >= 1),
  CONSTRAINT ck_ven_documento_precios_con_impuesto CHECK (precios_con_impuesto IN (0, 1)),
  CONSTRAINT ck_ven_documento_a_credito CHECK (a_credito IN (0, 1) AND a_credito = (importe_a_credito > 0)),
  CONSTRAINT ck_ven_documento_total CHECK (total >= 0 AND total = subtotal + impuestos),
  CONSTRAINT ck_ven_documento_importes CHECK (descuento_total >= 0 AND impuestos >= 0 AND importe_a_credito >= 0 AND importe_pagado >= 0
    AND importe_anticipos >= 0 AND importe_saldo_favor >= 0 AND importe_devuelto >= 0),
  CONSTRAINT ck_ven_documento_saldo_por_pagar CHECK (saldo_por_pagar >= 0 AND saldo_por_pagar <= total),
  CONSTRAINT ck_ven_documento_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- La linea guarda copia de todo lo vendido (BR-VEN-007, AC-VEN-05): cambiar despues el concepto, su precio, sus impuestos o su costo no la toca.
-- descuento_regla_id es la regla de descuento que gano (sin llave foranea: es una copia; sirve para no mover hacia atras la vigencia de una regla usada).
-- costo_unitario es el costo promedio que devolvio INV al registrar la salida; solo se lee con cat.costo.consultar.
CREATE TABLE ven_documento_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  documento_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  tipo_concepto VARCHAR(20) NOT NULL,
  codigo VARCHAR(50) NOT NULL,
  descripcion VARCHAR(200) NOT NULL,
  unidad_clave VARCHAR(20) NOT NULL,
  unidad_nombre VARCHAR(200) NOT NULL,
  categoria_nombre VARCHAR(200) NULL,
  marca_nombre VARCHAR(200) NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  lista_precio_id BINARY(16) NOT NULL,
  precio_lista DECIMAL(14,4) NOT NULL,
  precio_manual DECIMAL(14,4) NULL,
  precio_aplicado DECIMAL(14,4) NOT NULL,
  descuento_tipo VARCHAR(20) NOT NULL DEFAULT 'ninguno',
  descuento_porcentaje DECIMAL(7,4) NOT NULL DEFAULT 0,
  descuento_monto DECIMAL(18,6) NOT NULL DEFAULT 0,
  descuento_regla_id BINARY(16) NULL,
  base DECIMAL(18,6) NOT NULL,
  importe DECIMAL(18,6) NOT NULL,
  costo_unitario DECIMAL(14,4) NULL,
  surtida_por_origen TINYINT(1) NOT NULL DEFAULT 0,
  almacen_id BINARY(16) NULL,
  cantidad_devuelta DECIMAL(14,4) NOT NULL DEFAULT 0,
  origen_linea_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_documento_linea_documento_id_numero UNIQUE (documento_id, numero),
  INDEX ix_ven_documento_linea_empresa_id (empresa_id),
  INDEX ix_ven_documento_linea_sucursal_id (sucursal_id),
  INDEX ix_ven_documento_linea_concepto_id (concepto_id),
  INDEX ix_ven_documento_linea_descuento_regla_id (descuento_regla_id, creado_en),
  CONSTRAINT fk_ven_documento_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_documento_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_documento_linea_documento_id FOREIGN KEY (documento_id) REFERENCES ven_documento (id),
  CONSTRAINT ck_ven_documento_linea_tipo_concepto CHECK (tipo_concepto IN ('producto', 'servicio', 'concepto')),
  CONSTRAINT ck_ven_documento_linea_descuento_tipo CHECK (descuento_tipo IN ('ninguno', 'cliente', 'producto', 'categoria', 'volumen', 'promocion', 'manual')),
  CONSTRAINT ck_ven_documento_linea_descuento CHECK (descuento_porcentaje >= 0 AND descuento_porcentaje <= 100 AND descuento_monto >= 0
    AND (descuento_tipo <> 'ninguno' OR (descuento_porcentaje = 0 AND descuento_monto = 0))),
  CONSTRAINT ck_ven_documento_linea_precio_manual CHECK (precio_manual IS NULL OR descuento_tipo = 'ninguno'),
  CONSTRAINT ck_ven_documento_linea_cantidad CHECK (cantidad > 0 AND cantidad_devuelta >= 0 AND cantidad_devuelta <= cantidad),
  CONSTRAINT ck_ven_documento_linea_importes CHECK (precio_lista >= 0 AND precio_aplicado >= 0 AND base >= 0 AND importe >= 0),
  CONSTRAINT ck_ven_documento_linea_surtida_por_origen CHECK (surtida_por_origen IN (0, 1)),
  CONSTRAINT ck_ven_documento_linea_numero CHECK (numero >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Un concepto puede llevar varios impuestos (SC-015, VEN-001 T11). Copia de clave, nombre y tasa; el monto, a seis decimales.
CREATE TABLE ven_documento_linea_impuesto (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  linea_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  tasa DECIMAL(7,4) NOT NULL,
  monto DECIMAL(18,6) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_documento_linea_impuesto_linea_id_clave UNIQUE (linea_id, clave),
  INDEX ix_ven_documento_linea_impuesto_empresa_id (empresa_id),
  CONSTRAINT fk_ven_documento_linea_impuesto_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_documento_linea_impuesto_linea_id FOREIGN KEY (linea_id) REFERENCES ven_documento_linea (id),
  CONSTRAINT ck_ven_documento_linea_impuesto_tasa CHECK (tasa >= 0),
  CONSTRAINT ck_ven_documento_linea_impuesto_monto CHECK (monto >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- La autorizacion que amparo cada excepcion de la linea (BR-VEN-007, DEC-137 punto 1: una por tipo de excepcion, repetida en cada linea que
-- amparo). excepcion distingue el precio a mano del margen, que comparten accion. autorizador_id es quien la resolvio, copiado al vender
-- (sin llave foranea: lo entrega CORE por contrato).
CREATE TABLE ven_documento_linea_autorizacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  linea_id BINARY(16) NOT NULL,
  accion VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  excepcion VARCHAR(20) NOT NULL,
  autorizacion_id BINARY(16) NOT NULL,
  autorizador_id BINARY(16) NOT NULL,
  heredada TINYINT(1) NOT NULL DEFAULT 0,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_documento_linea_autorizacion_linea_id_autorizacion_id UNIQUE (linea_id, autorizacion_id),
  INDEX ix_ven_documento_linea_autorizacion_empresa_id (empresa_id),
  INDEX ix_ven_documento_linea_autorizacion_autorizacion_id (autorizacion_id),
  CONSTRAINT fk_ven_documento_linea_autorizacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_documento_linea_autorizacion_linea_id FOREIGN KEY (linea_id) REFERENCES ven_documento_linea (id),
  CONSTRAINT ck_ven_documento_linea_autorizacion_excepcion CHECK (excepcion IN ('descuento', 'precio', 'margen', 'negativo')),
  CONSTRAINT ck_ven_documento_linea_autorizacion_heredada CHECK (heredada IN (0, 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Lo que IPagosDeDocumento ya aplico o revirtio, por pagoId: no es el pago (que es de POS) sino el rastro que hace idempotente el cambio de
-- saldo. Repetir el mismo pagoId devuelve el saldo que dejo, sin volver a restar.
CREATE TABLE ven_documento_pago_aplicado (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  documento_id BINARY(16) NOT NULL,
  tipo VARCHAR(20) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  saldo_resultante DECIMAL(14,2) NOT NULL,
  pagado_resultante DECIMAL(14,2) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  INDEX ix_ven_documento_pago_aplicado_documento_id (documento_id),
  INDEX ix_ven_documento_pago_aplicado_empresa_id (empresa_id),
  INDEX ix_ven_documento_pago_aplicado_sucursal_id (sucursal_id),
  INDEX ix_ven_documento_pago_aplicado_creado_por (creado_por),
  CONSTRAINT fk_ven_documento_pago_aplicado_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_documento_pago_aplicado_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_documento_pago_aplicado_documento_id FOREIGN KEY (documento_id) REFERENCES ven_documento (id),
  CONSTRAINT fk_ven_documento_pago_aplicado_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ven_documento_pago_aplicado_tipo CHECK (tipo IN ('pago', 'reembolso')),
  CONSTRAINT ck_ven_documento_pago_aplicado_importe CHECK (importe > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Reglas de descuento de la empresa (SPEC-VEN-001 §4 y §6.1): por producto, categoria, volumen o promocion. Se desactivan; no se borran.
-- El descuento por cliente vive en las condiciones del cliente (TER).
CREATE TABLE ven_regla_descuento (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  tipo VARCHAR(20) NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  concepto_id BINARY(16) NULL,
  categoria_id BINARY(16) NULL,
  cantidad_minima DECIMAL(14,4) NULL,
  porcentaje DECIMAL(7,4) NOT NULL,
  vigente_desde DATETIME(3) NOT NULL,
  vigente_hasta DATETIME(3) NULL,
  activa TINYINT(1) NOT NULL DEFAULT 1,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  INDEX ix_ven_regla_descuento_empresa_id_tipo_activa_vigente_desde (empresa_id, tipo, activa, vigente_desde),
  INDEX ix_ven_regla_descuento_empresa_id_concepto_id (empresa_id, concepto_id),
  INDEX ix_ven_regla_descuento_empresa_id_categoria_id (empresa_id, categoria_id),
  INDEX ix_ven_regla_descuento_creado_por (creado_por),
  INDEX ix_ven_regla_descuento_actualizado_por (actualizado_por),
  CONSTRAINT fk_ven_regla_descuento_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_regla_descuento_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_ven_regla_descuento_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ven_regla_descuento_tipo CHECK (tipo IN ('producto', 'categoria', 'volumen', 'promocion')),
  CONSTRAINT ck_ven_regla_descuento_nombre CHECK (CHAR_LENGTH(TRIM(nombre)) > 0),
  CONSTRAINT ck_ven_regla_descuento_porcentaje CHECK (porcentaje > 0 AND porcentaje <= 100),
  CONSTRAINT ck_ven_regla_descuento_vigencia CHECK (vigente_hasta IS NULL OR vigente_hasta >= vigente_desde),
  CONSTRAINT ck_ven_regla_descuento_cantidad_minima CHECK (cantidad_minima IS NULL OR (tipo = 'volumen' AND cantidad_minima > 0)),
  CONSTRAINT ck_ven_regla_descuento_alcance CHECK (
    (tipo = 'producto' AND concepto_id IS NOT NULL AND categoria_id IS NULL)
    OR (tipo = 'categoria' AND categoria_id IS NOT NULL AND concepto_id IS NULL)
    OR (tipo = 'volumen' AND cantidad_minima IS NOT NULL AND (concepto_id IS NULL OR categoria_id IS NULL))
    OR (tipo = 'promocion' AND (concepto_id IS NULL OR categoria_id IS NULL))),
  CONSTRAINT ck_ven_regla_descuento_activa CHECK (activa IN (0, 1)),
  CONSTRAINT ck_ven_regla_descuento_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Parametros de VEN (SPEC-VEN-001 §6.1, duda T5). Vacios por omision: el almacen de la venta de mostrador (duda N5) y la lista de precios de
-- quien no tiene una propia son datos del negocio. Sin almacen, vender algo con existencias responde ven.almacen.no_definido; sin lista,
-- ven.precio.sin_precio.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10201'), 'ven.almacen_venta', 'ven',
   'Identificador del almacen del que sale la venta de mostrador cuando la linea no indica uno. Vacio por omision.', 'texto', NULL, NULL, NULL, 'sucursal', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10202'), 'ven.lista_precio_por_omision', 'ven',
   'Identificador de la lista de precios de los clientes que no tienen una propia. Vacio por omision.', 'texto', NULL, NULL, NULL, 'empresa,sucursal', '', UTC_TIMESTAMP(3));

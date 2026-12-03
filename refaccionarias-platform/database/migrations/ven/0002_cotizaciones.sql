-- ven/0002: cotizaciones y sus lineas con la copia de lo cotizado (SPEC-VEN-002 §4 y §5.1, IT-047; DEC-133, DEC-135, DEC-139, DEC-142, DEC-147).
-- Mismas convenciones que ven/0001: identificador BINARY(16) generado por la terminal (cotizacionId, lineaId), fechas DATETIME(3) en hora
-- universal, sin borrado fisico de la cotizacion, llave foranea con su indice, y lo ajeno (cliente, unidad, concepto, lista, motivo, autorizacion)
-- como identificador o copia, sin llave foranea. Las conversiones no tienen tabla: son los ven_documento cuyo origen es la cotizacion (origen_tipo
-- 'ven.cotizacion'); el documento guarda la linea de origen en ven_documento_linea.origen_linea_id. La serie de folios es ven.cotizacion (CORE).
-- vigente_hasta es el ultimo dia vigente, inclusive, en la zona de la empresa. huella es la del contenido con que se creo: repetir el
-- cotizacionId con el mismo contenido devuelve la misma cotizacion; con otro, 409.

CREATE TABLE ven_cotizacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  folio_serie VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  folio_numero BIGINT NOT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  cliente_id BINARY(16) NOT NULL,
  cliente_nombre VARCHAR(200) NOT NULL,
  unidad_id BINARY(16) NULL,
  estado VARCHAR(20) NOT NULL DEFAULT 'abierta',
  vigente_hasta DATE NOT NULL,
  moneda VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  precios_con_impuesto TINYINT(1) NOT NULL,
  subtotal DECIMAL(14,2) NOT NULL,
  descuento_total DECIMAL(14,2) NOT NULL,
  impuestos DECIMAL(14,2) NOT NULL,
  total DECIMAL(14,2) NOT NULL,
  perdida_motivo_id BINARY(16) NULL,
  perdida_comentario VARCHAR(300) NULL,
  observaciones TEXT NULL,
  huella CHAR(64) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_cotizacion_sucursal_id_folio_serie_folio_numero UNIQUE (sucursal_id, folio_serie, folio_numero),
  INDEX ix_ven_cotizacion_empresa_id_sucursal_id_creado_en (empresa_id, sucursal_id, creado_en, id),
  INDEX ix_ven_cotizacion_empresa_id_sucursal_id_folio (empresa_id, sucursal_id, folio),
  INDEX ix_ven_cotizacion_empresa_id_sucursal_id_cliente_id (empresa_id, sucursal_id, cliente_id, creado_en),
  INDEX ix_ven_cotizacion_empresa_id_sucursal_id_creado_por (empresa_id, sucursal_id, creado_por, creado_en, id),
  INDEX ix_ven_cotizacion_empresa_id_sucursal_id_estado_vigente_hasta (empresa_id, sucursal_id, estado, vigente_hasta, id),
  INDEX ix_ven_cotizacion_estado_vigente_hasta (estado, vigente_hasta),
  INDEX ix_ven_cotizacion_sucursal_id (sucursal_id),
  INDEX ix_ven_cotizacion_actualizado_por (actualizado_por),
  CONSTRAINT fk_ven_cotizacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_cotizacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_cotizacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_ven_cotizacion_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ven_cotizacion_estado CHECK (estado IN ('abierta', 'convertida', 'vencida', 'perdida')),
  CONSTRAINT ck_ven_cotizacion_folio_numero CHECK (folio_numero >= 1),
  CONSTRAINT ck_ven_cotizacion_precios_con_impuesto CHECK (precios_con_impuesto IN (0, 1)),
  CONSTRAINT ck_ven_cotizacion_total CHECK (total >= 0 AND total = subtotal + impuestos),
  CONSTRAINT ck_ven_cotizacion_importes CHECK (descuento_total >= 0 AND impuestos >= 0),
  CONSTRAINT ck_ven_cotizacion_perdida CHECK ((estado = 'perdida') = (perdida_motivo_id IS NOT NULL)),
  CONSTRAINT ck_ven_cotizacion_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Las mismas columnas de copia que la linea de venta, mas cantidad_convertida (lo ya vendido) y precio_manual (para volver a calcular con el mismo precio).
CREATE TABLE ven_cotizacion_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  cotizacion_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  tipo_concepto VARCHAR(20) NOT NULL,
  codigo VARCHAR(50) NOT NULL,
  descripcion VARCHAR(200) NOT NULL,
  unidad_clave VARCHAR(20) NOT NULL,
  unidad_nombre VARCHAR(200) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  cantidad_convertida DECIMAL(14,4) NOT NULL DEFAULT 0,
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
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_cotizacion_linea_cotizacion_id_numero UNIQUE (cotizacion_id, numero),
  INDEX ix_ven_cotizacion_linea_empresa_id (empresa_id),
  INDEX ix_ven_cotizacion_linea_sucursal_id (sucursal_id),
  CONSTRAINT fk_ven_cotizacion_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_cotizacion_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_cotizacion_linea_cotizacion_id FOREIGN KEY (cotizacion_id) REFERENCES ven_cotizacion (id),
  CONSTRAINT ck_ven_cotizacion_linea_tipo_concepto CHECK (tipo_concepto IN ('producto', 'servicio', 'concepto')),
  CONSTRAINT ck_ven_cotizacion_linea_descuento_tipo CHECK (descuento_tipo IN ('ninguno', 'cliente', 'producto', 'categoria', 'volumen', 'promocion', 'manual')),
  CONSTRAINT ck_ven_cotizacion_linea_descuento CHECK (descuento_porcentaje >= 0 AND descuento_porcentaje <= 100 AND descuento_monto >= 0
    AND (descuento_tipo <> 'ninguno' OR (descuento_porcentaje = 0 AND descuento_monto = 0))),
  CONSTRAINT ck_ven_cotizacion_linea_precio_manual CHECK (precio_manual IS NULL OR descuento_tipo = 'ninguno'),
  -- Lo convertido nunca pasa de lo cotizado: la base lo impide aunque dos ventas lleguen a la vez.
  CONSTRAINT ck_ven_cotizacion_linea_cantidad CHECK (cantidad > 0 AND cantidad_convertida >= 0 AND cantidad_convertida <= cantidad),
  CONSTRAINT ck_ven_cotizacion_linea_importes CHECK (precio_lista >= 0 AND precio_aplicado >= 0 AND base >= 0 AND importe >= 0),
  CONSTRAINT ck_ven_cotizacion_linea_numero CHECK (numero >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE ven_cotizacion_linea_impuesto (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  linea_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  clave VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  nombre VARCHAR(200) NOT NULL,
  tasa DECIMAL(7,4) NOT NULL,
  monto DECIMAL(18,6) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_cotizacion_linea_impuesto_linea_id_clave UNIQUE (linea_id, clave),
  INDEX ix_ven_cotizacion_linea_impuesto_empresa_id (empresa_id),
  CONSTRAINT fk_ven_cotizacion_linea_impuesto_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_cotizacion_linea_impuesto_linea_id FOREIGN KEY (linea_id) REFERENCES ven_cotizacion_linea (id),
  CONSTRAINT ck_ven_cotizacion_linea_impuesto_tasa CHECK (tasa >= 0),
  CONSTRAINT ck_ven_cotizacion_linea_impuesto_monto CHECK (monto >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- La autorizacion que amparo cada excepcion de la linea al cotizar. La venta que convierte la cotizacion la hereda (heredada = 1 en la linea de venta)
-- sin consumir otra, siempre que cliente, precio y descuento sigan siendo los cotizados.
CREATE TABLE ven_cotizacion_linea_autorizacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  linea_id BINARY(16) NOT NULL,
  accion VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  excepcion VARCHAR(20) NOT NULL,
  autorizacion_id BINARY(16) NOT NULL,
  autorizador_id BINARY(16) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_cotizacion_linea_autorizacion_linea_id_autorizacion_id UNIQUE (linea_id, autorizacion_id),
  INDEX ix_ven_cotizacion_linea_autorizacion_empresa_id (empresa_id),
  INDEX ix_ven_cotizacion_linea_autorizacion_autorizacion_id (autorizacion_id),
  CONSTRAINT fk_ven_cotizacion_linea_autorizacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_cotizacion_linea_autorizacion_linea_id FOREIGN KEY (linea_id) REFERENCES ven_cotizacion_linea (id),
  CONSTRAINT ck_ven_cotizacion_linea_autorizacion_excepcion CHECK (excepcion IN ('descuento', 'precio', 'margen'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Parametros (SPEC-VEN-002 §5.1, duda T5). La vigencia es texto porque un entero no admite el vacio por omision de CORE; se lee como entero positivo. Sin valor sembrado la vigencia: es un dato del negocio (duda N1); sin ella, cotizar responde
-- ven.cotizacion.vigencia_no_configurada y nada se inventa. Cotizar al publico en general queda apagado (duda N2).
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10203'), 'ven.cotizacion_vigencia_dias', 'ven',
   'Dias que vale una cotizacion (entero de 1 a 3650), contando el dia en que se hace como primero. Vacio por omision: sin el, no se cotiza.', 'texto', NULL, NULL, NULL, 'empresa,sucursal', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10204'), 'ven.cotizacion_publico_general', 'ven',
   'Permite cotizar al publico en general (sin nombre). Apagado por omision.', 'logico', NULL, NULL, NULL, 'empresa', 'false', UTC_TIMESTAMP(3));

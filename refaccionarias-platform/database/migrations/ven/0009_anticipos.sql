-- ven/0009: anticipos (SPEC-VEN-003 §5.1, «Anticipos»; T2; BR-VEN-012; IT-084, K9 de SPEC-TAL-001). Mismas convenciones que ven/0001 a ven/0003:
-- identificador BINARY(16) que genera la terminal (anticipoId; aplicacionId o devolucionId en las aplicaciones: la llave primaria impide repetirlo aunque
-- cambie la clave de idempotencia), fechas DATETIME(3) en hora universal. Lo ajeno (cliente, motivo, autorizacion, turno, saldo a favor de FIN) se guarda
-- como identificador o copia, sin llave foranea. El origen (origen_tipo, origen_id) es texto opaco modulo.entidad: VEN no lo interpreta.
-- Un anticipo no es una venta: no tiene folio de venta, no mueve inventario y no se factura aqui.

-- El anticipo: solo se inserta; la fila cambia unicamente su version (y actualizado_en/por) cada vez que se aplica, se regresa o se devuelve, para que
-- la terminal detecte el cambio. El saldo NO es una columna: saldo = importe - aplicado - devuelto, derivado de ven_anticipo_aplicacion.
CREATE TABLE ven_anticipo (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  folio_serie VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  folio_numero BIGINT NOT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  cliente_id BINARY(16) NOT NULL,
  cliente_nombre VARCHAR(200) NOT NULL,
  origen_tipo VARCHAR(64) COLLATE utf8mb4_bin NULL,
  origen_id BINARY(16) NULL,
  importe DECIMAL(14,2) NOT NULL,
  moneda VARCHAR(3) NOT NULL,
  motivo_id BINARY(16) NULL,
  turno_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_ven_anticipo_sucursal_id_folio_serie_folio_numero UNIQUE (sucursal_id, folio_serie, folio_numero),
  INDEX ix_ven_anticipo_empresa_id_sucursal_id_cliente_id_creado_en (empresa_id, sucursal_id, cliente_id, creado_en),
  INDEX ix_ven_anticipo_empresa_id_sucursal_id_origen_tipo_origen_id (empresa_id, sucursal_id, origen_tipo, origen_id),
  INDEX ix_ven_anticipo_empresa_id_sucursal_id_folio (empresa_id, sucursal_id, folio),
  INDEX ix_ven_anticipo_sucursal_id (sucursal_id),
  INDEX ix_ven_anticipo_creado_por (creado_por),
  INDEX ix_ven_anticipo_actualizado_por (actualizado_por),
  CONSTRAINT fk_ven_anticipo_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_anticipo_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_anticipo_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_ven_anticipo_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ven_anticipo_importe CHECK (importe > 0),
  CONSTRAINT ck_ven_anticipo_origen CHECK ((origen_tipo IS NULL) = (origen_id IS NULL))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Movimientos del anticipo, solo de insercion (BR-CORE-005): tipo 'aplicacion' (a un documento) o 'devolucion' (al cliente, en dinero de caja o a saldo a favor).
-- Una aplicacion que se revierte al cancelar o devolver el documento es otra fila 'aplicacion' con compensa_a_id (la reversa) y el origen que la causo.
-- aplicado = suma de aplicaciones sin compensa_a_id - suma de reversas; devuelto = suma de devoluciones.
CREATE TABLE ven_anticipo_aplicacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  anticipo_id BINARY(16) NOT NULL,
  tipo VARCHAR(20) NOT NULL,
  documento_id BINARY(16) NULL,
  importe DECIMAL(14,2) NOT NULL,
  compensa_a_id BINARY(16) NULL,
  origen_tipo VARCHAR(64) COLLATE utf8mb4_bin NULL,
  origen_id BINARY(16) NULL,
  importe_reembolsado DECIMAL(14,2) NOT NULL DEFAULT 0,
  saldo_favor_id BINARY(16) NULL,
  motivo_id BINARY(16) NULL,
  autorizacion_id BINARY(16) NULL,
  turno_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  INDEX ix_ven_anticipo_aplicacion_anticipo_id_creado_en (anticipo_id, creado_en),
  INDEX ix_ven_anticipo_aplicacion_documento_id (documento_id),
  INDEX ix_ven_anticipo_aplicacion_compensa_a_id (compensa_a_id),
  INDEX ix_ven_anticipo_aplicacion_empresa_id (empresa_id),
  INDEX ix_ven_anticipo_aplicacion_sucursal_id (sucursal_id),
  INDEX ix_ven_anticipo_aplicacion_creado_por (creado_por),
  CONSTRAINT fk_ven_anticipo_aplicacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_ven_anticipo_aplicacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_ven_anticipo_aplicacion_anticipo_id FOREIGN KEY (anticipo_id) REFERENCES ven_anticipo (id),
  CONSTRAINT fk_ven_anticipo_aplicacion_documento_id FOREIGN KEY (documento_id) REFERENCES ven_documento (id),
  CONSTRAINT fk_ven_anticipo_aplicacion_compensa_a_id FOREIGN KEY (compensa_a_id) REFERENCES ven_anticipo_aplicacion (id),
  CONSTRAINT fk_ven_anticipo_aplicacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_ven_anticipo_aplicacion_tipo CHECK (tipo IN ('aplicacion', 'devolucion')),
  CONSTRAINT ck_ven_anticipo_aplicacion_forma CHECK ((tipo = 'aplicacion' AND documento_id IS NOT NULL) OR (tipo = 'devolucion' AND documento_id IS NULL AND compensa_a_id IS NULL)),
  CONSTRAINT ck_ven_anticipo_aplicacion_importes CHECK (importe > 0 AND importe_reembolsado >= 0 AND importe_reembolsado <= importe)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

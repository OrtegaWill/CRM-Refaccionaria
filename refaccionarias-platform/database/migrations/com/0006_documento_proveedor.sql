-- com/0006: documento del proveedor (SPEC-COM-002 §4 y §5.4, IT-408; FR-FIN-007 lado COM; DN-09 a DN-14, DN-16, DN-23). La factura liga recepciones y la nota de credito liga devoluciones;
-- subtotal e impuestos son lo que dice el documento (el sistema no calcula impuestos, DN-10) y total = subtotal + impuestos. Solo MXN. importe_referencia es lo recibido (menos correcciones) o lo
-- devuelto a costo de compra al capturar; diferencia = subtotal - importe_referencia y, fuera de la tolerancia, lleva la autorizacion que la respaldo (autorizacion_id es opaco, de CORE).
-- por_pagar_id es opaco (de FIN, sin llave foranea): nulo si FIN estaba deshabilitado al registrar. Estado: vigente o cancelado; un documento cancelado no se borra ni se edita.
-- La unicidad (empresa, proveedor, tipo, folio) vale solo entre los vigentes: folio_vigente es una columna generada que queda NULL al cancelar (dos NULL no chocan en MySQL).
-- Cada origen (recepcion o devolucion) esta en un solo documento vigente (DN-12, RP-COM-04): vigente es 1 mientras el documento lo este y NULL al cancelar; la llave unica (origen_tipo, origen_id, vigente) lo impone.
-- Sin llaves foraneas a recepcion ni devolucion: origen_id apunta a una u otra segun origen_tipo. Sin datos del negocio: la tolerancia nace en 0 (vacio = 0, DN-11) y ningun motivo se siembra (DN-07).

CREATE TABLE com_documento_proveedor (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  tipo VARCHAR(12) NOT NULL,
  proveedor_id BINARY(16) NOT NULL,
  folio_proveedor VARCHAR(50) COLLATE utf8mb4_bin NOT NULL,
  fecha_documento DATE NOT NULL,
  vence DATE NULL,
  subtotal DECIMAL(14,2) NOT NULL,
  impuestos DECIMAL(14,2) NOT NULL,
  total DECIMAL(14,2) NOT NULL,
  importe_referencia DECIMAL(14,2) NOT NULL,
  diferencia DECIMAL(14,2) NOT NULL,
  moneda CHAR(3) NOT NULL DEFAULT 'MXN',
  observaciones TEXT NULL,
  autorizacion_id BINARY(16) NULL,
  por_pagar_id BINARY(16) NULL,
  estado VARCHAR(10) NOT NULL DEFAULT 'vigente',
  motivo_id BINARY(16) NULL,
  motivo VARCHAR(300) NULL,
  folio_vigente VARCHAR(50) COLLATE utf8mb4_bin GENERATED ALWAYS AS (CASE WHEN estado = 'vigente' THEN folio_proveedor ELSE NULL END) STORED,
  huella CHAR(64) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_com_documento_proveedor_empresa_id_proveedor_id_tipo_folio_vigente UNIQUE (empresa_id, proveedor_id, tipo, folio_vigente),
  INDEX ix_com_documento_proveedor_empresa_id (empresa_id),
  INDEX ix_com_documento_proveedor_sucursal_id (sucursal_id),
  INDEX ix_com_documento_proveedor_empresa_id_sucursal_id_creado_en_id (empresa_id, sucursal_id, creado_en, id),
  INDEX ix_com_documento_proveedor_proveedor_id (proveedor_id),
  INDEX ix_com_documento_proveedor_autorizacion_id (autorizacion_id),
  INDEX ix_com_documento_proveedor_creado_por (creado_por),
  INDEX ix_com_documento_proveedor_actualizado_por (actualizado_por),
  CONSTRAINT fk_com_documento_proveedor_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_com_documento_proveedor_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_com_documento_proveedor_proveedor_id FOREIGN KEY (proveedor_id) REFERENCES ter_tercero (id),
  CONSTRAINT fk_com_documento_proveedor_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_com_documento_proveedor_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_com_documento_proveedor_tipo CHECK (tipo IN ('factura', 'notaCredito')),
  CONSTRAINT ck_com_documento_proveedor_estado CHECK (estado IN ('vigente', 'cancelado')),
  CONSTRAINT ck_com_documento_proveedor_total CHECK (total = subtotal + impuestos),
  CONSTRAINT ck_com_documento_proveedor_vence CHECK ((tipo = 'factura' AND vence IS NOT NULL) OR (tipo = 'notaCredito' AND vence IS NULL)),
  CONSTRAINT ck_com_documento_proveedor_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE com_documento_proveedor_origen (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  documento_id BINARY(16) NOT NULL,
  origen_tipo VARCHAR(20) NOT NULL,
  origen_id BINARY(16) NOT NULL,
  importe_referencia DECIMAL(14,2) NOT NULL,
  vigente TINYINT NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_com_documento_proveedor_origen_origen_tipo_origen_id_vigente UNIQUE (origen_tipo, origen_id, vigente),
  INDEX ix_com_documento_proveedor_origen_empresa_id (empresa_id),
  INDEX ix_com_documento_proveedor_origen_sucursal_id (sucursal_id),
  INDEX ix_com_documento_proveedor_origen_documento_id (documento_id),
  CONSTRAINT fk_com_documento_proveedor_origen_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_com_documento_proveedor_origen_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_com_documento_proveedor_origen_documento_id FOREIGN KEY (documento_id) REFERENCES com_documento_proveedor (id),
  CONSTRAINT ck_com_documento_proveedor_origen_tipo CHECK (origen_tipo IN ('com.recepcion', 'com.devolucion')),
  CONSTRAINT ck_com_documento_proveedor_origen_vigente CHECK (vigente IS NULL OR vigente = 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Parametro de la sucursal: tolerancia, en importe, de la diferencia entre el subtotal del documento y lo recibido o devuelto. Vacio es 0 (DN-11): toda diferencia pide autorizacion.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c30004'), 'com.tolerancia_documento_proveedor', 'com',
   'Importe, sin impuestos, que puede diferir el subtotal del documento del proveedor de lo recibido o devuelto sin pedir autorizacion (RP-COM-05). Cero: toda diferencia pide autorizacion.', 'decimal', NULL, 0, NULL, 'sucursal', '0', UTC_TIMESTAMP(3));

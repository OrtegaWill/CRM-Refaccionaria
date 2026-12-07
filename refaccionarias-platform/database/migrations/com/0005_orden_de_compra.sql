-- com/0005: orden de compra (SPEC-COM-002 §4 y §5.3, IT-404; BR-COM-004; DN-02, DN-03, DN-08, DN-23). Una orden es lo que el comprador pide a un proveedor, con costos sin IVA (DEC-133) y solo MXN.
-- Estados guardados: borrador, autorizada, enviada, cancelada, cerrada. La recepcion NO se guarda en la orden: se deriva de su compra (com_compra.orden_id). La orden no mueve inventario: al enviarla nace una compra
-- `registrada` y la recepcion es la de SPEC-COM-001 sin cambios (T1). Cambio a una tabla de E1: com_compra.documento_proveedor admite NULL solo cuando la compra viene de una orden (ck_com_compra_documento_u_orden);
-- documento_vigente (columna generada) queda NULL con documento NULL y la llave unica (sucursal, proveedor, documento_vigente) no choca con varias NULL.
-- autorizacion_id es opaco (de CORE, sin llave foranea, como com_recepcion). huella_autorizada es la huella de lo que se autorizo (orden, version, proveedor, lineas e importe): una orden que cambia vuelve a
-- borrador y pierde autorizacion_id, huella_autorizada, autorizado_por y autorizado_en (RP-COM-02). autorizado_por es quien la autorizo: la autoriza el propio usuario si el importe cabe en su limite de
-- com.compra.autorizar, o quien resolvio la autorizacion de CORE si no. requisicion_linea_id y cotizacion_linea_id no llevan llave foranea (cambiar una requisicion reemplaza sus lineas, com/0003).
-- Mismas convenciones que com/0001. huella es el SHA-256 de lo que la terminal envio. La serie de folio com.orden la crea CORE. Sin datos del negocio: ningun motivo se siembra (DN-07).

CREATE TABLE com_orden (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  folio_serie VARCHAR(20) NOT NULL,
  folio_numero BIGINT NOT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  proveedor_id BINARY(16) NOT NULL,
  cotizacion_id BINARY(16) NULL,
  almacen_id BINARY(16) NULL,
  fecha_entrega_esperada DATE NULL,
  observaciones TEXT NULL,
  importe_total DECIMAL(14,2) NOT NULL,
  moneda CHAR(3) NOT NULL DEFAULT 'MXN',
  estado VARCHAR(10) NOT NULL DEFAULT 'borrador',
  autorizacion_id BINARY(16) NULL,
  huella_autorizada CHAR(64) NULL,
  autorizado_por BINARY(16) NULL,
  autorizado_en DATETIME(3) NULL,
  compra_id BINARY(16) NULL,
  motivo_id BINARY(16) NULL,
  motivo VARCHAR(300) NULL,
  huella CHAR(64) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_com_orden_sucursal_id_folio UNIQUE (sucursal_id, folio),
  CONSTRAINT uq_com_orden_compra_id UNIQUE (compra_id),
  INDEX ix_com_orden_empresa_id (empresa_id),
  INDEX ix_com_orden_sucursal_id (sucursal_id),
  INDEX ix_com_orden_empresa_id_sucursal_id_creado_en_id (empresa_id, sucursal_id, creado_en, id),
  INDEX ix_com_orden_empresa_id_sucursal_id_estado_creado_en (empresa_id, sucursal_id, estado, creado_en),
  INDEX ix_com_orden_empresa_id_sucursal_id_proveedor_id_creado_en (empresa_id, sucursal_id, proveedor_id, creado_en, id),
  INDEX ix_com_orden_cotizacion_id (cotizacion_id),
  INDEX ix_com_orden_almacen_id (almacen_id),
  INDEX ix_com_orden_autorizacion_id (autorizacion_id),
  INDEX ix_com_orden_autorizado_por (autorizado_por),
  INDEX ix_com_orden_creado_por (creado_por),
  INDEX ix_com_orden_actualizado_por (actualizado_por),
  CONSTRAINT fk_com_orden_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_com_orden_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_com_orden_proveedor_id FOREIGN KEY (proveedor_id) REFERENCES ter_tercero (id),
  CONSTRAINT fk_com_orden_cotizacion_id FOREIGN KEY (cotizacion_id) REFERENCES com_cotizacion_proveedor (id),
  CONSTRAINT fk_com_orden_compra_id FOREIGN KEY (compra_id) REFERENCES com_compra (id),
  CONSTRAINT fk_com_orden_autorizado_por FOREIGN KEY (autorizado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_com_orden_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_com_orden_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_com_orden_estado CHECK (estado IN ('borrador', 'autorizada', 'enviada', 'cancelada', 'cerrada')),
  CONSTRAINT ck_com_orden_importe_total CHECK (importe_total >= 0),
  CONSTRAINT ck_com_orden_folio_numero CHECK (folio_numero >= 1),
  CONSTRAINT ck_com_orden_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE com_orden_linea (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  orden_id BINARY(16) NOT NULL,
  orden SMALLINT NOT NULL,
  concepto_id BINARY(16) NOT NULL,
  cantidad DECIMAL(14,4) NOT NULL,
  costo_unitario DECIMAL(14,4) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  requisicion_linea_id BINARY(16) NULL,
  cotizacion_linea_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_com_orden_linea_orden_id_orden UNIQUE (orden_id, orden),
  INDEX ix_com_orden_linea_empresa_id (empresa_id),
  INDEX ix_com_orden_linea_sucursal_id (sucursal_id),
  INDEX ix_com_orden_linea_concepto_id (concepto_id),
  INDEX ix_com_orden_linea_requisicion_linea_id (requisicion_linea_id),
  INDEX ix_com_orden_linea_cotizacion_linea_id (cotizacion_linea_id),
  CONSTRAINT fk_com_orden_linea_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_com_orden_linea_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_com_orden_linea_orden_id FOREIGN KEY (orden_id) REFERENCES com_orden (id),
  CONSTRAINT fk_com_orden_linea_concepto_id FOREIGN KEY (concepto_id) REFERENCES cat_concepto (id),
  CONSTRAINT ck_com_orden_linea_cantidad CHECK (cantidad > 0),
  CONSTRAINT ck_com_orden_linea_costo_unitario CHECK (costo_unitario >= 0),
  CONSTRAINT ck_com_orden_linea_importe CHECK (importe >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- La compra que nace de una orden (T1): sin documento del proveedor (la remision o factura llega despues, SPEC-COM-002 §5.4) y ligada a su orden.
-- orden_id sin llave foranea hacia com_orden para no cerrar un ciclo entre las dos tablas (com_orden.compra_id ya apunta a la compra); la unicidad evita dos compras de la misma orden.
ALTER TABLE com_compra
  ADD COLUMN orden_id BINARY(16) NULL AFTER huella,
  MODIFY COLUMN documento_proveedor VARCHAR(50) NULL,
  ADD CONSTRAINT uq_com_compra_orden_id UNIQUE (orden_id),
  ADD CONSTRAINT ck_com_compra_documento_u_orden CHECK (documento_proveedor IS NOT NULL OR orden_id IS NOT NULL);

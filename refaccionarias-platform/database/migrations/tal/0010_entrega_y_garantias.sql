-- tal/0010: entrega de la unidad y garantias (SPEC-TAL-004 §6.1 puntos 3, 8 y 10; SPEC-TAL-001 OC-19; IT-553).
-- Mismas convenciones que tal/0001 a 0009. Las dos tablas son de solo insercion. tal_entrega: una por orden (uq), aceptacion por archivo o motivo (uno de los dos),
-- y solo con_saldo lleva saldo y autorizacion. tal_garantia: una por linea, con al menos un limite (fecha o uso). Lo ajeno (archivo, autorizacion, unidad) va sin llave foranea.
-- Siembra los cuatro parametros de garantia de la empresa, vacios por omision (N2): sin ellos la pantalla no propone nada.

CREATE TABLE tal_entrega (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  orden_id BINARY(16) NOT NULL,
  lectura_uso_salida DECIMAL(14,4) NULL,
  recibio_nombre VARCHAR(200) NOT NULL,
  aceptacion_archivo_id BINARY(16) NULL,
  sin_aceptacion_motivo VARCHAR(300) NULL,
  condicion_pago VARCHAR(20) NOT NULL,
  saldo_al_entregar DECIMAL(14,2) NOT NULL DEFAULT 0,
  autorizacion_saldo_id BINARY(16) NULL,
  entrego_id BINARY(16) NOT NULL,
  momento DATETIME(3) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_tal_entrega_orden_id UNIQUE (orden_id),
  INDEX ix_tal_entrega_empresa_id (empresa_id),
  INDEX ix_tal_entrega_sucursal_id (sucursal_id),
  INDEX ix_tal_entrega_entrego_id (entrego_id),
  CONSTRAINT fk_tal_entrega_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_entrega_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_entrega_orden_id FOREIGN KEY (orden_id) REFERENCES tal_orden (id),
  CONSTRAINT fk_tal_entrega_entrego_id FOREIGN KEY (entrego_id) REFERENCES core_usuario (id),
  CONSTRAINT ck_tal_entrega_lectura CHECK (lectura_uso_salida IS NULL OR lectura_uso_salida >= 0),
  CONSTRAINT ck_tal_entrega_aceptacion CHECK ((aceptacion_archivo_id IS NULL) <> (sin_aceptacion_motivo IS NULL)),
  CONSTRAINT ck_tal_entrega_condicion_pago CHECK (condicion_pago IN ('sin_cobro', 'pagado', 'credito', 'con_saldo')),
  CONSTRAINT ck_tal_entrega_saldo CHECK (
    (condicion_pago = 'con_saldo' AND saldo_al_entregar > 0 AND autorizacion_saldo_id IS NOT NULL)
    OR (condicion_pago <> 'con_saldo' AND saldo_al_entregar = 0)),
  CONSTRAINT ck_tal_entrega_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE tal_garantia (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  orden_id BINARY(16) NOT NULL,
  orden_linea_id BINARY(16) NOT NULL,
  unidad_id BINARY(16) NOT NULL,
  tipo VARCHAR(20) NOT NULL,
  desde DATE NOT NULL,
  vigente_hasta_fecha DATE NULL,
  uso_inicial DECIMAL(14,4) NULL,
  vigente_hasta_uso DECIMAL(14,4) NULL,
  condiciones VARCHAR(1000) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_tal_garantia_orden_linea_id UNIQUE (orden_linea_id),
  INDEX ix_tal_garantia_empresa_id_unidad_id_vigente_hasta_fecha (empresa_id, unidad_id, vigente_hasta_fecha),
  INDEX ix_tal_garantia_orden_id (orden_id),
  INDEX ix_tal_garantia_sucursal_id (sucursal_id),
  CONSTRAINT fk_tal_garantia_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_tal_garantia_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_tal_garantia_orden_id FOREIGN KEY (orden_id) REFERENCES tal_orden (id),
  CONSTRAINT fk_tal_garantia_orden_linea_id FOREIGN KEY (orden_linea_id) REFERENCES tal_orden_linea (id),
  CONSTRAINT ck_tal_garantia_tipo CHECK (tipo IN ('mano_obra', 'refaccion')),
  CONSTRAINT ck_tal_garantia_limite CHECK (vigente_hasta_fecha IS NOT NULL OR vigente_hasta_uso IS NOT NULL),
  CONSTRAINT ck_tal_garantia_uso CHECK ((vigente_hasta_uso IS NULL) = (uso_inicial IS NULL)),
  CONSTRAINT ck_tal_garantia_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f30009'), 'tal.garantia_mano_obra_dias', 'tal',
   'Dias de garantia que se proponen para la mano de obra al entregar (el dia final cuenta). Vacio por omision: no se propone nada.', 'texto', NULL, NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f3000a'), 'tal.garantia_mano_obra_uso', 'tal',
   'Uso (kilometros u horas) de garantia que se propone para la mano de obra, sumado a la lectura de salida. Vacio por omision.', 'texto', NULL, NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f3000b'), 'tal.garantia_refaccion_dias', 'tal',
   'Dias de garantia que se proponen para las refacciones al entregar (el dia final cuenta). Vacio por omision: no se propone nada.', 'texto', NULL, NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000f3000c'), 'tal.garantia_refaccion_uso', 'tal',
   'Uso (kilometros u horas) de garantia que se propone para las refacciones, sumado a la lectura de salida. Vacio por omision.', 'texto', NULL, NULL, NULL, 'empresa', '', UTC_TIMESTAMP(3));

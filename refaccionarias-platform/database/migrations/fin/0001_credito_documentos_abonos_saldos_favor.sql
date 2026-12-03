-- fin/0001: linea de credito, documentos por cobrar, abonos, libro de aplicaciones y saldos a favor (SPEC-FIN-001, IT-043; DEC-132, DEC-133, DEC-135,
-- DEC-143, DEC-145, SC-016). Mismas convenciones que inv/0001: identificador BINARY(16) con UUID version 7, fechas DATETIME(3) en hora universal,
-- fechas de calendario DATE (fecha local de la sucursal), dispositivo_id sin llave foranea, llave foranea con su indice. El credito y los saldos a favor
-- son de la empresa (BR-FIN-001); los documentos por cobrar, abonos y aplicaciones llevan ademas la sucursal que los origino.
-- Solo se actualizan los saldos derivados y el estado, dentro de la transaccion que mueve el libro; el libro de aplicaciones solo se inserta.
-- La linea de credito no tiene valores iniciales: limite y plazo los asigna una persona (duda N1). No hay semilla de motivos (duda N5).

-- Una linea por cliente para toda la empresa (BR-FIN-001). Su fila es el bloqueo que serializa las ventas a credito de un cliente. bloqueo_vencido recuerda
-- si la tarea diaria ya aviso que el cliente tiene un documento vencido: fin.credito.bloqueado sale una sola vez por cambio de estado.
CREATE TABLE fin_linea_credito (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  tercero_id BINARY(16) NOT NULL,
  limite DECIMAL(14,2) NOT NULL,
  dias_plazo INT NOT NULL,
  estado VARCHAR(10) NOT NULL DEFAULT 'activa',
  bloqueo_vencido TINYINT(1) NOT NULL DEFAULT 0,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fin_linea_credito_empresa_id_tercero_id UNIQUE (empresa_id, tercero_id),
  INDEX ix_fin_linea_credito_tercero_id (tercero_id),
  INDEX ix_fin_linea_credito_creado_por (creado_por),
  INDEX ix_fin_linea_credito_actualizado_por (actualizado_por),
  CONSTRAINT fk_fin_linea_credito_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_linea_credito_tercero_id FOREIGN KEY (tercero_id) REFERENCES ter_tercero (id),
  CONSTRAINT fk_fin_linea_credito_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_fin_linea_credito_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_fin_linea_credito_limite CHECK (limite >= 0),
  CONSTRAINT ck_fin_linea_credito_dias_plazo CHECK (dias_plazo >= 0),
  CONSTRAINT ck_fin_linea_credito_estado CHECK (estado IN ('activa', 'cancelada')),
  CONSTRAINT ck_fin_linea_credito_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- folio es el texto tal como lo formo CORE al asignarlo (la longitud de la serie es configurable, DEC-143); folio_serie y folio_numero son sus partes.
-- Un documento por cobrar por documento de venta (llave unica). documento_venta_id no tiene llave foranea: FIN no conoce a VEN. saldo es derivado
-- (importe menos aplicaciones vigentes) y nunca negativo; vence se copia al vender y no se mueve despues.
CREATE TABLE fin_documento_cobrar (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  tercero_id BINARY(16) NOT NULL,
  documento_venta_id BINARY(16) NOT NULL,
  folio_serie VARCHAR(20) COLLATE utf8mb4_bin NULL,
  folio_numero BIGINT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NULL,
  fecha_documento DATE NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  saldo DECIMAL(14,2) NOT NULL,
  vence DATE NOT NULL,
  estado VARCHAR(10) NOT NULL DEFAULT 'abierto',
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fin_documento_cobrar_documento_venta_id UNIQUE (documento_venta_id),
  INDEX ix_fin_documento_cobrar_tercero_id_saldo (tercero_id, saldo),
  INDEX ix_fin_documento_cobrar_empresa_id_tercero_id_vence (empresa_id, tercero_id, vence),
  INDEX ix_fin_documento_cobrar_sucursal_id (sucursal_id),
  INDEX ix_fin_documento_cobrar_creado_por (creado_por),
  INDEX ix_fin_documento_cobrar_actualizado_por (actualizado_por),
  CONSTRAINT fk_fin_documento_cobrar_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_documento_cobrar_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_fin_documento_cobrar_tercero_id FOREIGN KEY (tercero_id) REFERENCES ter_tercero (id),
  CONSTRAINT fk_fin_documento_cobrar_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_fin_documento_cobrar_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_fin_documento_cobrar_importe CHECK (importe > 0),
  CONSTRAINT ck_fin_documento_cobrar_saldo CHECK (saldo >= 0 AND saldo <= importe),
  CONSTRAINT ck_fin_documento_cobrar_estado CHECK (estado IN ('abierto', 'saldado', 'cancelado')),
  CONSTRAINT ck_fin_documento_cobrar_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Saldo a favor del cliente (de la empresa). Registrar es idempotente por origen (llave unica). saldo es derivado; vigente o agotado se deriva
-- y no se guarda. No caduca (duda N6).
CREATE TABLE fin_saldo_favor (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  tercero_id BINARY(16) NOT NULL,
  origen_tipo VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  origen_id BINARY(16) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  saldo DECIMAL(14,2) NOT NULL,
  motivo VARCHAR(200) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fin_saldo_favor_empresa_id_origen_tipo_origen_id UNIQUE (empresa_id, origen_tipo, origen_id),
  INDEX ix_fin_saldo_favor_tercero_id_saldo_creado_en (tercero_id, saldo, creado_en),
  INDEX ix_fin_saldo_favor_creado_por (creado_por),
  INDEX ix_fin_saldo_favor_actualizado_por (actualizado_por),
  CONSTRAINT fk_fin_saldo_favor_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_saldo_favor_tercero_id FOREIGN KEY (tercero_id) REFERENCES ter_tercero (id),
  CONSTRAINT fk_fin_saldo_favor_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_fin_saldo_favor_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_fin_saldo_favor_importe CHECK (importe > 0),
  CONSTRAINT ck_fin_saldo_favor_saldo CHECK (saldo >= 0 AND saldo <= importe),
  CONSTRAINT ck_fin_saldo_favor_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Uso de un saldo a favor y su reversa (SC-016). Solo se inserta. destino_tipo y destino_id no tienen llave foranea (por ejemplo ven.documento, o
-- fin.abono cuando se retira el saldo que genero un abono revertido, DEC-143 punto 3). Una reversa por aplicacion (compensa_a_id unico).
CREATE TABLE fin_saldo_favor_aplicacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  saldo_favor_id BINARY(16) NOT NULL,
  destino_tipo VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  destino_id BINARY(16) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  compensa_a_id BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_fin_saldo_favor_aplicacion_compensa_a_id UNIQUE (compensa_a_id),
  INDEX ix_fin_saldo_favor_aplicacion_saldo_favor_id (saldo_favor_id),
  INDEX ix_fin_saldo_favor_aplicacion_destino (destino_tipo, destino_id),
  INDEX ix_fin_saldo_favor_aplicacion_empresa_id (empresa_id),
  INDEX ix_fin_saldo_favor_aplicacion_creado_por (creado_por),
  CONSTRAINT fk_fin_saldo_favor_aplicacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_saldo_favor_aplicacion_saldo_favor_id FOREIGN KEY (saldo_favor_id) REFERENCES fin_saldo_favor (id),
  CONSTRAINT fk_fin_saldo_favor_aplicacion_compensa_a_id FOREIGN KEY (compensa_a_id) REFERENCES fin_saldo_favor_aplicacion (id),
  CONSTRAINT fk_fin_saldo_favor_aplicacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_fin_saldo_favor_aplicacion_importe CHECK (importe > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Abono. id lo genera la terminal (abonoId). turno_id es opaco, de POS. Los datos de la reversa (DEC-143 punto 3 y 4) viven aqui: identificador, motivo,
-- autorizacion y fecha; reversa_id es unico, asi repetir la reversa con otro identificador no la duplica. version la exige la reversa (DEC-145 punto 5).
CREATE TABLE fin_abono (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  folio_serie VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  folio_numero BIGINT NOT NULL,
  folio VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  tercero_id BINARY(16) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  excedente_tipo VARCHAR(10) NULL,
  saldo_favor_id BINARY(16) NULL,
  estado VARCHAR(10) NOT NULL DEFAULT 'vigente',
  turno_id BINARY(16) NULL,
  observaciones VARCHAR(500) NULL,
  cambio DECIMAL(14,2) NOT NULL DEFAULT 0,
  saldo_restante_cliente DECIMAL(14,2) NOT NULL DEFAULT 0,
  reversa_id BINARY(16) NULL,
  reversa_motivo_id BINARY(16) NULL,
  reversa_autorizacion_id BINARY(16) NULL,
  revertido_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_fin_abono_sucursal_id_folio_serie_folio_numero UNIQUE (sucursal_id, folio_serie, folio_numero),
  CONSTRAINT uq_fin_abono_reversa_id UNIQUE (reversa_id),
  INDEX ix_fin_abono_tercero_id_creado_en (tercero_id, creado_en),
  INDEX ix_fin_abono_empresa_id (empresa_id),
  INDEX ix_fin_abono_saldo_favor_id (saldo_favor_id),
  INDEX ix_fin_abono_creado_por (creado_por),
  INDEX ix_fin_abono_actualizado_por (actualizado_por),
  CONSTRAINT fk_fin_abono_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_abono_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_fin_abono_tercero_id FOREIGN KEY (tercero_id) REFERENCES ter_tercero (id),
  CONSTRAINT fk_fin_abono_saldo_favor_id FOREIGN KEY (saldo_favor_id) REFERENCES fin_saldo_favor (id),
  CONSTRAINT fk_fin_abono_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_fin_abono_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_fin_abono_importe CHECK (importe > 0),
  CONSTRAINT ck_fin_abono_excedente_tipo CHECK (excedente_tipo IS NULL OR excedente_tipo IN ('saldoFavor', 'cambio')),
  CONSTRAINT ck_fin_abono_estado CHECK (estado IN ('vigente', 'revertido')),
  CONSTRAINT ck_fin_abono_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Libro de todo lo que mueve el saldo de un documento por cobrar. Solo se inserta. El importe es siempre positivo: el tipo dice el sentido (una
-- reversa suma, lo demas resta). compensa_a_id es unico: una reversa por aplicacion. origen_tipo y origen_id no tienen llave foranea.
CREATE TABLE fin_abono_aplicacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  documento_cobrar_id BINARY(16) NOT NULL,
  origen_tipo VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  origen_id BINARY(16) NOT NULL,
  tipo VARCHAR(12) NOT NULL,
  importe DECIMAL(14,2) NOT NULL,
  compensa_a_id BINARY(16) NULL,
  saldo_despues DECIMAL(14,2) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_fin_abono_aplicacion_compensa_a_id UNIQUE (compensa_a_id),
  INDEX ix_fin_abono_aplicacion_documento_cobrar_id (documento_cobrar_id),
  INDEX ix_fin_abono_aplicacion_origen (origen_tipo, origen_id),
  INDEX ix_fin_abono_aplicacion_empresa_id (empresa_id),
  INDEX ix_fin_abono_aplicacion_sucursal_id (sucursal_id),
  INDEX ix_fin_abono_aplicacion_creado_por (creado_por),
  CONSTRAINT fk_fin_abono_aplicacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_fin_abono_aplicacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_fin_abono_aplicacion_documento_cobrar_id FOREIGN KEY (documento_cobrar_id) REFERENCES fin_documento_cobrar (id),
  CONSTRAINT fk_fin_abono_aplicacion_compensa_a_id FOREIGN KEY (compensa_a_id) REFERENCES fin_abono_aplicacion (id),
  CONSTRAINT fk_fin_abono_aplicacion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_fin_abono_aplicacion_tipo CHECK (tipo IN ('abono', 'devolucion', 'cancelacion', 'saldoFavor', 'reversa')),
  CONSTRAINT ck_fin_abono_aplicacion_importe CHECK (importe > 0),
  CONSTRAINT ck_fin_abono_aplicacion_compensa CHECK ((tipo = 'reversa') = (compensa_a_id IS NOT NULL))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Verificacion diaria de saldos (como inv_verificacion): compara cada saldo derivado con la suma de su libro, detecta y reporta, nunca corrige.
CREATE TABLE fin_verificacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  iniciada_en DATETIME(3) NOT NULL,
  terminada_en DATETIME(3) NOT NULL,
  saldos_revisados INT NOT NULL,
  diferencias INT NOT NULL,
  detalle JSON NULL,
  PRIMARY KEY (id),
  INDEX ix_fin_verificacion_empresa_id_iniciada_en (empresa_id, iniciada_en),
  CONSTRAINT fk_fin_verificacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT ck_fin_verificacion_saldos_revisados CHECK (saldos_revisados >= 0),
  CONSTRAINT ck_fin_verificacion_diferencias CHECK (diferencias >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Parametro de la empresa: dias de gracia despues del vencimiento antes de bloquear (BR-FIN-002, duda N3). Sin valor del negocio se toma 0.
INSERT INTO core_parametro_definicion (id, codigo, modulo, descripcion, tipo, opciones, minimo, maximo, niveles_permitidos, valor_por_omision, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000c10301'), 'fin.dias_gracia', 'fin',
   'Dias de gracia despues del vencimiento de un documento por cobrar antes de bloquear el credito del cliente (BR-FIN-002). Cero por omision.', 'entero', NULL, 0, 365, 'empresa', '0', UTC_TIMESTAMP(3));

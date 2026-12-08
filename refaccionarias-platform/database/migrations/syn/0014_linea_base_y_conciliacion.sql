-- syn/0014: linea base «adoptar» y conciliacion diaria (SPEC-SYN-002 §6, §8.6 pasos 1 a 5, §8.10; SYN-04, IT-430; ADR-017).
-- La misma base sirve a la sucursal y al central (ADR-002): en la sucursal, syn_linea_base guarda la instantanea preparada (estado
-- preparada) y sus partes hasta que el central las acepta; en el central, la linea base que recibe (abierta) y sus partes.

-- Una linea base: la instantanea de una sucursal que ya opera, tomada con una lectura consistente. corte: ultima secuencia confirmada vista en
-- esa misma lectura; todo lo menor o igual esta en la linea base y lo demas viaja por eventos. totales: los de la sucursal por modulo
-- (JSON [{modulo, totales}]), tomados en la misma lectura. diferencias: las que dejo el cierre si no cuadro. estado: preparada (sucursal),
-- abierta (central), aceptada, rechazada o abandonada. abierta_sucursal: a lo mas una linea base preparada o abierta por sucursal.
CREATE TABLE syn_linea_base (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  epoca INT NOT NULL,
  corte BIGINT NOT NULL,
  partes INT NOT NULL,
  totales JSON NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  diferencias JSON NULL,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NOT NULL,
  cerrada_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  abierta_sucursal BINARY(16) AS (IF(estado IN ('preparada', 'abierta'), sucursal_id, NULL)) STORED,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_linea_base_abierta_sucursal UNIQUE (abierta_sucursal),
  INDEX ix_syn_linea_base_sucursal_id_estado (sucursal_id, estado),
  CONSTRAINT fk_syn_linea_base_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_linea_base_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_linea_base_estado CHECK (estado IN ('preparada', 'abierta', 'aceptada', 'rechazada', 'abandonada')),
  CONSTRAINT ck_syn_linea_base_epoca CHECK (epoca >= 1),
  CONSTRAINT ck_syn_linea_base_corte CHECK (corte >= 0),
  CONSTRAINT ck_syn_linea_base_partes CHECK (partes >= 0),
  CONSTRAINT ck_syn_linea_base_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Una parte de la linea base. numero: consecutivo global desde 1 (el de la ruta PUT); numero_modulo: el del bloque dentro de su modulo.
-- resumen: SHA-256 del contenido en UTF-8. confirmada: en la sucursal, el central ya la confirmo; en el central siempre 1. Aceptada la linea
-- base, el contenido se vacia y queda el resumen.
CREATE TABLE syn_linea_base_parte (
  linea_base_id BINARY(16) NOT NULL,
  numero INT NOT NULL,
  modulo VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  numero_modulo INT NOT NULL,
  resumen BINARY(32) NOT NULL,
  contenido LONGTEXT NOT NULL,
  confirmada TINYINT NOT NULL DEFAULT 0,
  PRIMARY KEY (linea_base_id, numero),
  CONSTRAINT fk_syn_linea_base_parte_linea_base_id FOREIGN KEY (linea_base_id) REFERENCES syn_linea_base (id),
  CONSTRAINT ck_syn_linea_base_parte_numero CHECK (numero >= 1),
  CONSTRAINT ck_syn_linea_base_parte_confirmada CHECK (confirmada IN (0, 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Conciliacion de un dia local cerrado, por modulo (§8.10). En la sucursal, lo que envio y lo que contesto el central; en el central, lo que
-- comparo. estado: cuadra, alerta (diferencia sin eventos pendientes) o repetir (diferencia con eventos pendientes de aplicar: se manda otra vez).
CREATE TABLE syn_conciliacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  dia DATE NOT NULL,
  modulo VARCHAR(40) COLLATE utf8mb4_bin NOT NULL,
  totales_sucursal JSON NOT NULL,
  totales_central JSON NULL,
  diferencia JSON NULL,
  estado VARCHAR(8) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_conciliacion_sucursal_id_dia_modulo UNIQUE (sucursal_id, dia, modulo),
  INDEX ix_syn_conciliacion_estado_sucursal_id (estado, sucursal_id),
  CONSTRAINT fk_syn_conciliacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_conciliacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_conciliacion_estado CHECK (estado IN ('cuadra', 'alerta', 'repetir'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

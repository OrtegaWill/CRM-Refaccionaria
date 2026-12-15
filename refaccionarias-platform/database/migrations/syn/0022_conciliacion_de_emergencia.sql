-- syn/0022: conciliacion minima de la emergencia y reapertura de la venta (SPEC-SYN-005 §4 y §8; ADR-015 puntos 1 y 9; IT-683).

-- Central: avance de la conciliacion de una emergencia, un renglon por paso (1 a 5, ADR-015 punto 9). estado: enCurso (empezado o esperando,
-- detalle dice que falta), completado o detenido (diferencia en la verificacion; detalle con el resultado). Se sigue desde el primer paso no
-- completado. Sin creado_por: lo escribe la tarea del central, sin usuario.
CREATE TABLE syn_emergencia_paso (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  emergencia_id BINARY(16) NOT NULL,
  paso TINYINT NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  inicio DATETIME(3) NOT NULL,
  fin DATETIME(3) NULL,
  detalle VARCHAR(500) NULL,
  creado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_emergencia_paso_emergencia_id_paso UNIQUE (emergencia_id, paso),
  INDEX ix_syn_emergencia_paso_empresa_id_sucursal_id (empresa_id, sucursal_id),
  CONSTRAINT fk_syn_emergencia_paso_emergencia_id FOREIGN KEY (emergencia_id) REFERENCES syn_emergencia (id),
  CONSTRAINT fk_syn_emergencia_paso_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_emergencia_paso_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_emergencia_paso_paso CHECK (paso BETWEEN 1 AND 5),
  CONSTRAINT ck_syn_emergencia_paso_estado CHECK (estado IN ('enCurso', 'completado', 'detenido')),
  CONSTRAINT ck_syn_emergencia_paso_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Sucursal: la orden reanudarVenta deja la fila en aplicada (aplicando es de la ficha de los aplicadores). Activa = ventaSuspendida o aplicando:
-- sigue a lo mas una activa por sucursal.
ALTER TABLE syn_emergencia_local
  DROP CHECK ck_syn_emergencia_local_estado;

ALTER TABLE syn_emergencia_local
  MODIFY COLUMN sucursal_activa BINARY(16) AS (IF(estado IN ('ventaSuspendida', 'aplicando'), sucursal_id, NULL)) STORED,
  ADD CONSTRAINT ck_syn_emergencia_local_estado CHECK (estado IN ('ventaSuspendida', 'aplicando', 'aplicada'));

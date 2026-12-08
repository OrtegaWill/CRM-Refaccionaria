-- syn/0013: aplicacion en el central y cola de revision (SPEC-SYN-002 §6, §8.3 y §8.4; SYN-03, IT-419). Solo las usa el central.

-- Una fila por operacion detenida de una sucursal (operacion_id del evento; sin operacion, el id del evento). estado: enEspera (falta una
-- referencia que otro evento traera, o va detras de otra detenida que toca lo mismo), enRevision (la resuelve una persona) o cerrada.
-- motivo: falta, detras, esperaVencida, otraEmpresa, error, version (sin cadena de conversores) o sinAplicador. detras_de: la revision que
-- la detiene (motivo detras). resolucion: aplicada o descartada. resuelto_por: usuario del portal (SYN-003); sin llave foranea, porque
-- quien resuelve en el central no tiene por que ser usuario de la empresa. La nota es obligatoria al resolver (FR-SYN-009); lo aplicado
-- solo, sin persona, cierra sin nota.
CREATE TABLE syn_revision (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  operacion_id BINARY(16) NOT NULL,
  primera_secuencia BIGINT NOT NULL,
  ultima_secuencia BIGINT NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  motivo VARCHAR(16) COLLATE utf8mb4_bin NOT NULL,
  referencia_tipo VARCHAR(80) COLLATE utf8mb4_bin NULL,
  referencia_id BINARY(16) NULL,
  detalle VARCHAR(400) NULL,
  detras_de BINARY(16) NULL,
  intentos INT NOT NULL DEFAULT 1,
  detenida_en DATETIME(3) NOT NULL,
  actualizado_en DATETIME(3) NOT NULL,
  resolucion VARCHAR(12) COLLATE utf8mb4_bin NULL,
  resuelto_por BINARY(16) NULL,
  resuelto_en DATETIME(3) NULL,
  nota VARCHAR(500) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_revision_sucursal_id_operacion_id UNIQUE (sucursal_id, operacion_id),
  INDEX ix_syn_revision_sucursal_id_estado_primera_secuencia (sucursal_id, estado, primera_secuencia),
  INDEX ix_syn_revision_empresa_id_estado (empresa_id, estado),
  CONSTRAINT fk_syn_revision_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_revision_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_revision_estado CHECK (estado IN ('enEspera', 'enRevision', 'cerrada')),
  CONSTRAINT ck_syn_revision_motivo CHECK (motivo IN ('falta', 'detras', 'esperaVencida', 'otraEmpresa', 'error', 'version', 'sinAplicador')),
  CONSTRAINT ck_syn_revision_resolucion CHECK (resolucion IS NULL OR resolucion IN ('aplicada', 'descartada')),
  CONSTRAINT ck_syn_revision_secuencias CHECK (primera_secuencia >= 1 AND ultima_secuencia >= primera_secuencia),
  CONSTRAINT ck_syn_revision_intentos CHECK (intentos >= 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- Los documentos o registros que toca cada operacion detenida (IAplicadorDeEvento.Claves, §8.3 punto 5): una operacion posterior de la
-- misma sucursal con alguna clave comun espera detras de ella; las demas siguen. Se borran al cerrar la revision.
CREATE TABLE syn_revision_clave (
  revision_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  tipo VARCHAR(80) COLLATE utf8mb4_bin NOT NULL,
  clave_id BINARY(16) NOT NULL,
  PRIMARY KEY (revision_id, tipo, clave_id),
  INDEX ix_syn_revision_clave_sucursal_id_tipo_clave_id (sucursal_id, tipo, clave_id),
  CONSTRAINT fk_syn_revision_clave_revision_id FOREIGN KEY (revision_id) REFERENCES syn_revision (id),
  CONSTRAINT fk_syn_revision_clave_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

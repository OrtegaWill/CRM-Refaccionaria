-- syn/0027 (IT-695; enmienda de administracion de PCs, «Historial de accesos»; SPEC-SYN-001 §7, SPEC-SYN-003 §6): rechazos de desafio de una PC
-- suspendida o revocada, agregados por PC, hora UTC y motivo para acotar el volumen. No cuentan como intento (el limite es de syn_desafio).
-- Sucursal: syn_pc_rechazo suma cada rechazo de la hora en la misma transaccion del desafio; publicado_en marca la hora cerrada que ya salio
-- como syn.pc.rechazada v1. Central: syn_pc_rechazo_recibido guarda cada evento una sola vez (llave = id del evento), solo insercion.

CREATE TABLE syn_pc_rechazo (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  dispositivo_id BINARY(16) NOT NULL,
  hora DATETIME(3) NOT NULL,
  motivo VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  primera DATETIME(3) NOT NULL,
  ultima DATETIME(3) NOT NULL,
  cuantas INT NOT NULL,
  publicado_en DATETIME(3) NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_pc_rechazo_dispositivo_id_hora_motivo UNIQUE (dispositivo_id, hora, motivo),
  INDEX ix_syn_pc_rechazo_sucursal_id_publicado_en_hora (sucursal_id, publicado_en, hora, id),
  CONSTRAINT fk_syn_pc_rechazo_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_pc_rechazo_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_syn_pc_rechazo_dispositivo_id FOREIGN KEY (dispositivo_id) REFERENCES syn_dispositivo (id),
  CONSTRAINT ck_syn_pc_rechazo_motivo CHECK (motivo IN ('suspendida', 'revocada')),
  CONSTRAINT ck_syn_pc_rechazo_cuantas CHECK (cuantas >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE syn_pc_rechazo_recibido (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  dispositivo_id BINARY(16) NOT NULL,
  motivo VARCHAR(20) COLLATE utf8mb4_bin NOT NULL,
  primera DATETIME(3) NOT NULL,
  ultima DATETIME(3) NOT NULL,
  cuantas INT NOT NULL,
  recibido_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  INDEX ix_syn_pc_rechazo_recibido_dispositivo (empresa_id, sucursal_id, dispositivo_id, primera, id),
  CONSTRAINT fk_syn_pc_rechazo_recibido_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_pc_rechazo_recibido_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_syn_pc_rechazo_recibido_motivo CHECK (motivo IN ('suspendida', 'revocada')),
  CONSTRAINT ck_syn_pc_rechazo_recibido_cuantas CHECK (cuantas >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

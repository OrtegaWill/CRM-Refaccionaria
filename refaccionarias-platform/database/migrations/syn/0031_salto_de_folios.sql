-- syn/0031 (IT-1324; DEC-346 y DEC-348; SC-040; SPEC-SYN-002 §8.9 punto 4): el salto de folios de una restauracion se firma ANTES de hacerse (BR-CORE-004).
-- El comando aplicar-recuperacion no tiene sesion: aqui deja el salto propuesto (series y rangos exactos) y aqui encuentra la firma que dio una persona de la
-- sucursal. Una propuesta no se edita en sus series: si el salto cambia, queda 'sustituido' y nace otra. Sin borrados. Solo la usa la sucursal.
-- autorizacion_id sin llave foranea, como el resto de referencias a core_autorizacion (diccionario-datos.md).
-- Una sola propuesta abierta por sucursal: la columna generada es nula al cerrarse y en MySQL dos nulos no chocan.
-- Reversa manual (fuera de esta carpeta): database/reversas/syn/0031_salto_de_folios.reversa.sql.

CREATE TABLE syn_salto_folios (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  enlace_id BINARY(16) NOT NULL,
  epoca INT NOT NULL,
  series JSON NOT NULL,
  total_folios BIGINT NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  solicitante_id BINARY(16) NULL,
  autorizacion_id BINARY(16) NULL,
  firmado_en DATETIME(3) NULL,
  usado_en DATETIME(3) NULL,
  operador VARCHAR(100) NULL,
  motivo_operador VARCHAR(500) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL,
  abierta_sucursal_id BINARY(16) GENERATED ALWAYS AS (CASE WHEN estado IN ('pendiente', 'firmado') THEN sucursal_id ELSE NULL END) VIRTUAL,
  PRIMARY KEY (id),
  CONSTRAINT uq_syn_salto_folios_abierta_sucursal_id UNIQUE (abierta_sucursal_id),
  INDEX ix_syn_salto_folios_empresa_id_sucursal_id_creado_en (empresa_id, sucursal_id, creado_en, id),
  CONSTRAINT fk_syn_salto_folios_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_syn_salto_folios_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_syn_salto_folios_enlace_id FOREIGN KEY (enlace_id) REFERENCES syn_enlace (id),
  CONSTRAINT fk_syn_salto_folios_solicitante_id FOREIGN KEY (solicitante_id) REFERENCES core_usuario (id),
  CONSTRAINT ck_syn_salto_folios_estado CHECK (estado IN ('pendiente', 'firmado', 'usado', 'sustituido')),
  CONSTRAINT ck_syn_salto_folios_firma CHECK (estado NOT IN ('firmado', 'usado') OR (autorizacion_id IS NOT NULL AND solicitante_id IS NOT NULL AND firmado_en IS NOT NULL)),
  CONSTRAINT ck_syn_salto_folios_total_folios CHECK (total_folios >= 1),
  CONSTRAINT ck_syn_salto_folios_epoca CHECK (epoca >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

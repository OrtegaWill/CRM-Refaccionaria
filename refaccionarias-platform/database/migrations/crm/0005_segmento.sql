-- crm/0005: segmentos de CRM (SPEC-CRM-002 §4 y §6 punto 6, IT-437; DEC-238).
-- Guarda criterios, no resultados: la lista de terceros se calcula al consultar. «criterios» es un JSON con esquema versionado (campo "version"); la aplicacion lo valida y
-- lo guarda en forma canonica. Los segmentos son de la empresa (no de sucursal). Sin datos sembrados. La fila no se borra.

CREATE TABLE crm_segmento (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  nombre VARCHAR(120) NOT NULL,
  criterios JSON NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NOT NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (id),
  UNIQUE KEY ux_crm_segmento_nombre (empresa_id, nombre),
  INDEX ix_crm_segmento_creado_por (creado_por),
  INDEX ix_crm_segmento_actualizado_por (actualizado_por),
  CONSTRAINT fk_crm_segmento_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_crm_segmento_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_crm_segmento_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_crm_segmento_criterios CHECK (JSON_VALID(criterios) AND JSON_TYPE(criterios) = 'OBJECT'),
  CONSTRAINT ck_crm_segmento_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

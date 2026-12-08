-- crm/0004: datos comerciales del prospecto (SPEC-CRM-002 §4, IT-425; DEC-238).
-- Mismas convenciones de modelo-fisico.md. El prospecto es un tercero con el rol «prospecto» (ter_tercero_rol, de TER); aqui solo se guarda lo que es de CRM: origen, interes y
-- calificacion, y cuando se convirtio en cliente. Una fila por tercero. No hay datos sembrados: la lista de origenes y la escala de calificacion son pendiente de dato (§12).
-- sucursal_id es la sucursal donde se registro (la visibilidad por sucursal de SPEC-CRM-002 §9); la fila no se borra.

CREATE TABLE crm_prospecto_dato (
  tercero_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  origen VARCHAR(80) NULL,
  interes VARCHAR(500) NULL,
  calificacion VARCHAR(40) NULL,
  convertido_en DATETIME(3) NULL,
  convertido_por BINARY(16) NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NOT NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (tercero_id),
  INDEX ix_crm_prospecto_dato_sucursal (empresa_id, sucursal_id, convertido_en, creado_en),
  INDEX ix_crm_prospecto_dato_creado_por (creado_por),
  INDEX ix_crm_prospecto_dato_convertido_por (convertido_por),
  INDEX ix_crm_prospecto_dato_actualizado_por (actualizado_por),
  INDEX ix_crm_prospecto_dato_sucursal_id (sucursal_id),
  CONSTRAINT fk_crm_prospecto_dato_tercero_id FOREIGN KEY (tercero_id) REFERENCES ter_tercero (id),
  CONSTRAINT fk_crm_prospecto_dato_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_crm_prospecto_dato_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_crm_prospecto_dato_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_crm_prospecto_dato_convertido_por FOREIGN KEY (convertido_por) REFERENCES core_usuario (id),
  CONSTRAINT fk_crm_prospecto_dato_actualizado_por FOREIGN KEY (actualizado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_crm_prospecto_dato_convertido CHECK ((convertido_en IS NULL) = (convertido_por IS NULL)),
  CONSTRAINT ck_crm_prospecto_dato_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- core/0031: marca de adopción de la sucursal que ya operaba (IT-727c, DEC-348, SC-041). Solo se llena en el central, al adoptar en el portal.
-- Solo inserción: la cuenta de operar no tiene UPDATE ni DELETE. Una por organización (D-2 y D-4: se adopta una sola sucursal) y una por sucursal.
-- Que la línea base siga pendiente no se guarda aquí: se deriva de la línea base que acepta SYN.
CREATE TABLE core_adopcion (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  resumen CHAR(64) COLLATE utf8mb4_bin NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NOT NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_adopcion_organizacion_id UNIQUE (organizacion_id),
  CONSTRAINT uq_core_adopcion_sucursal_id UNIQUE (sucursal_id),
  CONSTRAINT fk_core_adopcion_organizacion_id FOREIGN KEY (organizacion_id) REFERENCES core_organizacion (id),
  CONSTRAINT fk_core_adopcion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_adopcion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_core_adopcion_creado_por FOREIGN KEY (creado_por) REFERENCES core_usuario (id),
  CONSTRAINT ck_core_adopcion_resumen CHECK (CHAR_LENGTH(resumen) = 64)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

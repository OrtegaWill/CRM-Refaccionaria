-- core/0028: historial de accesos de las PCs en el central (enmienda de administración de PCs, «Historial de accesos»; IT-690, E1).
-- La misma base sirve a la sucursal y al central (ADR-002); esta tabla solo se llena en el central, con el evento core.sesion.registrada v1.
-- Solo inserción (BR-CORE-003): la cuenta de operar no tiene UPDATE ni DELETE. id = id del evento: un evento repetido no agrega fila.
-- Sin nombre de acceso tecleado, IP, navegador ni datos de token. Sin purga mientras no se decida la retención (O3).
-- motivo: código del rechazo o del cierre, nulo solo en «iniciada» (como core_sesion).
-- Sin llave foránea a la PC: core_sucursal es de CORE, pero las PCs son de SYN (frontera de módulos).
CREATE TABLE core_acceso_de_sucursal (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  dispositivo_id BINARY(16) NOT NULL,
  sesion_id BINARY(16) NOT NULL,
  usuario_id BINARY(16) NULL,
  resultado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  motivo VARCHAR(60) COLLATE utf8mb4_bin NULL,
  ocurrio DATETIME(3) NOT NULL,
  recibido_en DATETIME(3) NOT NULL,
  PRIMARY KEY (id),
  INDEX ix_core_acceso_de_sucursal_empresa_sucursal_dispositivo_ocurrio (empresa_id, sucursal_id, dispositivo_id, ocurrio, id),
  CONSTRAINT fk_core_acceso_de_sucursal_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_core_acceso_de_sucursal_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT ck_core_acceso_de_sucursal_resultado CHECK (resultado IN ('iniciada', 'cerrada', 'rechazada')),
  CONSTRAINT ck_core_acceso_de_sucursal_motivo CHECK ((resultado = 'iniciada') = (motivo IS NULL))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

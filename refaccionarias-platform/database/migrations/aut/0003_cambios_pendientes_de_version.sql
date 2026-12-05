-- aut/0003: lo no versionado de un paquete del catalogo se aplica al activar (DEC-213, C-01; precisa DEC-123 punto 1; SPEC-AUT-001 §5.1).
-- Al cargar, los vinculos, numeros alternos y sinonimos del paquete y los cambios de nombre de marca y modelo, de nombre, nivel, padre y
-- depende_de_motor del tipo de parte y de descripcion de la parte se guardan aqui; activar los aplica en su misma transaccion. Descartar no toca
-- nada: estas filas quedan ligadas a una version descartada y nadie las lee. Las filas nuevas de marca, modelo, configuracion, tipo y parte se
-- siguen creando al cargar, porque las aplicaciones de la version las referencian.
-- tabla: a que tabla va la fila. fila_id: la fila que cambia (marca, modelo, tipoParte, parte) o el id con que se creara (vinculo, alterno,
-- sinonimo; si al activar ya existe una con su llave natural, se reactiva y se actualiza esa). Un campo nulo no cambia el valor guardado.
-- Sin empresa_id: se llega por su version, que si la lleva (como aut_version_marca).
CREATE TABLE aut_version_pendiente (
  id BINARY(16) NOT NULL,
  version_catalogo_id BINARY(16) NOT NULL,
  tabla VARCHAR(20) NOT NULL,
  fila_id BINARY(16) NOT NULL,
  concepto_id BINARY(16) NULL,
  parte_referencia_id BINARY(16) NULL,
  tipo_parte_id BINARY(16) NULL,
  padre_id BINARY(16) NULL,
  texto VARCHAR(500) NULL,
  normalizado VARCHAR(100) COLLATE utf8mb4_bin NULL,
  nivel VARCHAR(20) NULL,
  depende_de_motor TINYINT(1) NULL,
  tipo_opcion VARCHAR(20) NULL,
  PRIMARY KEY (id),
  CONSTRAINT uq_aut_version_pendiente_version_catalogo_id_tabla_fila_id UNIQUE (version_catalogo_id, tabla, fila_id),
  CONSTRAINT fk_aut_version_pendiente_version_catalogo_id FOREIGN KEY (version_catalogo_id) REFERENCES aut_version_catalogo (id),
  CONSTRAINT ck_aut_version_pendiente_tabla CHECK (tabla IN ('marca', 'modelo', 'tipoParte', 'parte', 'vinculo', 'alterno', 'sinonimo')),
  CONSTRAINT ck_aut_version_pendiente_depende_de_motor CHECK (depende_de_motor IS NULL OR depende_de_motor IN (0, 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

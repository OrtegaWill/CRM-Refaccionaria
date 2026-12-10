-- core/0023: marca de la instalación (IT-489, DEC-257 y DEC-258). Tabla global, sin empresa: describe la base y no un dato de operación (excepción razonada a
-- BR-CORE-002, aprobada en DEC-258). Dos claves: «tipo» (productiva | demo) y «catalogos» (no_solicitados | cargados | pendientes). Sin filas, la
-- base se lee como productiva con catálogos no solicitados: las bases anteriores no cambian. No se siembra ninguna fila.
CREATE TABLE core_instalacion_marca (
  clave VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  valor VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  version INT NOT NULL DEFAULT 1,
  actualizado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (clave),
  CONSTRAINT ck_core_instalacion_marca_valor CHECK (
    (clave = 'tipo' AND valor IN ('productiva', 'demo'))
    OR (clave = 'catalogos' AND valor IN ('no_solicitados', 'cargados', 'pendientes'))),
  CONSTRAINT ck_core_instalacion_marca_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

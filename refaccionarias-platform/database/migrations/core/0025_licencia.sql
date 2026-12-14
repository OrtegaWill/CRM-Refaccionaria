-- core/0025: licencias en la sucursal (SPEC-SYN-004 §5.4, IT-599). Nivel organización: la licencia se ata a la organización y no a una empresa ni a un
-- equipo (§6), por eso las dos tablas llevan organizacion_id y no empresa_id. Los derechos no tienen tabla: se leen del archivo firmado y se verifican
-- de nuevo cada vez (editar la base no cambia la licencia). Sin filas: «sin licencia», sin límites (§9.2). No se siembra ninguna fila.
CREATE TABLE core_licencia (
  id BINARY(16) NOT NULL,
  organizacion_id BINARY(16) NOT NULL,
  numero BIGINT NOT NULL,
  -- El archivo firmado completo, tal como llegó (§6). Su resumen SHA-256 (hexadecimal) distingue el mismo número con otro contenido (D5).
  archivo MEDIUMTEXT COLLATE utf8mb4_bin NOT NULL,
  resumen CHAR(64) COLLATE utf8mb4_bin NOT NULL,
  emitida_en DATETIME(3) NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  recibida_por VARCHAR(14) COLLATE utf8mb4_bin NOT NULL,
  -- Usuario que la instaló; nulo si llegó por el comando del servidor o por sincronización.
  instalada_por BINARY(16) NULL,
  instalada_en DATETIME(3) NOT NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  version INT NOT NULL DEFAULT 1,
  -- Una sola activa por organización: la columna vale la organización solo en la activa (dos nulos no chocan).
  activa_organizacion_id BINARY(16) GENERATED ALWAYS AS (CASE WHEN estado = 'activa' THEN organizacion_id END) STORED,
  PRIMARY KEY (id),
  CONSTRAINT uq_core_licencia_organizacion_id_numero UNIQUE (organizacion_id, numero),
  CONSTRAINT uq_core_licencia_activa_organizacion_id UNIQUE (activa_organizacion_id),
  CONSTRAINT fk_core_licencia_organizacion_id FOREIGN KEY (organizacion_id) REFERENCES core_organizacion (id),
  CONSTRAINT ck_core_licencia_numero CHECK (numero >= 1),
  CONSTRAINT ck_core_licencia_estado CHECK (estado IN ('activa', 'sustituida', 'revocada')),
  CONSTRAINT ck_core_licencia_recibida_por CHECK (recibida_por IN ('sincronizacion', 'archivo')),
  CONSTRAINT ck_core_licencia_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- El tiempo de la licencia (§9.3): una fila por organización. dias_operados cuenta los cruces de día del reloj; operado_monotonico_ms acumula el tiempo
-- encendido según un contador que no depende del reloj (D3); arranque y marca_monotonica_ms son la última lectura de ese contador (si el servidor se
-- reinició, el arranque cambia y el tiempo apagado no se suma).
CREATE TABLE core_licencia_tiempo (
  organizacion_id BINARY(16) NOT NULL,
  ultima_hora_confiable DATETIME(3) NULL,
  mayor_hora_vista DATETIME(3) NULL,
  dias_operados INT NOT NULL DEFAULT 0,
  ultima_lectura DATETIME(3) NULL,
  reloj_dudoso TINYINT(1) NOT NULL DEFAULT 0,
  ultima_lectura_estado VARCHAR(10) COLLATE utf8mb4_bin NOT NULL DEFAULT 'normal',
  operado_monotonico_ms BIGINT NOT NULL DEFAULT 0,
  arranque BINARY(16) NULL,
  marca_monotonica_ms BIGINT NOT NULL DEFAULT 0,
  actualizado_en DATETIME(3) NOT NULL,
  version INT NOT NULL DEFAULT 1,
  PRIMARY KEY (organizacion_id),
  CONSTRAINT fk_core_licencia_tiempo_organizacion_id FOREIGN KEY (organizacion_id) REFERENCES core_organizacion (id),
  CONSTRAINT ck_core_licencia_tiempo_dias_operados CHECK (dias_operados >= 0),
  CONSTRAINT ck_core_licencia_tiempo_reloj_dudoso CHECK (reloj_dudoso IN (0, 1)),
  CONSTRAINT ck_core_licencia_tiempo_lectura CHECK (ultima_lectura_estado IN ('normal', 'atrasado', 'dudoso')),
  CONSTRAINT ck_core_licencia_tiempo_monotonico CHECK (operado_monotonico_ms >= 0 AND marca_monotonica_ms >= 0),
  CONSTRAINT ck_core_licencia_tiempo_version CHECK (version >= 1)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

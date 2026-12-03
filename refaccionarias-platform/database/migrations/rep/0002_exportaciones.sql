-- rep/0002: exportaciones de reportes a hoja de calculo y PDF (SPEC-REP-001 §6.1 punto 4; IT-056 parte 4). Una fila por exportacion en segundo plano; la fila se conserva al caducar
-- (el contenido del archivo se borra, el estado pasa a 'caducada'). Los permisos del solicitante se fijan al pedirla (con_costo, solo_usuario_id, permisos).
-- «huella_en_curso» es una columna generada: solo vale mientras la exportacion esta pendiente o procesando, y su llave unica impide que repetir la misma peticion la duplique.
-- «sucursales_generadas» guarda las sucursales con las que se genero el archivo: al descargar la persona debe conservar el permiso general en todas ellas.
-- «archivo_id» apunta a core_archivo por contrato (IArchivosGenerados), sin llave foránea: modelo-logico §8 no admite llaves entre módulos y REP no lee tablas de CORE.
CREATE TABLE rep_exportacion (
  id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  sucursal_id BINARY(16) NOT NULL,
  reporte VARCHAR(60) COLLATE utf8mb4_bin NOT NULL,
  filtros JSON NOT NULL,
  formato VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  alcance VARCHAR(10) COLLATE utf8mb4_bin NOT NULL,
  huella BINARY(32) NOT NULL,
  estado VARCHAR(12) COLLATE utf8mb4_bin NOT NULL,
  archivo_id BINARY(16) NULL,
  solicito_id BINARY(16) NOT NULL,
  solicitado_en DATETIME(3) NOT NULL,
  iniciado_en DATETIME(3) NULL,
  terminado_en DATETIME(3) NULL,
  vence_en DATETIME(3) NULL,
  con_costo TINYINT(1) NOT NULL,
  solo_usuario_id BINARY(16) NULL,
  permisos JSON NOT NULL,
  horas_de_vida INT NOT NULL,
  intentos INT NOT NULL DEFAULT 0,
  filas INT NULL,
  nombre_archivo VARCHAR(255) NULL,
  error_codigo VARCHAR(80) NULL,
  sucursales_generadas JSON NULL,
  creado_en DATETIME(3) NOT NULL,
  creado_por BINARY(16) NULL,
  dispositivo_id BINARY(16) NULL,
  actualizado_en DATETIME(3) NULL,
  actualizado_por BINARY(16) NULL,
  version INT NOT NULL DEFAULT 1,
  huella_en_curso BINARY(32) GENERATED ALWAYS AS (IF(estado IN ('pendiente', 'procesando'), huella, NULL)) STORED,
  PRIMARY KEY (id),
  UNIQUE KEY uq_rep_exportacion_en_curso (solicito_id, huella_en_curso),
  INDEX ix_rep_exportacion_solicito_id_solicitado_en (solicito_id, solicitado_en),
  INDEX ix_rep_exportacion_estado_solicitado_en (estado, solicitado_en),
  INDEX ix_rep_exportacion_empresa_id (empresa_id),
  INDEX ix_rep_exportacion_sucursal_id (sucursal_id),
  INDEX ix_rep_exportacion_archivo_id (archivo_id),
  CONSTRAINT fk_rep_exportacion_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_rep_exportacion_sucursal_id FOREIGN KEY (sucursal_id) REFERENCES core_sucursal (id),
  CONSTRAINT fk_rep_exportacion_solicito_id FOREIGN KEY (solicito_id) REFERENCES core_usuario (id),
  CONSTRAINT ck_rep_exportacion_formato CHECK (formato IN ('xlsx', 'pdf')),
  CONSTRAINT ck_rep_exportacion_alcance CHECK (alcance IN ('sucursal', 'empresa')),
  CONSTRAINT ck_rep_exportacion_estado CHECK (estado IN ('pendiente', 'procesando', 'lista', 'fallida', 'caducada'))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- «rep_exportacion_cupo»: una fila por persona que ha pedido una exportacion. Se bloquea (FOR UPDATE) al encolar para que dos peticiones simultaneas con filtros distintos no pasen del tope de exportaciones en curso.
CREATE TABLE rep_exportacion_cupo (
  solicito_id BINARY(16) NOT NULL,
  empresa_id BINARY(16) NOT NULL,
  creado_en DATETIME(3) NOT NULL,
  PRIMARY KEY (solicito_id),
  INDEX ix_rep_exportacion_cupo_empresa_id (empresa_id),
  CONSTRAINT fk_rep_exportacion_cupo_empresa_id FOREIGN KEY (empresa_id) REFERENCES core_empresa (id),
  CONSTRAINT fk_rep_exportacion_cupo_solicito_id FOREIGN KEY (solicito_id) REFERENCES core_usuario (id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

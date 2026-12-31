-- syn/0029: tipos de terminal movil y tableta (IT-854; ADR-018; DEC-314; enmienda de SPEC-SYN-001 §7, "Tipos de terminal", fase 2).
-- Los dos admiten todos los modulos (*), como administracion: lo que la persona puede hacer lo limita su rol.
-- Solo agrega filas de referencia. ON DUPLICATE KEY: la reversa conserva el tipo si queda un equipo revocado que lo usa, y al volver a esta
-- version el guion se aplica otra vez sobre esa fila.
-- Reversa manual (fuera de esta carpeta): database/reversas/syn/0029_tipos_movil_y_tableta.reversa.sql.

INSERT INTO syn_tipo_dispositivo (id, codigo, nombre, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a10006'), 'movil', 'Teléfono', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a10007'), 'tableta', 'Tableta', UTC_TIMESTAMP(3))
  ON DUPLICATE KEY UPDATE nombre = VALUES(nombre);

INSERT INTO syn_tipo_dispositivo_modulo (id, tipo_id, modulo, creado_en) VALUES
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20025'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10006'), '*', UTC_TIMESTAMP(3)),
  (UUID_TO_BIN('00000000-0000-7000-8000-000000a20026'), UUID_TO_BIN('00000000-0000-7000-8000-000000a10007'), '*', UTC_TIMESTAMP(3))
  ON DUPLICATE KEY UPDATE modulo = VALUES(modulo);

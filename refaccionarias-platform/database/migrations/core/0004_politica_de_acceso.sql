-- core/0004: politica de acceso completa (IT-015; DEC-085, DEC-088, DEC-091, DEC-099).
-- Mismas convenciones que core/0001 a core/0003: identificador BINARY(16), fechas DATETIME(3) en hora universal, llave foranea
-- con su indice. Solo agrega columnas a core_usuario; no cambia ni borra ninguna.
--
-- resumen_contrasena_anterior: la contrasena que habia antes de la actual, derivada igual que ella. La nueva no puede repetirla.
-- contrasena_temporal_vence_en: si la contrasena es temporal (alta o restablecimiento), cuando vence (48 horas). Nulo si no lo es.
-- bloqueos_del_dia y dia_de_bloqueos: cuantos bloqueos por fallos lleva la cuenta en el dia local de la empresa. El tercero del
--   dia deja la cuenta bloqueada hasta que un administrador la libere.
-- bloqueado_por_intentos: el estado 'bloqueado' lo puso el limite diario, no un administrador (restablecer la contrasena solo
--   levanta ese).
-- empresa_origen_id: la empresa en que se creo el usuario (la de la sesion de quien lo creo). Un usuario sin asignaciones solo
--   es visible para esa empresa (DEC-091). Reemplaza la regla del creador.

ALTER TABLE core_usuario
  ADD COLUMN resumen_contrasena_anterior VARCHAR(255) COLLATE utf8mb4_bin NULL AFTER resumen_contrasena,
  ADD COLUMN contrasena_temporal_vence_en DATETIME(3) NULL AFTER debe_cambiar_contrasena,
  ADD COLUMN bloqueos_del_dia INT NOT NULL DEFAULT 0 AFTER contrasena_temporal_vence_en,
  ADD COLUMN dia_de_bloqueos DATE NULL AFTER bloqueos_del_dia,
  ADD COLUMN bloqueado_por_intentos TINYINT(1) NOT NULL DEFAULT 0 AFTER dia_de_bloqueos,
  ADD COLUMN empresa_origen_id BINARY(16) NULL AFTER bloqueado_por_intentos,
  ADD INDEX ix_core_usuario_empresa_origen_id (empresa_origen_id),
  ADD CONSTRAINT fk_core_usuario_empresa_origen_id FOREIGN KEY (empresa_origen_id) REFERENCES core_empresa (id),
  ADD CONSTRAINT ck_core_usuario_bloqueos_del_dia CHECK (bloqueos_del_dia >= 0),
  ADD CONSTRAINT ck_core_usuario_bloqueado_por_intentos CHECK (bloqueado_por_intentos IN (0, 1));

-- Relleno de la empresa de origen de los usuarios que ya existen.
-- 1) La empresa de la primera asignacion del usuario (por fecha y, a igualdad, por identificador): la del rol asignado.
UPDATE core_usuario u
SET u.empresa_origen_id = (
  SELECT r.empresa_id
  FROM core_asignacion_rol a
  JOIN core_rol r ON r.id = a.rol_id
  WHERE a.usuario_id = u.id AND r.empresa_id IS NOT NULL
  ORDER BY a.creado_en, a.id
  LIMIT 1)
WHERE u.empresa_origen_id IS NULL;

-- 2) Los que no tienen asignaciones: la empresa del rol de la primera asignacion de quien los creo.
UPDATE core_usuario u
SET u.empresa_origen_id = (
  SELECT r.empresa_id
  FROM core_asignacion_rol a
  JOIN core_rol r ON r.id = a.rol_id
  WHERE a.usuario_id = u.creado_por AND r.empresa_id IS NOT NULL
  ORDER BY a.creado_en, a.id
  LIMIT 1)
WHERE u.empresa_origen_id IS NULL AND u.creado_por IS NOT NULL;

-- 3) Los que quedan (sembrados por el sistema, sin asignaciones y sin creador con asignaciones) conservan empresa_origen_id nulo:
--    no los ve ninguna empresa hasta que un administrador con acceso de base de datos les asigne su empresa. Es una decision
--    deliberada de IT-015: antes los veia cualquier administrador de la organizacion, y eso dejaba a otra empresa apropiarselos.

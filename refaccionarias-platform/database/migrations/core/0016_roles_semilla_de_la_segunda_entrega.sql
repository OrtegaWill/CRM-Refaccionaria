-- core/0016: roles semilla de origen de la segunda entrega (IT-388, OC-06; permisos.md §2 y §3.4; SPEC-TAL-001 §6.1 punto 2; DEC-159, DEC-182, DEC-235).
-- Mismo patron de core/0012: aqui solo se crea el rol, con identificador fijo y sin empresa; lo que concede cada uno lo declara cada modulo en su permiso
-- (RolesSemilla) y CORE lo registra al arrancar. Un rol semilla no se edita: se copia para modificarlo (SPEC-CORE-001 7). Idempotente: si el rol semilla ya
-- existe por nombre, no se vuelve a crear. Los limites que la matriz da sin cifra nacen en 0 (DEC-159). El alcance por omision (sucursal) lo elige quien asigna el rol.
-- Los nombres de rol son datos de la matriz, no logica: la regla del nucleo sin giro los admite solo en este guion (ReglasArquitectura.RolesDeOrigenDelGiro).

INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en)
SELECT r.id, NULL, r.nombre, 1, UTC_TIMESTAMP(3)
FROM (
  SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040010') AS id, 'Asesor de servicio' AS nombre
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040011'), 'Jefe de taller'
  UNION ALL SELECT UUID_TO_BIN('00000000-0000-7000-8000-000000040012'), 'Mecánico'
) AS r
WHERE NOT EXISTS (SELECT 1 FROM core_rol x WHERE x.es_semilla = 1 AND x.nombre = r.nombre);
